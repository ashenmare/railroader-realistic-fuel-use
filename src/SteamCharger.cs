using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Game.Builtins;
using RollingStock;

namespace RealisticFuelUse
{
    // The steam charging point (for fireless engines). A fireless engine's fuel slot is the load ashenmare/hp-steam; the game's refuelling spouts are prefab
    // builtins whose load is baked into the prefab, and a pack cannot add a prefab, so this mod turns the water columns of its own map patch (Scripts/Data.rl, the
    // map objects named in Ids: Sylva's since 0.6.0, Whittier's, Bryson's and Gov Island's since 1.9.4, Andrews' since 1.9.9) into steam spouts when the game configures them: a postfix on
    // CarLoaderBuiltin.Configure sets the instance's load, its rate, its hover filter and its title. Every other spout is untouched. The supply is the industry the map
    // object names (a steam plant of this mod's own, also in Data.rl, never a part of another mod's works), so a charge draws steam that was made from coal.
    // CarLoaderBuiltin.Configure(in BuiltinContext) is public, returns bool, and is the only place the instance's loader gets its supply and hover filter.
    // It reads _loader.loadId three times (the load's existence check, the error line, the hover filter), calls
    // _loader.SetSourceIndustryId once and _hoverable.SetFilterLoadId once. The loader's loadId is a public string field, its
    // outputRate a public float (units a second, the loop waits one second a pass and adds outputRate each pass) and its private sourceIndustryId is
    // empty after the game stood the structure down (MakeVisiblyEmpty calls SetSourceIndustryId(null)). The hover filter is
    // IndustryContentHoverable.SetFilterLoadId(string) and its title the private string tooltipTitle, read by TooltipInfo, empty means the object's name.
    // Nothing else reads loader.loadId (CarLoadTargetLoader.cs reads it per call, `load`), so a change after Configure is seen by the loop. The map object's id is the
    // private string _mapObjectId, set. The IL fingerprint above is read from the game's own dll when the patch goes on (Fingerprint): if the counts differ the
    // game's Configure changed shape, nothing is patched, one line is logged and the water column stays a water column. Breaks if wrong: a steam charge point that
    // gives water (a fireless engine can't take it, so it never loads) or no spout change at all.
    // a steam plant on the coal stretch of another mod's works, or of the base game's Snowbird mill (Scripts/Data.rl): each unloader works only on cars waybilled to it, orders and room are counted by destination.
    // a map object follows its anchor's track group (the Andrews column): hidden while the group is disabled; the plant follows the area's unlock.
    // the water column prefab's post stands 3 m from the object's origin along its own -Z (the prefab's transforms), the side each site's anchor angle is chosen by.
    internal static class SteamCharger
    {
        internal const string MapObjectId = "rfu-steam-charge";   // the first map object in Scripts/Data.rl and Data/Map.json (Sylva): ours only
        // every charging point's map object id (Scripts/Data.rl's sites), matched whole and case for case: Sylva, Whittier, Bryson (the engine service or the power plant, one id), Gov Island, Andrews
        internal static readonly string[] Ids = { MapObjectId, MapObjectId + "-whittier", MapObjectId + "-bryson", MapObjectId + "-gov-island", MapObjectId + "-andrews" };
        internal const string Title = "Steam Charge";
        // The rate is Fireless.ChargeRate(Main.Settings.steamChargeMinutes) lb a second (the loop adds it once a second): 10 at the default 15 minutes, so a full 8,997 lb charge
        // takes 15 minutes at normal time. The setting is read when the map object is configured (a world load), the host's.
        // the counts the game's Configure has in game version 0.6.3
        internal const int LoadIdReads = 3, SetFilterCalls = 1, SetSourceCalls = 1;

        // One charging point this mod made: its map object id, its loader (PlantSteam asks where it is; Unity's null once the game destroys it with its world) and the industry it
        // draws from, as the map names it. A point configured again (a new world) takes its old entry's place, so the list never grows past Ids.
        internal sealed class Point { internal string Id; internal CarLoadTargetLoader Loader; internal string SupplyId; }
        internal static readonly List<Point> Points = new List<Point>(5);
        internal static bool On;            // the postfix is on
        internal static int Applied;        // spouts turned into steam spouts since the mod loaded
        private static bool _off;           // a throw stood the apply down; reset at world load
        private static FieldInfo _idF, _loaderF, _hoverF;
        private static FieldInfo _loadIdF, _rateF, _sourceF, _titleF;
        private static MethodInfo _filterM;
        // the gate's seam: tools/gamecheck asks the load library without the game's static state (null in the mod)
        internal static Func<string, bool> LoadKnown = null;

        internal static void ResetWorld() { _off = false; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false;
            string why = Resolve(out MethodInfo configure);
            if (why != null) { Main.WarnOnce("charger-off", "Realistic Steam and Fuel Use: the steam charging point is off (" + why + "); the rest of the mod works"); return; }
            harmony.Patch(configure, postfix: new HarmonyMethod(typeof(SteamCharger).GetMethod(nameof(AfterConfigure), BindingFlags.Static | BindingFlags.NonPublic)));
            On = true;
        }

