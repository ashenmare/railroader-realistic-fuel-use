using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Ops;

namespace RealisticFuelUse
{
    // Passenger steam heat, the part that touches no game type: the weather table's file and whether Passenger Classes is installed. The rules are Heat in src/Logic.cs.
    internal static class HeatTable
    {
        internal static string Dir;   // the mod's folder, set at mod load
        internal const string FolderName = "Weather", FileName = "Cullowhee-daily-1940-1959.csv";
        private static bool _tried;
        private static bool _pcFound, _pcAsked;
        private static bool _pcSteam = true, _pcSteamRead, _pcReading;   // Passenger Classes' Steam heat switch as last read (a missing key counts as on); whether it was read; a read is under way
        private static long _pcSteamAtTicks;
        // The gap between two reads of Passenger Classes' feed while the setting is Auto and it is installed: a minute of real time. The read builds that feed's whole answer, so it is slow on purpose
        // (its switch is the player's, rarely moved); a test sets it to 0. PcReads counts them (the checks).
        internal static long PcReadGapTicks = 60 * Stopwatch.Frequency;
        internal static int PcReads;
        private const int PcApi = 1;   // the api of passenger-classes the key is read for (settings.steamHeat was added within api 1)
        private static long _pcAtTicks;
        // the gap between two looks at the feed list while Passenger Classes isn't there: five real minutes (the list is built each look, so it is asked rarely, never by the game clock); a test sets it to 0
        internal static long PcGapTicks = 300 * Stopwatch.Frequency;

        // Every latch here is a world load's to reset (statics outlive a mod-set change, and the next world may be on another map: the table goes too)
        internal static void ResetWorld() { _tried = false; _pcFound = false; _pcAsked = false; _pcSteam = true; _pcSteamRead = false; _pcReading = false; Heat.Clear(); Source = null; }

        // Where this world's table came from: "built-in Sylva area", or the pack's identifier and file (null before it is read)
        internal static string Source;
        internal const string BuiltInName = "built-in Sylva area";

        // The table, read once per world: the loaded map's pack file when it has one (Heat.MapFileName), else the mod's own folder. A pack file that can't be used is skipped with one warning and the
        // shipped table serves. False (and one warning) when even that can't be read: no passenger heat then.
        internal static bool Ensure()
        {
            if (Heat.Days > 0) return true;
            if (_tried) return false;
            _tried = true;
            try { return LoadWeather(); }
            catch (Exception e)
            {
                Main.Log?.Warning("Realistic Steam and Fuel Use: passenger heat is off and the boiler works at 70 F, the weather table couldn't be read: " + PathClean.CleanText(e.Message));
                return false;
            }
        }

        // The packs the loaded map comes from, as (identifier, path of their weather file), this mod's own folder left out. Empty when the game's map members aren't as this code expects.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<KeyValuePair<string, string>> MapFiles()
        {
            var files = new List<KeyValuePair<string, string>>();
            if (!Reflect.MapPacksOk) { Main.Log?.Warning("Realistic Steam and Fuel Use: the game's map members aren't as expected, so a map pack's weather file is not read."); return files; }
            string own = SafeFull(Dir);
            foreach (KeyValuePair<string, string> pk in Packs.MapPackFolders())
            {
                if (own.Length > 0 && string.Equals(SafeFull(pk.Value), own, StringComparison.OrdinalIgnoreCase)) continue;
                files.Add(new KeyValuePair<string, string>(pk.Key, Path.Combine(pk.Value, Heat.MapFileName)));
            }
            return files;
        }

        private static string SafeFull(string p) { try { return string.IsNullOrEmpty(p) ? "" : Path.GetFullPath(p).TrimEnd('/', '\\'); } catch (Exception) { return p ?? ""; } }

        private static bool LoadWeather()
        {
            List<KeyValuePair<string, string>> files = null;
            try { files = MapFiles(); }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't look up the loaded map's pack, so its weather file is not read: " + PathClean.CleanText(e.Message)); }
            var ignored = new List<string>();
            int pick = Heat.PickMapFile(files, File.Exists, ignored);
            if (pick >= 0)
            {
                string pack = files[pick].Key, path = files[pick].Value, err;
                if (ignored.Count > 0)
                    Main.Log?.Warning("Realistic Steam and Fuel Use: more than one map pack has a " + Heat.MapFileName + ", the loaded map's own pack first: using " + PathClean.CleanText(pack) + "'s, ignoring " + PathClean.CleanText(string.Join(", ", ignored.ToArray())) + ".");
                bool ok;
                try { ok = Heat.Load(File.ReadAllText(path), out err); }
                catch (Exception e) { ok = false; err = PathClean.CleanText(e.Message); }
                if (ok)
                {
                    Source = pack + " " + Heat.MapFileName;
                    if (DebugLog.On) DebugLog.Event(Main.Id, "weather", "source", "map pack", "pack", pack, "file", path, "days", Heat.Days);
                    return true;
                }
                Main.Log?.Warning("Realistic Steam and Fuel Use: the weather file of " + PathClean.CleanText(pack) + " (" + Heat.MapFileName + ") isn't usable, " + PathClean.CleanText(err) + ". The built-in Sylva area weather is used.");
            }
            string builtIn = Path.Combine(Path.Combine(Dir ?? "", FolderName), FileName), why;
            if (!Heat.Load(File.ReadAllText(builtIn), out why)) throw new InvalidDataException("the weather table isn't in the expected form (" + why + ")");
            Source = BuiltInName;
            if (DebugLog.On) DebugLog.Event(Main.Id, "weather", "source", BuiltInName, "days", Heat.Days);
            return true;
        }

        // Passenger Classes is installed when its feed is on the shared feed list. It publishes at its own load, so a "no" is asked again, at most every five real minutes, and a
        // "yes" holds until the next world load. The list (never a read of the feed itself, which builds the whole answer) is looked at only while the answer is no.
        internal static bool PcInstalled(double now)
        {
            if (_pcFound) return true;
            long t = Stopwatch.GetTimestamp();
            if (_pcAsked && t - _pcAtTicks < PcGapTicks) return false;
            _pcAsked = true; _pcAtTicks = t;
            foreach (ModFeeds.FeedInfo f in ModFeeds.List())
                if (f.Id == Heat.PassengerClassesFeed) { _pcFound = true; break; }
            return _pcFound;
        }

