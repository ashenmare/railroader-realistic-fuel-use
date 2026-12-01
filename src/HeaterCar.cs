using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Definition.Data;
using Model.Ops;

namespace RealisticFuelUse
{
    // The steam heater car (1.1.0), the game side (the numbers, the tanks' step and the row are Heater in src/Heater.cs). A data-only car (Scripts/Data.rl clones the 1937 AAR 40 ft boxcar) with two real load
    // slots, water 0 and diesel 1. It is a heat source for the passenger cars like a diesel's generator: PaxHeat.Step works the consist with the car as the engine that asks (Heat.Serve gives every car to the
    // nearest able source, ceilings, line loss and wear as for any engine) and the car's steam draws water and diesel from its slots. A plain Car has no periodic step of its own, so the host steps every
    // heater car about once a real second from whichever locomotive's tick comes first (Sweep); the cars are found by definition id at world load and when the car count changes (and every minute).
    //
    // Car.DefinitionInfo.Identifier (public string, as KindOfCar reads it) names the car; TrainController.Cars (public IReadOnlyCollection<Car>) and its Count list the world's
    // cars (a car sold or placed changes the count; a bought car arrives through CreateCar, which adds it to _cars). Car.IsInBardo is a car off the map in transit: it heats nothing.
    // Breaks if wrong: no car is found and the heater heats nothing (a failure is caught, the feature stands down until the next world load, one log line).
    // the car's tanks are its load slots, read and written the way a tender's are (CarLoadInfo, Car.GetLoadInfo(string, out int), SetLoadInfo(int, CarLoadInfo?), key "load.N"):
    // a station's loader (CarLoadTargetLoader.Load) and another mod's car fill them by writing the same key, so the step reads the slot every second and never keeps a
    // level of its own (the unwritten use is the car's Pend, added to what the slot holds). A slot's capacity is LoadSlot.MaximumCapacity (Gallons: no density limit). The weight is the game's own: Car.UpdateLoadWeight
    // sums Load.Pounds of every slot (Load.cs: Gallons x 0.13368055 x density), so the car's weight follows the water and the diesel with no patch of ours. Breaks if wrong: a missing slot makes the car heat nothing.
    // a gallon load is empty at 0.01 (Load.ZeroThreshold for LoadUnits.Gallons, Model.Ops.Definition/Load.cs). A car the shop creates has only the "owned" property (the definition's
    // defaultProperties are merged only for a ghost, and a sandbox placement), so a bought heater car arrives with both tanks empty and the mod does not seed them.
    // Breaks if wrong: a bought car arrives with tanks the README says it does not have (nothing else: the step reads whatever the slots hold).
    internal sealed class HeaterRec
    {
        internal Car Car;
        internal readonly Rec R = new Rec();
        internal int WaterSlot = -1, FuelSlot = -1;
        internal double WaterCap, FuelCap, PendWater, PendFuel, LastT = double.NaN;
        internal bool Seen;
        internal double WaterGalH, FuelGalH;   // this second's use, gallons an hour (the row and the feed)
        internal double LogT = double.NaN;      // 1.6.2: the game second of this car's last "heater-car" debug line (one a game minute)
    }

    internal static class HeaterCar
    {
        private static readonly Dictionary<object, HeaterRec> Recs = new Dictionary<object, HeaterRec>(RefEq.Instance);
        private static readonly List<HeaterRec> List = new List<HeaterRec>();
        private static int _countSeen = -1;
        private static long _scanAt, _stepAt;
        private static bool _off;
        internal static int Scans, Steps;   // how many times the world was looked at and how many sweeps ran (the checks count them)
        // the gate's seams: the real clock by default; the condition factor of a car (null in the mod: the game's own curve, GenTank.FactorOf)
        internal static Func<long> Ticks = Stopwatch.GetTimestamp;
        internal static Func<Car, double> FactorSeam = null;

        internal static void ResetWorld()
        {
            for (int i = 0; i < List.Count; i++) { try { List[i].R.RequestObserver?.Dispose(); } catch (Exception) { } List[i].R.RequestObserver = null; }
            Recs.Clear(); List.Clear();
            _countSeen = -1; _scanAt = 0; _stepAt = 0; _off = false; Scans = 0; Steps = 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsHeater(Car car) => (object)car != null && Heater.IsHeaterId(car.DefinitionInfo?.Identifier);

        // The heater car's record, null for any other car or one not found yet
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Rec RecOf(Car car) => Recs.TryGetValue(car, out HeaterRec h) ? h.R : null;

        // The consist walk's question (PaxHeat.Step): is this car a heater that heats now, and its line pressure and ceiling
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool TryAble(Car car, out double psig, out double cap)
        {
            psig = 0.0; cap = 0.0;
            if (List.Count == 0 || !Recs.TryGetValue(car, out HeaterRec h) || !h.R.HeatReady) return false;
            psig = h.R.HeatPsig; cap = h.R.HeatCap;
            return true;
        }

        // The condition factor of the car's generators like a diesel's (C116): the game's own curve of the car's condition; NaN (no derate) when the config isn't there
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double FactorOf(Car car)
        {
            if (FactorSeam != null) return FactorSeam(car);
            if ((object)TrainController.Shared == null) return double.NaN;
            Config shared = Config.Shared;
            if (shared == null || shared.tractiveEffortMultForCondition == null) return double.NaN;
            return shared.tractiveEffortMultForCondition.Evaluate(car.Condition);
        }

        // Host, from any locomotive's once-a-second tick (Diesel.Tick, Steam.Tick): steps every heater car, about once a real second however many engines ask. Never throws.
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
                if (!Cfg.Now.On || !Switch.Live) { ReleaseAll(); return; }
                Scan(t);
                if (List.Count == 0) return;
                double now = TimeWeather.Now.TotalSeconds;
                for (int i = List.Count - 1; i >= 0; i--) Step(List[i], now);
            }
            catch (Exception e)
            {
                _off = true;
                try { ReleaseAll(); } catch (Exception) { }
                Hooks.Failed("the steam heater car", e);
            }
        }

