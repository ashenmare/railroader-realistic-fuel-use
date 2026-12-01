using System;

namespace RealisticFuelUse
{
    // Steam engines that ARRIVE (since 0.6.0): the game-free half. A steam engine bought new (the shop) or used (the Used Equipment lot) is made in the
    // interchange's bardo when it is ordered and put on the track a day or more later; it comes in cold and dead (fire Out, no pressure, the store at the air's
    // temperature on the day it is delivered), and, if the player asks, with a random share of a full load of coal and water. ArrivalHook.cs is the game side
    // (the one hook, the order's mark, the seat on delivery); this file holds the decisions, with no game reference, so tests/ArrivalCheck.cs can prove them.
    internal static class Arrival
    {
        // the order's mark in the engine's state dictionary: the game second it was made, Int
        internal const string MarkKey = "arr";
        // a mark older than this is not an arrival any more (an order is delivered within a few days; a save from long ago, or the mod switched off for a month, must not
        // freeze a working engine): game days
        internal const double MarkMaxDays = 30.0;
        // the partial load's range, percent of a full load (the settings' defaults; the sliders run PartLo to PartHi)
        internal const int PartMinDefault = 10, PartMaxDefault = 60, PartLo = 0, PartHi = 100;

        // The range as the settings give it: each end held to 0..100, a pair given the wrong way round read the right way round.
        internal static void Range(int minPct, int maxPct, out double lo, out double hi)
        {
            int a = Math.Max(PartLo, Math.Min(PartHi, minPct)), b = Math.Max(PartLo, Math.Min(PartHi, maxPct));
            lo = Math.Min(a, b) / 100.0; hi = Math.Max(a, b) / 100.0;
        }

        // One draw (u, from 0 up to but not including 1) as a share of a full load, always inside the range.
        internal static double Pick(int minPct, int maxPct, double u)
        {
            Range(minPct, maxPct, out double lo, out double hi);
            if (double.IsNaN(u)) u = 0.5;
            return lo + (hi - lo) * Math.Max(0.0, Math.Min(1.0, u));
        }

        // The quantity of a slot that holds `capacity` at that share, in the slot's own units (never over the slot's capacity, never under nothing).
        internal static float Quantity(float capacity, double share)
        {
            if (!(capacity > 0f) || float.IsInfinity(capacity)) return 0f;
            return (float)(capacity * Math.Max(0.0, Math.Min(1.0, share)));
        }

        // Whether the game's schedule says a car is part of a purchase: it filed the car's group with a paid amount above 0 (-1: no group for the car, 0: a group of a return, a loader's or a repair's).
        internal static bool IsPurchase(int paidAmount) => paidAmount > 0;

        // The mark is good for an arrival while it is no older than MarkMaxDays (a clock that went back leaves it good).
        internal static bool Fresh(double mark, double now) => !double.IsNaN(mark) && !double.IsNaN(now) && now - mark <= MarkMaxDays * 86400.0;

        // Dead and cold: fire Out with no bed, no relight, no pressure, the store at the air (Boiler.SettleF: the air, never under TFloor), the glass full (the game has no boiler water to drain).
        internal static BoilerState Cold(Boiler b, BoilerState s)
        {
            BoilerState n = Balance.Jump(b, s, FireMode.Out);
            n.T = b.SettleF; n.Water = b.Mw; n.M = 0.0; n.Start = 0.0; n.Pace = 0; n.PaceMin = 0.0; n.PaceDT = 0.0; n.Lit = false; n.Live = 0.0; n.Boost = 0.0;
            return n;
        }
    }
}
