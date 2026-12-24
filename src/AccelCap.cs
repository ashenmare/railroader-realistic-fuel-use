using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Game.State;
using HarmonyLib;
using Model;
using Model.AI;
using Model.AI.SpeedControl;
using Model.Ops;
using RollingStock;

namespace RealisticFuelUse
{
    // A comfortable rate of acceleration for the Auto Engineer. Stock, a stopped engineer plans from the full track speed at metre 0:
    // AutoEngineer.SetRouteProfile seeds the profile's climb limiter with +infinity when the engine is stopped, and
    // SpeedProfilePlanner.LimitAcceleration's first test (seed >= the plan's speed) then copies the plan unchanged, so the target
    // is the limit from the first metre and the engineer opens the throttle all the way. The limiter's own rate (0.7 of the pull left after the train's
    // rolling resistance and the grade) is real but never applies from a stop. Two parts, both on LimitAcceleration, which Build calls once per
    // profile and nothing else calls:
    //   a prefix (Before), once per Build: decides whether this train is covered (the feature's switch, the diesel switch, passenger or not), turns an infinite seed
    //     into 0 (the speed at the route's origin, where the infinite seed was taken: the engine was standing), and sets the cap for the transpiled call;
    //   a transpiler (Shape): the product 0.7 x (MaxAccel - RollingResistanceAccel + GradeAccel) goes through ClampB, b = max(min(b, cap), Floor).
    // Only the rate changes, and only for a train the cap would actually slow:
    //   (A) the infinite seed becomes 0 only when the train's own b from a stop (0.7 x (pull - rolling resistance + grade at metre 0)) is over the cap. A heavy train, a climb, a
    //       worn engine: its b is under the cap, the seed stays infinite and the game plans exactly as it does with the feature off (the full limit from the first metre, the
    //       engineer opens up as it always did). Before this, any stopped train got a ramp from 0, and for a train that could not follow the ramp the rollout's undershoot cost made
    //       a brake application cheaper than holding: it stopped, re-planned from 0, and looped (a worn SD7 on a climb).
    //   (B) while the cap is on for a Build, TrainPlantModel.MaxAccel (the planner's pull, which has no locomotive condition term; its one reader is the limiter) is scaled by the
    //       factor the rollout applies to the same locomotives (the condition curve and Car.TractiveForceMultiplier), so a ramp the
    //       planner builds is one the rollout's pull can follow. The scale is worked once per Build, from the pull at standstill. The floor below keeps b off zero.
    // Where the train's own net pull is under the cap b is what the game computed (scaled by B for a worn engine); the floor keeps b off zero, because a seed of 0 and b of 0
    // would plan a flat 0 for ever (the stock plan never meets it: the infinite seed skips the limiter). Deceleration is the planner's own and upstream of this method (Build),
    // and a rising ramp joins the braking envelope.
    // Not covered (the game's own plan, byte for byte): the feature off, a diesel with its switch off, a plant that is not the engineer's own.
    // The shape is checked when the patch goes on: exactly one 0.7 and one GradeAccel read, in order, then add, mul and a store, or nothing is patched (one log line).
    internal static class AccelCap
    {
        internal const float Floor = 0.02f;                   // m/s2: the least b, so a standing start can never plan a flat 0
        internal const float ClimbPercent = 1f;               // a train standing on a climb steeper than this has no gentle start
        internal const float MphToMps = 0.44704f;             // 1 mph per second in m/s2 (the game uses 0.44703928 for speed; the setting is a plain mph figure)
        internal const float PassengerFactor = 1.5f;          // passenger trains take 1.5 x the rate
        internal const double DefaultMphps = 0.30, MinMphps = 0.10, MaxMphps = 1.50;
        private const int MaxFailures = 5;
        private const float LogEvery = 10f;                   // seconds of the game's fixed clock between two accel-cap lines for one train

        internal static bool On;                              // the patches are on
        private static int _failures;
        private static bool _active;                          // set by Before for each Build, read by ClampB inside that Build
        private static float _cap;                            // m/s2
        private static float _pullScale = 1f;                 // (B) the rollout's pull over the planner's for this Build's locomotives; 1 when unknown
        internal static string PrefixName = nameof(Before);   // the gate points it at nothing to prove a patch that half goes on is taken off again
        internal static float AnchorFraction = 0.7f;          // the game's ClimbAccelFraction literal; the gate changes it to prove the shape check refuses

