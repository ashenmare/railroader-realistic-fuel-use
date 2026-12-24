using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using UI.Builder;

namespace RealisticFuelUse
{
    // the Engine House's Help tab: how the mod works for a player who just installed it, in short sections (a
    // heading and one to three plain lines, in a scroll view). release/README.txt is the full text; every number here is read from
    // the code or the settings in force (the host's on a client), so the tab can't drift from what the mod does. Built again with
    // the window whenever the settings in force change (HouseWindow.Watch).
    internal static class HouseHelp
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static string N(double v) => Math.Round(v).ToString("#,0", Inv);

        // The glass's reserve as the Injector trick setting has it (Boiler.BorrowCap: none of it Off, half Cautious, all Bold).
        internal static string Glass(int injector)
        {
            string reserve = (Boiler.ReserveShare * 100).ToString("0.#", Inv) + "% of the boiler's water";
            if (injector == Tuning.InjOff)
                return "The water glass keeps a reserve of " + reserve + "; with the Injector trick setting Off the fireman never lets the glass drop into it.";
            return "On a hard pull the fireman lets the water glass drop by up to " + (injector == Tuning.InjBold ? "all" : "half") + " of its reserve (" + reserve
                   + "; the Injector trick setting, " + Tuning.InjectorNames[injector == Tuning.InjBold ? Tuning.InjBold : Tuning.InjCautious] + ") and pays it back while the fire is Hot.";
        }

        // heading, body, heading, body, ...
        internal static string[] Sections(Cfg c)
        {
            Tuning t = c.Tune;
            return new[]
            {
                "Fires",
                "Hot holds working pressure and burns for the work and the boiler's loss. Banked holds about " + N(t.BankFraction * 100) + "% of working pressure "
                + "on a small fire. Out has no fire: the engine runs on the steam it has left while that can start its train.",

                "Coal on the grate",
                "Every fire carries coal on its grate, paid for as the bed builds: about " + N(Boiler.FwIdle) + " lb a sq ft idle, up to " + N(Boiler.FwHard)
                + " worked hard, " + N(Boiler.FwBank) + " banked. Out burns the bed down (\"Out 40%\" is the share left). Dump fire, on the Fire tab, drops it at once with no refund.",

                "Relight",
                "Raising steam takes " + c.OutMin.ToString(Inv) + " minutes from cold and " + c.BankMin.ToString(Inv) + " from a settled bank. A warm boiler needs less time and coal, "
                + "and a banked or still-burning fire lights on " + N(t.LitFactor * 100) + "% of the cold coal for the same heat. The Relight column gives coal and time from now; an Out engine's coal includes the bed it lays.",

                "Pressure and the glass",
                "The pull follows the pressure, and an engine starts only when its pressure can start its train. " + Glass(t.Injector)
                + " Under " + N(Boiler.InjectorMinPsig) + " psi the injector can't feed. Under " + N(Burn.WhistleKnee * 100) + "% of working pressure the whistle is weaker and flat, and silent with no pressure.",

                "Steam",
                "Used is all the steam drawn now; made is what the fire gives. Max steam is the fire at the grate limit (" + t.GrateCap.ToString(Inv)
                + " lb of coal per sq ft an hour): ask for more and the pressure falls. A superheated engine uses " + Burn.SuperheatFactor.ToString("0.##", Inv) + " of the steam for the same work.",

                "Slip and Hook Up",
                "A slipping engine uses steam at its wheels' speed, not the train's. With Hook Up the Auto Engineer starts gently, keeps the regulator open and shortens the cutoff as speed builds, as a crew would. It goes back to a short cutoff while the train keeps gaining speed or the boiler runs down.",

                "Diesels",
                "A running diesel burns fuel at idle (about " + Burn.DieselIdleGph(1500, true).ToString("0.##", Inv) + " gallons an hour for a 1,500 hp 567-era EMD) and by its load when working; shut down it burns nothing, and shutting one down by hand turns its Auto Engineer off. "
                + "Auto start-stop is each engine's own switch, on unless turned off: it shuts an idle engine down after 10 minutes and starts it when touched.",

                "This window",
                "Each engine is a row. A bar's color is how long that load lasts: green over "
                + N(House.GreenAboveHours) + " hours, amber from " + N(House.RedAtHours) + " to " + N(House.GreenAboveHours) + ", red at " + N(House.RedAtHours)
                + " or less; also amber at " + House.Pct(House.AmberAtLevel) + " full and red at " + House.Pct(House.RedAtLevel) + ", whichever is worse. "
                + "Run time goes by the last hour's use, or by the last " + N(Rolling.RecentMinutes) + " minutes' when that is over double or under half of it. "
                + "~ marks an estimate, for a standing engine. Click a title to sort and a name to jump to it; the buttons act on the ticked rows shown.",

                "Wake up",
                "Pick a time and press Wake up: the host lights each ticked steam engine a relight before it, so it is at working pressure by then, also through a Sleep. "
                + "With no coal, water or tender the fire is not lit and the row says why. Tick the box beside a wake-up time and the engine is ready at that time every day.",

                "Multiplayer",
                "The host runs every fire and engine, and the host's settings apply. A player at or above the host's chosen role can use the buttons; an engine they may not change is skipped.",

                "Settings",
                "Preferences > Mods > Realistic Steam and Fuel Use. Engine House button shows or hides this window's toolbar button on this computer.",
            };
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Build(UIPanelBuilder b)
        {
            string[] text = Sections(Cfg.Now);
            b.VScrollView(s =>
            {
                for (int i = 0; i + 1 < text.Length; i += 2)
                {
                    s.AddSection(text[i]);
                    s.AddLabel(text[i + 1]);
                }
            });
        }
    }
}
