using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;

namespace RealisticFuelUse
{
    // The engine data a player may give in this mod's own folder (an optional override file in OUR folder; never
    // anything in another pack's files): engines.json, one entry per engine definition id, any of grateSqFt,
    // heatingSurfaceSqFt, boilerWaterLb, boilerSteelLb, heatLossBtuPerHourF, superheated and compound (true or false) and firing ("hand" or "stoker"), fuel (an oil load id for an oil-fired engine) and fuelEfficiency (0.5 to 2), and for a fireless engine fireless (true), tankPsi, tankCuFt tankFill (0 to 1), and for any steam engine airPump and dynamo (true or false, default true; false draws no steam for the air pump or the dynamo, for an engine on charged air tanks and a battery). The fields of the pull, valves ("piston" or "poppet"), modern, feedwaterHeater and steamLbPerHour, are read only to say in the log that a file's are not used: every machine works the pull itself, so they come from this mod's own table (EngineSpec.PullFrom). Read at every world load (a latch per world:
    // statics survive a mod-set change); a value that isn't a positive finite number (0 allowed for the loss and the steel)
    // is ignored with one log line. Game-free: Newtonsoft and the BCL only.
    internal static class EngineData
    {
        internal const string FileName = "engines.json";
        internal static string Dir;
        // The engine data by layer, each by engine id: this mod's own file for third-party engines (built into the dll), the packs' files, the player's files (_over keeps its old name: the gate injects rows there). For and Shipped put them over the table row.
        private static Dictionary<string, EngineSpec> _shipped = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
        private static Dictionary<string, EngineSpec> _pack = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
        private static Dictionary<string, EngineSpec> _over = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
        private static bool _packOn = true;

        // This mod's own file for third-party engines first (built into the dll, so every machine has the same: ThirdPartyName), then the packs' realistic-fuel-use.json (a pack author may ship one), then engines.json, then every *.json in the engines folder in
        // ordinal file-name order. A later file overrides an earlier one field by field for the same engine id, with one log line naming both files; a file that can't be read
        // is skipped with one line and the others still load. Only this mod's own folder and the packs' own files are read. The fields of the pull (modern, valves, feedwaterHeater, steamLbPerHour) count from this
        // mod's file and the packs' files only (a pack's `power` is the author's rule for the engine), never the player's: every machine in a game works the pull, so the packs' files are read for it
        // whatever the setting "Engine data from mod packs" says on this machine (the setting keeps the packs' other figures off the live boiler), and a pack is the same pack on every machine.
        internal const string FolderName = "engines";
        private static readonly string[] FieldNames = { "grateSqFt", "heatingSurfaceSqFt", "boilerWaterLb", "boilerSteelLb", "heatLossBtuPerHourF", "superheated", "compound", "firing", "cylinders", "fuelOnDrivers", "fuel", "fuelEfficiency", "fireless", "tankPsi", "tankCuFt", "tankFill", "valves", "modern", "feedwaterHeater", "steamLbPerHour", "airPump", "dynamo" };
        // The fields that change an engine's pull (EngineSpec.PullFrom): a file's value is read, logged once as not used, and the shipped table's kept
        private static readonly int[] PullFields = { 16, 17, 18, 19 };
        internal const string PackFile = "realistic-fuel-use.json";
        internal const string ThirdPartyName = "engines-thirdparty.json";
        // tools/gamecheck replaces this mod's own file's text; null in the mod (the dll's own resource is read)
        internal static Func<string> ThirdPartySeam = null;
        private static string SafeFull(string p) { try { return Path.GetFullPath(p).TrimEnd('/', '\\'); } catch (Exception) { return p ?? ""; } }
        private static Dictionary<string, string> _files = new Dictionary<string, string>(StringComparer.Ordinal);