        // Whether Passenger Classes' Steam heat switch is on. Read from its feed (settings.steamHeat) at most once a minute; a feed that can't be read, has no settings or no such key
        // (an older Passenger Classes) counts as on, as the heat was before the switch existed. Passenger Classes' own feed reads ours (its fare effect), which calls On again from inside
        // this read: that call gets the last answer (_pcReading), so the two never chase each other.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool PcSteamHeat()
        {
            if (_pcReading) return _pcSteam;
            long t = Stopwatch.GetTimestamp();
            if (_pcSteamRead && t >= _pcSteamAtTicks && t - _pcSteamAtTicks < PcReadGapTicks) return _pcSteam;
            _pcSteamRead = true; _pcSteamAtTicks = t; _pcReading = true; PcReads++;
            try { _pcSteam = SteamHeatOf(ModFeeds.Read(Heat.PassengerClassesFeed)); }
            catch (Exception) { _pcSteam = true; }
            finally { _pcReading = false; }
            return _pcSteam;
        }

        // The switch as an answer of the feed says it: settings.steamHeat when it is a bool, on in every other case
        internal static bool SteamHeatOf(object answer)
        {
            if (!ModFeeds.TryGet(answer, "settings", PcApi, out object st) || !(st is IDictionary<string, object> settings)) return true;
            return !ModFeeds.TryGetBool(settings, "steamHeat", PcApi, out bool on) || on;
        }

        // Off and On never ask Passenger Classes anything; only Auto looks (installed, then its switch)
        internal static bool On(double now)
        {
            Cfg c = Cfg.Now;
            if (!c.On || !Switch.Live) return false;
            string setting = Main.Settings.passengerHeat;
            bool pc = false, steam = false;
            if (Heat.IsAuto(setting)) { pc = PcInstalled(now); steam = pc && PcSteamHeat(); }
            return Heat.HeatOn(setting, pc, steam) && Ensure();
        }
    }

    // One passenger car's heat as its engine last worked it (host).
    internal sealed class HeatRow
    {
        internal double LbH, OutF;
        internal double Frac = 1.0, InsideF = double.NaN;   // the share of its ask the steam met (all engines together), and the temperature inside: the car's remembered one (CarTemp)
        internal int Trend;   // -1 cooling, 0 steady, 1 warming
        internal bool Station;   // heated by the station's steam line, not an engine (StationHeat): LbH 0, By null
        internal bool Shop;   // With Station, the steam is a repair track's (shop steam), not a platform's
        internal int Kind, Gen;
        internal string By;
        internal long Stamp;
    }

    // Passenger steam heat on the game's cars. Once a second, each engine that can heat (a steam engine with fire states and steam, a diesel with a fuel tank) walks its consist
    // and works out which steam-line cars it heats: Heat.Serve gives every car to the nearest able engine (a tie to the lower end), so every car has one payer. A steam engine's cars draw
    // steam as auxiliary steam (BalanceIn.AuxLb, Steam.Draws), paid in its coal and water by the Balance; a diesel's steam generator burns diesel in its Tick. Host only. The rows are what
    // the car window and the feed read; the engine's totals are saved for a client (HeatKey).
    // Car.CoupledTo(LogicalEnd) walks the consist, where the integration set's A end is lower in its element order for every car;
    // Car.CarType and Car.DefinitionInfo.Identifier (public) say what a car is; CarType.IsTender; CarOpsExtensions.IsPassengerCar;
    // TimeWeather.WeatherId (0 with no Enviro) and TimeWeather.Now.TotalSeconds (a double, GameDateTime: whole seconds from the game's start, Day x 24 + Hours as hours).
    // The game's own calendar (EnviroSynchronizer) reads Day and Hours from the float TotalHours, so near midnight in a late game its day can differ from this one's by about a minute.
    internal static class PaxHeat
    {
        internal const string HeatKey = "_ashenmare.realistic-fuel-use.heat";
        internal static int Writes;   // how many times an engine's heat key was written (the checks count them)
        private const int Max = 256;
        private const double StaleSeconds = 5.0;   // real seconds: a row whose engine stopped ticking is no longer shown as heated
        private const double PublishEvery = 10.0;

        private static readonly Car[] Cars = new Car[Max];
        private static readonly int[] Kind = new int[Max];
        private static readonly bool[] Able = new bool[Max], Served = new bool[Max], First = new bool[Max];   // First: Heater car first, a heater car that pays before any engine
        private static readonly double[] Psig = new double[Max], Share = new double[Max], Cap = new double[Max], Cond = new double[Max], Frac = new double[Max];
        // the cars' own temperatures (CarTemp, Thermal): what each car asks for this slice, what it asked the step through, and the sums over the slices of one step
        private static readonly double[] Need = new double[Max], QCar = new double[Max], AccLb = new double[Max], AccShare = new double[Max], AccFrac = new double[Max], AccWant = new double[Max], T0 = new double[Max];
        private static readonly CarRec[] RecArr = new CarRec[Max];
        private static readonly bool[] ServedAny = new bool[Max];
        internal static readonly Dictionary<object, HeatRow> Rows = new Dictionary<object, HeatRow>(RefEq.Instance);
        private static readonly Dictionary<object, int> KindCache = new Dictionary<object, int>(RefEq.Instance);
        private static double _outAt = double.NegativeInfinity, _outF = double.NaN;
        private static bool _rain;
        internal static bool Raining => _rain;
        internal static Func<int> Weather = GameWeather;   // a test's stand-in for the game's weather id

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GameWeather() { try { return TimeWeather.WeatherId; } catch (Exception) { return 0; } }

        internal static void ResetWorld()
        {
            Rows.Clear(); KindCache.Clear(); CarTemp.ResetWorld();
            _outAt = double.NegativeInfinity; _outF = double.NaN; _rain = false;
            HeatTable.ResetWorld();
            StationHeat.ResetWorld();
            StopWater.ResetWorld();
            HeaterCar.ResetWorld();
        }

