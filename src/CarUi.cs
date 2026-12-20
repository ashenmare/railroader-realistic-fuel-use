using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Definition.Data;
using Model.Ops;
using Model.Physics;
using UI.Builder;
using UI.CarInspector;

namespace RealisticFuelUse
{
    // The Fire tab (steam) and the Engine tab (diesel) in the car window, locomotives only, on every machine whose world
    // has the mod on (a client: when its host runs it). Rows update in place (the game's Periodic fields); the tab is
    // rebuilt only when the locomotive's saved state or the settings in force change (the host's, on a client). A player
    // below the host's level sees the rows, no buttons.
    internal static class CarUi
    {
        internal const string TabId = "ashenmare.realistic-fuel-use";

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AddTab(CarInspector inspector, UITabbedPanelBuilder tabs)
        {
            if (!Cfg.Now.On) return;
            Car car = Reflect.InspectorCarF.GetValue(inspector) as Car;
            switch (TabKind(car))
            {
                case 1: { SteamLocomotive steam = (SteamLocomotive)car; tabs.AddTab("Fire", TabId, b => Guard(() => BuildSteam(b, steam))); break; }
                case 2: { DieselLocomotive diesel = (DieselLocomotive)car; tabs.AddTab("Engine", TabId, b => Guard(() => BuildDiesel(b, diesel))); break; }
                case 3: { DieselLocomotive diesel3 = (DieselLocomotive)car; tabs.AddTab("Engine", TabId, b => Guard(() => BuildForeign(b, diesel3))); break; }
                // The steam heater car: its Generator row and Heat valve
                case 4: tabs.AddTab("Heater", TabId, b => Guard(() => BuildHeater(b, car))); break;
                // A passenger or baggage car with its heat on (the host's): one row, "Outside 28 F, heated, 130 lb/h of steam"
                default: if (!(car is BaseLocomotive) && PaxHeat.HasTab(car)) tabs.AddTab("Heat", TabId, b => Guard(() => BuildCar(b, car))); break;
            }
        }

        // The purchase window's rows for a locomotive design (Hooks.AfterDetails). The texts are all made before the first row is
        // added, so a throw while working them out adds nothing. A steam design: Max steam (with the grate and the heating surface in
        // its tooltip) when Fire states is on, Boiler pressure, Superheated when Honest steam is on, Drivers; a diesel: Drivers; any
        // other car: nothing. The labels and styles are the game's own AddField rows.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AddDesignRows(UIPanelBuilder b, CarDefinition definition)
        {
            Cfg c = Cfg.Now;
            if (!c.On) return;
            Design d = Designs.For(definition);
            if (d == null) return;
            string max = null, tip = null, boiler = null, sh = null;
            if (d.Steam)
            {
                if (c.Fire && d.MaxSteam >= 5.0) { max = Text.MaxRow(d.MaxSteam);   // Nothing to show (under the 10 lb/h the text rounds to) gives no row, not "0 lb/h"
                    tip = Text.DesignTip(d.Grate, d.GrateSourced, d.Hs, d.HsSourced); }
                boiler = Text.PsiRow(d.Psi);
                if (c.Honest) sh = Text.YesNo(d.Sh);
            }
            string drivers = Text.DriversRow(d.Drivers);
            string top = d.Steam && d.Drivers.Length > 0 ? Text.TopSpeedRow(d.Drivers[0]) : null;   // the game's own range for a steam engine (a diesel shows its own)
            if (max != null) b.AddField("Max steam", max).Tooltip("Max steam", tip);
            if (boiler != null) b.AddField("Boiler pressure", boiler);
            if (sh != null) b.AddField("Superheated", sh);
            if (drivers.Length > 0) b.AddField("Drivers", drivers);
            if (top != null) b.AddField("Top speed", top);
        }

