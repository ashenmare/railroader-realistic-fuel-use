using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using KeyValue.Runtime;
using Model;

namespace RealisticFuelUse
{
    // One passenger car's remembered inside temperature (the rule is Thermal in src/Logic.cs). The HOST decides: an engine's heat step (PaxHeat.Step) advances every steam-line car of the
    // consist it walks, once per game second at most (a second engine at the same second reads what the first did), and a car nobody is working loses its heat when it is next looked at, worked out
    // from the game second its record was last advanced to (a coast, exact in closed form, Thermal.Coast). The temperature is saved with the car in its own key; a client reads that key.
    // Car.KeyValueObject's "_" keys are host-write-only and replicate (see State's note on host-only keys); a car's key-value data is saved with the car. The key holds { t: Float F, a: Int the game second t is
    // as of, h: Bool the car was under steam or the station's floor then, d: Int -1 cooling, 0 steady, 1 warming }. A write of an equal value sends nothing. Breaks if wrong: a client reads no
    // temperature (it shows none), and a save does not keep it (a loaded car starts at 60 F, or the air if warmer).
    internal sealed class CarRec
    {
        internal double T, At, CompS, HeldS;        // the temperature as of game second At, the integral of Thermal.Comfort over its life (seconds, not saved), the seconds under steam or floor (not saved)
        internal bool Station;                      // at a listed station's platform as last looked at (StationHeat)
        internal bool Held;                         // under steam or the floor at its last advance
        internal int Trend;                         // -1 cooling, 0 steady, 1 warming at its last advance
        internal double WantLine, WantAt = double.NegativeInfinity;   // the steam an hour (line loss in) its last step asked for, and the game second: a second engine at that second serves from it
        internal double WrittenT = double.NaN; internal int WrittenTrend; internal bool WrittenHeld;
    }

    internal static class CarTemp
    {
        internal const string Key = "_ashenmare.realistic-fuel-use.ct";
        internal static readonly Dictionary<object, CarRec> Recs = new Dictionary<object, CarRec>(RefEq.Instance);
        internal static int Writes;   // how many times a car's key was written (the checks count them)
        // a test's stand-in for where a car with no saved temperature starts: null is the rule (Start)
        internal static Func<double, bool, double> StartAt = null;

        internal static void ResetWorld() { Recs.Clear(); }

        internal static double Start(double outF, bool station)
        {
            if (StartAt != null) return StartAt(outF, station);
            // A car seen for the first time with no saved temperature (every car of a save made before the memory, a car new to the world: no mark tells those apart, a coach has no arrival mark) starts at the
            // yard hold, 60 F, or the air when that is warmer, wherever it stands: not at the air, which put every coach of a first load cold
            return double.IsNaN(outF) || outF < Thermal.StationHoldF ? Thermal.StationHoldF : outF;
        }

        // A car's record: made on the host from its saved key, or (none) from Start (60 F, or the air if warmer), written to the key at once. `at` is the game second a new record starts at.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static CarRec Get(Car car, double now, double at, double outF, bool station)
        {
            if (Recs.TryGetValue(car, out CarRec r)) return r;
            r = new CarRec { Station = station };
            if (ReadKey(car, out double t, out double a, out bool held, out int d))
            {
                // a car saved under steam was at that temperature when saved (the world's clock stands while saved); one saved coasting coasts from the second saved
                r.T = t; r.At = held ? at : Math.Min(a, at); r.Trend = d; r.Held = held;   // (held: the key still says so until an engine works it or lets it go)
                r.WrittenT = t; r.WrittenTrend = d; r.WrittenHeld = held;
            }
            else
            {
                r.T = Start(outF, station); r.At = at;
                Recs[car] = r;
                Flush(car, r, true);   // The first sight is written once (host only: every caller is), so the next load reads this key and does not start the car over
                return r;
            }
            Recs[car] = r;
            return r;
        }

        // The saved key: false when there is none or it is not of that shape.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadKey(Car car, out double t, out double at, out bool held, out int trend)
        {
            t = double.NaN; at = 0.0; held = false; trend = 0;
            Value v = car.KeyValueObject[Key];
            if (v.Type != KeyValue.Runtime.ValueType.Dictionary) return false;
            var d = v.DictionaryValue;
            if (!d.TryGetValue("t", out Value x) || !(x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int)) return false;
            t = x.FloatValue;
            if (double.IsNaN(t) || double.IsInfinity(t) || t < -120.0 || t > 200.0) return false;
            if (d.TryGetValue("a", out x) && x.Type == KeyValue.Runtime.ValueType.Int) at = x.IntValue;
            if (d.TryGetValue("h", out x) && x.Type == KeyValue.Runtime.ValueType.Bool) held = x.BoolValue;
            if (d.TryGetValue("d", out x) && x.Type == KeyValue.Runtime.ValueType.Int) trend = Math.Max(-1, Math.Min(1, x.IntValue));
            return true;
        }

