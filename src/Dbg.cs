using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Model;
using Model.AI;
using Game.Messages;
using KeyValue.Runtime;
using Model.Physics;

namespace RealisticFuelUse
{
    // The debug log's events for this mod through DebugLog.cs. Every call here sits behind `if (DebugLog.On)` at its call site
    // (tools/debuggate.py), so with the log off nothing in this file runs and nothing is allocated. Each method is its own
    // NoInlining body that swallows every exception: a log must never be the reason a tick fails (Hooks.Failed counts failures).
    // Ids are the game's car ids; no name a player typed is logged. Game seconds are the field "t" (a line's own stamp is the clock).
    // Cadence: a burn line and a runtime line per load once a game minute per engine, a runtime-switch line when the rate the run time
    // uses flips between the hour's and the last five minutes' (at most one per load per 10 game seconds), a refuel start and end
    // (never a line a second while the tender fills), and one line per stop notice posted, per episode held, and per episode ended.

    // What the log has seen of one tender load (coal, water or a diesel's fuel): the quantity as of the last second, an open refuel, and which rate
    // the run time used at the last logged flip.
    internal sealed class LoadDbg
    {
        internal double Last = double.NaN;
        internal bool Fill;
        internal double From, To, T;
        internal bool Used;
        internal double FlipT = double.NegativeInfinity;
        internal void Reset() { Last = double.NaN; Fill = false; Used = false; FlipT = double.NegativeInfinity; }
    }

    // One engine's: reset when the log is switched on or off (Main.DebugGen), so a baseline from before is never used. Lives in the engine's record,
    // which a world load makes anew.
    internal sealed class DbgRec
    {
        internal int Gen = -1;
        internal double MinuteT = double.NaN;
        internal int StartDir = 99;   // the direction the last start-check line was written for (99: none yet)
        internal double StartAlong = double.NaN;   // the grade along the move it was written for
        internal bool Moved;          // the last second was a moving one (a line is written for the first stand after)
        internal double StopT = double.NegativeInfinity;   // when the last stand-after-moving line was written (one in StopGapS: a creep near 0.1 mph flips `moving`)
        internal bool Pending;        // a line was written at a stand: the first moving second after it says which way the train went
        internal readonly LoadDbg Coal = new LoadDbg(), Water = new LoadDbg();
        internal bool Due(double now) => double.IsNaN(MinuteT) || now < MinuteT || now - MinuteT >= Dbg.MinuteS;
        internal int Controls = -1;   // the last controls line's Signature (-1: none yet)
        internal void Reset(int gen) { Gen = gen; MinuteT = double.NaN; StartDir = 99; StartAlong = double.NaN; Moved = false; StopT = double.NegativeInfinity; Pending = false; Controls = -1; Coal.Reset(); Water.Reset(); }
    }

    internal static class Dbg
    {
        internal const double MinuteS = 60.0, FlipGapS = 10.0, RiseUnits = 0.5, HeldEvery = 150, AlongStepPct = 0.1, StopGapS = 10.0;

        // The reason the next start or stop has, set by the caller on the line before it ("request", "touched", "auto-off", "orders", "ae-command",
        // "idle", "skip"); the main thread only.
        internal static string Why;

        private static readonly Dictionary<string, int> Held = new Dictionary<string, int>();     // car id -> repeats skipped in its open diesel episode
        private static readonly Dictionary<string, string> Kind = new Dictionary<string, string>();   // car id -> the last other notice kind logged
        private static int _gen = -1;

        // Each engine's controls on its burn line, so a stalled train of several engines shows who worked which way.
        // notch: the throttle property the cab or the Auto Engineer sets (Steam.ThrottleKey); reverser: the reverser property;
        // facing: the game's FrontIsA as +1/-1, which the game itself compares between coupled engines;
        // pushes: facing x the reverser's sign, 0 when centred (under 0.1, the game's own mark), so two engines with opposite pushes
        // pull against each other; mu: its multiple-unit switch. NaN for a property never set.
        internal static readonly string ReverserKey = PropertyChange.KeyForControl(PropertyChange.Control.Reverser);

        internal static double Ctl(BaseLocomotive l, string key)
        {
            Value v = l.KeyValueObject[key];
            return v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int ? v.FloatValue : double.NaN;
        }

        // the change test's key: pushes (-1, 0, 1), the multiple-unit switch and the Auto Engineer in one int
        // the line's why: its first since the log was switched on (start), its way, multiple-unit switch or Auto Engineer changed (change), else minute
        internal static string WhyOf(int last, int sig) => last < 0 ? "start" : (sig != last ? "change" : "minute");

        internal static int Signature(int pushes, bool mu, bool ae) => (pushes + 1) | (mu ? 4 : 0) | (ae ? 8 : 0);

        internal static int Pushes(bool frontIsA, double reverser) =>
            double.IsNaN(reverser) || Math.Abs(reverser) < 0.1 ? 0 : (reverser < 0 ? -1 : 1) * (frontIsA ? 1 : -1);

        // Called under the lock of Held: the maps are from the log being switched on or off since they were made.
        private static void Fresh()
        {
            if (_gen == Main.DebugGen) return;
            _gen = Main.DebugGen; Held.Clear(); Kind.Clear();
        }

        private static string ModeName(int m) => m == (int)FireMode.Hot ? "hot" : (m == (int)FireMode.Banked ? "banked" : "out");

        // ---- the engine's minute: the burn model, the run time, the refuels ----

        // The move check at a stand (the downhill start): a line when the verdict changes (the engine can or can no longer start its
        // train), when the way of the coming move changes (the reverser thrown, the Auto Engineer's order turned, or the first look), at the first
        // second at a stand after moving, and when the grade along the move differs by 0.1 percent or more from the last line's, so a stop and a
        // start the same way on a downgrade is on the log.
        // grade: the engine's own grade in percent as the game signs it; gravityLb: the consist's summed gravity in the engine's frame; alongLb: the grade
        // term the need was worked with (positive resists, negative helps); along: the same as a percent over every ton; dir 1 forward, -1 back, 0 unknown; src where dir came from (orders, reverser, unknown).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void StartCheck(string id, Rec r, double now, double fraction, bool can, bool moving, int minPct, float velocity)
        {
            try
            {
                DbgRec d = r.Trace;
                if (d == null) r.Trace = d = new DbgRec();
                if (d.Gen != Main.DebugGen) d.Reset(Main.DebugGen);
                // the first second the train moves after a line made at a stand: which way it went, in the engine's own frame (the sign the game's orders
                // and reverser use), so the log can show whether the direction the check took was the way it really went (validate_log D3)
                if (moving && d.Pending)
                {
                    d.Pending = false; d.Moved = true;
                    DebugLog.Event(Main.Id, "start-moved", "id", id, "t", now, "dir", d.StartDir, "vsign", velocity < 0f ? -1 : 1, "mph", Math.Abs(velocity) * 2.23694);
                    return;
                }
                bool flip = can != r.CanMove, turned = d.StartDir != r.Dir;
                bool stopped = !moving && d.Moved && (now < d.StopT || now - d.StopT >= StopGapS), slope = !moving && (double.IsNaN(d.StartAlong) || Math.Abs(r.AlongPct - d.StartAlong) > AlongStepPct);
                d.Moved = moving;
                if (!flip && !turned && !stopped && !slope) return;
                d.StartDir = r.Dir; d.StartAlong = r.AlongPct;
                if (stopped) d.StopT = now;
                d.Pending = !moving;
                // what the same train would need on the flat (the figure the move check had before it signed the grade, less the grade), as the validator's yardstick
                double flat = Math.Min(Move.MaxNeed, Math.Max(r.GroupTe > 0 ? r.StartFlatLb / r.GroupTe : Move.MaxNeed, Math.Max(0, Math.Min(100, minPct)) / 100.0));
                DebugLog.Event(Main.Id, "start-check", "id", id, "t", now, "can", can, "moving", moving, "frac", fraction, "needFrac", r.Need,
                               "needPsi", r.Need * r.Pmax, "flatPsi", flat * r.Pmax, "pmax", r.Pmax, "gradePct", r.Grade, "gravityLb", r.GravityLb, "alongLb", r.AlongLb, "alongPct", r.AlongPct, "dir", r.Dir,
                               "src", r.DirSrc == 1 ? "orders" : (r.DirSrc == 2 ? "reverser" : (r.DirSrc == 3 ? "lead" : "unknown")), "aeMode", r.AeMode ?? "Off", "tons", r.Tons);
            }
            catch (Exception) { }
        }

