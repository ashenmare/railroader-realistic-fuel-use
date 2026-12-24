using System;

namespace RealisticFuelUse
{
    // The steam heater car, the game-free half: the car's numbers, what a step of its two tanks does, and its Generator row. The game side is src/HeaterCar.cs; the heat it gives is
    // Heat.Serve through PaxHeat.Step like a diesel's generator; this file only works the tanks, which are the car's REAL load slots (the boxcar's and the baggage car's water slot 0, diesel slot 1; the F7B car's the other way round, found by load id), so a stop, a stand or another
    // mod's car can fill them and the game counts their weight itself.
    // The numbers are estimates: two generators of the 2,500 lb/h class (the F7's figure in Heat.GeneratorCapLbH), 4,000 gal of water and 500 gal of diesel, from the one car with documented
    // tanks (CN 15444: four 500 gal water tanks a generator, two 250 gal fuel tanks) and the 10.4 gal of diesel per 1,000 lb of steam the diesel generators use.
    internal static class Heater
    {
        internal const string DefId = "ashenmare/rfu-steam-heater-car";   // the 40 ft boxcar
        internal const string F7bId = "ashenmare/rfu-f7b-steam-generator-car";   // the F7B hull: the same generators, its own tanks (diesel 1,200 gal in slot 0, water 1,800 gal in slot 1)
        internal const string BaggageId = "ashenmare/rfu-baggage-steam-heater-car";   // the baggage car: the boxcar's tanks in the boxcar's order, frozen once shipped
        internal const string CarType = "SG";
        internal const string WaterLoad = "rr/water", FuelLoad = "rr/diesel-fuel";
        internal const int WaterSlot = 0, FuelSlot = 1;   // the boxcar's, frozen once shipped: a saved load is keyed by its slot
        internal const double WaterCapGal = 4000.0, FuelCapGal = 500.0, GeneratorLbH = 2500.0;
        internal const int Generators = 2;
        internal const double EmptyGal = 0.01;   // a gallon load reads empty under this (the game's Load.ZeroThreshold for gallons)
        internal const double CapLbH = Generators * GeneratorLbH;
        // why the car heats nothing, beside Heat.WhyNone / WhyOff / WhyNoWater: the diesel is out
        internal const int WhyNoFuel = 4;

        // Whether a definition id is a heater car. The tanks are found by load id, never by slot, so a car with the slots in the other order works the same.
        internal static bool IsHeaterId(string id) => string.Equals(id, DefId, StringComparison.Ordinal) || string.Equals(id, BaggageId, StringComparison.Ordinal) || string.Equals(id, F7bId, StringComparison.Ordinal);

        // The diesel a steam rate burns, gallons an hour, and the hours a level lasts at it (infinite when none is drawn).
        internal static double FuelHoursLeft(double gal, double lbPerH)
        {
            double gph = Heat.GenGalPerH(lbPerH);
            return gph > 0.0 ? Math.Max(0.0, gal) / gph : double.PositiveInfinity;
        }

        // One step of `seconds` of the car's tanks at a steam rate (lb an hour). The water fills at a passenger stop (fillGalPerMin, as the diesels' tanks do); steam is made only while BOTH tanks last, so
        // `lasted` is the part of the step the shorter one covered, and the water and the diesel are charged for that long and no longer. The water still fills at a stop for the rest of the step.
        // Levels are gallons; the answers are never under 0 or over the tank.
        internal static void Step(double water, double fuel, double waterCap, double drawLbH, double seconds,
                                  bool atStop, double fillGalPerMin, out double newWater, out double newFuel, out double lasted)
        {
            seconds = double.IsNaN(seconds) ? 0.0 : Math.Max(0.0, seconds);
            double lvlW = Math.Max(0.0, Math.Min(waterCap, double.IsNaN(water) ? 0.0 : water));
            double lvlF = Math.Max(0.0, double.IsNaN(fuel) ? 0.0 : fuel);
            double draw = Math.Max(0.0, drawLbH);
            double use = Heat.GenGalPerH(draw) / 3600.0;   // diesel, gal a second
            double fuelLasts = use > 0.0 ? Math.Min(seconds, lvlF / use) : seconds;
            double waterLasts;
            double w = Heat.TankStep(lvlW, waterCap, draw, fuelLasts, atStop, fillGalPerMin, out waterLasts);
            lasted = waterLasts;
            newFuel = Math.Max(0.0, lvlF - use * lasted);
            double rest = seconds - lasted;
            if (atStop && rest > 0.0) w = Math.Min(waterCap, w + Math.Max(0.0, fillGalPerMin) / 60.0 * rest);
            newWater = w;   // Heat.TankStep and the tail fill above already keep it between 0 and the tank
        }

