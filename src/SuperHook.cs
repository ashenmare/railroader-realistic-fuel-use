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
    // The modern engine's pull (SuperPower, Logic.cs) in the game's place. Every place that works a steam engine's pull from its size calls one static method,
    // TrainMath.TractiveEffort(SteamEngineCharacteristics, float, float): the live engine, which its pull, its maximum pull and its starting pull go through,
    // the train rating's three calls, the Auto Engineer's pull table and the equipment window's starting pull
    //. One postfix on it reaches all seven, so the live engine, the planner, the rating and the price agree. It returns at once for any engine not marked, so an
    // unmarked engine's pull is the game's own result (and the piston curve's, PistonHook) bit for bit. For a marked one the piston speed factor is 1 (PistonHook asks IsMarked): the table carries it.
    // TrainMath.TractiveEffort is public static, returns float and takes the characteristics struct, the speed in mph and the boiler pressure; it returns the starting pull
    // under 0.001 mph; the struct's PistonDiameter, PistonStroke, DriverDiameter and HeatingSurfaceShare are public readonly floats and StartingTractiveEffort(float) is public
    //. Its body is over Mono's 20 byte inline limit (Reflect.Patchable), so a call reaches the patch.
    // The definitions' pistons, drivers and heating surface, for the size of a marked engine.
    //
    // The postfix gets the engine's size, never the car, so a marked engine is told by its size: at each world load every steam definition in the content library whose row in this mod's own
    // table is marked Modern, and is not articulated, gives its four figures (piston bore, stroke, driver and the heating surface the game hands the struct
    //) and its pull table (SuperPower.Table) to one small array. A size an unmarked definition also has is left out (one line in the log).
    // The table is made from the definition and the shipped row at the default grate limit, never a setting, a player's file or the boiler's state, so every machine works the same pull.
    // An engine the table marks Express (ExpressPower) goes through the same list and the same postfix with its own table; its boiler is not the modern one (Steam.Make asks the row).
    // The rule needs the piston curve's patch (PistonHook) to be on, so the game's own steep piston factor never multiplies a marked engine's curve: when that patch could not go on or stood down,
    // this one does nothing either.
    internal static class SuperHook
    {
        internal static bool On;                     // the patch is on
        internal static MethodInfo TargetM;          // the game's method, when found
        private const int MaxFailures = 5;
        private static int _failures;
        internal static string PostfixName = nameof(After);   // the gate points it at nothing to prove a patch that cannot go on is taken off again

        // one marked engine size and its table
        internal sealed class Entry
        {
            internal float Bore, Stroke, Driver, Hs;
            internal bool Poppet;
            internal bool Express;                   // an Express mark's table (ExpressPower.Table), not a Modern one's
            internal float[] F;                      // SuperPower.Table, 221 rows
            internal string Id;
            internal double RatedPull, Steam, Ask;   // the rated pull the table was made at (lb), the design boiler (lb an hour) and what the cylinders ask at their peak
        }
        private static readonly Entry[] NoEntries = new Entry[0];
        private static volatile Entry[] _marked = NoEntries;
        internal static int MarkedCount => _marked.Length;

        // whether the rule is in force in this world: the patch on, the piston curve's patch on and not stood down, the mod live, the switch on (the host's value on a client, Cfg)
        internal static bool Live => On && PistonHook.Usable && Switch.Live && _failures < MaxFailures && Cfg.Now.SuperPower;

        // the entry of a size, or null
        internal static Entry Find(float bore, float stroke, float driver, float hs)
        {
            Entry[] list = _marked;
            for (int i = 0; i < list.Length; i++)
            {
                Entry en = list[i];
                if (Piston.Same(en.Bore, bore) && Piston.Same(en.Stroke, stroke) && Piston.Same(en.Driver, driver) && Piston.Same(en.Hs, hs)) return en;
            }
            return null;
        }

        // whether a size is a marked engine's while the rule is in force (the piston curve's postfix answers 1 for it)
        internal static bool IsMarked(float bore, float stroke, float driver, float hs) => _marked.Length != 0 && Live && Find(bore, stroke, driver, hs) != null;

        // The postfix: for a marked size above a crawl, the greater of the game's own result times the piston factor the engine would have unmarked and the rated pull at the call's pressure times
        // the table. Under 0.001 mph (the starting pull) and for no pull at all the game's result stands.
        private static void After(TrainMath.SteamEngineCharacteristics chars, float velocityMph, float boilerPressure, ref float __result)
        {
            if (_marked.Length == 0 || !Live) return;
            try
            {
                if (!(velocityMph >= 0.001f) || !(__result > 0f)) return;
                Entry en = Find(chars.PistonDiameter, chars.PistonStroke, chars.DriverDiameter, chars.HeatingSurfaceShare);
                if (en == null) return;
                float ps = Piston.Speed(chars.PistonStroke, chars.DriverDiameter, velocityMph);
                float own = PistonHook.Live ? Piston.Factor(ps, en.Poppet) : Piston.GameFactor(ps);
                __result = SuperPower.Pull(__result, own, chars.StartingTractiveEffort(boilerPressure), en.F, velocityMph);
            }
            catch (Exception ex) { Failed("the modern engine's pull", ex); }
        }

        // ---- finding and patching ----

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false; TargetM = null; _failures = 0;
            string why = null;
            try
            {
                Type st = typeof(TrainMath.SteamEngineCharacteristics);
                MethodInfo m = typeof(TrainMath).GetMethod("TractiveEffort", BindingFlags.Static | BindingFlags.Public, null, new[] { st, typeof(float), typeof(float) }, null);
                bool fields = true;
                foreach (string f in new[] { "PistonDiameter", "PistonStroke", "DriverDiameter", "HeatingSurfaceShare" })
                {
                    FieldInfo fi = st.GetField(f, BindingFlags.Instance | BindingFlags.Public);
                    if (fi == null || fi.FieldType != typeof(float)) fields = false;
                }
                MethodInfo start = st.GetMethod("StartingTractiveEffort", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(float) }, null);
                if (m == null || m.ReturnType != typeof(float)) why = "its pull isn't as expected";
                else if (!fields || start == null || start.ReturnType != typeof(float)) why = "its engine size isn't as expected";
                else if (!PistonHook.On) why = "the piston speed curve isn't on";
                else if (!Reflect.Patchable(m)) why = "its pull is too small to patch safely";
                if (why == null)
                {
                    MethodInfo post = typeof(SuperHook).GetMethod(PostfixName, BindingFlags.Static | BindingFlags.NonPublic);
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
            Main.Log?.Warning("Realistic Steam and Fuel Use: the modern engines' pull stays the game's own (" + why + "); the rest of the mod works");
        }

        // ---- once per world load, after EngineData.Load ----

        // The world load's call: the content library's list (the gate's own list when it gives one), and a new world tries the patch's failures again.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build()
        {
            _failures = 0;
            IEnumerable<TypedContainerItem<CarDefinition>> all = null;
            try { all = FuelOil.ListSeam != null ? (IEnumerable<TypedContainerItem<CarDefinition>>)FuelOil.ListSeam() : TrainController.Shared?.ContentLibrary?.AllCarDefinitionInfos; }
            catch (Exception e) { Main.WarnOnce("fail-super-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so no engine is modern: " + PathClean.CleanText(e.Message)); }
            Build(all);
        }

        // Every steam definition the library lists that this mod's own table marks Modern and that is not articulated: its size and its table into the array. `all` is the library's list (null: not listed).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build(IEnumerable<TypedContainerItem<CarDefinition>> all)
        {
            _marked = NoEntries;
            if (all == null) return;
            var marked = new List<Entry>();
            var plain = new List<Entry>();
            int shared = 0;
            try
            {
                foreach (TypedContainerItem<CarDefinition> item in all)
                {
                    if (!(item.Definition is SteamLocomotiveDefinition sd)) continue;
                    EngineSpec row = EngineData.Shipped(item.Identifier);
                    bool art = sd is ArticulatedSteamLocomotiveDefinition;
                    if (row.Modern == true && !art) marked.Add(Make(item.Identifier, sd, row));
                    else if (row.Express == true && !art) marked.Add(Make(item.Identifier, sd, row));   // an Express mark: the same list, its own table
                    else
                    {
                        // an unmarked definition's sizes, to find a marked size it shares: the main engine with its surface, an articulated's sets by their three figures (their surface share differs by site)
                        plain.Add(new Entry { Bore = sd.PistonDiameterInches, Stroke = sd.PistonStrokeInches, Driver = Driver(sd.Wheelsets, sd.MainDriverIndex), Hs = sd.TotalHeatingSurface });
                        if (sd is ArticulatedSteamLocomotiveDefinition a && a.EngineSets != null)
                            foreach (SteamEngineSetDefinition set in a.EngineSets)
                                if (set != null) plain.Add(new Entry { Bore = set.PistonDiameterInches, Stroke = set.PistonStrokeInches, Driver = Driver(set.Wheelsets, set.DriverWheelsetIndex), Hs = float.NaN });
                    }
                }
                if (marked.Count == 0) return;
                var keep = new List<Entry>();
                foreach (Entry s in marked)
                {
                    bool clash = false;
                    foreach (Entry p in plain)
                        if (Piston.Same(p.Bore, s.Bore) && Piston.Same(p.Stroke, s.Stroke) && Piston.Same(p.Driver, s.Driver) && (float.IsNaN(p.Hs) || Piston.Same(p.Hs, s.Hs))) { clash = true; break; }
                    bool dup = false;
                    foreach (Entry k in keep) if (Piston.Same(k.Bore, s.Bore) && Piston.Same(k.Stroke, s.Stroke) && Piston.Same(k.Driver, s.Driver) && Piston.Same(k.Hs, s.Hs)) { dup = true; break; }
                    if (clash) shared++;
                    else if (!dup) keep.Add(s);
                }
                if (shared > 0) Main.WarnOnce("super-shared", "Realistic Steam and Fuel Use: " + shared + " modern engine size(s) are also the size of an engine that isn't modern, so those keep the plain pull.");
                _marked = keep.Count == 0 ? NoEntries : keep.ToArray();
            }
            catch (Exception e) { _marked = NoEntries; Main.WarnOnce("fail-super-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so no engine is modern: " + PathClean.CleanText(e.Message)); }
            if (DebugLog.On) DebugLog.Event(Main.Id, "super-sizes", "sizes", _marked.Length, "shared", shared);
        }

        // the game's driver diameter of a wheelset list (inches; 50 when there is none, as the rating has it)
        private static float Driver(List<WheelsetDefinition> w, int i) => w != null && w.Count > i ? w[i].Diameter * 39.37008f : 50f;

        // One marked definition's entry: its size as the struct carries it, and its table from the definition's rated pull (two cylinders, the published pull where it has one, as the rating's
        // struct has it) at full pressure and the design boiler of the shipped row at the default grate limit.
        private static Entry Make(string id, SteamLocomotiveDefinition sd, EngineSpec row)
        {
            float drv = Driver(sd.Wheelsets, sd.MainDriverIndex);
            float? pub = sd.PublishedTractiveEffort > 0 ? (float?)sd.PublishedTractiveEffort : null;
            double te0 = new TrainMath.SteamEngineCharacteristics(2, sd.PistonDiameterInches, sd.PistonStrokeInches, drv, sd.TotalHeatingSurface, pub).StartingTractiveEffort(sd.MaximumBoilerPressure);
            if (row.Modern != true)
            {
                // an Express mark: the tested engine's curve, capped by the engine's own boiler (its row's steam figure where it has one); piston valves
                double own = ExpressPower.Design(row, sd.PistonDiameterInches, sd.PistonStrokeInches, sd.MaximumBoilerPressure, drv, sd.TotalHeatingSurface, out double _, out double hs);
                float[] fe = ExpressPower.Table(te0, sd.PistonStrokeInches, drv, sd.MaximumBoilerPressure, row.Sh ?? true, own, hs, sd.TotalHeatingSurface, out double askE);
                return new Entry { Bore = sd.PistonDiameterInches, Stroke = sd.PistonStrokeInches, Driver = drv, Hs = sd.TotalHeatingSurface, Poppet = false, Express = true, F = fe, Id = id, RatedPull = te0, Steam = own, Ask = askE };
            }
            double steam = SuperPower.Design(row, sd.PistonDiameterInches, sd.PistonStrokeInches, sd.MaximumBoilerPressure, drv, sd.TotalHeatingSurface, out double _, out string _);
            float[] f = SuperPower.Table(te0, sd.PistonStrokeInches, drv, sd.MaximumBoilerPressure, row.Sh ?? true, row.Valves == 2, steam, out double ask);
            return new Entry { Bore = sd.PistonDiameterInches, Stroke = sd.PistonStrokeInches, Driver = drv, Hs = sd.TotalHeatingSurface, Poppet = row.Valves == 2, F = f, Id = id, RatedPull = te0, Steam = steam, Ask = ask };
        }

        internal static void Reset() { _marked = NoEntries; _failures = 0; }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-super-power", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the modern engines' pull is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // The debug line for one engine (once, when its record is made), a marked size only: the game's falloff and the marked one at 30, 50 and 70 mph (lb, full pressure, the rated pull of the
        // table), the design boiler and what the cylinders ask at their peak, and their ratio.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Describe(string id, float bore, float stroke, float driver, float hs, int set)
        {
            Entry en = Find(bore, stroke, driver, hs);
            if (en == null) return;
            bool live = Live;
            double g30 = SuperPower.GameFalloff(en.RatedPull, en.Hs, 30.0), g50 = SuperPower.GameFalloff(en.RatedPull, en.Hs, 50.0), g70 = SuperPower.GameFalloff(en.RatedPull, en.Hs, 70.0);
            bool curve = PistonHook.Live;
            Func<double, double> marked = mph =>
            {
                float ps = Piston.Speed(stroke, driver, (float)mph);
                double own = SuperPower.GameFalloff(en.RatedPull, en.Hs, mph) * (curve ? Piston.Factor(ps, en.Poppet) : Piston.GameFactor(ps));
                return live ? Math.Max(own, en.RatedPull * SuperPower.At(en.F, (float)mph)) : own;
            };
            if (DebugLog.On) Dbg.ModernPull(id, set, live, en.RatedPull, en.Hs, g30, marked(30.0), g50, marked(50.0), g70, marked(70.0), en.Steam, en.Ask, en.Express);
        }
    }
}