        // The air now, F, kept a game minute (the weather id is read with it: it builds a list each call)
        internal static double Outside(double now, out bool rain)
        {
            if (!(now - _outAt < 60.0) || now < _outAt)
            {
                _outAt = now;
                _outF = Heat.OutsideF(now / 3600.0);
                _rain = Heat.IsRain(Weather());
            }
            rain = _rain;
            return _outF;
        }

        // What a car is for the heat (Heat.KindOf), once per definition
        internal static int KindOfCar(Car car)
        {
            if (car is BaseLocomotive) return Heat.None;
            object def = car.Definition;
            int k;
            if (KindCache.TryGetValue(def, out k)) return k;
            k = Heat.KindOf(car.CarType.ToString(), car.DefinitionInfo.Identifier, car.IsPassengerCar());
            KindCache[def] = k;
            return k;
        }

        // The consist as arrays, self in the middle at the returned index; the A side first (walked outward, then turned about), then self, then the B side
        private static int Walk(Car self, out int idx)
        {
            idx = 0;
            if ((object)self.set == null) { Cars[0] = self; return 1; }
            int na = 0;
            Car cur = self;
            while (na < Max / 2 - 1)
            {
                Car next = cur.CoupledTo(Car.LogicalEnd.A);
                if ((object)next == null || ReferenceEquals(next, self)) break;
                Cars[na++] = next; cur = next;
            }
            for (int i = 0, j = na - 1; i < j; i++, j--) { Car t = Cars[i]; Cars[i] = Cars[j]; Cars[j] = t; }
            Cars[na] = self; idx = na;
            int n = na + 1;
            cur = self;
            while (n < Max)
            {
                Car next = cur.CoupledTo(Car.LogicalEnd.B);
                if ((object)next == null || ReferenceEquals(next, self)) break;
                Cars[n++] = next; cur = next;
            }
            return n;
        }

        // Heater car first: on by default. The host's setting; a client never runs this step.
        internal static Func<bool> HeaterFirstSeam = null;   // the gate's seam
        private static bool HeaterFirst() => HeaterFirstSeam != null ? HeaterFirstSeam() : Main.Settings.heaterCarFirst && StateManager.IsHost;

        // An engine's state when it stops heating (or the mod stands down): its rows gone, its figures zero.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Release(Rec r)
        {
            r.HeatReady = false; r.HeatLbH = 0.0; r.HeatGalH = 0.0; r.HeatCars = 0; r.HeatFreeCars = 0; r.HeatShort = 0; r.HeatCap = 0.0;
            Car[] old = r.HeatServed;
            if (old == null) return;
            for (int i = 0; i < old.Length && old[i] != null; i++)
            {
                HeatRow row;
                if (Rows.TryGetValue(old[i], out row) && row.By == r.HeatId) Rows.Remove(old[i]);
                CarTemp.Dropped(old[i]);   // a car this engine let go of is saved as coasting from its last second
                old[i] = null;
            }
        }