        // Finds every member and checks the shape of Configure; null when all is as expected, else what is not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve(out MethodInfo configure)
        {
            configure = null;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
            Type b = typeof(CarLoaderBuiltin), l = typeof(CarLoadTargetLoader), h = typeof(IndustryContentHoverable);
            MethodInfo[] cs = b.GetMethods(inst);
            int n = 0;
            foreach (MethodInfo m in cs) if (m.Name == "Configure") { configure = m; n++; }
            if (n != 1 || configure.ReturnType != typeof(bool) || configure.GetParameters().Length != 1 || configure.GetParameters()[0].ParameterType != typeof(BuiltinContext).MakeByRefType())
                return "CarLoaderBuiltin.Configure isn't as expected";
            _idF = b.GetField("_mapObjectId", inst); _loaderF = b.GetField("_loader", inst); _hoverF = b.GetField("_hoverable", inst);
            if (_idF == null || _idF.FieldType != typeof(string) || _loaderF == null || _loaderF.FieldType != l || _hoverF == null || _hoverF.FieldType != h) return "CarLoaderBuiltin's fields aren't as expected";
            _loadIdF = l.GetField("loadId", inst); _rateF = l.GetField("outputRate", inst); _sourceF = l.GetField("sourceIndustryId", inst);
            if (_loadIdF == null || _loadIdF.FieldType != typeof(string) || !_loadIdF.IsPublic || _rateF == null || _rateF.FieldType != typeof(float) || !_rateF.IsPublic
                || _sourceF == null || _sourceF.FieldType != typeof(string)) return "CarLoadTargetLoader's fields aren't as expected";
            _titleF = h.GetField("tooltipTitle", inst); _filterM = h.GetMethod("SetFilterLoadId", inst, null, new[] { typeof(string) }, null);
            if (_titleF == null || _titleF.FieldType != typeof(string) || _filterM == null || _filterM.ReturnType != typeof(void)) return "IndustryContentHoverable isn't as expected";
            MethodInfo setSource = l.GetMethod("SetSourceIndustryId", inst, null, new[] { typeof(string) }, null);
            if (setSource == null) return "CarLoadTargetLoader.SetSourceIndustryId is missing";
            if (!Reflect.Patchable(configure)) return "CarLoaderBuiltin.Configure is too small to patch safely";
            string fp = Fingerprint(configure, _loadIdF, _filterM, setSource);
            return fp;
        }

        // The IL of Configure read from the game's dll: how many times it reads loader.loadId and calls the two setters. Null when they are the counts the game's Configure is known to have.
        internal static string Fingerprint(MethodBase configure, FieldInfo loadId, MethodInfo setFilter, MethodInfo setSource)
        {
            MethodBody body = configure.GetMethodBody();
            if (body == null) return "CarLoaderBuiltin.Configure has no body";
            int reads = 0, filters = 0, sources = 0;
            try
            {
                foreach (KeyValuePair<OpCode, int> ins in Walk(body.GetILAsByteArray()))
                {
                    OpCode op = ins.Key;
                    if (op.OperandType != OperandType.InlineField && op.OperandType != OperandType.InlineMethod) continue;
                    MemberInfo mi = configure.Module.ResolveMember(ins.Value, configure.DeclaringType.GetGenericArguments(), null);
                    if (op == OpCodes.Ldfld && mi is FieldInfo f && f.MetadataToken == loadId.MetadataToken && f.Module == loadId.Module) reads++;
                    else if ((op == OpCodes.Call || op == OpCodes.Callvirt) && mi is MethodInfo m)
                    {
                        if (m.MetadataToken == setFilter.MetadataToken && m.Module == setFilter.Module) filters++;
                        else if (m.MetadataToken == setSource.MetadataToken && m.Module == setSource.Module) sources++;
                    }
                }
            }
            catch (Exception e) { return "CarLoaderBuiltin.Configure's code couldn't be read (" + PathClean.CleanText(e.Message) + ")"; }
            if (reads != LoadIdReads || filters != SetFilterCalls || sources != SetSourceCalls)
                return "CarLoaderBuiltin.Configure has changed (" + reads + " reads of the load id, " + filters + " hover filters, " + sources + " supplies)";
            return null;
        }

        private static readonly OpCode[] One = new OpCode[256], Two = new OpCode[256];
        private static bool _tables;
        private static void Tables()
        {
            if (_tables) return;
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.FieldType == typeof(OpCode))
                {
                    var op = (OpCode)f.GetValue(null);
                    ushort v = (ushort)op.Value;
                    if (op.Size == 1) One[v & 0xFF] = op; else Two[v & 0xFF] = op;
                }
            _tables = true;
        }

