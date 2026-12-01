// HouseToolbar.cs (Revision 3)
// One "ashenmare" button on the top-right toolbar for every ashenmare mod that carries this file, instead of one icon per mod.
// A click opens the game's own popup menu with a row per mod (its own icon, A to Z). One mod alone keeps its own icon.
//
// USE
//   1. Copy this file into your mod. Change only the namespace line. Ship assets/ashenmare-house.rgba beside your dll
//      (the house icon, raw 128x128 RGBA32, rows bottom-up) and your own icon in the same format. Gate both in package.sh (size and drawn).
//      The house button is built by whichever copy's patch runs first, from the first registered mod's folder that has a good file.
//   2. OnModLoad, inside a try:  HouseToolbar.Init(modDirectory, text => log.Warning(text));
//      then  HouseToolbar.Register("my-mod-id", "My Mod", "One short sentence.", () => MyIconSprite(), () => ToggleMyWindow());
//      The icon is a Func<object> returning a UnityEngine.Sprite (called only when a button is made), the action runs on a click.
//      Both are lambdas, so no game type is named in your lifecycle method.
//   3. Apply the patch with your others, each on its own:  harmony.CreateClassProcessor(typeof(HouseToolbarPatch)).Patch();
//   4. OnModUnload, in its own try:  HouseToolbar.Unregister("my-mod-id");
//   5. The shared switch (default ON), a row in your settings and a mirror in your settings.json, the debug log's way:
//      HouseToolbar.OnChanged(id, on => { ...copy it into your settings...; }); a saved row that differs from HouseToolbar.On
//      calls HouseToolbar.Set(value). Off = every mod keeps its own icon.
//
// WHAT IT DOES. Every copy's patch runs on TopRightArea.OnEnable (every time the bar is shown) and reconciles the bar with the
// registry: two or more registered mods (and the switch ON, and nothing failed) -> one button "ashenmare-house-menu" and no
// per-mod buttons; otherwise one button per mod, "ashenmare-tb-<id>". Reconciling twice changes nothing. Registering or
// unregistering later reconciles at once. Whatever copy runs first builds the bar's side of it; the rest find it there.
// FAIL OPEN. A mod whose action throws, an icon that can't be made, a menu that can't open: that mod (or, for the shared path,
// everyone) goes back to its own icon, and one line is logged. The failure forgets itself when the bar is built again.
// The switch is kept as a file, ashenmare-toolbar.split, in Documents/Railroader/Logs (the debug log's folder): present means OFF.
//
// RULES
//   - Every copy stays identical except the namespace. If you change the file, bump Revision and keep THE SHARED CONTRACT.
//   - HouseToolbar names no game type and can't be the reason a mod fails to load; HouseToolbarPatch names game types and is
//     only reached through Harmony, inside the patch's own try.
//   - Main thread only.
//
// THE SHARED CONTRACT (frozen: every copy of this file, of any revision, keeps it exactly)
//   - AppDomain.CurrentDomain.GetData("ashenmare.toolbar.v1") is a Dictionary<string, object> with ordinal keys. The first copy
//     that needs it creates it, holding lock (AppDomain.CurrentDomain), and fills every key below before it stores it.
//   - "lock" object. "entries" List<object[]>: one per registered mod, [0] id string, [1] title string, [2] tooltip string,
//     [3] icon Func<object> (a Sprite or null), [4] action Action. A later revision may append elements. "on" bool[1]: the shared
//     switch (true = one menu). "fail" bool[1]: the shared path failed on this bar (everyone keeps own icons). "failed"
//     HashSet<string>: ids whose action threw on this bar. "logged" HashSet<string>: lines already written. "listeners"
//     Dictionary<string, Action<bool>> by mod id, called when the switch changes. "bar" object[1]: null or the bar's side, a
//     Dictionary<string, object>: "id" int (the bar's identity), "alive" Func<bool>, "names" Func<List<string>> (the names of our
//     buttons now on the bar), "make" Action<string, string, string, Func<object>, Action> (name, title, tooltip, icon, click),
//     "kill" Action<string> (name), "menu" Action<List<object[]>> (rows: [0] title, [1] icon Func<object>, [2] Action; shown
//     under the house button), "houseIcon" Func<object>. "dir" string (optional): the folder for the switch file, set by a test.
//   - Revision 2 adds two keys, created on first use by whichever copy needs them (a Revision 1 slot lacks them): "dirs" List<string>: every
//     registrant's mod folder, so the house icon is looked for in each in turn, not only in the folder of the mod whose patch runs first;
//     "strikes" Dictionary<string, int>: consecutive failed clicks by mod id.
//   - Revision 3 changes nothing in the slot or the switch: the off-switch file is written to a temp file beside it and moved into place (WriteFlag),
//     never straight onto the live name, so a crash in the middle of the write cannot leave a half-written switch (every kept file is written that
//     way). Revision 1, 2 and 3 copies may share one slot.
//   - Plain BCL types only cross between copies (a copy's own types are different types in every assembly).
//   - Readers ignore keys they don't know and treat a missing or mistyped key as absent, so a later revision can add keys.
//   - The button names, "ashenmare-house-menu" and "ashenmare-tb-<id>", and the switch file are as above.

