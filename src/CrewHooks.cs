using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Game.State;
using HarmonyLib;
using Model;
using Model.AI;
using Model.AI.SpeedControl.Rollout;
using Model.Definition.Data;
using Model.DieselSim;
using Model.Physics;
using RollingStock;
using RollingStock.Diesel;
using RollingStock.Steam;
using UnityEngine;
using KeyValue.Runtime;

namespace RealisticFuelUse
{
    // The Auto Engineer's notch timer (Notch, src/Crew.cs), the diesel smoke (SmokeModel, src/Smoke.cs) and the steam smoke (SteamSmokeModel, SteamSmokeHooks below) on the game.
    // Each is found and patched apart from the rest of the mod (like the whistle): one that can't be found or applied leaves the game's own
    // behavior for that feature and one log line, and the rest of the mod works. A throw in a hook gives the game its own behavior;
    // five and that feature is the game's for the session. Both stay vanilla while their setting is off (the hooks return first thing).
    internal static class CrewHooks
    {
        private const int MaxFailures = 5;
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static int _crewFailures, _smokeFailures, _steamSmokeFailures;
        internal static bool CrewOn, SmokeOn, SteamSmokeOn;   // the patches are on
        internal static bool ApplyOn;                          // The planner's own step hold (RolloutSearch.Apply) follows the Notch delay
        internal static MethodInfo BeginTickM, SearchBeginM, DieselThrottleSetM, UpdateSmokeM, SteamSmokeM, SearchApplyM;
        internal static MethodInfo SearchExpandM, EnumerateM;   // The down step's seam, RolloutSearch's two calls of RolloutActionSet.Enumerate
        internal static FieldInfo ActionBufferF;

        // the clocks: the game's fixed clock and fixed step, and its frame step; tools/gamecheck replaces them (the natives don't run under plain mono)
        internal static Func<float> FixedTime = null, FixedStep = null, FrameStep = null;
        internal static float Now() => FixedTime != null ? FixedTime() : Time.fixedTime;
        // RolloutController.DecisionLatencySeconds is a private static property, 4 x Time.fixedDeltaTime: the time a plan takes
        // before its first action lands, which the brake timers take off too.
        private static float Latency() => 4f * (FixedStep != null ? FixedStep() : Time.fixedDeltaTime);
        private static float Frame() => FrameStep != null ? FrameStep() : Time.deltaTime;

        internal static bool CrewLive => CrewOn && Switch.Live && _crewFailures < MaxFailures && Main.Settings.notchesLikeACrew && Main.Settings.enabled && StateManager.IsHost;
        internal static bool SmokeLive => SmokeOn && Switch.Live && _smokeFailures < MaxFailures && SmokeLvl > SmokeLevel.Vanilla && Main.Settings.enabled;
        internal static bool SteamSmokeLive => SteamSmokeOn && Switch.Live && _steamSmokeFailures < MaxFailures && SteamSmokeLvl > SmokeLevel.Vanilla && Main.Settings.enabled;
        internal static bool SteamLatchOk => _steamSmokeFailures < MaxFailures;   // the steam latch has not stood down (the steam smoke and the firebox door share it)
        private static string _lvlName; private static int _lvl = SmokeLevel.Default;
        private static string _slvlName; private static int _slvl = SmokeLevel.Default;
        // the Diesel smoke and Steam smoke settings' levels, parsed once per value (the settings are strings; these are read every frame per exhaust)
        internal static int SmokeLvl { get { string n = Main.Settings.smoke; if (!ReferenceEquals(n, _lvlName)) { _lvlName = n; _lvl = SmokeLevel.Of(n); } return _lvl; } }
        internal static int SteamSmokeLvl { get { string n = Main.Settings.steamSmoke; if (!ReferenceEquals(n, _slvlName)) { _slvlName = n; _slvl = SmokeLevel.Of(n); } return _slvl; } }

        // The notch interval in force, seconds: the Notch delay setting, but only while the hook that makes the planner's own model agree with it is on (the postfix on its step hold);
        // otherwise the game's 2 s everywhere, so the planner never plans on steps the actuator won't make.
        internal static float Interval() => ApplyOn ? Notch.Seconds(Main.Settings.notchDelaySeconds) : Notch.IntervalSeconds;

