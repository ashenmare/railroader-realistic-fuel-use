using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Ops;
using Newtonsoft.Json.Linq;

namespace RealisticFuelUse
{
    // THE STEAM CHARGING POINTS ARE OPTIONAL, PER SITE, and off for a new player. Each site (Sylva, Whittier, Bryson, Gov Island, Andrews) has one switch in Preferences > Mods, saved in settings.json under
    // SwitchKeys. The map patch (Scripts/Data.rl) reads settings.json itself at every map load and adds nothing for a site whose key is false, so a site that is off leaves the map the game's own. No settings.json: every site is off (the mod
    // writes one, every site false, before any map loads). A file that lacks a key (an older version's): that site is on, except Whittier, which is off for everyone until switched on
    // (OnWhenAbsent), and the mod adds the missing keys that way;
    // the change applies at the next world load. This file holds the names, the keys and the plant ids (game-free: tools' LogicCheck reads them), the line that names the sites that are off,
    // and one patch that says so when cars are waybilled to a plant the map no longer has.
    internal static class SteamSites
    {
        // settings.json keys, the names a player knows the places by, and the id of each site's steam plant industry (Scripts/Data.rl; Bryson's is one plant at either place)
        internal static readonly string[] SwitchKeys = { "steamSylva", "steamWhittier", "steamBryson", "steamGovIsland", "steamAndrews" };
        internal static readonly string[] Names = { "Sylva", "Whittier", "Bryson", "Gov Island", "Andrews" };
        internal static readonly string[] Plants = { "sylva-steam-plant", "whittier-steam-plant", "bryson-steam-plant", "gov-island-steam-plant", "andrews-steam-plant" };

        internal static bool IsOn(Settings s, int i)
        {
            switch (i)
            {
                case 0: return s.steamSylva;
                case 1: return s.steamWhittier;
                case 2: return s.steamBryson;
                case 3: return s.steamGovIsland;
                case 4: return s.steamAndrews;
                default: return true;
            }
        }

        internal static void Set(Settings s, int i, bool on)
        {
            switch (i)
            {
                case 0: s.steamSylva = on; break;
                case 1: s.steamWhittier = on; break;
                case 2: s.steamBryson = on; break;
                case 3: s.steamGovIsland = on; break;
                case 4: s.steamAndrews = on; break;
            }
        }

        // What a settings.json that lacks a site's key means: on, except Whittier (most players have a mod that changes the sawmill).
        internal static bool OnWhenAbsent(int i) => i != 1;

        // The map script's own rule (Scripts/Data.rl offSites), on the parsed file: a site whose key is there is off only when it (in any case) is false, "false" in any case
        // or 0, and on with any other value. No key: OnWhenAbsent.
        internal static void Read(JObject o, Settings s)
        {
            for (int i = 0; i < SwitchKeys.Length; i++)
            {
                bool there = false, off = false;
                foreach (JProperty p in o.Properties())
                    if (string.Equals(p.Name, SwitchKeys[i], StringComparison.OrdinalIgnoreCase)) { there = true; if (SaysOff(p.Value)) off = true; }
                Set(s, i, there ? !off : OnWhenAbsent(i));
            }
        }

        private static bool SaysOff(JToken v)
        {
            if (v.Type == JTokenType.Integer || v.Type == JTokenType.Float) return (double)v == 0.0;
            return (v.Type == JTokenType.Boolean || v.Type == JTokenType.String) && string.Equals(v.ToString(), "false", StringComparison.OrdinalIgnoreCase);
        }

        // The sites for a file that is there and the mod could not read as settings (text null: it could not be opened). The script still reads such a file if it is JSON.
        internal static void ReadDamaged(string text, Settings s)
        {
            JObject o = null;
            try { if (text != null) o = JObject.Parse(text); } catch (Exception) { }
            Read(o ?? new JObject(), s);
        }

        // Every site key the file lacks is added as OnWhenAbsent says (the file is from a version before the key). True when it added one.
        internal static bool AddMissing(JObject o)
        {
            bool added = false;
            for (int i = 0; i < SwitchKeys.Length; i++)
                if (!o.TryGetValue(SwitchKeys[i], StringComparison.OrdinalIgnoreCase, out _)) { o[SwitchKeys[i]] = OnWhenAbsent(i); added = true; }
            return added;
        }

        // The names of the sites switched off, "Whittier, Andrews", or null when every site is on (the load line says it only then).
        internal static string OffList(Settings s)
        {
            string list = null;
            for (int i = 0; i < Names.Length; i++)
                if (!IsOn(s, i)) list = list == null ? Names[i] : list + ", " + Names[i];
            return list;
        }

        // Whether a waybill position id ("<industry>.<component>", IndustryComponent.Identifier) names a steam plant of this mod that `present` says is not in the map. Game-free.
        internal static bool Stranded(string positionId, Func<string, bool> present)
        {
            if (string.IsNullOrEmpty(positionId)) return false;
            int dot = positionId.IndexOf('.');
            if (dot <= 0) return false;
            string industry = positionId.Substring(0, dot);
            for (int i = 0; i < Plants.Length; i++)
                if (string.Equals(industry, Plants[i], StringComparison.Ordinal)) return !present(industry);
            return false;
        }

