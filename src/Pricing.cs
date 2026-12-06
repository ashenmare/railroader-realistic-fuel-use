using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using Model.Definition.Data;
using Model.Physics;

namespace RealisticFuelUse
{
    // What a steam engine costs. Two postfixes and a prefix on the game's EquipmentPricing, and nothing else:
    //  - TryExplain, the breakdown of a locomotive's price (the shop, the Used Equipment lot, the trade-in and the conversion fee all read it through PriceFor): for a steam engine the thirst
    //    term is worked again with this mod's own water a mile (Design.WaterGalPerMile: the steam model pulling the engine's rated load at the road speeds) in place of the game's guess
    //    (GallonsPerMile), through the game's own formula and its own 0.85 to 1.15 band (PriceTerms.Thirst). The capability (Road, Yard) and everything else of the breakdown stays as it was
    //    found, so another mod's change to those (Tetz's Diesel Traction prices a diesel's lugging, never a steam engine) composes in either order. A diesel is not touched.
    //  - PriceFor, for a tender: an oil tender's fuel slot is counted in the capacity term at the coal it stands for (Design: the original's own coal slot when the library has the original,
    //    else the oil's heat over coal's), so an oil twin prices like its coal original. (An engine's own on-board supplies get the same in TryExplain.)
    //  - a prefix on PriceFor: the game keeps each price in a cache; when this mod's settings or designs have changed since the last look the cache is emptied (EquipmentPricing.Invalidate).
    // Off with the mod, and for any definition the mod has no design for: the game's own price.
    // EquipmentPricing (Model/EquipmentPricing.cs, 0.6.3): public static TryExplain(CarDefinition, out PriceBreakdown) -> bool and PriceFor(CarDefinition) -> int, both long enough not to be
    // inlined; PriceBreakdown is a readonly struct (Road, Yard, Water, ThirstMultiplier, OnboardSupplies, DieselPremium) with that constructor, Total their sum; TractiveEffortRating.AvailableTE(CarDefinition,
    // float), RequiredTE(float, float, float) and MaxTonnage(float, float, float) are public and EquipmentPricing.CapacityOf(CarDefinition, string) and RoadSpeeds are public: the capability's tons are worked
    // here as the game's private NetTons does. Breaks if wrong: the price of a steam engine reads the game's (the patch refuses to apply on a shape it does not know).
    internal static class Pricing
    {
        internal static bool On;
        private static Cfg _seen;
        private static int _seenBuild = -1;
        // the gate's seam: put the game's own thirst back, so the arithmetic of everything else can be compared with the game's own breakdown
        internal static bool GameThirst = false;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false;
            string why = Resolve(out MethodInfo explain, out MethodInfo priceFor);
            if (why != null) { Main.WarnOnce("pricing-off", "Realistic Steam and Fuel Use: engines are priced as the game prices them (" + why + "); the rest of the mod works"); return; }
            harmony.Patch(explain, postfix: new HarmonyMethod(typeof(Pricing).GetMethod(nameof(AfterExplain), BindingFlags.Static | BindingFlags.NonPublic)));
            harmony.Patch(priceFor, prefix: new HarmonyMethod(typeof(Pricing).GetMethod(nameof(BeforePrice), BindingFlags.Static | BindingFlags.NonPublic)),
                                    postfix: new HarmonyMethod(typeof(Pricing).GetMethod(nameof(AfterPrice), BindingFlags.Static | BindingFlags.NonPublic)));
            On = true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve(out MethodInfo explain, out MethodInfo priceFor)
        {
            explain = typeof(EquipmentPricing).GetMethod("TryExplain", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(CarDefinition), typeof(PriceBreakdown).MakeByRefType() }, null);
            priceFor = typeof(EquipmentPricing).GetMethod("PriceFor", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(CarDefinition) }, null);
            if (explain == null || explain.ReturnType != typeof(bool)) return "EquipmentPricing.TryExplain isn't as expected";
            if (priceFor == null || priceFor.ReturnType != typeof(int)) return "EquipmentPricing.PriceFor isn't as expected";
            ConstructorInfo bc = typeof(PriceBreakdown).GetConstructor(new[] { typeof(int), typeof(int), typeof(int), typeof(float), typeof(int), typeof(int) });
            if (bc == null || !typeof(PriceBreakdown).IsValueType) return "PriceBreakdown isn't as expected";
            if (typeof(TractiveEffortRating).GetMethod("AvailableTE", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(CarDefinition), typeof(float) }, null)?.ReturnType != typeof(float)
                || typeof(TractiveEffortRating).GetMethod("RequiredTE", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(float), typeof(float), typeof(float) }, null)?.ReturnType != typeof(float)
                || typeof(TractiveEffortRating).GetMethod("MaxTonnage", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(float), typeof(float), typeof(float) }, null)?.ReturnType != typeof(float)
                || typeof(EquipmentPricing).GetMethod("CapacityOf", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(CarDefinition), typeof(string) }, null)?.ReturnType != typeof(float)
                || typeof(EquipmentPricing).GetField("RoadSpeeds", BindingFlags.Static | BindingFlags.Public) == null) return "the rating members aren't as expected";
            if (!Reflect.Patchable(explain) || !Reflect.Patchable(priceFor)) return "EquipmentPricing is too small to patch safely";
            return null;
        }

        // The game's cache holds a price worked under the settings and designs of its time: emptied when either has moved since this mod last looked.
        private static void BeforePrice()
        {
            if (!Switch.Live) return;
            try
            {
                Cfg c = Cfg.Now;
                int builds = Designs.Builds;
                if (ReferenceEquals(_seen, c) && _seenBuild == builds) return;
                _seen = c; _seenBuild = builds;
                EquipmentPricing.Invalidate();
            }
            catch (Exception) { }
        }

        // The game's capability tons at one speed (EquipmentPricing.NetTons, private): the pull on a 2 percent grade past what the engine's own weight needs
        private static float NetTons(CarDefinition d, float mph)
        {
            float num = TractiveEffortRating.AvailableTE(d, mph) - TractiveEffortRating.RequiredTE((float)d.WeightEmpty, 2f, 0f);
            return !(num <= 0f) ? TractiveEffortRating.MaxTonnage(num, 2f, 0f) : 0f;
        }

        private static void AfterExplain(CarDefinition definition, ref PriceBreakdown breakdown, ref bool __result)
        {
            if (!Switch.Live) return;
            try
            {
                if (!__result || !(definition is SteamLocomotiveDefinition)) return;
                Design d = Designs.For(definition);   // null: the mod is off, or the library has no such definition
                if (d == null || !d.Steam) return;
                float meanTons = PriceTerms.RoadMph.Average(mph => NetTons(definition, mph));
                float road = 6f * PriceTerms.Pow(PriceTerms.RoadMph.Average(mph => NetTons(definition, mph)), 1.2f);
                float yard = 3f * PriceTerms.Pow(new float[] { 10f, 15f }.Average(mph => NetTons(definition, mph)), 1.2f);
                float thirst = breakdown.ThirstMultiplier;
                if (!GameThirst && !double.IsNaN(d.WaterGalPerMile) && d.WaterGalPerMile > 0) thirst = PriceTerms.Thirst((float)d.WaterGalPerMile, meanTons);
                int water = PriceTerms.ThirstTerm(road + yard, thirst);
                int supplies = breakdown.OnboardSupplies;
                float oilCoal = Designs.OilCoalOf(definition);
                if (oilCoal > 0f && !GameThirst)
                    supplies = PriceTerms.Round(PriceTerms.Capacity(EquipmentPricing.CapacityOf(definition, "rr/water"), EquipmentPricing.CapacityOf(definition, "rr/coal") + oilCoal), 50);
                if (DebugLog.On) Dbg.PriceTerms(breakdown.Water, water, breakdown.ThirstMultiplier, thirst, breakdown.OnboardSupplies, supplies);   // the terms this mod changed, once for each engine design while the log is on
                breakdown = new PriceBreakdown(breakdown.Road, breakdown.Yard, water, thirst, supplies, breakdown.DieselPremium);
            }
            catch (Exception) { }   // the game's breakdown stands
        }

        private static void AfterPrice(CarDefinition definition, ref int __result)
        {
            if (!Switch.Live) return;
            try
            {
                if ((object)definition == null || definition is LocomotiveDefinition || GameThirst) return;
                float oilCoal = Designs.OilCoalOf(definition);
                if (!(oilCoal > 0f) || !definition.CarType.IsTender) return;
                int game = __result;
                __result = PriceTerms.Round(PriceTerms.Capacity(EquipmentPricing.CapacityOf(definition, "rr/water"), EquipmentPricing.CapacityOf(definition, "rr/coal") + oilCoal), 50);
                if (DebugLog.On) Dbg.Price("oil-tender", game, __result);   // one line for each price changed, once a session
            }
            catch (Exception) { }
        }
    }
}
