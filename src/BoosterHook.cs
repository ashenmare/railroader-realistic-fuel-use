using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.State;
using HarmonyLib;
using KeyValue.Runtime;
using Model;
using Model.Definition.Data;
using Model.Physics;
using UI.Common;

namespace RealisticFuelUse
{
    // The trailing truck booster (Booster, Logic.cs), bought for one engine and taken off again in the engine's own Fire tab.
    //
    // THE FLAG: the engine's own key-value data, the Bool "bst" in this mod's state dictionary (State.ReadBooster), written by the host alone (a "_" key), saved with the car and
    // sent to every player as the game sends every car property. Every machine reads it. Nothing swaps the car and nothing is kept in a file of the mod's own.
    //
    // THE PULL: the booster drives the trailing truck's rear axle, not the drivers, so it must not slip them and their slip must not take it away. The game adds each engine set's
    // pull after its wheels' slip check into one private field, the pull the train's physics reads, in BaseLocomotive.UpdateTractiveEffortWheelState. A postfix
    // on that method adds the booster's pull to the field, after the slip step, with the sign of a forward reverser (the booster is only ever in with the reverser forward).
    // BaseLocomotive.UpdateTractiveEffortWheelState is private, void, takes nothing; it sums each set's DriverWheelState.UpdateWheelslip result into
    // the private float _tractiveEffort (:628-631), whose sign is the reverser's and which TractiveEffort returns; the train's physics reads that
    //, after FixedUpdate has run it. The pull before the slip step, SteamEngine.tractiveEffort, is read
    // only for the engine's NormalizedTractiveEffort and this mod's own steam, never added to the train again, so the booster is in neither. The car's velocity is
    // positive the way a forward reverser pulls: the wheels follow it and a positive pull turns them forward.
    // The pull also follows the game's own three multipliers on an engine's pull: the game's multiplier, the condition curve (the engine's state of repair
    // stands for its booster too) and the fade to nothing between the engine's top speed and one mph over it (it never reaches a booster of an engine whose top speed is over 36 mph).
    //
    // THE STATE: cut in or out (Booster.Next) from the car's velocity, the regulator and the reverser, which every machine has, and the flag. Each machine keeps its last look; a machine
    // with no last look (a save loaded, a player joining, the booster just bought) decides by the same rule, so a host and a client that joins agree.
    //
    // BUYING: the host's action, as the house's other host-only purchases are (the money and client gates of the shop's superheater, SuperheatShop): a player-owned engine, not leased,
    // standing still, the money there. A client sees the row and a greyed button.
    internal static class BoosterHook
    {
        internal static bool On;                     // the patch is on
        internal static MethodInfo TargetM;          // the game's method, when found
        private const int MaxFailures = 5;
        private static int _failures;
        internal static string PostfixName = nameof(After);   // the gate points it at nothing to prove a patch that cannot go on is taken off again

        // whether the booster pulls in this world: the patch on, the mod live, the switch on (the host's value on a client, Cfg)
        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Cfg.Now.Booster;

        // whether this engine's booster is pulling in this world (what the feed's "booster" says): the hook live, a booster figure for the engine and the booster bought
        internal static bool InUse(SteamLocomotive loco, Rec r) => Live && r != null && r.BoostCan && State.ReadBooster(loco.KeyValueObject);

        // ---- the postfix ----

        private static void After(BaseLocomotive __instance, ref float ____tractiveEffort, Model.Config ___Config)
        {
            if (!Live) return;
            try
            {
                if (!(__instance is SteamLocomotive loco)) return;
                Rec r = Steam.Find(loco);
                if (r == null || !r.BoostCan) return;
                float add = Step(loco, r, State.ReadBooster(loco.KeyValueObject), ___Config);
                if (add != 0f) ____tractiveEffort += add;
            }
            catch (Exception e) { Failed("the booster's pull", e); }
        }

