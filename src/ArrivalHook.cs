using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game;
using Game.Messages;
using Game.State;
using HarmonyLib;
using KeyValue.Runtime;
using Model;
using Model.Definition.Data;
using Model.Ops;
using Track;

namespace RealisticFuelUse
{
    // Locomotives that ARRIVE (the game side; the decisions are in Arrival.cs). At DELIVERY, not at the order. One host-only prefix on TrainController.PlaceTrain (the public
    // overload the interchange's delivery calls through IndustryContext.FulfillConcreteGroups and TrainPlacementHelper), and nothing else: for each descriptor whose car is still in its
    // bardo and is part of a PURCHASE (its interchange's BardoSchedule group has PaidAmount above 0: the shop's order and the Used Equipment lot's both file one, a loader's load-return, a
    // repair's return and a car placed from the map file none), the CURRENT settings are written into the descriptor, which the game then fills (ApplyInitialSlotContents writes a load only
    // where the descriptor has no "load.N" key) and applies to the car (CreateCarIfNeeded: KeyValueObject.ApplyValues(descriptor.Properties)). Orders made days earlier, under an older version
    // of this mod, or before the mod was installed, arrive by the settings of the day they arrive, never those of the day they were ordered.
    // What it writes: (1) steam, "arrive cold" on and fire states on: a mark in the engine's state (the game second of the delivery), and on the engine's Rec if it has one, so its first host tick out
    // of the bardo seats it cold and dead (Seat, called from Steam.Tick); (2) steam, "partial" on: an explicit load of coal and of water in the fuel car's descriptor (the engine's own, or its
    // tender's, the next descriptor), each a random share of the slot's capacity; (3) a fireless engine, "arrive cold" on: its charge slot an explicit 0; (4) a diesel locomotive with a fuel slot,
    // "Diesel fuel on delivery" under 100: the fuel slot an explicit capacity x percent (at 100 nothing is written: the game's own full tank). A stale mark from an order made under 1.2.0 is
    // removed when "arrive cold" is off now.
    // TrainController.PlaceTrain(Location, List<CarDescriptor>, List<string>, float, PlaceTrainHandbrakes) is public, host side (it applies a PlaceTrain message locally), void; it
    // first runs the private ApplyInitialSlotContents on each descriptor (a locomotive or tender slot with a RequiredLoadIdentifier and no key gets capacity x
    // percent, 1 by default), then StateManager.ApplyLocal(PlaceTrain), whose handler HandleCreateCarsAsTrain finds the existing car by id (CreateCarIfNeeded applies
    // the descriptor's properties to it), clears its Bardo and positions it. The delivery of a purchase: Interchange.OrderCars prunes the due groups of
    // BardoSchedule (public: TryGetGroupContaining, Group.PaidAmount; EquipmentPurchase files each unit with its paid amount, the Used Equipment lot
    // through the same Schedule call), ReturnFromBardoOrder carries the car ids, IndustryContext.GatherGroups builds descriptors from the cars (DescriptorForCar) and FulfillConcreteGroups
    // places them, the group is cleared only after the placement (ClearFilledBardoGroup), so the group is still there when this prefix runs.
    // Breaks if wrong: an engine that arrives as the game makes it (hot and full), or part-loaded when it should be full.
    internal static class ArrivalHook
    {
        internal static bool On;                       // the prefix is on
        internal static string Why = "not patched yet"; // what is wrong when it is off (the debug log says it at load)
        internal static Func<double> Draw = null;      // the gate's seam: the next random draw (null in the mod)
        internal static Func<string, Car> LookupSeam = null;   // the gate's seam: a car by id (null in the mod: the game's TrainController)
        internal static Func<Car, int> PaidSeam = null;        // the gate's seam: the paid amount of the car's schedule group, -1 for none (null in the mod)
        private static readonly Random Rng = new Random();

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false;
            string why = Resolve(out MethodInfo m);
            if (why != null) { Why = why; Main.WarnOnce("arrival-off", "Realistic Steam and Fuel Use: engines arriving cold, part-loaded or part-fueled is off (" + why + "); the rest of the mod works"); return; }
            harmony.Patch(m, prefix: new HarmonyMethod(typeof(ArrivalHook).GetMethod(nameof(Before), BindingFlags.Static | BindingFlags.NonPublic)));
            On = true; Why = "";
        }

