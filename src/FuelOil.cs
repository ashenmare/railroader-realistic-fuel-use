using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Model;
using Model.Definition;
using Model.Database;
using Model.Definition.Data;

namespace RealisticFuelUse
{
    // Oil firing, the game side (0.5.5). The game types a steam engine's fuel by a constant (SteamLocomotiveDefinition.FuelLoadId => "rr/coal"), so an oil-fired
    // engine is a definition this mod answers for: engines.json (or a pack's file, or the table) gives the engine's "fuel", and one postfix on that getter returns it
    // for those definitions alone. Every reader the game has (the burn, HasFuel, the Auto Engineer's fuel check, the alerter, the load inventories) follows the getter.
    // SteamLocomotiveDefinition.FuelLoadId (`public override string FuelLoadId => "rr/coal"`, the override of
    // LocomotiveDefinition.FuelLoadId), read on the definition object: the definition carries no identifier, so the answer is kept by the definition object
    // itself (reference identity, as Designs does), filled once per world from IContentLibrary.AllCarDefinitionInfos (Designs' list, C46).
    internal static class FuelOil
    {
        private static readonly Dictionary<object, string> NoOil = new Dictionary<object, string>(RefEq.Instance);
        private static Dictionary<object, string> _by = NoOil;
        // tools/gamecheck replaces the library's list; null in the mod
        internal static Func<object> ListSeam = null;

        // tools/gamecheck replaces the check that a load is in the library (null in the mod: the library's own TryGetLoad)
        internal static Func<string, bool> LoadSeam = null;

        // Whether the load is defined: the game's diesel always is, any other only when the library has it (SCOLD's Bunker C ids need SCOLD)
        // IContentLibrary.TryGetLoad(string, out LoadDefinition) (public extension) is true for a load id the loaded packs define. Breaks if wrong: an oil fuel from a pack is read as missing and the engine stays coal.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool LoadThere(string id)
        {
            if (id == "rr/diesel-fuel") return true;
            if (LoadSeam != null) return LoadSeam(id);
            IContentLibrary lib = TrainController.Shared?.ContentLibrary;
            return lib != null && lib.TryGetLoad(id, out LoadDefinition _);
        }

        internal static void Reset() { _by = NoOil; }
        internal static int Count => _by.Count;

        // Once per world, after EngineData.Load: every steam definition whose engine data gives an oil fuel. No allocation per read (the postfix only looks up).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build()
        {
            _by = NoOil;
            var by = new Dictionary<object, string>(RefEq.Instance);
            int noTwin = 0;   // coal steam definitions with no oil twin in the library (another pack's engines): they stay coal
            try
            {
                IEnumerable<TypedContainerItem<CarDefinition>> all = ListSeam != null ? (IEnumerable<TypedContainerItem<CarDefinition>>)ListSeam() : TrainController.Shared?.ContentLibrary?.AllCarDefinitionInfos;
                if (all == null) { Main.WarnOnce("fail-oil-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so oil-fired engines have no fuel."); return; }
                var byId = new Dictionary<string, CarDefinition>(StringComparer.Ordinal);
                foreach (TypedContainerItem<CarDefinition> item in all) if (item.Identifier != null && item.Definition != null) byId[item.Identifier] = item.Definition;
                foreach (TypedContainerItem<CarDefinition> item in all)
                {
                    if (!(item.Definition is SteamLocomotiveDefinition sd)) continue;
                    // the data first (engines.json, the pack file, the table), then what the definition itself says: its fuel slot
                    string fuel = EngineData.For(item.Identifier, out string _).Fuel;
                    if (fuel == null) fuel = SlotFuel(item.Identifier, sd, byId);
                    // SCOLD is optional: its Bunker C loads are used only where the library has them (a row of engines.json naming one on a game without SCOLD leaves the engine coal, one note a load)
                    if (fuel != null && Oil.Known(fuel) && !LoadThere(fuel)) { Main.WarnOnce("oil-load-" + fuel, "Realistic Steam and Fuel Use: the fuel " + PathClean.CleanText(fuel) + " isn't installed, so engines that name it burn coal."); fuel = null; }
                    if (fuel != null && Oil.Known(fuel)) by[item.Definition] = fuel;
                    else { string twin = OilTwin.TwinOf(item.Identifier); if (twin == null || !byId.ContainsKey(twin)) noTwin++; }
                }
            }
            catch (Exception e) { Main.WarnOnce("fail-oil-list", "Realistic Steam and Fuel Use: couldn't list the locomotive definitions, so oil-fired engines have no fuel: " + PathClean.CleanText(e.Message)); return; }
            if (by.Count > 0) _by = by;
            if (DebugLog.On) DebugLog.Event(Main.Id, "oil-twins", "oil", by.Count, "coalWithoutTwin", noTwin);
        }

