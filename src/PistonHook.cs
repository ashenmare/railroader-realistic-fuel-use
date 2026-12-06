using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using Model.Database;
using Model.Definition;
using Model.Definition.Data;
using Model.Physics;

namespace RealisticFuelUse
{
    // The piston speed factor (Piston, Logic.cs) in the game's place. The game takes the factor from one static method,
    // TrainMath.PistonSpeedEfficiency(SteamEngineCharacteristics, float), and every place that works a steam engine's pull from its size calls it:
    // the live engine, the train rating's three calls and the Auto Engineer's pull table.
    // One postfix on it sets the result, so all five follow and agree. A postfix on the engine's pull or the locomotive's maximum pull would miss the rating and the table, which never call them.
    // The factor is the same whatever else the mod does to a pull (the boiler's pressure factor is a multiplier on the finished pull, Hooks.AfterEngineTe), and it is the game's own number while the
    // mod is off in the world, with the setting off, or after the patch stood down.
    // TrainMath.PistonSpeedEfficiency is public static, returns float and takes the characteristics struct and the speed in mph; the struct's PistonDiameter, PistonStroke and
    // DriverDiameter are public readonly floats (inches). Its body is over Mono's 20 byte inline limit (Reflect.Patchable), so a call reaches the patch.
    // The definitions' pistons and drivers, for the poppet valve lookup.
    //
    // The postfix gets the engine's size and nothing else (a struct of numbers, never the car), so it cannot ask which engine this is. An engine this mod's own table marks as poppet valved (EngineSpec.Valves 2;
    // never a player's or a pack's file, EngineData.For: every machine works the pull, so all must agree) is told apart by its size: at each world load every steam definition in the content library is listed, and the size of each marked one (the piston bore, the stroke and the
    // driver, for the main engine and for each articulated engine set) goes into one small array. The postfix compares the three figures with each entry, no allocation. A size that an unmarked definition also has
    // is left out (one line in the log), so an engine is never given another's valves. No stock engine is marked poppet, so the array is empty.
    internal static class PistonHook
    {
        internal static bool On;                     // the patch is on
        internal static MethodInfo TargetM;          // the game's method, when found
        private const int MaxFailures = 5;
        private static int _failures;
        internal static string PostfixName = nameof(After);   // the gate points it at nothing to prove a patch that cannot go on is taken off again

        // one engine's size: piston bore, stroke and driver diameter, inches
        internal struct Size { internal float Bore, Stroke, Driver; }
        private static readonly Size[] NoSizes = new Size[0];
        private static volatile Size[] _poppet = NoSizes;
        internal static int PoppetCount => _poppet.Length;

        // whether the setting is on and the curve is the mod's in this world (the host's value on a client, Cfg)
        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Cfg.Now.PistonCurve;
        // whether the patch is on and has not stood down (the modern engines' rule needs it whatever the setting says, SuperHook)
        internal static bool Usable => On && _failures < MaxFailures;

        // whether an engine of this size is one the data marks as poppet valved
        internal static bool IsPoppet(float bore, float stroke, float driver)
        {
            Size[] list = _poppet;
            for (int i = 0; i < list.Length; i++)
                if (Piston.Same(list[i].Bore, bore) && Piston.Same(list[i].Stroke, stroke) && Piston.Same(list[i].Driver, driver)) return true;
            return false;
        }

        // The postfix: the game's result replaced by the curve's, from the stroke and the driver the characteristics hold. The bore is read only to tell a marked engine. An engine the modern
        // rule marks (SuperHook) gets 1 while that rule is in force, whatever this setting says: its own pull table carries the piston speed.
        private static void After(TrainMath.SteamEngineCharacteristics chars, float velocityMph, ref float __result)
        {
            if (!Switch.Live) return;
            bool curve = Live;
            if (!curve && SuperHook.MarkedCount == 0) return;
            try
            {
                if (SuperHook.IsMarked(chars.PistonDiameter, chars.PistonStroke, chars.DriverDiameter, chars.HeatingSurfaceShare)) { __result = 1f; return; }
                if (!curve) return;
                bool poppet = _poppet.Length != 0 && IsPoppet(chars.PistonDiameter, chars.PistonStroke, chars.DriverDiameter);
                __result = Piston.Result(chars.PistonStroke, chars.DriverDiameter, velocityMph, poppet, __result);
            }
            catch (Exception e) { Failed("the piston speed curve", e); }
        }

