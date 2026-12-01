using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using KeyValue.Runtime;
using Model;
using Model.Database;
using Model.Definition.Data;
using RollingStock;
using UI.CarCustomizeWindow;
using UI.Extensions;
using UI.Styles;

namespace RealisticFuelUse
{
    // Since 1.4.1 (the F7B Steam Generator Car could not be painted): the car is a clone of the game's rr/ld-f7b, and the Customize window finds a car's paint rows and panels by its
    // definition id. Two things ride on that id and the clone had neither.
    // (1) THE ROWS. The F7 pack's Main.rl registers the F7B's twelve editable properties (Primary, Secondary, Tertiary, Extra, Grab Irons, Rear Ends, Side Skirts, Exhausts, Underframe, Trucks, Side
    //     Number, Lettering) for "rr/ld-f7b" ONLY (StylePropertyRegistry keeps them per car id), so the window of ashenmare/rfu-f7b-steam-generator-car had a scheme list and no colors. At each world
    //     load, after the packs' Main.rl scripts have run (the game clears the registry, runs them, then the mods' OnWorldLoad), Apply gives the clone the stock F7B's registrations (Gearing's
    //     Customize.cs does the same for its clones) and adds the clone's id to the criteria of any Customize panel whose criteria name rr/ld-f7b (the pack has none for the F7B: its one panel
    //     matches rr/ld-f7a only, so this adds nothing today). Idempotent, nothing is copied from the pack's script, read once per world.
    // (2) THE COPY BUTTON. The window's "copy to coupled" writes the SOURCE car's style id onto each coupled car that is owned and OFFERED that id (CarCustomizeWindow.CopyToCoupled,
    //     IsStyleAvailableFor), and a style is offered to a car only when its carIdentifiers name the car's definition id (CarStyleSelector.OfferedStyles). The game's schemes are one per hull
    //     (rr/ld-f7a-sou-tuxedo names rr/ld-f7a only, rr/ld-f7b-sou-tuxedo rr/ld-f7b only), so in the stock game an F7A's scheme does not copy onto an F7B either; this car's own eight schemes (Data.rl's
    //     ashenmare/style-rfu-f7b-sg-<name>, the stock F7B's, naming this car) are no more offered the A's id. A postfix on CopyToCoupled does the rest for THIS hull only: for each coupled car of
    //     this definition, owned, whose offered styles lack the source's id, the F7A or F7B scheme of the same name (rr/ld-f7a-<name>, rr/ld-f7b-<name>) becomes this car's scheme of that name, and the
    //     colors are merged by the game's own CarStyleCopy.MergeStyleForCopy exactly as its own button does (an inline color is kept only where the heater's parts take that selector: an A's nose,
    //     cab and rear grab irons are three classes the B's single grab-iron part does not have, so they are dropped by the game's rule). Nothing else is written; the cars of other definitions
    //     are the game's own business, and a copy FROM this car onto an A is not done (the game would need its eight schemes offered to the A).
    // StylePropertyRegistry.ForCar(string) and Register(carId, selector, property, label, editor, assetPackId) are public static, a registration for an
    //        existing carId/selector/property is replaced with a warning, so existing ones are skipped; the registry is cleared before the packs' scripts run (GlobalGameManager.ClearModRegistries,
    //        called from the load and again when the scripts unload) and the mods' OnWorldLoad runs after them (AssetPackManager.ExecuteMainScriptsOnWorldLoad).
    //        UIExtensionRegistry keeps the extensions in the private static dictionary _extensions (point -> List<Extension>), Extension is a private struct with the public field MatchingCriteria
    //        (a List<Dictionary<string,string>> as UIExtensionBuilder makes it), the point is "carInspector.equipment.customize" (CarCustomizeWindow.BuildContent) with the car's "identifier".
    // CarCustomizeWindow.CopyToCoupled() is private, void, no arguments, reads the private Car _car, and writes with IsStyleAvailableFor
    //        (CarStyleSelector.OfferedStyles contains the id). Everything the postfix calls is public: CarStyleSelector.OfferedStyles(CarDefinition, string, IDefinitionProvider) and
    //        CarStyle.FromValue / SheetFor, Car.StyleTargets / EnumerateCoupled / KeyValueObject / IsOwnedByPlayer, CarStyleCopy.MergeStyleForCopy(string, Value, StyleSheet, Value, StyleSheet).
    //        The write is Car.KeyValueObject["style"] = value, as the window's own WriteStyle does (its _applyingOwnStyleEdit flag only keeps the window from rebuilding its own panel).
    internal static class F7bPaint
    {
        internal const string StockId = "rr/ld-f7b";                              // the game's F7B: the paint rows are registered for it
        internal const string OwnStylePrefix = "ashenmare/style-rfu-f7b-sg-";     // Data.rl's eight schemes for this hull, named by the stock F7B's tail
        internal static readonly string[] StockStylePrefixes = { "rr/ld-f7a-", "rr/ld-f7b-" };
        private const string Point = "carInspector.equipment.customize";
        private const int MaxFailures = 5;