        // How many of the (destination, origin) id pairs name a plant that is not in the map; a pair counts once. Game-free (the car walk is Watch.Scan).
        internal static int CountStranded(IEnumerable<KeyValuePair<string, string>> pairs, Func<string, bool> present)
        {
            int n = 0;
            foreach (KeyValuePair<string, string> p in pairs)
                if (Stranded(p.Key, present) || Stranded(p.Value, present)) n++;
            return n;
        }

        // The patch: before the game checks every car's waybill at a load, count the waybills that name one of our plants that the map does not have (a site switched off, or one that stood
        // down because its track was not as expected). The game then clears or reroutes each such car and says so per car in its message list; this adds one line to Player.log with the
        // count, so the reason is there. It changes nothing in the game's own check.
        // OpsController.CheckWaybills() is a public instance void with no parameters, called by PostRestoreProperties on a load; it reads each car's
        // KeyValueObject["ops.waybill"] through Waybill.FromPropertyValue, which resolves "destId" and "originId" with ResolveOpsCarPosition and throws InvalidOpsCarPositionException when no
        // industry component has that identifier; on the host a player-owned car's waybill is then cleared and a foreign car's rerouted, each with a
        // MessageLog line; a client changes nothing (isHost). A component's identifier is Industry.identifier + "." + subIdentifier;
        // OpsController.AllIndustryComponents is public and holds every industry's components. Breaks if wrong: no line (the game's own per-car messages still say it).
        internal static class Watch
        {
            internal static bool On;
            private static bool _off, _said;
            internal static int Last;   // the count of the last scan (the gate reads it)

            internal static void ResetWorld() { _off = false; _said = false; }

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static void Patch(Harmony harmony)
            {
                On = false;
                MethodInfo m = Resolve();
                if (m == null) { Main.WarnOnce("strand-off", "Realistic Steam and Fuel Use: cars waybilled to a steam plant that is not on the map are not counted (OpsController.CheckWaybills isn't as expected); the rest of the mod works"); return; }
                harmony.Patch(m, prefix: new HarmonyMethod(typeof(Watch).GetMethod(nameof(Before), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static MethodInfo Resolve()
            {
                MethodInfo found = null; int n = 0;
                foreach (MethodInfo m in typeof(OpsController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (m.Name == "CheckWaybills") { found = m; n++; }
                if (n != 1 || found.ReturnType != typeof(void) || found.GetParameters().Length != 0 || found.IsStatic) return null;
                if (typeof(OpsController).GetProperty("AllIndustryComponents", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) == null) return null;
                return Reflect.Patchable(found) ? found : null;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            private static void Before(OpsController __instance)
            {
                if (!Switch.Live || _off || _said) return;
                try
                {
                    if (!StateManager.IsHost) return;
                    int n = Scan(__instance);
                    Last = n;
                    if (n > 0)
                    {
                        _said = true;
                        Main.Log?.Warning("Realistic Steam and Fuel Use: " + n + (n == 1 ? " car is" : " cars are") + " waybilled to a steam plant that is not on the map. The game clears or reroutes each one at this load, and its message list names it.");
                        if (DebugLog.On) DebugLog.Event(Main.Id, "strand", "cars", n);
                    }
                }
                catch (Exception e)
                {
                    _off = true;
                    Main.WarnOnce("fail-strand", "Realistic Steam and Fuel Use: counting cars waybilled to a missing steam plant failed and is off until the next load (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                }
            }

            // The cars whose waybill names one of our plants the map lacks. One walk at a load; the plant ids the map has come from the loaded industries.
            [MethodImpl(MethodImplOptions.NoInlining)]
            internal static int Scan(OpsController ops)
            {
                var have = new HashSet<string>(StringComparer.Ordinal);
                IndustryComponent[] all = ops.AllIndustryComponents;
                if (all != null)
                    foreach (IndustryComponent c in all)
                    {
                        Industry ind = c?.Industry;
                        if (ind != null && ind.identifier != null) have.Add(ind.identifier);
                    }
                var pairs = new List<KeyValuePair<string, string>>();
                foreach (Car car in TrainController.Shared.Cars)
                {
                    if ((object)car.KeyValueObject == null) continue;
                    Value v = car.KeyValueObject["ops.waybill"];
                    if (v.Type != KeyValue.Runtime.ValueType.Dictionary) continue;
                    IReadOnlyDictionary<string, Value> d = v.DictionaryValue;
                    string dest = null, origin = null;
                    if (d.TryGetValue("destId", out Value a) && a.Type == KeyValue.Runtime.ValueType.String) dest = a.StringValue;
                    if (d.TryGetValue("originId", out Value b) && b.Type == KeyValue.Runtime.ValueType.String) origin = b.StringValue;
                    pairs.Add(new KeyValuePair<string, string>(dest, origin));
                }
                return CountStranded(pairs, have.Contains);
            }
        }
    }
}
