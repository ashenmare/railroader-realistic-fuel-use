using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using Model;
using Model.Definition.Data;
using Model.Ops;
using Model.Ops.Definition;
using Newtonsoft.Json.Linq;

namespace RealisticFuelUse
{
    // Platform fueling, using the diesel in the service tank like the water, the game side (the hose, the request and the split are Platform in src/Heater.cs).
    // While a train stands at a paired passenger stop (stopped 10 game seconds on the stop's spans, and every car coupled to one, the game's own PassengerStop.FindCars rule that StopWater uses), the fuel tanks of its
    // diesel locomotives and its steam heater cars are topped up from the diesel in the paired industry's storage, as the game's own diesel stand does it. The fuel is REAL: one RemoveFromStorage on the stand's
    // storage a step, and the tanks get what it returned, so an empty stand pumps nothing and no gallon is made. No money moves (the fuel was paid for on delivery). Host only; once a real second, from the same locomotive
    // tick that steps the heater cars (HeaterCar.Sweep), before any tick has read a level. The pairs: Bryson's depot to Bryson's engine service by default; platform-fuel.json in the mod's own folder replaces them.
    //
    // the stand's storage and how the game draws from it. CarLoadTargetLoader.Load takes the gallons from `sourceIndustry.Storage.RemoveFromStorage(load, qty)` with no prefix
    // and credits the car with what it returned (the Bryson diesel stand's map object has supply industry and sourceIndustryId bryson-roundhouse-ops, Map.json); this copies that. IndustryStorageHelper.QuantityInStorage(Load, string prefix = null)
    // and RemoveFromStorage(Load, float, string prefix = null) are public and a bare load id is the key (the industry's component has sharedStorage true, so its
    // StoragePrefix is none; a save holds "rr/diesel-fuel" 1,805 gal under bryson-roundhouse-ops). Industry.Storage, Industry.identifier, OpsController.IndustryForId(string) and
    // CarLoadLibrary.GetLoad(string) are public. Breaks if wrong: the stand is not found or the draw is refused and nothing is pumped (a failure is caught and the fueling stands down until the next world).
    // the stop of a pair: PassengerStop.Industry, set by IndustryDataLoader.CreatePassengerStop, the station's passengerStop "industry", Bryson's is bryson-house, its identifier "bryson",
    // its Spans and the stop test of the station steam (OpsController.AllPassengerStops, TrainController.GetCarsOnSpan, Car.StoppedDuration), Car.IsOwnedByPlayer (the game's loader skips others: onlyLoadPlayerCars), and the tank of a unit:
    // its slot is the one requiring the load (Steam.SlotFor) with the capacity LoadSlotExtensions.CalculateMaximumCapacity(LoadSlot, string, Car). Breaks if wrong: no stop is found, or a tank is filled past what the game lets it hold.
    internal sealed class PlatformPair
    {
        internal string Stop, Source, Load;   // the stop's industry id, the fuel's industry id, the load id
    }

    internal static class PlatformFuel
    {
        internal const string FileName = "platform-fuel.json";
        private const int MaxSeen = 255;   // coupled cars walked each way (as StopWater)

        // what one pair is in this world (found at the first sweep after a world load)
        private sealed class Run
        {
            internal PlatformPair Pair;
            internal bool Dead;
            internal Industry Stand;
            internal Load Fuel;
            internal List<Track.TrackSpan> Spans = new List<Track.TrackSpan>();
            internal bool Active, EmptyLogged;       // a visit is being fueled; the empty stand was said for this visit
            internal double Before;                   // the stand's gallons when the visit began
            internal readonly List<string> Ids = new List<string>();
            internal readonly List<double> Gal = new List<double>();
        }

        private static List<PlatformPair> _pairs = Defaults();
        private static readonly List<Run> Runs = new List<Run>();
        private static readonly HashSet<object> At = new HashSet<object>(RefEq.Instance), Pumping = new HashSet<object>(RefEq.Instance);
        private static readonly List<Car> Seeds = new List<Car>(), Tmp = new List<Car>(), Units = new List<Car>();
        private static readonly Comparison<Car> ById = (a, b) => string.CompareOrdinal(a.id, b.id);
        private static double[] _room = new double[16], _give = new double[16], _lvl = new double[16], _cap = new double[16];
        private static int[] _slot = new int[16];
        private static bool _resolved, _off;
        private static double _lastT = double.NaN;
        private static long _stepAt;
        internal static int Steps;   // how many sweeps ran (the checks count them)
        // the gate's seams: the real clock by default; the cars at a pair's stop (null in the mod: the game's own spans)
        internal static Func<long> Ticks = Stopwatch.GetTimestamp;
        internal static Action<string, List<Car>> SeedSource = null;

        internal static List<PlatformPair> Defaults() => new List<PlatformPair> { new PlatformPair { Stop = Platform.StopIndustry, Source = Platform.SourceIndustry, Load = Platform.LoadId } };

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResetWorld()
        {
            Runs.Clear(); At.Clear(); Pumping.Clear(); Seeds.Clear(); Tmp.Clear(); Units.Clear();
            _resolved = false; _off = false; _lastT = double.NaN; _stepAt = 0; Steps = 0;
            _pairs = Defaults();
        }

