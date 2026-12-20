using System;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // The Auto Engineer's notch timer (game bug 13), game-free, for diesel locomotives only (a steam engine's regulator is never held). The planner (RolloutActionSet) lets a throttle step
    // happen only when the plan's clock has passed the actuator's NotchAllowedAtT, and after a step it sets that to t + 2 s;
    // but every replan (about every half second) starts its plan with NotchAllowedAtT = 0, so the 2 s are forgotten and the next
    // replan steps again: the throttle walks 0 to 8 in about four seconds. The brakes carry their real seconds into each plan
    // (SecondsUntilDeepenAllowed and ReleaseAllowedAtT); this carries the real seconds since the throttle last changed the same way.
    // The rule: NotchAllowedAtT = max(0, 2 - secondsSinceTheLastChange - DecisionLatency).
    // That one clock gates ThrottleUp AND ThrottleDown in the game's list, so a held plan could not lower the notch and braked instead
    // (a player's lone SW1). A crew notches down at once: while this timer owns a plan, CrewHooks offers ThrottleDown where only the clock withheld it; only a step UP waits.
    internal static class Notch
    {
        // RolloutActuatorTiming.NotchSlewIntervalSeconds, a public const float of 2, is the planner's own
        // notch interval (the game sets NotchAllowedAtT = t + 2 after a throttle action, the same number as a literal).
        internal const float IntervalSeconds = 2f;
        // The "Notch delay" setting, whole seconds, the game's 2 s to 10 s. A saved file can hold anything: Seconds takes it to a whole number in range (a NaN is 2).
        internal const int MinDelay = 2, MaxDelay = 10;
        internal static int Seconds(double v)
        {
            if (double.IsNaN(v)) return MinDelay;
            double r = Math.Round(v, MidpointRounding.AwayFromZero);
            return r < MinDelay ? MinDelay : r > MaxDelay ? MaxDelay : (int)r;
        }
        internal const float Eighth = 0.125f;
        // Float noise: a throttle written 4 fixed steps after the plan began is seen 2 s - 4 steps later by the next plan, 2 - 1.92 - 0.08 = 0 give or take
        // a float's last bit; under this many seconds the interval counts as over, so the cadence is 2 s and not 2 s or 2.5 s by luck.
        internal const float Slop = 0.005f;
        // how long after a planner call a throttle change still counts as the Auto Engineer's own (the debug log's ae field)
        internal const float AeWindow = 1.5f;

        internal sealed class Rec
        {
            internal int Q = int.MinValue;                      // the throttle in eighths as last seen or written; MinValue: nothing seen yet
            internal float T = float.NegativeInfinity;          // fixed time of the last change; -inf: not known
            internal float AeUntil = float.NegativeInfinity;    // the planner asked about this engine up to this fixed time
            internal string Id;                                 // the car's id, noted when the planner asks (for the debug log)
            internal float LoggedT = float.NaN;                 // the change a hold was last logged for
            internal float DownLoggedT = float.NaN;             // The change a down step offered inside the delay was last logged for
            // the load meter (a diesel's traction motor amps), read each time the planner or the start asks: since the last notch change
            internal float Peak;                                // the most the needle has shown
            internal float RiseA, RiseT = float.NegativeInfinity;   // the needle as it last climbed, and when: "steady" is the seconds since
            internal float SampT = float.NaN, SampV;            // the last speed sample (a second or more old), for the train's own rate of gain
            internal float Accel;                               // m/s2 over the last such sample
            internal float AmpsLoggedT = float.NegativeInfinity;   // the last amps hold line
            internal bool Patient;                              // the last UpHold let a step go because it had waited PatienceS (a loading or rising hold that would not end)
            internal bool Starting;                             // a start from a stop is under way (see Sample): only then do loading and rising hold a step up
            internal bool NotStart;                             // the last UpHold let a step go that a loading or rising hold would have held, because no start is under way
        }

        private static ConditionalWeakTable<object, Rec> _recs = new ConditionalWeakTable<object, Rec>();
        // The interval each planner search is running on (RolloutSearch.Apply holds the next step that long after a throttle step), marked as the search begins, so two engineers
        // on two intervals never see each other's. Unmarked: the game's own.
        internal sealed class Mark { internal float Interval = IntervalSeconds; }
        private static ConditionalWeakTable<object, Mark> _marks = new ConditionalWeakTable<object, Mark>();
        internal static void MarkSearch(object search, float interval)
        {
            if (!_marks.TryGetValue(search, out Mark m)) { if (interval == IntervalSeconds) return; m = new Mark(); _marks.Add(search, m); }
            m.Interval = interval;
        }
        internal static float IntervalOf(object search) => search != null && _marks.TryGetValue(search, out Mark m) ? m.Interval : IntervalSeconds;
        // A plan the timer owns (a diesel's, the setting on, the host), marked as its search begins and keyed by that search's own action buffer (RolloutSearch._actionBuffer, one per
        // search, the array both of its RolloutActionSet.Enumerate calls fill), so the call that lists a node's actions knows its plan without the search. Unmarked: not ours, the game's list.
        // Pending: the root offered a down step inside the delay and the debug line waits for the plan's choice (written as the same search begins its next plan).
        internal sealed class Plan
        {
            internal bool Ours;
            internal Rec Rec;
            internal bool Pending; internal float LeftS; internal int Q, To;
        }
        private static ConditionalWeakTable<object, Plan> _plans = new ConditionalWeakTable<object, Plan>();
        internal static Plan MarkPlan(object buffer, bool ours, Rec rec)
        {
            if (buffer == null) return null;
            if (!_plans.TryGetValue(buffer, out Plan p)) { if (!ours) return null; p = new Plan(); _plans.Add(buffer, p); }
            p.Ours = ours; p.Rec = ours ? rec : null;
            return p;
        }
        internal static Plan PlanOf(object buffer) => buffer != null && _plans.TryGetValue(buffer, out Plan p) ? p : null;
        internal static int Offered;   // down steps offered inside the delay since the world load (gate evidence)
        // the planner's two calls: BeginTick stashes the seconds, RolloutSearch.Begin takes them
        private static bool _has;
        private static float _stash;
        private static Rec _stashRec;   // The engine's record beside the seconds (the debug line's id and its once-a-change pacing)
        internal static float LastStash = float.NaN;   // the last value stashed (gate evidence)
        internal static int Stashes;

        // Every cache and latch is dropped at a world load (statics survive a mod-set change).
        internal static void Reset()
        {
            _recs = new ConditionalWeakTable<object, Rec>();
            _marks = new ConditionalWeakTable<object, Mark>();
            _plans = new ConditionalWeakTable<object, Plan>();
            _has = false; _stash = 0f; _stashRec = null; LastStash = float.NaN; Stashes = 0; Offered = 0;
        }

        internal static int Quant(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return int.MinValue + 1;
            return (int)Math.Round(v * 8f);   // Mathf.RoundToInt's rounding: to even
        }

        private static Rec Of(object key)
        {
            if (!_recs.TryGetValue(key, out Rec r)) { r = new Rec(); _recs.Add(key, r); }
            return r;
        }

        // The game's own write of a throttle (its observer set the adapter's throttle): the change, to the eighth, at this fixed time.
        // Returns the seconds since the change before this one (+inf when not known) when it IS a change, else NaN.
        internal static float Wrote(object key, float value, float now)
        {
            Rec r = Of(key);
            int q = Quant(value);
            if (r.Q == q) return float.NaN;
            bool first = r.Q == int.MinValue;
            float prev = first ? float.PositiveInfinity : (float.IsNegativeInfinity(r.T) ? float.PositiveInfinity : now - r.T);
            r.Q = q;
            r.T = first ? float.NegativeInfinity : now;   // the first sighting is the observer's own start-up call, not a change
            NewNotch(r, now);
            return prev;
        }

        // The real seconds since this engine's throttle last changed, asked as the planner begins: a throttle that differs from what was
        // written was changed some other way, and is counted from now (it is seen at most half a second late). +inf: not known.
        internal static float Since(object key, float throttle01, float now)
        {
            Rec r = Of(key);
            int q = Quant(throttle01);
            if (r.Q == int.MinValue) { r.Q = q; return float.PositiveInfinity; }
            if (q != r.Q) { r.Q = q; r.T = now; NewNotch(r, now); return 0f; }
            if (float.IsNegativeInfinity(r.T)) return float.PositiveInfinity;
            float s = now - r.T;
            return s < 0f ? float.PositiveInfinity : s;   // a clock that went back is no hold
        }

        internal static void MarkAe(object key, float now, string id) { Rec r = Of(key); r.AeUntil = now + AeWindow; r.Id = id; }
        internal static bool IsAe(object key, float now) => Of(key).AeUntil >= now;
        internal static Rec Peek(object key) => Of(key);

        // The rule. since +inf (not known) or NaN: nothing is held.
        internal static float AllowedAt(float since, float latency) => AllowedAt(since, latency, IntervalSeconds);
        internal static float AllowedAt(float since, float latency, float interval)
        {
            if (float.IsNaN(since) || float.IsPositiveInfinity(since)) return 0f;
            float l = float.IsNaN(latency) || latency < 0f ? 0f : latency;
            float a = interval - since - l; return a > Slop ? a : 0f;
        }

        // The start: the game's own starting loop writes the notch it wants every half second with no timer.
        // A diesel gets the same rule going UP: held while the interval since the last change hasn't passed, else one notch toward the wanted one. Closing the
        // throttle in the start loop (a wanted notch at or under the one it is on) is never held: the game's own figure goes through. (The planner's own closes:
        // a plan this timer owns may step down at any replan, CrewHooks.Offer; the game's own clock would gate a close notch by notch too.)
        internal static float StartLimit(float current, float want, float since, float latency) => StartLimit(current, want, since, latency, IntervalSeconds);
        internal static float StartLimit(float current, float want, float since, float latency, float interval) => StartLimit(current, want, since, latency, interval, false);
        // ampsHeld: the load meter says wait (UpHold): a step up is refused whatever the clock says. A step down is never refused.
        internal static float StartLimit(float current, float want, float since, float latency, float interval, bool ampsHeld)
        {
            if (float.IsNaN(want) || float.IsNaN(current)) return want;
            int d = Quant(want) - Quant(current);
            if (d <= 0) return want;
            if (ampsHeld || AllowedAt(since, latency, interval) > 0f) return current;
            return current + Eighth;
        }

        // ---- the load meter ----
        // A crew does not notch up by the clock. It watches the ammeter: each notch sends the needle up, and the next notch waits until it has come back (the train is
        // moving, the back voltage is taking the current down) or has settled; and it does not notch up while the train is already gaining speed as fast as it is asked
        // to. The meter is the game's own: a diesel's per-motor current (IPrimeMover.Amps, the cab's ammeter), read by CrewHooks for the lead unit with the traction motor's ratings
        // (TractionMotorSpec, shown in the debug line); no meter readable means no hold (the clock alone, as before). The ratings are not a bar of their own: on a grade the current is set by the
        // pull the grade needs, not by the notch, so a bar at the continuous or the short-time rating would pin a heavy train at the notch it had. An overloaded needle that is still climbing is
        // held as any climbing needle is, and one that has settled may go on to the next notch (the game's regulator holds the demand to the short-time rating whatever the notch).
        // FallFrac: the needle has "come back" at this share of its peak since the notch. SteadyS: or it has not climbed this long (a plateau is a settled meter,
        // so a train that cannot gain speed still gets its notches). RiseFrac and RiseMinA: a climb is more than this over the last steady reading (float noise and the
        // generator's own lag are no climb). CrawlMps, CrawlGapS: under 3 mph the load comes on slowly (the game's own regulator takes 6.7 s for its whole range, and
        // a locomotive with a slower load-up many seconds), so the least gap between notches there is the longer one. SampleS: the span the train's rate of gain is taken over.
        // LoadedEnough: a source that says how much of the notch's power the engine has taken up (LoadState) must say at least this much before the next notch.
        internal const float LoadedEnough = 0.98f;
        // PatienceS: a hold for loading or for a climbing needle ends this many seconds after the last notch change whatever the readings say (a unit that never reports loaded, a needle that
        // oscillates 3 to 10 percent for ever). 20 s: a notch's load-up is done well inside it (the game's regulator takes 6.7 s for its whole range; Locomotive Traction's 28 s is for no load to full, and
        // the one notch a step adds is a fraction of that), and a crew that has watched a needle for 20 s without it settling goes on. The gap, the plan's speed and the train's gain end by physics and are not bound.
        internal const float PatienceS = 20f;
        // The start. The loading and rising holds are for a train starting from a stop (the engine takes up each notch while the train is still crawling or has just begun to move, and
        // the needle's climb is the load coming on). Outside a start (a notch up at speed: a rebuild after another mod closed the throttle on a climb) the current climbs because the train slows, and
        // the notch goes on the notch delay alone (the crawl gap, the plan's speed and the train's gain are not touched). A start begins when a look finds the train under CrawlMps. It ends at the
        // first look that finds the train at the plan's speed here (the plan's speed known and the train at or over it), or the throttle closed (idle) while the train is over CrawlMps. It does
        // not end when the throttle reaches the notch the planner wants: the planner decides that after the meter has been read (CrewHooks.BeforeBeginTick), so it is not known where the hold is applied.
        internal const float FallFrac = 0.9f, SteadyS = 4f, RiseFrac = 1.02f, RiseMinA = 5f, CrawlMps = 1.34f, CrawlGapS = 5f, SampleS = 1f, AmpsLogEveryS = 3f;

        internal static void NewNotch(Rec r, float now) { r.Peak = 0f; r.RiseA = 0f; r.RiseT = now; r.Patient = false; }

        // The meter and the speed, noted at each look (the planner's replan, the start's half second): the peak since the notch, whether the needle is still climbing,
        // and the train's rate of gain over the last second or more.
        internal static void Sample(Rec r, float now, float amps, float speedMps) => Sample(r, now, amps, speedMps, float.NaN, 1);
        // targetMps the plan's speed here (NaN: none), q the notch the throttle is on, in eighths
        internal static void Sample(Rec r, float now, float amps, float speedMps, float targetMps, int q)
        {
            if (!float.IsNaN(speedMps))
            {
                if (speedMps < CrawlMps) r.Starting = true;
                else if (q <= 0 || (!float.IsNaN(targetMps) && targetMps > 0f && speedMps >= targetMps)) r.Starting = false;
            }
            if (!float.IsNaN(amps) && amps > 0f)
            {
                if (amps > r.Peak) r.Peak = amps;
                if (amps > r.RiseA * RiseFrac + RiseMinA) { r.RiseA = amps; r.RiseT = now; }
                else if (amps < r.RiseA) r.RiseA = amps;   // coming back: the next climb is measured from here
            }
            if (float.IsNaN(speedMps)) return;
            float dt = now - r.SampT;
            if (float.IsNaN(r.SampT) || dt < 0f || dt > 5f * SampleS) { r.SampT = now; r.SampV = speedMps; r.Accel = 0f; }
            else if (dt >= SampleS) { r.Accel = (speedMps - r.SampV) / dt; r.SampT = now; r.SampV = speedMps; }
        }

        // Why a notch UP waits (null: it may go). q is the notch it is on, in eighths (off idle, the first notch is never held). speedMps the train's, targetMps the plan's speed
        // here (NaN: no plan, as in the start), capMps2 the gentle-acceleration rate (0: not in force), loaded how much of the notch's power the engine has taken up (LoadState; NaN: unknown, the meter alone). heldS: how long, for the plan's clock (the planner replans every half second, so
        // only that it is over zero matters). Down is not here: a notch down is never held.
        internal static string UpHold(Rec r, int q, float since, float now, float amps, float cont, float shortA, float speedMps, float targetMps, float capMps2, float loaded, float interval, out float heldS)
        {
            heldS = 0f;
            if (q <= 0 || r == null || float.IsNaN(amps) || !(cont > 0f)) return null;
            if (speedMps < CrawlMps)
            {
                float need = interval > CrawlGapS ? interval : CrawlGapS;
                if (since < need) { heldS = need - since; return "gap"; }
            }
            heldS = interval;
            bool patient = since >= PatienceS;   // (+infinity, not known, counts: a hold with no known start is not held for ever)
            r.Patient = false; r.NotStart = false;
            bool unloaded = !float.IsNaN(loaded) && loaded < LoadedEnough;
            bool climbing = !(amps <= FallFrac * r.Peak || now - r.RiseT >= SteadyS);
            if (!r.Starting) { if (unloaded || climbing) r.NotStart = true; }   // no start under way: no loading or rising hold, the notch goes on the notch delay (debug why=not-start)
            else
            {
                if (unloaded) { if (!patient) return "loading"; r.Patient = true; }
                if (climbing) { if (!patient) return "rising"; r.Patient = true; }
            }
            if (!float.IsNaN(targetMps) && targetMps > 0f && speedMps >= targetMps) return "at-target";
            if (capMps2 > 0f && r.Accel >= capMps2) return "gaining";
            heldS = 0f;
            return null;
        }

        internal static void Stash(float allowedAt) { _has = true; _stash = allowedAt; LastStash = allowedAt; Stashes++; }
        internal static void StashRec(Rec rec) { _stashRec = rec; }
        internal static void ClearStash() { _has = false; _stashRec = null; }
        internal static bool Take(out float allowedAt) { allowedAt = _stash; bool h = _has; _has = false; return h; }
        internal static Rec TakeRec() { Rec r = _stashRec; _stashRec = null; return r; }
    }
}