        // One physics step of an engine that may have a booster: cut in or out, and the pull it adds (lb). Not fitted: out, no last look kept.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Step(SteamLocomotive loco, Rec r, bool fitted, Model.Config cfg)
        {
            SteamEngine eng = loco.engine;
            bool was = r.BoostIn;
            float mps = loco.velocity;
            bool now = fitted && Booster.Next(was, r.BoostKnown, mps, eng.regulator, eng.reverser);
            r.BoostKnown = fitted;
            r.BoostIn = now;
            double mph = Math.Abs(mps) * 2.23694;
            double pull = 0.0;
            if (now && eng.HasWaterAndCoal)
            {
                pull = Booster.Pull(r.BoostLb, r.BoostLimit, mph, PressureShare(loco, r), eng.regulator);
                pull *= Car.TractiveForceMultiplier * Condition(loco, cfg) * Fade(mph, loco.maxSpeedMph);
            }
            r.BoostPull = pull;
            if (DebugLog.On && now != was) Dbg.BoosterCut(loco.id, now, mph, pull, now ? SteamOf(r, mph, PressureShare(loco, r), eng.regulator) : 0.0, eng.regulator, eng.reverser);
            return (float)pull;
        }

        // the boiler's pressure over its most: this mod's own once-a-second figure (every machine: a client's is the host's published boiler), else the game's own fields
        private static double PressureShare(SteamLocomotive loco, Rec r)
        {
            if (!double.IsNaN(r.PfNow)) return r.PfNow;
            SteamEngine eng = loco.engine;
            return eng.maximumBoilerPressure > 0f ? eng.pressure / eng.maximumBoilerPressure : 0.0;
        }

        // the game's condition curve at the car's condition (Config.tractiveEffortMultForCondition), 1 when the game has none
        private static float Condition(SteamLocomotive loco, Model.Config cfg)
        {
            if ((object)cfg == null || (object)cfg.tractiveEffortMultForCondition == null) return 1f;
            return cfg.tractiveEffortMultForCondition.Evaluate(loco.Condition);
        }

        // the game's fade over the engine's top speed, worked on the train's speed
        internal static double Fade(double mph, double top)
        {
            double x = mph - top;
            return x <= 0.0 ? 1.0 : (x >= 1.0 ? 0.0 : 1.0 - x);
        }

        private static double SteamOf(Rec r, double mph, double pf, double regulator) => Booster.SteamLbH(r.BoostLb, r.BoostLimit, mph, pf, regulator);

        // Host, once a second (Steam.Draws): the booster's steam, lb an hour, while it is cut in and the engine has steam; 0 otherwise
        internal static double SteamLbH(SteamLocomotive loco, Rec r)
        {
            if (!Live || !r.BoostCan || !r.BoostIn || !loco.engine.HasWaterAndCoal) return 0.0;
            return SteamOf(r, Math.Abs(loco.velocity) * 2.23694, PressureShare(loco, r), loco.engine.regulator);
        }

        // ---- once per record (Steam.Make) ----

