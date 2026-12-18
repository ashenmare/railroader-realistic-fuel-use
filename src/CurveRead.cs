using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Model;
using Model.Database;
using Model.Definition;
using Model.Definition.Data;
using Model.DieselSim;
using Model.Physics;

namespace RealisticFuelUse
{
    // PERFORMANCE CURVES, the game half that reads: the steam engines a curve can be drawn for, and one engine's inputs read from the LIVE game objects as the live code reads them,
    // handed to the game-free core (src/Curves.cs). Read only: nothing is written to the car, the engine or the world. Every machine reads its own copy of the car and the record this mod keeps
    // for it (Steam.Look makes the record on a client as on the host), and the settings in force, which on a client are the host's (Cfg.Now, World.cs): the grate limit, the piston curve, modern
    // steam and the booster switch. The boiler is the record's own (Rec.B): its grate, surface, modern state and burner cap as they are now, never worked a second time here.
    // the live engine's own values: `SteamLocomotive.engine` (`SteamEngine`: pistonDiameterInches, pistonStrokeInches, driverDiameterInches, maximumBoilerPressure, numberOfCylinders,
    // heatingSurfaceShare, OverrideStartingTractiveEffort, MaximumSpeedMph, MaximumTractiveEffort), `SteamLocomotive.LocoDefinition.TotalHeatingSurface`, `ArticulatedSteamLocomotive` (its sets are the record's own engines, Rec.Engines, each a `SteamEngine` read the same way, with its `weightOnDrivers`), `Car.DisplayName`,
    // `DefinitionInfo.Metadata.Name`
    internal sealed class CurveSubject
    {
        internal BaseLocomotive Loco;   // a steam engine or a diesel
        internal string Id, Name;
        internal double Top;            // its top speed, mph (a steam engine's rolled one, a diesel's definition's)
        // A MODEL, a locomotive definition of the game's library with no car. Loco is null; the curve is worked from the definition (CurveRead.RunModel).
        internal CarDefinition Def;     // the library's definition (null for an engine of the player's)
        internal string DefId;          // its identifier
        internal ObjectMetadata Meta;   // its library item's metadata (name and description feed the superheat guess)
        internal string Label;          // its line in the pickers (an engine of the player's: its name; a model: the model's name, with the identifier when two models share one)
        internal string Print;          // the figures its curve is worked from, as text: two models with one name and one print are one model
        internal string Why;            // Why it has no curve (CurveRead.WhyNot's word), null when it has one. An engine or model with a reason is listed all the same, its label marked (Marked)
    }

    internal static class CurveRead
    {
        // why an engine has no curve here, or null when it has one (a short phrase for the one-line note). A diesel has one when it runs the game's own simulation (its prime mover has one: another mod's
        // prime mover, a slug, has none to step).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string WhyNot(Car car)
        {
            SteamLocomotive loco = car as SteamLocomotive;
            if ((object)loco != null) return FuelOil.IsFireless(loco.LocoDefinition) ? "fireless" : null;
            DieselLocomotive diesel = car as DieselLocomotive;
            if ((object)diesel == null) return car is BaseLocomotive ? "not a steam or diesel engine" : "not an engine";
            DieselPrimeMover pm = diesel.primeMover as DieselPrimeMover;
            return (object)pm != null && pm.Simulation != null ? null : "another mod's engine";
        }

        // The few words the pickers show beside an engine or model that has no curve (listed with its reason, never silently left out)
        internal static string Reason(string why)
        {
            switch (why)
            {
                case "fireless": return "Fireless: not graphed yet";
                case "unreadable": return "No curve: can't be read";
                case "slug": return "No curve: a slug";
                default: return "No curve: " + why;
            }
        }

        // a picker line for one with no curve: the name, the reason, in gray (TextMeshPro rich text; whether the dropdown's item shows the color is the game's to show)
        internal const string GrayOpen = "<color=#8C8C8C>", GrayClose = "</color>";
        internal static string Marked(string label, string why) => GrayOpen + label + " (" + Reason(why) + ")" + GrayClose;