        // Which tab a car gets: 1 the Fire tab (steam), 2 the Engine tab (a diesel with an engine the mod runs: the game's own DieselPrimeMover, or
        // another mod's prime mover with horsepower, Diesel.Engine), 3 the one-line Engine tab for a diesel with none, 0 none (and 0 for a slug of Locomotive Traction).
        // a diesel whose prime mover has no horsepower (Tetz's Diesel Traction slugs, its dig 1 and 3) is not one the mod runs or
        // can shut down: it gets a note and no controls. Tetz's diesel-hydraulics have an engine: the Engine tab, stopped through IPrimeMover.Running.
        internal static int TabKind(Car car)
        {
            if (car is SteamLocomotive) return 1;
            if (!(car is BaseLocomotive) && HeaterCar.IsHeater(car)) return 4;   // The steam heater car
            if (car is DieselLocomotive diesel && diesel.primeMover != null) return Slug.Is(diesel) || Electric.Is(diesel) ? 0 : (Diesel.Engine(diesel) ? 2 : 3);   // A slug of Locomotive Traction, or an electric of Electrification, gets no tab at all (the one-line note tab is for another mod's engine)
            return 0;
        }

        // The heat tab of a passenger car: its row reads the engines' rows as they change (Periodic), nothing is rebuilt
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BuildCar(UIPanelBuilder b, Car car)
        {
            b.FieldLabelWidth = LabelWidth;
            b.AddField("Heat", Safe(() => PaxHeat.CarText(car)), UIPanelBuilder.Frequency.Periodic);
            b.AddExpandingVerticalSpacer();
        }

        // The steam heater car's tab: the Generator row (its steam, its share of the ceiling, the diesel an hour, the time each tank lasts, from the car's own slots) and the Heat valve for a player who may
        // change the car (the host's word, saved on the car like an engine's). The rows read live (Periodic); the tab rebuilds only when the saved switch flips.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BuildHeater(UIPanelBuilder b, Car car)
        {
            b.FieldLabelWidth = LabelWidth;
            bool may = Control.MayChange(car);
            Watch(b, car);
            b.AddField("Steam", Safe(() => HeaterCar.RowText(car, 0)), UIPanelBuilder.Frequency.Periodic).Tooltip("Steam", "The generator's steam and its share of the most it can make.");
            b.AddField("Water", Safe(() => HeaterCar.RowText(car, 1)), UIPanelBuilder.Frequency.Periodic).Tooltip("Water", "The water tank and how long it lasts.");
            b.AddField("Fuel", Safe(() => HeaterCar.RowText(car, 2)), UIPanelBuilder.Frequency.Periodic).Tooltip("Fuel", "The diesel tank, the diesel an hour and how long it lasts.");
            if (may)
                b.AddFieldToggle("Heat valve", () => !State.ReadHeatOff(car.KeyValueObject), v => Click(car, v ? Requests.HeatOn : Requests.HeatOff), true)
                      .Tooltip("Heat valve", "Off: this car heats no cars.");
            b.AddExpandingVerticalSpacer();
        }

        // The engine's heat rows: "Train heat" with a steam engine's lb an hour, or a diesel's generator as "Steam" (its lb an hour and share of the ceiling), "Water" (the tank and its time) and "Gen fuel"
        // (the gallons an hour), when the heat is on (a client: when the host has written figures). The diesel's one Generator row is those three rows. with the train heat switch under it for a player
        // who may change the engine (host's word, saved on the engine). None of them show unless a passenger car is coupled to the engine (PaxHeat.CutHasPassengers); the tab rebuilds when that changes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddHeatRow(UIPanelBuilder b, BaseLocomotive loco, bool diesel, bool may)
        {
            bool pax = PaxHeat.CutHasPassengers(loco);
            WatchCut(b, loco, pax);
            if (!pax) return;
            if (!PaxHeat.ShowRow(loco))
            {   // no heat season: a diesel with a generator tank still shows its level (to top it up before a run)
                if (diesel && HasTank(loco)) b.AddField("Water", Safe(() => IdleText(loco)), UIPanelBuilder.Frequency.Periodic).Tooltip("Water", "The generator's water tank.");
                return;
            }
            if (diesel)
            {
                b.AddField("Steam", Safe(() => HeatText(loco, true, 0)), UIPanelBuilder.Frequency.Periodic).Tooltip("Steam", "The generator's steam and its share of the most it can make.");
                if (HasTank(loco)) b.AddField("Water", Safe(() => HeatText(loco, true, 1)), UIPanelBuilder.Frequency.Periodic).Tooltip("Water", "The generator's water tank and how long it lasts.");
                b.AddField("Gen fuel", Safe(() => HeatText(loco, true, 2)), UIPanelBuilder.Frequency.Periodic).Tooltip("Gen fuel", "The diesel the generator burns an hour.");
            }
            else b.AddField("Train heat", Safe(() => HeatText(loco, false)), UIPanelBuilder.Frequency.Periodic);
            if (may) b.AddFieldToggle("Heat valve", () => !State.ReadHeatOff(loco.KeyValueObject), v => Click(loco, v ? Requests.HeatOn : Requests.HeatOff), true)
                      .Tooltip("Heat valve", "Off: this engine heats no cars.");
        }