        // what a train is, for the cap, as bits (no allocation): MixKnown when the plant is an engineer's own, MixPassenger when any car carries passengers, MixSteam
        // when the lead is a steam engine. DefaultMix reads the game; the gate puts its own in (a stub plant has no engineer), with IdOf for the debug line's id.
        internal const int MixKnown = 1, MixPassenger = 2, MixSteam = 4;
        internal static Func<ISpeedControlPlant, int> Resolver = DefaultMix;
        internal static Func<ISpeedControlPlant, string> IdOf = DefaultId;
        // (B) the rollout's pull over the planner's, for a plant: the game's by default (the condition curve and the tractive multiplier on the engineer's locomotives); the gate puts its own in
        internal static Func<ISpeedControlPlant, float> PullScaleOf = DefaultPullScale;
        internal static Func<BaseLocomotive, float> ConditionMult = DefaultConditionMult;

        private static Func<TrainPlantModel, AutoEngineer> _aeOf;
        private static Func<AutoEngineer, IReadOnlyList<Car>> _coupled;
        private static Func<AutoEngineer, IReadOnlyList<BaseLocomotive>> _muLocos;
        internal static MethodInfo MaxAccelM;
        internal static MethodInfo LimitM;

        private sealed class Rec { internal bool Seen, SeedFix, Climb; internal float Cap; internal float LastT = float.NegativeInfinity; }
        private static ConditionalWeakTable<object, Rec> _recs = new ConditionalWeakTable<object, Rec>();
        private static readonly ConditionalWeakTable<object, Rec>.CreateValueCallback NewRec = _ => new Rec();

        internal static void ResetWorld() { _failures = 0; _active = false; _pullScale = 1f; _recs = new ConditionalWeakTable<object, Rec>(); }

        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Main.Settings.enabled && Main.Settings.aeAccelLimit && StateManager.IsHost;

        // ---- the setting, as m/s2 ----

        // The slider's mph per second as the planner's m/s2, and a passenger train's share. A hand-edited value is held to the slider's range, a bad one to the default.
        internal static float CapMps2(double mphps, bool passenger)
        {
            if (double.IsNaN(mphps) || double.IsInfinity(mphps)) mphps = DefaultMphps;
            if (mphps < MinMphps) mphps = MinMphps;
            if (mphps > MaxMphps) mphps = MaxMphps;
            return (float)(mphps * MphToMps) * (passenger ? PassengerFactor : 1f);
        }

        // b with the cap and the floor (the transpiled call). Not covered: b as it came.
        internal static float ClampB(float b) => Switch.Live && _active ? Math.Max(Math.Min(b, _cap), Floor) : b;

        // (B) the postfix on TrainPlantModel.MaxAccel: the planner's pull as the rollout's, while the cap is on for this Build. A Build that is not covered is never scaled.
        internal static float Scaled(float maxAccel) => _active ? maxAccel * _pullScale : maxAccel;
        private static void AfterMaxAccel(ref float __result) { if (!Switch.Live) return; __result = Scaled(__result); }
        // the Build is over: the planner's pull is the game's own again until the next covered Build (MaxAccel has no other reader, but nothing here counts on that)
        private static void After() { if (!Switch.Live) return; _active = false; }

        // ---- finding and patching ----