        // ---- finding and patching ----

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false; TargetM = null; _failures = 0;
            string why = null;
            try
            {
                MethodInfo m = typeof(TrainMath).GetMethod("PistonSpeedEfficiency", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(TrainMath.SteamEngineCharacteristics), typeof(float) }, null);
                Type st = typeof(TrainMath.SteamEngineCharacteristics);
                bool fields = true;
                foreach (string f in new[] { "PistonDiameter", "PistonStroke", "DriverDiameter" })
                {
                    FieldInfo fi = st.GetField(f, BindingFlags.Instance | BindingFlags.Public);
                    if (fi == null || fi.FieldType != typeof(float)) fields = false;
                }
                if (m == null || m.ReturnType != typeof(float)) why = "its piston speed factor isn't as expected";
                else if (!fields) why = "its engine size isn't as expected";
                else if (!Reflect.Patchable(m)) why = "its piston speed factor is too small to patch safely";
                if (why == null)
                {
                    MethodInfo post = typeof(PistonHook).GetMethod(PostfixName, BindingFlags.Static | BindingFlags.NonPublic);
                    if (post == null) throw new InvalidOperationException("no postfix");
                    RuntimeHelpers.PrepareMethod(post.MethodHandle);
                    harmony.Patch(m, postfix: new HarmonyMethod(post));
                    TargetM = m;
                    On = true;
                    return;
                }
            }
            catch (Exception e)
            {
                TargetM = null; On = false;   // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs): every body tests Live (On) first
                why = PathClean.CleanText(e.Message);
            }
            Main.Log?.Warning("Realistic Steam and Fuel Use: the piston speed curve stays the game's own (" + why + "); the rest of the mod works");
        }

        // ---- once per world load, after EngineData.Load ----

        // The world load's call: the content library's list (the gate's own list when it gives one), and a new world tries the patch's failures again.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build()
        {
            _failures = 0;
            IEnumerable<TypedContainerItem<CarDefinition>> all = null;
            try { all = FuelOil.ListSeam != null ? (IEnumerable<TypedContainerItem<CarDefinition>>)FuelOil.ListSeam() : TrainController.Shared?.ContentLibrary?.AllCarDefinitionInfos; }
            catch (Exception e) { Main.WarnOnce("fail-piston-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so no engine has poppet valves: " + PathClean.CleanText(e.Message)); }
            Build(all);
        }

        // Every steam definition the content library lists whose data says poppet valves: its engines' sizes go into the array. `all` is the library's list (null: not listed).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build(IEnumerable<TypedContainerItem<CarDefinition>> all)
        {
            _poppet = NoSizes;
            if (all == null) return;
            var marked = new List<Size>();
            var plain = new List<Size>();
            int shared = 0;
            try
            {
                foreach (TypedContainerItem<CarDefinition> item in all)
                {
                    if (!(item.Definition is SteamLocomotiveDefinition sd)) continue;
                    bool poppet = EngineData.For(item.Identifier, out string _).Valves == 2;
                    SizesOf(sd, poppet ? marked : plain);
                }
                if (marked.Count == 0) return;
                var keep = new List<Size>();
                foreach (Size s in marked)
                {
                    bool clash = false;
                    foreach (Size p in plain) if (Piston.Same(p.Bore, s.Bore) && Piston.Same(p.Stroke, s.Stroke) && Piston.Same(p.Driver, s.Driver)) { clash = true; break; }
                    bool dup = false;
                    foreach (Size k in keep) if (Piston.Same(k.Bore, s.Bore) && Piston.Same(k.Stroke, s.Stroke) && Piston.Same(k.Driver, s.Driver)) { dup = true; break; }
                    if (clash) shared++;
                    else if (!dup) keep.Add(s);
                }
                if (shared > 0) Main.WarnOnce("piston-poppet-shared", "Realistic Steam and Fuel Use: " + shared + " engine size(s) marked poppet valved are also the size of an engine that isn't, so those get the common piston speed curve.");
                _poppet = keep.Count == 0 ? NoSizes : keep.ToArray();
            }
            catch (Exception e) { _poppet = NoSizes; Main.WarnOnce("fail-piston-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so no engine has poppet valves: " + PathClean.CleanText(e.Message)); }
            if (DebugLog.On) DebugLog.Event(Main.Id, "piston-poppet", "sizes", _poppet.Length, "shared", shared);
        }

        // the sizes of one steam definition's engines as the game makes them (the main engine from the definition, an articulated's sets from theirs): TractiveEffortRating.PrimaryCharacteristics
        // and SetCharacteristics, the live engine's fields
        private static void SizesOf(SteamLocomotiveDefinition sd, List<Size> into)
        {
            float drv = sd.Wheelsets != null && sd.Wheelsets.Count > sd.MainDriverIndex ? sd.Wheelsets[sd.MainDriverIndex].Diameter * 39.37008f : 50f;
            into.Add(new Size { Bore = sd.PistonDiameterInches, Stroke = sd.PistonStrokeInches, Driver = drv });
            if (sd is ArticulatedSteamLocomotiveDefinition art && art.EngineSets != null)
                foreach (SteamEngineSetDefinition set in art.EngineSets)
                {
                    if (set == null) continue;
                    float sdrv = set.Wheelsets != null && set.Wheelsets.Count > set.DriverWheelsetIndex ? set.Wheelsets[set.DriverWheelsetIndex].Diameter * 39.37008f : 50f;
                    into.Add(new Size { Bore = set.PistonDiameterInches, Stroke = set.PistonStrokeInches, Driver = sdrv });
                }
        }

        internal static void Reset() { _poppet = NoSizes; _failures = 0; }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-piston-curve", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the piston speed factor is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // The debug line for one engine (once, when its record is made): the curve it got, its knee and slope, and the piston speed and factor at 30, 50 and 70 mph. A modern engine's pull is
        // described by SuperHook's line (its piston factor is 1).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Describe(string id, float bore, float stroke, float driver, int set)
        {
            bool mod = Live;
            bool poppet = mod && IsPoppet(bore, stroke, driver);
            string curve = !mod ? "game" : (poppet ? "poppet" : "common");
            float knee = !mod ? Piston.GameKnee : (poppet ? Piston.PoppetKnee : Piston.Knee);
            float slope = !mod ? Piston.GameDrop / Piston.GameSpan : (poppet ? Piston.PoppetSlope : Piston.Slope);
            float p30 = Piston.Speed(stroke, driver, 30f), p50 = Piston.Speed(stroke, driver, 50f), p70 = Piston.Speed(stroke, driver, 70f);
            Func<float, float> fac = ps => !mod ? Piston.GameFactor(ps) : Piston.Factor(ps, poppet);
            if (DebugLog.On) Dbg.PistonCurve(id, set, curve, knee, slope, p30, fac(p30), p50, fac(p50), p70, fac(p70));
        }
    }
}
