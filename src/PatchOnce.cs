using System;
using System.Collections.Generic;
using HarmonyLib;

namespace RealisticFuelUse
{
    // The patch-once rule. The game reloads every mod's pack when a mod is ticked or unticked in game (OnModUnload, then OnModLoad again on the SAME assembly: statics
    // survive), and a Harmony unpatch and re-patch of a detoured method left a stub that jumps to address 0. So nothing here is ever unpatched:
    // each Harmony id is patched once per game process, and a load or unload only turns the work on or off.
    //   Switch.Live  the master gate (Main.cs): OnModUnload sets it false first and OnModLoad sets it true after the patches are in; every patch body starts with a test of it (or of a
    //                gate built on it), so an unticked mod's patches are inert (the game's own answers) until the game restarts. tools/livegate.py holds that.
    //   PatchOnce    the per-id latch (game-free; the Resolve calls never touch it): Begin says whether to patch now, Done latches it, Failed leaves the group off.
    internal static class PatchOnce
    {
        private static readonly Dictionary<string, string> In = new Dictionary<string, string>();    // group key -> Harmony id, for the groups that went on whole
        private static readonly Dictionary<string, string> Bad = new Dictionary<string, string>();   // group key -> Harmony id, for the groups that threw part way
        internal const string Restart = "the hooks of an earlier load are still on, so restart the game";

        // True: patch now (then call Done, or Failed on a throw). False: don't. `why` is null when the group is already in (patched earlier this process: the caller carries on), else the
        // reason the group stays off (a half set from a failed load, or hooks this process's latch doesn't know of). Belt and braces: with no group of the id known yet, hooks of the id
        // that are already on mean the latch was lost, and the group is left off.
        internal static bool Begin(string key, out string why, string id = null)
        {
            why = null;
            if (In.ContainsKey(key)) return false;
            if (Bad.ContainsKey(key)) { why = Restart; return false; }
            id = id ?? key;
            bool known = In.ContainsValue(id) || Bad.ContainsValue(id), any = false;
            if (!known) { try { any = Harmony.HasAnyPatches(id); } catch (Exception) { } }
            if (any) { Bad[key] = id; why = Restart; return false; }
            return true;
        }

        internal static void Done(string key, string id = null) { In[key] = id ?? key; }
        internal static void Failed(string key, string id = null) { Bad[key] = id ?? key; }
        internal static bool IsIn(string key) => In.ContainsKey(key);
    }
}
