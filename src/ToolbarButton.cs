using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UI;
using UnityEngine;
using UnityEngine.UI;

namespace RealisticFuelUse
{
    // The Engine House button is the house's shared one (HouseToolbar.cs). This mod registers a row (its title, its icon, the window's
    // toggle); with another ashenmare mod beside it the two share one "ashenmare" menu button, alone it keeps its own icon. HouseToolbarPatch adds the shared button, for every mod. The shared
    // switch is a row in Preferences > Mods, kept in step with the other mods' rows. The "Engine House button" setting still shows or hides the
    // button: off is no row at all. Client side UI only. A failure here leaves the bar as the game made it, one log line, and nothing else
    // of the mod is touched.
    // ToolbarHook names only BCL and Newtonsoft types (the lifecycle calls it directly); the icon, the window toggle and the patch are in
    // ToolbarButton, reached from lambdas and NoInlining helpers.
    internal static class ToolbarHook
    {
        internal const string Id = "realistic-fuel-use";
        private static string _settingsPath;
        private static bool _registered;
        // At load, before the settings section has read the file. The shared switch wins over this mod's copy of it (a hand-edited settings.json
        // included): the copy is made to match and written now; after that it follows a flip in memory only (rewriting the file on a flip would
        // make this mod's section say "settings.json changed outside the game" for a value that is already live).
        internal static void Start(string modDirectory, string settingsPath)
        {
            _settingsPath = settingsPath;
            _registered = false;
            HouseToolbar.Init(modDirectory, text => Main.WarnOnce("toolbar:" + text, text));
            if (Main.Settings.toolbarMenu != HouseToolbar.On) { Main.Settings.toolbarMenu = HouseToolbar.On; Mirror(HouseToolbar.On); }
            HouseToolbar.OnChanged(Id, Follow);
        }

        // Whichever mod flips the switch, this mod's copy of it follows (in memory only)
        private static void Follow(bool on) { Main.Settings.toolbarMenu = on; }

        // The row is there while the window can open and the "Engine House button" setting is on. Said again with the same answer it does nothing.
        internal static void Show(bool wanted)
        {
            if (wanted == _registered) return;
            _registered = wanted;
            if (wanted)
                HouseToolbar.Register(Id, "Engine House", "Every engine's fire, fuel and water.", () => ToolbarButton.Icon(), () => ToolbarButton.Clicked());
            else { HouseToolbar.Unregister(Id); HouseToolbar.OnChanged(Id, Follow); }   // the row is gone (and its listener with it): the copy of the switch still follows it
        }

        internal static void Stop()
        {
            _registered = false;
            HouseToolbar.Unregister(Id);
        }

        // After a save in Preferences > Mods. The row is a Mirror field of the settings section (Revision 11): it always shows the live switch, and what arrives here
        // under the key is the live switch unless the player changed the row. So a value that differs from the switch was just changed here and sets it; an equal one says
        // nothing.
        internal static void Applied(JObject saved)
        {
            try
            {
                if (saved == null || !saved.TryGetValue("toolbarMenu", StringComparison.OrdinalIgnoreCase, out JToken t) || t.Type != JTokenType.Boolean) { Main.Settings.toolbarMenu = HouseToolbar.On; return; }
                bool v = (bool)t;
                if (v != HouseToolbar.On) HouseToolbar.Set(v);
                Main.Settings.toolbarMenu = HouseToolbar.On;
            }
            catch (Exception) { }
        }

        // Writes the switch into settings.json when the file's own value differs, keeping every other key. Only at load.
        private static void Mirror(bool on)
        {
            try
            {
                if (_settingsPath == null || !File.Exists(_settingsPath)) return;
                JObject o = JObject.Parse(File.ReadAllText(_settingsPath));
                if (o.TryGetValue("toolbarMenu", StringComparison.OrdinalIgnoreCase, out JToken t) && t.Type == JTokenType.Boolean && (bool)t == on) return;
                o["toolbarMenu"] = on;
                string tmp = _settingsPath + ".tmp";
                File.WriteAllText(tmp, o.ToString(Formatting.Indented));
                File.Replace(tmp, _settingsPath, null);   // the file exists (checked above): one replace, never a moment with no settings.json
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't update the toolbar row in settings.json: " + PathClean.CleanText(e.Message)); }
        }
    }