        // A steam engine, once a second on every machine, after the Rolling window took this second's sample.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SteamMinute(SteamLocomotive loco, string id, Rec r, double now, bool host, int mode, double psi, double mph, bool ae, bool canMove, double coal, double water)
        {
            try
            {
                DbgRec d = r.Trace;
                if (d == null) r.Trace = d = new DbgRec();
                if (d.Gen != Main.DebugGen) d.Reset(Main.DebugGen);
                bool due = d.Due(now);
                double ac, aw, rc = 0, rw = 0;
                bool have = r.Roll.Rate(out ac, out aw);
                bool haveRecent = have && r.Roll.Recent(out rc, out rw);
                Track(id, d.Coal, "coal", now, coal, r.OilCe);
                Track(id, d.Water, "water", now, water);
                if (due && host)
                    DebugLog.Event(Main.Id, "burn", OilFields(r.OilCe, new object[] { "id", id, "kind", "steam", "t", now, "mode", ModeName(mode), "psi", psi, "pmax", r.Pmax, "mph", mph, "throttle", r.Throttle,
                                   "pull", r.Pull, "canMove", canMove, "ae", ae, "coalLbH", r.DrawCoal, "waterGalH", r.DrawWater, "steamLbH", r.DrawSteam,
                                   "makingLbH", r.DrawMaking, "coal", coal, "water", water }, "fuelGalH", r.DrawCoal, "fuelGal", coal));
                // the controls: regulator and gear are the engine's own SteamEngine fields, what the cylinders get (Hook Up may
                // trim the regulator: trimmed); pushes follows the gear, the reverser the cylinders use. Each minute with the burn
                // line, and at once when the way it pushes, its multiple-unit switch or the Auto Engineer changes (why: "minute" or "change"; "start" for its first line since the log was switched on, which compares with nothing).
                if (host)
                {
                    SteamEngine e = loco.engine;
                    double gear = (object)e != null ? e.reverser : double.NaN;
                    int pushes = Pushes(loco.FrontIsA, gear);
                    bool mu = Steam.IsMu(loco);
                    int sig = Signature(pushes, mu, ae);
                    if (due || sig != d.Controls)
                        DebugLog.Event(Main.Id, "controls", "id", id, "kind", "steam", "t", now, "why", WhyOf(d.Controls, sig),
                                       "notch", Ctl(loco, Steam.ThrottleKey), "regulator", (object)e != null ? e.regulator : double.NaN,
                                       "reverser", Ctl(loco, ReverserKey), "gear", gear, "facing", loco.FrontIsA ? 1 : -1, "pushes", pushes,
                                       "mu", mu, "ae", ae, "trimmed", r.Trimmed, "mph", mph);
                    d.Controls = sig;
                }
                Runtime(id, d.Coal, "coal", now, coal, have, ac, haveRecent, rc, due, r.OilCe);
                Runtime(id, d.Water, "water", now, water, have, aw, haveRecent, rw, due);
                if (due) d.MinuteT = now;
            }
            catch (Exception) { }
        }

        // A diesel, once a second on every machine, after the Rolling window took this second's sample. loadHp: the load the fuel is charged for
        // (NaN for another mod's prime mover, which charges its own).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void DieselMinute(DieselLocomotive loco, string id, Rec r, double now, bool host, bool off, bool byAuto, double fuel, double loadHp)
        {
            try
            {
                DbgRec d = r.Trace;
                if (d == null) r.Trace = d = new DbgRec();
                if (d.Gen != Main.DebugGen) d.Reset(Main.DebugGen);
                bool due = d.Due(now);
                double a, unused, ra = 0, ru;
                bool have = r.Roll.Rate(out a, out unused);
                bool haveRecent = have && r.Roll.Recent(out ra, out ru);
                Track(id, d.Coal, "fuel", now, fuel);
                if (due && host)
                    DebugLog.Event(Main.Id, "burn", "id", id, "kind", "diesel", "t", now, "running", !off, "by", off ? (byAuto ? "auto" : "hand") : "-", "hp", r.MaxHp,
                                   "loadHp", loadHp, "idleGalH", Burn.DieselIdleGph(r.MaxHp, r.Era567), "era567", r.Era567, "galH", r.DrawFuel, "fuel", fuel);
                // the controls, as a steam engine's: a diesel's notch is its throttle property (x 8 the notch), pushes follows
                // its reverser property; ae from its orders (the aiOrders property the game's planner keeps)
                if (host)
                {
                    double rev = Ctl(loco, ReverserKey);
                    int pushes = Pushes(loco.FrontIsA, rev);
                    bool mu = Steam.IsMu(loco);
                    bool ae = Orders.FromPropertyValue(loco.KeyValueObject["aiOrders"])?.Enabled ?? false;
                    int sig = Signature(pushes, mu, ae);
                    if (due || sig != d.Controls)
                        DebugLog.Event(Main.Id, "controls", "id", id, "kind", "diesel", "t", now, "why", WhyOf(d.Controls, sig),
                                       "notch", Ctl(loco, Steam.ThrottleKey), "reverser", rev, "facing", loco.FrontIsA ? 1 : -1, "pushes", pushes,
                                       "mu", mu, "ae", ae, "running", !off, "mph", Math.Abs(loco.velocity) * 2.23694);
                    d.Controls = sig;
                }
                Runtime(id, d.Coal, "fuel", now, fuel, have, a, haveRecent, ra, due);
                if (due) d.MinuteT = now;
            }
            catch (Exception) { }
        }

        // A refuel: the quantity rose by more than Rolling's own threshold since the last second, which is also what starts the hour's window over.
        // Start and end only, with the totals.
        // Oil firing: for an oil-fired engine (ce > 0, lb of coal as fired a gallon stands for) the line carries fuel=oil and the same figures in gallons
        // next to the coal-equivalent ones (the lb of coal as fired stay, they are what the model works in); a coal engine's line is as it was.
        private static object[] OilFields(double ce, object[] kv, params object[] galNamed)
        {
            if (!(ce > 0)) return kv;
            var o = new List<object>(kv) { "fuel", "oil" };
            for (int i = 0; i + 1 < galNamed.Length; i += 2)
            {
                double v = galNamed[i + 1] is double dv ? dv : double.NaN;
                o.Add(galNamed[i]); o.Add(double.IsNaN(v) ? null : (object)Math.Round(v / ce, 2));
            }
            return o.ToArray();
        }

        private static void Track(string id, LoadDbg l, string load, double now, double qty, double ce = 0)
        {
            if (!double.IsNaN(l.Last))
            {
                bool rise = qty > l.Last + RiseUnits;
                if (rise)
                {
                    if (!l.Fill)
                    {
                        l.Fill = true; l.From = l.Last; l.T = now;
                        DebugLog.Event(Main.Id, "refuel", OilFields(ce, new object[] { "id", id, "load", load, "phase", "start", "t", now, "from", l.Last, "to", qty, "windowReset", true }, "galFrom", l.Last, "galTo", qty));
                    }
                    l.To = qty;
                }
                else if (l.Fill)
                {
                    l.Fill = false;
                    DebugLog.Event(Main.Id, "refuel", OilFields(ce, new object[] { "id", id, "load", load, "phase", "end", "t", now, "from", l.From, "to", l.To, "added", l.To - l.From, "secs", now - l.T }, "galFrom", l.From, "galTo", l.To, "galAdded", l.To - l.From));
                }
            }
            l.Last = qty;
        }