        // Rebuild the tab when a passenger car is coupled to the engine or the last one is uncoupled: Car.OnCoupledDidChange fires (from the car's Update) on every car of a cut whose coupling changed
        // (Car.HandleCoupledChange asks for it). The panel drops the hook when it rebuilds or closes (UIPanel.UnregisterForEvents).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WatchCut(UIPanelBuilder b, BaseLocomotive loco, bool paxNow)
        {
            UIPanelBuilder panel = b;
            Action changed = () =>
            {
                try { if (PaxHeat.CutHasPassengers(loco) != paxNow) panel.Rebuild(); }
                catch (Exception) { }
            };
            loco.OnCoupledDidChange += changed;
            b.AddObserver(new Unhook(() => loco.OnCoupledDidChange -= changed));
        }

        private sealed class Unhook : IDisposable
        {
            private Action _undo;
            internal Unhook(Action undo) { _undo = undo; }
            public void Dispose() { Action u = _undo; _undo = null; if (u != null) u(); }
        }

        private static bool HasTank(BaseLocomotive loco)
        {
            Rec r = Steam.Find(loco);
            return Main.Settings.generatorTank && r != null && r.GenTankGal > 0.0;
        }

        private static double TankLevel(BaseLocomotive loco, Rec r)
        {
            double level = StateManager.IsHost && r != null && !double.IsNaN(r.GenGal) ? r.GenGal : State.ReadGenWater(loco.KeyValueObject);
            return double.IsNaN(level) ? r.GenTankGal : level;   // no level saved is a full tank
        }

        // Out of the heat season the Water row is the tank alone: "1,800 of 1,800 gal"; with the valve off, "Heat off, 1,800 of 1,800 gal".
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string IdleText(BaseLocomotive loco)
        {
            Rec r = Steam.Find(loco);
            if (r == null) return "";
            string tank = Text.TankRow(TankLevel(loco, r), r.GenTankGal, double.PositiveInfinity, false);
            return State.ReadHeatOff(loco.KeyValueObject) ? "Heat off, " + tank : tank;
        }

        // row: 0 the Steam row (the steam engine's one "Train heat" line ignores it), 1 the Water row, 2 the Gen fuel row.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string HeatText(BaseLocomotive loco, bool diesel, int row = 0)
        {
            PaxHeat.Figures(loco, out double lb, out double gal, out int cars, out double cap, out int shortCars, out int why);
            if (!diesel) return why == Heat.WhyOff ? "Heat off" : why == Heat.WhyCut ? Text.TrainHeatCut(lb) : Text.TrainHeat(lb);
            Rec r = Steam.Find(loco);
            double tank = r != null ? r.GenTankGal : 0.0;
            double level = r != null ? TankLevel(loco, r) : tank;
            bool tankOn = Main.Settings.generatorTank;
            if (row == 1) return tankOn && tank > 0 ? Text.TankRow(level, tank, Heat.HoursLeft(level, lb), Heat.HoursLeft(level, lb) < Heat.TankLowHours) : "";
            if (row == 2) { string g = Text.GalPerHour(gal); return g.Length > 0 ? g : "none"; }
            string steam = Text.GeneratorSteam(lb, cap, r != null ? r.GenCapLbH : 0.0, shortCars, why, cars > 0, tankOn, tank);
            return steam + (r?.HeatHeld == true ? ", auto stop held" : "");
        }

        // The note tab: no controls, no rates, and nothing of that engine touched.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BuildForeign(UIPanelBuilder b, DieselLocomotive loco)
        {
            b.FieldLabelWidth = LabelWidth;
            b.AddField("Fuel", "The game's own. This engine's prime mover comes from another mod.");
        }