        // "road number, model": the car's own name and the definition's
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string NameOf(BaseLocomotive loco)
        {
            string name = loco.DisplayName ?? "";
            string model = loco.DefinitionInfo?.Metadata?.Name;
            if (!string.IsNullOrEmpty(model) && name.IndexOf(model, StringComparison.OrdinalIgnoreCase) < 0) name = name.Length > 0 ? name + " " + model : model;
            return name;
        }

        // The engines of the roster (every locomotive not in bardo, as the Engine House lists them), A to Z by the roster's own sort name. One with no curve is listed too, marked with its reason (Why);
        // `left` counts those by reason.
        // (the roster) as the Engine House reads it
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Roster(List<CurveSubject> into, Dictionary<string, int> left)
        {
            into.Clear(); left.Clear();
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            IReadOnlyCollection<Car> cars = tc.Cars;
            if (cars == null) return;
            foreach (Car car in cars)
            {
                BaseLocomotive loco = car as BaseLocomotive;
                if ((object)loco == null || car.IsInBardo) continue;
                if (CarUi.TabKind(car) == 0) continue;   // a slug, or an engine of another mod with no prime mover figures: the Engine House lists none either
                string why = WhyNot(car);
                string nm = NameOf(loco);
                if (why != null) { left.TryGetValue(why, out int n); left[why] = n + 1; into.Add(new CurveSubject { Loco = loco, Id = car.id, Name = nm, Label = Marked(nm, why), Why = why }); continue; }
                into.Add(new CurveSubject { Loco = loco, Id = car.id, Name = nm, Label = nm, Top = TopOf(loco) });
            }
            into.Sort((a, b) => { int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id); });
        }

        // One engine's inputs as the live code has them now. False (and why) when the engine has no record yet or is one a curve is not drawn for.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Engine(SteamLocomotive loco, out CurveEngine e, out string why)
        {
            e = default(CurveEngine);
            why = WhyNot(loco);
            if (why != null) return false;
            Steam.Look(loco, out BoilerState _, out double _, out double _, out double _, out bool _, out Rec r);   // makes the record when there is none, as the Fire tab does
            if (r == null || r.B == null) { why = "not read yet"; return false; }
            SteamEngine eng = loco.engine;
            SteamLocomotiveDefinition def = loco.LocoDefinition;
            EngineSpec spec = EngineData.For(r.DefId, out string _);
            // the booster as the live step has it: the record's own size and limit (the table's, once), whether this car has one fitted, the switch in force
            spec.BoosterLb = r.BoostLb; spec.BoosterAxleLb = r.BoostAxle;
            e = CurveEngine.Make(r.DefId ?? "", eng.pistonDiameterInches, eng.pistonStrokeInches, eng.driverDiameterInches, eng.maximumBoilerPressure, eng.heatingSurfaceShare, r.WodDef,
                                 eng.OverrideStartingTractiveEffort ?? 0f, spec);
            e.Cylinders = eng.numberOfCylinders;
            // 1.9.1, an articulated: the record's other engines (Rec.Engines, the list the steam is charged on), each as the game's SteamEngine of it stands; the main engine's heating surface is then its
            // share (the falloff's), the definition's total the boiler's
            if (r.Engines != null && r.Engines.Length > 1)
            {
                e.HsShare = eng.heatingSurfaceShare; e.TotalHs = def.TotalHeatingSurface;
                var sets = new CurveSet[r.Engines.Length - 1];
                for (int i = 1; i < r.Engines.Length; i++)
                {
                    SteamEngine se = r.Engines[i];
                    sets[i - 1] = new CurveSet { BoreIn = se.pistonDiameterInches, StrokeIn = se.pistonStrokeInches, DriverIn = se.driverDiameterInches, Psi = se.maximumBoilerPressure, HsShare = se.heatingSurfaceShare,
                                                 WodLb = se.weightOnDrivers, PublishedTe = se.OverrideStartingTractiveEffort ?? 0f, TopMph = se.MaximumSpeedMph, Cylinders = se.numberOfCylinders };
                }
                e.Sets = sets;
            }
            e.Compound = r.Compound;
            e.Sh = Steam.Superheated(loco, r);
            e.ExpressOn = r.Express && SuperHook.Live;   // an Express engine's table takes the pull while the rule is in force; its boiler is its own, Boiler.Expressify with a steam figure
            e.ModernOn = r.B.Mod;                  // the boiler is the modern one while the rule is in force, which is also when the table takes the pull (Steam.Fresh, SuperHook.Live)
            e.Oil = r.OilCe > 0.0;
            e.Live = r.B;
            e.TopMph = r.MaxMph;
            e.PistonFix = PistonHook.Live;
            e.GrateCap = (int)Cfg.Now.Tune.GrateCap;
            e.UseBooster = r.BoostCan && BoosterHook.Live && BoosterHook.Fitted(loco);
            return true;
        }