        // The run time of one load as the Fire and Engine tabs and the Engine House work it (Rolling.Pick over the same Rate and Recent): the
        // hour's rate, the last five minutes', which was used, the hours left and the words for them. One line a minute, and a switch line when the
        // rate used flips.
        private static void Runtime(string id, LoadDbg l, string load, double now, double qty, bool have, double hour, bool haveRecent, double recent, bool due, double ce = 0)
        {
            bool used = false;
            double picked = hour;
            if (have) picked = Rolling.Pick(hour, haveRecent, recent, out used);
            if (!have) l.Used = false;
            else if (used != l.Used && now - l.FlipT >= FlipGapS)
            {
                DebugLog.Event(Main.Id, "runtime-switch", OilFields(ce, new object[] { "id", id, "load", load, "t", now, "from", l.Used ? "recent" : "hour", "to", used ? "recent" : "hour",
                               "hour", hour, "recent", haveRecent ? (object)recent : null }));
                l.Used = used; l.FlipT = now;
            }
            if (!due) return;
            double hours = have && picked > 0.01 && qty > 0 ? qty / picked : double.NaN;
            DebugLog.Event(Main.Id, "runtime", OilFields(ce, new object[] { "id", id, "load", load, "t", now, "qty", qty, "hour", have ? (object)hour : null, "recent", haveRecent ? (object)recent : null,
                           "used", !have ? "none" : (used ? "recent" : "hour"), "picked", have ? (object)picked : null,
                           "hours", double.IsNaN(hours) ? null : (object)hours, "left", double.IsNaN(hours) ? "-" : Text.Duration(hours) }, "gal", qty));
        }

        // ---- a player's or the planner's change ----

