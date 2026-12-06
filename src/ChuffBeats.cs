using System;
using System.Reflection;
using HarmonyLib;
using Model;

namespace RealisticFuelUse
{
    // Exhaust beats of a three-cylinder engine. The game's chuff plays four beats a turn of the driver whatever the engine has
    // (ChuffFilter.cs, four phases a cycle), from the speed it is given: road speed over the driver circumference, which Chuff.Configure takes from
    // SteamLocomotive.GetDriverDiameter (the only caller; the same speed schedules the smoke puffs).
    // A postfix on that method (and on the articulated override) gives the chuff the diameter over n/2, so an engine of n cylinders plays 2n beats
    // a turn, evenly. Nothing else reads the diameter, so wheels, rods, pull and speed stay as they are; the filters that key on speed (high and
    // low pass, ChuffFilter.cs) see the faster figure. Two cylinders, an engine the data does not name, the mod off and the mod on with Honest steam and Fire states both off (the game's own step, so its own count and weight) write nothing.
    // The count is read when the engine's model loads (the chuff is configured then), so a change to engines.json shows after a reload.
    internal static class ChuffBeats
    {
        internal static bool On;

        internal static MethodInfo BaseM() => typeof(SteamLocomotive).GetMethod("GetDriverDiameter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(string) }, null);
        internal static MethodInfo ArticulatedM() => typeof(ArticulatedSteamLocomotive).GetMethod("GetDriverDiameter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(string) }, null);

        internal static void Patch(Harmony harmony)
        {
            On = false;
            MethodInfo b = BaseM(), a = ArticulatedM();
            if (b == null || a == null || b.ReturnType != typeof(float) || a.ReturnType != typeof(float) || !Reflect.Patchable(b) || !Reflect.Patchable(a))
            { Main.Log?.Warning("Realistic Steam and Fuel Use: the exhaust keeps four beats a turn (the game's chuff isn't as expected); the rest of the mod works"); return; }
            try
            {
                MethodInfo post = typeof(ChuffBeats).GetMethod(nameof(AfterDiameter), BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(b, postfix: new HarmonyMethod(post));
                harmony.Patch(a, postfix: new HarmonyMethod(post));
                On = true;
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the exhaust keeps four beats a turn (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
        }

        // Once for each chuff built (a model load), not per frame.
        private static void AfterDiameter(SteamLocomotive __instance, string __0, ref float __result)
        {
            if (!Switch.Live) return;
            try { __result = Beats(__instance, __0, __result); }
            catch (Exception e) { Hooks.Failed("the exhaust beats", e); }
        }

        private static float Beats(SteamLocomotive loco, string set, float diameter)
        {
            if (!Switch.Live || !Cfg.Now.SteamModel) return diameter;
            EngineSpec spec = EngineData.For(loco.DefinitionInfo?.Identifier, out string _);
            if (spec.Cyl == null) return diameter;
            return Burn.ChuffDiameter(diameter, Burn.CylOf(spec.Cyl, loco.GetEngineIndex(set)));
        }

        // Test hook for the gate: the diameter the chuff would be given.
        internal static float Answer(SteamLocomotive loco, string set, float diameter) => Beats(loco, set, diameter);
    }
}