    // Game and Unity types: the shared button's patch on its own Harmony id (on and off with the mod, apart from the mod's hooks), and what the
    // registry calls on a click or when a button is made, each inside the registry's own try.
    internal static class ToolbarButton
    {
        internal const string HarmonyId = "ashenmare.realistic-fuel-use.toolbar";
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static Sprite _icon;

        // `TopRightArea.OnEnable()` (private, void) and its serialized `timetableButton` (a `Button`): the toolbar's own
        // `PopupMenu.PresentUnder` and `MenuItem.Action`: the game's popup the shared copy (HouseToolbar.cs) opens under the house button
        internal static string Patch()
        {
            Remove();
            MethodInfo onEnable = typeof(TopRightArea).GetMethod("OnEnable", Inst, null, Type.EmptyTypes, null);
            FieldInfo timetable = typeof(TopRightArea).GetField("timetableButton", Inst);
            if (onEnable == null) return "TopRightArea.OnEnable()";
            if (timetable == null || timetable.FieldType != typeof(Button)) return "TopRightArea.timetableButton";
            // 1.9.0, the patch-once rule (src/PatchOnce.cs): the shared button's patch goes on once per game process and is never taken off; it only reads the shared registry, which
            // ToolbarHook.Stop has emptied of this mod's row, so it does nothing for this mod while the mod is unloaded.
            string held;
            if (PatchOnce.Begin(HarmonyId, out held))
            {
                var harmony = new Harmony(HarmonyId);
                try { harmony.CreateClassProcessor(typeof(HouseToolbarPatch)).Patch(); PatchOnce.Done(HarmonyId); }
                catch (Exception) { PatchOnce.Failed(HarmonyId); throw; }
            }
            else if (held != null) return held;
            return null;
        }

        // The icon forgotten (an unload; also the start of a Patch). The patch stays on (src/PatchOnce.cs).
        internal static void Remove()
        {
            _icon = null;
        }

        // What the "Engine House button" setting and the window's own stand-down say: the row is there, or it is not. Alone, the row is the
        // button; beside another ashenmare mod, a row in the menu.
        internal static void Show() => ToolbarHook.Show(Main.Settings.engineHouseButton && HouseUi.Offered);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Clicked()
        {
            try { if (HouseUi.Live) HouseWindow.Toggle(); }
            catch (Exception e) { HouseUi.Failed("the Engine House button", e); }
        }