        // The width of the field labels on this mod's two tabs, px (the game's default is 150). The labels are the game's all-caps
        // 12 pt Montserrat; the longest here, RELIGHT, is 54 px (measured from the font asset), so 90 leaves room (the Max steam label, 74 px, is the next longest) and gives the
        // value column the rest of the window. UIPanelBuilder is a struct and the game resets the width to null on every build:
        // each tab builder sets it on its own copy, first, before any row (a helper would set a copy of the copy).
        private const float LabelWidth = 90f;

        private static void Guard(Action build)
        {
            try { if (Hooks.UiLive) build(); }
            catch (Exception e) { Hooks.UiFailed("the Fire tab", e); }
        }

        private static Func<string> Safe(Func<string> f) => () =>
        {
            try { return Switch.Live ? f() : ""; }
            catch (Exception) { return ""; }
        };

        private static void Click(Car loco, int code)
        {
            try { if (Switch.Live) Control.Ask(loco, code); }
            catch (Exception e) { Hooks.Failed("a fire or engine button", e); }
        }

        // Rebuild the tab when what shapes it changes (the fire's mode and the superheat switch; the diesel's state and switch),
        // or the settings in force do (World.ObserveCfg). Other writes of the saved state (the pressure of a boiler with
        // no fire, written a psi at a time while it works) leave the tab alone: its rows are Periodic and read live.
        private static void Watch(UIPanelBuilder b, Car loco)
        {
            UIPanelBuilder panel = b;
            Action rebuild = () => { try { panel.Rebuild(); } catch (Exception) { } };
            string shape = State.Shape(loco.KeyValueObject);
            b.AddObserver(loco.KeyValueObject.Observe(State.StateKey, _ =>
            {
                try { if (State.Shape(loco.KeyValueObject) != shape) rebuild(); }
                catch (Exception) { rebuild(); }
            }, false));
            IDisposable cfg = World.ObserveCfg(rebuild);
            if (cfg != null) b.AddObserver(cfg);
        }

