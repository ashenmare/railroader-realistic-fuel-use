using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Model;
using Model.Definition;
using Model.Definition.Data;
using Model.Physics;

namespace RealisticFuelUse
{
    // One locomotive DESIGN's figures, game-free: what the purchase window's rows and the feed's `designs` map show, worked from
    // a definition alone (no car on the map). Steam: the most steam the fire makes at the Grate limit setting, the working pressure,
    // the default for superheated, the grate and the heating surface (each sourced or estimated) and the driver sizes. A diesel has the
    // driver size only.
    internal sealed class Design
    {
        internal string Id;
        internal bool Steam;
        internal double MaxSteam, Psi, Grate, Hs;      // lb/h, psig, sq ft, sq ft (steam)
        internal bool GrateSourced, HsSourced, Sh;     // sourced: the player's file, the shipped table or (heating surface) the game's own definition
        internal double[] Drivers = new double[0];     // inches: steam the main driver wheelset then each articulated engine set's; diesel its wheel
        // Fuel a mile (PriceTerms.PerMile, DieselGalPerMile). Steam: the water (gal) and coal as fired (lb) pulling the engine's rated load at the road speeds (25 and 35 mph), the
        // mean of the two; diesel: gallons at full power at 25 mph. NaN when not worked (no pull, no wheel). ConvertFee: what the shop charges to convert a coal engine to oil with this mod's settings, 0 when it has no twin.
        internal double WaterGalPerMile = double.NaN, CoalLbPerMile = double.NaN, DieselGalPerMile = double.NaN;
        internal int ConvertFee;
        internal bool Compound;       // steam: a compound (burns 1,032 / 1,204 of the simple engine's steam for the same pull)
        internal bool HasTwin;        // the library has an oil twin for this coal engine (the Oil Conversion pack is loaded)
        internal object Def;          // the definition (the key of the map)
        internal string OilLoad;      // steam: the oil an oil-fired design burns (its tender's fuel slot), null for coal
        internal double OilGalPerMile = double.NaN;
    }

    // The designs the game knows, worked once and kept: built the first time they are asked for after a world loads and again when the
    // settings in force change (Cfg.Now is a new snapshot on every save and every host write), never per read or per window build.
    // Game-typed: reached only from NoInlining code inside a try (CarUi, FeedReader).
    internal static class Designs
    {
        // tools/gamecheck hands the definitions in; null in the mod (the game's own content library)
        internal static Func<object> ListSeam = null;

        private static Cfg _for;
        private static Dictionary<object, Design> _byDef;       // by the definition object (reference identity): the window has the definition, not its identifier
        private static Dictionary<string, object> _feed;        // the feed's `designs` map, made with the same pass; plain Dictionary/List (the Mod Feeds rule): readers don't change an answer
        private static Dictionary<object, float> _oilCoal;    // A car definition with an oil fuel slot -> the lb of coal that slot stands for in the price (Pricing)
        private static bool _retry;                              // the last pass couldn't list the designs: one more try on the next read
        internal static int Builds;                              // how many passes (the checks watch it)

        internal static void Reset() { _for = null; _byDef = null; _feed = null; _oilCoal = null; _retry = false; }