        internal static void ResetWorld()
        {
            _crewFailures = _smokeFailures = _steamSmokeFailures = 0;
            Notch.Reset();
            SmokeHooks.Reset();
            SteamSmokeHooks.Reset();
            Upkeep.Reset();
            AccelCap.ResetWorld();
            SmokeClass.Reset();
            Lamps.Reset();
            Dead.Reset();
            try { SoundPlay.ResetWorld(); }   // The engine start and stop sounds (the packs read again, the clips made last world gone)
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the engine start and stop sounds are off for this world (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
        }

        private static void CrewFailed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-crew", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_crewFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer's notch timer is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        private static void SmokeFailed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-smoke", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_smokeFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the diesel smoke is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        internal static void SteamSmokeFailed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-steam-smoke", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_steamSmokeFailures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the steam smoke is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // ---- finding and patching ----

        // Resolved at patch time, by themselves: each feature's members, and every one of them or none (the feature then stays the game's own).
        internal static void Resolve(out bool crew, out bool smoke, out bool steamSmoke)
        {
            BeginTickM = SearchBeginM = DieselThrottleSetM = UpdateSmokeM = SteamSmokeM = SearchApplyM = SearchExpandM = EnumerateM = null; ActionBufferF = null;
            // RolloutController.BeginTick(in RolloutControllerInputs) public: the planner's start of each replan, where its plan's
            // actuator state is made with NotchAllowedAtT = 0, then handed to RolloutSearch.Begin(in RolloutState, in RolloutActuatorState, int, bool, float) public,
            // which lists the root actions from it (RolloutActionSet.Enumerate). RolloutControllerInputs.AutoEngineer (public readonly field) and .Throttle01;
            // AutoEngineer.Locomotive (public); BaseLocomotive.locomotiveControl (public field), the adapter the game's own observer
            // sets the throttle on; DieselLocomotiveControl.AbstractThrottle's setter is virtual. The planner's engine must be a DieselLocomotive for the timer to act.
            crew = false;
            try
            {
                BeginTickM = typeof(RolloutController).GetMethod("BeginTick", Inst, null, new[] { typeof(RolloutControllerInputs).MakeByRefType() }, null);
                SearchBeginM = typeof(RolloutSearch).GetMethod("Begin", Inst, null,
                    new[] { typeof(RolloutState).MakeByRefType(), typeof(RolloutActuatorState).MakeByRefType(), typeof(int), typeof(bool), typeof(float) }, null);
                DieselThrottleSetM = typeof(DieselLocomotiveControl).GetProperty("AbstractThrottle", Inst | BindingFlags.DeclaredOnly)?.GetSetMethod();
                FieldInfo ae = typeof(RolloutControllerInputs).GetField("AutoEngineer");
                FieldInfo th = typeof(RolloutControllerInputs).GetField("Throttle01");
                FieldInfo na = typeof(RolloutActuatorState).GetField("NotchAllowedAtT");
                PropertyInfo loco = typeof(AutoEngineer).GetProperty("Locomotive", Inst);
                FieldInfo ctl = typeof(BaseLocomotive).GetField("locomotiveControl");
                FieldInfo interval = typeof(RolloutActuatorTiming).GetField("NotchSlewIntervalSeconds");
                crew = BeginTickM != null && BeginTickM.ReturnType == typeof(bool) && SearchBeginM != null && SearchBeginM.ReturnType == typeof(bool)
                    && DieselThrottleSetM != null && DieselThrottleSetM.IsVirtual
                    && ae != null && ae.FieldType == typeof(AutoEngineer) && th != null && th.FieldType == typeof(float) && na != null && na.FieldType == typeof(float)
                    && loco != null && loco.PropertyType == typeof(BaseLocomotive) && ctl != null && ctl.FieldType == typeof(LocomotiveControlAdapter)
                    && interval != null && interval.IsLiteral && (float)interval.GetRawConstantValue() == Notch.IntervalSeconds
                    && ResolveDown();
            }
            catch (Exception) { crew = false; }
            // RolloutSearch.Apply(in RolloutActuatorState, in RolloutAction, float) private instance, returning RolloutActuatorState: after a ThrottleUp or ThrottleDown
            // it sets result.NotchAllowedAtT = t + 2f (a literal; the const NotchSlewIntervalSeconds is not read), called from Begin at t 0 and Expand at the node's t on the plan's
            // own RolloutSearch instance (one per RolloutController); RolloutActionSet.Enumerate offers a step only when t >= NotchAllowedAtT.
            try
            {
                SearchApplyM = typeof(RolloutSearch).GetMethod("Apply", Inst, null,
                    new[] { typeof(RolloutActuatorState).MakeByRefType(), typeof(RolloutAction).MakeByRefType(), typeof(float) }, null);
                FieldInfo na2 = typeof(RolloutActuatorState).GetField("NotchAllowedAtT");
                if (!(SearchApplyM != null && SearchApplyM.ReturnType == typeof(RolloutActuatorState) && !SearchApplyM.IsStatic && na2 != null && na2.FieldType == typeof(float))) SearchApplyM = null;
            }
            catch (Exception) { SearchApplyM = null; }
            // DieselExhaustParticleController.UpdateSmoke() private, run once per frame per exhaust from Update;
            // its private fields _value (the lagged output), _accel, _smoke (a SmokeEffectWrapper struct: Rate, Color get and set; Size0, Size1 set only) and _locomotive,
            // its public profile (SmokeEffectProfile: rateCurve, sizeCurve, colorGradient, SmokeEffectProfile.cs) and accelInfluenceLow and High.
            // The locomotive's primeMover is an IPrimeMover (Notch, Rpms, NormalizedTractiveEffort, HasFuel: IPrimeMover.cs); the exhaust's own engine definition
            // carries NotchRpm, the engine's own idle and top rpm.
            smoke = false;
            try
            {
                UpdateSmokeM = typeof(DieselExhaustParticleController).GetMethod("UpdateSmoke", Inst, null, Type.EmptyTypes, null);
                var t = typeof(DieselExhaustParticleController);
                smoke = UpdateSmokeM != null && UpdateSmokeM.ReturnType == typeof(void)
                    && t.GetField("_value", Inst)?.FieldType == typeof(float) && t.GetField("_accel", Inst)?.FieldType == typeof(float)
                    && t.GetField("_smoke", Inst)?.FieldType == typeof(RollingStock.Steam.SmokeEffectWrapper)
                    && t.GetField("_locomotive", Inst)?.FieldType == typeof(BaseLocomotive)
                    && t.GetField("profile")?.FieldType == typeof(SmokeEffectProfile)
                    && t.GetField("accelInfluenceLow") != null && t.GetField("accelInfluenceHigh") != null
                    && typeof(SmokeEffectProfile).GetField("rateCurve") != null && typeof(SmokeEffectProfile).GetField("sizeCurve") != null
                    && typeof(SmokeEffectProfile).GetField("colorGradient") != null
                    && typeof(DieselLocomotiveDefinition).GetProperty("NotchRpm")?.PropertyType == typeof(float[]);
            }
            catch (Exception) { smoke = false; }
            // SteamChuffParticleController.UpdateSmoke() private, run from Update once a frame while the engine is stopped or past
            // 6.7 m/s, and from the Puff coroutine at each chuff between (which then lerps Rate down: a factor on Rate survives the chuff); it writes Rate,
            // Velocity, Color (SmokeStartColor: white 1 - 0.75 x effort, alpha from the profile), Lifetime, Size0, Size1, Shape from tractiveEffort (public float)
            // through _smoke (a private SmokeEffectWrapper, a readonly struct over the VisualEffect) and the public profile (ChuffProfile: effortToRate, effortToSize, effortToAlpha,
            // AnimationCurves, ChuffProfile.cs). _locomotive is the private BaseLocomotive. The effect plays only while the engine has fuel and is not idle (UpdatePlayStop).
            steamSmoke = false;
            try
            {
                SteamSmokeM = typeof(SteamChuffParticleController).GetMethod("UpdateSmoke", Inst, null, Type.EmptyTypes, null);
                var t = typeof(SteamChuffParticleController);
                steamSmoke = SteamSmokeM != null && SteamSmokeM.ReturnType == typeof(void)
                    && t.GetField("_smoke", Inst)?.FieldType == typeof(SmokeEffectWrapper)
                    && t.GetField("_locomotive", Inst)?.FieldType == typeof(BaseLocomotive)
                    && t.GetField("tractiveEffort")?.FieldType == typeof(float)
                    && t.GetField("profile")?.FieldType == typeof(Audio.ChuffProfile)
                    && typeof(Audio.ChuffProfile).GetField("effortToRate")?.FieldType == typeof(AnimationCurve)
                    && typeof(Audio.ChuffProfile).GetField("effortToSize")?.FieldType == typeof(AnimationCurve)
                    && typeof(Audio.ChuffProfile).GetField("effortToAlpha")?.FieldType == typeof(AnimationCurve);
            }
            catch (Exception) { steamSmoke = false; }
        }

        // The down step (a crew notches down at once; only a step up waits the delay). The timer hides ThrottleDown along with ThrottleUp (both sit behind
        // t >= NotchAllowedAtT), so it never goes on without this: ResolveDown is part of the timer's own Resolve, and its two transpilers are in the timer's own patch group.
        // RolloutActionSet.Enumerate(in RolloutActuatorState, float t, float, float, bool, RolloutAction[]) public static int lists Hold, the brake
        // rungs, the release, the independent's rungs and the bail off, then, only while t >= state.NotchAllowedAtT, ThrottleUp and ThrottleDown when the throttle the plan
        // holds is over 0.001, last; MaxActions is 14. It has two callers in the game, both RolloutSearch's own and both on its private readonly _actionBuffer
        // (new RolloutAction[14]): Begin's root list at t 0 and Expand's list for each frontier node. RolloutFidelityProbe never calls it.
        // Checked here: the members and their shapes, and the game's own Enumerate on a probe state (a step held by the clock: neither throttle action; the clock over: the
        // same list with ThrottleUp then ThrottleDown last), so the one fact the seam stands on is the game's code, not this comment.
        private static bool ResolveDown()
        {
            SearchExpandM = typeof(RolloutSearch).GetMethod("Expand", Inst, null, new[] { typeof(int) }, null);
            EnumerateM = typeof(RolloutActionSet).GetMethod("Enumerate", BindingFlags.Static | BindingFlags.Public, null,
                new[] { typeof(RolloutActuatorState).MakeByRefType(), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(RolloutAction[]) }, null);
            ActionBufferF = typeof(RolloutSearch).GetField("_actionBuffer", Inst);
            FieldInfo max = typeof(RolloutActionSet).GetField("MaxActions");
            return SearchExpandM != null && SearchExpandM.ReturnType == typeof(int) && !SearchExpandM.IsStatic
                && EnumerateM != null && EnumerateM.ReturnType == typeof(int)
                && ActionBufferF != null && ActionBufferF.FieldType == typeof(RolloutAction[]) && !ActionBufferF.IsStatic
                && max != null && max.IsLiteral && (int)max.GetRawConstantValue() == 14
                && ProbeEnumerate();
        }

        // the game's own Enumerate on one state at notch 2/8, released brakes, bailed off, looked at by throttle KIND only: with the clock 1 s ahead, no ThrottleUp and no
        // ThrottleDown anywhere in the list; with it over, exactly one ThrottleUp to 3/8 and exactly one ThrottleDown to 1/8, wherever they sit. Whatever else the list holds (an action
        // another mod's postfix on Enumerate appends, on both runs) is ignored, so such a postfix does not take the timer off. NoInlining: it names the game's types and runs inside Resolve's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProbeEnumerate()
        {
            var held = new RolloutAction[RolloutActionSet.MaxActions]; var free = new RolloutAction[RolloutActionSet.MaxActions];
            var st = new RolloutActuatorState { BrakeLinePsi = 90f, IndependentPsi = 0f, Throttle01 = 0.25f, NotchAllowedAtT = 1f, LocoBailedOff = true };
            int nh = RolloutActionSet.Enumerate(in st, 0f, 64f, 2f, true, held);
            st.NotchAllowedAtT = 0f;
            int nf = RolloutActionSet.Enumerate(in st, 0f, 64f, 2f, true, free);
            if (nh < 1 || nh > held.Length || nf < 2 || nf > free.Length) return false;
            for (int i = 0; i < nh; i++)
                if (held[i].Kind == RolloutActionKind.ThrottleUp || held[i].Kind == RolloutActionKind.ThrottleDown) return false;
            int up = 0, down = 0; bool upOk = false, downOk = false;
            for (int i = 0; i < nf; i++)
            {
                if (free[i].Kind == RolloutActionKind.ThrottleUp) { up++; upOk = free[i].Throttle01 == 0.375f; }
                else if (free[i].Kind == RolloutActionKind.ThrottleDown) { down++; downOk = free[i].Throttle01 == 0.125f; }
            }
            return up == 1 && upOk && down == 1 && downOk;
        }

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(CrewHooks).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

        // Called last from Hooks.Patch, in its own try: whatever happens here the rest of the mod is on.
        internal static void Patch(Harmony harmony)
        {
            CrewOn = SmokeOn = SteamSmokeOn = false;
            Resolve(out bool crew, out bool smoke, out bool steamSmoke);
            if (!crew) Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's own notch timing on this game version (the planner isn't as expected); the rest of the mod works");
            else CrewOn = PatchGroup(harmony, "the Auto Engineer's notch timer", new[] { BeginTickM, SearchBeginM, DieselThrottleSetM, SearchExpandM }, () =>
            {
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(BeforeBeginTick), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(BeforeSearchBegin), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(AfterDieselThrottle), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(EnumerateRoot), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(EnumerateNode), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                // The down step first, so a body that isn't as expected stops the group before the timer's own hooks go on (the group then takes all of them off anyway).
                // The seam no longer throws from inside the transpiler (Harmony runs it again whenever another mod patches the method); it leaves the body alone and sets
                // SeamFault, which is read here, right after this mod's own Patch calls.
                _seamWatch = false; SeamFault = null;
                harmony.Patch(SearchBeginM, transpiler: Of(nameof(RootSeam)));
                harmony.Patch(SearchExpandM, transpiler: Of(nameof(NodeSeam)));
                SeamCheck();
                harmony.Patch(BeginTickM, prefix: Of(nameof(BeforeBeginTick)), finalizer: Of(nameof(EndBeginTick)));
                harmony.Patch(SearchBeginM, prefix: Of(nameof(BeforeSearchBegin)));
                harmony.Patch(DieselThrottleSetM, postfix: Of(nameof(AfterDieselThrottle)));
                _seamWatch = true;   // from here a later run of the seam on a body it no longer fits switches the timer off (Seam)
            });
            ApplyOn = false;
            if (CrewOn)
            {
                if (SearchApplyM == null) Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer's notch delay stays 2 seconds on this game version (its planner isn't as expected); the rest of the mod works");
                else ApplyOn = PatchGroup(harmony, "the planner's notch hold", new[] { SearchApplyM }, () =>
                {
                    RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(AfterApply), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                    harmony.Patch(SearchApplyM, postfix: Of(nameof(AfterApply)));
                });
            }
            if (!smoke) Main.Log?.Warning("Realistic Steam and Fuel Use: the diesel exhaust stays the game's own on this game version (its controller isn't as expected); the rest of the mod works");
            else SmokeOn = PatchGroup(harmony, "the diesel smoke", new[] { UpdateSmokeM }, () =>
            {
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(AfterUpdateSmoke), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(UpdateSmokeM, postfix: Of(nameof(AfterUpdateSmoke)));
            });
            if (!steamSmoke) Main.Log?.Warning("Realistic Steam and Fuel Use: the steam smoke stays the game's own on this game version (its controller isn't as expected); the rest of the mod works");
            else SteamSmokeOn = PatchGroup(harmony, "the steam smoke", new[] { SteamSmokeM }, () =>
            {
                RuntimeHelpers.PrepareMethod(typeof(CrewHooks).GetMethod(nameof(AfterUpdateSteamSmoke), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(SteamSmokeM, postfix: Of(nameof(AfterUpdateSteamSmoke)));
            });
        }

        // The engines' lamps, found and patched apart from the rest (a failure leaves the game's own lamps and one log line)
        internal static void PatchLamps(Harmony harmony) { Lamps.Patch(harmony); Dead.Patch(harmony); }

        private static bool PatchGroup(Harmony harmony, string what, MethodInfo[] own, Action patch)   // own: this group's methods (named for the log's sake; nothing is taken off after a failure)
        {
            try { patch(); return true; }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: " + what + " stays the game's own (its hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                return false;   // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs): the group's live flag stays false, so every body of it returns at once
            }
        }

