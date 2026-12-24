using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KeyValue.Runtime;

namespace RealisticFuelUse
{
    // What the mod keeps per locomotive, in the locomotive's own key-value data, so it is saved with the game and goes to
    // every player, and a save without the mod stays valid (the game ignores keys it doesn't use). Absent means the
    // vanilla engine: fire Hot at full pressure, diesel running, superheat from the definition, auto start-stop on.
    //
    //   StateKey   (host writes only)  { m: fire mode 0 Hot 1 Banked 2 Out, p: psi at t, t: game second it was written
    //                                    (whole seconds, floored), u: psi per game hour it is moving at (signed; a client
    //                                    carries the pressure on at it between writes), T: the store's temperature F at t,
    //                                    r: a relight's pace 1 Out to Hot 2 Banked to Hot (absent: none), rm: its minutes,
    //                                    fixed at the change, rd: an Out to Hot relight's start, the air's F less 70 when it was lit
    //                                    (weather; absent: 0, the old 70 F start), lit: that
    //                                    relight's fire was lit already, nm: true while the engine can't start its
    //                                    train (the host's verdict, Move), sh: superheated (absent:
    //                                    from the definition; a saved value is ignored, the Fire tab's switch is gone), shf: a superheater the shop
    //                                    fitted (Bool; absent: none; the shop's job writes it, nothing removes it), bst: a booster bought for the engine (Bool;
    //                                    absent: none; the host's Buy writes it, its Remove takes it off; BoosterHook), off: diesel shut down, by: 1 by hand 2 by auto start-stop,
    //                                    auto: false when this engine's auto start-stop is off, dry: the game second the
    //                                    tender's coal ran out while the fire burned (Tender), whole seconds,
    //                                    hold: true while the handbrake hold is on (Hold; absent: off),
    //                                    wm, wt, wx: left in a save by earlier versions, read by nothing now (ignored),
    //                                    b: lb of water the fireman has borrowed from the glass, gb: true while any is
    //                                    (absent: none), fw: lb of coal a sq ft of grate on the grate (absent: worked out),
    //                                    fw0: an Out bed's start, ob: true while an Out bed burns (the tab's shape; absent: none),
    //                                    wk: steam, the game second the engine is to be at working pressure by (wake up; Int,
    //                                    whole seconds; absent: none; the host lights the fire a relight before it and clears it,
    //                                    or moves it on a day when wkd is set),
    //                                    wkn: why the last wake up didn't light it, 1 no coal 2 no water 3 no tender (House.Lack;
    //                                    absent: none; cleared by the next wake up or fire change),
    //                                    wkd: true while wk repeats every day (Bool; absent: one time only; written with wk) }
    //                                  "auto" is the whole of a diesel's auto start-stop (the railroad-wide setting is gone):
    //                                  absent or true is on, false is off
    //   DrawKey    (host writes only)  { c: coal lb/h, w: water gal/h, f: diesel gal/h, s: steam used lb/h, m: steam the fire
    //                                    makes lb/h }, the host's current draw, rounded, for the window on a client
    //   RequestKey (a client writes)   one Int request code (Requests), which the host takes and clears
    //   ResultKey  (host writes only)  { code, ok, why, t }: what the host did with the last request it took (release/REQUESTS.md)
    //
    // Car.KeyValueObject (public field) is the car's key-value data; a car property key starting "_"
    // is host-write-only (HostPrefixes, AuthorizationRequirementForPropertyWrite) and any other key not on
    // the game's lists is writable by the car's train crew, which the authorization hook raises for RequestKey
    // alone. Value.Dictionary/Int/Float/Bool/Null, Value.Type, DictionaryValue, IntValue, FloatValue, BoolValue are the
    // key-value runtime's; IKeyValueProperties' indexer and Observe(key, action,
    // callInitial). A write of an equal value sends nothing.
    internal static class State
    {
        internal const string StateKey = "_ashenmare.realistic-fuel-use";
        internal const string DrawKey = "_ashenmare.realistic-fuel-use.draw";
        internal const string RequestKey = "ashenmare.realistic-fuel-use.request";
        // The host's answer to the last request it took: { code: Int, ok: Bool, why: String, t: Int whole game seconds }. A "_" key is host-write-only,
        // so a client can't forge one; it replicates like any car key. Written only when a request is taken.
        internal const string ResultKey = "_ashenmare.realistic-fuel-use.request-result";
        // a diesel's steam generator tank, { w: Float gallons } (host writes only, a "_" key; written when the level has moved 10 gal or reached empty or full), read by every machine for the
        // Generator row and the car's weight. Absent: a full tank. The train heat switch is the state dictionary's "th" (Bool, false: Off; absent: On), so the tab rebuilds when it flips (Shape).
        internal const string GenKey = "_ashenmare.realistic-fuel-use.gen";   // legacy: a dictionary {w: gallons}; read when GenGalKey is absent, cleared when GenGalKey is first written
        // The contract for other mods (aux-fuel-cars.json engineTanks, FEEDS.md): the generator tank's level in gallons as a plain Float, host-written, and its capacity in gallons (0 or absent: no tank). A mod on the host may raise the level up to the capacity; the mod re-reads it every step.
        internal const string GenGalKey = "_ashenmare.realistic-fuel-use.gen-gal", GenCapKey = "_ashenmare.realistic-fuel-use.gen-cap";
        // The engine's start and stop sound choice (SoundPick): a string any player at the control level may write, the game's own property path, saved with the car
        internal const string SoundKey = "ashenmare.realistic-fuel-use.sound";

