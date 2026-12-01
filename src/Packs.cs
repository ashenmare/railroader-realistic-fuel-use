using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AssetPack.Runtime;
using Game;
using Model.Database;

namespace RealisticFuelUse
{
    // The installed, enabled asset packs and their folders, from the game's own pack list (never a directory crawl). Names a game
    // type, so it is reached only from EngineData.Load, inside its try. Reads nothing of a pack but its folder's path and identifier.
    internal static class Packs
    {
        // AssetPackManager.Shared (static) and its OrderedPacks (the packs the
        // current mod config enabled and the game loaded, in dependency order: _packs is built from the enabled identifiers and
        // sorted into _orderedPacks); each PackEntry's Info.Identifier (AssetPackInfo) and Store.BasePath
        // is the pack's own folder, set from DiscoveredPack.Path. A disabled pack is not in the list.
        // Whether the enabled pack or mod with this identifier is loaded (the same list, each entry's Info.Identifier; nothing of the
        // pack is read: no folder, no file, no assembly). 0.4.2, the RTB layer asks it once per world.
        [MethodImpl(MethodImplOptions.NoInlining)]
        // 0.4.2: null while the list doesn't exist yet (no manager, or no pack list): the caller asks again rather than take that for "not loaded".
        internal static bool? Has(string identifier)
        {
            AssetPackManager m = AssetPackManager.Shared;
            if (m == null || m.OrderedPacks == null) return null;
            IReadOnlyList<AssetPackManager.PackEntry> list = m.OrderedPacks;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i]?.Info?.Identifier, identifier, StringComparison.Ordinal)) return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static List<KeyValuePair<string, string>> Folders()
        {
            var list = new List<KeyValuePair<string, string>>();
            AssetPackManager m = AssetPackManager.Shared;
            if (m == null || m.OrderedPacks == null) return list;
            foreach (AssetPackManager.PackEntry e in m.OrderedPacks)
            {
                string id = e?.Info?.Identifier, path = e?.Store?.BasePath;
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(path)) continue;
                list.Add(new KeyValuePair<string, string>(id, path));
            }
            return list;
        }

        // 0.6.0, the packs the loaded map comes from, for a pack's own weather file (HeatTable.LoadWeather). (pack identifier, folder), the loaded map's own pack first, then the packs of its
        // map layers in the game's order (topmost first). Empty for the stock map (rr/bushnell-whittier), with no map active, or with no manager. Only a pack that holds a MAP DEFINITION
        // counts: the pack list alone can't say which pack is the map (this mod and every modifyMap pack carries a Data/Map.json or a script too). Map patches are not read: a patch changes the
        // map's objects, not its place. The caller catches anything this throws.
        // ActiveMapDefinition.Identifier is the active map definition's identifier, set by Activate from GlobalGameManager.LoadMap before
        // ExecuteMainScriptsOnWorldLoad runs the mods' world load, null after Clear for the scene-driven built-in map. MapLayerIdentifiers are the layer maps under the session's map, root removed, topmost first,
        // made by MapLayerResolver.Resolve and Sort. AssetPackManager.TryGetStoreForDefinition gives the store of the pack that WON the identifier (LoadDefinitions,
        // a later pack overwrites an earlier one's definition), and a PackEntry is that store's pack by reference (OrderedPacks, C43).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static List<KeyValuePair<string, string>> MapPackFolders()
        {
            var list = new List<KeyValuePair<string, string>>();
            AssetPackManager m = AssetPackManager.Shared;
            string map = ActiveMapDefinition.Identifier;
            if (m == null || m.OrderedPacks == null || string.IsNullOrEmpty(map)) return list;
            AddMapPack(m, map, list);
            IReadOnlyList<string> layers = ActiveMapDefinition.MapLayerIdentifiers;
            for (int i = 0; layers != null && i < layers.Count; i++) AddMapPack(m, layers[i], list);
            return list;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddMapPack(AssetPackManager m, string mapId, List<KeyValuePair<string, string>> list)
        {
            if (string.IsNullOrEmpty(mapId) || mapId == StockMap) return;
            AssetPackRuntimeStore store;
            if (!m.TryGetStoreForDefinition(mapId, out store) || store == null || string.IsNullOrEmpty(store.BasePath)) return;
            string pack = null;
            IReadOnlyList<AssetPackManager.PackEntry> packs = m.OrderedPacks;
            for (int i = 0; i < packs.Count; i++)
                if (ReferenceEquals(packs[i]?.Store, store)) { pack = packs[i].Info?.Identifier; break; }
            list.Add(new KeyValuePair<string, string>(string.IsNullOrEmpty(pack) ? mapId : pack, store.BasePath));
        }

        // the stock map's definition identifier BuiltIn: its pack is the game's, and this mod's own table serves it
        internal const string StockMap = "rr/bushnell-whittier";
    }
}