        // Host, once a second for an engine, before its balance step (a steam engine) or after its fuel (a diesel). ready: this engine can heat now (the caller's verdict: fuel, steam,
        // not in bardo). psig: its line pressure. Sets r.HeatLbH (the steam its cars draw, line loss in), r.HeatCars, r.HeatOutF; the caller charges them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Step(Car self, Rec r, double now, double dt, double psig, bool ready, double cap = double.PositiveInfinity)
        {
            r.HeatPsig = psig;
            if (!ready || !HeatTable.On(now) || !(cap > 0.0))
            {
                Release(r);
                // a platform's cars are looked for even when no engine heats (a train left standing at a station with its engine dead keeps the station's 60 F), every half minute
                if (HeatTable.On(now)) { StationHeat.Refresh(now, StationHeat.SlowLookSeconds); StationHeat.Fill(now); }   // Release took this engine's rows off; the station's rows go back on the cars it let go at a platform
                return;
            }
            r.HeatCap = cap;
            double cutFactor = r.HeatCutF;   // A steam engine's heat is cut back for the grade (Steam.cs sets it before this step; 1 for a diesel and any engine that is not cut)
            double outF = Outside(now, out bool rain);
            if (double.IsNaN(outF)) { Release(r); return; }
            // the air this step is worked at: now's for a second's step, the span's mean for a long one (Heat.MeanOutsideF); the rows and the window show the air as it is
            double workF = outF;
            double span = Clock.FireStep(dt);
            if (span > Heat.LongStepSeconds) { workF = Heat.MeanOutsideF(now / 3600.0, span); if (double.IsNaN(workF)) { Release(r); return; } }
            r.HeatReady = true;
            r.HeatId = self.id;
            StationHeat.Refresh(now);   // engine step
            int n = Walk(self, out int idx);
            bool heaterFirst = HeaterFirst();   // The host's setting (this step runs on the host only)
            double start = now - span;
            bool anyFresh = false;
            for (int i = 0; i < n; i++)
            {
                Car car = Cars[i];
                Kind[i] = 0; Able[i] = false; First[i] = false; Psig[i] = 0.0; Cap[i] = double.PositiveInfinity; Cond[i] = 1.0; RecArr[i] = null;
                if (i == idx) { Able[i] = true; Psig[i] = psig; Cap[i] = cap; First[i] = heaterFirst && !(car is BaseLocomotive); continue; }   // the car that asks, if it is no locomotive, is a heater car
                if (car is BaseLocomotive bl)
                {
                    Rec o = Steam.Find(bl);
                    if (o != null && o.HeatReady) { Able[i] = true; Psig[i] = o.HeatPsig; Cap[i] = o.HeatCap; }
                    continue;
                }
                // A steam heater car in the consist is a source like an engine (its own record, HeaterCar.Step); it is no car on the steam line itself (Heat.None)
                if (HeaterCar.TryAble(car, out double hp, out double hc)) { Able[i] = true; Psig[i] = hp; Cap[i] = hc; First[i] = heaterFirst; continue; }
                Kind[i] = KindOfCar(car);
                // A car at a station platform is served by its engine like any car (skipping it would let the coaches cool toward the station's 60 F floor while the engine
                // stood by); the station's steam is the floor under it (rec.Station, Thermal.Advance): free up to 60 F, and it holds the car there when no engine's steam does
                if (Kind[i] > Heat.None)
                {
                    Cond[i] = car.Condition;   // a worn car needs more steam (Heat.WearFactor)
                    // every steam-line car of the consist has its remembered temperature, brought to the start of this step with nobody heating it
                    CarRec rec = CarTemp.Get(car, now, start, outF, StationHeat.Has(car));
                    CarTemp.CatchUp(car, rec, Kind[i], start, true);
                    RecArr[i] = rec;
                    bool fresh = rec.At < now - 1e-6;
                    T0[i] = fresh ? rec.T : double.NaN;
                    if (fresh) anyFresh = true;
                }
            }
            // the step in slices when it is long (a sleep or a skip): each slice asks, is served and warms the cars, so a cold car is charged its warm-up where it happened, not for the whole skip
            int slices = !anyFresh || span <= Heat.LongStepSeconds ? 1 : (int)Math.Min((double)Thermal.MaxHeatSlices, Math.Ceiling(span / Thermal.HeatSliceSeconds));
            double len = span / slices, w = len > 0.0 ? len : 1.0, wtotal = w * slices;
            for (int i = 0; i < n; i++) { AccLb[i] = 0.0; AccShare[i] = 0.0; AccFrac[i] = 0.0; AccWant[i] = 0.0; ServedAny[i] = false; }
            int shortCars = 0;
            double cutCap = cap;   // This engine's ceiling in this solve, the cut one when the heat is cut: what another engine reading r.HeatCap sees, so both solve the same split
            for (int sl = 0; sl < slices; sl++)
            {
                double sStart = start + sl * len, sEnd = sl == slices - 1 ? now : sStart + len;
                double air = slices == 1 ? workF : Heat.OutsideF((sStart + len / 2.0) / 3600.0);
                if (double.IsNaN(air)) air = workF;
                for (int i = 0; i < n; i++)
                {
                    CarRec rec = RecArr[i];
                    if (rec == null) { Need[i] = -1.0; continue; }
                    if (rec.At >= sEnd - 1e-6 && rec.WantAt == now) { Need[i] = rec.WantLine; QCar[i] = double.NaN; continue; }   // a car an engine already worked at this second: that engine's ask
                    double wear = Heat.WearFactor(Cond[i]), floor = rec.Station ? Thermal.StationHoldF : double.NaN, sec = Math.Max(len, 1.0);
                    Thermal.Advance(rec.T, Kind[i], air, rain, wear, double.PositiveInfinity, floor, sec, out double _, out double steam, out double _, out double _);
                    QCar[i] = steam / (sec / 3600.0);
                    Need[i] = (QCar[i] + Thermal.KitchenLbH(Kind[i], air, wear)) * (1.0 + Heat.LineLoss);
                }
                Heat.Serve(Kind, Able, Psig, Cap, Cond, n, idx, air, rain, Share, Served, Frac, out int sh, Need, First);
                if (cutFactor < 1.0)
                {
                    // The train line yields to traction (HeatCut): this engine gives the cut factor of what it would have given, nearest cars first, the rest left to another able engine or to the cold
                    double ask = 0.0;
                    for (int i = 0; i < n; i++) if (Served[i]) ask += Share[i];
                    // never exactly 0: a ceiling of 0 ends the solve with no share for anyone (Heat.Serve), and the cars the other engine serves would read 0 here
                    cutCap = Math.Max(1e-9, Math.Min(cap, Math.Max(0.0, cutFactor) * ask));
                    Cap[idx] = cutCap;
                    Heat.Serve(Kind, Able, Psig, Cap, Cond, n, idx, air, rain, Share, Served, Frac, out sh, Need, First);
                    Cap[idx] = cap;
                }
                shortCars = sh;
                for (int i = 0; i < n; i++)
                {
                    CarRec rec = RecArr[i];
                    if (rec == null) continue;
                    if (rec.At < sEnd - 1e-6 && !double.IsNaN(QCar[i]))
                    {
                        double wear = Heat.WearFactor(Cond[i]), floor = rec.Station ? Thermal.StationHoldF : double.NaN;
                        double avail = Frac[i] >= 1.0 - 1e-9 ? double.PositiveInfinity : Frac[i] * QCar[i];
                        Thermal.Advance(rec.T, Kind[i], air, rain, wear, avail, floor, sEnd - Math.Max(rec.At, sStart), out double t1, out double st, out double cs, out double hs);
                        rec.T = t1; rec.CompS += cs; rec.HeldS += hs; rec.At = sEnd; rec.Held = st > 0.0 || hs > 0.0;
                    }
                    AccLb[i] += Frac[i] * Need[i] * w; AccShare[i] += Share[i] * w; AccFrac[i] += Frac[i] * w; AccWant[i] += Need[i] * w;
                    if (Served[i]) ServedAny[i] = true;
                }
            }
            int heated = 0, free = 0;
            for (int i = 0; i < n; i++)
            {
                Share[i] = AccShare[i] / wtotal; Frac[i] = AccFrac[i] / wtotal; Served[i] = ServedAny[i];
                CarRec rec = RecArr[i];
                // A platform car this engine gives nothing to (the station is still warming it up to 60 F, free) is the station's, not the engine's
                // It still counts for the diesel's idle-stop hold while it is under its 70 F (the engine would take it there once the station has brought it to 60 F), never as a car the engine pays for
                if (Served[i] && rec != null && rec.Station && AccLb[i] < 1e-9) { Served[i] = false; if (rec.T < Thermal.TargetF - 1e-9) free++; }
                if (Served[i]) heated++;
                if (rec == null) continue;
                if (rec.WantAt != now) { rec.WantLine = AccWant[i] / wtotal; rec.WantAt = now; }
                if (span > 0.0 && !double.IsNaN(T0[i]) && rec.At >= now - 1e-6) rec.Trend = CarTemp.TrendOf(rec.T - T0[i], span, rec.Trend);
                CarTemp.Flush(Cars[i], rec);
            }
            r.HeatShort = shortCars;
            if (!(cutFactor >= 1.0)) r.HeatCap = cutCap;
            int gen = ++r.HeatGen;
            if (r.HeatServed == null || r.HeatServed.Length < heated)
            {
                Car[] grown = new Car[Math.Max(16, 2 * heated)];
                if (r.HeatServed != null) Array.Copy(r.HeatServed, grown, Math.Min(r.HeatCars, r.HeatServed.Length));
                r.HeatServed = grown; r.HeatServedNext = new Car[grown.Length];
            }
            long stamp = Stopwatch.GetTimestamp();
            double total = 0.0;
            int k = 0;
            Car[] old = r.HeatServed;
            int oldCount = r.HeatCars;
            // the cars it serves now: a row each. (Release keeps the list's cars at the front, no gaps.)
            Car[] now2 = r.HeatServedNext;
            for (int i = 0; i < n; i++)
            {
                if (!Served[i]) continue;
                HeatRow row;
                if (!Rows.TryGetValue(Cars[i], out row)) Rows[Cars[i]] = row = new HeatRow();
                // the row is the whole car's: every engine that serves it writes the same total and the same share (the solve is the whole consist's), the last writer's id is its payer
                row.LbH = AccLb[i] / wtotal; row.OutF = outF; row.Kind = Kind[i]; row.By = r.HeatId; row.Station = false; row.Shop = false; row.Gen = gen; row.Stamp = stamp;
                row.Frac = Frac[i]; row.InsideF = RecArr[i].T; row.Trend = RecArr[i].Trend;
                total += Share[i];
                now2[k++] = Cars[i];
            }
            // cars it served the second before and doesn't now (uncoupled, out of reach, another engine's): their rows go, unless that engine has taken the row over
            for (int i = 0; i < oldCount && i < old.Length; i++)
            {
                HeatRow row;
                if (old[i] != null && Rows.TryGetValue(old[i], out row) && row.By == r.HeatId && row.Gen != gen) Rows.Remove(old[i]);
            }
            Array.Clear(old, 0, old.Length);
            Array.Copy(now2, old, k);
            Array.Clear(now2, 0, now2.Length);
            r.HeatCars = k;
            r.HeatFreeCars = free;
            r.HeatLbH = total < 1e-6 ? 0.0 : total;
            r.HeatOutF = outF;
            if (DebugLog.On && (double.IsNaN(r.HeatLogT) || now - r.HeatLogT >= 60.0 || now < r.HeatLogT)) { r.HeatLogT = now; Dbg.Heat(self.id, r, now, psig, cap); }   // one line a game minute for each engine or heater car that serves cars
            StationHeat.Fill(now);   // A platform car this engine does not serve now is the station's again, with no second without a row
        }