        private static bool Has(EngineSpec s, int f) =>
            f == 0 ? s.Grate > 0 : f == 1 ? s.Hs > 0 : f == 2 ? s.Water > 0 : f == 3 ? s.Steel >= 0 : f == 4 ? s.Ua >= 0 : f == 5 ? s.Sh.HasValue : f == 6 ? s.Cp.HasValue : f == 7 ? s.Firing != 0 : f == 8 ? s.Cyl != null : f == 9 ? s.Share >= 0 : f == 10 ? s.Fuel != null : f == 11 ? s.Eff > 0 : f == 12 ? s.Fireless.HasValue : f == 13 ? s.TankPsi > 0 : f == 14 ? s.TankCuFt > 0 : f == 15 ? s.TankFill > 0 : f == 16 ? s.Valves != 0 : f == 17 ? s.Modern.HasValue : f == 18 ? s.Fwh.HasValue : f == 19 ? s.SteamLbH > 0 : f == 20 ? s.AirPump.HasValue : s.Dynamo.HasValue;

        private static void Copy(EngineSpec from, ref EngineSpec to, int f)
        {
            if (f == 0) to.Grate = from.Grate; else if (f == 1) to.Hs = from.Hs; else if (f == 2) to.Water = from.Water;
            else if (f == 3) to.Steel = from.Steel; else if (f == 4) to.Ua = from.Ua; else if (f == 5) to.Sh = from.Sh; else if (f == 6) to.Cp = from.Cp; else if (f == 7) to.Firing = from.Firing; else if (f == 8) to.Cyl = from.Cyl; else if (f == 9) to.Share = from.Share; else if (f == 10) to.Fuel = from.Fuel; else if (f == 11) to.Eff = from.Eff;
            else if (f == 12) to.Fireless = from.Fireless; else if (f == 13) to.TankPsi = from.TankPsi; else if (f == 14) to.TankCuFt = from.TankCuFt; else if (f == 15) to.TankFill = from.TankFill; else if (f == 16) to.Valves = from.Valves;
            else if (f == 17) to.Modern = from.Modern; else if (f == 18) to.Fwh = from.Fwh; else if (f == 19) to.SteamLbH = from.SteamLbH; else if (f == 20) to.AirPump = from.AirPump; else to.Dynamo = from.Dynamo;
        }

        // The merge order, lowest first: packs by identifier, the engines folder's files by file name, both ordinal (so it does not
        // depend on the file system's listing order; tools/gamecheck calls these on a reversed list).
        internal static void OrderPacks(List<KeyValuePair<string, string>> packs) => packs.Sort((x, y) => string.CompareOrdinal(x.Key, y.Key));
        internal static void OrderFiles(string[] files) => Array.Sort(files, (x, y) => string.CompareOrdinal(Path.GetFileName(x), Path.GetFileName(y)));

        // tools/gamecheck replaces the folder listing to hand Load the files in reverse name order; null in the mod.
        internal static Func<string, string[]> ListJson = null;

        // The file names (not paths) the engine's data came from, in the order read, or null for none.
        internal static string FilesOf(string id) => id != null && _files.TryGetValue(id, out string f) ? f : null;