        // null when unset (Automatic), else the string saved; one longer than SoundMaxChars (a pack's name never is; a client can write any string) reads as unset
        internal const int SoundMaxChars = 100;
        internal static string ReadSound(KeyValueObject kv)
        {
            Value v = kv[SoundKey];
            return v.Type == KeyValue.Runtime.ValueType.String && v.StringValue.Length <= SoundMaxChars ? v.StringValue : null;
        }
        private const double FwMax = 100.0;   // a saved bed is never read heavier than this (lb a sq ft; a hard fire carries 43)

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IReadOnlyDictionary<string, Value> Read(IKeyValueProperties kv)
        {
            Value v = kv[StateKey];
            return v.Type == KeyValue.Runtime.ValueType.Dictionary ? v.DictionaryValue : null;
        }

        private static bool Has(IReadOnlyDictionary<string, Value> d, string k, out Value v)
        {
            v = default(Value);
            return d != null && d.TryGetValue(k, out v) && !v.IsNull;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static FireMode ReadMode(IKeyValueProperties kv) => ModeOf(Read(kv));

        private static FireMode ModeOf(IReadOnlyDictionary<string, Value> d)
        {
            Value m;
            if (!Has(d, "m", out m) || m.Type != KeyValue.Runtime.ValueType.Int || m.IntValue < 0 || m.IntValue > 2) return FireMode.Hot;
            return (FireMode)m.IntValue;
        }

        private static double Num(IReadOnlyDictionary<string, Value> d, string k, double fallback)
        {
            Value v;
            return Has(d, k, out v) && (v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int) ? v.FloatValue : fallback;
        }

        // An Out engine of a 0.1.x save with no saved time, at no pressure and a day or more into the clock, is a cold boiler
        // (the old rule; a save that tells its time is cooled by the model instead, Legacy.OutColdT).
        internal const double LegacyColdSeconds = 86400.0;

        // The boiler as saved: the temperature, pace and lit fire; a save made by version 0.1.x or older (no T) at the pressure its own curve
        // reads now, the store at that pressure's temperature (0 psi: boiling, 212 F; an Out engine at no pressure: 212 F at the
        // moment it read none, cooled to now by the boiler's own model, the 0.1.x curve having no temperature under boiling), and a fire it had rising goes on
        // rising at its pace (a lit fire when that is the Banked to Hot pace). Absent: the vanilla engine, hot at full pressure.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static BoilerState ReadBoiler(IKeyValueProperties kv, Boiler b, double now, int outMin, int bankMin, out bool legacy)
        {
            legacy = false;
            var d = Read(kv);
            Value m;
            if (!Has(d, "m", out m) || m.Type != KeyValue.Runtime.ValueType.Int || m.IntValue < 0 || m.IntValue > 2) return BoilerState.Vanilla(b);
            var s = new BoilerState { Mode = (FireMode)m.IntValue, Water = b.Mw };
            double t = Num(d, "T", double.NaN);
            if (!double.IsNaN(t))
            {
                s.T = Math.Max(Boiler.TFloor, Math.Min(b.Ts, t));   // A store may be under 70 F now (a cold night), never under the floor
                Value r, lit;
                s.Pace = Has(d, "r", out r) && r.Type == KeyValue.Runtime.ValueType.Int && (r.IntValue == 1 || r.IntValue == 2) ? r.IntValue : 0;
                s.PaceMin = Num(d, "rm", 0);
                if (!(s.PaceMin >= 1)) s.Pace = 0;
                s.PaceDT = s.Pace == 1 ? Math.Max(Boiler.TFloor - Boiler.Tair, Math.Min(60.0, Num(d, "rd", 0.0))) : 0.0;   // The air a relight was lit in, less 70 F (absent: 0, the old start)
                s.Lit = Has(d, "lit", out lit) && lit.Type == KeyValue.Runtime.ValueType.Bool && lit.BoolValue;
                if (s.Mode == FireMode.Out) s.Pace = 0;
                // the coal on the grate ("fw", lb a sq ft; an Out bed's start "fw0"). An early 0.4.2 save held an Out bed as heat
                // ("bed", BTU): it is the old 8 in bed. Hot and Banked with none saved are worked out at the first step (NaN).
                double fw = Num(d, "fw", double.NaN);
                bool fwOk = fw > 0 && !double.IsInfinity(fw);
                if (fwOk) fw = Math.Min(fw, FwMax);
                if (s.Mode == FireMode.Out)
                {
                    double bed = Num(d, "bed", 0.0);
                    if (fwOk) { s.M = fw; double f0 = Num(d, "fw0", fw); s.Start = f0 > 0 && !double.IsInfinity(f0) ? Math.Max(Math.Min(f0, FwMax), fw) : fw; }
                    else if (bed > 0 && !double.IsInfinity(bed)) { s.M = Boiler.FwOldOut; s.Start = Boiler.FwOldOut; }
                }
                else
                {
                    s.M = fw >= 0 && !double.IsInfinity(fw) ? Math.Min(fw, FwMax) : double.NaN;   // a saved 0 is a fire with no bed yet (its light-up pays for it), not an unknown one
                    // The full a bed built back after an Out is still measured against ("fw0" kept for a lit fire while it builds; a save made by version 1.6.2 or older has none here and the reader ignores one)
                    double g0 = Num(d, "fw0", 0.0);
                    if (s.M > 0 && g0 > 0 && !double.IsInfinity(g0)) s.Start = Math.Min(g0, FwMax);
                }
                double borrowed = Num(d, "b", 0.0);   // the glass as it was, never past the reserve
                if (borrowed > 0 && b.Feed) s.Water = b.Mw - Math.Min(b.Reserve, borrowed);
                if (!b.Feed) { double w = Num(d, "w", double.NaN); if (w > 0 && !double.IsInfinity(w)) s.Water = Math.Min(w, 2.0 * b.Mw); }   // a fireless store's water as it was
                return s;
            }
            legacy = true;
            Value t0;
            double p0 = Num(d, "p", b.Pw), u = Num(d, "u", 0);
            bool knowsTime = Has(d, "t", out t0) && t0.Type == KeyValue.Runtime.ValueType.Int;
            double at = knowsTime ? t0.IntValue : 0;
            double p = Legacy.Pressure(s.Mode, p0, at, u, now, b.Pw);
            if (p > 0.05) s.T = SteamTable.TsatPsig(p);
            else if (s.Mode == FireMode.Out && knowsTime) s.T = Legacy.OutColdT(b, p0, at, now, b.Pw);
            else s.T = s.Mode == FireMode.Out && now - at >= LegacyColdSeconds ? Boiler.Tair : 212.0;
            if (s.Mode != FireMode.Out && u > 0 && s.T < b.Target(s.Mode) - 0.5)
            {
                BoilerState lit = Balance.Change(b, new BoilerState { Mode = FireMode.Out, T = s.T, Water = b.Mw }, s.Mode, outMin, bankMin);
                s.Pace = lit.Pace; s.PaceMin = lit.PaceMin; s.Lit = lit.Pace == 2;
            }
            if (s.Mode != FireMode.Out) s.M = double.NaN;   // a bed never saved is worked out at the first step and taken as paid (not built from 0 at the tender's cost)
            return s;
        }

        // What a client shows: the pressure written at t, carried on at u psi an hour since (never before t), within 0 and
        // working pressure.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadPressure(IKeyValueProperties kv, double pmax, double now, out double u)
        {
            var d = Read(kv);
            u = Num(d, "u", 0);
            if (d == null || !Has(d, "m", out Value _)) { u = 0; return pmax; }
            Value t0;
            double p = Num(d, "p", pmax);
            double at = Has(d, "t", out t0) && t0.Type == KeyValue.Runtime.ValueType.Int ? t0.IntValue : now;
            if (!Has(d, "T", out Value _)) { u = 0; return Legacy.Pressure(ModeOf(d), p, at, Num(d, "u", 0), now, pmax); }
            double h = Math.Max(0.0, now - at) / 3600.0;
            if (double.IsNaN(h) || double.IsInfinity(h)) h = 0;
            return Math.Max(0.0, Math.Min(pmax, p + u * h));
        }

        // A client's view of the boiler, for its window: the mode, the pace and lit fire as saved, the temperature from the
        // carried-on pressure (the saved temperature under boiling).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static BoilerState ReadView(IKeyValueProperties kv, Boiler b, double now, out double p, out double u)
        {
            BoilerState s = ReadBoiler(kv, b, now, Cfg.Now.OutMin, Cfg.Now.BankMin, out bool _);
            p = ReadPressure(kv, b.Pw, now, out u);
            if (p > 0.05) s.T = SteamTable.TsatPsig(p);
            return s;
        }

        // The host's last write (p, its floored second, u), so it writes again only when a client's carried-on figure drifts.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadWritten(IKeyValueProperties kv, out double p, out double t, out double u, out double temp)
        {
            var d = Read(kv);
            p = Num(d, "p", double.NaN); u = Num(d, "u", 0); temp = Num(d, "T", double.NaN);
            Value t0;
            t = Has(d, "t", out t0) && t0.Type == KeyValue.Runtime.ValueType.Int ? t0.IntValue : double.NaN;
            return !double.IsNaN(p) && !double.IsNaN(t) && !double.IsNaN(temp);
        }

        // The Glass flag as saved ("gb": on at 50 lb borrowed, off when repaid, Boiler.GlassFlag): the host writes it, a client reads it
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadGlass(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "gb", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        // An Out bed's "ob" flag as saved: absent in an early 0.4.2 save whose bed is the old heat "bed", which the host then writes again
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadOutBed(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "ob", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        // The coal on the grate as the host last wrote it ("fw", lb a sq ft; the host writes a Hot or Banked fire's after each BedWriteStep of change): NaN when none is saved.
        // The steam smoke's client reads the coal being added from it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadBed(IKeyValueProperties kv)
        {
            double fw = Num(Read(kv), "fw", double.NaN);
            return fw >= 0 && !double.IsInfinity(fw) ? Math.Min(fw, FwMax) : double.NaN;
        }

        // The host's verdict on starting the train (Move): true while it can't.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadNoMove(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "nm", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        internal static void PutNoMove(Dictionary<string, Value> d, bool cannot)
        {
            if (cannot) d["nm"] = Value.Bool(true);
            else d.Remove("nm");
        }

        // The game second the coal ran out under a burning fire, NaN when not marked.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadDry(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "dry", out v) && v.Type == KeyValue.Runtime.ValueType.Int ? v.IntValue : double.NaN;
        }

        // The handbrake hold the host decided (Hold.Next): true only when present and true.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadHold(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "hold", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        internal static void PutHold(Dictionary<string, Value> d, bool held)
        {
            if (held) d["hold"] = Value.Bool(true);
            else d.Remove("hold");
        }

        // Idle up for air (IdleUp.cs): "iu" true while the host holds a diesel's notch for air, for the clients to do the same (every machine runs the game's own observers on the
        // saved throttle and reverser, so the notch is each machine's own copy; the saved throttle is never written). Written by the host on a start and a stop only.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadIdleUp(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "iu", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteIdleUp(IKeyValueProperties kv, bool on)
        {
            if (ReadIdleUp(kv) == on) return;
            Write(kv, d => { if (on) d["iu"] = Value.Bool(true); else d.Remove("iu"); });
        }

        // Steam from a hot engine (Warm.cs): the receiver's switch "hs", the donor's number on the receiver ("hd") and the receiver's on the donor ("hg"), and the
        // rate in lb an hour on either ("hr"). The host writes them; a client only reads (a client's own request is a code, Control).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadShareOn(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "hs", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReadShare(IKeyValueProperties kv, out string from, out string to, out int rate)
        {
            var d = Read(kv);
            Value v;
            from = Has(d, "hd", out v) && v.Type == KeyValue.Runtime.ValueType.String ? v.StringValue : "";
            to = Has(d, "hg", out v) && v.Type == KeyValue.Runtime.ValueType.String ? v.StringValue : "";
            rate = Has(d, "hr", out v) && v.Type == KeyValue.Runtime.ValueType.Int ? v.IntValue : 0;
        }

        // the two names alone (a write of one side keeps the other)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string ReadFrom(IKeyValueProperties kv) { ReadShare(kv, out string f, out string _, out int _); return f; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string ReadTo(IKeyValueProperties kv) { ReadShare(kv, out string _, out string t, out int _); return t; }

        internal static void PutShare(Dictionary<string, Value> d, bool on, string from, string to, int rate)
        {
            if (on) d["hs"] = Value.Bool(true); else d.Remove("hs");
            if (!string.IsNullOrEmpty(from)) d["hd"] = Value.String(from); else d.Remove("hd");
            if (!string.IsNullOrEmpty(to)) d["hg"] = Value.String(to); else d.Remove("hg");
            if (rate > 0 && (!string.IsNullOrEmpty(from) || !string.IsNullOrEmpty(to))) d["hr"] = Value.Int(rate); else d.Remove("hr");
        }

        // Wake up: the ready-by game second, NaN when none is set; and why the last one didn't light the fire (House.Lack, 0: none).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadWake(IKeyValueProperties kv, out int lack)
        {
            var d = Read(kv);
            Value v;
            lack = Has(d, "wkn", out v) && v.Type == KeyValue.Runtime.ValueType.Int && v.IntValue >= House.LackCoal && v.IntValue <= House.LackTender ? v.IntValue : House.LackNone;
            return Has(d, "wk", out v) && v.Type == KeyValue.Runtime.ValueType.Int && v.IntValue > 0 ? v.IntValue : double.NaN;
        }

        // Wake up: whether the pending ready-by repeats every day. Never without one: a "wkd" left by an older version that
        // used the ready-by up means nothing.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadDaily(IKeyValueProperties kv)
        {
            Value v;
            return !double.IsNaN(ReadWake(kv, out int _)) && Has(Read(kv), "wkd", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        internal static void PutWake(Dictionary<string, Value> d, double at, int lack, bool daily)
        {
            if (double.IsNaN(at) || !(at > 0)) d.Remove("wk");
            else d["wk"] = Value.Int((int)Math.Min(int.MaxValue, Math.Floor(at)));
            if (daily && d.ContainsKey("wk")) d["wkd"] = Value.Bool(true); else d.Remove("wkd");
            if (lack == House.LackNone) d.Remove("wkn");
            else d["wkn"] = Value.Int(lack);
        }

        internal static void PutDry(Dictionary<string, Value> d, double t)
        {
            if (double.IsNaN(t)) d.Remove("dry");
            else d["dry"] = Value.Int((int)Math.Max(0, Math.Min(int.MaxValue, Math.Floor(t))));
        }

        // What shapes the Fire or Engine tab, as one string: the fire's mode, the superheat mark (Fitted), the diesel's state and switch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Shape(IKeyValueProperties kv)
        {
            var d = Read(kv);
            if (d == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (string k in ShapeKeys)
            {
                Value v;
                sb.Append(k).Append('=').Append(Has(d, k, out v) ? v.ToString() : "-").Append(';');
            }
            return sb.ToString();
        }

        private static readonly string[] ShapeKeys = { "m", "shf", "bst", "off", "by", "auto", "gb", "ob", "hs", "hd", "hg", "th" };

        // the train heat switch of an engine ("th" in the state dictionary): true when it is Off. Absent or any other value is On.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadHeatOff(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "th", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && !v.BoolValue;
        }

        // Host only: the switch, written into the state dictionary (On removes the key, the vanilla reading).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteHeatOff(IKeyValueProperties kv, bool off)
        {
            if (ReadHeatOff(kv) == off) return;
            Write(kv, d => { if (off) d["th"] = Value.Bool(false); else d.Remove("th"); });
        }

        // The generator tank's level in gallons as saved, NaN when none is (read as a full tank). A negative or non-finite value is no level.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadGenWater(IKeyValueProperties kv)
        {
            Value nv = kv[GenGalKey];
            if (nv.Type == KeyValue.Runtime.ValueType.Float || nv.Type == KeyValue.Runtime.ValueType.Int)
            {
                double g = nv.FloatValue;
                return double.IsNaN(g) || double.IsInfinity(g) || g < 0 ? double.NaN : g;
            }
            Value v = kv[GenKey];
            if (v.Type != KeyValue.Runtime.ValueType.Dictionary) return double.NaN;
            Value x;
            if (!v.DictionaryValue.TryGetValue("w", out x) || !(x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int)) return double.NaN;
            double w = x.FloatValue;
            return double.IsNaN(w) || double.IsInfinity(w) || w < 0 ? double.NaN : w;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteGenWater(IKeyValueProperties kv, double gal)
        {
            kv[GenGalKey] = Value.Float((float)Math.Max(0.0, gal));
            if (!kv[GenKey].IsNull) kv[GenKey] = Value.Null();   // the old dictionary is carried over by the first write
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteGenCap(IKeyValueProperties kv, double gal) => kv[GenCapKey] = Value.Float((float)Math.Max(0.0, gal));

        // A superheater the shop fitted ("shf", true); false when absent or of another kind
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadFitted(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "shf", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        // A booster bought for the engine ("bst", true); false when absent or of another kind. Read every physics step of an engine that may have one (BoosterHook): two dictionary reads, nothing allocated.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReadBooster(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "bst", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        // Host only: fitted writes "bst" true, removed takes the key out (the vanilla reading)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteBooster(IKeyValueProperties kv, bool fitted)
        {
            if (ReadBooster(kv) == fitted) return;
            Write(kv, d => { if (fitted) d["bst"] = Value.Bool(true); else d.Remove("bst"); });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReadDiesel(IKeyValueProperties kv, out bool off, out bool byAuto, out bool autoOn)
        {
            var d = Read(kv);
            Value v;
            off = Has(d, "off", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
            byAuto = off && Has(d, "by", out v) && v.Type == KeyValue.Runtime.ValueType.Int && v.IntValue == 2;
            autoOn = !(Has(d, "auto", out v) && v.Type == KeyValue.Runtime.ValueType.Bool && !v.BoolValue);
        }

        // Whether this diesel has a saved auto start-stop choice of its own (World.MoveAuto: before it, on was never saved).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool HasAuto(IKeyValueProperties kv)
        {
            Value v;
            return Has(Read(kv), "auto", out v) && v.Type == KeyValue.Runtime.ValueType.Bool;
        }

        // Host only. One write of the whole dictionary, the other entries kept.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Write(IKeyValueProperties kv, Action<Dictionary<string, Value>> change)
        {
            var d = new Dictionary<string, Value>();
            var old = Read(kv);
            if (old != null) foreach (var e in old) d[e.Key] = e.Value;
            change(d);
            kv[StateKey] = d.Count == 0 ? Value.Null() : Value.Dictionary(d);
        }

        // The boiler as the host has it at `now` (p psi, moving at u psi an hour). p, t and u keep the 0.1.x meaning closely
        // enough that an older copy of the mod reads a valid fire from them.
        internal static void PutBoiler(Dictionary<string, Value> d, BoilerState s, double p, double now, double u, double borrowed, double store = double.NaN)
        {
            if (!double.IsNaN(store)) d["w"] = Value.Float((float)store); else d.Remove("w");   // a fireless store's water, lb (the only store whose water changes)
            if (borrowed > 0) { d["b"] = Value.Float((float)borrowed); d["gb"] = Value.Bool(true); } else { d.Remove("b"); d.Remove("gb"); }
            d["m"] = Value.Int((int)s.Mode);
            d["p"] = Value.Float((float)p);
            d["t"] = Value.Int((int)Math.Max(0, Math.Min(int.MaxValue, Math.Floor(now))));
            d["u"] = Value.Float((float)u);
            d["T"] = Value.Float((float)s.T);
            if (s.Pace > 0) { d["r"] = Value.Int(s.Pace); d["rm"] = Value.Float((float)s.PaceMin); } else { d.Remove("r"); d.Remove("rm"); }
            if (s.Pace == 1 && s.PaceDT != 0.0) d["rd"] = Value.Float((float)s.PaceDT); else d.Remove("rd");   // weather: the air's F less 70 at the lit relight
            if (s.Lit) d["lit"] = Value.Bool(true); else d.Remove("lit");
            d.Remove("bed");   // the early 0.4.2 heat bed: replaced by the coal on the grate
            if (s.Mode == FireMode.Out)
            {
                if (s.M > 0) { d["fw"] = Value.Float((float)s.M); d["fw0"] = Value.Float((float)s.Start); d["ob"] = Value.Bool(true); }
                else { d.Remove("fw"); d.Remove("fw0"); d.Remove("ob"); }
            }
            else
            {
                if (!double.IsNaN(s.M) && !double.IsInfinity(s.M)) d["fw"] = Value.Float((float)Math.Max(0.0, s.M)); else d.Remove("fw");   // 0 is saved too (no free bed on reload)
                if (s.Start > 0 && !double.IsInfinity(s.Start) && s.M > 0) d["fw0"] = Value.Float((float)s.Start); else d.Remove("fw0");   // the full a lit bed is still built back toward
                d.Remove("ob");
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReadDraw(IKeyValueProperties kv, out double coal, out double water, out double fuel)
        {
            double s, m;
            ReadDraw(kv, out coal, out water, out fuel, out s, out m);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReadDraw(IKeyValueProperties kv, out double coal, out double water, out double fuel, out double steam, out double making)
        {
            coal = water = fuel = steam = making = 0;
            Value v = kv[DrawKey];
            if (v.Type != KeyValue.Runtime.ValueType.Dictionary) return;
            var d = v.DictionaryValue;
            coal = Num(d, "c"); water = Num(d, "w"); fuel = Num(d, "f"); steam = Num(d, "s"); making = Num(d, "m");
        }

        private static double Num(IReadOnlyDictionary<string, Value> d, string k)
        {
            Value x;
            return d.TryGetValue(k, out x) && (x.Type == KeyValue.Runtime.ValueType.Float || x.Type == KeyValue.Runtime.ValueType.Int) ? x.FloatValue : 0;
        }

        // Host only: the draw as the window shows it (Text.Rate's rounding), written only when that changes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WriteDraw(IKeyValueProperties kv, double coal, double water, double fuel, double steam, double making)
        {
            var d = new Dictionary<string, Value>();
            if (coal > 0) d["c"] = Value.Float((float)Shown(coal));
            if (water > 0) d["w"] = Value.Float((float)Shown(water));
            if (fuel > 0) d["f"] = Value.Float((float)Shown(fuel));
            if (steam > 0) d["s"] = Value.Float((float)Shown(steam));
            if (making > 0) d["m"] = Value.Float((float)Shown(making));
            kv[DrawKey] = d.Count == 0 ? Value.Null() : Value.Dictionary(d);
        }

        internal static double Shown(double perHour) => perHour < 100 ? Math.Round(perHour, 1) : Math.Round(perHour / 10.0) * 10.0;
    }
}