        // Is this row current (its engine ticked within the last few real seconds)?
        private static bool Fresh(HeatRow row) => Stopwatch.GetTimestamp() - row.Stamp < StaleSeconds * Stopwatch.Frequency;

        // The row of a car, or null when no engine heats it now
        internal static HeatRow RowOf(Car car) => Rows.TryGetValue(car, out HeatRow row) && Fresh(row) ? row : null;
        internal static bool IsFresh(HeatRow row) => Fresh(row);

        // The car window's tab: a car with a steam line, with the heat on, on the host (the rows are the host's)
        // (a client has it too when the host saved the car's temperature: CarTemp.Key)
        internal static bool HasTab(Car car) => KindOfCar(car) > Heat.None && (StateManager.IsHost ? HeatTable.On(TimeWeather.Now.TotalSeconds) : !car.KeyValueObject[CarTemp.Key].IsNull);

        // The car window's row text
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string CarText(Car car)
        {
            if (!StateManager.IsHost)
                return CarTemp.ReadKey(car, out double kt, out double _, out bool _, out int kd) ? Text.CarHeatSaved(kt, kd) : "";
            double now = TimeWeather.Now.TotalSeconds;
            if (!HeatTable.On(now)) return "";
            StationHeat.Refresh(now);   // car window
            HeatRow row = RowOf(car);
            double outF = row != null ? row.OutF : Outside(now, out bool _);
            CarTemp.Peek(car, KindOfCar(car), now, outF, out double t, out double _, out int trend);
            return Text.CarHeat(outF, row != null, row != null ? row.LbH : 0.0, row != null && row.Station, row != null ? row.Frac : 1.0, t, trend, row != null && row.Shop);
        }

        // Host: the engine's totals for a client, written when the shown figure changes (and at most every ten game seconds), like the draw. the generator's ceiling and the cars
        // short (diesel) and why nothing is heated (the switch, an empty tank) go with them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PublishEngine(IKeyValueProperties kv, Rec r, double now)
        {
            if (Network.Multiplayer.HostingState == Network.HostingState.Closed)
            {
                r.ShownHeat = r.ShownHeatGal = -1; r.ShownHeatCars = -1; r.ShownHeatAt = double.NegativeInfinity; r.ShownHeatCap = -1; r.ShownHeatShort = -1; r.ShownHeatWhy = -1;
                return;
            }
            double sl = State.Shown(r.HeatLbH), sg = State.Shown(r.HeatGalH);
            double sc = r.HeatReady && !double.IsInfinity(r.HeatCap) ? Math.Round(r.HeatCap) : 0.0;
            if (sl == r.ShownHeat && sg == r.ShownHeatGal && r.HeatCars == r.ShownHeatCars && sc == r.ShownHeatCap && r.HeatShort == r.ShownHeatShort && r.HeatWhy == r.ShownHeatWhy) return;
            if (now - r.ShownHeatAt < PublishEvery && now >= r.ShownHeatAt) return;
            r.ShownHeat = sl; r.ShownHeatGal = sg; r.ShownHeatCars = r.HeatCars; r.ShownHeatAt = now; r.ShownHeatCap = sc; r.ShownHeatShort = r.HeatShort; r.ShownHeatWhy = r.HeatWhy;
            // nothing to show: the key is cleared only if it holds something (heat just went off, or a save carried it), so an engine that never heated, or a mod with the heat off, writes nothing
            if (r.HeatCars == 0 && sl <= 0 && sg <= 0 && r.HeatWhy == Heat.WhyNone) { if (!kv[HeatKey].IsNull) { kv[HeatKey] = Value.Null(); Writes++; } return; }
            var d = new Dictionary<string, Value> { { "l", Value.Float((float)sl) }, { "n", Value.Int(r.HeatCars) } };
            if (sg > 0) d["g"] = Value.Float((float)sg);
            if (sc > 0) d["c"] = Value.Float((float)sc);
            if (r.HeatShort > 0) d["s"] = Value.Int(r.HeatShort);
            if (r.HeatWhy != Heat.WhyNone) d["y"] = Value.Int(r.HeatWhy);
            kv[HeatKey] = Value.Dictionary(d); Writes++;
        }