        // the engine's top speed, mph: a steam engine's rolled one (the engine's MaximumSpeedMph), a diesel's from its definition
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double TopOf(BaseLocomotive loco)
        {
            SteamLocomotive steam = loco as SteamLocomotive;
            if ((object)steam != null) return steam.engine.MaximumSpeedMph;
            DieselLocomotive diesel = loco as DieselLocomotive;
            DieselLocomotiveDefinition dd = (object)diesel == null ? null : diesel.DefinitionInfo?.Definition as DieselLocomotiveDefinition;
            return dd != null ? dd.MaxSpeedMph : 0.0;
        }

        // ---- the MODELS: every locomotive definition of the game's library, with or without a car ----
        // A model's curve is worked from the DEFINITION the way a fresh car of it is made, never a second copy of the math: a steam model's inputs are what SteamLocomotive.FinishSetup gives the engine
        // (the definition's bore, stroke, pressure, heating surface, published pull, weight on the drivers, the main driver's diameter x 39.37008), this mod's row for it (EngineData.For: its table and
        // the player's engines.json), the cylinders, compound, superheat, oil and modern marks as Steam.Make reads them, and the settings in force (the host's on a client); the core makes the boiler from
        // them (Curves.BoilerOf, with the settings' own Tuning). Top speed: the middle of the game's 5 to 9 mph over the driver's inches (the core's default). No booster: a car has none until the shop
        // fits one, so the model is offered without. A diesel model: the game's own SimplifiedDieselSpecFactory spec from the definition (DieselLocomotive.TryCreateLocomotiveSpec, which is private) and the
        // starting pull a fresh car's prime mover is rated at ((int)spec.StartingTe, DieselPrimeMover.Initialize), then the same sweep.
        // `IContentLibrary.AllCarDefinitionInfos` (items may be null), `TypedContainerItem<CarDefinition>` (Identifier, Metadata.Name and Description, Definition), `SteamLocomotiveDefinition`
        // (PistonDiameterInches, PistonStrokeInches, MaximumBoilerPressure, TotalHeatingSurface, PublishedTractiveEffort (int, 0 is none), WeightOnDrivers, Wheelsets, MainDriverIndex, FuelLoadId),
        // `ArticulatedSteamLocomotiveDefinition` (`EngineSets` of `SteamEngineSetDefinition`: PistonDiameterInches, PistonStrokeInches, MaximumBoilerPressure, WeightOnDrivers, Wheelsets, DriverWheelsetIndex),
        // `DieselLocomotiveDefinition` (StartingTractiveEffort, NumMotors, GearRatio, WheelDiameterIn, MaxHorsepower, MaxSpeedMph, NotchRpm, MaxVoltage,
        // MotorContinuousAmps, WeightEmpty; the factory refuses a GearRatio that is not two numbers), `DieselPrimeMover.customStartingTractiveEffort = (int)spec.StartingTe`
        internal static Func<object> ListSeam = null;   // tools/gamecheck hands a list of definitions in; null in the mod (the game's own content library)