        // ---- the notch timer ----

        // The game wrote a throttle on this adapter (the diesel setter's postfix only: the timer is for diesel locomotives).
        internal static void Wrote(LocomotiveControlAdapter adapter, float value)
        {
            if (!CrewLive) return;
            try
            {
                float now = Now();
                float gap = Notch.Wrote(adapter, value, now);
                if (DebugLog.On && !float.IsNaN(gap) && Notch.IsAe(adapter, now)) Dbg.NotchChange(Notch.Peek(adapter).Id, value, gap);
            }
            catch (Exception e) { CrewFailed("the notch timer's note of a throttle change", e); }
        }

        private static void AfterDieselThrottle(DieselLocomotiveControl __instance, float __0) { if (!Switch.Live) return; Wrote(__instance, __0); }

        // The planner begins a replan: its engine's real seconds since its throttle last changed, for RolloutSearch.Begin to take.
        private static void BeforeBeginTick(ref RolloutControllerInputs __0)
        {
            if (!Switch.Live) return;
            Notch.ClearStash();
            if (!CrewLive) return;
            try
            {
                BaseLocomotive loco = __0.AutoEngineer?.Locomotive;
                if (!(loco is DieselLocomotive)) return;   // diesel locomotives only: a steam engine's regulator is never held
                LocomotiveControlAdapter key = loco == null ? null : loco.locomotiveControl;
                if ((object)key == null) return;
                float now = Now();
                float since = Notch.Since(key, __0.Throttle01, now);
                Notch.MarkAe(key, now, loco.id);
                float allowed = Notch.AllowedAt(since, Latency(), Interval());
                Notch.Rec r = Notch.Peek(key);
                if (allowed > 0f && DebugLog.On && r.LoggedT != r.T) { r.LoggedT = r.T; Dbg.NotchHold(loco, allowed, since); }
                if (allowed <= 0f)
                {
                    // the clock lets a step up through: the load meter has its say (an up step is held the same way the clock holds it, and the crew's own down step stays offered)
                    float speed = Math.Abs(__0.SpeedMps);
                    float held = AmpsHeld(__0.AutoEngineer, (DieselLocomotive)loco, r, Notch.Quant(__0.Throttle01), since, now, speed, TargetMps(in __0), out string why);
                    if (held > 0f) allowed = held;
                }
                else SampleOnly((DieselLocomotive)loco, r, now, Math.Abs(__0.SpeedMps), TargetMps(in __0), Notch.Quant(__0.Throttle01));
                Notch.Stash(allowed);
                Notch.StashRec(r);
            }
            catch (Exception e) { Notch.ClearStash(); CrewFailed("the notch timer", e); }
        }