        // An engine's figures for its tab: the host's own, a client's from the host's write. False on a client with no key (nothing heated, or the host has the heat off).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Figures(Car loco, out double lbH, out double galH, out int cars) => Figures(loco, out lbH, out galH, out cars, out double _, out int _, out int _);

        // with the generator's ceiling now (0: none), the cars short and the why (Heat.Why*)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Figures(Car loco, out double lbH, out double galH, out int cars, out double cap, out int shortCars, out int why)
        {
            lbH = galH = cap = 0.0; cars = shortCars = why = 0;
            if (StateManager.IsHost)
            {
                Rec r = loco is BaseLocomotive bl ? Steam.Find(bl) : HeaterCar.RecOf(loco);   // A steam heater car keeps its own record
                if (r == null) return false;
                lbH = r.HeatLbH; galH = r.HeatGalH; cars = r.HeatCars; shortCars = r.HeatShort; why = r.HeatWhy;
                cap = r.HeatReady && !double.IsInfinity(r.HeatCap) ? r.HeatCap : 0.0;
                return r.HeatReady || why != Heat.WhyNone;
            }
            Value v = loco.KeyValueObject[HeatKey];
            if (v.Type != KeyValue.Runtime.ValueType.Dictionary) return false;
            var d = v.DictionaryValue;
            Value x;
            if (d.TryGetValue("l", out x) && (x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int)) lbH = x.FloatValue;
            if (d.TryGetValue("g", out x) && (x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int)) galH = x.FloatValue;
            if (d.TryGetValue("c", out x) && (x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int)) cap = x.FloatValue;
            if (d.TryGetValue("n", out x) && x.Type == KeyValue.Runtime.ValueType.Int) cars = x.IntValue;
            if (d.TryGetValue("s", out x) && x.Type == KeyValue.Runtime.ValueType.Int) shortCars = x.IntValue;
            if (d.TryGetValue("y", out x) && x.Type == KeyValue.Runtime.ValueType.Int) why = x.IntValue;
            return true;
        }

        // Whether a passenger car is coupled to the engine, anywhere in its cut: the game's own test (CarOpsExtensions.IsPassengerCar: a load slot that requires "rr/passengers")
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool CutHasPassengers(Car engine)
        {
            try
            {
                if (engine.set == null) return false;
                foreach (Car c in engine.EnumerateCoupled()) if (!ReferenceEquals(c, engine) && c.IsPassengerCar()) return true;
            }
            catch (Exception) { }
            return false;
        }

        // Whether the engine's tab has the heat row: the host with the heat on (the engine able to heat or not), a client when the host has written figures for it
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ShowRow(BaseLocomotive loco)
        {
            if (StateManager.IsHost) return HeatTable.On(TimeWeather.Now.TotalSeconds);
            return loco.KeyValueObject[HeatKey].Type == KeyValue.Runtime.ValueType.Dictionary;
        }

        // The feed's per-car list: every steam-line car, sorted by id, with the heat as the engines last worked it (the host's; a client has no rows, so the list is empty there).
        private static readonly Comparison<object> ById = (a, b) => string.CompareOrdinal((string)((Dictionary<string, object>)a)["id"], (string)((Dictionary<string, object>)b)["id"]);

        // The feed's list of steam-line cars, sorted by id. The list and each car's entry are the answer (new each call, as the feed's contract says); nothing else is built: no car list,
        // no sort closure.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static List<object> FeedCars(TrainController tc, double now)
        {
            var list = new List<object>();
            if (!StateManager.IsHost || !HeatTable.On(now)) return list;
            double outF = Outside(now, out bool _);
            StationHeat.Refresh(now);   // feed list
            foreach (Car car in tc.Cars) if (KindOfCar(car) > Heat.None) list.Add(FeedReader.CarEntry(car, outF, now));
            list.Sort(ById);
            return list;
        }


    }

    // Station steam on the game's cars (the rule and the list: StationSteam in src/Logic.cs). Once a game second at most, whoever asks first (an engine's step, the car window, the feed), the cars standing at
    // a listed station's platform are found: a steam-line car stopped on one of the stop's spans for 10 game seconds, and every steam-line car coupled to it, as the game's own PassengerStop.FindCars
    // finds a stop's cars. Each is flagged as at a platform (CarRec.Station: its floor is 60 F) and gets a row (Station, no engine, 0 lb an hour) unless an able engine serves it:
    // An engine heats a platform car as on the road toward 70 F and the station's steam is only the floor under it (free up to 60 F, and holding the car there when no engine's steam does); the
    // engine pays for the steam it puts in. A car standing at a repair track (the game's RepairTrack component, any pack's) is held the same way, as shop steam (ShopSource, HeatRow.Shop). A car that moves off loses its flag and its station row at the next look. The heat must be on (the callers ask first). Host only in effect: rows are the host's.
    // OpsController.Shared.AllPassengerStops, PassengerStop.identifier (the component key) and Spans;
    // TrainController.GetCarsOnSpan(TrackSpan, List<Car>, int) is public and fills the list with the cars overlapping the span; Car.IsStopped(float) is
    // StoppedDuration >= duration in game seconds. Breaks if wrong: no station is found and every car is heated by its engine as before (a failure is caught, logged once, and stands the station
    // steam down until the next world).
    internal static class StationHeat
    {
        private static readonly HashSet<object> At = new HashSet<object>(RefEq.Instance), Shops = new HashSet<object>(RefEq.Instance);   // Shops: the cars of At that stand at a repair track
        private static readonly List<Car> Seeds = new List<Car>(), ShopSeeds = new List<Car>(), Prev = new List<Car>(), Tmp = new List<Car>();
        private static double _at = double.NegativeInfinity;
        private static long _atTicks;
        private static bool _off;
        private static PassengerStop[] _ops;
        private static List<Track.TrackSpan> _spans = new List<Track.TrackSpan>(), _shopSpans = new List<Track.TrackSpan>();
        private static IndustryComponent[] _comps;
        internal static int Looks;   // how many times the platforms were looked at (the checks count them)
        internal const double SlowLookSeconds = 30.0;   // the look an engine that heats nothing asks for
        // the cars stopped on a station's spans: the game's by default; a test sets its own
        internal static Action<List<Car>> SeedSource = GameSeeds;
        // The cars stopped on a repair track's spans (the game's RepairTrack component, any pack's): the game's by default; a test sets its own
        internal static Action<List<Car>> ShopSource = GameShopSeeds;