        // Host: the key, written when the temperature has moved a whole degree from what was written, the held state changed, or the trend turned after the temperature had moved (a car reaching 70 F). Never from a read (but the one first-sight write in Get).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Flush(Car car, CarRec r, bool force = false)
        {
            if (!force && !double.IsNaN(r.WrittenT) && Math.Abs(r.T - r.WrittenT) < 1.0 && r.Held == r.WrittenHeld && (r.Trend == r.WrittenTrend || Math.Abs(r.T - r.WrittenT) < 0.05)) return;   // a whole degree, a held change, or the trend turning after the temperature has moved (reaching 70 F)
            car.KeyValueObject[Key] = Value.Dictionary(new Dictionary<string, Value>
            {
                { "t", Value.Float((float)Math.Round(r.T, 2)) }, { "a", Value.Int((int)Math.Max(0.0, Math.Min(int.MaxValue, Math.Floor(r.At)))) },
                { "h", Value.Bool(r.Held) }, { "d", Value.Int(r.Trend) },
            });
            r.WrittenT = r.T; r.WrittenTrend = r.Trend; r.WrittenHeld = r.Held; Writes++;
        }

        // A car an engine let go of (or stopped serving): its saved state says it is coasting from its last advance.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Dropped(Car car)
        {
            if (!Recs.TryGetValue(car, out CarRec r) || !r.Held) return;
            r.Held = false; r.Trend = 0;
            Flush(car, r, true);
        }

        internal static double Wear(Car car) => Heat.WearFactor(car.Condition);

        // The record brought to `to` with nobody heating it (the station's floor if it stands at a platform): the lazy loss of a car nobody worked. Host only (it moves the record).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void CatchUp(Car car, CarRec r, int kind, double to, bool write = false)
        {
            if (!(to > r.At)) return;
            double t = r.T, cs = r.CompS, hs = r.HeldS, from = r.At, t00 = r.T;
            Thermal.Coast(ref t, ref cs, ref hs, kind, Wear(car), r.Station ? Thermal.StationHoldF : double.NaN, from, to);
            r.T = t; r.CompS = cs; r.HeldS = hs; r.At = to;
            // a car that was held and has coasted since: when an engine's step is the one asking (write), its key says so now; a look (the feed's, the platform's) writes nothing
            if (write && r.Held) { r.Held = false; r.Trend = TrendOf(t - t00, to - from, 0); Flush(car, r, true); }
        }

        // A copy of the record's answer at `now`, nothing moved: the feed's and the window's read.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Peek(Car car, int kind, double now, double outF, out double t, out double compS, out int trend)
        {
            t = double.NaN; compS = 0.0; trend = 0;
            if (!StateManager.IsHost)
            {
                if (ReadKey(car, out double kt, out double _, out bool _, out int kd)) { t = kt; trend = kd; }
                return;
            }
            // a car nobody has worked yet gets its record here (its first sight is written once, Get), from its saved state or Start (60 F, or the air if warmer)
            CarRec r = Get(car, now, now, outF, StationHeat.Has(car));
            double tt = r.T, cs = r.CompS, hs = r.HeldS;
            if (now > r.At) Thermal.Coast(ref tt, ref cs, ref hs, kind, Wear(car), r.Station ? Thermal.StationHoldF : double.NaN, r.At, now);
            t = tt; compS = cs;
            trend = now > r.At + 1.0 ? TrendOf(tt - r.T, now - r.At, r.Trend) : r.Trend;
        }

        // warming / cooling from the change over a stretch: under SteadyFPerHour reads steady
        internal static int TrendOf(double dT, double seconds, int fallback)
        {
            if (!(seconds > 0.0)) return fallback;
            double rate = dT / (seconds / 3600.0);
            return rate > Thermal.SteadyFPerHour ? 1 : rate < -Thermal.SteadyFPerHour ? -1 : 0;
        }

        internal static string TrendWord(int trend) => trend > 0 ? "warming" : trend < 0 ? "cooling" : "steady";
    }
}