        // The plan's actuator state, as the game made it: its notch is allowed again the real seconds from now.
        // ____actionBuffer is the search's own RolloutSearch._actionBuffer (by name, Harmony's field injection): the key the down step's seam knows the plan by.
        private static void BeforeSearchBegin(RolloutSearch __instance, ref RolloutActuatorState __1, RolloutAction[] ____actionBuffer)
        {
            if (!Switch.Live) return;
            bool took = Notch.Take(out float allowed);
            Notch.Rec rec = Notch.TakeRec();
            try
            {
                Notch.Plan last = Notch.PlanOf(____actionBuffer);
                if (last != null && last.Pending) { last.Pending = false; if (DebugLog.On) DownLine(last, __instance); }   // the last plan's choice, before this one is marked
                bool ours = took && CrewLive;
                // this search's interval for the whole plan (Begin and the Pumps after it): the setting when it is a diesel's plan with the timer on, else the game's
                Notch.MarkSearch(__instance, ours ? Interval() : Notch.IntervalSeconds);
                Notch.MarkPlan(____actionBuffer, ours, rec);   // And whether its down step is the crew's (at once) or the game's (behind the clock)
                if (!ours) return;
                __1.NotchAllowedAtT = allowed;
            }
            catch (Exception e) { CrewFailed("the notch timer", e); }
        }

        // ---- the down step ----

        // RolloutSearch.Begin's and Expand's one call of RolloutActionSet.Enumerate each, changed in place to EnumerateRoot and EnumerateNode: the same parameters, the same int back,
        // so the stack and every label stay as the game's. The shape is checked when the patch goes on: exactly one such call, its last argument the search's own _actionBuffer
        // (ldarg.0; ldfld _actionBuffer just before it). Otherwise the transpiler returns the instructions UNCHANGED and sets SeamFault: it never throws, because Harmony runs it
        // again on the method whenever any other mod patches it later, and a throw would land inside that mod's Patch call. The group reads SeamFault right after its own Patch calls
        // (SeamCheck throws there, so the timer's whole group stays off, as before); a run after that on a body that no longer fits switches the timer's live flag off and says so once
        // (a timer that hides ThrottleDown never runs without the seam).
        internal static string SeamFault;
        private static bool _seamWatch;
        internal static void SeamCheck() { if (SeamFault != null) throw new InvalidOperationException(SeamFault); }
        private static List<CodeInstruction> Refuse(List<CodeInstruction> list, string why)
        {
            SeamFault = why;
            if (_seamWatch)
            {
                CrewOn = false;
                Main.WarnOnce("seam-lost", "Realistic Steam and Fuel Use: the Auto Engineer's notch timer is off for this session (another change to the planner no longer fits its down step): " + PathClean.CleanText(why));
            }
            return list;
        }
        private static IEnumerable<CodeInstruction> RootSeam(IEnumerable<CodeInstruction> instructions) => Seam(instructions, nameof(EnumerateRoot), "Begin");
        private static IEnumerable<CodeInstruction> NodeSeam(IEnumerable<CodeInstruction> instructions) => Seam(instructions, nameof(EnumerateNode), "Expand");
        internal static List<CodeInstruction> Seam(IEnumerable<CodeInstruction> instructions, string with, string where)
        {
            var list = new List<CodeInstruction>(instructions);
            int at = -1, count = 0;
            MethodInfo want = EnumerateM;
            for (int i = 0; i < list.Count; i++)
                if ((list[i].opcode == OpCodes.Call || list[i].opcode == OpCodes.Callvirt) && list[i].operand is MethodInfo m
                    && want != null && m.MetadataToken == want.MetadataToken && m.Module == want.Module) { at = i; count++; }
            if (count != 1) return Refuse(list, "RolloutSearch." + where + " calls RolloutActionSet.Enumerate " + count + " times, not once");
            if (at < 2 || list[at - 1].opcode != OpCodes.Ldfld || !(list[at - 1].operand is FieldInfo f) || ActionBufferF == null
                || f.MetadataToken != ActionBufferF.MetadataToken || f.Module != ActionBufferF.Module || list[at - 2].opcode != OpCodes.Ldarg_0)
                return Refuse(list, "RolloutSearch." + where + " does not hand RolloutActionSet.Enumerate its own _actionBuffer");
            list[at].opcode = OpCodes.Call;
            list[at].operand = typeof(CrewHooks).GetMethod(with, BindingFlags.Static | BindingFlags.NonPublic);
            return list;
        }