        // TrainController.Shared.ContentLibrary and IContentLibrary.AllCarDefinitionInfos (the list the
        // purchase window's own catalogue is made from): each item's Identifier, Metadata (Name, Description) and
        // Definition. The window's definition is that item's Definition, the same object.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Ensure()
        {
            Cfg c = Cfg.Now;
            if (_byDef != null && ReferenceEquals(_for, c) && !_retry) return;
            Build(c, _retry);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Build(Cfg c, bool retrying)
        {
            Builds++;
            bool listFailed = false;
            _retry = false;   // The prices ask for a design from inside this pass (the conversion fee reads a price): a stale retry flag would start a second pass inside the first
            var byDef = new Dictionary<object, Design>(RefEq.Instance);
            var list = new List<Design>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var defById = new Dictionary<string, CarDefinition>(StringComparer.Ordinal);
            var oilCoal = new Dictionary<object, float>(RefEq.Instance);
            int bad = 0;
            try
            {
                IEnumerable<TypedContainerItem<CarDefinition>> all = ListSeam != null
                    ? (IEnumerable<TypedContainerItem<CarDefinition>>)ListSeam()
                    : TrainController.Shared?.ContentLibrary?.AllCarDefinitionInfos;
                if (all == null) listFailed = true;   // no library yet (or no list): the same failure, tried once more on the next read
                else
                    foreach (TypedContainerItem<CarDefinition> item in all)
                    {
                        try
                        {
                            Design d = Of(item, c.Tune);
                            if (d != null) { d.Def = item.Definition; byDef[item.Definition] = d; list.Add(d); }
                            if (item.Identifier != null) { ids.Add(item.Identifier); if (item.Definition != null) defById[item.Identifier] = item.Definition; }
                        }
                        catch (Exception) { bad++; }
                    }
            }
            catch (Exception e) { listFailed = true; Main.WarnOnce("fail-designs", "Realistic Steam and Fuel Use: couldn't list the locomotive designs: " + PathClean.CleanText(e.Message)); }
            if (bad > 0) Main.WarnOnce("fail-designs-some", "Realistic Steam and Fuel Use: " + bad + " locomotive design(s) couldn't be worked out and are left out (the purchase window shows no extra rows for them, the feed no entry).");
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            // The designs are in place before anything reads a price, because the price of a steam engine reads its design (Pricing.cs) and the conversion fee reads the price
            if (!listFailed) FillOilCoal(oilCoal, defById);
            _byDef = byDef; _for = c; _oilCoal = oilCoal;
            _feed = new Dictionary<string, object>();
            if (!listFailed) FillPrices(c, list, ids);
            var feed = new Dictionary<string, object>();
            foreach (Design d in list) feed[d.Id] = Entry(d, c);
            _feed = feed;
            _retry = listFailed && !retrying;   // The empty map after a failure is tried once more on the next read (never a retry every tick); the warning is once either way
        }

        // The fee the shop would charge to convert each coal engine that has an oil twin in the library (the pack's), on the engine's price as this mod prices it (Convert: OilTwin.Labor of the
        // engine's BasePrice, the settings in force), and the oil an oil-fired design burns. Run after the designs are in place: the price reads them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FillPrices(Cfg c, List<Design> list, HashSet<string> ids)
        {
            foreach (Design d in list)
            {
                if (!d.Steam) continue;
                CarDefinition def = d.Def as CarDefinition;
                if (def == null) continue;
                string oil = FuelOil.Of(def, "rr/coal");
                if (oil != null && Oil.Known(oil))
                {
                    d.OilLoad = oil;
                    double eff = EngineData.For(d.Id, out string _).Eff;
                    double ce = Oil.CePerGal(oil, double.IsNaN(eff) ? Oil.Efficiency : eff);
                    if (ce > 0 && !double.IsNaN(d.CoalLbPerMile)) d.OilGalPerMile = d.CoalLbPerMile / ce;
                }
                else
                {
                    string twin = OilTwin.TwinOf(d.Id);
                    if (twin != null && ids.Contains(twin)) d.HasTwin = true;
                    if (d.HasTwin) d.ConvertFee = OilTwin.Labor(def.BasePrice, Main.Settings.convertLaborPercent, Main.Settings.convertLaborMinimum);
                }
            }
        }

        // The coal an oil fuel slot stands for in a car's price: the original's own coal slot when this is an oil twin whose original is in the library (so the twin prices like it), else the oil's heat
        // over coal's (PriceTerms.OilCoalLb).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FillOilCoal(Dictionary<object, float> into, Dictionary<string, CarDefinition> byId)
        {
            foreach (var kv in byId)
            {
                CarDefinition def = kv.Value;
                if (def.LoadSlots == null) continue;
                foreach (LoadSlot sl in def.LoadSlots)
                {
                    if (sl == null || sl.RequiredLoadIdentifier == null || !Oil.Known(sl.RequiredLoadIdentifier)) continue;
                    string baseId = OilTwin.BaseOf(kv.Key);
                    float coal = baseId != null && byId.TryGetValue(baseId, out CarDefinition orig) && EquipmentPricing.CapacityOf(orig, "rr/coal") > 0f
                        ? EquipmentPricing.CapacityOf(orig, "rr/coal") : PriceTerms.OilCoalLb(sl.RequiredLoadIdentifier, sl.MaximumCapacity);
                    if (coal > 0f) into[def] = coal;
                    break;
                }
            }
        }

        // The coal an oil definition's fuel slot stands for in its price, 0 for any other definition (and with the mod off).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float OilCoalOf(CarDefinition def)
        {
            if ((object)def == null || !Cfg.Now.On) return 0f;
            Ensure();
            return _oilCoal != null && _oilCoal.TryGetValue(def, out float v) ? v : 0f;
        }

        // The design for a definition the game shows, or null (not a locomotive, an unknown definition, the mod off).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Design For(CarDefinition def)
        {
            if ((object)def == null || !Cfg.Now.On) return null;
            Ensure();
            return _byDef.TryGetValue(def, out Design d) ? d : null;
        }

        // The feed's `designs` map, keyed by definition id: the same map until the world or the settings change (a reader reads it and does not change it).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IDictionary<string, object> FeedMap()
        {
            if (!Cfg.Now.On) return new Dictionary<string, object>();
            Ensure();
            return _feed;
        }

        // One design's feed entry. Every key is a dictionary initializer pair so the build's feed gate (the feed document against the code) sees it.
        private static object Entry(Design d, Cfg c)
        {
            object driver = d.Drivers.Length > 0 ? FeedReader.Num(d.Drivers[0], 1) : null;
            if (!d.Steam) return new Dictionary<string, object> { { "kind", "diesel" }, { "driverInches", driver }, { "fuelGalPerMile", FeedReader.Num(d.DieselGalPerMile, 2) }, { "fuelReferenceMph", PriceTerms.DieselRefMph } };
            var more = new List<object>();
            for (int i = 1; i < d.Drivers.Length; i++) more.Add(FeedReader.Num(d.Drivers[i], 1));
            return new Dictionary<string, object>
            {
                { "kind", "steam" },
                { "maxSteamLbPerHour", c.Fire ? FeedReader.Num(d.MaxSteam, 0) : null },
                { "boilerPsi", FeedReader.Num(d.Psi, 1) },
                { "superheated", d.Sh },
                { "grateSqFt", FeedReader.Num(d.Grate, 1) },
                { "grateSource", d.GrateSourced ? "sourced" : "estimated" },
                { "heatingSurfaceSqFt", FeedReader.Num(d.Hs, 0) },
                { "heatingSurfaceSource", d.HsSourced ? "sourced" : "estimated" },
                { "driverInches", driver },
                { "additionalDriverInches", more },
                { "topSpeedMinMph", d.Drivers.Length > 0 ? FeedReader.Num(d.Drivers[0] + Text.TopSpeedOverMin, 1) : null },
                { "topSpeedMaxMph", d.Drivers.Length > 0 ? FeedReader.Num(d.Drivers[0] + Text.TopSpeedOverMax, 1) : null },
                { "waterGalPerMile", FeedReader.Num(d.WaterGalPerMile, 2) },
                { "coalLbPerMile", FeedReader.Num(d.CoalLbPerMile, 1) },
                { "oilLoad", d.OilLoad },
                { "oilGalPerMile", FeedReader.Num(d.OilGalPerMile, 2) },
                { "convertToOilFee", d.HasTwin ? (object)d.ConvertFee : null },
            };
        }

        // a design's boiler figures follow what the game's own setup gives a car of it, from the definition alone:
        // SteamLocomotive.FinishSetup puts MaximumBoilerPressure, PistonDiameterInches, PistonStrokeInches
        // and the main driver wheelset's Diameter x 39.37008 on the engine (Wheelsets[MainDriverIndex]); an articulated's engine set j
        // takes its own definition's pistons, pressure and DriverWheelsetIndex wheelset; a diesel's
        // driver is DieselLocomotiveDefinition.WheelDiameterIn (inches). The grate, heating surface and
        // superheat then follow Steam.Make's chain (engines.json, the shipped table, the estimate) so the figures are the Fire tab's.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Design Of(TypedContainerItem<CarDefinition> item, Tuning tune)
        {
            CarDefinition cd = item?.Definition;
            string id = item?.Identifier;
            if (string.IsNullOrEmpty(id)) return null;
            if (cd is SteamLocomotiveDefinition def) return OfSteam(id, item.Metadata, def, tune);
            if (cd is DieselLocomotiveDefinition dd)
            {
                double w = dd.WheelDiameterIn;
                return new Design { Id = id, Steam = false, Drivers = w > 0 && !double.IsInfinity(w) ? new[] { w } : new double[0],
                                    DieselGalPerMile = PriceTerms.DieselGalPerMile(dd.MaxHorsepower, Burn.Is567(id)) };
            }
            return null;
        }

        // The boiler the game's own setup and this mod's data give a steam definition (the Fire tab's, from the definition alone); `oil` makes it the oil-fired kind.
        // The oil conversion's carried fuel is worked on it (OilConvert.Carry). The main driver and each articulated set's driver go into `drivers`.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Boiler BoilerOf(string id, ObjectMetadata meta, SteamLocomotiveDefinition def, Tuning tune, bool oil, List<double> drivers, out EngineSpec spec)
        {
            float pmaxF = def.MaximumBoilerPressure;
            double pmax = pmaxF;
            float mainDrv = def.Wheelsets[def.MainDriverIndex].Diameter * 39.37008f;
            drivers.Add(mainDrv);
            spec = EngineData.For(id, out string source);
            double te0 = Burn.Te0(def.PistonDiameterInches, def.PistonStrokeInches, pmaxF, mainDrv, Burn.CylOf(spec.Cyl, 0));
            double swept = Burn.SweptCuFt(def.PistonDiameterInches, def.PistonStrokeInches, pmaxF, pmax, Burn.CylOf(spec.Cyl, 0));
            if (def is ArticulatedSteamLocomotiveDefinition art && art.EngineSets != null)
            {
                int j = 0;
                foreach (SteamEngineSetDefinition set in art.EngineSets)
                {
                    j++;
                    if (set == null) continue;
                    float drv = set.Wheelsets[set.DriverWheelsetIndex].Diameter * 39.37008f;
                    drivers.Add(drv);
                    te0 += Burn.Te0(set.PistonDiameterInches, set.PistonStrokeInches, set.MaximumBoilerPressure, drv, Burn.CylOf(spec.Cyl, j));
                    swept += Burn.SweptCuFt(set.PistonDiameterInches, set.PistonStrokeInches, set.MaximumBoilerPressure, pmax, Burn.CylOf(spec.Cyl, j));
                }
            }
            double hs = Burn.HsOrEstimate(def.TotalHeatingSurface, te0);
            double grate = Burn.GrateFor(spec.Grate, spec.Hs, te0, def.TotalHeatingSurface, swept, pmax, Steam.GrateSuper(spec, def, meta?.Name, meta?.Description), out string _);   // as Steam.Make: the data's grate, else from the evaporating surface, else the total
            if (spec.Hs > 0) hs = spec.Hs;
            if (spec.Grate > 0) grate = spec.Grate;
            Boiler b = Boiler.Make(hs, grate, pmax, spec.Water, spec.Steel, spec.Ua, tune, oil);
            // a modern engine's boiler while the rule is in force, as the engine's own record has it (Steam.Make)
            if (spec.Modern == true && !(def is ArticulatedSteamLocomotiveDefinition) && SuperHook.Live
                && SuperHook.Find(def.PistonDiameterInches, def.PistonStrokeInches, mainDrv, def.TotalHeatingSurface) != null) b.Modernize(true, spec.Fwh == true, spec.SteamLbH);
            else if (spec.Express == true && spec.Modern != true && !(def is ArticulatedSteamLocomotiveDefinition) && SuperHook.Live
                && SuperHook.Find(def.PistonDiameterInches, def.PistonStrokeInches, mainDrv, def.TotalHeatingSurface) != null) b.Expressify(true, spec.Fwh == true, spec.SteamLbH);
            return b;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Design OfSteam(string id, ObjectMetadata meta, SteamLocomotiveDefinition def, Tuning tune)
        {
            var drivers = new List<double>();
            Boiler b = BoilerOf(id, meta, def, tune, false, drivers, out EngineSpec spec);
            double pmax = def.MaximumBoilerPressure;
            var d = new Design
            {
                Id = id, Steam = true, MaxSteam = b.SteamMax, Psi = pmax, Grate = b.Grate, Hs = b.Hs,
                GrateSourced = spec.Grate > 0, HsSourced = spec.Hs > 0 || def.TotalHeatingSurface > 0,
                Sh = Steam.DefaultSuperheat(spec, def, meta?.Name, meta?.Description),
                Drivers = drivers.ToArray(),
            };
            // The fuel a mile at the game's road speeds, pulling what the engine can (the tractive effort the game rates it by at that speed): the mean of the two speeds
            bool compound = d.Compound = Steam.IsCompound(spec, def);
            double galSum = 0, coalSum = 0; int n = 0;
            foreach (float mph in PriceTerms.RoadMph)
            {
                PriceTerms.PerMile(TractiveEffortRating.AvailableTE(def, mph), mph, b.Pw, d.Sh, b.Grate, compound, out double g, out double cl, b.RateFactor, b.Gain);
                if (g > 0) { galSum += g; coalSum += cl; n++; }
            }
            if (n == PriceTerms.RoadMph.Length) { d.WaterGalPerMile = galSum / n; d.CoalLbPerMile = coalSum / n; }
            return d;
        }
    }
}