        private static readonly List<CurveSubject> ModelList = new List<CurveSubject>();
        private static readonly Dictionary<string, int> ModelLeft = new Dictionary<string, int>();
        private static object _listFor; private static bool _listPiston, _listSuper;   // the settings the list and the curves were worked under
        private static readonly Dictionary<string, CurveResult> ModelCache = new Dictionary<string, CurveResult>(StringComparer.Ordinal);
        internal static int Listings, Worked;   // how many times the library was read for the list, and how many model curves were worked (the checks watch both)

        internal static void ResetWorld() { ModelList.Clear(); ModelLeft.Clear(); ModelCache.Clear(); _listFor = null; }

        // The models, A to Z by name (then id), and how many of each kind were left out. Read from the library once per settings snapshot (an open of the window with nothing changed reads nothing).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Models(List<CurveSubject> into, Dictionary<string, int> left)
        {
            into.Clear(); left.Clear();
            Cfg now = Cfg.Now;
            bool piston = PistonHook.Live, super = SuperHook.Live;
            if (!ReferenceEquals(_listFor, now) || piston != _listPiston || super != _listSuper)
            {
                ModelList.Clear(); ModelLeft.Clear(); ModelCache.Clear();
                _listFor = now; _listPiston = piston; _listSuper = super;
                Listings++;
                IEnumerable<TypedContainerItem<CarDefinition>> all = ListSeam != null ? (IEnumerable<TypedContainerItem<CarDefinition>>)ListSeam() : TrainController.Shared?.ContentLibrary?.AllCarDefinitionInfos;
                if (all != null) Collect(all);
            }
            into.AddRange(ModelList);
            foreach (KeyValuePair<string, int> kv in ModelLeft) left[kv.Key] = kv.Value;
        }

        private static void Left1(string why) { ModelLeft.TryGetValue(why, out int n); ModelLeft[why] = n + 1; }