        // Null when PlaceTrain, SteamLocomotive.hasTender and BardoSchedule.TryGetGroupContaining are as this hook needs them and PlaceTrain can be patched; else what is not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve(out MethodInfo m)
        {
            m = typeof(TrainController).GetMethod("PlaceTrain", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null,
                new[] { typeof(Location), typeof(List<CarDescriptor>), typeof(List<string>), typeof(float), typeof(PlaceTrainHandbrakes) }, null);
            if (m == null || m.ReturnType != typeof(void)) return "TrainController.PlaceTrain isn't as expected";
            if (typeof(SteamLocomotive).GetField("hasTender", BindingFlags.Instance | BindingFlags.Public)?.FieldType != typeof(bool)) return "SteamLocomotive.hasTender isn't as expected";
            if (typeof(BardoSchedule).GetMethod("TryGetGroupContaining", BindingFlags.Instance | BindingFlags.Public) == null) return "BardoSchedule.TryGetGroupContaining isn't as expected";
            if (!Reflect.Patchable(m)) return "TrainController.PlaceTrain is too small to patch safely";
            return null;
        }

        // The load: one debug line saying whether the delivery hook is on, and why not (read in the log, not guessed).
        internal static void ReportLoad() => DebugLog.Event(Main.Id, "arrival-hook", "hook", On ? "on" : "off", "why", On ? "-" : Why);

        // __1 the descriptors, __2 the car ids: by value as the game's own method takes them (the lists are the caller's, mutated in place through their Properties dictionaries).
        private static void Before(List<CarDescriptor> __1, List<string> __2)
        {
            if (!Switch.Live) return;
            try { Deliver(__1, __2); }
            catch (Exception e) { Hooks.Failed("an engine's arrival", e); }
        }

        // The host's cars about to be put on the track from a bardo. The settings are read now, at the delivery. Returns how many locomotives were changed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Deliver(IReadOnlyList<CarDescriptor> descs, IReadOnlyList<string> ids)
        {
            if (descs == null || ids == null || descs.Count == 0 || ids.Count != descs.Count || !StateManager.IsHost) return 0;
            Cfg c = Cfg.Now;
            if (!c.On) return 0;
            Settings s = Main.Settings;
            bool cold = s.arriveCold && c.Fire, part = s.arrivePartial;
            int dieselPct = Math.Max(0, Math.Min(100, s.arriveDieselFuelPercent));
            int n = 0;
            for (int i = 0; i < descs.Count; i++)
            {
                if (ids[i] == null) continue;
                CarType ct = descs[i].DefinitionInfo.Definition.CarType;
                if (!(ct.IsLocomotiveSteam || ct.IsLocomotiveDiesel)) continue;
                if (!Purchased(ids[i])) continue;
                CarDefinition def = descs[i].DefinitionInfo.Definition;
                Dictionary<string, Value> props = descs[i].Properties;
                if (ct.IsLocomotiveDiesel)
                {
                    if (dieselPct >= 100 || !(def is LocomotiveDefinition dl)) continue;
                    int slot = SlotFor(def, dl.FuelLoadId);
                    if (slot < 0) continue;   // a slug has no tank
                    if (Slug.KnownDef(descs[i].DefinitionInfo.Identifier)) continue;   // A slug of Locomotive Traction has a 1 gallon slot and no engine: a definition seen to be a slug this world is left as it comes
                    float cap = def.LoadSlots[slot].CalculateMaximumCapacity(dl.FuelLoadId, def);
                    PutLoad(props, slot, dl.FuelLoadId, Arrival.Quantity(cap, dieselPct / 100.0));
                    n++;
                    if (DebugLog.On) DebugLog.Event(Main.Id, "arrival", "car", ids[i], "at", "delivery", "fireless", false, "did", "diesel fuel " + dieselPct + "%");
                    continue;
                }
                if (!(def is SteamLocomotiveDefinition sd)) continue;
                bool hasTender = def.TryGetTenderIdentifier(out string _);   // the game's own rule for SteamLocomotive.hasTender
                int fi = !hasTender ? i : TenderIndex(descs, i, def);   // The engine's own tender by the game's pairing, either side of it
                CarDefinition fdef = fi >= 0 ? descs[fi].DefinitionInfo.Definition : null;
                Dictionary<string, Value> fprops = fi >= 0 ? descs[fi].Properties : null;
                bool fireless = FuelOil.IsFireless(sd);
                if (fireless)
                {
                    // a fireless engine has no fire to put out: its charge is empty when "arrive cold" is on, the partial load never touches it
                    if (cold && fdef != null)
                    {
                        int fs = SlotFor(fdef, Fireless.LoadId);
                        if (fs >= 0) { PutLoad(fprops, fs, Fireless.LoadId, 0f); n++; if (DebugLog.On) DebugLog.Event(Main.Id, "arrival", "car", ids[fi], "at", "delivery", "fireless", true, "did", "empty charge"); }
                    }
                    continue;
                }
                double sec = Math.Floor(TimeWeather.Now.TotalSeconds);
                string coalId = sd.FuelLoadId;
                string how = "";
                if (part && fdef != null)
                {
                    double ca = Share(s, fdef, fprops, coalId), wa = Share(s, fdef, fprops, "rr/water");
                    if (ca >= 0 || wa >= 0) how += " coal " + (ca >= 0 ? (int)Math.Round(ca * 100) + "%" : "none") + " water " + (wa >= 0 ? (int)Math.Round(wa * 100) + "%" : "none");
                }
                if (cold) { Mark(ids[i], props, sec); how += " cold"; }
                else if (props.ContainsKey(State.StateKey) && HasMark(props)) { UnMark(ids[i], props); how += " mark dropped"; }
                if (how.Length > 0) { n++; if (DebugLog.On) DebugLog.Event(Main.Id, "arrival", "car", ids[i], "at", "delivery", "fireless", false, "did", how.Trim()); }
            }
            return n;
        }