        // The car's three rows (split from the one Generator row): Steam, the diesel generator's words ("2,300 lb/h, 46% of 5,000"); Water and Fuel, each tank's level and the time it lasts at the steam now
        // ("water 3,200 of 4,000 gal, 3 h 10 m left", "fuel 400 of 500 gal, 24 gal/h, 8 h 2 m left"), ", low" after a time under an hour as the diesels' tanks say it. A tank that is drawing nothing shows its gallons, a full one too.
        // "no water, cars cooling" and "no fuel, cars cooling" are the Steam row's word and the tanks keep their levels; "Heat off" and "idle" likewise.
        internal static void Rows(double lbPerHour, double galPerHour, double cap, double baseCap, int shortCars, int why, bool heating,
                                  double water, double waterCap, double fuel, double fuelCap, out string steam, out string waterRow, out string fuelRow)
        {
            if (why == WhyNoFuel) steam = "no fuel, cars cooling";
            else
            {
                steam = Text.GeneratorSteam(lbPerHour, cap, baseCap, shortCars, why == Heat.WhyOff ? Heat.WhyOff : why == Heat.WhyNoWater ? Heat.WhyNoWater : Heat.WhyNone, heating, false, 0.0);
                if (steam == "none" && (waterCap > 0.0 || fuelCap > 0.0)) steam = "idle";
            }
            double lb = why == Heat.WhyOff ? 0.0 : lbPerHour;   // the valve off draws nothing, so no times
            double gph = why == Heat.WhyOff ? 0.0 : galPerHour;
            double wh = Heat.HoursLeft(water, lb), fh = FuelHoursLeft(fuel, lb);
            waterRow = waterCap > 0.0 ? Text.TankRow(water, waterCap, wh, wh < Heat.TankLowHours) : "none";
            fuelRow = fuelCap > 0.0 ? Text.TankRow(fuel, fuelCap, fh, fh < Heat.TankLowHours, Text.GalPerHour(gph)) : "none";
        }

        // The feed's state word
        internal static string State(int why, bool heating) =>
            why == Heat.WhyOff ? "off" : why == Heat.WhyNoWater ? "no water" : why == WhyNoFuel ? "no fuel" : heating ? "heating" : "idle";
    }

    // Platform fueling, the game-free half: what a station's diesel stand passes to the tanks of a train standing at the stop. The game side is src/PlatformFuel.cs. The hose is one: the rate (gallons a minute of
    // game time, as the generator water's) is shared by the units at the stop, filled in the order they are given (the caller sorts by car id), each to its tank before the next. The stand is asked ONCE for the whole step
    // (Request) and the units split what it GAVE (Split), never what was asked, so the gallons in the tanks are exactly the gallons out of the stand.
    internal static class Platform
    {
        internal const string StopIndustry = "bryson-house", SourceIndustry = "bryson-roundhouse-ops", LoadId = "rr/diesel-fuel";   // the one default pair: Bryson's depot (the passenger stop's industry), its engine service (the stand's storage), the diesel
        internal const int RateDefault = 100, RateMin = 10, RateMax = 1000;   // gallons a minute: the generator water fill's bounds
        internal static string Dir;   // the mod's own folder (platform-fuel.json), set at mod load: here, in a game-free type, so OnModLoad names no game-typed class
        internal const double FullUnder = 0.01;   // room under this is full, and a stand under it is dry (a gallon load reads empty under it: Heater.EmptyGal)

        // The gallons the hose passes in `seconds` at `galPerMin`
        internal static double Budget(double galPerMin, double seconds)
        {
            if (double.IsNaN(galPerMin) || double.IsNaN(seconds)) return 0.0;
            return Math.Max(0.0, galPerMin) / 60.0 * Math.Max(0.0, seconds);
        }

        internal static bool Dry(double stand) => !(stand > FullUnder);

        // The room in a tank, 0 when it is full (or the numbers are not numbers)
        internal static double Room(double level, double capacity)
        {
            if (double.IsNaN(level) || double.IsNaN(capacity)) return 0.0;
            double room = capacity - Math.Max(0.0, level);
            return room > FullUnder ? room : 0.0;
        }

        // What to ask the stand for: the least of the hose's gallons, every unit's room together and what the stand holds. A dry stand (under 0.01 gal) is asked for nothing.
        internal static double Request(double[] room, int n, double budget, double stand)
        {
            if (double.IsNaN(budget) || double.IsNaN(stand) || !(stand > FullUnder) || budget <= 0.0) return 0.0;   // a stand under a hundredth of a gallon is dry (the last of a float's dust is not pumped)
            double want = 0.0;
            for (int i = 0; i < n; i++) want += Math.Max(0.0, room[i]);
            return Math.Min(want, Math.Min(budget, stand));
        }

        // The stand gave `got` gallons: each unit in order takes what its tank has room for, until none is left. Fills gives[0..n) and returns the total given (never more than got).
        internal static double Split(double[] room, int n, double got, double[] gives)
        {
            double left = double.IsNaN(got) ? 0.0 : Math.Max(0.0, got), total = 0.0;
            for (int i = 0; i < n; i++)
            {
                double g = Math.Min(Math.Max(0.0, room[i]), left);
                gives[i] = g; left -= g; total += g;
            }
            return total;
        }
    }

}