using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UI;
using UI.Tooltips;
using UnityEngine;
using UnityEngine.UI;

namespace RealisticFuelUse
{
    internal static class HouseToolbar
    {
        internal const int Revision = 3;
        internal const int IconBytes = 128 * 128 * 4, StrikeLimit = 3;
        internal const string HouseName = "ashenmare-house-menu", OwnPrefix = "ashenmare-tb-";
        private const string SlotKey = "ashenmare.toolbar.v1", FlagName = "ashenmare-toolbar.split";

        private static Dictionary<string, object> _slot;
        private static Action<string> _log;
        internal static string ModDirectory;

        // The shared switch: true = one ashenmare menu (the default).
        internal static bool On
        {
            get { try { return _slot == null || ((bool[])_slot["on"])[0]; } catch (Exception) { return true; } }
        }

        // ---- connect ----

        internal static void Init(string modDirectory, Action<string> log)
        {
            ModDirectory = modDirectory;
            _log = log;
            try
            {
                Dictionary<string, object> slot = Slot(out bool created);
                if (!Valid(slot)) throw new InvalidOperationException("slot");
                _slot = slot;
                if (created)
                {
                    string dir = DirOf(slot);
                    if (dir != null && File.Exists(Path.Combine(dir, FlagName))) ((bool[])slot["on"])[0] = false;
                }
                lock (slot["lock"])
                {
                    var dirs = Dirs(slot);
                    if (modDirectory != null && !dirs.Contains(modDirectory)) dirs.Add(modDirectory);
                }
            }
            catch (Exception)
            {
                // fail open from the start: a slot this copy can't use means a private one, so this mod still gets its own icon
                // (it just can't group with the others)
                _slot = NewSlot();
                Note("slot", "ashenmare toolbar: the shared registry couldn't be used; this mod keeps its own icon");
            }
        }

        private static bool Valid(Dictionary<string, object> s)
        {
            return s.TryGetValue("lock", out object a) && a != null && s.TryGetValue("entries", out object b) && b is List<object[]>
                && s.TryGetValue("on", out object c) && c is bool[] && s.TryGetValue("fail", out object d) && d is bool[]
                && s.TryGetValue("failed", out object e) && e is HashSet<string> && s.TryGetValue("logged", out object f) && f is HashSet<string>
                && s.TryGetValue("listeners", out object g) && g is Dictionary<string, Action<bool>> && s.TryGetValue("bar", out object h) && h is object[];
        }

        // Revision 2's keys, made when first needed (the slot may be a Revision 1 copy's). Hold the slot's lock.
        private static List<string> Dirs(Dictionary<string, object> slot)
        {
            if (!(slot.TryGetValue("dirs", out object o) && o is List<string> l)) { l = new List<string>(); slot["dirs"] = l; }
            return l;
        }

        private static Dictionary<string, int> Strikes(Dictionary<string, object> slot)
        {
            if (!(slot.TryGetValue("strikes", out object o) && o is Dictionary<string, int> d)) { d = new Dictionary<string, int>(StringComparer.Ordinal); slot["strikes"] = d; }
            return d;
        }