        // The library's locomotive definitions into ModelList: a steam or diesel definition the core can run, one entry a model. Two definitions with one model name and one print (the figures the curve is
        // worked from) are one model; the same name with different figures stays two, told apart by identifier in the list.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Collect(IEnumerable<TypedContainerItem<CarDefinition>> all)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var found = new List<CurveSubject>();
            foreach (TypedContainerItem<CarDefinition> item in all)
            {
                try
                {
                    CarDefinition def = item?.Definition;
                    string id = item?.Identifier;
                    if (def == null || string.IsNullOrEmpty(id)) continue;
                    string name = item.Metadata?.Name;
                    if (string.IsNullOrWhiteSpace(name)) name = id;
                    string print, why; double top;
                    if (def is SteamLocomotiveDefinition sd) { if (ModelSteam(id, item.Metadata, sd, out CurveEngine e, out why)) { print = "S|" + PrintOf(e); top = Curves.TopOf(e); } else { print = null; top = 0.0; } }
                    else if (def is DieselLocomotiveDefinition dd) { if (ModelDiesel(id, dd, out LocomotiveSpec _, out why)) { print = "D|" + PrintOf(dd, id); top = dd.MaxSpeedMph; } else { print = null; top = 0.0; } }
                    else continue;   // a car, a tender or another kind of definition
                    if (print == null) { Left1(why); print = "X|" + why + "|" + id; }   // no curve: listed all the same, marked with its reason (each identifier its own line)
                    else why = null;
                    if (!seen.Add(name + "\n" + print)) continue;
                    found.Add(new CurveSubject { Def = def, DefId = id, Id = ModelKey + id, Name = name, Meta = item.Metadata, Print = print, Top = top, Why = why });
                }
                catch (Exception ex)
                {
                    Main.WarnOnce("fail-curves-model-list", "Realistic Steam and Fuel Use: a locomotive definition couldn't be read for the curves list: " + PathClean.CleanText(ex.Message)); Left1("unreadable");
                    string bid = null, bname = null; CarDefinition bdef = null;
                    try { bid = item?.Identifier; bdef = item?.Definition; bname = item?.Metadata?.Name; } catch (Exception) { }
                    if (!string.IsNullOrEmpty(bid) && bdef != null && seen.Add("\nX|unreadable|" + bid))
                        found.Add(new CurveSubject { Def = bdef, DefId = bid, Id = ModelKey + bid, Name = string.IsNullOrWhiteSpace(bname) ? bid : bname, Print = "X|unreadable|" + bid, Why = "unreadable" });
                }
            }
            found.Sort((a, b) => { int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : string.CompareOrdinal(a.DefId, b.DefId); });
            for (int i = 0; i < found.Count; i++)
            {
                bool clash = (i > 0 && string.Equals(found[i - 1].Name, found[i].Name, StringComparison.OrdinalIgnoreCase)) || (i + 1 < found.Count && string.Equals(found[i + 1].Name, found[i].Name, StringComparison.OrdinalIgnoreCase));
                found[i].Label = clash ? found[i].Name + " (" + found[i].DefId + ")" : found[i].Name;
            }
            for (int i = 0; i < found.Count; i++) if (found[i].Why != null) found[i].Label = Marked(found[i].Label, found[i].Why);
            for (int i = 0; i < found.Count; i++) found[i].Name += " (model)";   // the legend and the readout name it as the model it is (after every label is made: the labels compare plain names)
            ModelList.AddRange(found);
        }

        internal const string ModelKey = "model|";   // a model's pick key is this and its identifier (a car's id never starts so)

        private static string PrintOf(CurveEngine e)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            EngineSpec w = e.Row;
            return string.Join("|", new[] { e.BoreIn.ToString("R", c), e.StrokeIn.ToString("R", c), e.DriverIn.ToString("R", c), e.Psi.ToString("R", c), e.TotalHs.ToString("R", c), e.WodLb.ToString("R", c), e.PublishedTe.ToString("R", c),
                e.Cylinders.ToString(c), e.Compound ? "c" : "-", e.Sh ? "s" : "-", e.ModernOn ? "m" : e.ExpressOn ? "x" : "-", e.Oil ? "o" : "-",
                w.Grate.ToString("R", c), w.Hs.ToString("R", c), w.Water.ToString("R", c), w.Steel.ToString("R", c), w.Ua.ToString("R", c), w.Valves.ToString(c), w.Fwh.ToString(), w.SteamLbH.ToString("R", c), w.Share.ToString("R", c), w.Eff.ToString("R", c) })
                + PrintOfSets(e);
        }

        // an articulated's other sets, each figure its curve is worked from (nothing for a rod engine)
        private static string PrintOfSets(CurveEngine e)
        {
            if (e.Sets == null) return "";
            CultureInfo c = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder("|a|" + e.HsShare.ToString("R", c));
            foreach (CurveSet t in e.Sets)
                sb.Append('|').Append(string.Join(",", new[] { t.BoreIn.ToString("R", c), t.StrokeIn.ToString("R", c), t.DriverIn.ToString("R", c), t.Psi.ToString("R", c), t.HsShare.ToString("R", c), t.WodLb.ToString("R", c),
                    t.PublishedTe.ToString("R", c), t.TopMph.ToString("R", c), t.Cylinders.ToString(c) }));
            return sb.ToString();
        }

        private static string PrintOf(DieselLocomotiveDefinition d, string id)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return string.Join("|", new[] { d.StartingTractiveEffort.ToString(c), d.NumMotors.ToString(c), d.GearRatio[0].ToString(c), d.GearRatio[1].ToString(c), d.WheelDiameterIn.ToString("R", c), d.MaxHorsepower.ToString("R", c), d.MaxSpeedMph.ToString("R", c),
                string.Join(",", Array.ConvertAll(d.NotchRpm, v => v.ToString("R", c))), d.MaxVoltage.ToString("R", c), d.MotorContinuousAmps.ToString("R", c), ((double)d.WeightEmpty).ToString("R", c), Burn.Is567(id) ? "567" : "-", Cfg.Now.Diesel ? "rfu" : "game" });
        }

        // The inputs of a steam model, or why it has none: a definition the core does not run yet (fireless) or cannot read (no main driver, no cylinder or pressure, an articulated's set without them).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ModelSteam(string id, ObjectMetadata meta, SteamLocomotiveDefinition def, out CurveEngine e, out string why)
        {
            e = default(CurveEngine); why = null;
            if (FuelOil.IsFireless(def)) { why = "fireless"; return false; }
            if (def.Wheelsets == null || def.MainDriverIndex < 0 || def.MainDriverIndex >= def.Wheelsets.Count || def.Wheelsets[def.MainDriverIndex] == null
                || !(def.PistonDiameterInches > 0f) || !(def.PistonStrokeInches > 0f) || !(def.MaximumBoilerPressure > 0f) || !(def.Wheelsets[def.MainDriverIndex].Diameter > 0f)) { why = "unreadable"; return false; }
            if (def is ArticulatedSteamLocomotiveDefinition art && art.EngineSets != null)
                foreach (SteamEngineSetDefinition set in art.EngineSets)
                    if (set == null || set.Wheelsets == null || set.DriverWheelsetIndex < 0 || set.DriverWheelsetIndex >= set.Wheelsets.Count || set.Wheelsets[set.DriverWheelsetIndex] == null
                        || !(set.PistonDiameterInches > 0f) || !(set.PistonStrokeInches > 0f) || !(set.MaximumBoilerPressure > 0f) || !(set.Wheelsets[set.DriverWheelsetIndex].Diameter > 0f)) { why = "unreadable"; return false; }
            e = SteamModelEngine(id, meta, def);
            return true;
        }

        // The steam model's curve inputs (SteamLocomotive.FinishSetup's engine from the definition, then Steam.Make's marks). The settings are read as the live reader reads them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static CurveEngine SteamModelEngine(string id, ObjectMetadata meta, SteamLocomotiveDefinition def)
        {
            EngineSpec spec = EngineData.For(id, out string _);
            float driver = def.Wheelsets[def.MainDriverIndex].Diameter * 39.37008f;
            CurveEngine e = CurveEngine.Make(id, def.PistonDiameterInches, def.PistonStrokeInches, driver, def.MaximumBoilerPressure, def.TotalHeatingSurface, def.WeightOnDrivers, def.PublishedTractiveEffort, spec);
            e.Cylinders = Burn.CylOf(spec.Cyl, 0);   // CylApply: the data's count, else the game's two
            e.Compound = Steam.IsCompound(spec, def);
            e.Sh = Steam.DefaultSuperheat(spec, def, meta?.Name, meta?.Description);   // no shop-fitted superheater on a model
            e.ModernOn = spec.Modern == true && SuperHook.Live && SuperHook.Find(def.PistonDiameterInches, def.PistonStrokeInches, driver, def.TotalHeatingSurface) != null
                         && !(def is ArticulatedSteamLocomotiveDefinition);   // the modern rule leaves articulated engines out (SuperHook.Build)
            e.ExpressOn = !e.ModernOn && spec.Express == true && spec.Modern != true && SuperHook.Live && SuperHook.Find(def.PistonDiameterInches, def.PistonStrokeInches, driver, def.TotalHeatingSurface) != null
                          && !(def is ArticulatedSteamLocomotiveDefinition);
            e.Oil = Oil.CePerGal(def.FuelLoadId, double.IsNaN(spec.Eff) ? Oil.Efficiency : spec.Eff) > 0.0;
            e.TopMph = double.NaN;   // the middle of the game's roll (driver + 7)
            bool pistonOn = PistonHook.Live;   // the setting as the live reader takes it
            e.PistonFix = pistonOn;
            e.GrateCap = (int)Cfg.Now.Tune.GrateCap;
            e.Tune = Cfg.Now.Tune;
            e.UseBooster = false;
            if (def is ArticulatedSteamLocomotiveDefinition art && art.EngineSets != null && art.EngineSets.Count > 0) ModelSets(ref e, art, spec);
            return e;
        }

        // An articulated model's sets from its definition, one a SteamEngineSetDefinition as InitializeAdditionalEngineSets makes its SteamEngine (the set's own pistons,
        // pressure, weight and its DriverWheelsetIndex wheelset's diameter x 39.37008), then shared and counted as a fresh car's are (Curves.Articulate).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ModelSets(ref CurveEngine e, ArticulatedSteamLocomotiveDefinition art, EngineSpec spec)
        {
            int n = art.EngineSets.Count;
            var sets = new CurveSet[n];
            for (int i = 0; i < n; i++)
            {
                SteamEngineSetDefinition d = art.EngineSets[i];
                float drv = d.Wheelsets[d.DriverWheelsetIndex].Diameter * 39.37008f;
                sets[i] = new CurveSet { BoreIn = d.PistonDiameterInches, StrokeIn = d.PistonStrokeInches, DriverIn = drv, Psi = d.MaximumBoilerPressure, WodLb = d.WeightOnDrivers };
            }
            Curves.Articulate(ref e, sets, art.PublishedTractiveEffort, art.TotalHeatingSurface, spec.Cyl);
        }

        // A diesel model's spec from the game's own factory, as DieselLocomotive.TryCreateLocomotiveSpec calls it; or why it has none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ModelDiesel(string id, DieselLocomotiveDefinition def, out LocomotiveSpec spec, out string why)
        {
            spec = default(LocomotiveSpec); why = null;
            if (Slug.KnownDef(id)) { why = "slug"; return false; }
            if (def.GearRatio == null || def.GearRatio.Length != 2 || def.NotchRpm == null || def.NotchRpm.Length != 9 || !(def.MaxHorsepower > 0f) || !(def.MaxSpeedMph >= 1f)) { why = "unreadable"; return false; }
            try
            {
                var simple = new SimplifiedDieselSpec(id, def.NumMotors, (def.GearRatio[0], def.GearRatio[1]), def.MaxHorsepower, def.StartingTractiveEffort, def.MaxSpeedMph, def.NotchRpm, def.WheelDiameterIn, def.MaxVoltage, def.MotorContinuousAmps);
                spec = SimplifiedDieselSpecFactory.CreateLocomotiveSpec(in simple);
                return true;
            }
            catch (Exception) { why = "unreadable"; return false; }
        }

        // the definition's own starting pull: a diesel's rating, a steam model's published pull (0 when it has none)
        private static double DefStartOf(CurveSubject sub) => sub.Def is DieselLocomotiveDefinition d ? d.StartingTractiveEffort : (sub.Def is SteamLocomotiveDefinition s ? s.PublishedTractiveEffort : 0.0);

        // A model's curve: worked on a pick, kept for the model under the settings the list was made for (never per frame). Null and why when it has none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static CurveResult RunModel(CurveSubject sub, int slot, out string why)
        {
            why = sub.Why;
            if (why != null) return null;   // listed with its reason: nothing to work
            try
            {
                CurveResult r;
                if (ModelCache.TryGetValue(sub.DefId, out r)) { if (DebugLog.On) Dbg.CurvesModel(sub.DefId, slot, r, true, DefStartOf(sub)); return r; }
                if (sub.Def is SteamLocomotiveDefinition sd)
                {
                    r = Curves.Run(SteamModelEngine(sub.DefId, sub.Meta, sd));
                }
                else
                {
                    var dd = (DieselLocomotiveDefinition)sub.Def;
                    if (!ModelDiesel(sub.DefId, dd, out LocomotiveSpec spec, out why)) return null;
                    r = DieselCurve(dd, sub.DefId, spec, (int)spec.StartingTe, out Curves.DieselInput _);
                }
                ModelCache[sub.DefId] = r; Worked++;
                if (DebugLog.On) Dbg.CurvesModel(sub.DefId, slot, r, false, DefStartOf(sub));
                return r;
            }
            catch (Exception ex)
            {
                why = "unreadable";
                Main.WarnOnce("fail-curves-model-" + sub.DefId, "Realistic Steam and Fuel Use: the curve of " + PathClean.CleanText(sub.DefId ?? "a model") + " couldn't be worked out (logged once): " + PathClean.CleanText(ex.Message));
                return null;
            }
        }

        // The engine's curve now, and the debug line that shows it against the live engine's own start pull and boiler (one line a run, behind the switch). Null (and why) when it has none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static CurveResult Run(BaseLocomotive loco, int slot, out string why)
        {
            why = WhyNot(loco);
            if (why != null) return null;   // listed with its reason: nothing to work
            DieselLocomotive diesel = loco as DieselLocomotive;
            if ((object)diesel != null) return RunDiesel(diesel, slot, out why);
            SteamLocomotive steam = (SteamLocomotive)loco;
            CurveEngine e;
            if (!Engine(steam, out e, out why)) return null;
            CurveResult r = Curves.Run(e);
            if (DebugLog.On) Dbg.Curves(loco.id, slot, e, r, LiveStart(steam), e.Live.SteamMax);
            return r;
        }

        // the live engine's own start pull: its SteamEngine's, and an articulated's other sets' added (the game's own sum)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double LiveStart(SteamLocomotive steam)
        {
            double t = steam.engine.MaximumTractiveEffort;
            if (steam is ArticulatedSteamLocomotive art && art.AdditionalEngineSets != null)
                foreach (SteamEngineSet set in art.AdditionalEngineSets) if (set != null && (object)set.Engine != null) t += set.Engine.MaximumTractiveEffort;
            return t;
        }

        // A diesel's curve: the game's own simulation, a fresh copy of it from the engine's own spec (the live one is not stepped), run at full notch through the speeds (CurveSweep), then the core. The
        // inputs are the definition's: horsepower for the fuel curve, the starting pull the prime mover is rated at, the top speed, the car's empty weight for the rail, the 567 era, the fuel setting.
        // `DieselLocomotive.primeMover` (`DieselPrimeMover`: `Simulation`, `StartingTractiveEffort`), `DieselSimulation.Spec`, `LocomotiveDefinition` of a diesel (`MaxHorsepower`, `MaxSpeedMph`, `NotchRpm`, `WeightEmpty`), `Car.Weight`
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CurveResult RunDiesel(DieselLocomotive loco, int slot, out string why)
        {
            why = WhyNot(loco);
            if (why != null) return null;
            DieselPrimeMover pm = (DieselPrimeMover)loco.primeMover;
            DieselLocomotiveDefinition def = (DieselLocomotiveDefinition)loco.DefinitionInfo.Definition;
            string defId = loco.DefinitionInfo?.Identifier;
            CurveResult r = DieselCurve(def, defId, pm.Simulation.Spec, pm.StartingTractiveEffort, out Curves.DieselInput d);
            if (DebugLog.On) Dbg.CurvesDiesel(loco.id, slot, d, r);
            return r;
        }

        // The diesel's curve from its definition, the spec its simulation runs on and the starting pull it is rated at: one body for a live engine (its prime mover's spec and rating) and for a model (the
        // game's own factory's spec and the rating a fresh car has). The inputs are the definition's: horsepower for the fuel curve, the top speed, the empty weight for the rail, the 567 era, the fuel setting.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CurveResult DieselCurve(DieselLocomotiveDefinition def, string defId, LocomotiveSpec spec, double startingTe, out Curves.DieselInput d)
        {
            int top = (int)Math.Floor(def.MaxSpeedMph);
            double[] te, load, rpm, avail;
            CurveSweep.Run(spec, startingTe, top, out te, out load, out rpm, out avail);
            float[] table = def.NotchRpm;
            d = new Curves.DieselInput
            {
                Id = defId ?? "", MaxHp = def.MaxHorsepower, Hp8 = spec.PrimeMover.NotchMaxHp[8], StartingTe = startingTe, WodLb = def.WeightEmpty, TopMph = def.MaxSpeedMph,
                Era567 = Burn.Is567(defId), GameFuel = !Cfg.Now.Diesel, IdleRatio = table != null && table.Length == 9 && table[8] > 0f ? table[0] / (double)table[8] : double.NaN,
                Te = te, LoadHp = load, RpmRatio = rpm, AvailHp = avail,
            };
            return Curves.RunDiesel(d);
        }
    }
}