        internal static void Patch(Harmony harmony)
        {
            On = false; _active = false; LimitM = null;
            string why = null;
            try
            {
                // SpeedProfilePlanner.LimitAcceleration(List<SpeedProfileSegment> envelope, List<float> grid, float[] gradePercent, ISpeedControlPlant plant, float seedMps,
                // List<SpeedProfileSegment> result) is private static void, called once, by Build. The first test copies a plan segment unchanged when the seed is at
                // or above its speed; the b line is b = 0.7 x (plant.MaxAccel(v) - plant.RollingResistanceAccel(v) + plant.GradeAccel(gradePercent[i])) as a literal 0.7f (the const
                // ClimbAccelFraction is not read), then b = max(0, b).
                MethodInfo m = typeof(SpeedProfilePlanner).GetMethod("LimitAcceleration", BindingFlags.Static | BindingFlags.NonPublic);
                ParameterInfo[] ps = m == null ? null : m.GetParameters();
                bool ok = m != null && m.ReturnType == typeof(void) && ps.Length == 6 && ps[2].ParameterType == typeof(float[]) && ps[2].Name == "gradePercent"
                    && ps[3].ParameterType == typeof(ISpeedControlPlant) && ps[3].Name == "plant" && ps[4].ParameterType == typeof(float) && ps[4].Name == "seedMps";
                if (!ok) why = "its limiter isn't as expected";
                // TrainPlantModel (public class) holds the engineer in its private readonly field _ae; AutoEngineer.Locomotive is a public property,
                // and AutoEngineer.CachedCoupled() a private IReadOnlyList<Car> method that fills _cachedCoupled from Locomotive.EnumerateCoupled() once and again after InvalidateCachedCars,
                // which gives the train's cars without a new list.
                FieldInfo ae = typeof(TrainPlantModel).GetField("_ae", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo cc = typeof(AutoEngineer).GetMethod("CachedCoupled", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (why == null && (ae == null || ae.FieldType != typeof(AutoEngineer) || cc == null || cc.ReturnType != typeof(IReadOnlyList<Car>)
                    || typeof(AutoEngineer).GetProperty("Locomotive", BindingFlags.Instance | BindingFlags.Public)?.PropertyType != typeof(BaseLocomotive))) why = "its train isn't as expected";
                if (why == null)
                {
                    var dm = new DynamicMethod("RfuAeOf", typeof(AutoEngineer), new[] { typeof(TrainPlantModel) }, typeof(AccelCap).Module, true);
                    ILGenerator il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldfld, ae); il.Emit(OpCodes.Ret);
                    _aeOf = (Func<TrainPlantModel, AutoEngineer>)dm.CreateDelegate(typeof(Func<TrainPlantModel, AutoEngineer>));
                    _coupled = (Func<AutoEngineer, IReadOnlyList<Car>>)Delegate.CreateDelegate(typeof(Func<AutoEngineer, IReadOnlyList<Car>>), cc);
                    // CarOpsExtensions.IsPassengerCar(this Car) is public static: true when a load slot of the car's definition requires "rr/passengers".
                    // Resolved here so a game that moved it leaves the feature off; the planner reads it once per car per Build.
                    if (typeof(CarOpsExtensions).GetMethod("IsPassengerCar", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(Car) }, null) == null) why = "its passenger test isn't as expected";
                }
                // TrainPlantModel.MaxAccel(float) is public, returns float and is read once, by LimitAcceleration; it sums the locomotives' pull from
                // AutoEngineer.CachedMuConnectedLocomotives() (internal, IReadOnlyList<BaseLocomotive>) with no condition term, where the
                // rollout multiplies each locomotive's pull by Config.Shared.tractiveEffortMultForCondition.Evaluate(Condition) and Car.TractiveForceMultiplier. The curve is, by default, Linear(0,0,1,1); the condition is BaseLocomotive.Condition.
                // Breaks if wrong: the ramp is built for a locomotive
                // at full condition again (the Cqx9 loop on a worn one), or the feature is left off with one log line.
                MaxAccelM = typeof(TrainPlantModel).GetMethod("MaxAccel", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
                MethodInfo mu = typeof(AutoEngineer).GetMethod("CachedMuConnectedLocomotives", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (why == null && (MaxAccelM == null || MaxAccelM.ReturnType != typeof(float) || mu == null || mu.ReturnType != typeof(IReadOnlyList<BaseLocomotive>)
                    || typeof(Config).GetField("tractiveEffortMultForCondition") == null || typeof(Car).GetProperty("TractiveForceMultiplier", BindingFlags.Static | BindingFlags.Public) == null)) why = "its pull isn't as expected";
                if (why == null) _muLocos = (Func<AutoEngineer, IReadOnlyList<BaseLocomotive>>)Delegate.CreateDelegate(typeof(Func<AutoEngineer, IReadOnlyList<BaseLocomotive>>), mu);
                if (why == null)
                {
                    LimitM = m;
                    harmony.Patch(m, transpiler: new HarmonyMethod(typeof(AccelCap).GetMethod(nameof(Shape), BindingFlags.Static | BindingFlags.NonPublic)));
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(AccelCap).GetMethod(PrefixName, BindingFlags.Static | BindingFlags.NonPublic)));
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(AccelCap).GetMethod(nameof(After), BindingFlags.Static | BindingFlags.NonPublic)));
                    harmony.Patch(MaxAccelM, postfix: new HarmonyMethod(typeof(AccelCap).GetMethod(nameof(AfterMaxAccel), BindingFlags.Static | BindingFlags.NonPublic)));
                    On = true;
                    return;
                }
            }
            catch (Exception e)
            {
                On = false;   // what went on stays (nothing is ever unpatched, src/PatchOnce.cs) and does nothing: every body tests Live (On) first
                why = PathClean.CleanText(e.Message);
            }
            Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's own rate of acceleration (" + why + "); the rest of the mod works");
        }

        // the product (0.7 x (...)) goes through ClampB before its store: exactly one 0.7 and one GradeAccel read, the read after the 0.7, then add, mul and a store
        private static IEnumerable<CodeInstruction> Shape(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            MethodInfo grade = typeof(ISpeedControlPlant).GetMethod("GradeAccel");
            int frac = -1, nFrac = 0, rd = -1, nRd = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].opcode == OpCodes.Ldc_R4 && list[i].operand is float f && f == AnchorFraction) { frac = i; nFrac++; }
                if ((list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call) && list[i].operand is MethodInfo mi
                    && mi.MetadataToken == grade.MetadataToken && mi.Module == grade.Module) { rd = i; nRd++; }
            }
            if (nFrac != 1 || nRd != 1) throw new InvalidOperationException("the climb limiter has " + nFrac + " of the fraction and " + nRd + " of the grade read, not one each");
            if (frac > rd || rd + 3 >= list.Count || list[rd + 1].opcode != OpCodes.Add || list[rd + 2].opcode != OpCodes.Mul || !IsStore(list[rd + 3].opcode))
                throw new InvalidOperationException("the climb limiter's product isn't in the expected order");
            var call = new CodeInstruction(OpCodes.Call, typeof(AccelCap).GetMethod(nameof(ClampB), BindingFlags.Static | BindingFlags.NonPublic));
            call.labels.AddRange(list[rd + 3].labels); list[rd + 3].labels.Clear();    // a jump to the store passes through the clamp
            call.blocks.AddRange(list[rd + 3].blocks); list[rd + 3].blocks.Clear();
            list.Insert(rd + 3, call);
            return list;
        }

        private static bool IsStore(OpCode o) => o == OpCodes.Stloc || o == OpCodes.Stloc_S || o == OpCodes.Stloc_0 || o == OpCodes.Stloc_1 || o == OpCodes.Stloc_2 || o == OpCodes.Stloc_3;

        // ---- once per Build ----

        private static void Before(ISpeedControlPlant plant, float[] gradePercent, ref float seedMps)
        {
            if (!Switch.Live) return;
            _active = false;   // a Build that is not covered never inherits the last one's state
            try { if (!Live) return; Decide(plant, gradePercent, ref seedMps); }
            catch (Exception e) { _active = false; Failed("the Auto Engineer's rate of acceleration", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Decide(ISpeedControlPlant plant, float[] gradePercent, ref float seedMps)
        {
            int mix = Resolver(plant);
            if ((mix & MixKnown) == 0) return;
            bool steam = (mix & MixSteam) != 0, passenger = (mix & MixPassenger) != 0;
            if (!steam && !Main.Settings.aeAccelDiesels) return;
            float cap = CapMps2(Main.Settings.aeAccelMphps, passenger);
            // (B) the planner's pull as the rollout's: worked once for this Build, and on for MaxAccel from here (so the figure below is the one the planner will use)
            float scale = PullScaleOf(plant);
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale < 0f) scale = 1f;
            if (scale > 10f) scale = 10f;
            _pullScale = scale; _cap = cap; _active = true;
            // a stopped engineer's seed is +infinity at the route's origin; the rebuild reuses it, same origin: the speed there was 0. (A) It becomes 0, a ramp, only
            // when the train's own b from a stop is over the cap: otherwise the cap would change nothing but the start (a ramp the train may not be able to follow), and the game's plan stands.
            // (C) on a climb there is no gentle start: a train the cap would slow (the same test) keeps the game's seed and gets no cap, on the first build and on each rebuild while it
            // still stands on the climb. A light engine outran the ramp at once there, was braked to a stop and started again, over and over. The pull scale and the floor stay, and a
            // train under the cap is planned as on the level. gradePercent[0] is the average grade under the train, positive DOWN hill (it is added to the pull).
            bool seedFix = false, climb = false;
            float grade = gradePercent != null && gradePercent.Length > 0 ? gradePercent[0] : 0f;
            if (float.IsPositiveInfinity(seedMps) || grade < -ClimbPercent)
            {
                float raw = AnchorFraction * (plant.MaxAccel(0f) - plant.RollingResistanceAccel(0f) + plant.GradeAccel(grade));
                if (grade < -ClimbPercent) { if (raw > cap) { climb = true; _cap = float.PositiveInfinity; } }
                else if (raw > cap) { seedFix = true; seedMps = 0f; }
            }
            if (DebugLog.On) LogChange(plant, passenger, steam, cap, seedFix, climb, seedMps, gradePercent);
        }

        // Debug log only: one line per train when the cap or the seed fix changes, and at most one every LogEvery seconds; nothing per tick
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogChange(ISpeedControlPlant plant, bool passenger, bool steam, float cap, bool seedFix, bool climb, float seed, float[] gradePercent)
        {
            Rec r = _recs.GetValue(plant, NewRec);
            float now = CrewHooks.Now();
            if (r.Seen && r.Cap == cap && r.SeedFix == seedFix && r.Climb == climb) return;
            if (now - r.LastT < LogEvery) return;
            r.Seen = true; r.Cap = cap; r.SeedFix = seedFix; r.Climb = climb; r.LastT = now;
            float sd = float.IsPositiveInfinity(seed) ? 0f : seed;
            float raw = 0.7f * (plant.MaxAccel(sd) - plant.RollingResistanceAccel(sd) + plant.GradeAccel(gradePercent != null && gradePercent.Length > 0 ? gradePercent[0] : 0f));
            DebugLog.Event(Main.Id, "accel-cap", "id", IdOf(plant) ?? "", "capMphps", Math.Round(cap / MphToMps, 3), "passenger", passenger, "diesel", !steam,
                "seedFix", seedFix, "pullScale", Math.Round(_pullScale, 3), "stockBMphps", Math.Round(Math.Max(0f, raw) / MphToMps, 3), "cappedBMphps", Math.Round(Math.Max(Math.Min(raw, _cap), Floor) / MphToMps, 3),
                "why", climb ? "climb" : "cap", "gradePct", Math.Round(gradePercent != null && gradePercent.Length > 0 ? -gradePercent[0] : 0f, 2));
        }

        // (B) the rollout's pull over the planner's: each locomotive's pull at standstill times its condition multiplier and the game's tractive multiplier, over the pull as the planner sums it
        // (the same locomotives, AutoEngineer.CachedMuConnectedLocomotives). 1 for a plant that is not the engineer's own or a train with no pull.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float DefaultPullScale(ISpeedControlPlant plant)
        {
            var model = plant as TrainPlantModel;
            if (model == null) return 1f;
            AutoEngineer ae = _aeOf(model);
            if (ae == null) return 1f;
            IReadOnlyList<BaseLocomotive> locos = _muLocos(ae);
            float tf = Car.TractiveForceMultiplier;
            double num = 0.0, den = 0.0;
            for (int i = 0; i < locos.Count; i++)
            {
                float te = locos[i].MaxTractiveEffortAtVelocity(0f);
                if (!(te > 0f)) continue;
                num += te * (double)ConditionMult(locos[i]) * tf; den += te;
            }
            return den > 0.0 ? (float)(num / den) : 1f;
        }

        // the rollout's own condition multiplier (RolloutPlantBuilder.TractiveEffortConditionMultiplier: 1 when the config or its curve is missing)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float DefaultConditionMult(BaseLocomotive loco)
        {
            Config shared = Config.Shared;
            return shared == null || shared.tractiveEffortMultForCondition == null ? 1f : shared.tractiveEffortMultForCondition.Evaluate(loco.Condition);
        }

        // the engineer's own train, read from the plant the game gave Build
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int DefaultMix(ISpeedControlPlant plant)
        {
            var model = plant as TrainPlantModel;
            if (model == null) return 0;
            AutoEngineer ae = _aeOf(model);
            if (ae == null || ae.Locomotive == null) return 0;
            bool pax = false;
            IReadOnlyList<Car> cars = _coupled(ae);
            for (int i = 0; i < cars.Count && !pax; i++) pax = cars[i].IsPassengerCar();
            // a lead that is not steam counts with the diesels (the game has no other kind of engine)
            return MixKnown | (pax ? MixPassenger : 0) | (ae.Locomotive is SteamLocomotive ? MixSteam : 0);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string DefaultId(ISpeedControlPlant plant)
        {
            AutoEngineer ae = plant is TrainPlantModel model ? _aeOf(model) : null;
            return ae != null && ae.Locomotive != null ? ae.Locomotive.id : null;
        }

        // The least-loaded of the engineer's units (the lead and every unit coupled to it in multiple unit): the train has taken up only what its slowest unit has. NaN: no unit answers.
        internal static float LeastLoaded(AutoEngineer ae, BaseLocomotive lead)
        {
            float least = LoadState.Of(lead);
            Func<AutoEngineer, IReadOnlyList<BaseLocomotive>> mu = _muLocos;
            if (mu == null || (object)ae == null) return least;
            try
            {
                IReadOnlyList<BaseLocomotive> units = mu(ae);
                for (int i = 0; i < units.Count; i++)
                {
                    float v = LoadState.Of(units[i]);
                    if (!float.IsNaN(v) && (float.IsNaN(least) || v < least)) least = v;
                }
            }
            catch (Exception) { }
            return least;
        }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-accel-cap", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer's rate of acceleration is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }
    }
}