        internal static void ResetWorld() { At.Clear(); Shops.Clear(); Seeds.Clear(); ShopSeeds.Clear(); Prev.Clear(); Tmp.Clear(); _at = double.NegativeInfinity; _off = false; _ops = null; _spans.Clear(); _comps = null; _shopSpans.Clear(); }

        internal static bool Has(Car car) => At.Contains(car);

        // The one stop test of every platform look (station and shop steam here, the water fill in StopWater, platform fueling in PlatformFuel): the car has stood still for the game's own
        // 10 seconds. Car.StoppedDuration is Time.fixedTime less the car's _velocityZeroTime; the seam is the gate's clock (Time.fixedTime is native).
        internal static Func<Car, float?> StoppedSeam = null;
        internal static bool Standing(Car car) => StationSteam.Heats(true, (StoppedSeam != null ? StoppedSeam(car) : car.StoppedDuration) ?? 0f);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Refresh(double now, double minGap = 1.0)
        {
            if (_off) return;
            long t = Stopwatch.GetTimestamp();
            if (now >= _at && now - _at < minGap && t - _atTicks >= 0 && t - _atTicks < 2 * Stopwatch.Frequency) return;
            _at = now; _atTicks = t; Looks++;
            try
            {
                double outF = PaxHeat.Outside(now, out bool _);
                Shops.Clear(); At.Clear(); Seeds.Clear(); ShopSeeds.Clear();
                if (!double.IsNaN(outF)) { SeedSource(Seeds); ShopSource(ShopSeeds); }
                for (int pass = 0; pass < 2; pass++)   // platforms first: a car at both (no such place) is the station's
                foreach (Car seed in pass == 0 ? Seeds : ShopSeeds)
                {
                    if (At.Contains(seed)) continue;
                    bool shop = pass == 1;
                    At.Add(seed); if (shop) Shops.Add(seed);
                    for (int side = 0; side < 2; side++)
                    {
                        Car cur = seed;
                        for (int k = 0; k < 255; k++)
                        {
                            Car next = cur.CoupledTo(side == 0 ? Car.LogicalEnd.A : Car.LogicalEnd.B);
                            if ((object)next == null || ReferenceEquals(next, seed)) break;
                            if (PaxHeat.KindOfCar(next) > Heat.None && At.Add(next) && shop) Shops.Add(next);
                            cur = next;
                        }
                    }
                }
                // a car's temperature is brought to now with its OLD state before the state changes (a car that left the platform coasted with the floor up to now, one that
                // arrived without it); then its flag is the new one
                for (int i = 0; i < Prev.Count; i++)
                    if (!At.Contains(Prev[i]) && CarTemp.Recs.TryGetValue(Prev[i], out CarRec was) && was.Station) { CarTemp.CatchUp(Prev[i], was, PaxHeat.KindOfCar(Prev[i]), now); was.Station = false; }
                foreach (object o in At)
                {
                    var car = (Car)o;
                    if (!CarTemp.Recs.TryGetValue(car, out CarRec cr)) CarTemp.Get(car, now, now, outF, true);
                    else if (!cr.Station) { CarTemp.CatchUp(car, cr, PaxHeat.KindOfCar(car), now); cr.Station = true; }
                }
                // rows: the cars at a platform now; a car that was and is not loses its row (if it is still the station's)
                for (int i = 0; i < Prev.Count; i++)
                    if (!At.Contains(Prev[i]) && PaxHeat.Rows.TryGetValue(Prev[i], out HeatRow old) && old.Station) PaxHeat.Rows.Remove(Prev[i]);
                Prev.Clear();
                if (double.IsNaN(outF)) { At.Clear(); Shops.Clear(); return; }
                foreach (object o in At) Prev.Add((Car)o);
                Fill(now);
            }
            catch (Exception e)
            {
                _off = true; At.Clear(); Shops.Clear();
                Main.WarnOnce("fail-station-steam", "Realistic Steam and Fuel Use: the station steam failed and is off until the next load (logged once): " + PathClean.CleanText(e.Message));
            }
        }

        // The station's row on each car at a platform that no engine serves now: a car an engine serves keeps that engine's row (an engine heats a platform car as on the road, the station's steam
        // is only its floor); the rest read as the station's (no engine, 0 lb an hour). Called by the platform look and by an engine's step after it has written its rows.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Fill(double now)
        {
            if (_off || At.Count == 0) return;
            try
            {
                double outF = PaxHeat.Outside(now, out bool _);
                if (double.IsNaN(outF)) return;
                long stamp = Stopwatch.GetTimestamp();
                foreach (object o in At)
                {
                    var car = (Car)o;
                    if (!PaxHeat.Rows.TryGetValue(car, out HeatRow row)) PaxHeat.Rows[car] = row = new HeatRow();
                    else if (!row.Station && PaxHeat.IsFresh(row)) continue;   // an engine's row, written this second or the last
                    int kind = PaxHeat.KindOfCar(car);
                    CarTemp.Peek(car, kind, now, outF, out double inside, out double _, out int trend);
                    row.LbH = 0.0; row.OutF = outF; row.Kind = kind; row.By = null; row.Station = true; row.Shop = Shops.Contains(car); row.Gen = 0; row.Stamp = stamp;
                    row.Frac = 1.0; row.InsideF = inside; row.Trend = trend;   // the station's line keeps it at 60 F, free
                }
            }
            catch (Exception e)
            {
                _off = true; At.Clear(); Shops.Clear();
                Main.WarnOnce("fail-station-steam", "Realistic Steam and Fuel Use: the station steam failed and is off until the next load (logged once): " + PathClean.CleanText(e.Message));
            }
        }