        // The house icon's file: this copy's own folder first, then every other registrant's, the first whose ashenmare-house.rgba
        // is there and the right size. So the icon doesn't depend on which mod's patch happens to run first. Null when none is good.
        internal static string HouseIconPath()
        {
            try
            {
                var tried = new List<string>();
                if (ModDirectory != null) tried.Add(ModDirectory);
                if (_slot != null) lock (_slot["lock"]) foreach (string d in Dirs(_slot)) if (!tried.Contains(d)) tried.Add(d);
                for (int i = 0; i < tried.Count; i++)
                {
                    string path = Path.Combine(tried[i], "ashenmare-house.rgba");
                    if (File.Exists(path) && new FileInfo(path).Length == IconBytes) return path;
                }
            }
            catch (Exception) { }
            return null;
        }

        internal static void Register(string id, string title, string tooltip, Func<object> icon, Action onClick)
        {
            try
            {
                if (_slot == null || id == null || onClick == null) return;
                lock (_slot["lock"])
                {
                    var entries = (List<object[]>)_slot["entries"];
                    for (int i = entries.Count - 1; i >= 0; i--) if ((string)entries[i][0] == id) entries.RemoveAt(i);
                    entries.Add(new object[] { id, title ?? id, tooltip ?? "", icon, onClick });
                    ((HashSet<string>)_slot["failed"]).Remove(id);
                }
                Reconcile();
            }
            catch (Exception) { Note("register", "ashenmare toolbar: couldn't register a mod; it keeps its own icon where it can"); }
        }

        // A mod leaving: its row, its listener and its button go (the assembly stays loaded, so nothing else of its own does).
        internal static void Unregister(string id)
        {
            try
            {
                if (_slot == null) return;
                lock (_slot["lock"])
                {
                    var entries = (List<object[]>)_slot["entries"];
                    for (int i = entries.Count - 1; i >= 0; i--) if ((string)entries[i][0] == id) entries.RemoveAt(i);
                    ((HashSet<string>)_slot["failed"]).Remove(id);
                    ((Dictionary<string, Action<bool>>)_slot["listeners"]).Remove(id);
                }
                Reconcile();
            }
            catch (Exception) { }
        }

        internal static void OnChanged(string id, Action<bool> listener)
        {
            try { if (_slot != null) lock (_slot["lock"]) ((Dictionary<string, Action<bool>>)_slot["listeners"])[id] = listener; }
            catch (Exception) { }
        }

        // Turn the switch on or off for every mod, now. Off writes the switch file, on removes it.
        internal static void Set(bool on)
        {
            try
            {
                if (_slot == null) return;
                var cell = (bool[])_slot["on"];
                Action<bool>[] call;
                lock (_slot["lock"])
                {
                    if (cell[0] == on) return;
                    cell[0] = on;
                    var ls = (Dictionary<string, Action<bool>>)_slot["listeners"];
                    call = new Action<bool>[ls.Count]; ls.Values.CopyTo(call, 0);
                }
                string dir = DirOf(_slot);
                if (dir != null)
                {
                    try
                    {
                        string flag = Path.Combine(dir, FlagName);
                        if (!on) { Directory.CreateDirectory(dir); if (!File.Exists(flag)) WriteFlag(flag, "split\n"); }
                        else if (File.Exists(flag)) File.Delete(flag);
                    }
                    catch (Exception) { }
                }
                for (int i = 0; i < call.Length; i++) { try { call[i](on); } catch (Exception) { } }
                Reconcile();
            }
            catch (Exception) { }
        }

        // The patch reports the bar it just saw: a bar not seen before gets a fresh side and forgets old failures.
        internal static void BarSeen(int barId, Func<Dictionary<string, object>> makeSide)
        {
            if (_slot == null) return;
            var holder = (object[])_slot["bar"];
            var cur = holder[0] as Dictionary<string, object>;
            bool same = false;
            try { same = cur != null && cur["id"] is int i && i == barId && ((Func<bool>)cur["alive"])(); } catch (Exception) { }
            if (!same)
            {
                Dictionary<string, object> side = makeSide();
                side["id"] = barId;
                lock (_slot["lock"])
                {
                    holder[0] = side;
                    ((HashSet<string>)_slot["failed"]).Clear();
                    Strikes(_slot).Clear();
                    ((bool[])_slot["fail"])[0] = false;
                }
            }
            Reconcile();
        }

