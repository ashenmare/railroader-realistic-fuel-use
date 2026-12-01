using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using Model.AI;

namespace RealisticFuelUse
{
    // The Auto Engineer and an engine auto start-stop shut down (0.5.4). The planner's loop checks the fuel on every pass:
    // with HasFuel false it says "No fuel" and writes the order's speed to 0. The mod holds an auto-stopped
    // diesel's HasFuel false (the exhaust, the audio and the compressor read it too), so a stop under live orders would wipe them and a
    // Conductor or Waypoint Queue wait would lose its speed. One transpiler on the loop's MoveNext sends that one read through
    // PlannerHasFuel: the game's own answer, or true for a diesel this mod auto-stopped whose tank is not empty. A really empty tank, a stop
    // by hand and every steam engine keep the game's behaviour. The shape is checked when the patch goes on: exactly one read of
    // BaseLocomotive.HasFuel in that method, or nothing is patched and the game's own check stands (one log line).
    internal static class PlannerFuel
    {
        internal static bool On;

        internal static MethodInfo LoopMoveNext()
        {
            MethodInfo found = null; int n = 0;
            foreach (Type t in typeof(AutoEngineerPlanner).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                if (t.Name.StartsWith("<Loop>d__", StringComparison.Ordinal))
                {
                    found = t.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    n++;
                }
            return n == 1 ? found : null;
        }

        internal static void Patch(Harmony harmony)
        {
            On = false;
            MethodInfo mn = LoopMoveNext();
            if (mn == null) { Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's fuel check for stopped diesels (its loop isn't as expected); the rest of the mod works"); return; }
            try
            {
                harmony.Patch(mn, transpiler: new HarmonyMethod(typeof(PlannerFuel).GetMethod(nameof(Shape), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: the Auto Engineer keeps the game's fuel check for stopped diesels (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
        }

        // exactly one read of BaseLocomotive.HasFuel; it goes through PlannerHasFuel (same stack shape: the locomotive in, a bool out)
        private static IEnumerable<CodeInstruction> Shape(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            MethodInfo want = typeof(BaseLocomotive).GetProperty("HasFuel").GetGetMethod();
            int at = -1, count = 0;
            for (int i = 0; i < list.Count; i++)
                if ((list[i].opcode == OpCodes.Callvirt || list[i].opcode == OpCodes.Call) && list[i].operand is MethodInfo m
                    && m.MetadataToken == want.MetadataToken && m.Module == want.Module) { at = i; count++; }
            if (count != 1) throw new InvalidOperationException("the planner's loop reads HasFuel " + count + " times, not once");
            list[at].opcode = OpCodes.Call;
            list[at].operand = typeof(PlannerFuel).GetMethod(nameof(PlannerHasFuel), BindingFlags.Static | BindingFlags.NonPublic);
            return list;
        }

        // Once a pass (about every two seconds) per planner running on the host.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool PlannerHasFuel(BaseLocomotive loco)
        {
            bool game = loco.HasFuel;
            if (game || !Switch.Live) return game;
            try { return Diesel.AutoStopped(loco); }
            catch (Exception e) { Hooks.Failed("the planner's fuel check", e); return game; }
        }

        // Test hook for the gate: the answer for a locomotive.
        internal static bool Answer(BaseLocomotive loco) => PlannerHasFuel(loco);
    }
}