        // the game's list, then the crew's down step. Begin's (the root, t 0: the plan's real decision) and Expand's (each node the search grows).
        // (the master gate in each: an unloaded mod's transpiled call stays in the game's method and hands back the game's own list, src/PatchOnce.cs)
        private static int EnumerateRoot(in RolloutActuatorState state, float t, float deepestUsefulPipePsi, float segmentSeconds, bool allowPower, RolloutAction[] actions)
        {
            int n = RolloutActionSet.Enumerate(in state, t, deepestUsefulPipePsi, segmentSeconds, allowPower, actions);
            return Switch.Live ? Offer(n, in state, t, deepestUsefulPipePsi, segmentSeconds, allowPower, actions, true) : n;
        }
        private static int EnumerateNode(in RolloutActuatorState state, float t, float deepestUsefulPipePsi, float segmentSeconds, bool allowPower, RolloutAction[] actions)
        {
            int n = RolloutActionSet.Enumerate(in state, t, deepestUsefulPipePsi, segmentSeconds, allowPower, actions);
            return Switch.Live ? Offer(n, in state, t, deepestUsefulPipePsi, segmentSeconds, allowPower, actions, false) : n;
        }

        // where the game lists the same state again with its clock over (one buffer: the planner runs on the main thread, one call at a time); nested, so CrewHooks itself keeps no
        // field of a game type
        private static class DownBuf { internal static readonly RolloutAction[] A = new RolloutAction[RolloutActionSet.MaxActions]; }

        // the list is read by throttle KIND, never by place (another mod may postfix Enumerate and append after ThrottleDown); the buffer is 14.
        // n is the list's count so far: the game's own, plus whatever another mod's postfix on Enumerate appended. Nothing to add when the game's clock let the throttle through
        // (t >= NotchAllowedAtT: it listed ThrottleDown itself when it could) or the throttle is shut: the inner loop's whole cost then is this compare. Else, for a plan this timer
        // owns only (marked at Begin; a steam engine's, a probe's, a client's or the setting off are never marked), the game lists the same state again with its clock over (m entries,
        // through the same patched Enumerate, so the same extras) and the ThrottleDown found in that list BY KIND, the first one, is appended: the game's own test (its throttle over
        // 0.001 once its own brake rule is applied) and the game's own action (one eighth down). The old checks (the last entry; m > n; m <= n + 2)
        // counted on the game's list being the whole list. What holds now, whatever a foreign postfix adds: the list this plan already has (actions[0..n)) holds no ThrottleDown, or
        // nothing is added (never twice); only a ThrottleDown is copied, never a ThrottleUp (that stays withheld); the write is only ever at index n < actions.Length, and when the
        // buffer is full (n >= its length: another mod filled it) nothing is added and one warning says why. The game's held list has at most 10 entries (no throttle action)
        // so with the down step it is 11 of 14 (RolloutActionSet.MaxActions): another mod's postfix may add up to 3 more before the guard bites. Allocates nothing; no reflection.
        private static int Offer(int n, in RolloutActuatorState state, float t, float deepestUsefulPipePsi, float segmentSeconds, bool allowPower, RolloutAction[] actions, bool root)
        {
            if (t >= state.NotchAllowedAtT || state.Throttle01 <= 0.001f) return n;
            try
            {
                Notch.Plan p = Notch.PlanOf(actions);
                if (p == null || !p.Ours) return n;
                if (n >= actions.Length) { Main.WarnOnce("down-buffer-full", "Realistic Steam and Fuel Use: the Auto Engineer's planner list is full (another mod adds to it), so its quick notch down is not offered while it is"); return n; }
                for (int i = 0; i < n; i++) if (actions[i].Kind == RolloutActionKind.ThrottleDown) return n;   // the plan's list already holds one: never twice
                RolloutActuatorState free = state;
                free.NotchAllowedAtT = t;
                RolloutAction[] scratch = DownBuf.A;
                int m = RolloutActionSet.Enumerate(in free, t, deepestUsefulPipePsi, segmentSeconds, allowPower, scratch);
                if (m > scratch.Length) m = scratch.Length;
                int at = -1;
                for (int i = 0; i < m; i++) if (scratch[i].Kind == RolloutActionKind.ThrottleDown) { at = i; break; }
                if (at < 0) return n;
                actions[n] = scratch[at];
                Notch.Offered++;
                if (root && DebugLog.On) NoteDown(p, state.NotchAllowedAtT - t, state.Throttle01, actions[n].Throttle01);
                return n + 1;
            }
            catch (Exception e) { CrewFailed("the notch timer's down step", e); return n; }
        }

        // the root offered a down step inside the delay: kept for the debug line, once per throttle change (as notch-hold), written when the plan has chosen
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NoteDown(Notch.Plan p, float leftS, float throttle01, float to01)
        {
            Notch.Rec r = p.Rec;
            if (r == null || r.DownLoggedT == r.T) return;
            r.DownLoggedT = r.T;
            p.Pending = true; p.LeftS = leftS; p.Q = Notch.Quant(throttle01); p.To = Notch.Quant(to01);
        }

        // the line, at the same search's next Begin (its prefix runs before Begin clears Result): what the plan chose. An abandoned plan has no result (chose=none).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DownLine(Notch.Plan p, RolloutSearch search)
        {
            RolloutResult res = search.Result;
            string chose = !res.Valid ? "none" : res.Action.Kind == RolloutActionKind.ThrottleDown ? "yes" : "no";
            if (DebugLog.On) Dbg.NotchDown(p.Rec?.Id, p.LeftS, p.Q, p.To, chose, res.Valid ? res.Action.Kind.ToString() : "-");
        }