        // The shared path failed: everyone keeps their own icon on this bar. One line.
        internal static void Fail(string why)
        {
            try
            {
                if (_slot == null) return;
                ((bool[])_slot["fail"])[0] = true;
                Note("fail:" + why, "ashenmare toolbar: " + why + "; each mod keeps its own icon");
                try { Reconcile(); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        // ---- the decision (pure) ----

        // Which buttons the registry wants: one house button when two or more mods are in play, else a button each.
        internal static void Plan(List<object[]> entries, HashSet<string> failed, bool on, bool failAll, out bool group, List<string> own)
        {
            int live = 0;
            for (int i = 0; i < entries.Count; i++) if (!failed.Contains((string)entries[i][0])) live++;
            group = on && !failAll && live >= 2;
            for (int i = 0; i < entries.Count; i++)
            {
                string id = (string)entries[i][0];
                if (!group || failed.Contains(id)) own.Add(id);
            }
        }

        // Makes the bar match the plan. Safe to run any number of times.
        internal static void Reconcile()
        {
            if (_slot == null) return;
            for (int pass = 0; pass < 2; pass++)
            {
                var bar = ((object[])_slot["bar"])[0] as Dictionary<string, object>;
                if (bar == null || !((Func<bool>)bar["alive"])()) return;
                List<object[]> entries; HashSet<string> failed; bool on, failAll;
                lock (_slot["lock"])
                {
                    entries = new List<object[]>((List<object[]>)_slot["entries"]);
                    failed = new HashSet<string>((HashSet<string>)_slot["failed"], StringComparer.Ordinal);
                    on = ((bool[])_slot["on"])[0]; failAll = ((bool[])_slot["fail"])[0];
                }
                var own = new List<string>();
                Plan(entries, failed, on, failAll, out bool group, own);
                var want = new List<string>();
                if (group) want.Add(HouseName);
                for (int i = 0; i < own.Count; i++) want.Add(OwnPrefix + own[i]);
                List<string> have = ((Func<List<string>>)bar["names"])();
                var kill = (Action<string>)bar["kill"];
                for (int i = 0; i < have.Count; i++) if (!want.Contains(have[i])) kill(have[i]);
                var make = (Action<string, string, string, Func<object>, Action>)bar["make"];
                bool retry = false;
                for (int i = 0; i < want.Count; i++)
                {
                    string name = want[i];
                    if (have.Contains(name)) continue;
                    if (name == HouseName)
                    {
                        try { make(HouseName, "ashenmare", "The ashenmare mods.", (Func<object>)bar["houseIcon"], OnHouseClick); }
                        catch (Exception)
                        {
                            lock (_slot["lock"]) ((bool[])_slot["fail"])[0] = true;
                            Note("house", "ashenmare toolbar: the menu button couldn't be made; each mod keeps its own icon");
                            retry = true;
                        }
                        continue;
                    }
                    string id = name.Substring(OwnPrefix.Length);
                    object[] e = Find(entries, id);
                    if (e == null) continue;
                    try
                    {
                        string captured = id;
                        make(name, (string)e[1], (string)e[2], (Func<object>)e[3], () => Run(captured));
                    }
                    catch (Exception) { Note("own:" + id, "ashenmare toolbar: the button for \"" + id + "\" couldn't be made (its window still opens from its command or key)"); }
                }
                if (!retry) return;
            }
        }

        private static object[] Find(List<object[]> entries, string id)
        {
            for (int i = 0; i < entries.Count; i++) if ((string)entries[i][0] == id) return entries[i];
            return null;
        }

        // ---- clicks ----

        private static void OnHouseClick()
        {
            try
            {
                var bar = ((object[])_slot["bar"])[0] as Dictionary<string, object>;
                if (bar == null || !((Func<bool>)bar["alive"])()) return;   // the bar this button was on is gone
                List<object[]> entries; HashSet<string> failed;
                lock (_slot["lock"])
                {
                    entries = new List<object[]>((List<object[]>)_slot["entries"]);
                    failed = new HashSet<string>((HashSet<string>)_slot["failed"], StringComparer.Ordinal);
                }
                var rows = new List<object[]>();
                for (int i = 0; i < entries.Count; i++)
                {
                    string id = (string)entries[i][0];
                    if (failed.Contains(id)) continue;
                    string captured = id;
                    rows.Add(new object[] { entries[i][1], entries[i][3], (Action)(() => Run(captured)) });
                }
                rows.Sort((a, b) => { int c = string.Compare((string)a[0], (string)b[0], StringComparison.OrdinalIgnoreCase); return c != 0 ? c : string.CompareOrdinal((string)a[0], (string)b[0]); });
                ((Action<List<object[]>>)bar["menu"])(rows);
            }
            catch (Exception) { Fail("the menu didn't open"); }
        }

        // A click on a mod's row or its own button: its action, and only its action, is at fault if it throws.
        private static void Run(string id)
        {
            object[] e = null;
            try { lock (_slot["lock"]) e = Find((List<object[]>)_slot["entries"], id); } catch (Exception) { }
            if (e == null) return;
            try
            {
                ((Action)e[4])();
                lock (_slot["lock"]) Strikes(_slot).Remove(id);   // consecutive failures only
            }
            catch (Exception)
            {
                try
                {
                    int n;
                    lock (_slot["lock"]) { var st = Strikes(_slot); st.TryGetValue(id, out n); st[id] = ++n; }
                    if (n < StrikeLimit) return;   // one transient throw must not split the bar
                    lock (_slot["lock"]) ((HashSet<string>)_slot["failed"]).Add(id);
                    Note("run:" + id, "ashenmare toolbar: \"" + id + "\" threw " + StrikeLimit + " clicks in a row; it keeps its own icon");
                    Reconcile();
                }
                catch (Exception) { }
            }
        }

        private static void Note(string key, string text)
        {
            try
            {
                bool first;
                lock (_slot["lock"]) first = ((HashSet<string>)_slot["logged"]).Add(key);
                if (first) _log?.Invoke(text);
            }
            catch (Exception) { }
        }

        // ---- the slot and the folder ----

        private static Dictionary<string, object> Slot(out bool created)
        {
            AppDomain d = AppDomain.CurrentDomain;
            created = false;
            if (d.GetData(SlotKey) is Dictionary<string, object> held) return held;
            lock (d)
            {
                if (d.GetData(SlotKey) is Dictionary<string, object> again) return again;
                held = NewSlot();
                d.SetData(SlotKey, held);
                created = true;
                return held;
            }
        }

        private static Dictionary<string, object> NewSlot()
        {
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "lock", new object() }, { "entries", new List<object[]>() }, { "on", new bool[] { true } }, { "fail", new bool[1] },
                { "failed", new HashSet<string>(StringComparer.Ordinal) }, { "logged", new HashSet<string>(StringComparer.Ordinal) },
                { "listeners", new Dictionary<string, Action<bool>>(StringComparer.Ordinal) }, { "bar", new object[1] },
                { "dirs", new List<string>() }, { "strikes", new Dictionary<string, int>(StringComparer.Ordinal) },
            };
        }

        // Revision 3: a kept file is never written straight onto its live name. The text goes to a temp file beside the target, which is then moved into place (replaced, if
        // another copy made the target meanwhile); the temp is removed whatever happens. A failure leaves no target, as a failed write did before, and the caller ignores it.
        private static void WriteFlag(string target, string text)
        {
            string temp = target + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            }
        }