        // The oil a steam definition's own fuel slot holds, or null (coal). A tank engine carries its fuel on itself, any other on its tenders: it is oil fired
        // when every tender it takes has an oil slot (the oil twins list only oil tenders). A list of coal and oil tenders together stays coal, with one warning:
        // the game asks for one fuel per engine definition.
        // SteamLocomotiveDefinition.Tenders is a public OrdinalSortedDictionary<TenderPairing> keyed by tender id, empty for a tank engine (MigrateLegacyTender puts a lone tenderIdentifier in it); CarDefinition.LoadSlots is a List<LoadSlot> and LoadSlot.RequiredLoadIdentifier a string
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string SlotFuel(string id, SteamLocomotiveDefinition def, Dictionary<string, CarDefinition> byId)
        {
            string found = null; int oil = 0, other = 0;
            if (def.Tenders != null && def.Tenders.Count > 0)
            {
                foreach (var kv in def.Tenders)
                {
                    string f = byId.TryGetValue(kv.Key, out CarDefinition t) ? NonWater(t) : null;
                    if (f != null && Oil.Known(f)) { oil++; found = f; } else other++;
                }
            }
            else { string f = NonWater(def); if (f != null && Oil.Known(f)) { oil++; found = f; } else other++; }
            if (oil > 0 && other > 0) Main.WarnOnce("oil-mixed-" + id, "Realistic Steam and Fuel Use: " + PathClean.CleanText(id) + " takes coal and oil tenders together, so it stays a coal engine.");
            return oil > 0 && other == 0 ? found : null;
        }

        private static string NonWater(CarDefinition d)
        {
            if (d.LoadSlots == null) return null;
            foreach (LoadSlot s in d.LoadSlots) if (s != null && s.RequiredLoadIdentifier != null && s.RequiredLoadIdentifier != "rr/water") return s.RequiredLoadIdentifier;
            return null;
        }

        // 0.6.0, fireless: a steam definition whose own data says it is fireless answers Fireless.LoadId (ashenmare/hp-steam) as its fuel. The mark is the definition itself
        // (no tender, exactly one water slot and one hp-steam slot), not a list this mod builds: the game validates a definition when its pack loads, before any world, any
        // settings and any list of ours exist, and asks FuelLoadId then (SteamLocomotiveDefinition.ValidateFuelSlots), so the answer must be there from the first call.
        // SteamLocomotiveDefinition.Validate calls ValidateFuelSlots, which for a definition with no tender wants exactly 2 slots
        // (at that time; Locomotive Traction adds its sand slot afterwards, so a running fireless engine has 3: nothing here counts slots) and passes FuelLoadId to ValidateHasFuelSlots (one slot requiring that load, one requiring rr/water); AssetPackManager loads a
        // pack's assemblies (OnModLoad runs inside, ModAssemblyManager.InstantiateAndLoad) before LoadDefinitions and CheckDefinitions.
        // Tenders is a public OrdinalSortedDictionary<TenderPairing> (a tank engine's is empty), LoadSlots a List<LoadSlot> (as above).
        // The verdict is kept per definition: the game asks for FuelLoadId on every fuel step of every steam engine, and each ask walked the slots. It is worked again whenever the
        // slot list or the tender count is not the one it was worked for (a pack's load, Locomotive Traction adding its sand slot after the game validated), so it is never stale; a weak table,
        // so a definition the game unloads takes its entry with it and nothing outlives a mod-set change.
        private sealed class FirelessVerdict { internal List<LoadSlot> Slots; internal int Count = -1, Tenders = -1; internal bool Fireless; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SteamLocomotiveDefinition, FirelessVerdict> _verdicts = new System.Runtime.CompilerServices.ConditionalWeakTable<SteamLocomotiveDefinition, FirelessVerdict>();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SteamLocomotiveDefinition, FirelessVerdict>.CreateValueCallback _newVerdict = _ => new FirelessVerdict();
        internal static int VerdictWorked;   // how many times the slots were walked (the checks count them)

        internal static bool IsFireless(SteamLocomotiveDefinition def)
        {
            List<LoadSlot> slots = def.LoadSlots;
            int n = slots == null ? 0 : slots.Count, t = def.Tenders == null ? 0 : def.Tenders.Count;
            FirelessVerdict v = _verdicts.GetValue(def, _newVerdict);
            if (ReferenceEquals(v.Slots, slots) && v.Count == n && v.Tenders == t && v.Count >= 0) return v.Fireless;
            bool worked = FirelessProblem(def) == null;   // the verdict first: a throw leaves the keys as they were, never matching keys with an old answer
            v.Fireless = worked; v.Slots = slots; v.Count = n; v.Tenders = t; VerdictWorked++;
            return worked;
        }

        // null when the definition is a fireless one (counting only its water and hp-steam slots, found by load id, not by place or count: a sand slot or any other
        // slot does not matter), else what is missing or doubled.
        internal static string FirelessProblem(SteamLocomotiveDefinition def)
        {
            List<LoadSlot> slots = def.LoadSlots;
            int water = 0, steam = 0;
            if (slots != null)
                for (int i = 0; i < slots.Count; i++)
                {
                    string id = slots[i]?.RequiredLoadIdentifier;
                    if (id == "rr/water") water++; else if (id == Fireless.LoadId) steam++;
                }
            return Fireless.SlotProblem(def.Tenders == null ? 0 : def.Tenders.Count, water, steam);
        }

        // The postfix's body: the oil the definition burns, or the game's own answer.
        internal static string Of(object definition, string game)
        {
            Dictionary<object, string> m = _by;
            if (m.Count == 0) return game;
            return m.TryGetValue(definition, out string id) ? id : game;
        }
    }
}