        // The game's cars: stopped steam-line cars on the listed stops' spans
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GameSeeds(List<Car> into)
        {
            OpsController ops = OpsController.Shared;
            TrainController tc = TrainController.Shared;
            if ((object)ops == null || (object)tc == null) return;
            PassengerStop[] all = ops.AllPassengerStops;
            if (!ReferenceEquals(all, _ops))
            {
                _ops = all; _spans.Clear();
                if (all != null)
                    foreach (PassengerStop ps in all)
                        if (ps != null && StationSteam.IsStop(ps.identifier) && ps.Spans != null) _spans.AddRange(ps.Spans);
            }
            for (int i = 0; i < _spans.Count; i++)
            {
                Tmp.Clear();
                tc.GetCarsOnSpan(_spans[i], Tmp);
                for (int k = 0; k < Tmp.Count; k++)
                {
                    Car car = Tmp[k];
                    if (Standing(car) && PaxHeat.KindOfCar(car) > Heat.None) into.Add(car);
                }
            }
            Tmp.Clear();
        }

        // Shop steam. The spans of every RepairTrack component of the loaded map (the game's own component, so a pack's repair track counts, Sylva Car Shops among them), found from
        // OpsController.AllIndustryComponents and kept until that array is rebuilt; a steam-line car stopped on one for the game's 10 seconds, as at a platform.
        // OpsController.AllIndustryComponents, IndustryComponent.trackSpans (the component's own spans, what the game's EnumerateCars asks for), RepairTrack.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GameShopSeeds(List<Car> into)
        {
            OpsController ops = OpsController.Shared;
            TrainController tc = TrainController.Shared;
            if ((object)ops == null || (object)tc == null) return;
            IndustryComponent[] all = ops.AllIndustryComponents;
            if (!ReferenceEquals(all, _comps))
            {
                _comps = all; _shopSpans.Clear();
                if (all != null)
                    foreach (IndustryComponent ic in all)
                        if (ic is RepairTrack && ic.trackSpans != null) _shopSpans.AddRange(ic.trackSpans);
            }
            for (int i = 0; i < _shopSpans.Count; i++)
            {
                Tmp.Clear();
                tc.GetCarsOnSpan(_shopSpans[i], Tmp);
                for (int k = 0; k < Tmp.Count; k++)
                {
                    Car car = Tmp[k];
                    if (Standing(car) && PaxHeat.KindOfCar(car) > Heat.None) into.Add(car);
                }
            }
            Tmp.Clear();
        }
    }

    // Trains standing at a passenger stop: where a diesel's generator tank is refilled. Once a game second at most, whoever asks first, the cars stopped on ANY passenger stop's
    // span for the game's own 10 seconds are found, and every car coupled to one (locomotives too), as the game's PassengerStop.FindCars finds a stop's cars; a diesel in that set is at a stop.
    // Unlike StationHeat (the five listed stations' steam lines) this is every stop, and any car, an engine's own included.
    // the same members as C111 (OpsController.Shared.AllPassengerStops, PassengerStop.Spans, TrainController.GetCarsOnSpan, Car.StoppedDuration), over every stop. Breaks if wrong:
    // no stop is found and the tank is never refilled (a failure is caught, logged once, and stands the refill down until the next world).
    internal static class StopWater
    {
        private static readonly HashSet<object> At = new HashSet<object>(RefEq.Instance);
        private static readonly List<Car> Seeds = new List<Car>(), Tmp = new List<Car>();
        private static double _lookAt = double.NegativeInfinity;
        private static long _lookTicks;
        private static bool _off;
        private static PassengerStop[] _ops;
        private static List<Track.TrackSpan> _spans = new List<Track.TrackSpan>();
        internal static int Looks;   // how many times the stops were looked at (the checks count them)
        // the cars stopped on a stop's spans: the game's by default; a test sets its own
        internal static Action<List<Car>> SeedSource = GameSeeds;

        internal static void ResetWorld() { At.Clear(); Seeds.Clear(); Tmp.Clear(); _lookAt = double.NegativeInfinity; _off = false; _ops = null; _spans.Clear(); }

        internal static bool Has(Car car) => At.Contains(car);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Refresh(double now)
        {
            if (_off) return;
            long t = Stopwatch.GetTimestamp();
            if (now >= _lookAt && now - _lookAt < 1.0 && t - _lookTicks >= 0 && t - _lookTicks < 2 * Stopwatch.Frequency) return;
            _lookAt = now; _lookTicks = t; Looks++;
            try
            {
                At.Clear(); Seeds.Clear();
                SeedSource(Seeds);
                foreach (Car seed in Seeds)
                {
                    if (At.Contains(seed)) continue;
                    At.Add(seed);
                    for (int way = 0; way < 2; way++)
                    {
                        Car cur = seed;
                        for (int k = 0; k < 255; k++)
                        {
                            Car next = cur.CoupledTo(way == 0 ? Car.LogicalEnd.A : Car.LogicalEnd.B);
                            if ((object)next == null || ReferenceEquals(next, seed)) break;
                            At.Add(next);
                            cur = next;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                _off = true; At.Clear();
                Main.WarnOnce("fail-stop-water", "Realistic Steam and Fuel Use: the generator water refill failed and is off until the next load (logged once): " + PathClean.CleanText(e.Message));
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GameSeeds(List<Car> into)
        {
            OpsController ops = OpsController.Shared;
            TrainController tc = TrainController.Shared;
            if ((object)ops == null || (object)tc == null) return;
            PassengerStop[] all = ops.AllPassengerStops;
            if (!ReferenceEquals(all, _ops))
            {
                _ops = all; _spans.Clear();
                if (all != null) foreach (PassengerStop ps in all) if (ps != null && ps.Spans != null) _spans.AddRange(ps.Spans);
            }
            for (int i = 0; i < _spans.Count; i++)
            {
                Tmp.Clear();
                tc.GetCarsOnSpan(_spans[i], Tmp);
                for (int k = 0; k < Tmp.Count; k++) if (StationHeat.Standing(Tmp[k])) into.Add(Tmp[k]);
            }
            Tmp.Clear();
        }
    }
}