        // The planner's own hold after a throttle step, in its model: the game's plan says the next step is free 2 s on; on a slower interval it is free that long on, as the actuator
        // will have it, so the plan never counts on a step the crew won't make.
        private static void AfterApply(RolloutSearch __instance, ref RolloutActuatorState __result, ref RolloutAction __1, float __2)
        {
            if (!Switch.Live) return;
            try
            {
                if (__1.Kind != RolloutActionKind.ThrottleUp && __1.Kind != RolloutActionKind.ThrottleDown) return;
                float i = Notch.IntervalOf(__instance);
                if (i != Notch.IntervalSeconds) __result.NotchAllowedAtT = __2 + i;
            }
            catch (Exception e) { CrewFailed("the notch timer's planning", e); }
        }

        // whatever BeginTick did, nothing it stashed can reach another caller of RolloutSearch.Begin (the probe's)
        private static void EndBeginTick() { if (!Switch.Live) return; Notch.ClearStash(); }

        // The start: the game's own starting loop asks for the notch it wants every half second with no timer;
        // a diesel gets the same rule, one notch toward it each interval. Called from Hooks.AfterStartThrottle with the game's figure.
        internal static float DieselStart(AutoEngineer ae, float game)
        {
            if (!CrewLive) return game;
            try
            {
                if (!(ae.Locomotive is DieselLocomotive loco) || (object)loco.locomotiveControl == null) return game;
                float cur = loco.ControlHelper.Throttle;
                float now = Now();
                float since = Notch.Since(loco.locomotiveControl, cur, now);
                Notch.MarkAe(loco.locomotiveControl, now, loco.id);
                Notch.Rec rec0 = Notch.Peek(loco.locomotiveControl);
                bool metered = Notch.Quant(game) > Notch.Quant(cur);   // only a step up asks the meter
                bool ampsHeld = metered && AmpsHeld(ae, loco, rec0, Notch.Quant(cur), since, now, loco.VelocityMphAbs * MphToMps, float.NaN, out string why) > 0f;
                if (!metered) SampleOnly(loco, rec0, now, loco.VelocityMphAbs * MphToMps, float.NaN, Notch.Quant(cur));
                float r = Notch.StartLimit(cur, game, since, Latency(), Interval(), ampsHeld);
                if (r != game && DebugLog.On)
                {
                    Notch.Rec rec = Notch.Peek(loco.locomotiveControl);
                    if (rec.LoggedT != rec.T) { rec.LoggedT = rec.T; if (DebugLog.On) Dbg.NotchHold(loco, Notch.AllowedAt(since, Latency(), Interval()), since); }
                }
                return r;
            }
            catch (Exception e) { CrewFailed("the notch timer's start", e); return game; }
        }

        // ---- the load meter ----

        private const float MphToMps = 0.44704f;

        // The lead unit's meter, as the cab's ammeter shows it: per motor amps (the game's DieselPrimeMover sets Amps to the generator current over the motor paths in use), against
        // the traction motor's ratings that same simulation was built from. The lead unit, not the worst of the consist: a crew reads the meter in front of it, the units of a
        // consist share one notch, and each unit is rated by its own motors. Any other prime mover (a slug's, an electric's) or a spec with no continuous rating: no meter.
        // DieselLocomotive.primeMover is an IPrimeMover with a public float Amps, the cab ammeter's source; DieselPrimeMover.Amps is the motor current its simulation reports (the generator
        // current over the motor paths in use), and its Simulation (public) holds the spec the simulation was built from: Spec.TractionMotor.ContinuousAmps and ShortTimeAmps, per motor, the same unit as Amps.
        // Breaks if wrong: no meter reads (the clock alone), or the amps are compared with a rating of another unit.
        private static bool ReadMeter(DieselLocomotive loco, out float amps, out float cont, out float shortA)
        {
            amps = cont = shortA = 0f;
            if (!(loco.primeMover is DieselPrimeMover pm) || pm.Simulation == null) return false;
            TractionMotorSpec tm = pm.Simulation.Spec.TractionMotor;
            amps = pm.Amps; cont = tm.ContinuousAmps; shortA = tm.ShortTimeAmps;
            return !float.IsNaN(amps) && !float.IsInfinity(amps) && cont > 0f;
        }

        // The plan's speed where the train is, m/s (NaN: no plan).
        private static float TargetMps(in RolloutControllerInputs ip) => ip.Profile == null ? float.NaN : ip.Profile.VAt(ip.OdometerM);

        // The gentle-acceleration rate in force for diesels, m/s2 (0: not in force: the cap is off, or not for diesels).
        private static float CapMps2() => AccelCap.Live && Main.Settings.aeAccelDiesels ? AccelCap.CapMps2(Main.Settings.aeAccelMphps, false) : 0f;

        // Looked at on a tick that asks for no step up: the meter and the speed are still noted, so the peak and the rate are current when one is asked.
        private static void SampleOnly(DieselLocomotive loco, Notch.Rec r, float now, float speedMps, float targetMps, int q)
        {
            if (ReadMeter(loco, out float amps, out _, out _)) Notch.Sample(r, now, amps, speedMps, targetMps, q);
        }

        // How long a step up from notch q (eighths) is held by the meter, seconds (0: it may go). The debug line says why, and with what, at most every few seconds.
        private static float AmpsHeld(AutoEngineer ae, DieselLocomotive loco, Notch.Rec r, int q, float since, float now, float speedMps, float targetMps, out string why)
        {
            why = null;
            if (!ReadMeter(loco, out float amps, out float cont, out float shortA)) return 0f;
            Notch.Sample(r, now, amps, speedMps, targetMps, q);
            float held;
            why = Notch.UpHold(r, q, since, now, amps, cont, shortA, speedMps, targetMps, CapMps2(), AccelCap.LeastLoaded(ae, loco), Interval(), out held);
            if (why == null)
            {
                if ((r.Patient || r.NotStart) && DebugLog.On && now - r.AmpsLoggedT >= Notch.AmpsLogEveryS) { r.AmpsLoggedT = now; Dbg.NotchAmps(loco.id, r.Patient ? "patience" : "not-start", amps, r.Peak, cont, shortA, q, speedMps / MphToMps, r.Accel / MphToMps); }
                return 0f;
            }
            if (DebugLog.On && now - r.AmpsLoggedT >= Notch.AmpsLogEveryS) { r.AmpsLoggedT = now; Dbg.NotchAmps(loco.id, why, amps, r.Peak, cont, shortA, q, speedMps / MphToMps, r.Accel / MphToMps); }
            return held;
        }