        private static string DirOf(Dictionary<string, object> slot)
        {
            if (slot.TryGetValue("dir", out object o) && o is string s && s.Length > 0) return s;
            return LogsFolder();
        }

        // Mirrors Game.UserPaths.RailroaderDirectory: -homedir <absolute path> else Documents/Railroader; then Logs.
        internal static string LogsFolder()
        {
            string root = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], "-homedir", StringComparison.OrdinalIgnoreCase)) { root = i + 1 < args.Length && Path.IsPathRooted(args[i + 1]) ? args[i + 1] : null; break; }
            if (root == null)
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(docs)) return null;
                root = Path.Combine(docs, "Railroader");
            }
            return Path.Combine(root, "Logs");
        }
    }

    // The game's side: reached only through Harmony. Names game and Unity types.
    [HarmonyPatch(typeof(TopRightArea), "OnEnable")]
    internal static class HouseToolbarPatch
    {
        private static Sprite _houseIcon;
        private const int IconSize = 128;

        private static void Postfix(TopRightArea __instance, Button ___timetableButton)
        {
            try
            {
                if (___timetableButton == null) return;
                Button template = ___timetableButton;
                HouseToolbar.BarSeen(template.GetInstanceID(), () => Side(template));
            }
            catch (Exception) { HouseToolbar.Fail("the toolbar couldn't be reached"); }
        }

        // The bar's side of the contract: our buttons are clones of the timetable button, children of its parent.
        private static Dictionary<string, object> Side(Button template)
        {
            Transform parent = template.transform.parent;
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["alive"] = (Func<bool>)(() => template != null && parent != null);
            d["names"] = (Func<List<string>>)(() =>
            {
                var l = new List<string>();
                for (int i = 0; i < parent.childCount; i++)
                {
                    string n = parent.GetChild(i).name;
                    if (n == HouseToolbar.HouseName || n.StartsWith(HouseToolbar.OwnPrefix, StringComparison.Ordinal)) l.Add(n);
                }
                return l;
            });
            d["make"] = (Action<string, string, string, Func<object>, Action>)((name, title, tip, icon, click) => Make(template, parent, name, title, tip, icon, click));
            d["kill"] = (Action<string>)(name =>
            {
                Transform t = parent.Find(name);
                if (t == null) return;
                t.name = "ashenmare-gone";   // Destroy is deferred: a Find in this frame must not see it again
                t.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(t.gameObject);
            });
            d["menu"] = (Action<List<object[]>>)(rows => ShowMenu(parent, rows));
            d["houseIcon"] = (Func<object>)LoadHouseIcon;
            return d;
        }

        // The timetable button is a neighbor of the right shape; clone it, drop the prefab's click wiring, give it our icon and
        // tooltip. The icon is fetched first, so a missing one makes no half button.
        private static void Make(Button template, Transform parent, string name, string title, string tip, Func<object> icon, Action click)
        {
            var sprite = icon() as Sprite;
            if (sprite == null) throw new InvalidOperationException("no icon");
            GameObject clone = UnityEngine.Object.Instantiate(template.gameObject, parent);
            clone.name = name;
            int at = template.transform.GetSiblingIndex();
            for (int i = 0; i < parent.childCount; i++)
            {
                string n = parent.GetChild(i).name;
                if (parent.GetChild(i).gameObject != clone && (n == HouseToolbar.HouseName || n.StartsWith(HouseToolbar.OwnPrefix, StringComparison.Ordinal)) && i > at) at = i;
            }
            clone.transform.SetSiblingIndex(at + 1);
            clone.SetActive(true);   // the timetable button hides when that feature is off; ours never should
            var button = clone.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => click());
            foreach (var tp in clone.GetComponentsInChildren<UITooltipProvider>(true)) tp.TooltipInfo = new TooltipInfo(title, tip);
            Image target = IconImage(clone);
            if (target != null) { target.sprite = sprite; target.preserveAspect = true; }
        }

        // The icon is the deepest Image that carries a sprite; the root Image (if any) is the button's own background.
        private static Image IconImage(GameObject root)
        {
            Image first = null;
            foreach (var i in root.GetComponentsInChildren<Image>(true))
            {
                if (i.sprite == null) continue;
                if (i.gameObject != root) return i;
                if (first == null) first = i;
            }
            return first;
        }

        // The game's own popup (the one its context menu list shows), anchored under our button.
        private static void ShowMenu(Transform parent, List<object[]> rows)
        {
            var items = new List<MenuItem>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                Sprite s = rows[i][1] is Func<object> f ? f() as Sprite : null;
                items.Add(MenuItem.Action((string)rows[i][0], (Action)rows[i][2], null, false, DropdownMenu.CheckState.None, s));
            }
            var anchor = parent.Find(HouseToolbar.HouseName) as RectTransform;
            if (anchor == null || PopupMenu.PresentUnder(anchor, items, "ashenmare") == null) throw new InvalidOperationException("no menu");
        }

        // ashenmare-house.rgba from the first registered mod's folder that has a good one (HouseToolbar.HouseIconPath): raw 128x128
        // RGBA32, rows bottom-up, so no PNG decoder is needed.
        private static object LoadHouseIcon()
        {
            if (_houseIcon != null) return _houseIcon;
            string path = HouseToolbar.HouseIconPath();
            if (path == null) return null;
            byte[] pixels = File.ReadAllBytes(path);
            if (pixels.Length != IconSize * IconSize * 4) return null;
            var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            tex.LoadRawTextureData(pixels);
            tex.Apply(false, true);
            _houseIcon = Sprite.Create(tex, new Rect(0, 0, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f);
            return _houseIcon;
        }
    }
}
