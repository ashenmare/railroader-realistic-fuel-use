using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.Messages;
using Game.State;
using HarmonyLib;
using Model;
using Model.Definition;
using Model.Definition.Data;
using Model.Ops;
using Network;
using RollingStock;
using Track;
using UI.Common;
using UI.ContextMenu;
using UnityEngine;

namespace RealisticFuelUse
{
    // Oil conversion: a coal steam engine standing on a repair track that can overhaul is rebuilt, where it stands, with its tender, as the oil-fired
    // twin pair (the Oil Conversion pack's Scripts/Data.rl, a separate pack: without it no twin is loaded and no entry is offered), and back. Host only (the host owns the cars and the money). Both cars keep their ids, road numbers, places in the train and
    // everything the game keeps in their properties (couplings, anglecocks, handbrake, condition, paint); the air pressures and the switch list entries are copied by hand.
    // What changes: the tender's fuel slot (a tank engine's own) is refilled with the new fuel, enough to relight the engine from cold and run it a few miles light (Carry
    // below, OilTwin.CarryCoal), the rest of the old fuel is lost, the water stays, and the saved coal bed goes.
    //
    // The swap is the pattern of Passenger Classes' refit made for two cars: the game's own in-place rebuild,
    // TrainController.RebuildCars, with one string swapped in each snapshot. RebuildCars and the two steps it is made of are private, so they are reached
    // by reflection and checked at load (Resolve); a game version without them never shows the entries, with one warning, and the rest of the mod goes on. This
    // class names game types in its fields, so it is reached only through NoInlining trampolines inside a try (Hooks.Patch, Menu entries below).
    //
    // Money: the fee is worked out once, checked against the balance before anything is touched, and paid as one Equipment ledger line only after the twins stand on the
    // track. If the game will not build them, both cars are put back from their own snapshots and nothing is paid.
    internal static class OilConvert
    {
        internal static volatile bool Live;
        internal static bool Off = true;          // the preflight failed (or has not run): the entries never show
        private static int _failures;
        private static Car _menuCar;
        private static Func<TrainController, Snapshot.Car, Dictionary<string, IPropertyValue>, int, bool, Car> _add;
        private static Action<TrainController, HashSet<Car>> _updateSets;

        // Used Equipment's mark on every car of a leased or financed order (its own key, read here and never written).
        internal const string LeaseKey = "_ashenmare.leaseStamp";

        // Test seams (tools/gamecheck): the game's toast and confirmation window and the menu need their UI; when set they are called instead.
#pragma warning disable CS0649   // set by tools/gamecheck by reflection, never by the mod
        internal static Action<string> NoteSeam;
        internal static Action<string, Action> ConfirmSeam;
        internal static Action<string, Action> MenuSeam;
#pragma warning restore CS0649

        // a world load starts it afresh: the failure count and the stand-down after three (Live comes back unless the load check turned the entries off)
        internal static void ResetWorld() { _failures = 0; _menuCar = null; Live = !Off; }