        // This mod's own file for third-party engines: the dll's resource (the file engines-thirdparty.json at the repo's root), or the gate's seam. Null when it can't be read.
        internal static string ThirdPartyText()
        {
            if (ThirdPartySeam != null) return ThirdPartySeam();
            using (Stream st = typeof(EngineData).Assembly.GetManifestResourceStream(ThirdPartyName))
            {
                if (st == null) return null;
                using (var r = new StreamReader(st, System.Text.Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        // one source file: its label (a pack's identifier, or a file name), its path (null for this mod's own, built in), and its layer (0 this mod's own, 1 a pack's, 2 the player's)
        private struct Source { internal string Name, Path; internal int Layer; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Load()
        {
            _shipped = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            _pack = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            _over = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            _files = new Dictionary<string, string>(StringComparer.Ordinal);
            string dir = Dir;
            _packOn = Main.Settings == null || Main.Settings.packEngineData;
            // the sources, lowest first: this mod's own file (built in), the packs' realistic-fuel-use.json (the game's own list of enabled packs, ordinal by identifier, our
            // own folder skipped; read whatever the setting says, for the pull), then engines.json, then the player's engines folder
            var sources = new List<Source>();
            sources.Add(new Source { Name = ThirdPartyName, Path = null, Layer = 0 });
            if (!Reflect.PacksOk) Main.Log?.Warning("Realistic Steam and Fuel Use: the game's pack list isn't as expected, so engine data from mod packs is not read.");
            else try
            {
                var packs = Packs.Folders();
                OrderPacks(packs);
                string own = string.IsNullOrEmpty(dir) ? null : SafeFull(dir);
                foreach (KeyValuePair<string, string> pk in packs)
                {
                    string f = Path.Combine(pk.Value, PackFile);
                    if (own != null && string.Equals(SafeFull(pk.Value), own, StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(f)) sources.Add(new Source { Name = pk.Key, Path = f, Layer = 1 });
                }
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't list the mod packs' engine data: " + PathClean.CleanText(e.Message)); }
            if (!string.IsNullOrEmpty(dir))
            {
                string single = Path.Combine(dir, FileName);
                if (File.Exists(single)) sources.Add(new Source { Name = FileName, Path = single, Layer = 2 });
                string folder = Path.Combine(dir, FolderName);
                try
                {
                    if (Directory.Exists(folder))
                    {
                        string[] more = ListJson != null ? ListJson(folder) : Directory.GetFiles(folder, "*.json");
                        OrderFiles(more);
                        foreach (string m in more) sources.Add(new Source { Name = Path.GetFileName(m), Path = m, Layer = 2 });
                    }
                }
                catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't list the " + FolderName + " folder: " + PathClean.CleanText(e.Message)); }
            }
            var cumulative = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);   // per engine id, the live files merged in the order read (for the override lines)
            var from = new Dictionary<string, string[]>(StringComparer.Ordinal);   // per engine id, the file each field last came from
            var order = new Dictionary<string, List<string>>(StringComparer.Ordinal);   // per engine id, the files that gave it anything, in the order read
            var playerFrom = new Dictionary<string, string[]>(StringComparer.Ordinal);   // per engine id, the player's file each field of the pull last came from
            var playerIds = new List<string>();
            foreach (Source srcFile in sources)
            {
                string name = srcFile.Name, path = srcFile.Path;
                JObject root;
                try
                {
                    string text = path == null ? ThirdPartyText() : File.ReadAllText(path);
                    if (text == null) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't read " + PathClean.CleanText(name) + ", skipped"); continue; }
                    root = JObject.Parse(text);
                }
                catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't read " + PathClean.CleanText(name) + ", skipped: " + PathClean.CleanText(e.Message)); continue; }
                var read = Parse(root, out int skipped);
                bool live = srcFile.Layer != 1 || _packOn;   // a pack's file with the setting off is kept for the pull and left out of the live data
                if (srcFile.Layer != 0) Main.Log?.Info("Realistic Steam and Fuel Use: " + PathClean.CleanText(name) + ": " + read.Count + " engine(s)" + (skipped > 0 ? ", " + skipped + " value(s) ignored (not usable)" : "") + (live ? "" : " (the setting leaves it out of the engines' own data; its pull marks count)"));
                Dictionary<string, EngineSpec> layer = srcFile.Layer == 0 ? _shipped : srcFile.Layer == 1 ? _pack : _over;
                foreach (KeyValuePair<string, EngineSpec> kv in read)
                {
                    layer[kv.Key] = layer.TryGetValue(kv.Key, out EngineSpec have0) ? EngineSpec.Merge(have0, kv.Value) : kv.Value;
                    if (srcFile.Layer == 2)
                    {
                        if (!playerFrom.TryGetValue(kv.Key, out string[] pf)) { pf = new string[FieldNames.Length]; playerFrom[kv.Key] = pf; playerIds.Add(kv.Key); }
                        foreach (int f in PullFields) if (Has(kv.Value, f)) pf[f] = name;
                    }
                    if (!live) continue;
                    EngineSpec cur = cumulative.TryGetValue(kv.Key, out EngineSpec have) ? have : EngineSpec.None;
                    string[] src;
                    if (!from.TryGetValue(kv.Key, out src)) { src = new string[FieldNames.Length]; from[kv.Key] = src; }
                    var over = new Dictionary<string, List<string>>(StringComparer.Ordinal);   // earlier file -> the fields this file overrides
                    for (int f = 0; f < FieldNames.Length; f++)
                    {
                        if (!Has(kv.Value, f)) continue;
                        if (src[f] != null && Has(cur, f))
                        {
                            if (!over.TryGetValue(src[f], out List<string> l)) { l = new List<string>(); over[src[f]] = l; }
                            l.Add(FieldNames[f]);
                        }
                        Copy(kv.Value, ref cur, f);
                        src[f] = name;
                    }
                    foreach (KeyValuePair<string, List<string>> o in over)
                        Main.Log?.Info("Realistic Steam and Fuel Use: engine " + PathClean.CleanText(kv.Key) + ": " + PathClean.CleanText(name) + " overrides " + PathClean.CleanText(o.Key) + " (" + string.Join(", ", o.Value.ToArray()) + ")");
                    cumulative[kv.Key] = cur;
                    if (!order.TryGetValue(kv.Key, out List<string> names)) { names = new List<string>(); order[kv.Key] = names; }
                    if (!names.Contains(name)) names.Add(name);
                    _files[kv.Key] = string.Join(", ", names.ToArray());
                }
            }
            // a player's file that sets a field of the pull: one line per engine and field, naming the file it came from last (For keeps the table's, this mod's own file's and the packs')
            foreach (string id in playerIds)
                foreach (int f in PullFields)
                    if (Has(_over[id], f))
                        Main.Log?.Warning("Realistic Steam and Fuel Use: engine " + PathClean.CleanText(id) + ": " + FieldNames[f] + " in " + PathClean.CleanText(playerFrom[id][f] ?? "a file")
                                          + " is not used (an engine's pull comes from this mod's own table and the packs' files, so every machine in a game works the same pull)");
        }

        internal static Dictionary<string, EngineSpec> Parse(JObject root, out int skipped)
        {
            skipped = 0;
            var map = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, JToken> kv in root)
            {
                if (!(kv.Value is JObject o) || string.IsNullOrEmpty(kv.Key)) { skipped++; continue; }
                EngineSpec s = EngineSpec.None;
                s.Grate = Val(o, "grateSqFt", false, ref skipped);
                s.Hs = Val(o, "heatingSurfaceSqFt", false, ref skipped);
                s.Water = Val(o, "boilerWaterLb", false, ref skipped);
                s.Steel = Val(o, "boilerSteelLb", true, ref skipped);
                s.Ua = Val(o, "heatLossBtuPerHourF", true, ref skipped);
                JToken sh = o["superheated"];
                if (sh != null && sh.Type != JTokenType.Null) { if (sh.Type == JTokenType.Boolean) s.Sh = sh.Value<bool>(); else skipped++; }
                JToken cp = o["compound"];
                if (cp != null && cp.Type != JTokenType.Null) { if (cp.Type == JTokenType.Boolean) s.Cp = cp.Value<bool>(); else skipped++; }
                JToken fr = o["firing"];
                if (fr != null && fr.Type != JTokenType.Null)
                {
                    string w = fr.Type == JTokenType.String ? ((string)fr).Trim() : null;
                    if (string.Equals(w, "hand", StringComparison.OrdinalIgnoreCase)) s.Firing = 1;
                    else if (string.Equals(w, "stoker", StringComparison.OrdinalIgnoreCase)) s.Firing = 2;
                    else skipped++;
                }
                JToken cy = o["cylinders"];
                if (cy != null && cy.Type != JTokenType.Null)
                {
                    int[] list = Cylinders(cy);
                    if (list != null) s.Cyl = list; else skipped++;
                }
                JToken fd = o["fuelOnDrivers"];
                if (fd != null && fd.Type != JTokenType.Null)
                {
                    if (fd.Type == JTokenType.Float || fd.Type == JTokenType.Integer)
                    {
                        double v = fd.Value<double>();
                        if (!double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 && v <= 1) s.Share = v; else skipped++;
                    }
                    else skipped++;
                }
                JToken fu = o["fuel"];
                if (fu != null && fu.Type != JTokenType.Null)
                {
                    string id = fu.Type == JTokenType.String ? ((string)fu).Trim() : null;
                    if (id != null && Oil.Known(id)) s.Fuel = id; else skipped++;
                }
                JToken fe = o["fuelEfficiency"];
                if (fe != null && fe.Type != JTokenType.Null)
                {
                    double v = fe.Type == JTokenType.Float || fe.Type == JTokenType.Integer ? fe.Value<double>() : double.NaN;
                    if (!double.IsNaN(v) && !double.IsInfinity(v) && v >= Oil.EffMin && v <= Oil.EffMax) s.Eff = v; else skipped++;
                }
                // Fireless: "fireless" true or false, and the tank's own numbers (positive, finite; the fill 0 to 1, over 0)
                JToken fl = o["fireless"];
                if (fl != null && fl.Type != JTokenType.Null) { if (fl.Type == JTokenType.Boolean) s.Fireless = fl.Value<bool>(); else skipped++; }
                s.TankPsi = Val(o, "tankPsi", false, ref skipped);
                s.TankCuFt = Val(o, "tankCuFt", false, ref skipped);
                s.TankFill = Val(o, "tankFill", false, ref skipped);
                if (s.TankFill > 1.0) { s.TankFill = double.NaN; skipped++; }
                // Valves: "poppet" or "piston" (a later file's word wins field by field, so a pack's poppet can be put back); anything else is not usable
                JToken vv = o["valves"];
                if (vv != null && vv.Type != JTokenType.Null)
                {
                    string vw = vv.Type == JTokenType.String ? ((string)vv).Trim() : null;
                    if (string.Equals(vw, "piston", StringComparison.OrdinalIgnoreCase)) s.Valves = 1;
                    else if (string.Equals(vw, "poppet", StringComparison.OrdinalIgnoreCase)) s.Valves = 2;
                    else skipped++;
                }
                // modern, feedwaterHeater (true or false) and steamLbPerHour (a positive number): this mod's own file and the packs' files set the pull's marks; a player's file that sets one is told it is not used (Load)
                JToken md = o["modern"];
                if (md != null && md.Type != JTokenType.Null) { if (md.Type == JTokenType.Boolean) s.Modern = md.Value<bool>(); else skipped++; }
                // power: "modern" or "1916", the rule the engine's pull follows (a pack's or this mod's own file only, like modern: it sets the same mark; it wins over a `modern` beside it)
                JToken pw = o["power"];
                if (pw != null && pw.Type != JTokenType.Null)
                {
                    string pws = pw.Type == JTokenType.String ? ((string)pw).Trim() : null;
                    if (string.Equals(pws, "modern", StringComparison.OrdinalIgnoreCase)) s.Modern = true;
                    else if (string.Equals(pws, "1916", StringComparison.OrdinalIgnoreCase)) s.Modern = false;
                    else skipped++;
                }
                JToken fw = o["feedwaterHeater"];
                if (fw != null && fw.Type != JTokenType.Null) { if (fw.Type == JTokenType.Boolean) s.Fwh = fw.Value<bool>(); else skipped++; }
                s.SteamLbH = Val(o, "steamLbPerHour", false, ref skipped);
                // airPump, dynamo (true or false; not given is true, today's draw): false stops that auxiliary's steam, for an engine that ran on charged air tanks and a battery (Burn.PumpDraws, Burn.DynamoOn)
                JToken ap = o["airPump"];
                if (ap != null && ap.Type != JTokenType.Null) { if (ap.Type == JTokenType.Boolean) s.AirPump = ap.Value<bool>(); else skipped++; }
                JToken dy = o["dynamo"];
                if (dy != null && dy.Type != JTokenType.Null) { if (dy.Type == JTokenType.Boolean) s.Dynamo = dy.Value<bool>(); else skipped++; }
                if (s.Any) map[kv.Key] = s;
            }
            return map;
        }

        // "cylinders": a whole number for every engine set, or a list of whole numbers, one per set (a compound's high and low pressure sets), each 1 to Burn.CylMax; anything else is not usable (null).
        private static int[] Cylinders(JToken t)
        {
            if (t.Type == JTokenType.Integer) { long v = t.Value<long>(); return Burn.CylOk((int)Math.Max(0, Math.Min(99, v))) ? new[] { (int)v } : null; }
            if (!(t is JArray a) || a.Count == 0 || a.Count > 16) return null;
            var list = new int[a.Count];
            for (int i = 0; i < list.Length; i++)
            {
                if (a[i].Type != JTokenType.Integer) return null;
                long v = a[i].Value<long>();
                if (v < 1 || v > Burn.CylMax) return null;
                list[i] = (int)v;
            }
            return list;
        }

        private static double Val(JObject o, string key, bool zeroOk, ref int skipped)
        {
            JToken t = o[key];
            if (t == null || t.Type == JTokenType.Null) return double.NaN;
            if (t.Type != JTokenType.Float && t.Type != JTokenType.Integer) { skipped++; return double.NaN; }
            double v = t.Value<double>();
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0 || (v == 0 && !zeroOk)) { skipped++; return double.NaN; }
            return v;
        }

        // The data for one engine and where it came from: the player's files over the packs' (the setting) over this mod's own file over the table over nothing. The fields of the pull are the design row's alone
        // (Shipped: the table, this mod's file and the packs' files, never the player's).
        internal static EngineSpec For(string id, out string source)
        {
            source = "estimate";
            EngineSpec s = EngineSpec.None;
            if (id == null) return s;
            EngineSpec tableOwn = EngineSpec.None, tableStock = EngineSpec.None, overStock = EngineSpec.None, overOwn;
            bool table = false, over = false;
            if (EngineTable.Shipped.TryGetValue(id, out EngineSpec t) || EngineTable.Mods.TryGetValue(id, out t)) { tableOwn = t; table = true; }
            if (_shipped.ContainsKey(id)) table = true;   // this mod's own file is as good as a table row
            // an oil twin ("ashenmare/<name>-oil") is its stock engine's boiler: the stock row is the base, the twin's own row (the POC's) and the data over it
            string stock = OilTwin.BaseOf(id);
            if (stock != null && (EngineTable.Shipped.TryGetValue(stock, out EngineSpec b) || EngineTable.Mods.TryGetValue(stock, out b)))
            {
                tableStock = b; table = true;
                overStock = Layers(stock, _packOn, true, out bool os); over |= os;
            }
            overOwn = Layers(id, _packOn, true, out bool oo); over |= oo;
            s = EngineSpec.Compose(tableStock, tableOwn, overStock, overOwn);
            if (table) source = "table";
            if (over) source = "override";
            return EngineSpec.Run(s, Shipped(id));
        }

        // One id's data layers (this mod's file, the packs' when `packOn`, the player's when `playerOn`); `any` says a pack's or the player's layer gave the id something
        private static EngineSpec Layers(string id, bool packOn, bool playerOn, out bool any)
        {
            // a layer with nothing for the id is None (a default struct would read as a zero steel and loss)
            EngineSpec sh = _shipped.TryGetValue(id, out EngineSpec a) ? a : EngineSpec.None, pk = _pack.TryGetValue(id, out EngineSpec b) ? b : EngineSpec.None, pl = _over.TryGetValue(id, out EngineSpec c) ? c : EngineSpec.None;
            any = (packOn && _pack.ContainsKey(id)) || (playerOn && _over.ContainsKey(id));
            return EngineSpec.Over(sh, pk, pl, packOn, playerOn);
        }

        // The design row for one engine: the table, this mod's own file and the packs' files, no player's file, the packs' files in whatever the setting says. The pull and the modern boiler's design are
        // made from it, so every machine with the same packs makes the same pull (an oil twin's stock row under the twin's own, as For).
        internal static EngineSpec Shipped(string id)
        {
            EngineSpec s = EngineSpec.None;
            if (id == null) return s;
            EngineSpec tableOwn = EngineSpec.None, tableStock = EngineSpec.None, overStock = EngineSpec.None;
            if (EngineTable.Shipped.TryGetValue(id, out EngineSpec t) || EngineTable.Mods.TryGetValue(id, out t)) tableOwn = t;
            string stock = OilTwin.BaseOf(id);
            if (stock != null && (EngineTable.Shipped.TryGetValue(stock, out EngineSpec b) || EngineTable.Mods.TryGetValue(stock, out b)))
            {
                tableStock = b;
                overStock = Layers(stock, true, false, out bool _);
            }
            return EngineSpec.Compose(tableStock, tableOwn, overStock, Layers(id, true, false, out bool _));
        }
    }
}