        // Every instruction of an IL body: its opcode and its 4-byte operand when it has a token (0 otherwise).
        internal static IEnumerable<KeyValuePair<OpCode, int>> Walk(byte[] il)
        {
            Tables();
            int i = 0;
            while (i < il.Length)
            {
                OpCode op;
                if (il[i] == 0xFE) { op = Two[il[i + 1]]; i += 2; } else { op = One[il[i]]; i += 1; }
                if (op.Size == 0) throw new InvalidOperationException("unknown opcode");
                int token = 0, size;
                switch (op.OperandType)
                {
                    case OperandType.InlineNone: size = 0; break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: size = 1; break;
                    case OperandType.InlineVar: size = 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: size = 8; break;
                    case OperandType.InlineSwitch: size = 4 + 4 * BitConverter.ToInt32(il, i); break;
                    default: size = 4; break;   // the branch target, field, int, method, signature, string, token, type and short real
                }
                if (op.OperandType == OperandType.InlineField || op.OperandType == OperandType.InlineMethod) token = BitConverter.ToInt32(il, i);
                i += size;
                yield return new KeyValuePair<OpCode, int>(op, token);
            }
        }

        // The postfix: runs after every CarLoaderBuiltin.Configure. A spout that is not ours costs one string comparison.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AfterConfigure(CarLoaderBuiltin __instance, bool __result)
        {
            if (!Switch.Loaded || !__result || _off) return;   // Loaded, not Live: the charging point stands through a stand-down (the map and the load are the pack's), and does nothing once the mod is unloaded
            try { Apply(__instance); }
            catch (Exception e)
            {
                _off = true;
                Main.WarnOnce("fail-charger", "Realistic Steam and Fuel Use: the steam charging point failed and is off until the next load (logged once): " + PathClean.CleanText(e.ToString(), 2000));
            }
        }

        // The map object is ours (its id is one of Ids), the game kept its supply (the loader still names its industry), and the load is known: then it is a steam spout.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Apply(CarLoaderBuiltin b)
        {
            string id = (string)_idF.GetValue(b);
            if (!IsOurs(id)) return false;
            var loader = (CarLoadTargetLoader)_loaderF.GetValue(b);
            var hover = (IndustryContentHoverable)_hoverF.GetValue(b);
            // The hover is optional. The water column prefab has NO IndustryContentHoverable (the object tree the Spout Swing mod logs from the real 0.6.3 prefab: Loader holds CarLoadTargetLoader and
            // CarLoaderSequencer, nothing holds a hoverable), and the game's own Configure null-checks it. Only the loader is required (Configure returns false without one).
            if (loader == null) { Main.WarnOnce("charger-parts", "Realistic Steam and Fuel Use: the steam charging point's prefab has no loader, so it stays a water column"); return false; }
            // the game stood the structure down (no supply, a bad supply, no such industry is checked later): leave it as it left it
            if (string.IsNullOrEmpty((string)_sourceF.GetValue(loader))) { Main.WarnOnce("charger-supply", "Realistic Steam and Fuel Use: the steam charging point has no supply, so it stays as the game left it"); return false; }
            bool known = LoadKnown != null ? LoadKnown(Fireless.LoadId) : LoadExists(Fireless.LoadId);
            if (!known) { Main.WarnOnce("charger-load", "Realistic Steam and Fuel Use: the load " + Fireless.LoadId + " isn't defined, so the steam charging point stays a water column"); return false; }
            Keep(id, loader, (string)_sourceF.GetValue(loader));
            _loadIdF.SetValue(loader, Fireless.LoadId);
            float rate = Fireless.ChargeRate(Main.Settings.steamChargeMinutes);
            _rateF.SetValue(loader, rate);
            if (hover != null) { _filterM.Invoke(hover, new object[] { Fireless.LoadId }); _titleF.SetValue(hover, Title); }
            Applied++;
            if (DebugLog.On) DebugLog.Event(Main.Id, "charger", "map", id, "load", Fireless.LoadId, "rate", rate, "hover", hover != null);
            return true;
        }

        internal static bool IsOurs(string id)
        {
            if (id == null) return false;
            for (int i = 0; i < Ids.Length; i++) if (string.Equals(id, Ids[i], StringComparison.Ordinal)) return true;
            return false;
        }

        // the point of an id put in the list, in its old entry's place when it has one
        private static void Keep(string id, CarLoadTargetLoader loader, string supply)
        {
            for (int i = 0; i < Points.Count; i++)
                if (string.Equals(Points[i].Id, id, StringComparison.Ordinal)) { Points[i].Loader = loader; Points[i].SupplyId = supply; return; }
            Points.Add(new Point { Id = id, Loader = loader, SupplyId = supply });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool LoadExists(string loadId) => Model.Ops.Definition.CarLoadLibrary.TryGetLoad(loadId, out Model.Ops.Definition.Load _);
    }
}
