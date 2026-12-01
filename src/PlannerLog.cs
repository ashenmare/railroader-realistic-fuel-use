using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using Model;
using Model.AI;
using Model.AI.SpeedControl;
using Model.AI.SpeedControl.Rollout;

namespace RealisticFuelUse
{
    // The debug log's "planner" line, everything the Auto Engineer decides a replan from, so a stop nobody can explain
    // (MoW 1 easing off before the sharp curves on the climb to Walker) can be read off the log. Debug only: with the log off every hook
    // returns at once and nothing is kept; play is unchanged either way (nothing here writes to the game).
    //   targets: AutoEngineer.SetTargets(Targets), the planner's list of (speed, distance, reason) with its max speed, hard ceiling, the
    //     average grade under and ahead, mode, stop announcement and next signal. Kept per engineer.
    //   inputs: a postfix on RolloutController.BeginTick keeps RolloutControllerInputs (speed, throttle, brake pipe, independent lever, the
    //     brake timers, the route and speed profile ahead at the plan-local odometer) for the controller. BeginTick's first statement is
    //     Result = default, so its Result is never the decision (an earlier version read it there and logged action=none for
    //     every line).
    //   decision: a postfix on RolloutController.Pump, the call that finishes the search and sets Result (Translate).
    //     It reads Result (the action kind, notch, brakes, cost) and the search's per-root kinds and best costs (LastRootKind, LastRootBestCost).
    // A line (why=decision, or easing) when the chosen action kind changes, and on every non-Hold decision at most once a second per engine;
    // the easing word when the kind changes into ThrottleDown or a BrakeApply while the binding target has not changed. A line when the binding
    // target (the slowest one ahead) changes its reason or its speed by a mile an hour (why=target), when the targets list changes its count, and
    // every 30 game-clock seconds while the train moves; those carry the last real decision. Its own patches and its own latch: a failure here
    // never touches the notch timer's hooks.
    internal static class PlannerLog
    {
        internal static bool On;
        private static int _failures;
        private const int MaxFailures = 5;
        private static readonly float[] Ahead = { 0f, 50f, 100f, 200f, 400f, 800f };
        private static MethodInfo _setTargetsM, _after, _before, _pumpM, _afterPump;

        private sealed class Rec
        {
            internal AutoEngineer.Targets Targets;
            internal int LastKind = int.MinValue;   // the last decision's kind (-1: an invalid result), int.MinValue: none yet
            internal bool HasDecision, TargetMoved; internal RolloutCommand Decision;
            internal string BindReason; internal int BindMph = int.MinValue; internal int Count = -1;
            internal float LastT = float.NegativeInfinity, DecisionT = float.NegativeInfinity;
        }
        private static readonly ConditionalWeakTable<AutoEngineer, Rec> Recs = new ConditionalWeakTable<AutoEngineer, Rec>();

        // what the controller was given at BeginTick, kept for the Pump that decides (the controller is the AE's, one search in flight)
        private sealed class Held
        {
            internal AutoEngineer Ae; internal RouteProfile Route; internal SpeedProfile Profile;
            internal float OdometerM, SpeedMps, PipePsi, IndependentLever01, Throttle01, DeepenS, ReleaseS; internal bool Bailed;
        }
        private static readonly ConditionalWeakTable<RolloutController, Held> Helds = new ConditionalWeakTable<RolloutController, Held>();