        // TrainController.AddCarInternal(Snapshot.Car, Dictionary<string, IPropertyValue>, int version, bool deferObservers) is private, returns the Car: it builds the car under the snapshot's id, ident, facing and properties, and with version 1 places it by the snapshot's location; RebuildCars calls it with (snapshot, properties, 1, true) after removing the old cars. TrainController.UpdateSets(HashSet<Car>) is private, void: on the host it joins each car to the neighbours within 3 m of its wheel bounds and sends the set changes; RebuildCars calls it after FirePendingKeyValueObservers. TrainController.RemoveCar(string) is public and sends RemoveCars; Car.Snapshot(SnapshotOption) returns a Snapshot.Car struct whose id, definitionIdentifier and roadNumber are public string fields; AddCars(List<Snapshot.Car>) is the host's message for clients (HandleAddCars does nothing on the host); Car.FirePendingKeyValueObservers() is public [load]
        // UI.Common.ModalAlertController.Present<T>(string, string, IEnumerable<(T, string)>, Action<T>) is public static (the game asks "Delete railroad?" the same way); CarPickable.HandleShowContextMenu(Car) is private static, void: it clears the shared ContextMenu, adds the game's buttons for the car and calls ContextMenu.Show(string) (public, void); ContextMenu.AddButton(ContextMenuQuadrant, string, Action) is public and the click runs the action and hides the menu; StateManager.IsHost is a public static bool [load]
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve()
        {
            _add = null; _updateSets = null;
            const BindingFlags priv = BindingFlags.NonPublic | BindingFlags.Instance, pub = BindingFlags.Public | BindingFlags.Instance;
            MethodInfo add = typeof(TrainController).GetMethod("AddCarInternal", priv, null, new[] { typeof(Snapshot.Car), typeof(Dictionary<string, IPropertyValue>), typeof(int), typeof(bool) }, null);
            if (add == null || add.ReturnType != typeof(Car)) return "TrainController.AddCarInternal";
            MethodInfo sets = typeof(TrainController).GetMethod("UpdateSets", priv, null, new[] { typeof(HashSet<Car>) }, null);
            if (sets == null || sets.ReturnType != typeof(void)) return "TrainController.UpdateSets";
            if (typeof(TrainController).GetMethod("RemoveCar", pub, null, new[] { typeof(string) }, null) == null) return "TrainController.RemoveCar";
            MethodInfo snap = typeof(Car).GetMethod("Snapshot", pub, null, new[] { typeof(Car.SnapshotOption) }, null);
            if (snap == null || snap.ReturnType != typeof(Snapshot.Car)) return "Car.Snapshot";
            foreach (string f in new[] { "id", "definitionIdentifier", "roadNumber" })
            {
                FieldInfo fi = typeof(Snapshot.Car).GetField(f, pub);
                if (fi == null || fi.FieldType != typeof(string)) return "Snapshot.Car." + f;
            }
            if (typeof(Car).GetMethod("FirePendingKeyValueObservers", pub, null, Type.EmptyTypes, null) == null) return "Car.FirePendingKeyValueObservers";
            if (typeof(AddCars).GetConstructor(new[] { typeof(List<Snapshot.Car>) }) == null) return "AddCars";
            MethodInfo handle = typeof(CarPickable).GetMethod("HandleShowContextMenu", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Car) }, null);
            if (handle == null || handle.ReturnType != typeof(void)) return "CarPickable.HandleShowContextMenu";
            MethodInfo show = typeof(UI.ContextMenu.ContextMenu).GetMethod("Show", pub, null, new[] { typeof(string) }, null);
            if (show == null || show.ReturnType != typeof(void)) return "ContextMenu.Show";
            if (typeof(UI.ContextMenu.ContextMenu).GetMethod("AddButton", pub, null, new[] { typeof(ContextMenuQuadrant), typeof(string), typeof(Action) }, null) == null) return "ContextMenu.AddButton";
            bool modal = false;
            foreach (MethodInfo mi in typeof(ModalAlertController).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (mi.Name == "Present" && mi.IsGenericMethodDefinition && mi.GetParameters().Length == 4 && mi.GetParameters()[0].ParameterType == typeof(string)) modal = true;
            if (!modal) return "ModalAlertController.Present";
            PropertyInfo host = typeof(StateManager).GetProperty("IsHost", BindingFlags.Public | BindingFlags.Static);
            if (host == null || host.PropertyType != typeof(bool)) return "StateManager.IsHost";
            _add = (Func<TrainController, Snapshot.Car, Dictionary<string, IPropertyValue>, int, bool, Car>)Delegate.CreateDelegate(typeof(Func<TrainController, Snapshot.Car, Dictionary<string, IPropertyValue>, int, bool, Car>), add);
            _updateSets = (Action<TrainController, HashSet<Car>>)Delegate.CreateDelegate(typeof(Action<TrainController, HashSet<Car>>), sets);
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony h)
        {
            string missing = Resolve();
            if (missing != null)
            {
                Off = true; Live = false;
                Main.Log?.Warning("Realistic Steam and Fuel Use: oil conversion is off on this game version (" + missing + " isn't as expected); the rest of the mod works");
                return;
            }
            Off = false;
            h.Patch(typeof(CarPickable).GetMethod("HandleShowContextMenu", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Car) }, null),
                    prefix: new HarmonyMethod(typeof(OilConvert), nameof(HandlePrefix)), finalizer: new HarmonyMethod(typeof(OilConvert), nameof(HandleFinalizer)));
            h.Patch(typeof(UI.ContextMenu.ContextMenu).GetMethod("Show", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string) }, null),
                    prefix: new HarmonyMethod(typeof(OilConvert), nameof(ShowPrefix)));
            Live = true;
        }

        private static void Failed(string what, Exception e)
        {
            _failures++;
            if (DebugLog.On) DebugLog.Event(Main.Id, "failed", "where", "convert", "what", what, "type", e.GetType().Name, "n", _failures);
            Main.WarnOnce("convert-" + what, "Realistic Steam and Fuel Use: " + what + " failed: " + PathClean.CleanText(e.Message));
            if (_failures >= 3 && Live) { Live = false; Main.WarnOnce("convert-down", "Realistic Steam and Fuel Use: oil conversion stands down until the next world load"); }
        }

        // ---- the menu ----

        // the master gate first in each (an unloaded mod's hooks stay on and do nothing, src/PatchOnce.cs): OilConvert.Live is the feature's own latch and is set again by ResetWorld at a world load
        internal static void HandlePrefix(Car car) { if (!Switch.Live) return; _menuCar = null; if (Live) _menuCar = car; }
        internal static void HandleFinalizer() { if (!Switch.Live) return; _menuCar = null; }

        internal static void ShowPrefix(UI.ContextMenu.ContextMenu __instance)
        {
            if (!Switch.Live) return;
            Car car = _menuCar;
            _menuCar = null;
            if (car == null || !Live || _failures >= 3) return;
            try { AddEntries(__instance, car); }
            catch (Exception e) { Failed("adding the conversion choice to the car menu", e); }
        }

        // The entry for an engine's right-click menu: nothing unless this is the host, the engine's model has a twin (or is one) and it stands on a repair track
        // that can overhaul. Every other condition is answered at the click, with a reason.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AddEntries(UI.ContextMenu.ContextMenu menu, Car car)
        {
            if (Off || !Live || !(car is SteamLocomotive) || !StateManager.IsHost) return;
            string model = car.DefinitionInfo?.Identifier;
            if (model == null) return;
            if (!OnOverhaulTrack(car)) return;
            string carId = car.id;
            bool toOil;
            string target = Target(model, out toOil);
            if (target != null && TryDefinition(target, out _))
            {
                AddButton(menu, OilTwin.Entry(toOil), () => AskSafe(carId));
                if (DebugLog.On) DebugLog.Event(Main.Id, "convert-menu", "car", carId, "model", model, "to", target);
            }
            SuperheatShop.AddEntry(menu, (SteamLocomotive)car);   // The same shop's other job, on any steam engine without a superheater
        }

        // The model a conversion goes to (a coal model to its oil twin, a twin to its stock model), and which way that is.
        private static string Target(string model, out bool toOil)
        {
            string stock = OilTwin.BaseOf(model);
            toOil = stock == null;
            return toOil ? OilTwin.TwinOf(model) : stock;
        }

        internal static void AddButton(UI.ContextMenu.ContextMenu menu, string title, Action click)
        {
            if (MenuSeam != null) MenuSeam(title, click); else Button(menu, title, click);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Button(UI.ContextMenu.ContextMenu menu, string title, Action click) => menu.AddButton(ContextMenuQuadrant.General, title, click);

        // The game's own test for a car at a repair track (RepairTrack.FindRepairTrackForCar, private) is: not in bardo, and some RepairTrack component of OpsController.Shared.AllIndustries has a trackSpans entry whose Contains(car.LocationA) is true; RepairTrack.canOverhaul is a public bool field (the shops that overhaul, set from the industry's data); the Passenger Classes refit reads the same
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool OnOverhaulTrack(Car car)
        {
            if (car.IsInBardo) return false;
            OpsController ops = OpsController.Shared;
            Industry[] all = ops == null ? null : ops.AllIndustries;
            if (all == null) return false;
            Location a = car.LocationA;
            for (int i = 0; i < all.Length; i++)
            {
                foreach (IndustryComponent component in all[i].Components)
                {
                    RepairTrack track = component as RepairTrack;
                    if (track == null || !track.canOverhaul) continue;
                    TrackSpan[] spans = component.trackSpans;
                    for (int j = 0; j < spans.Length; j++) if (spans[j].Contains(a)) return true;
                }
            }
            return false;
        }

        private static bool TryDefinition(string id, out TypedContainerItem<CarDefinition> info)
        {
            info = null;
            TrainController tc = TrainController.Shared;
            return tc != null && tc.ContentLibrary != null && tc.ContentLibrary.TryGetDefinitionInfo(id, out info) && info != null && info.Definition != null;
        }

        // ---- the gates ----

        private sealed class Plan
        {
            internal Car Engine, Tender;      // Tender is null for a tank engine
            internal string From, To, TenderFrom, TenderTo;
            internal bool ToOil;
            internal int Price, Fee, EngineSlot, TenderSlot;
            internal float CarryQty, CarryRelightLb, CarryRunLb; internal string CarryId; internal int CarrySlot = -1; internal bool CarryOnTender;   // the fuel the shop leaves in the new bunker or tank
        }

        // Every reason a conversion is refused, checked before the question and again at the yes (the window stays open while the game runs).
        // Null when it may go ahead; then plan holds the one fee both the balance check and the payment use.
        private static string Refuse(string carId, out Plan plan)
        {
            plan = null;
            TrainController tc = TrainController.Shared;
            if (Off || !Live || tc == null || !StateManager.IsHost) return "host";
            if (!tc.TryGetCarForId(carId, out Car car) || car == null) return "gone";
            SteamLocomotive loco = car as SteamLocomotive;
            string from = car.DefinitionInfo?.Identifier;
            if (loco == null || from == null) return "model";
            bool toOil;
            string to = Target(from, out toOil);
            if (to == null || !TryDefinition(from, out TypedContainerItem<CarDefinition> fromInfo) || !TryDefinition(to, out TypedContainerItem<CarDefinition> toInfo)) return "model";
            if (!OnOverhaulTrack(car)) return "track";
            if (!car.IsOwnedByPlayer) return "foreign";
            Car tender = null; string tFrom = null, tTo = null;
            TypedContainerItem<CarDefinition> tFromInfo = null, tToInfo = null;
            if (loco.hasTender)
            {
                tender = car.CoupledTo(car.EndToLogical(Car.End.R));
                if (tender == null || !tender.CarType.IsTender) return "tender";
                tFrom = tender.DefinitionInfo?.Identifier;
                if (tFrom == null) return "tender";
                tTo = toOil ? OilTwin.TwinOf(tFrom) : OilTwin.BaseOf(tFrom);
                if (tTo == null || !TryDefinition(tFrom, out tFromInfo) || !TryDefinition(tTo, out tToInfo)) return "tender";
                SteamLocomotiveDefinition toDef = toInfo.Definition as SteamLocomotiveDefinition;
                if (toDef == null || toDef.Tenders == null || !toDef.Tenders.ContainsKey(tTo)) return "tender";
            }
            if (!car.KeyValueObject[LeaseKey].IsNull || (tender != null && !tender.KeyValueObject[LeaseKey].IsNull)) return "leased";
            if (tender != null && !tender.IsOwnedByPlayer) return "foreign";
            if (!AtRest(car)) return "moving";
            if (!SameShape(fromInfo.Definition, toInfo.Definition) || (tender != null && !SameShape(tFromInfo.Definition, tToInfo.Definition))) return "shape";
            plan = new Plan
            {
                Engine = car, Tender = tender, From = from, To = to, TenderFrom = tFrom, TenderTo = tTo, ToOil = toOil, Price = fromInfo.Definition.BasePrice,
                EngineSlot = tender == null ? FuelSlot(fromInfo.Definition) : -1, TenderSlot = tender == null ? -1 : FuelSlot(tFromInfo.Definition),
            };
            plan.Fee = OilTwin.Labor(plan.Price, Main.Settings.convertLaborPercent, Main.Settings.convertLaborMinimum);
            Carry(plan, toOil ? toInfo : fromInfo, tender != null ? (toOil ? tToInfo : tFromInfo) : null, tender != null ? tToInfo.Definition : toInfo.Definition);
            if (!StateManager.Shared.CanAfford(plan.Fee)) return "money";
            return null;
        }

        // The fuel the shop leaves (OilTwin.CarryCoal has the rule and its working). Worked on the oil twin's boiler: `oilEngine` and `oilTender` are the oil
        // twin pair's definitions (null tender for a tank engine), `newCarrier` the definition of the car that holds the new fuel. Nothing is carried (and one warning
        // says so) if the figure can't be worked; the conversion itself goes ahead.
        // CarLoadInfo (Model.Ops) is a public struct with a public constructor (loadId, quantity, originId) and AsPropertyValue, the Dictionary {loadId, quantity} the game stores as the car property load.<slot>; LoadSlot.MaximumCapacity is the tank or bunker in the slot's units; CarDefinition.WeightEmpty is lb [load]
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Carry(Plan plan, TypedContainerItem<CarDefinition> oilEngine, TypedContainerItem<CarDefinition> oilTender, CarDefinition newCarrier)
        {
            try
            {
                int slot = FuelSlot(newCarrier);
                if (slot < 0) return;
                LoadSlot ls = newCarrier.LoadSlots[slot];
                var def = (SteamLocomotiveDefinition)oilEngine.Definition;
                Cfg c = Cfg.Now;
                Boiler b = Designs.BoilerOf(oilEngine.Identifier, oilEngine.Metadata, def, c.Tune, true, new List<double>(), out EngineSpec spec);
                bool sh = Steam.DefaultSuperheat(spec, def, oilEngine.Metadata?.Name, oilEngine.Metadata?.Description);
                double tons = (oilEngine.Definition.WeightEmpty + (oilTender == null ? 0 : oilTender.Definition.WeightEmpty)) / 2000.0;
                double coal = OilTwin.CarryCoal(b, c.OutMin, c.BankMin, tons, oilTender == null ? 1 : 2, sh, out double relight, out double run);
                float qty = plan.ToOil
                    ? OilTwin.CarryGal(coal, Oil.GalPerLbCoal(ls.RequiredLoadIdentifier, double.IsNaN(spec.Eff) ? Oil.Efficiency : spec.Eff), ls.MaximumCapacity)
                    : OilTwin.CarryLb(coal, ls.MaximumCapacity);
                if (!(qty > 0) || string.IsNullOrEmpty(ls.RequiredLoadIdentifier)) return;
                plan.CarryQty = qty; plan.CarryId = ls.RequiredLoadIdentifier; plan.CarrySlot = slot; plan.CarryOnTender = oilTender != null;
                plan.CarryRelightLb = (float)relight; plan.CarryRunLb = (float)run;
            }
            catch (Exception e) { Main.WarnOnce("convert-carry", "Realistic Steam and Fuel Use: the fuel a conversion leaves could not be worked out, so the tank starts empty: " + PathClean.CleanText(e.Message)); }
        }

        // The index of the slot that is not water: the fuel slot (the coal's, or the oil's).
        private static int FuelSlot(CarDefinition d)
        {
            for (int i = 0; i < d.LoadSlots.Count; i++) if (d.LoadSlots[i].RequiredLoadIdentifier != "rr/water") return i;
            return -1;
        }

        // The engine, its tender and everything coupled to them stand still.
        private static bool AtRest(Car car)
        {
            if (!Still(car)) return false;
            if (car.set == null) return true;
            foreach (Car c in car.EnumerateCoupled()) if (c != null && !Still(c)) return false;
            return true;
        }

        internal static bool Still(Car c) => c.IsStopped() && Math.Abs(c.velocity) < 0.01f;

        // The rebuild puts a car back by its length and wheel insets (TrainController.WheelBoundsFrontFromSnapshotLocation): a twin of another shape would
        // shift on the track and could come uncoupled, so only the same shape is converted (every twin is its stock car's clone, so every stock pair is).
        private static bool SameShape(CarDefinition a, CarDefinition b)
        {
            a.CalculateWheelInsets(out float af, out float ar);
            b.CalculateWheelInsets(out float bf, out float br);
            return a.Length == b.Length && af == bf && ar == br;
        }

        private static string RefuseText(string why, Plan plan)
        {
            switch (why)
            {
                case "track": return "Move it to a repair track that overhauls.";
                case "foreign": return "Only your own engines can be converted.";
                case "leased": return "A leased engine can't be converted.";
                case "moving": return "Stop the train first.";
                case "tender": return "Couple its own tender behind it first.";
                case "money": return "Not enough money: " + OilTwin.Money(plan == null ? 0 : plan.Fee) + ".";
                case "host": return null;
                default: return "This engine can't be converted.";
            }
        }

        private static void Refused(string carId, string why, Plan plan)
        {
            if (DebugLog.On) DebugLog.Event(Main.Id, "convert-refused", "car", carId, "why", why, "fee", plan == null ? -1 : plan.Fee);
            if (why == "shape") Main.WarnOnce("convert-shape", "Realistic Steam and Fuel Use: an oil twin is not the shape of its stock car, so it is not converted");
            string text = RefuseText(why, plan);
            if (text != null) Note(text);
        }

        // UI.Common.Toast.Present(string, ToastPosition) is public static: a short line on the screen of this player only; StateManager.CanAfford(int) is public (true in sandbox); ApplyToBalance(int, Ledger.Category, EntityReference?, string, int, bool) is public, host only, and writes one ledger line (Ledger.Category.Equipment is what a purchase uses)
        internal static void Note(string text)
        {
            if (NoteSeam != null) NoteSeam(text); else Toast(text);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Toast(string text) => UI.Common.Toast.Present(text);

        // ---- the question and the yes ----

        internal static void AskSafe(string carId)
        {
            try { Ask(carId); }
            catch (Exception e) { Failed("asking about a conversion", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Ask(string carId)
        {
            string why = Refuse(carId, out Plan plan);
            if (why != null) { Refused(carId, why, plan); return; }
            string text = OilTwin.Question(plan.Engine.DisplayName, plan.ToOil, plan.Fee);
            if (DebugLog.On) DebugLog.Event(Main.Id, "convert-ask", "car", carId, "from", plan.From, "to", plan.To, "fee", plan.Fee);
            Action yes = () => DoSafe(carId);
            if (ConfirmSeam != null) ConfirmSeam(text, yes);
            else Present(text, yes, () => { if (DebugLog.On) DebugLog.Event(Main.Id, "convert-cancel", "car", carId); });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Present(string text, Action yes, Action no)
        {
            ModalAlertController.Present("Convert engine?", text, new[] { (true, "Convert"), (false, "Cancel") }, confirmed => { if (confirmed) yes(); else no(); });
        }

        internal static void DoSafe(string carId)
        {
            try { Do(carId); }
            catch (Exception e) { Failed("a conversion", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Do(string carId)
        {
            string why = Refuse(carId, out Plan plan);
            if (why != null) { Refused(carId, why, plan); return; }
            string name = plan.Engine.DisplayName;
            if (!Swap(plan)) return;
            bool paid = true;
            try { if (plan.Fee != 0) StateManager.Shared.ApplyToBalance(-plan.Fee, Game.History.Ledger.Category.Equipment, null, OilTwin.Memo(name, plan.ToOil)); }
            catch (Exception e) { paid = false; Main.WarnOnce("convert-pay", "Realistic Steam and Fuel Use: the engine was converted but the fee could not be charged: " + PathClean.CleanText(e.Message)); }
            if (DebugLog.On) DebugLog.Event(Main.Id, "convert", "car", carId, "from", plan.From, "to", plan.To, "toOil", plan.ToOil, "tender", plan.TenderTo ?? "-", "price", plan.Price, "percent", Main.Settings.convertLaborPercent, "minimum", Main.Settings.convertLaborMinimum, "fee", plan.Fee, "paid", paid, "carry", plan.CarryQty, "carryId", plan.CarryId ?? "-", "carryRelightCoalLb", Math.Round(plan.CarryRelightLb), "carryRunCoalLb", Math.Round(plan.CarryRunLb, 1), "clients", Multiplayer.IsClientActive);
        }

        // ---- the swap ----

        // Car.air holds the three reservoirs (BrakeLine, BrakeReservoir, BrakeCylinder) whose public float Pressure is not in the car's properties (TrainController.FillAir sets them the same way); the switch lists are read with SwitchListController.PopulateSnapshot(ref Snapshot) (crew id to entries of car ids) and written with SetSwitchListCarIds(crew, ids, send); removing a car takes it off every list; TrainController.SelectedCar can be set; Car.CoupledTo(LogicalEnd) is the neighbour at an end, Car.EndToLogical(End) is public, SteamLocomotive.hasTender is a public field, the tender is the car at the engine's physical R end whose CarType.IsTender (SteamLocomotive.TryGetTender, internal); the fuel slot's load is the car property "load.<slot>" and a slot with none reads empty
        private sealed class One
        {
            internal Car Car; internal string Id, To; internal int Slot;
            internal Snapshot.Car Original, Twin; internal Dictionary<string, IPropertyValue> Props, TwinProps;
            internal float Line, Reservoir, Cylinder; internal string NearA, NearB; internal Car Now;
        }

        private static One Take(Car car, string to, int slot, float put, string putId, int putSlot)
        {
            var o = new One { Car = car, Id = car.id, To = to, Slot = slot };
            o.Original = car.Snapshot();
            o.Props = PropertyValueConverter.RuntimeToSnapshot(car.KeyValueObject.Dictionary);
            o.Line = car.air.BrakeLine.Pressure; o.Reservoir = car.air.BrakeReservoir.Pressure; o.Cylinder = car.air.BrakeCylinder.Pressure;
            o.NearA = Near(car, Car.LogicalEnd.A); o.NearB = Near(car, Car.LogicalEnd.B);
            o.Twin = o.Original; o.Twin.definitionIdentifier = to;
            // the fuel slot of the car that carries it loses its load (the coal in the bunker, or the oil in the tank; the water stays) ...
            o.TwinProps = new Dictionary<string, IPropertyValue>(o.Props);
            if (slot >= 0) o.TwinProps.Remove("load." + slot);
            // ... and then holds the fuel the shop leaves, the new fuel's own load (id, quantity) as the game writes one (CarLoadInfo.AsPropertyValue)
            if (put > 0 && putSlot >= 0) o.TwinProps["load." + putSlot] = PropertyValueConverter.RuntimeToSnapshot(new CarLoadInfo(putId, put).AsPropertyValue);
            return o;
        }

        private static string Near(Car c, Car.LogicalEnd end)
        {
            try { Car n = c.set == null ? null : c.CoupledTo(end); return n == null ? null : n.id; } catch (Exception) { return null; }
        }

        // The cars are rebuilt as their twins. True when the twins stand where the cars stood. False when the game would not build them: the cars are then back as
        // they were (or, if the game would not take even that, a warning says so) and nothing may be charged.
        private static bool Swap(Plan plan)
        {
            TrainController tc = TrainController.Shared;
            bool onTender = plan.CarryOnTender;
            var list = new List<One> { Take(plan.Engine, plan.To, plan.EngineSlot, onTender ? 0f : plan.CarryQty, plan.CarryId, plan.CarrySlot) };
            if (plan.Tender != null) list.Add(Take(plan.Tender, plan.TenderTo, plan.TenderSlot, onTender ? plan.CarryQty : 0f, plan.CarryId, plan.CarrySlot));
            var ids = new HashSet<string>(); foreach (One o in list) ids.Add(o.Id);
            Dictionary<string, List<string>> lists = ListsWith(ids);
            bool selected = ReferenceEquals(tc.SelectedCar, plan.Engine);
            string failType = null, failText = null;
            bool restored = false;
            // Three transactions, never one (a multiplayer log showed KeyNotFoundException in HostManager.UpdateSnapshotCarsUsingCarSet, then "Snapshot contains 1 car ids but update has 2" every 5 s):
            // ClientManager.TransactionCommit moves the FIRST AddCars of a transaction to the front, ahead of the RemoveCars, so the host removed the engine it had just been told to add and
            // then met a car set naming it. The removals commit alone, then the adds, then (only on a failure) the put-back.
            using (StateManager.TransactionScope())
            {
                foreach (One o in list) tc.RemoveCar(o.Id);
            }
            foreach (One o in list)
                if (tc.TryGetCarForId(o.Id, out _))
                {   // the game kept a car (the message was refused): put back what was removed, nothing happened
                    using (StateManager.TransactionScope())
                    {
                        foreach (One p in list) if (!tc.TryGetCarForId(p.Id, out _)) { try { p.Now = Place(tc, p.Original, p.Props); } catch (Exception) { } }
                    }
                    if (DebugLog.On) DebugLog.Event(Main.Id, "convert-failed", "car", plan.Engine.id, "to", plan.To, "type", "not-removed", "restored", true);
                    Main.WarnOnce("convert-remove", "Realistic Steam and Fuel Use: the game would not take the engine off the track for its conversion; nothing was changed or charged");
                    return false;
                }
            using (StateManager.TransactionScope())
            {
                try
                {
                    var built = new List<Car>();
                    foreach (One o in list)
                    {
                        o.Now = Place(tc, o.Twin, o.TwinProps);
                        if (o.Now == null || o.Now.id != o.Id || o.Now.DefinitionInfo == null || o.Now.DefinitionInfo.Identifier != o.To) throw new InvalidOperationException("the game built another car than the one asked for");
                        built.Add(o.Now);
                    }
                }
                catch (Exception e)
                {
                    failType = e.GetType().Name; failText = PathClean.CleanText(e.Message);
                }
            }
            if (failType != null)
            {
                restored = true;
                // The put-back is split like the removal and the build: the half-built twins come off in a scope of their own, and each original goes back in another (the same multiplayer rule as above:
                // one transaction must not remove and add one id). A null scope is no client connected (StateManager.TransactionScope returns null then).
                IDisposable drop = StateManager.TransactionScope();
                try
                {
                    foreach (One o in list)
                    {
                        o.Now = null;
                        try { if (tc.TryGetCarForId(o.Id, out _)) tc.RemoveCar(o.Id); }      // a half-built twin
                        catch (Exception) { }
                    }
                }
                finally { drop?.Dispose(); }
                foreach (One o in list)
                {
                    try
                    {
                        try { o.Now = PlaceAlone(tc, o.Original, o.Props); }
                        catch (Exception)
                        {   // the road number may still be held by the half-built twin: the car comes back under a new one
                            IDisposable again = StateManager.TransactionScope();
                            try { if (tc.TryGetCarForId(o.Id, out _)) tc.RemoveCar(o.Id); }
                            finally { again?.Dispose(); }
                            Snapshot.Car renumbered = o.Original; renumbered.roadNumber = null;
                            o.Now = PlaceAlone(tc, renumbered, o.Props);
                        }
                    }
                    catch (Exception) { }
                    if (o.Now == null) restored = false;
                }
            }
            foreach (One o in list)
            {
                if (o.Now == null) continue;
                try
                {
                    o.Now.air.BrakeLine.Pressure = o.Line; o.Now.air.BrakeReservoir.Pressure = o.Reservoir; o.Now.air.BrakeCylinder.Pressure = o.Cylinder;
                }
                catch (Exception e) { Main.WarnOnce("convert-after", "Realistic Steam and Fuel Use: a converted car's air could not be put back: " + PathClean.CleanText(e.Message)); }
            }
            Car engineNow = list[0].Now;
            if (engineNow != null)
            {
                try
                {
                    if (lists != null) foreach (KeyValuePair<string, List<string>> l in lists) OpsController.Shared.SwitchListController.SetSwitchListCarIds(l.Key, l.Value, true);
                    if (selected) tc.SelectedCar = engineNow;
                    if (failType == null) ClearBed(engineNow);
                }
                catch (Exception e) { Main.WarnOnce("convert-after2", "Realistic Steam and Fuel Use: the converted engine's switch list entry, selection or coal bed could not be put right: " + PathClean.CleanText(e.Message)); }
            }
            if (failType != null)
            {
                _failures++;
                if (DebugLog.On) DebugLog.Event(Main.Id, "convert-failed", "car", plan.Engine.id, "to", plan.To, "type", failType, "restored", restored);
                Main.WarnOnce("convert-build", restored
                    ? "Realistic Steam and Fuel Use: the game would not build the converted engine, so it was put back as it was and nothing was charged: " + failText
                    : "Realistic Steam and Fuel Use: the game would not build the converted engine and would not put the old one back; nothing was charged, load your last save: " + failText);
                if (_failures >= 3 && Live) { Live = false; Main.WarnOnce("convert-down", "Realistic Steam and Fuel Use: oil conversion stands down until the next world load"); }
                Note(restored ? "The conversion failed. The engine is as it was." : "The conversion failed.");
                return false;
            }
            Watch(list);
            return true;
        }

        // The game rejoins the rebuilt cars through its end-gear flags, which a car just built may not hold the moment it is placed, so the train is looked at again about a
        // second later (seconds of real time, the game paused or not), never in the swap itself (an engine converted with only its own tender warned "did not
        // rejoin" at once, with nothing wrong). Gamecheck sets DeferSeam to run it at once.
#pragma warning disable CS0649   // set by tools/gamecheck by reflection, never by the mod
        internal static Action<Action> DeferSeam;
#pragma warning restore CS0649
        internal const float RejoinDelay = 1.5f;

        private static void Watch(List<One> list)
        {
            var seen = new List<(string Id, string NearA, string NearB)>();
            var remap = new Dictionary<string, string>();
            foreach (One o in list)
            {
                seen.Add((o.Id, o.NearA, o.NearB));
                if (o.Now != null) remap[o.Id] = o.Now.id;
            }
            Action check = () =>
            {
                try { Verify(seen, remap); }
                catch (Exception e) { Failed("checking that a converted engine rejoined its train", e); }
            };
            if (DeferSeam != null) { DeferSeam(check); return; }
            try { TrainController.Shared.StartCoroutine(Later(check)); }
            catch (Exception) { /* no coroutine: no check, and no false warning */ }
        }

        private static IEnumerator Later(Action check)
        {
            yield return new WaitForSecondsRealtime(RejoinDelay);
            check();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Verify(List<(string Id, string NearA, string NearB)> seen, Dictionary<string, string> remap)
        {
            TrainController tc = TrainController.Shared;
            if (tc == null) return;
            bool whole = true;
            foreach (var s in seen)
            {
                if (!remap.TryGetValue(s.Id, out string id) || !tc.TryGetCarForId(id, out Car now) || now == null) return;   // the car is gone (sold, converted again): nothing to say
                whole &= Rejoined(s.NearA, Near(now, Car.LogicalEnd.A), remap) && Rejoined(s.NearB, Near(now, Car.LogicalEnd.B), remap);
            }
            if (DebugLog.On) DebugLog.Event(Main.Id, "convert-train", "cars", string.Join(",", remap.Values), "train", whole ? "kept" : "parted");
            if (!whole) Main.WarnOnce("convert-parted", "Realistic Steam and Fuel Use: a converted engine did not rejoin its train; couple it again");
        }

        // A neighbour the car had must be there still (a car rebuilt in the same swap by its new id); one it had none at, any is fine.
        internal static bool Rejoined(string before, string after, Dictionary<string, string> remap)
        {
            if (before == null) return true;
            string want; if (!remap.TryGetValue(before, out want)) want = before;
            return after == want;
        }

        // The coal bed of the saved fire (and the tender-dry stamp) belongs to the fuel that burned it: a converted engine starts with none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ClearBed(Car car)
        {
            if (State.Read(car.KeyValueObject) == null) return;
            State.Write(car.KeyValueObject, d => { d.Remove("fw"); d.Remove("fw0"); d.Remove("ob"); d.Remove("dry"); });
        }

        // Place in a transaction of its own (the put-back: the removal of the half-built twin has committed already)
        private static Car PlaceAlone(TrainController tc, Snapshot.Car snapshot, Dictionary<string, IPropertyValue> props)
        {
            IDisposable scope = StateManager.TransactionScope();
            try { return Place(tc, snapshot, props); }
            finally { scope?.Dispose(); }
        }

        // One car onto the track from a snapshot, the way RebuildCars does it, with the clients told in the order they need: the car first
        // (AddCars), then its properties (the deferred observers are what send them), then the train it belongs to.
        private static Car Place(TrainController tc, Snapshot.Car snapshot, Dictionary<string, IPropertyValue> props)
        {
            Car car = _add(tc, snapshot, props, 1, true);
            if (Multiplayer.IsClientActive) StateManager.ApplyLocal(new AddCars(new List<Snapshot.Car> { car.Snapshot() }));
            car.FirePendingKeyValueObservers();
            _updateSets(tc, new HashSet<Car> { car });
            return car;
        }

        // The switch lists any of the cars is on: crew id to that list's car ids in their order. Null when they are on none.
        private static Dictionary<string, List<string>> ListsWith(HashSet<string> carIds)
        {
            OpsController ops = OpsController.Shared;
            SwitchListController lists = ops == null ? null : ops.SwitchListController;
            if (lists == null) return null;
            Snapshot snapshot = default(Snapshot);
            lists.PopulateSnapshot(ref snapshot);
            if (snapshot.SwitchLists == null) return null;
            Dictionary<string, List<string>> found = null;
            foreach (KeyValuePair<string, SwitchList> kv in snapshot.SwitchLists)
            {
                List<SwitchList.Entry> entries = kv.Value.Entries;
                if (entries == null) continue;
                bool has = false;
                foreach (SwitchList.Entry entry in entries) if (carIds.Contains(entry.CarId)) { has = true; break; }
                if (!has) continue;
                var idList = new List<string>(entries.Count);
                foreach (SwitchList.Entry entry in entries) idList.Add(entry.CarId);
                (found ?? (found = new Dictionary<string, List<string>>()))[kv.Key] = idList;
            }
            return found;
        }
    }
}
