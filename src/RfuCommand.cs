using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using Model;
using Model.Ops;

namespace RealisticFuelUse
{
    // The /rfu console command (0.2.1, a test tool): on the selected locomotive, host only and only with cheats on (the gate the
    // game's own /set uses). /rfu shows the boiler; /rfu pressure <psi> sets it; /rfu fire hot|banked|out switches the fire at
    // once. Hooked as a prefix on the game's slash command dispatcher that answers only "/rfu" and leaves every other line to
    // the game (Hooks.BeforeConsole).
    internal static class RfuCommand
    {
        internal const string Usage = "Usage: /rfu, /rfu pressure <psi>, /rfu fire hot|banked|out, /rfu charge <lb>";

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Run(string[] a)
        {
            // StateManager.IsHost (static bool), FeatureEnables.CanSetProperties (static bool: sandbox or /debug on, the
            // gate of /set), TrainController.Shared.SelectedCar (the selected car)
            if (!StateManager.IsHost) return "Only the host can use /rfu.";
            if (!FeatureEnables.CanSetProperties) return "Cheats are off. Turn them on with /debug on.";
            if (!Cfg.Now.On) return "Realistic Steam and Fuel Use is off in its settings.";
            BaseLocomotive loco = TrainController.Shared.SelectedCar as BaseLocomotive;
            if (loco == null) return "Select a locomotive first.";
            if (a.Length == 1) return Show(loco);
            string sub = a[1].ToLowerInvariant();
            if (sub != "pressure" && sub != "fire" && sub != "charge") return Usage;
            if (!(loco is SteamLocomotive steam)) return "/rfu " + sub + " is for steam engines.";
            if (sub == "charge") return Charge(steam, a);   // 0.6.0, a test tool for a fireless engine (no charging point yet)
            if (sub == "fire" && FuelOil.IsFireless(steam.LocoDefinition)) return "A fireless engine has no fire.";
            if (!Cfg.Now.Fire) return "Fire states are off in the settings.";
            if (a.Length != 3) return Usage;
            // the argument first: a bad one is answered before the boiler is read
            if (sub == "pressure" && !(double.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && !double.IsNaN(v) && !double.IsInfinity(v)))
                return "Not a number: " + a[2] + ". " + Usage;
            if (sub == "fire" && FireOf(a[2]) < 0) return "Not a fire: " + a[2] + ". " + Usage;
            Rec r = Steam.RecFor(steam);
            if (!r.Known) return "The boiler isn't read yet; try again in a moment.";
            return sub == "pressure" ? SetPressure(steam, r, a[2]) : SetFire(steam, r, a[2]);
        }