        internal static void Patch(Harmony harmony, MethodInfo beginTick)
        {
            On = false;
            try
            {
                _setTargetsM = typeof(AutoEngineer).GetMethod("SetTargets", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(AutoEngineer.Targets) }, null);
                if (beginTick == null || _setTargetsM == null) { Main.Log?.Warning("Realistic Steam and Fuel Use: the debug log's planner line is off on this game version (its planner isn't as expected); the rest of the mod works"); return; }
                _before = typeof(PlannerLog).GetMethod(nameof(BeforeSetTargets), BindingFlags.Static | BindingFlags.NonPublic);
                _after = typeof(PlannerLog).GetMethod(nameof(AfterBeginTick), BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(_setTargetsM, prefix: new HarmonyMethod(_before));
                harmony.Patch(beginTick, postfix: new HarmonyMethod(_after));
                On = true;
                // the decision hook: Pump() and the search's per-root arrays; without them the other rows still work (they carry no decision)
                _pumpM = typeof(RolloutController).GetMethod("Pump", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                bool roots = typeof(RolloutController).GetProperty("LastRootKind", BindingFlags.Instance | BindingFlags.Public) != null
                          && typeof(RolloutController).GetProperty("LastRootBestCost", BindingFlags.Instance | BindingFlags.Public) != null
                          && typeof(RolloutController).GetProperty("LastRootCount", BindingFlags.Instance | BindingFlags.Public) != null
                          && typeof(RolloutController).GetProperty("Result", BindingFlags.Instance | BindingFlags.Public) != null;
                if (_pumpM == null || _pumpM.ReturnType != typeof(bool) || !roots) { _pumpM = null; if (DebugLog.On) DebugLog.Event(Main.Id, "planner-off", "why", "RolloutController.Pump or its LastRoot members are not as expected: no decision rows"); }
                else
                {
                    try
                    {
                        _afterPump = typeof(PlannerLog).GetMethod(nameof(AfterPump), BindingFlags.Static | BindingFlags.NonPublic);
                        harmony.Patch(_pumpM, postfix: new HarmonyMethod(_afterPump));
                    }
                    catch (Exception e)
                    {
                        try { harmony.Unpatch(_pumpM, _afterPump); } catch (Exception) { }
                        _pumpM = null;
                        if (DebugLog.On) DebugLog.Event(Main.Id, "planner-off", "why", "the Pump hook would not go on: no decision rows: " + PathClean.CleanText(e.Message));
                    }
                }
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: the debug log's planner line is off (its hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                try { if (_setTargetsM != null && _before != null) harmony.Unpatch(_setTargetsM, _before); } catch (Exception) { }
                try { if (beginTick != null && _after != null) harmony.Unpatch(beginTick, _after); } catch (Exception) { }
                try { if (_pumpM != null && _afterPump != null) harmony.Unpatch(_pumpM, _afterPump); } catch (Exception) { }
            }
        }

        private static void Failed(string where, Exception failure)
        {
            if (++_failures == MaxFailures)
            {
                On = false;
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: the debug log's planner line is off for this session after repeated errors (" + where + "): " + PathClean.CleanText(failure.Message)); } catch (Exception) { }
            }
        }

        // the planner hands the engineer its targets
        private static void BeforeSetTargets(AutoEngineer __instance, AutoEngineer.Targets targets)
        {
            if (!On || !DebugLog.On) return;
            try { if ((object)__instance != null) Recs.GetOrCreateValue(__instance).Targets = targets; }
            catch (Exception failure) { Failed("the targets", failure); }
        }

        // a replan has begun: keep its inputs for the Pump that decides, and write the target rows
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AfterBeginTick(RolloutController __instance, ref RolloutControllerInputs __0)
        {
            if (!On || !DebugLog.On) return;
            try { Consider(__instance, ref __0); }
            catch (Exception failure) { Failed("the replan", failure); }
        }

        // the search is done (Pump returns false) and Result is the decision
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AfterPump(RolloutController __instance, bool __result)
        {
            if (__result || !On || !DebugLog.On) return;
            try { Decide(__instance); }
            catch (Exception failure) { Failed("the decision", failure); }
        }

        private static bool IsEase(int kind) => kind == (int)RolloutActionKind.ThrottleDown || kind == (int)RolloutActionKind.BrakeApply5 || kind == (int)RolloutActionKind.BrakeApply10 || kind == (int)RolloutActionKind.BrakeApply20;

        private static void Decide(RolloutController controller)
        {
            Held h;
            if ((object)controller == null || !Helds.TryGetValue(controller, out h) || (object)h.Ae == null) return;
            BaseLocomotive loco = h.Ae.Locomotive;
            if ((object)loco == null) return;
            Rec r = Recs.GetOrCreateValue(h.Ae);
            RolloutCommand cmd = controller.Result;
            float now = CrewHooks.Now();
            int kind = cmd.Valid ? (int)cmd.Kind : -1;
            bool changed = kind != r.LastKind;
            bool again = kind != (int)RolloutActionKind.Hold && now - r.DecisionT >= 1f;
            bool first = r.LastKind == int.MinValue;
            bool moved = r.TargetMoved; r.TargetMoved = false;   // did the binding target change since the last decision
            r.HasDecision = true; r.Decision = cmd;
            if (!changed && !again) return;
            r.LastKind = kind; r.DecisionT = now;
            // a kind change from "nothing yet" is a decision line only when it is not the plain start of holding
            if (first && kind == (int)RolloutActionKind.Hold) return;
            string why = changed && IsEase(kind) && !moved ? "easing" : "decision";
            Write(why, h, r, loco, controller);
        }

        // the binding target: the slowest one listed (ties: the nearest)
        private static void Bind(AutoEngineer.Targets t, out string bindReason, out float bindMph, out float bindDist, out int count)
        {
            bindReason = null; bindMph = float.MaxValue; bindDist = float.NaN; count = 0;
            if (t != null && t.AllTargets != null)
            {
                count = t.AllTargets.Count;
                foreach (AutoEngineer.Targets.Target x in t.AllTargets)
                {
                    float s = Math.Abs(x.SpeedMph);
                    if (s < bindMph || (s == bindMph && x.Distance < bindDist)) { bindMph = s; bindDist = x.Distance; bindReason = x.Reason; }
                }
            }
        }

        private static void Consider(RolloutController controller, ref RolloutControllerInputs inputs)
        {
            AutoEngineer ae = inputs.AutoEngineer;
            if ((object)ae == null || (object)controller == null) return;
            BaseLocomotive loco = ae.Locomotive;
            if ((object)loco == null) return;
            Rec r = Recs.GetOrCreateValue(ae);
            Held h = Helds.GetOrCreateValue(controller);
            h.Ae = ae; h.Route = inputs.Route; h.Profile = inputs.Profile; h.OdometerM = inputs.OdometerM; h.SpeedMps = inputs.SpeedMps; h.PipePsi = inputs.PipePsi;
            h.IndependentLever01 = inputs.IndependentLever01; h.Throttle01 = inputs.Throttle01; h.DeepenS = inputs.SecondsUntilDeepenAllowed;
            h.ReleaseS = inputs.SecondsUntilReleaseAllowed; h.Bailed = inputs.LocoBailedOff;
            AutoEngineer.Targets t = r.Targets;
            float now = CrewHooks.Now();   // the notch timer's clock seam (Time.fixedTime in game)
            float mph = Math.Abs(inputs.SpeedMps) * 2.23694f;

            string bindReason; float bindMph, bindDist; int count;
            Bind(t, out bindReason, out bindMph, out bindDist, out count);
            int bindBucket = bindReason == null ? int.MaxValue : (int)Math.Floor(bindMph);
            string why = null;
            if (bindReason != r.BindReason || bindBucket != r.BindMph) why = "target";
            else if (count != r.Count) why = "targets";
            else if (mph > 0.5f && now - r.LastT >= 30f) why = "every30s";
            if (bindReason != r.BindReason || bindBucket != r.BindMph) r.TargetMoved = true;
            r.BindReason = bindReason; r.BindMph = bindBucket; r.Count = count;
            if (why == null) return;
            r.LastT = now;
            Write(why, h, r, loco, null);
        }

        // one planner row: the targets, the inputs held for this replan, the last real decision (and, for a decision row, the search's roots)
        private static void Write(string why, Held h, Rec r, BaseLocomotive loco, RolloutController controller)
        {
            AutoEngineer.Targets t = r.Targets;
            RolloutCommand cmd = r.Decision;
            float mph = Math.Abs(h.SpeedMps) * 2.23694f;
            string bindReason; float bindMph, bindDist; int unused;
            Bind(t, out bindReason, out bindMph, out bindDist, out unused);
            var sb = new StringBuilder(160);
            if (t != null && t.AllTargets != null)
                for (int i = 0; i < t.AllTargets.Count && i < 10; i++)
                {
                    AutoEngineer.Targets.Target x = t.AllTargets[i];
                    if (i > 0) sb.Append(" | ");
                    sb.Append(Math.Abs(x.SpeedMph).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(" mph @ ")
                      .Append(x.Distance.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append(" m: ").Append(x.Reason ?? "-");
                }
            SpeedProfile prof = h.Profile; RouteProfile route = h.Route; float odo = h.OdometerM;
            var ahead = new StringBuilder(120); var ceil = new StringBuilder(120); var grade = new StringBuilder(80); var curv = new StringBuilder(60);
            foreach (float d in Ahead)
            {
                string sep = d == 0f ? "" : ",";
                ahead.Append(sep).Append(prof != null ? (prof.VAt(odo + d) * 2.23694f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "-");
                ceil.Append(sep).Append(route != null ? Math.Min(999f, route.GoverningLimitMpsAt(odo + d) * 2.23694f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "-");
                grade.Append(sep).Append(route != null ? route.GradeAt(odo + d).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "-");
                curv.Append(sep).Append(route != null ? route.CurvatureDegreesAt(odo + d).ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "-");
            }
            // the decision row's own columns: the pipe the action targets, every root action's best cost the search found, and the sharpest
            // curve in the next 150 m (the rollout's plant takes curve drag from the track ahead; 0.6.3 stalls came with 16 to 20 degrees 50 to 200 m ahead)
            string roots = "-";
            if (controller != null && controller.LastRootCount > 0)
            {
                var rb = new StringBuilder(160);
                for (int i = 0; i < controller.LastRootCount && i < controller.LastRootKind.Length && i < controller.LastRootBestCost.Length; i++)
                {
                    if (i > 0) rb.Append(',');
                    float c = controller.LastRootBestCost[i];
                    rb.Append(controller.LastRootKind[i].ToString()).Append(':').Append(float.IsNaN(c) ? "-" : c.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                }
                roots = rb.ToString();
            }
            float curve150 = float.NaN;
            if (route != null) { curve150 = 0f; for (float d = 0f; d <= 150f; d += 25f) curve150 = Math.Max(curve150, Math.Abs(route.CurvatureDegreesAt(odo + d))); }
            if (DebugLog.On) DebugLog.Event(Main.Id, "planner", "id", loco.id, "why", why, "mph", mph, "throttle", h.Throttle01, "pipePsi", h.PipePsi,
                           "indLever", h.IndependentLever01, "deepenS", h.DeepenS, "releaseS", h.ReleaseS,
                           "bailedOff", h.Bailed,
                           "action", cmd.Valid ? cmd.Kind.ToString() : "none", "cmdNotch", cmd.ThrottleNotch, "cmdInd", cmd.IndependentBrake01,
                           "cmdTrain", cmd.TrainBrakeSet, "cost", cmd.Cost, "holdCost", cmd.HoldCost,
                           "pipeTarget", cmd.Valid ? 90f - cmd.TrainBrakeSet * 90f : float.NaN, "roots", roots, "curve0to150", curve150,
                           "bind", bindReason ?? "-", "bindMph", bindReason == null ? float.NaN : bindMph, "bindM", bindDist,
                           "maxMph", t != null ? t.MaxSpeedMph : float.NaN, "ceilingMph", t != null ? t.HardCeilingMphAbs : float.NaN,
                           "gradeUnder", t != null ? t.AverageGradeUnder : float.NaN, "gradeAhead", t != null ? t.AverageGradeAhead : float.NaN,
                           "mode", t != null ? t.Mode.ToString() : "-", "stopAnnounce", t != null && t.StopAnnounce.HasValue ? t.StopAnnounce.Value.ToString() : "-",
                           "profEndM", prof != null ? prof.EndM - odo : float.NaN, "endsInStop", prof != null && prof.EndsInStop,
                           "v0to800", ahead.ToString(), "ceil0to800", ceil.ToString(), "grade0to800", grade.ToString(), "curve0to800", curv.ToString(),
                           "targets", sb.Length > 0 ? sb.ToString() : "-");
        }
    }
}