        // ---- the smoke ----

        // The postfix on the game's own smoke step. The game's fields come in by name: ____value is _value, and so on.
        private static void AfterUpdateSmoke(DieselExhaustParticleController __instance, float ____value, float ____accel, SmokeEffectWrapper ____smoke, BaseLocomotive ____locomotive)
        {
            if (!SmokeLive) return;
            try { SmokeHooks.Apply(__instance, ____value, ____accel, ____smoke, ____locomotive, Frame()); }
            catch (Exception e) { SmokeFailed("the diesel smoke", e); }
        }

        // The postfix on the game's own steam smoke step: its fields come in by name (____smoke is _smoke).
        private static void AfterUpdateSteamSmoke(SteamChuffParticleController __instance, SmokeEffectWrapper ____smoke, BaseLocomotive ____locomotive)
        {
            if (!SteamSmokeLive) return;
            try { SteamSmokeHooks.Apply(__instance, ____smoke, ____locomotive); }
            catch (Exception e) { SteamSmokeFailed("the steam smoke", e); }
        }
    }

    // The smoke's state, one per exhaust (an engine can have two, and each is stepped once a frame).
    internal static class SmokeHooks
    {
        private static System.Runtime.CompilerServices.ConditionalWeakTable<object, SmokeModel.State> _states = new System.Runtime.CompilerServices.ConditionalWeakTable<object, SmokeModel.State>();
        internal static float LastDirt, LastDark;   // the last step's result (gate evidence)
        internal static int Writes;                 // the frames that wrote the VFX
        internal static Action<float, float, float, float, float> WriteSeam = null;   // gate only: (the game's value, dirt, dark, accel, the colour's share left); null in the game

        internal static void Reset() { _states = new System.Runtime.CompilerServices.ConditionalWeakTable<object, SmokeModel.State>(); LastDirt = LastDark = 0f; Writes = 0; }

        internal static void Apply(DieselExhaustParticleController c, float value, float accel, SmokeEffectWrapper smoke, BaseLocomotive loco, float dt)
        {
            if (!(loco is DieselLocomotive d) || d.primeMover == null) return;
            if (!_states.TryGetValue(c, out SmokeModel.State s))
            {
                s = new SmokeModel.State();
                s.Asp = SmokeClass.Of(d.DefinitionInfo.Identifier);
                SmokeModel.SetRpm(s, (d.DefinitionInfo.Definition as DieselLocomotiveDefinition)?.NotchRpm);
                _states.Add(c, s);
                if (DebugLog.On) Dbg.SmokeClass(d, s.Asp, CrewHooks.SmokeLvl);
            }
            IPrimeMover pm = d.primeMover;
            bool host = StateManager.IsHost;
            int notch = pm.HasFuel ? pm.Notch : 0;
            float rpm01 = 0f;
            if (host && s.Span > 1f) rpm01 = (pm.Rpms - s.Idle) / s.Span;
            int before = s.LastNotch;
            SmokeModel.Step(s, dt, notch, SmokeLevel.Scale[CrewHooks.SmokeLvl], d.Condition, host, rpm01, host ? pm.NormalizedTractiveEffort : 0f, out float dirt, out float dark);
            s.LastNotch = notch;
            LastDirt = dirt; LastDark = dark;
            if (DebugLog.On) LogEdges(d, s, before, notch, dirt, host);
            if (dirt <= SmokeModel.Eps && dark <= SmokeModel.Eps) return;   // the game's own numbers stand, no write
            float shade = SmokeModel.Shade(dirt, SmokeLevel.Scale[CrewHooks.SmokeLvl]);
            if (WriteSeam != null) { WriteSeam(value, dirt, dark, accel, shade); return; }   // tools/gamecheck: the VFX writes and the curves are native, so the gate takes the numbers here
            SmokeEffectProfile p = c.profile;
            float v = SmokeModel.Clamp01(value + dirt);
            smoke.Rate = SmokeModel.Bound(p.rateCurve.Evaluate(v) * SmokeModel.RateMul(dirt), p.rateCurve.Evaluate(value), SmokeModel.MaxRateMul);   // never over twice the game's own rate for this value
            float size = SmokeModel.Bound(p.sizeCurve.Evaluate(v) * SmokeModel.SizeMul(dirt), p.sizeCurve.Evaluate(value), SmokeModel.MaxSizeMul);   // nor over 1.35 times its size
            smoke.Size0 = size;
            smoke.Size1 = size * 10f;
            Color col = p.colorGradient.Evaluate(v + Mathf.InverseLerp(c.accelInfluenceLow, c.accelInfluenceHigh, accel) + dark);
            smoke.Color = new Color(col.r * shade, col.g * shade, col.b * shade, col.a);
            Writes++;
        }

        // The decisions a test reads: a notch-up's puff (once), and the stack's wet reaching half (once per idle)
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void LogEdges(DieselLocomotive d, SmokeModel.State s, int before, int notch, float dirt, bool host)
        {
            if (DebugLog.On && before >= 0 && notch > before) Dbg.SmokePuff(d, before, notch, s.Puffed, dirt, s.Wet, host);
            if (s.Wet >= 0.5f && !s.WetLogged) { s.WetLogged = true; if (DebugLog.On) Dbg.SmokeWet(d, s.Wet); }
            else if (s.Wet < 0.1f) s.WetLogged = false;
        }
    }

    // The steam smoke on the game (SteamSmokeModel, src/Smoke.cs). Feed runs once a second per steam engine on every machine, from Steam.Tick (in its own try and
    // its own failure latch: a throw here never counts toward the mod's stand-down), and keeps the fire as the smoke reads it on the engine's record: the mode, the
    // coal burned a sq ft of grate an hour (the host's own draw; a client reads what the host wrote), the pressure, and the firings (the coal burned, a firing's
    // worth at a time: the same on both machines). Apply runs where the game steps its stack (the postfix) and only reads the record, so it is O(1) and allocates
    // nothing. It rides the game's own per-frame step because the game rewrites the effect every frame. A client knows the mode, the burn and the pressure as the
    // host last wrote them (a few seconds old at most). The game stops the effect of an engine with no fuel or standing 10 minutes (BaseLocomotive.IsIdle): nothing shows then.
    internal static class SteamSmokeHooks
    {
        internal const double SkipSeconds = 10.0;      // a step of the game clock longer than this was a skip: the coal it would count is no firing
        internal const double CaseGapSeconds = 5.0;    // the debug log's case line is no more often than this
        internal const float Eps = 0.002f;
        // the real clock (the game's), replaced by tools/gamecheck (the natives don't run under plain mono)
        internal static Func<double> Clock = null;
        internal static double Real() => Clock != null ? Clock() : Time.realtimeSinceStartupAsDouble;
        // gate only: (mode, effort, effort read at, dirt, white, rate factor, size factor); null in the game
        internal static Action<int, float, float, float, float, float, float> WriteSeam = null;
        internal static int Writes;
        internal static bool EaseOn = true;   // gate only: false shows Look's targets at once (the older rows' numbers); the game always eases
        internal static void Reset() { Writes = 0; }