        // The fire's mode changed: `who` is what asked (request, wake, tender-dry, dump, rfu), from and to are FireMode numbers, code the request's (0 for the rest).
        // m and start are the coal on the grate (lb a sq ft) and the full its "N% left" is against, before and after; coal the tender's coal (lb), before and after
        // (the click itself draws none: the building of a bed is drawn in the seconds that follow, so the second line of the same engine shows it).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void FireChange(string id, string who, int from, int to, int code, BoilerState was, BoilerState now, double coalWas, double coalNow)
        {
            try
            {
                DebugLog.Event(Main.Id, "fire-change", "id", id, "who", who, "from", ModeName(from), "to", ModeName(to), "code", code,
                               "mBefore", Fin(was.M), "mAfter", Fin(now.M), "startBefore", Fin(was.Start), "startAfter", Fin(now.Start),
                               "coalBefore", Fin(coalWas), "coalAfter", Fin(coalNow));
            }
            catch (Exception) { }
        }
        // Wake up, every day: the tick changed; and a daily ready-by that came and went moved on (why: lit, hot,
        // missed, skipped). Times are game seconds ("-": none).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WakeDaily(string id, bool on, double wake)
        {
            try { DebugLog.Event(Main.Id, "wake-daily", "id", id, "on", on, "wake", Fin(wake)); }
            catch (Exception) { }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WakeNext(string id, string why, double was, double next)
        {
            try { DebugLog.Event(Main.Id, "wake-next", "id", id, "why", why, "was", Fin(was), "next", Fin(next)); }
            catch (Exception) { }
        }

        // a figure for the line: rounded, and "-" for a bed not known yet (NaN) or no tender
        private static object Fin(double v) => double.IsNaN(v) || double.IsInfinity(v) ? (object)"-" : Math.Round(v, 3);

        // A diesel is about to be shut down (Control.ShutDown, before the Auto Engineer is touched): who asked, and the orders it had.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop(DieselLocomotive loco, bool byAuto)
        {
            try
            {
                string id = loco.id;
                Orders o = new AutoEngineerPersistence(loco.KeyValueObject).Orders;
                DebugLog.Event(Main.Id, "diesel-stop", "id", id, "by", byAuto ? "auto" : "hand", "why", Why ?? "request", "aeMode", o.Mode.ToString(), "aeOn", o.Enabled,
                               "maxMph", o.MaxSpeedMph, "waypoint", o.Waypoint.HasValue);
                Why = null;
                End(id, "shutdown");
            }
            catch (Exception) { }
        }

        // Rex's Tool Box stopped this engine (its key an Int 0) or it runs again; a line on each change only (Diesel.Tick).
        [MethodImpl(MethodImplOptions.NoInlining)]
        // auto stop was due and held back, the generator heating cars
        internal static void StopHeld(string id, int cars, double lbPerHour)
        {
            try { DebugLog.Event(Main.Id, "auto-stop-held", "id", id, "cars", cars, "heatLbH", Math.Round(lbPerHour, 1)); }
            catch (Exception) { }
        }

        // a diesel's generator tank ran dry (empty) or got water again (water), and the weight adjustment of the car changed
        // One line a visit to a platform that fuels (the units full, the train gone, the stand dry, or the setting turned off): gallons each car took, the stand's gallons before and after
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PlatformFuel(string stop, string source, List<string> ids, List<double> gal, double before, double after, string why)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                double total = 0.0;
                for (int i = 0; i < ids.Count; i++) { if (i > 0) sb.Append(';'); sb.Append(ids[i]).Append('=').Append(Math.Round(gal[i], 1).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)); total += gal[i]; }
                DebugLog.Event(Main.Id, "platform-fuel", "stop", stop, "stand", source, "cars", sb.ToString(), "gal", Math.Round(total, 1), "standBefore", Math.Round(before, 1), "standAfter", Math.Round(after, 1), "why", why);
            }
            catch (Exception) { }
        }

        // A platform fuel pair at the world load: whether its stop, its stand and its load were found; dead when one is missing
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PlatformPair(string stop, string source, string load, bool stopFound, bool standFound, bool loadFound, bool dead)
        {
            try { DebugLog.Event(Main.Id, "platform-fuel-pair", "stop", stop, "stand", source, "load", load, "stopFound", stopFound, "standFound", standFound, "loadFound", loadFound, "dead", dead); }
            catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void GenTank(string id, double gal, double tank, string edge)
        {
            try { DebugLog.Event(Main.Id, "generator-tank", "id", id, "edge", edge, "gal", Math.Round(gal, 0), "tankGal", tank); }
            catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void HeatSwitch(string id, bool off)
        {
            try { DebugLog.Event(Main.Id, "train-heat-switch", "id", id, "heat", off ? "off" : "on"); }
            catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void GenWeight(string id, double lb)
        {
            try { DebugLog.Event(Main.Id, "generator-weight", "id", id, "lb", Math.Round(lb, 0)); }
            catch (Exception) { }
        }

        internal static void RtbStop(string id, bool stopped)
        {
            try { DebugLog.Event(Main.Id, stopped ? "rtb-stop" : "rtb-resume", "id", id); }
            catch (Exception) { }
        }

        // A diesel was started (Control.Start): the one that asked.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Start(string id)
        {
            try
            {
                DebugLog.Event(Main.Id, "diesel-start", "id", id, "why", Why ?? "request");
                Why = null;
                End(id, "start");
            }
            catch (Exception) { }
        }

        // A hand shutdown's way to the Auto Engineer off (Diesel.AeOff): the orders it found, whether the game's own command (ApplyLocal through a
        // StateManager) left them off, and whether the same orders had to be written instead. After that call the orders are off either way.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AeOff(string id, Orders o, bool stateManager, bool commandWorked)
        {
            try
            {
                DebugLog.Event(Main.Id, "ae-off", "id", id, "mode", o.Mode.ToString(), "maxMph", o.MaxSpeedMph, "waypoint", o.Waypoint.HasValue,
                               "stateManager", stateManager, "path", commandWorked ? "command" : "written");
            }
            catch (Exception) { }
        }

        // The Auto Engineer was already off at a hand shutdown (Diesel.AeOff returns at once).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AeAlreadyOff(string id)
        {
            try { DebugLog.Event(Main.Id, "ae-off", "id", id, "path", "already-off"); }
            catch (Exception) { }
        }

        // ---- the stop notice ----

        // A diesel's stop note reached the planner's post (Hooks.BeforeNotice): the first of an episode is shown, the repeats (the planner posts every
        // 2 s) are skipped, so what is logged is the first, and the count at the first repeat and every HeldEvery-th after, and the episode's end.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NoticeDiesel(string id, string text, bool first)
        {
            try
            {
                string kind = text == Text.AutoStopNote ? "diesel-auto" : (text == Text.ShutNote ? "diesel-hand" : "diesel-other");
                lock (Held)
                {
                    Fresh();
                    if (first)
                    {
                        if (Held.ContainsKey(id)) EndLocked(id, "again");
                        Held[id] = 0;
                        DebugLog.Event(Main.Id, "notice-open", "id", id, "kind", kind, "shown", true);
                    }
                    else
                    {
                        int n;
                        Held.TryGetValue(id, out n);
                        Held[id] = ++n;
                        if (n == 1 || n % HeldEvery == 0) DebugLog.Event(Main.Id, "notice-held", "id", id, "kind", kind, "repeats", n);
                    }
                }
            }
            catch (Exception) { }
        }

        // The mod's steam fire words, or the game's own "No fuel" (kind "game"), went through: logged when the kind changes for the car, not on the
        // planner's every-2-s repeat.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NoticeOther(string id, string kind, string text)
        {
            try
            {
                lock (Held)
                {
                    Fresh();
                    string last;
                    if (Kind.TryGetValue(id, out last) && last == kind + "|" + text) return;
                    Kind[id] = kind + "|" + text;
                    DebugLog.Event(Main.Id, "notice-open", "id", id, "kind", kind, "text", text, "shown", true);
                }
            }
            catch (Exception) { }
        }

        private static void End(string id, string why)
        {
            lock (Held) { Fresh(); EndLocked(id, why); Kind.Remove(id); }
        }

        private static void EndLocked(string id, string why)
        {
            int n;
            if (!Held.TryGetValue(id, out n)) return;
            Held.Remove(id);
            DebugLog.Event(Main.Id, "notice-end", "id", id, "repeats", n, "why", why);
        }

        // ---- the Auto Engineer's notch timer and the diesel smoke ----

        // A throttle changed on an engine the planner (or its start) had asked about within a second and a half (CrewHooks.Wrote, host only): the car,
        // the notch it is on now and the real seconds since the change before it (a word when that isn't known). One line a change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NotchChange(string id, float value, float gap)
        {
            try { DebugLog.Event(Main.Id, "notch", "id", id ?? "?", "to", Notch.Quant(value), "gapS", float.IsInfinity(gap) ? (object)"none" : Math.Round(gap, 2)); }
            catch (Exception) { }
        }

        // The planner's replan (or the start's) found the throttle's interval not yet over, once per change: the seconds it is held for and the seconds since the change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NotchHold(Car loco, float heldS, float sinceS)
        {
            try { DebugLog.Event(Main.Id, "notch-hold", "id", loco.id, "heldS", Math.Round(heldS, 2), "sinceS", float.IsInfinity(sinceS) ? (object)"none" : Math.Round(sinceS, 2)); }
            catch (Exception) { }
        }

        // A step up was held by the load meter (CrewHooks.AmpsHeld), at most every few seconds per engine: the car, why (gap, loading, rising, at-target, gaining; patience: a loading or rising hold released after 20 s; not-start: one that would have held, skipped because no start from a stop is under way),
        // the lead unit's motor amps, the most they showed since the notch, the motors' continuous and short-time ratings, the notch (eighths) it is on, the train's mph and its gain in mph a second.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NotchAmps(string id, string why, float amps, float peak, float cont, float shortA, int notch, float mph, float mphps)
        {
            try { DebugLog.Event(Main.Id, "notch-amps", "id", id ?? "?", "why", why, "amps", Math.Round(amps), "peak", Math.Round(peak), "contA", Math.Round(cont), "shortA", Math.Round(shortA), "notch", notch, "mph", Math.Round(mph, 2), "mphps", Math.Round(mphps, 2)); }
            catch (Exception) { }
        }

        // The notch delay would have hidden ThrottleDown from a plan's root and the crew's rule offered it (CrewHooks.Offer), once per throttle change (as notch-hold): the car,
        // the seconds of delay left, the notch it was on and the one the down step goes to, and what the plan then chose (yes: the down step; no: something else, named in action;
        // none: the plan was abandoned before it chose). Written as the same planner begins its next plan, about half a second later.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void NotchDown(string id, float leftS, int notch, int to, string chose, string action)
        {
            try { DebugLog.Event(Main.Id, "notch-down", "id", id ?? "?", "leftS", Math.Round(leftS, 2), "notch", notch, "to", to, "chose", chose, "action", action); }
            catch (Exception) { }
        }

        // The first time an exhaust is seen: its engine's definition id, the kind of engine the smoke takes it for, the setting's level and the engine's condition.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SmokeClass(DieselLocomotive loco, Aspiration a, int level)
        {
            try { DebugLog.Event(Main.Id, "smoke-class", "id", loco.id, "def", loco.DefinitionInfo.Identifier, "class", a.ToString().ToLowerInvariant(), "level", RealisticFuelUse.SmokeLevel.Names[level], "condition", Math.Round(loco.Condition, 2)); }
            catch (Exception) { }
        }

        // A diesel's engine sound put on from a set (apply, the pack's folder) or put back to the game's own (restore, no pack), as this machine did it; missing: the slots of
        // the 25 the pack has no file for (the game's own clip plays there). SoundPlay.Sync.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EngineSet(string id, string def, bool apply, string pick, string pack, int missing)
        {
            try { DebugLog.Event(Main.Id, "engine-set", "id", id, "def", def, "what", apply ? "apply" : "restore", "pick", pick ?? "auto", "pack", pack ?? "none", "missing", missing); }
            catch (Exception) { }
        }

        // A diesel's start or shutdown, as this machine saw its saved off flag change (Diesel.Tick), with the kind of 567 the definition is, the pack it got
        // (null: none, so no sound) and the volume it would play at (pack volume x the setting, 0 to 1).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EngineSound(string id, string def, int dir, string kind, string pick, string pack, float volume)
        {
            try { DebugLog.Event(Main.Id, "engine-sound", "id", id, "def", def, "what", dir == SoundEdge.Start ? "start" : "shutdown", "kind", kind, "pick", pick ?? "auto", "pack", pack ?? "none", "volume", Math.Round(volume, 2)); }
            catch (Exception) { }
        }

        // The idle loop held under a start-up sound (hold: its length in seconds) or let go (release: the seconds it still had to run, and why: done, cut, off, no-pack).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EngineSoundHold(string id, string def, string what, double seconds, string why = null)
        {
            try { DebugLog.Event(Main.Id, "engine-sound-hold", "id", id, "def", def, "what", what, "seconds", Math.Round(seconds, 1), "why", why ?? "start"); }
            catch (Exception) { }
        }

        // A notch-up on a diesel: the notches, the puff's own dirt and the whole dirt (0 to 0.6), the stack's wet (0 to 1; over 0.2 the cloud is in the dirt)
        // and whether the engine's rpm and pull were read (host) or worked (client).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SmokePuff(DieselLocomotive loco, int from, int to, float puff, float dirt, float wet, bool host)
        {
            try { DebugLog.Event(Main.Id, "smoke-puff", "id", loco.id, "from", from, "to", to, "puff", Math.Round(puff, 3), "dirt", Math.Round(dirt, 3), "wet", Math.Round(wet, 2), "host", host); }
            catch (Exception) { }
        }

        // The stack's wet reached a half while the engine idled (once per idle).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SmokeWet(DieselLocomotive loco, float wet)
        {
            try { DebugLog.Event(Main.Id, "smoke-wet", "id", loco.id, "wet", Math.Round(wet, 2)); }
            catch (Exception) { }
        }

        // ---- the steam smoke ----

        // The mod wrote the engines' cylinder counts (each engine set: the count now, the game's own before).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Cylinders(SteamLocomotive loco, SteamEngine[] engines, int[] was)
        {
            try
            {
                var now = new int[engines.Length];
                for (int i = 0; i < now.Length; i++) now[i] = engines[i].numberOfCylinders;
                DebugLog.Event(Main.Id, "engine-cylinders", "id", loco.id, "cylinders", string.Join(",", Array.ConvertAll(now, n => n.ToString())), "was", string.Join(",", Array.ConvertAll(was, n => n.ToString())));
            }
            catch (Exception) { }
        }

        // A steam engine's piston speed curve, once when its record is made (one line per engine set): the curve it got (game, common or poppet), the knee in ft a minute and the slope a ft a minute,
        // and the piston speed and the factor at 30, 50 and 70 mph.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PistonCurve(string id, int set, string curve, float knee, float slope, float p30, float f30, float p50, float f50, float p70, float f70)
        {
            try
            {
                DebugLog.Event(Main.Id, "piston-curve", "id", id ?? "", "set", set, "curve", curve, "knee", Math.Round(knee, 0), "slope", Math.Round(slope, 5),
                    "ps30", Math.Round(p30, 0), "f30", Math.Round(f30, 3), "ps50", Math.Round(p50, 0), "f50", Math.Round(f50, 3), "ps70", Math.Round(p70, 0), "f70", Math.Round(f70, 3));
            }
            catch (Exception) { }
        }

        // A modern or an Express engine's pull and boiler (express says which, 1.9.4), once when its record is made: whether the rule is in force, the rated pull (lb) and heating surface its table was made with, the game's own falloff and the
        // pull in its place at 30, 50 and 70 mph (lb, full pressure), the design boiler (lb an hour), what the cylinders ask at their peak (lb an hour) and the one over the other.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ModernPull(string id, int set, bool live, double te0, double hs, double g30, double m30, double g50, double m50, double g70, double m70, double steam, double ask, bool express)
        {
            try
            {
                DebugLog.Event(Main.Id, "super-power", "id", id ?? "", "set", set, "live", live, "te0", Math.Round(te0, 0), "hs", Math.Round(hs, 0),
                    "g30", Math.Round(g30, 0), "m30", Math.Round(m30, 0), "g50", Math.Round(g50, 0), "m50", Math.Round(m50, 0), "g70", Math.Round(g70, 0), "m70", Math.Round(m70, 0),
                    "steam", Math.Round(steam, 0), "ask", Math.Round(ask, 0), "over", ask > 0 ? Math.Round(steam / ask, 4) : double.NaN, "express", express);
            }
            catch (Exception) { }
        }

        // The performance curves window worked one engine's curve (src/CurveRead.cs): the inputs read from the live engine, the start pull and the boiler's most steam as the curve has them
        // beside the live engine's own (the game's MaximumTractiveEffort and the record's boiler), and the marks the window shows. One line a run: a pick, an open, a settings change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Curves(string id, int slot, CurveEngine e, CurveResult r, double liveStart, double liveSteamMax)
        {
            try
            {
                DebugLog.Event(Main.Id, "curves", "id", id ?? "", "def", e.Id ?? "", "slot", slot, "top", Math.Round(r.TopMph, 2), "start", Math.Round(r.StartTe, 1), "liveStart", Math.Round(liveStart, 1),
                    "steamMax", Math.Round(r.SteamMax, 1), "liveSteamMax", Math.Round(liveSteamMax, 1), "grate", Math.Round(r.Grate, 2), "peakHp", Math.Round(r.PeakHp, 0), "peakMph", Math.Round(r.PeakHpMph, 1),
                    "boilerFrom", double.IsNaN(r.CrossoverBoilerMph) ? "-" : Math.Round(r.CrossoverBoilerMph, 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "boilerTo", double.IsNaN(r.CrossoverEndMph) ? "-" : Math.Round(r.CrossoverEndMph, 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "modern", e.ModernOn, "express", e.ExpressOn && !e.ModernOn, "booster", e.UseBooster, "oil", e.Oil, "piston", e.PistonFix, "superheated", e.Sh);
            }
            catch (Exception) { }
        }

        // A diesel's curve (src/CurveRead.cs): the engine, the inputs read from its definition and prime mover, and the marks the window shows. One line a run.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void CurvesDiesel(string id, int slot, Curves.DieselInput d, CurveResult r)
        {
            try
            {
                DebugLog.Event(Main.Id, "curves-diesel", "id", id ?? "", "def", d.Id ?? "", "slot", slot, "top", Math.Round(r.TopMph, 2), "start", Math.Round(d.StartingTe, 1), "maxHp", Math.Round(d.MaxHp, 0),
                    "hp8", Math.Round(d.Hp8, 0), "peakHp", Math.Round(r.PeakHp, 0), "peakMph", Math.Round(r.PeakHpMph, 1), "kneeMph", double.IsNaN(r.HpKneeMph) ? "-" : Math.Round(r.HpKneeMph, 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "fuelMax", Math.Round(r.PeakFuelGph, 2), "era567", d.Era567, "gameFuel", d.GameFuel);
            }
            catch (Exception) { }
        }

        // A model's curve (src/CurveRead.cs, a definition with no car, 1.8.1): its identifier, steam or diesel, the start pull the curve has and the definition's own (a diesel's rating, a steam model's published pull, 0 when it has none),
        // the top speed, the boiler's most steam (0 for a diesel), the peak and where, and whether it came from the cache. One line a pick.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void CurvesModel(string defId, int slot, CurveResult r, bool cached, double defStart)
        {
            try
            {
                DebugLog.Event(Main.Id, "curves-model", "def", defId ?? "", "slot", slot, "kind", r.Diesel ? "diesel" : "steam", "top", Math.Round(r.TopMph, 2), "start", Math.Round(r.StartTe, 1),
                    "steamMax", r.Diesel ? 0.0 : Math.Round(r.SteamMax, 1), "peakHp", Math.Round(r.PeakHp, 0), "peakMph", Math.Round(r.PeakHpMph, 1), "modern", r.Modern, "express", r.Express, "oil", r.Engine.Oil, "superheated", r.Superheated,
                    "defStart", Math.Round(defStart, 1), "cached", cached);
            }
            catch (Exception) { }
        }

        // A booster cut in or out (BoosterHook.Step, on the step it changes): the engine, in or out, the speed (mph), the pull it adds now (lb, 0 at a cut-out), its steam (lb an hour,
        // 0 at a cut-out), the regulator and the reverser the game held.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BoosterCut(string id, bool cutIn, double mph, double pull, double steam, float regulator, float reverser)
        {
            try
            {
                DebugLog.Event(Main.Id, cutIn ? "booster-in" : "booster-out", "id", id ?? "", "mph", Math.Round(mph, 2), "pull", Math.Round(pull, 0), "steam", Math.Round(steam, 0),
                    "regulator", Math.Round(regulator, 3), "reverser", Math.Round(reverser, 3));
            }
            catch (Exception) { }
        }

        // An engine that may have a booster, once when its record is made: its size (lb, the table's), the load
        // on its axle (lb, the table's), the rated pull and the weights (given), and the limit, a quarter of that load.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BoosterRecord(string id, string def, double size, double rated, double axle, double weight, double drivers, double limit)
        {
            try
            {
                DebugLog.Event(Main.Id, "booster-record", "id", id ?? "", "def", def ?? "", "size", Math.Round(size, 1), "rated", Math.Round(rated, 1),
                    "axle", Math.Round(axle, 1), "weight", Math.Round(weight, 0), "drivers", Math.Round(drivers, 0), "limit", Math.Round(limit, 1));
            }
            catch (Exception) { }
        }

        // A booster bought or removed (the host): the car, its definition, fitted or taken off, the price charged (0 for a removal), the price setting (%), the engine's price, and the
        // railroad's balance before and after.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BoosterBought(string car, string def, bool fit, int fee, int percent, int enginePrice, int before, int after)
        {
            try
            {
                DebugLog.Event(Main.Id, fit ? "booster-buy" : "booster-remove", "car", car ?? "", "def", def ?? "", "fee", fee, "percent", percent, "price", enginePrice,
                    "before", before, "after", after);
            }
            catch (Exception) { }
        }

        // A steam engine's grate, once when its record is made: the sq ft, where it came from (data, or the estimate from the evaporating or the total heating surface), the game's own estimate
        //, the estimate's inputs (the
        // starting pull lb, the swept cu ft, the boiler psi and the surface it used) and the most steam the fire makes (lb an hour) and whether that is the modern boiler's.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Grate(string id, double grate, string from, double te0, double swept, double psi, double hs, double steamMax, bool modern, double gameGrate)
        {
            try
            {
                DebugLog.Event(Main.Id, "boiler-grate", "id", id ?? "", "grate", Math.Round(grate, 2), "from", from ?? "", "game", Math.Round(gameGrate, 2), "te0", Math.Round(te0, 1), "swept", Math.Round(swept, 4),
                    "psi", Math.Round(psi, 1), "hs", Math.Round(hs, 1), "steamMax", Math.Round(steamMax, 0), "modern", modern);
            }
            catch (Exception) { }
        }

        // The weight on the drivers followed the fuel (written when it first does and at each 1,000 lb of change): the figure now, the definition's, the share that rode on the
        // drivers, the coal and water on board and when full (lb).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Grip(SteamLocomotive loco, float wod, float def, double share, double fuelLb, double fullLb)
        {
            try { DebugLog.Event(Main.Id, "engine-grip", "id", loco.id, "wod", Math.Round(wod, 0), "def", Math.Round(def, 0), "share", Math.Round(share, 3), "fuelLb", Math.Round(fuelLb, 0), "fullLb", Math.Round(fullLb, 0)); }
            catch (Exception) { }
        }

        // The first time a steam engine's smoke is read: the setting's level and the fire's mode (0 Hot, 1 Banked, 2 Out).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SteamSmokeClass(SteamLocomotive loco, int level, int mode, bool stoker, string why, bool oil = false)
        {
            try { DebugLog.Event(Main.Id, "steam-smoke-class", "id", loco.id, "level", RealisticFuelUse.SmokeLevel.Names[level], "mode", mode, "firing", oil ? "oil" : (stoker ? "stoker" : "hand"), "firingBy", oil ? "oil" : (why ?? "weight")); }   // an oil-fired engine has a burner, no stoker and no hand firing
            catch (Exception) { }
        }

        // The fireman fired (a firing is SteamSmokeModel.FiringLb of coal a sq ft burned): the mode, the burn (lb a sq ft an hour), the puff left (0 to 1), how many
        // firings this step and the game seconds since the last firing ("none" for the first).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SteamSmokeFiring(SteamLocomotive loco, int mode, float burn, float fresh, int firings, double gapS, bool host)
        {
            try { DebugLog.Event(Main.Id, "steam-smoke-fresh", "id", loco.id, "mode", mode, "burn", Math.Round(burn, 1), "fresh", Math.Round(fresh, 3), "firings", firings, "gapS", double.IsNaN(gapS) ? (object)"none" : Math.Round(gapS, 1), "host", host); }
            catch (Exception) { }
        }

        // The fire's case as the smoke reads it changed (at most one line in 5 seconds): hot, forced (the burn past what the grate burns cleanly), lowp (the pressure
        // under 90 percent of working), banked or out; the mode, the burn (lb of coal a sq ft an hour), the force (0 to 1) and the pressure share.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SteamSmokeCase(SteamLocomotive loco, string state, int mode, float burn, float force, float pf, bool host)
        {
            try { DebugLog.Event(Main.Id, "steam-smoke-case", "id", loco.id, "case", state, "mode", mode, "burn", Math.Round(burn, 1), "force", Math.Round(force, 2), "pf", Math.Round(pf, 2), "host", host); }
            catch (Exception) { }
        }

        // ---- the firebox door ----

        // The host swung the door of a steam engine (what: open; shut, with why timer or off and how many game-clock-free real seconds since the last firing; taken, the door was
        // shut by someone else before we did; left, the door was already open and is not ours). src: where the door was found, the engine's definition or its model.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void FireboxDoor(SteamLocomotive loco, string what, string key, string src, double heldS, string why = null)
        {
            try { DebugLog.Event(Main.Id, "firebox-door", "id", loco.id, "what", what, "key", key, "src", src, "heldS", Math.Round(heldS, 1), "why", why ?? "none"); }
            catch (Exception) { }
        }

        // The firebox glow: its state changed (out, banked, good, hard, flare) with the factors written (colour, light, flicker: 1 is the game's own look), the burn it read, or the
        // game's own look put back (restored).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void FireGlow(SteamLocomotive loco, string state, float color, float light, float speed, float burn)
        {
            try { DebugLog.Event(Main.Id, "fire-glow", "id", loco.id, "state", state, "color", Math.Round(color, 2), "light", Math.Round(light, 2), "speed", Math.Round(speed, 2), "burn", Math.Round(burn, 0)); }
            catch (Exception) { }
        }

        // The superheated upkeep: the first repair of an engine that was scaled (once per engine and kind in each debug log): the kind, the percent set, the base amount and the amount used.
        // repair: the share of the shop's work a percent of condition takes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Upkeep(SteamLocomotive loco, string kind, int pct, double baseAmount, double usedAmount)
        {
            try { DebugLog.Event(Main.Id, "upkeep", "id", loco.id, "kind", kind, "pct", pct, "base", Math.Round(baseAmount, 8), "used", Math.Round(usedAmount, 8)); }
            catch (Exception) { }
        }

        // Air leaks (once a round of the bleed's turns, a minute, when the number of cars bled in it is not the last line's, and the first round after the log is
        // switched on): cars in the world, cars whose pipe lost air in the round's last sweep, cars whose cylinder bled in the round, sets woken, the sweeps of a round, and one car
        // of each leak with its pressure before and after (the pipe's over one sweep, the cylinder's over cylS seconds), so the two rates can be read off one line.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AirLeak(int cars, int leaked, int bled, int woke, int every, string pipeCar, float pipeWas, float pipeNow, string cylCar, float cylWas, float cylNow, double cylSeconds)
        {
            try
            {
                DebugLog.Event(Main.Id, "air-leaks", "cars", cars, "leaked", leaked, "bled", bled, "woke", woke, "round", every,
                               "pipeCar", pipeCar ?? "none", "pipeWas", pipeCar != null ? Math.Round(pipeWas, 4) : double.NaN, "pipeNow", pipeCar != null ? Math.Round(pipeNow, 4) : double.NaN,
                               "cylCar", cylCar ?? "none", "cylWas", cylCar != null ? Math.Round(cylWas, 4) : double.NaN, "cylNow", cylCar != null ? Math.Round(cylNow, 4) : double.NaN,
                               "cylS", cylCar != null ? Math.Round(cylSeconds, 2) : double.NaN);
            }
            catch (Exception) { }
        }

        // Real air pumps: an engine's pumps, once when its record first asks: the definition, whether it has a row, the rate (psi a second: a steam engine's at full pressure, a
        // diesel's at idle; with no row the game's own) and whether it follows the engine's RPM.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AirPump(string id, string def, bool row, double rate, bool diesel)
        {
            try { DebugLog.Event(Main.Id, "air-pump", "id", id ?? "?", "def", def ?? "?", "row", row, "psiS", Math.Round(rate, 2), "followsRpm", diesel); }
            catch (Exception) { }
        }

        // Idle up for air: a diesel's notch put up for the air, and put back. The start line says what it saw (the main reservoir against its cut-in, the pipe against the feed
        // valve's target) and what it did (the notch before and after, and the pump's rate at idle and the rate the notch's RPM gives); the stop line says why, how long, the saved throttle's
        // notch it went back to, and what the engine had reached (its RPM and the pump's rate) so a short run shows the RPM and the pump followed the notch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void IdleUpOn(DieselLocomotive loco, Rec r, LocomotiveAirSystem air, double target, int was, int notch, bool aeStarting)
        {
            try
            {
                float[] table = (loco.DefinitionInfo.Definition as Model.Definition.Data.DieselLocomotiveDefinition)?.NotchRpm;
                double rpm = table != null && table.Length == 9 ? table[notch] : double.NaN;
                double mult = Main.Settings.airPumpRate;
                DebugLog.Event(Main.Id, "idle-up", "id", loco.id, "why", "air-short", "mainPsi", Math.Round(air.MainReservoir.Pressure, 1), "cutInPsi", air.compressorLimitLower, "cutOutPsi", air.compressorLimitUpper,
                               "pipePsi", Math.Round(air.BrakeLine.Pressure, 1), "targetPsi", Math.Round(target, 1), "notchWas", was, "notchNow", notch, "mu", air.IsMuEnabled, "ae", aeStarting ? "starting" : "no",
                               "rpmAtNotch", rpm, "psiSIdle", Burn.Pump.DieselRate(r.Pump, mult, r.PumpIdleRpm, r.PumpIdleRpm, r.PumpTopRpm),
                               "psiSAtNotch", Burn.Pump.DieselRate(r.Pump, mult, rpm, r.PumpIdleRpm, r.PumpTopRpm));
            }
            catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void IdleUpOff(DieselLocomotive loco, Rec r, string why, int was, int notch)
        {
            try
            {
                var air = loco.air as LocomotiveAirSystem;
                IPrimeMover pm = loco.primeMover;
                double heldS = r != null && !double.IsNaN(r.IuSince) ? Math.Max(0.0, TimeWeather.Now.TotalSeconds - r.IuSince) : double.NaN;
                DebugLog.Event(Main.Id, "idle-up-off", "id", loco.id, "why", why, "heldS", Math.Round(heldS, 0), "notchWas", was, "notchBack", notch,
                               "rpm", (object)pm != null ? Math.Round(pm.Rpms, 0) : double.NaN, "psiS", (object)air != null ? Math.Round(air.compressorRate, 2) : double.NaN,
                               "mainPsi", (object)air != null ? Math.Round(air.MainReservoir.Pressure, 1) : double.NaN, "cutInPsi", (object)air != null ? air.compressorLimitLower : double.NaN, "cutOutPsi", (object)air != null ? air.compressorLimitUpper : double.NaN,
                               "pipePsi", (object)air != null ? Math.Round(air.BrakeLine.Pressure, 1) : double.NaN,
                               "targetPsi", (object)air != null ? Math.Round(Math.Min(air.LapTrainBrakePressure, air.brakeFeedValvePressure), 1) : double.NaN,
                               "compressor", (object)air != null && air.compressorRunning);
            }
            catch (Exception) { }
        }

        // Why idle up did NOT start, debug log only: see IdleUp.SkipLine
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void IdleUpSkip(DieselLocomotive loco, string why, bool starting, bool waiting, LocomotiveAirSystem air, double target, int arm, double leftS, string by)
        {
            try
            {
                DebugLog.Event(Main.Id, "idle-up-skip", "id", loco.id, "why", why, "ae", starting ? "starting" : "no", "waiting", waiting, "mainPsi", Math.Round(air.MainReservoir.Pressure, 1),
                               "cutInPsi", air.compressorLimitLower, "cutOutPsi", air.compressorLimitUpper, "pipePsi", Math.Round(air.BrakeLine.Pressure, 1), "targetPsi", Math.Round(target, 1),
                               "compressor", air.compressorRunning, "arm", arm, "leftS", Math.Round(leftS, 0), "by", by);
            }
            catch (Exception) { }
        }

        // the Auto Engineer's start notice came before the engine had a record (nothing to note the start on): the reason idle up may not know of a departure
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void IdleUpNoRecord(DieselLocomotive loco, bool engineer, bool run)
        {
            try { DebugLog.Event(Main.Id, "idle-up-skip", "id", loco.id, "why", "ae-notice-no-record", "ae", run ? "starting" : "no", "engineer", engineer, "run", run); }
            catch (Exception) { }
        }

        // a client put the host's notch on its own copy (or let go of it)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void IdleUpClient(DieselLocomotive loco, bool on, int was)
        {
            try { DebugLog.Event(Main.Id, "idle-up-client", "id", loco.id, "on", on, "notchWas", was, "notchNow", Burn.IdleUp.Notch); }
            catch (Exception) { }
        }

        // ---- every feature that changes the game has a line that proves it ----
        // The steam lamps: an engine's headlight, cab lights and its tender's lamp went dark (the dynamo is not running) or light again
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Lamps(Rec r, Car tender, bool dark)
        {
            try { DebugLog.Event(Main.Id, "lamps", "id", (object)r.Loco != null ? r.Loco.id : "?", "dark", dark, "tender", (object)tender != null ? tender.id : "none"); }
            catch (Exception) { }
        }

        // An engine's auxiliaries as its data set them, once when its record is made: whether the air pump and the dynamo draw steam (airPump and dynamo false in the engine data: charged air tanks, a battery)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Aux(string id, bool pumpSteam, bool dynamoSteam, bool dynamoInModel)
        {
            try { DebugLog.Event(Main.Id, "aux", "id", id ?? "?", "pumpSteam", pumpSteam, "dynamoSteam", dynamoSteam, "dynamoInModel", dynamoInModel); }
            catch (Exception) { }
        }

        // A dead engine hauled: the exhaust beats went silent (no working steam) or came back
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Chuffs(string id, bool silent, bool hasSteam, bool canMove)
        {
            try { DebugLog.Event(Main.Id, "chuffs", "id", id ?? "?", "silent", silent, "hasSteam", hasSteam, "canMove", canMove); }
            catch (Exception) { }
        }

        // Air until pressure: a steam engine's own hand brake is held (its release refused) or free again, with the main reservoir and the feed pressure that decided it
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void HandHold(SteamLocomotive loco, bool held)
        {
            try
            {
                var air = loco.air as LocomotiveAirSystem;
                DebugLog.Event(Main.Id, "handbrake-hold", "id", loco.id, "held", held, "mainPsi", (object)air != null ? Math.Round(air.MainReservoir.Pressure, 1) : double.NaN,
                               "feedPsi", (object)air != null ? Math.Round(air.brakeFeedValvePressure, 1) : double.NaN, "cutOut", (object)air != null && air.IsCutOut);
            }
            catch (Exception) { }
        }

        // The main reservoir in the save (AirKeep, 1.9.10): at a save, how many engines' reservoirs were written; at a world load, each engine put back, with the psi it has now
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void MainSaved(int engines)
        {
            try { DebugLog.Event(Main.Id, "main-saved", "engines", engines); }
            catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void MainBack(string id, double psi)
        {
            try { DebugLog.Event(Main.Id, "main-back", "id", id, "mainPsi", Math.Round(psi, 1)); }
            catch (Exception) { }
        }

        // ... and each release the hold refused (shown: the "Low air pressure" note was put on this player's screen)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void HandRefused(SteamLocomotive loco, bool shown)
        {
            try
            {
                var air = loco.air as LocomotiveAirSystem;
                DebugLog.Event(Main.Id, "handbrake-refused", "id", loco.id, "mainPsi", (object)air != null ? Math.Round(air.MainReservoir.Pressure, 1) : double.NaN,
                               "feedPsi", (object)air != null ? Math.Round(air.brakeFeedValvePressure, 1) : double.NaN, "shown", shown);
            }
            catch (Exception) { }
        }

        // The radiator fans: told to stop (the engine is shut down) or to turn again; share is where their speed is on the way (1 full, 0 stopped)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Fans(string id, bool stop, double share)
        {
            try { DebugLog.Event(Main.Id, "fans", "id", id ?? "?", "stop", stop, "share", Math.Round(share, 2)); }
            catch (Exception) { }
        }

        // The F7B Steam Generator Car's paint, at a world load: the stock F7B's paint rows found, the rows and Customize panels copied to the car
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void F7bPaint(int stock, int rows, int panels)
        {
            try { DebugLog.Event(Main.Id, "f7b-paint", "stockRows", stock, "rows", rows, "panels", panels); }
            catch (Exception) { }
        }

        // What an engine costs: a price this mod changed, the game's and ours; once for each pair while the log is on
        private static readonly HashSet<long> Priced = new HashSet<long>();
        private static int _pricedGen = -1;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Price(string what, int game, int ours)
        {
            try
            {
                if (_pricedGen != Main.DebugGen) { _pricedGen = Main.DebugGen; Priced.Clear(); }
                if (!Priced.Add(((long)game << 32) ^ (uint)ours)) return;
                DebugLog.Event(Main.Id, "price", "what", what ?? "?", "game", game, "ours", ours);
            }
            catch (Exception) { }
        }

        // ... and a steam engine's price terms (the water term and its thirst multiplier, the onboard supplies), the game's and ours; once for each distinct set while the log is on
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PriceTerms(int gameWater, int water, float gameThirst, float thirst, int gameSupplies, int supplies)
        {
            try
            {
                if (_pricedGen != Main.DebugGen) { _pricedGen = Main.DebugGen; Priced.Clear(); }
                if (!Priced.Add(((long)water << 40) ^ ((long)supplies << 20) ^ (uint)gameWater)) return;
                DebugLog.Event(Main.Id, "price", "what", "steam-engine", "gameWater", gameWater, "water", water, "gameThirst", Math.Round(gameThirst, 3), "thirst", Math.Round(thirst, 3), "gameSupplies", gameSupplies, "supplies", supplies);
            }
            catch (Exception) { }
        }

        // Passenger heat: one line a game minute for each engine or heater car that serves cars: the cars it heats, those the station or a shop warms for it, the steam they
        // draw (line loss in) and its fuel, the outside temperature, the cars it could not serve, its line pressure and its ceiling
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Heat(string id, Rec r, double now, double psig, double cap)
        {
            try
            {
                DebugLog.Event(Main.Id, "heat", "id", id ?? "?", "t", now, "cars", r.HeatCars, "freeCars", r.HeatFreeCars, "steamLbH", Math.Round(r.HeatLbH, 1), "outF", Math.Round(r.HeatOutF, 1), "short", r.HeatShort,
                               "linePsi", Math.Round(psig, 1), "capLbH", double.IsInfinity(cap) ? double.NaN : Math.Round(cap, 0));
            }
            catch (Exception) { }
        }

        // The steam heater car and the platform water fill: one line a game minute: whether it can heat (why not: the Heat tab's code), the steam it makes, and its water
        // and fuel before and after this second (filling: it stands at a platform and takes water)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void HeaterCar(string id, double now, bool ready, int why, double steamLbH, double water, double waterAfter, double fuel, double fuelAfter, bool filling)
        {
            try
            {
                DebugLog.Event(Main.Id, "heater-car", "id", id ?? "?", "t", now, "ready", ready, "why", why, "steamLbH", Math.Round(steamLbH, 1), "waterGal", Math.Round(water, 3), "waterAfter", Math.Round(waterAfter, 3),
                               "fuelGal", Math.Round(fuel, 3), "fuelAfter", Math.Round(fuelAfter, 3), "filling", filling);
            }
            catch (Exception) { }
        }

        // An auto-stopped (or idling) diesel's model loaded and the game reset its idle timer itself (its bell and horn observers, AutoStop.Touched): not a touch, so no
        // start and no new idle spell. One line a model load, only when the timer did change.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ModelLoadNoTouch(string id, bool off, bool byAuto)
        {
            try { DebugLog.Event(Main.Id, "diesel-model-load", "id", id ?? "?", "touch", false, "running", !off, "by", off ? (byAuto ? "auto" : "hand") : "-"); }
            catch (Exception) { }
        }

        // Tie down standing cars: one line a cut tied: its first car, its size, the hand brakes the game's rule asks, those already set, those set now (engines: how many of them are
        // dead locomotives' own), why (stood: a cut with nothing that can make air stood its minute; dead-train: such a cut had a locomotive in it; cars-changed: a tied cut lost or gained cars, tied at once)
        // and the ids of the cars braked now.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void TieDown(string firstCar, int cars, int want, int have, int set, int engines, string why, string braked)
        {
            try { DebugLog.Event(Main.Id, "tie-down", "first", firstCar ?? "?", "cars", cars, "want", want, "have", have, "set", set, "engines", engines, "why", why ?? "?", "braked", braked ?? ""); }
            catch (Exception) { }
        }

        // A locomotive that is ready is coupled to a marked cut: the mod's own hand brakes released, the cars whose marks were cleared, the steam engines whose own hand
        // brake waits for their hold (held), the locomotive, its looks in a row able to make air, its main reservoir and its feed valve pressure (NaN: no main reservoir to read)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void TieRelease(string firstCar, int cars, int released, int marks, int held, Car engine, int looks)
        {
            try
            {
                var la = (object)engine != null ? engine.air as LocomotiveAirSystem : null;
                bool main = (object)la != null && (object)la.MainReservoir != null;
                DebugLog.Event(Main.Id, "tie-release", "first", firstCar ?? "?", "cars", cars, "released", released, "marks", marks, "held", held, "engine", (object)engine != null ? engine.id : "?", "airLooks", looks,
                               "mainPsi", main ? Math.Round(la.MainReservoir.Pressure, 1) : double.NaN, "feedPsi", main ? Math.Round(la.brakeFeedValvePressure, 1) : double.NaN);
            }
            catch (Exception) { }
        }

        // A marked cut moved: its cut size is forgotten (standing again it is tied again); kept: the hand brakes still noted as the mod's own
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void TieForget(string firstCar, int cars, int kept)
        {
            try { DebugLog.Event(Main.Id, "tie-forget", "first", firstCar ?? "?", "cars", cars, "kept", kept); }
            catch (Exception) { }
        }

        // A hand brake this mod set was found released by someone else: its note is gone, the car's next hand brake is not the mod's
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void TieNote(string car, int cars)
        {
            try { DebugLog.Event(Main.Id, "tie-note-gone", "car", car ?? "?", "cars", cars); }
            catch (Exception) { }
        }

        // MU main reservoirs joined: one line when the number of joined diesel units in the world changes
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void MuJoin(int units)
        {
            try { DebugLog.Event(Main.Id, "mu-air", "joinedUnits", units); }
            catch (Exception) { }
        }

        // A unit seen to be a slug of Locomotive Traction: one line the first time this car is seen, so a log shows what the mod stopped doing for it. `gamePm` is true when
        // it carries the game's own prime mover (Locomotive Traction replaces it for a slug, so normally false).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Slug(string id, string def, bool gamePm)
        {
            try { DebugLog.Event(Main.Id, "slug", "id", id ?? "?", "def", def ?? "?", "gamePm", gamePm, "off", "burn,autostop,start,shutdown,compressor,tab,feed,fueling,leaks,tie"); }
            catch (Exception) { }
        }

        // Diesel Compressor RPM: found at the world load, so the air leaks and the pump's rate stand down
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void DocFound(bool running)
        {
            try { DebugLog.Event(Main.Id, "compat", "doc", running, "airLeaks", !running && Main.Settings.airLeaks, "pumpRate", running ? "his" : "ours"); }
            catch (Exception) { }
        }

        // ---- the world ----

        // A world was entered (Hooks.EnterWorld): the settings in force there, and whether this game is the host.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WorldIn(bool host)
        {
            try
            {
                lock (Held) { Fresh(); Held.Clear(); Kind.Clear(); }
                DebugLog.Event(Main.Id, "world", "host", host);
                Main.LogSettings("world-settings", Cfg.Now);
            }
            catch (Exception) { }
        }

        // The world is being left or the mod stood down: every open notice episode ends with it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WorldEnd()
        {
            try
            {
                lock (Held)
                {
                    Fresh();
                    string[] ids = new string[Held.Count];
                    Held.Keys.CopyTo(ids, 0);
                    for (int i = 0; i < ids.Length; i++) EndLocked(ids[i], "world");
                    Kind.Clear();
                }
                DebugLog.Event(Main.Id, "world-end");
            }
            catch (Exception) { }
        }

        // An order met a banked fire and a train over twice the engine's own weight: the pounds behind it, the engine's own, what the Hot request answered.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BankedHeavy(string id, double trailLb, double engineLb, string why, int mph)
        {
            try { DebugLog.Event(Main.Id, "banked-heavy", "id", id, "trailLb", Math.Round(trailLb), "engineLb", Math.Round(engineLb), "why", why, "mph", mph); }
            catch (Exception) { }
        }

        // A failure the mod counted (Hooks.Failed): where, what kind, and how many so far; the stand-down is its own line.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Failed(string where, string type, int count, bool standDown)
        {
            try
            {
                DebugLog.Event(Main.Id, "failed", "where", where, "type", type, "n", count);
                if (standDown) DebugLog.Event(Main.Id, "stood-down", "failures", count);
            }
            catch (Exception) { }
        }
    }
}