        // The engine's own tender in the list: the game puts it AFTER an engine that is not flipped and BEFORE one that is (CarSpawning.AddCarSmart's TenderPlacement; TrainPlacementHelper.CanBreakAtIndex
        // keeps exactly these two pairs together: tender and engine both flipped with the tender first, or both not flipped with the tender second). So the neighbour on that side, a tender the engine accepts
        // (CarDefinitionExtensions.AcceptsTender, the game's own test), flipped as the engine is. -1: none.
        private static int TenderIndex(IReadOnlyList<CarDescriptor> descs, int i, CarDefinition def)
        {
            bool flipped = descs[i].Flipped;
            int k = flipped ? i - 1 : i + 1;
            if (k < 0 || k >= descs.Count) return -1;
            CarDescriptor t = descs[k];
            if (t.Flipped != flipped || !t.DefinitionInfo.Definition.CarType.IsTender) return -1;
            return def.AcceptsTender(t.DefinitionInfo.Identifier) ? k : -1;
        }

        // Whether the car is part of a purchase: still in its bardo and filed by the game's schedule with a paid amount.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Purchased(string id)
        {
            Car car = null;
            if (LookupSeam != null) car = LookupSeam(id);
            else { TrainController tc = TrainController.Shared; if ((object)tc == null || !tc.TryGetCarForId(id, out car)) return false; }
            if ((object)car == null || !car.IsInBardo) return false;
            return Arrival.IsPurchase(PaidSeam != null ? PaidSeam(car) : PaidOf(car, id));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int PaidOf(Car car, string id)
        {
            OpsController ops = OpsController.Shared;
            Interchange[] all = (object)ops == null ? null : ops.AllInterchanges;
            if (all == null) return -1;
            for (int k = 0; k < all.Length; k++)
            {
                if (all[k] == null || all[k].Identifier != car.Bardo) continue;
                if (all[k].BardoSchedule.TryGetGroupContaining(id, out BardoSchedule.Group g)) return g.PaidAmount;
            }
            return -1;
        }

        private static int SlotFor(CarDefinition def, string id)
        {
            List<LoadSlot> slots = def.LoadSlots;
            if (slots == null || string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < slots.Count; i++) if (!string.IsNullOrEmpty(slots[i].RequiredLoadIdentifier) && slots[i].RequiredLoadIdentifier == id) return i;
            return -1;
        }

        // The game's own key and value for a load (CarOpsExtensions.KeyValueForLoadInfo, the call ApplyInitialSlotContents makes), stored in the descriptor's properties.
        private static void PutLoad(Dictionary<string, Value> props, int slot, string id, float qty)
        {
            var kv = CarOpsExtensions.KeyValueForLoadInfo(slot, new CarLoadInfo(id, qty));
            props[kv.Item1] = kv.Item2;
        }

        // A random share of the slot's full load written as the slot's own explicit value; the share, or -1 when the slot isn't there.
        private static double Share(Settings s, CarDefinition def, Dictionary<string, Value> props, string id)
        {
            int slot = SlotFor(def, id);
            if (slot < 0) return -1.0;
            float cap = def.LoadSlots[slot].CalculateMaximumCapacity(id, def);
            double share = Arrival.Pick(s.arriveMinPercent, s.arriveMaxPercent, Draw != null ? Draw() : Rng.NextDouble());
            PutLoad(props, slot, id, Arrival.Quantity(cap, share));
            return share;
        }

        // The delivery's mark, in the descriptor's copy of the engine's state (the game applies it to the car), and on the engine's record if it has one already.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Mark(string id, Dictionary<string, Value> props, double sec)
        {
            var d = StateOf(props);
            d[Arrival.MarkKey] = Value.Int((int)Math.Max(0.0, Math.Min(int.MaxValue, sec)));
            props[State.StateKey] = Value.Dictionary(d);
            Rec r = RecOfId(id);
            if (r != null) r.ArriveMark = sec;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UnMark(string id, Dictionary<string, Value> props)
        {
            var d = StateOf(props);
            d.Remove(Arrival.MarkKey);
            props[State.StateKey] = d.Count == 0 ? Value.Null() : Value.Dictionary(d);   // a null, not a removed key: the game applies only the keys the descriptor has
            Rec r = RecOfId(id);
            if (r != null) r.ArriveMark = double.NaN;
        }

        private static Dictionary<string, Value> StateOf(Dictionary<string, Value> props)
        {
            var copy = new Dictionary<string, Value>();
            Value v;
            if (props.TryGetValue(State.StateKey, out v) && v.Type == KeyValue.Runtime.ValueType.Dictionary) foreach (var kvp in v.DictionaryValue) copy[kvp.Key] = kvp.Value;
            return copy;
        }

        private static bool HasMark(Dictionary<string, Value> props) => StateOf(props).ContainsKey(Arrival.MarkKey);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rec RecOfId(string id)
        {
            Car car = null;
            if (LookupSeam != null) car = LookupSeam(id);
            else { TrainController tc = TrainController.Shared; if ((object)tc == null) return null; tc.TryGetCarForId(id, out car); }
            return car is SteamLocomotive loco ? Steam.Find(loco) : null;
        }

        // The mark as saved (NaN: none).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double ReadMark(IKeyValueProperties kv)
        {
            var d = State.Read(kv);
            Value v;
            return d != null && d.TryGetValue(Arrival.MarkKey, out v) && v.Type == KeyValue.Runtime.ValueType.Int ? v.IntValue : double.NaN;
        }

        // Host, from Steam.Tick, once the engine has a record read from its saved data (Known), fire states on, and the mark: not while it waits in the bardo; on its first tick
        // out of it the mark is used up, and an engine whose order is fresh is seated cold and dead at the air of this moment, written at once (ForceWrite).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Seat(SteamLocomotive loco, Rec r, double now)
        {
            double mark = r.ArriveMark;
            r.ArriveMark = double.NaN;
            State.Write(loco.KeyValueObject, d => d.Remove(Arrival.MarkKey));
            if (r.Fireless || !Arrival.Fresh(mark, now)) return;
            r.S = Arrival.Cold(r.B, r.S);
            r.RateU = 0.0;
            r.ForceWrite = true;
            if (DebugLog.On) DebugLog.Event(Main.Id, "arrival-seat", "car", loco.id, "tF", Math.Round(r.S.T, 1));
        }
    }
}