        // case ids for the debug log
        internal const int CaseHot = 0, CaseForced = 1, CaseLowP = 2, CaseBanked = 3, CaseOut = 4;
        private static readonly string[] CaseNames = { "hot", "forced", "lowp", "banked", "out" };

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Feed(SteamLocomotive loco, Rec r, bool fire, bool host, KeyValueObject kv, int mode, double pf, double dt)
        {
            bool smoke = CrewHooks.SteamSmokeLive;
            if (!fire || !(smoke || FireboxDoor.On || FireGlow.On) || r.Grate <= 0) { r.SmokeOn = false; return; }   // the firings are counted for the smoke, the firebox door and the glow, each by its own setting
            r.SmokeOn = smoke;
            r.SmokeKind = mode;
            double coal;
            if (host) coal = r.DrawCoal; else { State.ReadDraw(kv, out coal, out double _, out double _); }
            float burn = coal > 0 ? (float)(coal / r.Grate) : 0f;
            r.SmokeBurn = burn;
            r.SmokePf = (float)pf;
            if (dt > 0.0 && dt <= SkipSeconds)
            {
                // the fireman fires as the coal goes: the coal burned this step (lb a sq ft) is owed until it makes a firing
                if (!double.IsNaN(r.SmokeGap)) r.SmokeGap += dt;
                int n = r.Stoker ? 0 : SteamSmokeModel.Firings(ref r.SmokeOwed, burn * dt / 3600.0);   // a stoker-fed engine is never fired by hand
                if (n > 0)
                {
                    double now = Real();
                    r.SmokeFresh = SteamSmokeModel.Fired(SteamSmokeModel.Caught(r.SmokeFresh, now - r.SmokeFreshT), n);
                    r.SmokeFreshT = now;
                    r.SmokeFired += n;
                    if (DebugLog.On && smoke) Dbg.SteamSmokeFiring(loco, mode, burn, r.SmokeFresh, n, r.SmokeGap, host);
                    r.SmokeGap = 0.0;
                }
            }
            if (DebugLog.On && smoke) Edges(loco, r, host);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Edges(SteamLocomotive loco, Rec r, bool host)
        {
            if (!r.SmokeSeen) { r.SmokeSeen = true; if (DebugLog.On) Dbg.SteamSmokeClass(loco, CrewHooks.SteamSmokeLvl, r.SmokeKind, r.Stoker, r.FiringWhy, r.OilCe > 0); }
            float force = SteamSmokeModel.Force(r.SmokeBurn);
            int cs = r.SmokeKind == SteamSmokeModel.Out ? CaseOut : r.SmokeKind == SteamSmokeModel.Banked ? CaseBanked : force > 0.05f ? CaseForced : r.SmokePf < SteamSmokeModel.LowPAt ? CaseLowP : CaseHot;
            if (cs == r.SmokeCase) return;
            double now = Real();
            if (r.SmokeCase >= 0 && now - r.SmokeCaseT < CaseGapSeconds) return;
            r.SmokeCase = cs; r.SmokeCaseT = now;
            if (DebugLog.On) Dbg.SteamSmokeCase(loco, CaseNames[cs], r.SmokeKind, r.SmokeBurn, force, r.SmokePf, host);
        }

        internal static void Apply(SteamChuffParticleController c, SmokeEffectWrapper smoke, BaseLocomotive loco)
        {
            if (!(loco is SteamLocomotive)) return;
            Rec r = Steam.Find(loco);
            if (r == null || !r.SmokeOn) return;
            float scale = SmokeLevel.Scale[CrewHooks.SteamSmokeLvl];
            float te = c.tractiveEffort;
            float fresh = r.SmokeFresh > 0f ? SteamSmokeModel.Caught(r.SmokeFresh, Real() - r.SmokeFreshT) : 0f;
            SteamSmokeModel.Look(r.SmokeKind, scale, r.SmokeBurn, r.SmokePf, te, fresh, loco.Condition, out float v, out float dirt, out float white, out float rateMul, out float sizeMul);
            if (EaseOn)
            {
                double now = Real();
                double dt = double.IsNaN(r.EaseT) ? PlumeEase.SnapSeconds : now - r.EaseT;
                r.EaseT = now;
                r.EaseVd = PlumeEase.Up(r.EaseVd, v - te, dt);
                r.EaseWhite = PlumeEase.Down(r.EaseWhite, white, dt);
                r.EaseRate = PlumeEase.Up(r.EaseRate, rateMul, dt);
                r.EaseSize = PlumeEase.Up(r.EaseSize, sizeMul, dt);
                v = SmokeModel.Clamp01(te + r.EaseVd); white = r.EaseWhite; rateMul = r.EaseRate; sizeMul = r.EaseSize;
                bool clear = r.EaseVd <= Eps && white >= 1f - Eps && Math.Abs(rateMul - 1f) <= Eps && Math.Abs(sizeMul - 1f) <= Eps;
                if (r.SmokeKind == SteamSmokeModel.Hot && clear && dirt <= Eps) return;   // clear and eased to clear: the game's own numbers stand, no write
            }
            else if (r.SmokeKind == SteamSmokeModel.Hot && dirt <= Eps && white >= 1f - Eps) return;   // a clear fire at no pull: the game's own numbers stand, no write
            Writes++;
            if (WriteSeam != null) { WriteSeam(r.SmokeKind, te, v, dirt, white, rateMul, sizeMul); return; }
            Audio.ChuffProfile p = c.profile;
            if (r.SmokeKind != SteamSmokeModel.Out || Math.Abs(rateMul - 1f) > Eps || Math.Abs(sizeMul - 1f) > Eps || v - te > Eps)
            {
                smoke.Rate = SmokeModel.Bound(p.effortToRate.Evaluate(v) * rateMul, p.effortToRate.Evaluate(te), SmokeModel.MaxRateMul);   // never over twice the game's own rate at the game's own effort
                float size = SmokeModel.Bound(p.effortToSize.Evaluate(v) * sizeMul, p.effortToSize.Evaluate(te), SmokeModel.MaxSizeMul);   // nor over 1.35 times its size
                smoke.Size0 = size;
                smoke.Size1 = size * 10f;
            }
            smoke.Color = new Color(white, white, white, p.effortToAlpha.Evaluate(v));
        }
    }
}