        private static string ModeName(FireMode m) => m == FireMode.Hot ? "Hot" : (m == FireMode.Banked ? "Banked" : "Out");

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BuildSteam(UIPanelBuilder b, SteamLocomotive loco)
        {
            b.FieldLabelWidth = LabelWidth;   // steam
            Cfg c = Cfg.Now;
            bool may = Control.MayChange(loco);
            Watch(b, loco);
            if (!c.On) { b.AddField("Fire", "Off"); return; }
            // A fireless engine has no fire, no coal and no tender water: its pressure, its charge and its steam
            if (c.Fire && FuelOil.IsFireless(loco.LocoDefinition))
            {
                b.AddField("Fire", "None, fireless");
                b.AddField("Boiler", Safe(() => BoilerText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Outside", Safe(() => OutsideText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Charge", Safe(() => ChargeText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Steam", Safe(() => SteamText(loco)), UIPanelBuilder.Frequency.Periodic);
                AddShareRows(b, loco, may, true);
                string files = EngineData.FilesOf(loco.DefinitionInfo?.Identifier);
                if (files != null) b.AddField("Data", files);
                b.AddExpandingVerticalSpacer();
                return;
            }
            if (c.Fire)
            {
                Steam.Look(loco, out BoilerState fs, out double _, out double _, out double _, out bool _, out Rec fr);
                if (may)
                    b.AddField("Fire", b.ButtonStrip(s =>
                    {
                        s.AddButtonSelectable("Hot", fs.Mode == FireMode.Hot, () => Click(loco, Requests.Hot));
                        s.AddButtonSelectable("Banked", fs.Mode == FireMode.Banked, () => Click(loco, Requests.Banked));
                        // the tooltip is asked for each time it shows, so it is the relight from now
                        s.AddButtonSelectable("Out", fs.Mode == FireMode.Out, () => Click(loco, Requests.Out))
                         .Tooltip(() => new TooltipInfo("Out", SafeText(() => "Relight to Hot: " + RelightText(loco))));
                    }));
                else b.AddField("Fire", ModeName(fs.Mode));
                b.AddField("Boiler", Safe(() => BoilerText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Outside", Safe(() => OutsideText(loco)), UIPanelBuilder.Frequency.Periodic);
                // while the bed of a fire put Out burns, the tab says so, with a button to drop it (the tab rebuilds when the saved "ob" flips)
                bool burning = fs.Mode == FireMode.Out && fs.M > 0;
                if (burning)
                {
                    b.AddField("Out", Safe(() => OutText(loco)), UIPanelBuilder.Frequency.Periodic);
                    if (may) b.AddButton("Dump fire", () => Click(loco, Requests.DumpFire));
                }
                if (fs.Mode == FireMode.Out) b.AddField("Relight", Safe(() => RelightText(loco)), UIPanelBuilder.Frequency.Periodic);
                AddShareRows(b, loco, may, false);
                AddHeatRow(b, loco, false, may);
                b.AddField("Steam", Safe(() => SteamText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Max steam", Safe(() => MaxText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Grate", Safe(() => GrateText(loco)), UIPanelBuilder.Frequency.Periodic);
                b.AddField("Firing", SafeText(() => Steam.Find(loco)?.OilCe > 0 ? "Oil burner" : (Steam.StokerFed(loco, out string _) ? "Stoker" : "Hand-fired")));   // The same decision the smoke makes (a switcher is hand-fired, then the weight rule); an oil-fired engine has a burner (the record's OilCe)
                // While the Glass flag is on (the saved "gb", the same on host and client; the tab rebuilds when it flips)
                if (State.ReadGlass(loco.KeyValueObject))
                    b.AddField("Glass", Safe(() => GlassText(loco)), UIPanelBuilder.Frequency.Periodic);
            }
            b.AddField(Steam.Find(loco)?.OilCe > 0 ? "Fuel" : "Coal", Safe(() => SteamFuelText(loco, true)), UIPanelBuilder.Frequency.Periodic);
            b.AddField("Water", Safe(() => SteamFuelText(loco, false)), UIPanelBuilder.Frequency.Periodic);
            string dataFiles = EngineData.FilesOf(loco.DefinitionInfo?.Identifier);
            if (dataFiles != null) b.AddField("Data", dataFiles);   // the player's own files this engine's figures came from
            if (c.Honest) b.AddField("Superheater", SafeText(() => SafeFitted(loco) ? "Fitted" : "None"));   // Read only (the engine's design, or the shop's Add superheater job)
            if (SafeShows(loco)) AddBoosterRow(b, loco);
            if (SafeOffers(loco)) b.AddField("Curves", b.ButtonStrip(s => s.AddButton("Performance curves", () => CurveWindow.Open(loco)))).Tooltip("Performance curves", "Pull, power and steam against speed.");
            b.AddExpandingVerticalSpacer();
        }

        private static bool SafeOffers(BaseLocomotive loco)
        {
            try { return CurveWindow.Offers(loco); }
            catch (Exception) { return false; }
        }

        private static bool SafeShows(SteamLocomotive loco)
        {
            try { return BoosterHook.Shows(loco); }
            catch (Exception) { return false; }
        }

        // The booster: its state ("None", "Fitted, cut out", "Cut in, 9,780 lb", read live), and a button the host uses to buy it (with its price) or take it off. A client sees the same
        // button greyed: buying is the host's. The tab rebuilds when the saved "bst" flips (State.Shape). Every other condition (owned, not leased, standing still, the money) is
        // answered at the click.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddBoosterRow(UIPanelBuilder b, SteamLocomotive loco)
        {
            bool fitted = BoosterHook.Fitted(loco);
            b.AddField("Booster", Safe(() => BoosterHook.RowText(loco)), UIPanelBuilder.Frequency.Periodic)
             .Tooltip("Booster", "A small engine on the trailing truck. It cuts in under 21 mph and out above 35.");
            string carId = loco.id;
            string label = fitted ? "Remove booster" : "Buy booster, " + OilTwin.Money(BoosterHook.PriceOf(loco));
            b.AddButton(label, () => BoosterHook.AskSafe(carId, !fitted)).Disable(!StateManager.IsHost);
        }

        // Steam from a hot engine: the switch on the engine to be warmed or charged (a request code, the host checks it), and a line while steam moves
        // ("Blower steam from NP 3000 at 2,500 lb/h" on a lit receiver, "Warming from" an unlit one, "Charging from" a fireless one; "Feeding NP 40 at 2,500 lb/h" on the donor; with no rate, "..., waiting for spare steam" and "..., no spare steam").
        // The rows rebuild with the saved switch and partner names (State.Shape); the rate is a Periodic read.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddShareRows(UIPanelBuilder b, SteamLocomotive loco, bool may, bool fireless)
        {
            KeyValueObject kv = loco.KeyValueObject;
            bool on = State.ReadShareOn(kv);
            if (may) b.AddField("Hot steam", b.ButtonStrip(s =>
            {
                s.AddButtonSelectable("Take", on, () => Click(loco, Warm.OnCode));
                s.AddButtonSelectable("Off", !on, () => Click(loco, Warm.OffCode));
            }));
            State.ReadShare(kv, out string from, out string to, out int _);
            if (from.Length > 0 || to.Length > 0) b.AddField("Hose", Safe(() => ShareText(loco, fireless)), UIPanelBuilder.Frequency.Periodic);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ShareText(SteamLocomotive loco, bool fireless)
        {
            KeyValueObject kv = loco.KeyValueObject;
            bool lit = State.ReadMode(kv) != FireMode.Out || State.ReadOutBed(kv);
            return Warm.Row(loco, fireless, lit);
        }

        private static string SafeText(Func<string> f)
        {
            try { return Switch.Live ? f() : ""; }
            catch (Exception) { return ""; }
        }

        // "burning down, 40% left": an Out bed (the host's own, a client's from the host's last write, at most one 5% step old)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string OutText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState s, out double _, out double _, out double _, out bool _, out Rec _);
            return s.Mode == FireMode.Out && s.M > 0 ? Text.OutBurning(Balance.BedLeft(s)) : "";
        }

        // "about 1,300 lb coal, 2 h": the relight to Hot from the boiler now (Steam.Outlook)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string RelightText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState s, out double p, out double _, out double u, out bool can, out Rec r);
            Steam.Outlook(s, can, r, p, u, out bool _, out double _, out double _, out double coal, out double hours);
            return r.OilCe > 0 ? Text.RelightOil(coal / r.OilCe, hours) : Text.Relight(coal, hours);
        }

        // "using 4,210 lb/h, making 4,210 lb/h": the host's own figures, or on a client the host's as published
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SteamText(SteamLocomotive loco)
        {
            Rec r = Steam.Find(loco);
            double u, m;
            if (StateManager.IsHost) { u = r == null ? 0 : r.DrawSteam; m = r == null ? 0 : r.DrawMaking; }
            else State.ReadDraw(loco.KeyValueObject, out double _, out double _, out double _, out u, out m);
            return Text.SteamRow(u, m);
        }

        // "1,200 lb low": the water borrowed from the glass (the host's own, a client's from the host's last write); "..., refilling, about 4 m" while fed > used
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GlassText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState s, out double _, out double _, out double _, out bool _, out Rec r);
            double used, fed;   // lb/h, the Steam and Water rows' own figures: the host's, and on a client as the host published them
            if (StateManager.IsHost) { used = r.DrawSteam; fed = r.DrawWater * Burn.LbPerGal; }
            else { State.ReadDraw(loco.KeyValueObject, out double _, out double w, out double _, out used, out double _); fed = w * Burn.LbPerGal; }
            return Text.Glass(s.Borrowed(r.B), fed - used);
        }

        // "106 lb/sq ft an hour of 150, bed 38 lb/sq ft": the coal rate over the grate against the Grate limit, and the coal on the grate; an oil
        // engine reads its burner in gallons, no bed. The host's own figures, a client's from the host's draw and "fw" writes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GrateText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState s, out double _, out double _, out double _, out bool _, out Rec r);
            double coal;
            if (StateManager.IsHost) coal = r.DrawCoal;
            else State.ReadDraw(loco.KeyValueObject, out coal, out double _, out double _);
            if (r.OilCe > 0) return Text.BurnerRow(coal / r.OilCe, r.B.CapRate * r.B.Grate / r.OilCe);
            return Text.GrateRow(coal, r.B.Grate, r.B.CapRate, s.M);   // the engine's own limit: the setting, or 249/150 of it for a modern fire (SuperPower)
        }

        // "6,200 lb/h": the most steam the fire makes at the grate limit (Boiler.SteamMax; the settings are the host's on a client)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string MaxText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState _, out double _, out double _, out double _, out bool _, out Rec r);
            return Text.MaxRow(r.B.SteamMax);
        }

        private static bool SafeFitted(SteamLocomotive loco)
        {
            try { return Steam.Fitted(loco, Steam.Find(loco)); }
            catch (Exception) { return false; }
        }

        // "34 F, rain": the air the boiler works in, the host's own or a client's from the host's publish; "70 F, no weather" where there is no table
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string OutsideText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState _, out double _, out double _, out double _, out bool _, out Rec r);
            Air a = r.B.Wx;
            return Text.OutsideRow(a.On, a.F, a.Rain);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string BoilerText(SteamLocomotive loco)
        {
            Steam.Look(loco, out BoilerState s, out double p, out double pmax, out double u, out bool can, out Rec r);
            Steam.Outlook(s, can, r, p, u, out bool rising, out double full, out double move, out double _, out double _);
            // a fireless store filling at the spout reads "rising" with no rate (its pressure rate is the draw's, which can be a fall; the jump the spout makes is not in it)
            return Text.Boiler(p, pmax, rising, Fire.Falling(rising, u, p), full, move, rising && r.Fireless && u < 0 ? 0.0 : u / 60.0);
        }

