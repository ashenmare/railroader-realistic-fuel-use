using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using Model;
using Model.Definition.Data;
using Model.Ops;

namespace RealisticFuelUse
{
    // The feed's answer (Api.Read): what the mod already knows, read the same way the Fire and Engine tabs read it. Main
    // thread only (Api checks). It writes no key and changes no game state. A steam-line car it is asked about that has no temperature record yet gets one in memory
    // only (CarTemp.Peek: the air of that moment, what the first engine step would use; Recs empties at world load).
    // TrainController.Shared (public static, null outside a world) and its Cars
    // (IReadOnlyCollection<Car>); Car.id (public string) and DisplayName (public string).
    internal static class FeedReader
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static object Read()
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return Api.Error("no railroad is loaded");
            Cfg c = Cfg.Now;
            var locos = new List<object>();
            var paxCars = new List<object>();
            var heaters = new List<object>();
            var answer = new Dictionary<string, object>
            {
                { "api", Api.Version }, { "feed", Api.Feed },
                { "enabled", c.On }, { "honestSteam", c.Honest }, { "fireStates", c.Fire }, { "dieselIdleBurn", c.Diesel },
                { "autoStartStop", c.On }, { "host", StateManager.IsHost },
                { "restartSteamPercent", c.RestartPct }, { "openCocksPercent", c.CocksPct }, { "airLeakPercent", 0 },   // retired in The leaks are real now (airLeaks below); kept at 0 so a reader of the key finds it
                { "airLeaks", c.On && Main.Settings.airLeaks }, { "dieselCompressorRpm", c.On && Compat.DocRuns }, { "brakePipeLeakPsiMin", Main.Settings.brakePipeLeakPsiMin }, { "realAirPumps", c.On && Main.Settings.realAirPumps && !Compat.DocRuns }, { "airPumpRate", Burn.Pump.Mult(Main.Settings.airPumpRate) }, { "joinMuReservoirs", c.On && Main.Settings.joinMuReservoirs }, { "tieDownCars", c.On && Main.Settings.tieDownCars }, { "cylinderBleedPsiMin", Main.Settings.cylinderBleedPsiMin },
                { "platformFuel", c.On && Main.Settings.platformFuel }, { "platformFuelGalPerMin", Main.Settings.platformFuelGalPerMin },   // Added at api 3
                { "minimumPressurePercent", c.MinPct },
                { "grateLimit", (int)c.Tune.GrateCap }, { "bankedLevelPercent", (int)Math.Round(c.Tune.BankFraction * 100) },
                { "hotStandingLossPercent", (int)Math.Round(c.Tune.HotLoss * 100) }, { "litRelightPercent", (int)Math.Round(c.Tune.LitFactor * 100) },
                { "startingResistance", (int)c.Tune.StartLbPerTon }, { "coolingLossPercent", (int)Math.Round(c.Tune.CoolMult * 100) },
                { "convertLaborPercent", Main.Settings.convertLaborPercent }, { "convertLaborMinimum", Main.Settings.convertLaborMinimum },
                { "hookUp", c.HookUp }, { "slackStartCars", c.Tune.SlackCars }, { "injectorTrick", Tuning.InjectorKeys[c.Tune.Injector] },
                { "injectorSize", c.Tune.InjectorShare },
                { "changed", Changed() },
                { "locomotives", locos },
                { "designs", null },
                { "passengerHeat", HeatSummary(false, paxCars, double.NaN, false, false) },   // Added at api 3
                { "passengerCars", paxCars },
                { "heaterCars", heaters },   // Added at api 3
            };
            if (!c.On || !Switch.Live) { answer["designs"] = new Dictionary<string, object>(); return answer; }
            answer["designs"] = DesignsOrEmpty();
            var list = new List<BaseLocomotive>();
            foreach (Car car in tc.Cars)
                if (car is SteamLocomotive || car is DieselLocomotive) list.Add((BaseLocomotive)car);
            list.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            double now = TimeWeather.Now.TotalSeconds;
            foreach (BaseLocomotive l in list)
            {
                if (l is SteamLocomotive s) { if ((object)s.engine != null) locos.Add(WithHeat(SteamEntry(s, c, now), s, false)); }
                else if (l is DieselLocomotive d && !Slug.Is(d) && !Electric.Is(d)) locos.Add(WithHeat(DieselEntry(d), d, true));   // A slug of Locomotive Traction and an electric of Electrification are no engine here: no row
            }
            AddHeat(answer, tc, now, paxCars);
            AddHeaters(tc, heaters);
            return answer;
        }

        // Api.PressureFraction. The record's own figure from the last once-a-second step (Rec.PfNow): a dictionary read for the car and one for its record, nothing allocated.
        // TrainController.TryGetCarForId(string, out Car) (public) answers false for an id it doesn't know (and for null).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double PressureFraction(string carId)
        {
            if (!Switch.Live || !Cfg.Now.On) return double.NaN;
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return double.NaN;
            if (!tc.TryGetCarForId(carId, out Car car)) return double.NaN;
            var s = car as SteamLocomotive;
            if ((object)s == null) return double.NaN;
            Rec r = Steam.Find(s);
            return r == null ? double.NaN : r.PfNow;
        }

        // Added at api 3: passenger heat. "passengerHeat" is {on, setting, passengerClasses, outsideF, raining, cars, heatedCars, heatLbPerHour}; "passengerCars" one entry per steam-line
        // car {id, name, type, heated, heatLbPerHour, outsideF, heatedBy}, the host's (a client's list is empty); each locomotive entry has heatLbPerHour, heatedCars and, for a diesel, heatGalPerHour.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddHeat(Dictionary<string, object> answer, TrainController tc, double now, List<object> paxCars)
        {
            try
            {
                bool on = StateManager.IsHost && HeatTable.On(now);
                if (on) paxCars.AddRange(PaxHeat.FeedCars(tc, now));
                double outF = on ? PaxHeat.Outside(now, out bool _) : double.NaN;
                answer["passengerHeat"] = HeatSummary(on, paxCars, outF, on && PaxHeat.Raining, HeatTable.PcInstalled(now));
            }
            catch (Exception e) { Main.WarnOnce("fail-heat-feed", "Realistic Steam and Fuel Use: the feed's passenger heat failed (logged once): " + PathClean.CleanText(e.Message)); }
        }

        // Added at api 3: one entry per steam heater car, sorted by id: {id, name, heatOn, state, steamLbPerHour, capLbPerHour, ratedLbPerHour, loadPercent, heatedCars, carsShort, waterGal, waterCapacityGal,
        // waterHoursLeft, waterLow, fuelGal, fuelCapacityGal, fuelHoursLeft, fuelLow, waterGalPerHour, fuelGalPerHour}. The tanks are the car's own load slots, so a client has them too; the steam and the cars are the host's,
        // as a client reads them from the car's saved key.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddHeaters(TrainController tc, List<object> into)
        {
            try
            {
                var cars = new List<Car>();
                HeaterCar.Cars(tc, cars);
                foreach (Car car in cars) into.Add(HeaterEntry(car));
            }
            catch (Exception e) { Main.WarnOnce("fail-heater-feed", "Realistic Steam and Fuel Use: the feed's heater cars failed (logged once): " + PathClean.CleanText(e.Message)); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Dictionary<string, object> HeaterEntry(Car car)
        {
            HeaterCar.Figure(car, out double lb, out double gal, out int cars, out double cap, out int shortCars, out int why, out double water, out double waterCap, out double fuel, out double fuelCap);
            double wh = Heat.HoursLeft(water, lb), fh = Heater.FuelHoursLeft(fuel, lb);
            return new Dictionary<string, object>
            {
                { "id", car.id }, { "name", car.DisplayName }, { "heatOn", why != Heat.WhyOff }, { "state", Heater.State(why, cars > 0) },
                { "steamLbPerHour", Num(lb, 1) }, { "capLbPerHour", Num(cap, 0) }, { "ratedLbPerHour", Num(Heater.CapLbH, 0) },
                { "loadPercent", cap > 0 ? Num(Math.Min(100.0, 100.0 * lb / cap), 1) : null }, { "heatedCars", cars }, { "carsShort", shortCars },
                { "waterGal", Num(water, 0) }, { "waterCapacityGal", Num(waterCap, 0) },
                { "waterHoursLeft", double.IsInfinity(wh) ? null : Num(wh, 2) }, { "waterLow", !double.IsInfinity(wh) && wh < Heat.TankLowHours },
                { "fuelGal", Num(fuel, 0) }, { "fuelCapacityGal", Num(fuelCap, 0) },
                { "fuelHoursLeft", double.IsInfinity(fh) ? null : Num(fh, 2) }, { "fuelLow", !double.IsInfinity(fh) && fh < Heat.TankLowHours },
                { "waterGalPerHour", Num(lb > 0 ? lb / Heat.WaterLbPerGal : 0.0, 1) }, { "fuelGalPerHour", Num(gal, 2) },
            };
        }

        internal static Dictionary<string, object> HeatSummary(bool on, List<object> cars, double outF, bool raining, bool passengerClasses)
        {
            double lb = 0.0; int heated = 0;
            foreach (object o in cars)
            {
                var d = (Dictionary<string, object>)o;
                if ((bool)d["heated"]) heated++;
                if (d["heatLbPerHour"] is double v) lb += v;
            }
            return new Dictionary<string, object>
            {
                { "on", on }, { "setting", Heat.SettingWord(Main.Settings.passengerHeat) }, { "passengerClasses", passengerClasses },
                { "outsideF", Num(outF, 1) }, { "raining", raining }, { "cars", cars.Count }, { "heatedCars", heated }, { "heatLbPerHour", Num(lb, 1) },
            };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Dictionary<string, object> WithHeat(Dictionary<string, object> entry, BaseLocomotive loco, bool diesel)
        {
            PaxHeat.Figures(loco, out double lb, out double gal, out int cars, out double cap, out int shortCars, out int why);
            var more = diesel
                ? new Dictionary<string, object> { { "heatLbPerHour", Num(lb, 1) }, { "heatedCars", cars }, { "heatGalPerHour", Num(gal, 2) } }
                : new Dictionary<string, object> { { "heatLbPerHour", Num(lb, 1) }, { "heatedCars", cars } };
            foreach (KeyValuePair<string, object> kv in more) entry[kv.Key] = kv.Value;
            // Added at api 3: the train heat switch ("heatOn", false at Off) and, for a diesel, the steam generator: its ceiling now and the model's, the share of it used, the cars short,
            // the tank in gallons and the hours it lasts at the steam now (null when nothing is drawn or the tank setting is off), and a state word
            entry["heatOn"] = why != Heat.WhyOff;
            entry["heatCut"] = why == Heat.WhyCut;   // A steam engine's heat is cut back for the grade (the pressure fell under load); false for a diesel
            if (diesel) entry["generator"] = Generator(loco, lb, cap, shortCars, why, cars);
            return entry;
        }

        // a diesel's generator block {capLbPerHour (the ceiling now, 0 when it heats nothing), ratedLbPerHour (the model's), loadPercent (0 to 100 or null), carsShort, tankGal (the level; null with the
        // tank setting off), tankCapacityGal, tankHoursLeft (null when not drawing), waterLow (under an hour left), state: "heating", "idle", "off" (the valve), "no water"}
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Dictionary<string, object> Generator(BaseLocomotive loco, double lb, double cap, int shortCars, int why, int cars)
        {
            Rec r = Steam.Find(loco);
            bool tankOn = Main.Settings.generatorTank && r != null;
            double tank = r != null ? r.GenTankGal : 0.0;
            double level = StateManager.IsHost && r != null && !double.IsNaN(r.GenGal) ? r.GenGal : State.ReadGenWater(loco.KeyValueObject);
            if (double.IsNaN(level)) level = tank;
            double hours = tankOn && lb > 0 ? Heat.HoursLeft(level, lb) : double.PositiveInfinity;
            return new Dictionary<string, object>
            {
                { "capLbPerHour", Num(cap, 0) }, { "ratedLbPerHour", Num(r != null ? r.GenCapLbH : 0.0, 0) },
                { "loadPercent", cap > 0 ? Num(Math.Min(100.0, 100.0 * lb / cap), 1) : null }, { "carsShort", shortCars },
                { "tankGal", tankOn ? Num(level, 0) : null }, { "tankCapacityGal", Num(tank, 0) },
                { "tankHoursLeft", double.IsInfinity(hours) ? null : Num(hours, 2) }, { "waterLow", !double.IsInfinity(hours) && hours < Heat.TankLowHours },
                { "state", why == Heat.WhyOff ? "off" : why == Heat.WhyNoWater ? "no water" : cars > 0 ? "heating" : "idle" },
            };
        }

        // One car's feed entry: {id, name, type, heated, heatLbPerHour, outsideF, heatedBy}; an unheated car has 0 lb an hour, the air now, and no engine
        internal static Dictionary<string, object> CarEntry(Car car, double outF, double now)
        {
            HeatRow row = PaxHeat.RowOf(car);
            int kind = PaxHeat.KindOfCar(car);
            CarTemp.Peek(car, kind, now, outF, out double inside, out double comfortS, out int trend);   // the car's remembered temperature at now (nothing moved)
            return new Dictionary<string, object>
            {
                { "id", car.id }, { "name", car.DisplayName }, { "type", Heat.KindNames[kind] },
                { "heated", row != null }, { "heatLbPerHour", FeedReader.Num(row != null ? row.LbH : 0.0, 1) },
                { "outsideF", FeedReader.Num(row != null ? row.OutF : outF, 1) }, { "heatedBy", row?.By },
                { "heatSource", row == null ? null : (row.Station ? (row.Shop ? "shop" : "station") : "engine") },   // added at api 3: who heats it, "engine", "station" (the station's steam line) or "shop" (a repair track's); null when unheated
                // Added at api 3: insideF, the temperature inside, F; and heatShare, the share of its ask the steam met, 0 to 1 (1 at a station, 0 unheated). insideF is the car's REMEMBERED
                // temperature (Thermal) at now, not a steady figure; added with it: insideTrend ("warming", "cooling" or "steady") and the comfort integral, comfortSeconds, with comfortAt, the game second it is as of
                { "insideF", FeedReader.Num(inside, 1) }, { "heatShare", FeedReader.Num(row != null ? row.Frac : 0.0, 3) },
                { "insideTrend", CarTemp.TrendWord(trend) },
                { "comfortSeconds", FeedReader.Num(comfortS, 1) }, { "comfortAt", FeedReader.Num(now, 0) },
            };
        }

        // Every locomotive design the game knows, by definition id (Designs: worked once per world and per settings change). A failure
        // leaves it empty (logged once there) and the rest of the answer stands.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object DesignsOrEmpty()
        {
            try { return Designs.FeedMap(); }
            catch (Exception e) { Main.WarnOnce("fail-designs-feed", "Realistic Steam and Fuel Use: the feed's designs failed (logged once): " + PathClean.CleanText(e.Message)); return new Dictionary<string, object>(); }
        }

        // The keys whose meaning changed, each at the api it last changed. Added keys stay out. A new dictionary
        // each call, so a reader can't change the next answer.
        internal static Dictionary<string, object> Changed() => new Dictionary<string, object>
        {
            { "canMove", 2 }, { "steamMakingLbPerHour", 2 }, { "hoursToMove", 2 }, { "relightCoalLb", 2 },
            { "autoStartStop", 3 },   // was the host's railroad-wide setting, now true whenever the mod is on
        };

        internal static object Num(double v, int places) => double.IsNaN(v) || double.IsInfinity(v) ? null : (object)Math.Round(v, places);

        private static object HoursLeft(bool have, double avg, double quantity) =>
            have && avg > 0.01 && quantity > 0 ? Num(quantity / avg, 2) : null;

        // The slot capacity the game itself uses for a load on a car (the loader, the fuel alerter and the car inspector all
        // call it; a weight load is also limited by its density and the slot's volume), in
        // the load's units. null when there is no car or no slot for the load. Finite, one decimal.
        private static object CapacityOf(Car car, string loadId) => CapacityOf(car, loadId, 1.0);

        // scale: lb of coal as fired a unit of the load stands for (1 for coal and water; an oil-fired engine's gallons, Rec.OilCe)
        private static object CapacityOf(Car car, string loadId, double scale)
        {
            if ((object)car == null) return null;
            car.GetLoadInfo(loadId, out int slot);
            List<LoadSlot> slots = car.Definition.LoadSlots;
            if (slot < 0 || slots == null || slot >= slots.Count) return null;
            return Num(slots[slot].CalculateMaximumCapacity(loadId, car) * scale, 1);
        }

        private static Dictionary<string, object> SteamEntry(SteamLocomotive loco, Cfg c, double now)
        {
            Steam.Look(loco, out BoilerState s, out double p, out double pmax, out double u, out bool can, out Rec r);
            Car fuel = Reflect.FuelCar(loco);
            float coal = 0f, water = 0f;
            if ((object)fuel != null)
            {
                coal = fuel.GetLoadInfo(loco.LocoDefinition.FuelLoadId, out int _)?.Quantity ?? 0f;
                water = fuel.GetLoadInfo("rr/water", out int _)?.Quantity ?? 0f;
            }
            float units = coal;
            if (r.OilCe > 0) coal = (float)(units * r.OilCe);   // An oil-fired engine's coalLb and the rates are lb of coal as fired (the model's own unit); its tank is fuelGal
            bool host = StateManager.IsHost;
            double dc, dw, su, sm;
            if (host) { dc = r.DrawCoal; dw = r.DrawWater; su = r.DrawSteam; sm = r.DrawMaking; }
            else State.ReadDraw(loco.KeyValueObject, out dc, out dw, out double _, out su, out sm);
            double toFull = double.NaN, toMove = double.NaN, relC = double.NaN, relH = double.NaN;
            bool rising = false;
            if (c.Fire) Steam.Outlook(s, can, r, p, u, out rising, out toFull, out toMove, out relC, out relH);
            double ac = 0, aw = 0;
            bool have = r.Roll.Rate(out ac, out aw);
            double wake = State.ReadWake(loco.KeyValueObject, out int wakeLack);   // The saved ready-by, the same on host and client
            Boiler b = r.B;
            // the balance's own figures: the host's alone (a client has the pressure and the rates the host writes)
            bool mine = host && c.Fire;
            BalanceOut o = r.Last;
            bool boosted = BoosterHook.InUse(loco, r);
            double fireCoal = mine ? o.CoalRate : double.NaN;
            return new Dictionary<string, object>
            {
                { "id", loco.id }, { "name", loco.DisplayName }, { "kind", "steam" },
                { "fire", s.Mode == FireMode.Hot ? "hot" : (s.Mode == FireMode.Banked ? "banked" : "out") },
                { "rising", c.Fire && rising },
                { "canMove", can },
                { "falling", c.Fire && Fire.Falling(rising, u, p) }, { "psiPerMinute", c.Fire ? Num(u / 60.0, 2) : null },
                { "pressurePsi", Num(p, 1) }, { "workingPsi", Num(pmax, 1) },
                { "pullBasePsi", Num(r.Pmax, 1) },   // added at api 3: the pressure the pull is rated against (the definition's maximum boiler pressure: a fireless engine's reducer, not its tank); workingPsi for any other engine
                { "superheated", Steam.Superheated(loco, r) }, { "superheaterFitted", Steam.Fitted(loco, r) },
                { "hasTender", (object)fuel != null },
                { "coalLb", Num(coal, 1) }, { "waterGal", Num(water, 1) },
                { "fuelLoadId", r.OilCe > 0 ? loco.LocoDefinition.FuelLoadId : null }, { "fuelGal", r.OilCe > 0 ? Num(units, 1) : null },
                { "fuelCapacityGal", r.OilCe > 0 ? CapacityOf(fuel, loco.LocoDefinition.FuelLoadId) : null },
                { "coalCapacityLb", CapacityOf(fuel, loco.LocoDefinition.FuelLoadId, r.OilCe > 0 ? r.OilCe : 1.0) }, { "waterCapacityGal", CapacityOf(fuel, "rr/water") },
                { "coalLbPerHour", Num(dc, 1) }, { "waterGalPerHour", Num(dw, 1) },
                { "coalHoursLeft", HoursLeft(have, ac, coal) }, { "waterHoursLeft", HoursLeft(have, aw, water) },
                { "steamUsingLbPerHour", Num(su, 1) }, { "steamMakingLbPerHour", Num(sm, 1) },
                { "hoursToFull", Num(toFull, 2) }, { "hoursToMove", Num(toMove, 2) },
                { "relightCoalLb", Num(relC, 0) }, { "relightHours", Num(relH, 2) },
                { "wakeAtSecond", double.IsNaN(wake) ? null : (object)wake },
                { "wakeDaily", State.ReadDaily(loco.KeyValueObject) },
                { "wakeNotLit", wakeLack == House.LackCoal ? "noCoal" : (wakeLack == House.LackWater ? "noWater" : (wakeLack == House.LackTender ? "noTender" : null)) },
                { "boilerTempF", c.Fire ? Num(s.T, 1) : null },
                { "outsideF", c.Fire && b.Wx.On ? Num(b.Wx.F, 0) : null }, { "feedWaterF", c.Fire && b.Wx.On ? Num(Math.Max(Boiler.TFloor, b.Wx.FeedF), 0) : null },   // Weather, added at api 3
                { "boilerRaining", c.Fire && b.Wx.On ? (object)b.Wx.Rain : null },
                { "storeHeatBtu", c.Fire ? Num(b.StoreHeat(s.T, s.Water), 0) : null },
                { "movePsi", c.Fire ? Num(r.Need * r.Pmax, 1) : null },   // of the pull's base (r.Pmax, as MoveTemp has it), not of a fireless tank's top
                { "heatLossBtuPerHour", mine ? Num(o.Loss, 0) : null },
                { "fireHeatBtuPerHour", mine ? Num(o.Fire, 0) : null },
                { "stackWasteBtuPerHour", mine ? Num(o.Waste, 0) : null },
                { "blowOffLbPerHour", mine ? Num(o.BlowRate, 1) : null },
                { "firingRateLbPerSqFtHour", mine && b.Grate > 0 ? Num(fireCoal / b.Grate, 2) : null },
                { "evaporationLbPerLb", mine && fireCoal > 0.01 ? Num(o.Making / fireCoal, 2) : null },
                { "indicatedHp", host ? Num(r.Ihp, 1) : null },
                { "steamLbPerIhpHour", host && r.Ihp > 0 ? Num(r.SteamRate, 2) : null },
                { "steamMaxLbPerHour", c.Fire ? Num(b.SteamMax, 0) : null },
                { "waterBorrowedLb", c.Fire ? Num(s.Borrowed(b), 0) : null },
                { "throttleWaste", host && r.Ihp > 0 ? Num(r.Throttle, 3) : null },
                { "hookUpActive", host ? (object)(c.HookUp && r.HookLead != null) : null },
                { "dropDown", host && c.HookUp && r.HookLead != null ? Num(r.HookLead.Hook.K, 2) : null }, { "grateSqFt", Num(b.Grate, 1) }, { "heatingSurfaceSqFt", Num(b.Hs, 0) },
                { "boilerWaterLb", Num(b.Mw, 0) }, { "boilerSteelLb", Num(b.Ms, 0) }, { "heatLossBtuPerHourF", Num(b.UA, 1) },
                { "engineData", b.Source },
                { "booster", boosted }, { "boosterLb", boosted ? Num(r.BoostLb, 0) : null },   // added in 1.9.3 (api stays 3): a trailing truck booster is fitted and pulling; its starting pull, lb
                { "boosterCutoutMph", boosted ? Num(Booster.CutOutMph, 0) : null }, { "boosterAxleLb", boosted ? Num(r.BoostAxle, 0) : null },   // the speed it cuts out above, mph; the load on its axle, lb
            };
        }

        private static Dictionary<string, object> DieselEntry(DieselLocomotive loco)
        {
            Rec r = Steam.Find(loco);
            State.ReadDiesel(loco.KeyValueObject, out bool off, out bool byAuto, out bool autoOn);
            string id = loco.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel";
            float q = loco.GetLoadInfo(id, out int _)?.Quantity ?? 0f;
            double f;
            if (StateManager.IsHost) f = r == null ? 0 : r.DrawFuel;
            else State.ReadDraw(loco.KeyValueObject, out double _, out double _, out f);
            double a = 0, unused = 0;
            bool have = r != null && r.Roll.Rate(out a, out unused);
            return new Dictionary<string, object>
            {
                { "id", loco.id }, { "name", loco.DisplayName }, { "kind", "diesel" },
                { "engine", off || Diesel.RtbStopped(loco) ? "shutDown" : "running" },
                { "stoppedBy", off ? (byAuto ? "auto" : "hand") : null },
                { "autoStartStopHere", autoOn },
                { "fuelGal", Num(q, 1) }, { "fuelCapacityGal", CapacityOf(loco, id) }, { "fuelGalPerHour", Num(f, 2) },
                { "fuelHoursLeft", HoursLeft(have, a, q) },
            };
        }
    }
}
