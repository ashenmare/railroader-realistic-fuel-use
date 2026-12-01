using System;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // The Auto Engineer's notch timer (0.5.3, game bug 13), game-free, for diesel locomotives only (a steam engine's regulator is never held). The planner (RolloutActionSet) lets a throttle step
    // happen only when the plan's clock has passed the actuator's NotchAllowedAtT, and after a step it sets that to t + 2 s;
    // but every replan (about every half second) starts its plan with NotchAllowedAtT = 0, so the 2 s are forgotten and the next
    // replan steps again: the throttle walks 0 to 8 in about four seconds. The brakes carry their real seconds into each plan
    // (SecondsUntilDeepenAllowed and ReleaseAllowedAtT); this carries the real seconds since the throttle last changed the same way.
    // The rule: NotchAllowedAtT = max(0, 2 - secondsSinceTheLastChange - DecisionLatency).
    // 1.6.5: that one clock gates ThrottleUp AND ThrottleDown in the game's list, so a held plan could not lower the notch and braked instead
    // (a player's lone SW1). A crew notches down at once: while this timer owns a plan, CrewHooks offers ThrottleDown where only the clock withheld it; only a step UP waits.
    internal static class Notch
    {
        // RolloutActuatorTiming.NotchSlewIntervalSeconds, a public const float of 2, is the planner's own
        // notch interval (the game sets NotchAllowedAtT = t + 2 after a throttle action, the same number as a literal).
        internal const float IntervalSeconds = 2f;
        // Since 0.5.5: the "Notch delay" setting, whole seconds, the game's 2 s to 10 s. A saved file can hold anything: Seconds takes it to a whole number in range (a NaN is 2).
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
            internal float DownLoggedT = float.NaN;             // 1.6.5: the change a down step offered inside the delay was last logged for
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
        // 1.6.5: a plan the timer owns (a diesel's, the setting on, the host), marked as its search begins and keyed by that search's own action buffer (RolloutSearch._actionBuffer, one per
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
        private static Rec _stashRec;   // 1.6.5: the engine's record beside the seconds (the debug line's id and its once-a-change pacing)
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
            return prev;
        }

        // The real seconds since this engine's throttle last changed, asked as the planner begins: a throttle that differs from what was
        // written was changed some other way, and is counted from now (it is seen at most half a second late). +inf: not known.
        internal static float Since(object key, float throttle01, float now)
        {
            Rec r = Of(key);
            int q = Quant(throttle01);
            if (r.Q == int.MinValue) { r.Q = q; return float.PositiveInfinity; }
            if (q != r.Q) { r.Q = q; r.T = now; return 0f; }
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
        // since 1.6.5 a plan this timer owns may step down at any replan, CrewHooks.Offer; the game's own clock would gate a close notch by notch too.)
        internal static float StartLimit(float current, float want, float since, float latency) => StartLimit(current, want, since, latency, IntervalSeconds);
        internal static float StartLimit(float current, float want, float since, float latency, float interval)
        {
            if (float.IsNaN(want) || float.IsNaN(current)) return want;
            int d = Quant(want) - Quant(current);
            if (d <= 0) return want;
            if (AllowedAt(since, latency, interval) > 0f) return current;
            return current + Eighth;
        }

        internal static void Stash(float allowedAt) { _has = true; _stash = allowedAt; LastStash = allowedAt; Stashes++; }
        internal static void StashRec(Rec rec) { _stashRec = rec; }
        internal static void ClearStash() { _has = false; _stashRec = null; }
        internal static bool Take(out float allowedAt) { allowedAt = _stash; bool h = _has; _has = false; return h; }
        internal static Rec TakeRec() { Rec r = _stashRec; _stashRec = null; return r; }
    }
}