        // The world's heater cars: looked for when the car count changes and every minute (a sale and a purchase in one second is found at the minute)
        // (the walk allocates an enumerator, and only on a real change or the minute)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Scan(long t)
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            int n = tc.Cars.Count;
            if (n == _countSeen && t - _scanAt >= 0 && t - _scanAt < 60 * Stopwatch.Frequency) return;
            _countSeen = n; _scanAt = t; Scans++;
            for (int i = 0; i < List.Count; i++) List[i].Seen = false;
            foreach (Car car in tc.Cars)
            {
                if (!IsHeater(car)) continue;
                if (!Recs.TryGetValue(car, out HeaterRec h)) { h = new HeaterRec { Car = car }; Recs[car] = h; List.Add(h); }
                h.Seen = true;
            }
            for (int i = List.Count - 1; i >= 0; i--)
            {
                HeaterRec h = List[i];
                if (h.Seen) continue;
                PaxHeat.Release(h.R);
                try { h.R.RequestObserver?.Dispose(); } catch (Exception) { }
                Recs.Remove(h.Car); List.RemoveAt(i);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ReleaseAll()
        {
            for (int i = 0; i < List.Count; i++) { PaxHeat.Release(List[i].R); List[i].LastT = double.NaN; List[i].WaterGalH = List[i].FuelGalH = 0.0; }
        }

        private static void Resolve(HeaterRec h)
        {
            Car car = h.Car;
            h.WaterSlot = Steam.SlotFor(car, Heater.WaterLoad); h.FuelSlot = Steam.SlotFor(car, Heater.FuelLoad);
            List<LoadSlot> slots = car.Definition.LoadSlots;
            h.WaterCap = h.WaterSlot >= 0 ? slots[h.WaterSlot].MaximumCapacity : 0.0;
            h.FuelCap = h.FuelSlot >= 0 ? slots[h.FuelSlot].MaximumCapacity : 0.0;
        }

        // One heater car, once a second: the switch, the tanks, the ceiling, PaxHeat.Step, then the water and the diesel for the steam made, for as long as both lasted.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Step(HeaterRec h, double now)
        {
            Car car = h.Car;
            Rec r = h.R;
            KeyValueObject kv = car.KeyValueObject;
            Control.Watch(car, r);
            double dt = Clock.Since(h.LastT, now);
            h.LastT = now;
            if (h.WaterSlot < 0 || h.FuelSlot < 0) Resolve(h);
            bool heatOn = HeatTable.On(now), bardo = car.IsInBardo;
            bool slots = h.WaterSlot >= 0 && h.FuelSlot >= 0 && h.WaterCap > 0.0 && h.FuelCap > 0.0;
            float water = Steam.LoadAt(car, Heater.WaterLoad, h.WaterSlot, out int _), fuel = Steam.LoadAt(car, Heater.FuelLoad, h.FuelSlot, out int _);
            double w = Math.Min(h.WaterCap, Math.Max(0.0, water + h.PendWater)), f = Math.Max(0.0, fuel + h.PendFuel);
            bool atStop = false;
            if (heatOn && slots && w < h.WaterCap - 1e-6) { StopWater.Refresh(now); atStop = StopWater.Has(car); }
            bool off = State.ReadHeatOff(kv);
            bool dry = w <= Heater.EmptyGal && !atStop, noFuel = f <= Heater.EmptyGal;
            bool ready = heatOn && slots && !bardo && !off && !dry && !noFuel;
            r.HeatWhy = !heatOn || !slots || bardo ? Heat.WhyNone : off ? Heat.WhyOff : dry ? Heat.WhyNoWater : noFuel ? Heater.WhyNoFuel : Heat.WhyNone;
            double cap = ready ? Heat.DeratedCap(Heater.CapLbH, FactorOf(car)) : 0.0;
            PaxHeat.Step(car, r, now, dt, Heat.GeneratorPsig, ready, cap);
            double draw = ready && r.HeatReady ? r.HeatLbH : 0.0;
            Heater.Step(w, f, h.WaterCap, draw, Clock.FireStep(dt), atStop, Main.Settings.generatorFillGalPerMin, out double nw, out double nf, out double _);
            r.HeatGalH = draw > 0.0 ? Heat.GenGalPerH(draw) : 0.0;
            h.WaterGalH = draw > 0.0 ? draw / Heat.WaterLbPerGal : 0.0; h.FuelGalH = r.HeatGalH;
            if (slots)
            {
                h.PendWater = Write(car, h.WaterSlot, Heater.WaterLoad, water, nw, h.WaterCap);
                h.PendFuel = Write(car, h.FuelSlot, Heater.FuelLoad, fuel, nf, h.FuelCap);
            }
            PaxHeat.PublishEngine(kv, r, now);
            if (DebugLog.On && slots && (double.IsNaN(h.LogT) || now - h.LogT >= 60.0 || now < h.LogT)) { h.LogT = now; Dbg.HeaterCar(car.id, now, ready, r.HeatWhy, draw, w, nw, f, nf, atStop); }   // 1.6.2: one line a game minute
        }

        // The slot is written when the unwritten change reaches a quarter gallon, or the tank reaches empty or full (the nearest: the tender's Pending steps); returns the change left unwritten.
        // `have` is what the slot holds now, `want` what it should hold.
        private static double Write(Car car, int slot, string loadId, float have, double want, double cap)
        {
            double delta = want - have;
            bool edge = (want <= Heater.EmptyGal) != (have <= Heater.EmptyGal) || (want >= cap - 1e-6) != (have >= cap - 1e-6);
            if (Math.Abs(delta) < Pending.WaterStep && !edge) return delta;
            if (Math.Abs(delta) > 0.0) car.SetLoadInfo(slot, new CarLoadInfo(loadId, (float)Math.Max(0.0, Math.Min(cap, want))));
            return 0.0;
        }

        // The host's answer to the heat switch (Requests.HeatOn / HeatOff, the car's request key): the car's own saved "th", seen by every player. Any other code is not for this car.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Take(Car car, int code)
        {
            if (!StateManager.IsHost) return Requests.WhyRefused;
            if (!Cfg.Now.On) return Requests.WhyModOff;
            if (code != Requests.HeatOn && code != Requests.HeatOff) return Requests.WhyWrongEngine;
            bool off = code == Requests.HeatOff;
            if (State.ReadHeatOff(car.KeyValueObject) == off) return Requests.WhySame;
            State.WriteHeatOff(car.KeyValueObject, off);
            if (DebugLog.On) Dbg.HeatSwitch(car.id, off);
            return Requests.WhyApplied;
        }

        // The car window's Steam, Water and Fuel rows (row 0, 1, 2; 1.4.2: split from the one Generator row): the host's own figures, a client's from the host's saved ones; the tanks from the slots on every machine.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string RowText(Car car, int row)
        {
            double now = TimeWeather.Now.TotalSeconds;
            if (StateManager.IsHost && !HeatTable.On(now)) return row == 0 ? "Passenger heat is off" : "";
            Figure(car, out double lb, out double gal, out int cars, out double cap, out int shortCars, out int why, out double water, out double waterCap, out double fuel, out double fuelCap);
            Heater.Rows(lb, gal, cap, Heater.CapLbH, shortCars, why, cars > 0, water, waterCap, fuel, fuelCap, out string steam, out string waterRow, out string fuelRow);
            return row == 0 ? steam : row == 1 ? waterRow : row == 2 && StateManager.IsHost && PlatformFuel.IsFilling(car) ? fuelRow + Text.FillingWord : fuelRow;   // 1.5.0: ", filling" on the host while a stand pumps into it
        }

        // The car's figures as the row and the feed read them (the host's record, a client's saved key); the tanks as the slots hold them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Figure(Car car, out double lb, out double gal, out int cars, out double cap, out int shortCars, out int why,
                                    out double water, out double waterCap, out double fuel, out double fuelCap)
        {
            PaxHeat.Figures(car, out lb, out gal, out cars, out cap, out shortCars, out why);
            Recs.TryGetValue(car, out HeaterRec h);
            int ws = h != null && h.WaterSlot >= 0 ? h.WaterSlot : Steam.SlotFor(car, Heater.WaterLoad), fs = h != null && h.FuelSlot >= 0 ? h.FuelSlot : Steam.SlotFor(car, Heater.FuelLoad);
            List<LoadSlot> slots = car.Definition.LoadSlots;
            waterCap = ws >= 0 ? slots[ws].MaximumCapacity : 0.0; fuelCap = fs >= 0 ? slots[fs].MaximumCapacity : 0.0;
            water = Steam.LoadAt(car, Heater.WaterLoad, ws, out int _) + (h != null ? h.PendWater : 0.0);
            fuel = Steam.LoadAt(car, Heater.FuelLoad, fs, out int _) + (h != null ? h.PendFuel : 0.0);
            water = Math.Max(0.0, Math.Min(waterCap, water)); fuel = Math.Max(0.0, fuel);
        }

        // Every heater car in the world, sorted by id, for the feed
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Cars(TrainController tc, List<Car> into)
        {
            foreach (Car car in tc.Cars) if (IsHeater(car)) into.Add(car);
            into.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
        }
    }
}