        // The pairs of this world: the built-in one, or platform-fuel.json's {"pairs": [{"stop", "source", "load"}]} when the file is in the mod's folder (its list replaces the built-in one; an empty list is no
        // pair). A row with a missing word is skipped with one log line; a file that can't be read leaves the built-in pair.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void LoadPairs()
        {
            _pairs = Defaults();
            string dir = Platform.Dir;
            if (string.IsNullOrEmpty(dir)) return;
            string path = Path.Combine(dir, FileName);
            try
            {
                if (!File.Exists(path)) return;
                JObject o = JObject.Parse(File.ReadAllText(path));
                var list = new List<PlatformPair>();
                if (o["pairs"] is JArray arr)
                    foreach (JToken t in arr)
                    {
                        string stop = (string)t["stop"], source = (string)t["source"], load = (string)t["load"];
                        if (string.IsNullOrWhiteSpace(stop) || string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(load))
                        { Main.Log?.Warning("Realistic Steam and Fuel Use: platform-fuel.json: a pair needs stop, source and load; skipped."); continue; }
                        list.Add(new PlatformPair { Stop = stop.Trim(), Source = source.Trim(), Load = load.Trim() });
                    }
                else { Main.Log?.Warning("Realistic Steam and Fuel Use: platform-fuel.json has no pairs list; the built-in pair stays."); return; }
                _pairs = list;
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't read platform-fuel.json: " + PathClean.CleanText(e.Message)); }
        }

        // Whether this car took fuel in the last sweep (the window's Fuel rows say "filling"; the host's own figure, a client's window does not)
        internal static bool IsFilling(Car car) => Pumping.Contains(car);

        // Host, from any locomotive's once-a-second tick (Diesel.Tick, Steam.Tick), right after HeaterCar.Sweep. Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sweep()
        {
            if (_off) return;
            try
            {
                if (!StateManager.IsHost) return;
                long t = Ticks();
                if (t - _stepAt >= 0 && t - _stepAt < Stopwatch.Frequency / 2) return;
                _stepAt = t; Steps++;
                if (!Cfg.Now.On || !Switch.Live || !Main.Settings.platformFuel) { EndAll("off"); _lastT = double.NaN; return; }
                double now = TimeWeather.Now.TotalSeconds;
                double step = Clock.FireStep(Clock.Since(_lastT, now));
                _lastT = now;
                if (!_resolved) Resolve();
                int rate = Math.Max(Platform.RateMin, Math.Min(Platform.RateMax, Main.Settings.platformFuelGalPerMin));
                Pumping.Clear();
                for (int i = 0; i < Runs.Count; i++) if (!Runs[i].Dead) One(Runs[i], Platform.Budget(rate, step));
            }
            catch (Exception e)
            {
                _off = true; Pumping.Clear();
                Hooks.Failed("the platform fueling", e);
            }
        }

        // Each pair's stop, stand and load, once a world; a pair that isn't on this map is dead (the debug log says so, never Player.log: the built-in pair is Bryson's and a map may not have it)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Resolve()
        {
            _resolved = true; Runs.Clear();
            OpsController ops = OpsController.Shared;
            if ((object)ops == null) { _resolved = false; return; }
            PassengerStop[] all = ops.AllPassengerStops;
            foreach (PlatformPair p in _pairs)
            {
                var run = new Run { Pair = p };
                Runs.Add(run);
                PassengerStop ps = null;
                if (all != null) foreach (PassengerStop s in all) if (s != null && s.Industry != null && string.Equals(s.Industry.identifier, p.Stop, StringComparison.Ordinal)) { ps = s; break; }
                run.Stand = ops.IndustryForId(p.Source);
                run.Fuel = CarLoadLibrary.GetLoad(p.Load);
                if (ps != null && ps.Spans != null) run.Spans.AddRange(ps.Spans);
                run.Dead = ps == null || run.Spans.Count == 0 || run.Stand == null || run.Fuel == null;
                if (DebugLog.On) Dbg.PlatformPair(p.Stop, p.Source, p.Load, ps != null, run.Stand != null, run.Fuel != null, run.Dead);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void One(Run run, double budget)
        {
            Look(run);
            Units.Clear();
            foreach (object o in At)
            {
                var car = (Car)o;
                if (UnitSlot(car, run.Pair.Load, out int _, out double _, out double _)) Units.Add(car);
            }
            if (Units.Count == 0) { if (run.Active) Visit(run, "left"); run.EmptyLogged = false; return; }
            Units.Sort(ById);
            if (Units.Count > _room.Length) { int n = Units.Count * 2; _room = new double[n]; _give = new double[n]; _lvl = new double[n]; _cap = new double[n]; _slot = new int[n]; }
            int cnt = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                UnitSlot(Units[i], run.Pair.Load, out int slot, out double lvl, out double cap);
                _slot[i] = slot; _lvl[i] = lvl; _cap[i] = cap; _room[i] = Platform.Room(lvl, cap);
                if (_room[i] > 0.0) cnt++;
            }
            if (cnt == 0) { if (run.Active) Visit(run, "full"); run.EmptyLogged = false; return; }
            float stand = run.Stand.Storage.QuantityInStorage(run.Fuel);
            if (!Platform.Dry(stand)) run.EmptyLogged = false;
            else
            {
                if (run.Active) Visit(run, "empty");
                else if (!run.EmptyLogged && DebugLog.On) { Begin(run, stand); Visit(run, "empty"); }
                run.EmptyLogged = true;
                return;
            }
            double ask = Platform.Request(_room, Units.Count, budget, stand);
            if (!(ask > 0.0)) return;   // no step yet (the first sweep, a paused game)
            if (!run.Active) Begin(run, stand);
            float got = run.Stand.Storage.RemoveFromStorage(run.Fuel, (float)ask);   // the game's own draw (CarLoadTargetLoader.Load): the tanks get what it returned
            Platform.Split(_room, Units.Count, got, _give);
            for (int i = 0; i < Units.Count; i++)
            {
                if (!(_give[i] > 0.0)) continue;
                Car car = Units[i];
                car.SetLoadInfo(_slot[i], new CarLoadInfo(run.Pair.Load, (float)Math.Min(_cap[i], _lvl[i] + _give[i])));
                Pumping.Add(car);
                if (DebugLog.On) Add(run, car.id, _give[i]);
            }
        }

        // A diesel locomotive (its fuel load is the pair's) or a steam heater car, player-owned, with a tank for the load; level and capacity in gallons
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool UnitSlot(Car car, string loadId, out int slot, out double level, out double cap)
        {
            slot = -1; level = 0.0; cap = 0.0;
            if (car is DieselLocomotive d)
            {
                if (!(d.DefinitionInfo.Definition is LocomotiveDefinition ld) || ld.FuelLoadId != loadId) return false;
                if (Slug.Is(d)) return false;   // A slug has a 1 gallon slot and no engine to feed: the stand never fills it
                if (Electric.Is(d)) return false;   // An electric of the Electrification mod burns no diesel: the stand never fills its tank
            }
            else if (!HeaterCar.IsHeater(car)) return false;
            if (!car.IsOwnedByPlayer || car.IsInBardo) return false;
            slot = Steam.SlotFor(car, loadId);
            if (slot < 0) return false;
            level = Steam.LoadAt(car, loadId, slot, out int _);
            cap = car.Definition.LoadSlots[slot].CalculateMaximumCapacity(loadId, car);
            return cap > 0.0;
        }

        // The cars at the pair's stop: stopped on its spans for the game's 10 seconds, and every car coupled to one (as StopWater: PassengerStop.FindCars)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Look(Run run)
        {
            At.Clear(); Seeds.Clear();
            if (SeedSource != null) SeedSource(run.Pair.Stop, Seeds); else GameSeeds(run);
            foreach (Car seed in Seeds)
            {
                if (At.Contains(seed)) continue;
                At.Add(seed);
                for (int way = 0; way < 2; way++)
                {
                    Car cur = seed;
                    for (int k = 0; k < MaxSeen; k++)
                    {
                        Car next = cur.CoupledTo(way == 0 ? Car.LogicalEnd.A : Car.LogicalEnd.B);
                        if ((object)next == null || ReferenceEquals(next, seed)) break;
                        At.Add(next);
                        cur = next;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GameSeeds(Run run)
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            for (int i = 0; i < run.Spans.Count; i++)
            {
                Tmp.Clear();
                tc.GetCarsOnSpan(run.Spans[i], Tmp);
                for (int k = 0; k < Tmp.Count; k++) if (StationHeat.Standing(Tmp[k])) Seeds.Add(Tmp[k]);
            }
            Tmp.Clear();
        }

        private static void Begin(Run run, double stand)
        {
            run.Active = true; run.Before = stand; run.Ids.Clear(); run.Gal.Clear();
        }

        private static void Add(Run run, string id, double gal)
        {
            int i = run.Ids.IndexOf(id);
            if (i < 0) { run.Ids.Add(id); run.Gal.Add(gal); } else run.Gal[i] += gal;
        }

        // The visit ends (the units are full, the train left, the stand ran dry, or the fueling was switched off): one debug line, gallons per car and the stand before and after
        private static void Visit(Run run, string why)
        {
            if (DebugLog.On && (run.Active || why == "empty")) Dbg.PlatformFuel(run.Pair.Stop, run.Pair.Source, run.Ids, run.Gal, run.Before, StandNow(run), why);
            run.Active = false; run.Ids.Clear(); run.Gal.Clear();
        }

        private static void EndAll(string why)
        {
            for (int i = 0; i < Runs.Count; i++) if (Runs[i].Active) Visit(Runs[i], why);
            Pumping.Clear();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double StandNow(Run run) => run.Stand == null || run.Fuel == null ? double.NaN : run.Stand.Storage.QuantityInStorage(run.Fuel);
    }
}