        // A fireless engine's Charge row: the charge alone (Text.ChargeRow); the draw is on the Steam row
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ChargeText(SteamLocomotive loco)
        {
            Car fuel = Reflect.FuelCar(loco);
            if ((object)fuel == null) return "No tender";
            string id = loco.LocoDefinition.FuelLoadId;
            float q = fuel.GetLoadInfo(id, out int slot)?.Quantity ?? 0f;
            Steam.Look(loco, out BoilerState _, out double _, out double _, out double u, out bool _, out Rec r);
            double now = Game.TimeWeather.Now.TotalSeconds;
            bool filling = r.Fill.Filling(now);
            // a hose fills too, and stops at the donor's pressure, not the tank's top: the host knows it, a client reads the pressure's own climb the host carried (as Steam.Outlook does)
            bool hose = filling && (StateManager.IsHost ? r.WarmBtuH > 0 : u > 0.5);
            double room = 0.0, rate = 0.0;
            if (filling && !hose) { rate = r.Fill.Rate(now); room = Steam.ChargeRoom(fuel, slot, r, q); }
            double ac = 0, aw = 0, rc = 0, rw = 0;
            bool have = r.Roll.Rate(out ac, out aw);
            bool recent = have && r.Roll.Recent(out rc, out rw);
            return Text.ChargeRow(filling, hose, room, rate, have, ac, q, recent, rc);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SteamFuelText(SteamLocomotive loco, bool coal)
        {
            Car fuel = Reflect.FuelCar(loco);
            if ((object)fuel == null) return "No tender";
            float q = fuel.GetLoadInfo(coal ? loco.LocoDefinition.FuelLoadId : "rr/water", out int _)?.Quantity ?? 0f;
            Rec r = Steam.Find(loco);
            double nowRate;
            if (StateManager.IsHost) nowRate = r == null ? 0 : (coal ? r.DrawCoal : r.DrawWater);
            else { State.ReadDraw(loco.KeyValueObject, out double dc, out double dw, out double _); nowRate = coal ? dc : dw; }
            double ac = 0, aw = 0, rc = 0, rw = 0;
            bool have = r != null && r.Roll.Rate(out ac, out aw);
            bool recent = have && r.Roll.Recent(out rc, out rw);
            if (coal && r != null && r.OilCe > 0)   // The model's rates are lb of coal as fired; an oil tank is read in gallons
                return Text.FuelRow(nowRate / r.OilCe, "gal", have, ac / r.OilCe, q, recent, rc / r.OilCe);
            return Text.FuelRow(nowRate, coal ? "lb" : "gal", have, coal ? ac : aw, q, recent, coal ? rc : rw);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BuildDiesel(UIPanelBuilder b, DieselLocomotive loco)
        {
            b.FieldLabelWidth = LabelWidth;   // diesel
            Cfg c = Cfg.Now;
            bool may = Control.MayChange(loco);
            Watch(b, loco);
            if (!c.On) { b.AddField("Engine", "Off"); return; }
            State.ReadDiesel(loco.KeyValueObject, out bool off, out bool byAuto, out bool autoOn);
            bool rtbStop = !off && Diesel.RtbStopped(loco);   // Stopped by Rex's Tool Box: shown as shut down
            string stopName = byAuto ? Text.AutoStopButton : Text.ShutNote;   // an auto stop names itself on the button (the world tag says Auto stop)
            if (may)
                b.AddField("Engine", b.ButtonStrip(s =>
                {
                    s.AddButtonSelectable("Run", !off && !rtbStop, () => Click(loco, Requests.Start));
                    s.AddButtonSelectable(stopName, off || rtbStop, () => Click(loco, Requests.ShutDown));
                }));
            else b.AddField("Engine", off || rtbStop ? stopName : "Running");
            if (c.Diesel) b.AddField("Fuel", Safe(() => DieselFuelText(loco)), UIPanelBuilder.Frequency.Periodic);
            AddHeatRow(b, loco, true, may);
            // Every diesel has its own switch, always shown (no railroad-wide setting stands over it); a request like the buttons above
            b.AddFieldToggle("Auto start-stop", () => autoOn, v => Click(loco, v ? Requests.AutoOn : Requests.AutoOff), may)
             .Tooltip("Auto start-stop", "Shuts down after 10 idle minutes; starts when used.");
            if (Main.Settings.engineSounds) { try { AddSoundRow(b, loco); } catch (Exception e) { Hooks.UiFailed("the sound choice", e); } }
            if (SafeOffers(loco)) b.AddField("Curves", b.ButtonStrip(s => s.AddButton("Performance curves", () => CurveWindow.Open(loco)))).Tooltip("Performance curves", "Pull, power and fuel against speed.");
            b.AddExpandingVerticalSpacer();
        }

        // Which installed sound set is this engine's whole sound, start and stop too (SoundPick). Shown when a set is installed here or one is saved on the engine.
        // A write goes through the game's property path (a client's is checked at the host against the control level, Hooks.AfterAuth).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddSoundRow(UIPanelBuilder b, DieselLocomotive loco)
        {
            string stored = State.ReadSound(loco.KeyValueObject);
            if (SoundPacks.All.Count == 0 && stored == null) return;
            List<string> labels = SoundPick.Labels(SoundPacks.All, stored, out int sel);
            if (Control.MayPick(loco))
                b.AddField("Sounds", b.AddDropdown(labels, sel, i => PickSound(loco, SoundPick.ValueAt(labels, i, stored)))).Tooltip("Sounds", "The engine's sound.");
            else b.AddField("Sounds", labels[sel]);
        }

        private static void PickSound(DieselLocomotive loco, string value)
        {
            if (value != null && value.Length > State.SoundMaxChars) return;   // a name this long is not a pack's; it would read as unset anyway
            try { if (Switch.Live) loco.KeyValueObject[State.SoundKey] = value == null ? KeyValue.Runtime.Value.Null() : KeyValue.Runtime.Value.String(value); }
            catch (Exception e) { Hooks.Failed("the sound choice", e); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string DieselFuelText(DieselLocomotive loco)
        {
            string id = loco.DefinitionInfo.Definition is Model.Definition.Data.LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel";
            float q = loco.GetLoadInfo(id, out int _)?.Quantity ?? 0f;
            Rec r = Steam.Find(loco);
            double nowRate;
            if (StateManager.IsHost) nowRate = r == null ? 0 : r.DrawFuel;
            else { State.ReadDraw(loco.KeyValueObject, out double _, out double _, out double f); nowRate = f; }
            double a = 0, unused = 0, ra = 0;
            bool have = r != null && r.Roll.Rate(out a, out unused);
            bool recent = have && r.Roll.Recent(out ra, out unused);
            string row = Text.FuelRow(nowRate, "gal", have, a, q, recent, ra);
            return StateManager.IsHost && PlatformFuel.IsFilling(loco) ? row + Text.FillingWord : row;   // The host's own figure; a client's window does not say it
        }
    }
}