        // /rfu charge <lb>: the fireless engine's slot set to that many lb of steam (up to the store's capacity); the store follows at the next second. Cheats on, host only (checked above).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Charge(SteamLocomotive steam, string[] a)
        {
            if (!FuelOil.IsFireless(steam.LocoDefinition)) return "/rfu charge is for fireless engines.";
            if (a.Length != 3 || !(double.TryParse(a[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double lb) && !double.IsNaN(lb) && !double.IsInfinity(lb) && lb >= 0))
                return "Not a charge: " + (a.Length > 2 ? a[2] : "") + ". " + Usage;
            if (!Cfg.Now.Fire) return "Fire states are off in the settings.";
            Rec r = Steam.RecFor(steam);
            if (!r.Known) return "The engine isn't read yet; try again in a moment.";
            Car fuel = Reflect.FuelCar(steam);
            int slot = (object)fuel == null ? -1 : Steam.SlotFor(fuel, Fireless.LoadId);
            if (slot < 0) return "No steam slot on this engine.";
            double q = Math.Min(lb, Fireless.Capacity(r.B));
            fuel.SetLoadInfo(slot, new CarLoadInfo(Fireless.LoadId, (float)q));
            return steam.DisplayName + ": charge set to " + Math.Round(q).ToString("0", CultureInfo.InvariantCulture) + " lb of " + Math.Round(Fireless.Capacity(r.B)).ToString("0", CultureInfo.InvariantCulture) + ".";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Show(BaseLocomotive loco)
        {
            if (loco is SteamLocomotive steam)
            {
                Steam.Look(steam, out BoilerState s, out double p, out double pmax, out double u, out bool can, out Rec r);
                if (!Cfg.Now.Fire) return steam.DisplayName + ": fire states are off; steam using " + Text.Rate(r.DrawSteam) + " lb/h, up to " + Text.Rate(r.B.SteamMax) + " lb/h.";
                Steam.Outlook(s, can, r, p, u, out bool rising, out double full, out double move, out double _, out double _);
                string boiler = Text.Boiler(p, pmax, rising, Fire.Falling(rising, u, p), full, move, u / 60.0);
                double store = r.B.StoreHeat(s.T, s.Water);
                return Text.Rfu(steam.DisplayName, s.Mode == FireMode.Hot ? "hot" : (s.Mode == FireMode.Banked ? "banked" : "out"), can, r.Need * pmax,
                                boiler, s.T, store, r.DrawSteam, r.DrawMaking, r.B.SteamMax)
                     + Text.RfuCrew(s.Borrowed(r.B), Cfg.Now.HookUp && r.HookLead != null, r.HookLead != null ? r.HookLead.Hook.K : 0.0);
            }
            if (loco is DieselLocomotive diesel)
            {
                State.ReadDiesel(diesel.KeyValueObject, out bool off, out bool _, out bool _);
                return diesel.DisplayName + ": diesel, " + (off || Diesel.RtbStopped(diesel) ? "shut down" : "running") + ", fuel " + CarUi.DieselFuelText(diesel) + ". /rfu pressure and fire are for steam engines.";
            }
            return loco.DisplayName + ": not a steam or diesel locomotive the mod runs.";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SetPressure(SteamLocomotive steam, Rec r, string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double psi) || double.IsNaN(psi) || double.IsInfinity(psi))
                return "Not a number: " + text + ". " + Usage;
            Cfg c = Cfg.Now;
            r.S = Balance.SetPressure(r.B, r.S, psi, c.OutMin, c.BankMin);
            Commit(steam, r, false);
            return steam.DisplayName + ": boiler set to " + Math.Round(SteamTable.PsigAt(r.S.T)).ToString("0", CultureInfo.InvariantCulture)
                 + " of " + Math.Round(r.Pmax).ToString("0", CultureInfo.InvariantCulture) + " psi.";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SetFire(SteamLocomotive steam, Rec r, string text)
        {
            int f = FireOf(text);
            if (f < 0) return "Not a fire: " + text + ". " + Usage;
            FireMode mode = (FireMode)f;
            BoilerState was = r.S; double coalWas = DebugLog.On ? Steam.TenderCoal(steam) : double.NaN;
            r.S = Balance.Jump(r.B, r.S, mode);
            Commit(steam, r, true);
            if (DebugLog.On && was.Mode != mode) Dbg.FireChange(steam.id, "rfu", (int)was.Mode, (int)mode, 0, was, r.S, coalWas, Steam.TenderCoal(steam));
            return steam.DisplayName + ": fire " + text.ToLowerInvariant() + ", boiler " + Math.Round(SteamTable.PsigAt(r.S.T)).ToString("0", CultureInfo.InvariantCulture) + " psi.";
        }

        // The state is the host's own, written the normal way (every machine follows), and the engine freed or stopped now. A kept
        // Auto Engineer order (WantMph) survives a pressure change, which is the case it is for (set the pressure, the order resumes
        // once the engine can move); a fire change ends it, as the player's own fire change does (Control.Apply).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Commit(SteamLocomotive steam, Rec r, bool endOrder)
        {
            r.RateU = 0; r.ForceWrite = true;
            if (endOrder) r.WantMph = 0;
            Steam.PublishBoiler(steam, r, TimeWeather.Now.TotalSeconds);
            Steam.Tick(steam, false, 0f);
        }

        private static int FireOf(string text)
        {
            switch ((text ?? "").ToLowerInvariant())
            {
                case "hot": return (int)FireMode.Hot;
                case "banked": return (int)FireMode.Banked;
                case "out": return (int)FireMode.Out;
                default: return -1;
            }
        }
    }
}