        internal static bool CopyOn;                 // the postfix is on
        internal static string CopyWhy = "not patched yet";
        internal static Action<Car> CopySeam = null;   // the gate's seam: stands in for Copy to prove a failure in the postfix is contained (null in the mod)
        internal static int Rows, Panels;            // what the last Apply added (the debug log's line)
        private static int _failures;
        private static FieldInfo _extensions, _criteria;
        private static FieldInfo _carField;

        // ---- (1) the paint rows ----

        // Once per world load, in its own try (a throw here must never stop the mod: Hooks.EnterWorld). The stock F7B's registrations and panels, given to this hull. Not host-gated: a client's window needs
        // them as much as the host's. One Player.log line only when something is wrong; a normal load says nothing (the debug log has the counts).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Apply()
        {
            Rows = 0; Panels = 0;
            try
            {
                string why = ResolveRegistry();
                if (why != null) { Main.WarnOnce("f7b-paint", "Realistic Steam and Fuel Use: the F7B Steam Generator Car gets no paint rows (" + why + "); the rest of the mod works"); return; }
                List<StylePropertyRegistry.Registration> stock = StylePropertyRegistry.ForCar(StockId).ToList();
                if (stock.Count == 0) { Main.WarnOnce("f7b-paint", "Realistic Steam and Fuel Use: the F7B Steam Generator Car gets no paint rows (the game's F7B has none registered)"); }
                foreach (StylePropertyRegistry.Registration reg in stock)
                {
                    if (StylePropertyRegistry.ForCar(Heater.F7bId).Any(x => x.Selector == reg.Selector && x.Property == reg.Property)) continue;
                    StylePropertyRegistry.Register(Heater.F7bId, reg.Selector, reg.Property, reg.Label, reg.Editor, reg.AssetPackId);
                    Rows++;
                }
                string panelWhy = ResolvePanels();
                if (panelWhy != null) { Main.WarnOnce("f7b-paint-panels", "Realistic Steam and Fuel Use: the F7B Steam Generator Car's Customize panels can't be copied from the F7B (" + panelWhy + "); its paint rows are in"); return; }
                Panels = CopyPanels();
                if (DebugLog.On) Dbg.F7bPaint(stock.Count, Rows, Panels);   // 1.6.2: one line a world load
            }
            catch (Exception e) { Main.WarnOnce("f7b-paint", "Realistic Steam and Fuel Use: the F7B Steam Generator Car's paint rows failed (" + PathClean.CleanText(e.Message) + "); the rest of the mod works"); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string ResolveRegistry()
        {
            if (typeof(StylePropertyRegistry).GetMethod("ForCar", new[] { typeof(string) }) == null) return "StylePropertyRegistry.ForCar";
            if (typeof(StylePropertyRegistry).GetMethod("Register", new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(string) }) == null) return "StylePropertyRegistry.Register";
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string ResolvePanels()
        {
            _extensions = typeof(UIExtensionRegistry).GetField("_extensions", BindingFlags.NonPublic | BindingFlags.Static);
            Type ext = typeof(UIExtensionRegistry).GetNestedType("Extension", BindingFlags.NonPublic);
            _criteria = ext?.GetField("MatchingCriteria", BindingFlags.Public | BindingFlags.Instance);
            if (_extensions == null || !typeof(IDictionary).IsAssignableFrom(_extensions.FieldType)) return "UIExtensionRegistry._extensions";
            if (_criteria == null) return "UIExtensionRegistry.Extension.MatchingCriteria";
            return null;
        }

        // Adds {"identifier": this hull} to the criteria of every Customize extension whose criteria name the stock F7B (the game ORs the list); how many it changed.
        private static int CopyPanels()
        {
            var extensions = ((IDictionary)_extensions.GetValue(null))[Point] as IList;
            if (extensions == null) return 0;
            int n = 0;
            foreach (object ext in extensions)
            {
                var criteria = _criteria.GetValue(ext) as List<Dictionary<string, string>>;
                if (criteria == null || !criteria.Any(c => c.Count == 1 && c.TryGetValue("identifier", out string v) && v == StockId)) continue;
                if (criteria.Any(c => c.Count == 1 && c.TryGetValue("identifier", out string v) && v == Heater.F7bId)) continue;
                criteria.Add(new Dictionary<string, string> { { "identifier", Heater.F7bId } });
                n++;
            }
            return n;
        }

        // ---- (2) the copy button ----

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            CopyOn = false;
            string why = Resolve(out MethodInfo m);
            if (why != null) { CopyWhy = why; Main.WarnOnce("f7b-copy-off", "Realistic Steam and Fuel Use: the Customize window's copy button skips the F7B Steam Generator Car as the game's does (" + why + "); the rest of the mod works"); return; }
            harmony.Patch(m, postfix: new HarmonyMethod(typeof(F7bPaint).GetMethod(nameof(After), BindingFlags.Static | BindingFlags.NonPublic)));
            CopyOn = true; CopyWhy = "";
        }

        // The game's method as C137 describes it; null when it is, else what is not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve(out MethodInfo m)
        {
            m = typeof(CarCustomizeWindow).GetMethod("CopyToCoupled", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (m == null || m.ReturnType != typeof(void)) return "CarCustomizeWindow.CopyToCoupled isn't as expected";
            _carField = typeof(CarCustomizeWindow).GetField("_car", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (_carField == null || _carField.FieldType != typeof(Car)) return "CarCustomizeWindow._car isn't as expected";
            if (!Reflect.Patchable(m)) return "CarCustomizeWindow.CopyToCoupled is too small to patch safely";
            return null;
        }

        // ____car is the window's private _car (Harmony injects it by field name)
        private static void After(Car ____car)
        {
            if (!Switch.Live || !CopyOn || _failures >= MaxFailures) return;
            try { if (CopySeam != null) CopySeam(____car); else Copy(____car); }
            catch (Exception e)
            {
                try
                {
                    Main.WarnOnce("fail-f7b-copy", "Realistic Steam and Fuel Use: the paint copy onto the F7B Steam Generator Car failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                    if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the paint copy onto the F7B Steam Generator Car is off for this session after repeated errors");
                }
                catch (Exception) { }
            }
        }

        // The cars the game's own copy skipped because their definition is this hull: their scheme of the source's name, with the colors the game's own merge keeps. Returns how many were written.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Copy(Car source)
        {
            if (source == null) return 0;
            Value sv = source.KeyValueObject["style"];
            if (sv.Type == KeyValue.Runtime.ValueType.Null) return 0;
            IContentLibrary library = TrainController.Shared?.ContentLibrary;
            if (library == null) return 0;
            string srcId = sv["id"].StringValue;
            StyleSheet sourceSheet = CarStyle.SheetFor(CarStyle.FromValue(sv, library, source.Definition.Styles), source.StyleTargets());
            Value sourceInline = sv["styles"];
            int n = 0;
            foreach (Car item in source.EnumerateCoupled())
            {
                if (item == source || !item.IsOwnedByPlayer || item.DefinitionInfo.Identifier != Heater.F7bId) continue;
                Value now = item.KeyValueObject["style"];
                Value written = Plan(srcId, sourceInline, sourceSheet, item.DefinitionInfo.Identifier, item.Definition, now, item.StyleTargets(), library);
                if (written.Type == KeyValue.Runtime.ValueType.Null) continue;
                item.KeyValueObject["style"] = written;
                n++;
            }
            return n;
        }

        // The decision and the merge, with no car in it (the gate runs this on the real definitions): the style value to write on a car of definition destDefId, or Null for no write.
        internal static Value Plan(string srcId, Value sourceInline, StyleSheet sourceSheet, string destDefId, CarDefinition destDef, Value destStyle, CarSelectorTargets destTargets, IDefinitionProvider library)
        {
            if (destDefId != Heater.F7bId) return Value.Null();
            string to = Map(srcId, CarStyleSelector.OfferedStyles(destDef, destDefId, library).Select(s => s.Identifier));
            if (to == null) return Value.Null();
            CarStyle destCurrent = CarStyle.FromValue(destStyle, library, destDef.Styles);
            return CarStyleCopy.MergeStyleForCopy(to, sourceInline, sourceSheet, destStyle["styles"], CarStyle.SheetFor(destCurrent, destTargets));
        }

        // The scheme this hull has for a source's style id, or null when the game's own copy handled it (the id is offered) or there is none: rr/ld-f7a-<name> or rr/ld-f7b-<name> gives
        // ashenmare/style-rfu-f7b-sg-<name> when that is offered. Game-free.
        internal static string Map(string srcId, IEnumerable<string> offered)
        {
            if (string.IsNullOrEmpty(srcId) || offered == null) return null;
            var set = new HashSet<string>(offered, StringComparer.Ordinal);
            if (set.Contains(srcId)) return null;
            foreach (string prefix in StockStylePrefixes)
            {
                if (srcId.Length <= prefix.Length || !srcId.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string own = OwnStylePrefix + srcId.Substring(prefix.Length);
                if (set.Contains(own)) return own;
            }
            return null;
        }

        internal static void ResetWorld() { _failures = 0; }
    }
}