        // The icon: a 64 x 64 alpha mask kept in this file as text (drawn by tools/icon/make-icon.py), in one flat colour of the
        // game's own: the light tan of its filter field's clear button (208, 203, 190).
        // The registry puts it on the button's image, which keeps the tint the game gave it.
        private const int IconSize = 64;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static object Icon()
        {
            if (_icon != null) return _icon;
            byte[] alpha = Convert.FromBase64String(IconAlpha);
            if (alpha.Length != IconSize * IconSize) return null;
            var pixels = new Color32[alpha.Length];
            for (int i = 0; i < alpha.Length; i++) pixels[i] = new Color32(208, 203, 190, alpha[i]);
            var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _icon = Sprite.Create(tex, new Rect(0, 0, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f);
            return _icon;
        }

        // ---- icon data: begin (tools/icon/make-icon.py) ----
        private const string IconAlpha =
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgICAgIC" +
            "AgICAgICAgIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAA2xvr2+vr6+vr6+" +
            "vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr6+vr68vjAAAgAAAQAS+///////////////////////////////////////////////" +
            "//////////////////////////9FAAMAAAEAEev8+/z8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pz8/Pr8QAADAAAB" +
            "ABHt//7///79/f39/f39/f////79/////////////////////////f3////+/f39/f39/f3////9/kAAAwAAAQAS8//+////////////////////////////" +
            "/////////////////////////////////////////f9EAAMAAAADBJz//Pz/oUFEQUFBREFy//v/y0X1//7//////////////////v9oaP/7/89BQ0FBQURB" +
            "cv/+/f7PEQEBAAAABAB6//v7/3kAAAAAAAAAN//6/7UA8P/+//////////////////3/KSn/+v+6AAAAAAAAADf//fz/ugACAAAAAAQAgf/7+/+CAwcDAwMG" +
            "A0P/+v+6CPD+/f7+///////////+/v78/jY2//r/vwMFAwMDBgND//38/78BAgAAAAAEAID/+/v/gAAEAAAAAwBB//r/uQX1//////////////////////81" +
            "NP/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7/4AABAAAAAMAQf/6/7kF4u7v6+n///////////Dm8ezvMTX/+v++AAIAAAADAEH//fz/vgACAAAAAAQA" +
            "gP/7+/+AAAQAAAADAEH/+v++ABESDiLH/v7//////v3jRgkTEwNA//r/vgACAAAAAwBB//38/74AAgAAAAAEAID/+/v/gAAEAAAAAwBB//r/vgAAAA3F//3/" +
            "//z8/v/+/+kwAAEAQf/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7/4AABAAAAAMAQf/6/74ABgGr//r//v7////9//z/3xAEAEH/+v++AAIAAAADAEH/" +
            "/fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEH/+v++AABC//v//v//yb77//7/+v+AAABB//r/vgACAAAAAwBB//38/74AAgAAAAAEAID/+/v/gAAEAAAAAwBB" +
            "//r/vgAAof77/v7sSQAALMr//f3+2gYAQf/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7/4AABAAAAAMAQf/6/74ACdr//fz+XwAEBQAl9P7+/vktAEP/" +
            "+v++AAIAAAADAEH//fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEH/+v+/ABTx//3/7g4DAQAEAL3//P3/RwBE//r/vgACAAAAAwBB//38/74AAgAAAAAEAID/" +
            "+/v/gAAEAAAAAwBB//r/vwAU8P/9//IXAwMBBQDJ//z9/0UARP/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7/4AABAAAAAMAQf/6/74ABc7+/fz/hQAA" +
            "AABG/f3+/vQhAEP/+v++AAIAAAADAEH//fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEH/+v++AACN//v//v2DHBJi6/7+/P7LAwBB//r/vgACAAAAAwBB//38" +
            "/74AAgAAAAAEAID/+/v/gAAEAAAAAwBB//r/vgABKfr8/v////Xv///+//r/YAAAQf/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7/4AABAAAAAMAQf/6" +
            "/74ABgB///n+//z///z+//n/uwIFAEH/+v++AAIAAAADAEH//fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEH/+v++AAMDAZr//v///v7///3/yhMBBABB//r/" +
            "vgACAAAAAwBB//38/74AAgAAAAAEAID/+/v/gAAEAAAAAwBB//r/vgACAQEAgPj+/v////3/pxIAAgMAQf/6/74AAgAAAAMAQf/9/P++AAIAAAAABACA//v7" +
            "/4AABAAAAAMAQf/6/74AAgABAgA08v7+//3/ZQAAAgADAEH/+v++AAIAAAADAEH//fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEH/+v++AAIAAAEDCe3//v/9" +
            "/zkCBAAAAwBB//r/vgACAAAAAwBB//38/74AAgAAAAAEAID/+/v/gAAEAAAAAwBB//r/vgACAAABABPu//7//f9DAAMAAAMAQf/6/74AAgAAAAMAQf/9/P++" +
            "AAIAAAAABACA//v7/4AABAAAAAMAQf76/78DAgAAAQAR7f79/vz+QQADAAADAkP/+v69AAIAAAADAEH//fz/vgACAAAAAAQAgP/7+/+AAAQAAAADAEL/+v+6" +
            "AAEAAAEAEfL//////0IAAwAAAwA3//r/wQACAAAAAwBB//38/74AAgAAAAAEAID/+/v/gAAEAAAAAwA97/n/zz0HAAABABDf7u7u7e49AAMAAAMycv778rIA" +
            "AgAAAAMAQf/9/P++AAIAAAAABACA//v7/4EABAAAAAABBCHx///3DwABAAABDxEQERARBAAAAAIAw//6/1AMAwAAAAADAEP//fz/vgACAAAAAAQAgP/7+/96" +
            "AQUAAAAAAQAJ4v/89CUAAgAAAAAAAAAAAAAAAAABBtP+/PsyAAMAAAAABAM6//38/74AAgAAAAAEAID++/z/nQAAAwAAAAADALr/+P9fAQQAAAABAQEBAQEA" +
            "AAACASX6/f/sDwEBAAAAAgMAY//9/P++AAIAAAAABACA//v//f+pEgAEAQAABAB4//j/vgADAAAAAAAAAAAAAAAABACA//j+tQICAAAABAAAgP3+//z9vwAC" +
            "AAAAAAIALP38/f/9/9pHAAACAAIAJvv9/P9FAAQAAAAAAAAAAAAAAgEV6/76/2AABAABAwAmuP/+///5/2MAAwAAAAAAAgCM///8//v//38EAAMAAgLA//r+" +
            "3BIABAAAAAAAAAAAAwMAq//7/e4VAQEDAABY7P/7//39/8EGAQEAAAAAAAACAFjs//v//f3/xCYAAwMAM/r8/P/KEwACBAIBAQIDAwAAmv/8+/9rAAMEAA+b" +
            "///8//v//38FAQEAAAAAAAAAAAIAJrj//f3/+//wZAAABgB///n8/9lJAAAAAAAAAAAruP/8+v+7AAQDADvZ//z+/vv/2kcAAAEAAAAAAAAAAAAABAAAgP//" +
            "+//8//+bDwAIAaz/+fz//7lhKhERHlKh+f/8+v/eEwUAAHD7//z//P//qRMABAEAAAAAAAAAAAAAAAACAgBH2v/8/v78/9k7AAMTqf//+v3///zv7/b////6" +
            "/P/OMQIAGbj///3/+//ybQAAAwAAAAAAAAAAAAAAAAAAAAAEABOn///8//z/+38AAAB/+///+fn+////+fj9//+nFAAAVub/+//9/f/IMgADAQAAAAAAAAAA" +
            "AAAAAAAAAAAAAAMAAGTw//v//f//uCcAADi6+////////////9JZAAAQkv///P/8//+PBAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQMAJsT//f3/+//sVwAA" +
            "ACl0ueHu7uvAizkEAAAzzf/8/v/7/+ZHAAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAwAEj///+//8//+SEAAAAAAJEBEPAAAAAABt8v/7//3//7gZAAQB" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAABH5v/7/v78/803AAYEAAAAAAMHABqp///9//v/+3AAAAMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAEEABqp///9//v/+3AAAAQBAQMAAEfm//v+/vz/zTcAAgIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAMAAG3y//v//f//uBkAAwQABI////v/" +
            "/P//kg0ABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQMAMs3//P7/+//mRwAAJsT//f3/+//sVgAAAwAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAABAANkv///P/8//+FX/H/+//9//+4JgAEAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAABW5f/7" +
            "//3+/////P/8//uAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEEABm4///9//39/v78/9k7AAICAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAHD7//v+//z//5sPAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAgIAO9n///3/8GQAAAMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAPkvn/tiYAAwEAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAAAqOQAAAwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEDAAABAgAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAIDAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==";
        // ---- icon data: end ----
    }
}
