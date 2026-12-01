using System;
using System.Runtime.CompilerServices;
using Game.State;
using KeyValue.Runtime;
using Model;
using UI.Common;

namespace RealisticFuelUse
{
    // Adding a superheater (0.5.5): a steam engine without one, standing on a repair track that can overhaul, is fitted with one for a fee. It is not a twin swap: the
    // job writes the car's own Bool "shf" in this mod's state dictionary (State.ReadFitted), which the game's rebuild copies like every other property, so it survives
    // an oil conversion both ways. Steam.Fitted and Steam.Superheated are the only readers. Add only: nothing takes it off. Host only, like the money.
    //
    // It rides the oil conversion's menu hook and its helpers (OilConvert.AddEntries calls AddEntry, after the same repair-track test), so it is on when that is. Its own
    // failures are warned once and never stand the conversion down. This class names game types in its fields, so it is reached through NoInlining trampolines inside a try.
    internal static class SuperheatShop
    {
        // The superheater mark is a property of the car in this mod's own state key, copied with the others when the game rebuilds a car (TrainController.RebuildCars snapshots PropertyValueConverter.RuntimeToSnapshot(car.KeyValueObject.Dictionary)); Car.IsOwnedByPlayer is KeyValueObject["owned"]; the price is CarDefinition.BasePrice (EquipmentPricing.PriceFor, else the authored one).
        internal static void AddEntry(UI.ContextMenu.ContextMenu menu, SteamLocomotive loco)
        {
            try { Offer(menu, loco); }
            catch (Exception e) { Failed("adding the superheater choice to the car menu", e); }
        }

        // Offered on a steam engine that has no superheater, and absent on one that has (the definition's own or the shop's). Every other condition is answered at the click.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Offer(UI.ContextMenu.ContextMenu menu, SteamLocomotive loco)
        {
            if (Steam.Fitted(loco, Steam.Find(loco))) return;
            string carId = loco.id;
            OilConvert.AddButton(menu, Superheater.Entry, () => AskSafe(carId));
            if (DebugLog.On) DebugLog.Event(Main.Id, "superheater-menu", "car", carId, "model", loco.DefinitionInfo?.Identifier);
        }

        private static void Failed(string what, Exception e) =>
            Main.WarnOnce("superheater-" + what, "Realistic Steam and Fuel Use: " + what + " failed: " + PathClean.CleanText(e.Message));

        // Every reason it is refused, checked before the question and again at the yes (the window stays open while the game runs).
        // Null when it may go ahead; then fee is the one figure the balance check and the payment both use.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Refuse(string carId, out int fee, out SteamLocomotive loco)
        {
            fee = 0; loco = null;
            TrainController tc = TrainController.Shared;
            if (OilConvert.Off || !OilConvert.Live || tc == null || !StateManager.IsHost) return "host";
            if (!tc.TryGetCarForId(carId, out Car car) || car == null) return "gone";
            loco = car as SteamLocomotive;
            if (loco == null || car.DefinitionInfo == null || car.DefinitionInfo.Definition == null) return "model";
            if (Steam.Fitted(loco, Steam.Find(loco))) return "fitted";
            if (!OilConvert.OnOverhaulTrack(car)) return "track";
            if (!car.IsOwnedByPlayer) return "foreign";
            if (!car.KeyValueObject[OilConvert.LeaseKey].IsNull) return "leased";
            if (!OilConvert.Still(car)) return "moving";
            if (!Cfg.Now.Honest) return "honest";
            fee = Superheater.Fee(car.DefinitionInfo.Definition.BasePrice, Main.Settings.superheaterFeePercent, Main.Settings.superheaterFeeMinimum);
            if (!StateManager.Shared.CanAfford(fee)) return "money";
            return null;
        }

        private static string RefuseText(string why, int fee)
        {
            switch (why)
            {
                case "fitted": return "It already has a superheater.";
                case "track": return "Move it to a repair track that overhauls.";
                case "foreign": return "Only your own engines can have one fitted.";
                case "leased": return "A leased engine can't have one fitted.";
                case "moving": return "Stop the engine first.";
                case "honest": return "Turn on Honest steam rates first.";
                case "money": return "Not enough money: " + OilTwin.Money(fee) + ".";
                case "host": return null;
                default: return "This engine can't have one fitted.";
            }
        }

        private static void Refused(string carId, string why, int fee)
        {
            if (DebugLog.On) DebugLog.Event(Main.Id, "superheater-refused", "car", carId, "why", why, "fee", fee);
            string text = RefuseText(why, fee);
            if (text != null) OilConvert.Note(text);
        }

        internal static void AskSafe(string carId)
        {
            try { Ask(carId); }
            catch (Exception e) { Failed("asking about a superheater", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Ask(string carId)
        {
            string why = Refuse(carId, out int fee, out SteamLocomotive loco);
            if (why != null) { Refused(carId, why, fee); return; }
            string text = Superheater.Question(loco.DisplayName, fee);
            if (DebugLog.On) DebugLog.Event(Main.Id, "superheater-ask", "car", carId, "fee", fee);
            Action yes = () => DoSafe(carId);
            if (OilConvert.ConfirmSeam != null) OilConvert.ConfirmSeam(text, yes);
            else Present(text, yes);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Present(string text, Action yes) =>
            ModalAlertController.Present("Add superheater?", text, new[] { (true, "Add"), (false, "Cancel") }, confirmed => { if (confirmed) yes(); });

        internal static void DoSafe(string carId)
        {
            try { Do(carId); }
            catch (Exception e) { Failed("adding a superheater", e); }
        }

        // Fitted first, paid after: a write that fails charges nothing, a payment that fails is warned (the superheater stands).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Do(string carId)
        {
            string why = Refuse(carId, out int fee, out SteamLocomotive loco);
            if (why != null) { Refused(carId, why, fee); return; }
            string name = loco.DisplayName;
            State.Write(loco.KeyValueObject, d => d["shf"] = Value.Bool(true));
            try { if (fee != 0) StateManager.Shared.ApplyToBalance(-fee, Game.History.Ledger.Category.Equipment, null, Superheater.Memo(name)); }
            catch (Exception e) { Main.WarnOnce("superheater-pay", "Realistic Steam and Fuel Use: the superheater was fitted but the fee could not be charged: " + PathClean.CleanText(e.Message)); }
            if (DebugLog.On) DebugLog.Event(Main.Id, "superheater", "car", carId, "model", loco.DefinitionInfo?.Identifier, "fee", fee, "percent", Main.Settings.superheaterFeePercent, "minimum", Main.Settings.superheaterFeeMinimum);
        }
    }
}