        // Whether the engine may have a booster (Booster.Offered: a trailing truck on its definition's wheelsets and a sourced figure in the table), its size and its axle's limit.
        // SteamLocomotiveDefinition.Wheelsets runs front to rear, the game's own check warns otherwise, and MainDriverIndex names the
        // drivers; WheelsetDefinition.Diameter is meters, x 39.37008 for inches; an articulated
        // engine is an ArticulatedSteamLocomotiveDefinition. CarDefinition.WeightEmpty is the engine alone (the B-65's 447,200 lb is the sheet's "total weight of engine") and
        // WeightOnDrivers the drivers'. The rated starting pull is the engine's MaximumTractiveEffort.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Setup(SteamLocomotive loco, Rec r, EngineSpec spec)
        {
            try { Fit(loco, r, spec); }
            catch (Exception e) { r.BoostCan = false; Main.WarnOnce("fail-booster-setup", "Realistic Steam and Fuel Use: an engine's booster figures failed, so it can't have one (logged once): " + PathClean.CleanText(e.Message)); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Fit(SteamLocomotive loco, Rec r, EngineSpec spec)
        {
            SteamLocomotiveDefinition def = loco.LocoDefinition;
            var w = def.Wheelsets;
            float[] d = new float[w == null ? 0 : w.Count];
            for (int i = 0; i < d.Length; i++) d[i] = w[i] == null ? 0f : w[i].Diameter;
            r.BoostCan = Booster.Offered(def is ArticulatedSteamLocomotiveDefinition, d, def.MainDriverIndex, spec.BoosterLb, spec.BoosterAxleLb);
            if (!r.BoostCan)
            {
                // A flag on an engine with no sourced booster (a test, an edited save) is ignored: no pull, no row. It is left as it is.
                if (State.ReadBooster(loco.KeyValueObject)) Main.WarnOnce("booster-stray-" + loco.id, "Realistic Steam and Fuel Use: " + loco.DisplayName + " carries a booster flag but has no published booster figure, so it is ignored (the flag is left as it is).");
                return;
            }
            r.BoostLb = spec.BoosterLb;
            r.BoostAxle = spec.BoosterAxleLb;
            r.BoostLimit = Booster.Limit(r.BoostAxle);
            if (DebugLog.On) Dbg.BoosterRecord(loco.id, r.DefId, r.BoostLb, loco.engine.MaximumTractiveEffort, r.BoostAxle, def.WeightEmpty, def.WeightOnDrivers, r.BoostLimit);
        }

        // ---- the row and the purchase (the Fire tab, CarUi) ----

        // whether the engine's row shows: the switch on (the host's) and the engine one that may have a booster
        internal static bool Shows(SteamLocomotive loco)
        {
            if (!Live) return false;
            Rec r = Steam.Find(loco);
            return r != null && r.BoostCan;
        }

        internal static bool Fitted(SteamLocomotive loco) => State.ReadBooster(loco.KeyValueObject);

        // its price on this engine now: the definition's price (EquipmentPricing's, else the authored one) and the host's setting
        internal static int PriceOf(SteamLocomotive loco) => Booster.Price(loco.DefinitionInfo?.Definition?.BasePrice ?? 0, Cfg.Now.BoosterPct);

        // "Cut in, 9,780 lb" / "Fitted, cut out" / "None": the row's text, every machine (the state is each machine's own, the same rule on the same values)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string RowText(SteamLocomotive loco)
        {
            if (!Fitted(loco)) return "None";
            Rec r = Steam.Find(loco);
            if (r == null || !r.BoostIn) return "Fitted, cut out";
            double lb = Math.Round(r.BoostPull / 10.0) * 10.0;
            return lb > 0 ? "Cut in, " + Units.Pull(lb, NF.WholeUp, "", true, NF.OneUp) : "Cut in";
        }

        // Every reason a buy (fit true) or a removal is refused, checked before the question and again at the yes. Null when it may go ahead; then fee is the one figure the balance
        // check and the payment both use (0 for a removal: it refunds nothing).
        // StateManager.IsHost, CanAfford(int) and ApplyToBalance(int, Ledger.Category, EntityReference?, string, ...) as the shop's superheater uses them; Car.IsOwnedByPlayer
        //; the lease mark of Used Equipment read as the oil conversion reads it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Refuse(string carId, bool fit, out int fee, out SteamLocomotive loco)
        {
            fee = 0; loco = null;
            TrainController tc = TrainController.Shared;
            if (!Live || tc == null || !StateManager.IsHost) return "host";
            if (!tc.TryGetCarForId(carId, out Car car) || car == null) return "gone";
            loco = car as SteamLocomotive;
            if (loco == null || car.DefinitionInfo == null || car.DefinitionInfo.Definition == null) return "model";
            Rec r = Steam.Find(loco);
            if (r == null || !r.BoostCan) return "model";
            if (Fitted(loco) == fit) return fit ? "fitted" : "none";
            if (!car.IsOwnedByPlayer) return "foreign";
            if (!car.KeyValueObject[OilConvert.LeaseKey].IsNull) return "leased";
            if (!OilConvert.Still(car)) return "moving";
            if (!fit) return null;
            fee = PriceOf(loco);
            if (!StateManager.Shared.CanAfford(fee)) return "money";
            return null;
        }

        internal static string RefuseText(string why, int fee)
        {
            switch (why)
            {
                case "fitted": return "It already has a booster.";
                case "none": return "It has no booster.";
                case "foreign": return "Only your own engines can have one fitted.";
                case "leased": return "A leased engine can't have one fitted.";
                case "moving": return "Stop the engine first.";
                case "money": return "Not enough money for " + OilTwin.Money(fee) + ".";
                case "host": return null;
                default: return "This engine can't have a booster.";
            }
        }

        private static void Refused(string carId, bool fit, string why, int fee)
        {
            if (DebugLog.On) DebugLog.Event(Main.Id, "booster-refused", "car", carId, "fit", fit, "why", why, "fee", fee);
            string text = RefuseText(why, fee);
            if (text != null) OilConvert.Note(text);
        }

        // the row's button: the question, then the yes
        internal static void AskSafe(string carId, bool fit)
        {
            try { Ask(carId, fit); }
            catch (Exception e) { UiFailed(fit ? "asking about a booster" : "asking to remove a booster", PathClean.CleanText(e.Message)); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Ask(string carId, bool fit)
        {
            string why = Refuse(carId, fit, out int fee, out SteamLocomotive loco);
            if (why != null) { Refused(carId, fit, why, fee); return; }
            string text = fit ? "Fit a booster to " + loco.DisplayName + " for " + OilTwin.Money(fee) + "?"
                              : "Take the booster off " + loco.DisplayName + "? Nothing is refunded.";
            Action yes = () => DoSafe(carId, fit);
            if (OilConvert.ConfirmSeam != null) OilConvert.ConfirmSeam(text, yes);
            else Present(fit ? "Fit booster?" : "Remove booster?", text, fit ? "Fit" : "Remove", yes);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Present(string title, string text, string ok, Action yes) =>
            ModalAlertController.Present(title, text, new[] { (true, ok), (false, "Cancel") }, confirmed => { if (confirmed) yes(); });

        internal static void DoSafe(string carId, bool fit)
        {
            try { Do(carId, fit); }
            catch (Exception e) { UiFailed(fit ? "fitting a booster" : "removing a booster", PathClean.CleanText(e.Message)); }
        }

        // Fitted first, paid after: a write that fails charges nothing, a payment that fails is warned (the booster stands). Removing refunds nothing.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Do(string carId, bool fit)
        {
            string why = Refuse(carId, fit, out int fee, out SteamLocomotive loco);
            if (why != null) { Refused(carId, fit, why, fee); return; }
            string name = loco.DisplayName;
            int balance = DebugLog.On ? Balance() : 0;
            State.WriteBooster(loco.KeyValueObject, fit);
            if (fit)
            {
                try { if (fee != 0) StateManager.Shared.ApplyToBalance(-fee, Game.History.Ledger.Category.Equipment, null, Booster.Memo(name)); }
                catch (Exception e) { Main.WarnOnce("booster-pay", "Realistic Steam and Fuel Use: the booster was fitted but its price could not be charged: " + PathClean.CleanText(e.Message)); }
            }
            if (DebugLog.On) Dbg.BoosterBought(carId, loco.DefinitionInfo?.Identifier, fit, fee, Cfg.Now.BoosterPct, loco.DefinitionInfo?.Definition?.BasePrice ?? 0, balance, Balance());
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Balance()
        {
            try { return StateManager.Shared != null ? StateManager.Shared.GetBalance() : 0; }
            catch (Exception) { return 0; }
        }

        // (the text is cleaned where the exception is caught: tools/rawmsg.py lets an exception reach the log no other way)
        private static void UiFailed(string what, string cleaned) =>
            Main.WarnOnce("booster-" + what, "Realistic Steam and Fuel Use: " + what + " failed: " + cleaned);

        // ---- finding and patching ----

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false; TargetM = null; _failures = 0;
            string why = null;
            try
            {
                MethodInfo m = typeof(BaseLocomotive).GetMethod("UpdateTractiveEffortWheelState", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                FieldInfo te = typeof(BaseLocomotive).GetField("_tractiveEffort", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo cfg = typeof(Car).GetField("Config", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo curve = typeof(Model.Config).GetField("tractiveEffortMultForCondition", BindingFlags.Instance | BindingFlags.Public);
                if (m == null || m.ReturnType != typeof(void)) why = "its pull step isn't as expected";
                else if (te == null || te.FieldType != typeof(float)) why = "its pull isn't as expected";
                else if (cfg == null || cfg.FieldType != typeof(Model.Config) || curve == null) why = "its condition curve isn't as expected";
                else if (!Reflect.Patchable(m)) why = "its pull step is too small to patch safely";
                if (why == null)
                {
                    MethodInfo post = typeof(BoosterHook).GetMethod(PostfixName, BindingFlags.Static | BindingFlags.NonPublic);
                    if (post == null) throw new InvalidOperationException("no postfix");
                    RuntimeHelpers.PrepareMethod(post.MethodHandle);
                    harmony.Patch(m, postfix: new HarmonyMethod(post));
                    TargetM = m;
                    On = true;
                    return;
                }
            }
            catch (Exception e)
            {
                TargetM = null; On = false;   // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs): every body tests Live (On) first
                why = PathClean.CleanText(e.Message);
            }
            Main.Log?.Warning("Realistic Steam and Fuel Use: the booster is off (" + why + "); the rest of the mod works");
        }

        internal static void Reset() { _failures = 0; }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-booster", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the booster is off for this session after repeated errors");
            }
            catch (Exception) { }
        }
    }
}
