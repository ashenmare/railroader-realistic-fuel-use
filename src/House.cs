using System;
using System.Collections.Generic;
using System.Text;

namespace RealisticFuelUse
{
    // The engine-side rules behind the Engine House window, game-free (tests/HouseCheck.cs compiles this file with
    // src/Logic.cs and no game reference; tests/house-mutants.sh breaks it on purpose):
    //  - the one-time move of the old railroad-wide auto start-stop setting onto each diesel (MigrateOff);
    //  - wake up ("ready by"): the request codes, the next occurrence of a minute of the day, when to light for it, and a
    //    step of the heat balance that lights the fire at that moment inside the step (Step), so a Sleep or a wait that
    //    passes the light time arrives as the same time played in seconds does.
    internal static class House
    {
        // ---- auto start-stop, per engine ----

        // Before 0.5.0 one railroad-wide setting stood over every engine's own switch, and the host wrote it to the world's
        // saved settings ("cfg", key "auto"). The first host load on 0.5.0 reads that saved value once: only a world whose mod
        // was on with the setting off gets OFF written to each diesel that has no choice of its own. A world never saved with
        // the mod, one saved with the mod off (it wrote every switch false then, so its "auto" says nothing), or one already
        // loaded on 0.5.0 (which writes "auto" true from then on) writes nothing.
        internal static bool MigrateOff(bool hasCfg, bool on, bool hasAuto, bool auto) => hasCfg && on && hasAuto && !auto;

        // ---- wake up: the request codes ----

        // Outside Requests (Control.Apply tests these before Requests.ValidFor): WakeCancel clears a steam engine's ready-by,
        // WakeBase + m asks for the next time the game clock reads minute m of the day (0 to 1439). A client sends the minute,
        // never a time: the host's clock decides which day.
        internal const int WakeCancel = 9999, WakeBase = 10000, MinutesPerDay = 1440;
        internal const double DaySeconds = 86400.0;

        internal static bool IsWake(int code) => code == WakeCancel || (code >= WakeBase && code < WakeBase + MinutesPerDay);
        internal static int WakeCode(int minute) => WakeBase + ((minute % MinutesPerDay) + MinutesPerDay) % MinutesPerDay;
        internal static int MinuteOf(int code) => code - WakeBase;

        // ---- wake up: every day ----

        // A steam engine's own tick on its pending ready-by: on, off.
        internal const int DailyOn = 11500, DailyOff = 11501;
        internal static bool IsDaily(int code) => code == DailyOn || code == DailyOff;

        // What is left when a ready-by has come and gone (lit, Hot already, not lit, or dropped as past): nothing for a one time
        // wake up; for a daily one the same minute of the first day that is after both that ready-by and now. So a fire lit a relight
        // early moves to tomorrow, and a load or a skip over several days lands on the next time still ahead, once.
        internal static double NextWake(bool daily, double wake, double now) =>
            daily ? wake + DaySeconds * (Math.Floor(Math.Max(0.0, now - wake) / DaySeconds) + 1.0) : double.NaN;

        // The debug log's word for why a daily wake up moved on: Step's answer, and the fire as it was before the step.
        internal static string DailyReason(int fired, FireMode was) =>
            fired == Dropped ? "skipped" : (fired == NotLit ? "missed" : (was == FireMode.Hot ? "hot" : "lit"));

        // The next game second at which the clock reads `minute` of the day, strictly after `now`. The game's day starts at
        // every multiple of 86,400 game seconds (GameDateTime.Hours is its total hours repeated over 24).
        // Whole seconds, worked in doubles from the total seconds (the game's own Hours is a float).
        internal static double NextAt(double now, int minute)
        {
            double at = Math.Floor(now / DaySeconds) * DaySeconds + minute * 60.0;
            return at > now ? at : at + DaySeconds;
        }

        // ---- wake up: why an engine wasn't lit ----

        internal const int LackNone = 0, LackCoal = 1, LackWater = 2, LackTender = 3;
        internal static int Lack(bool tender, bool coal, bool water) => !tender ? LackTender : (!water ? LackWater : (!coal ? LackCoal : LackNone));
        internal static string LackText(int lack) =>
            lack == LackCoal ? "No coal" : (lack == LackWater ? "No water" : (lack == LackTender ? "No tender" : ""));

        // ---- wake up: when to light ----

        // The game second to light the fire so the boiler is at working pressure by `wake`: the ready-by less the relight to Hot
        // from the boiler as it is now (Balance.Quote's hours, the Fire tab's Relight row). A boiler that cools while it waits
        // needs longer, so this is asked again as the boiler moves; a Hot fire at pressure has no relight and is due at the
        // ready-by itself.
        internal static double LightAt(Boiler b, BoilerState s, double wake, int outMin, int bankMin)
        {
            double coal, hours;
            Balance.Quote(b, s, outMin, bankMin, out coal, out hours);
            return wake - hours * 3600.0;
        }

        internal static bool Due(Boiler b, BoilerState s, double t, double wake, int outMin, int bankMin) => t >= LightAt(b, s, wake, outMin, bankMin);

        // The fire as the wake leaves it: Out and Banked go to Hot the way the Fire tab's Hot button takes them (Balance.Change:
        // a cold boiler at the Out to Hot pace and the cold coal rate, a banked or still-burning one as a lit fire); Hot is left.
        internal static BoilerState Lit(Boiler b, BoilerState s, int outMin, int bankMin) =>
            s.Mode == FireMode.Hot ? s : Balance.Change(b, s, FireMode.Hot, outMin, bankMin);

        internal const int Waiting = 0, Fired = 1, NotLit = 2, Dropped = 3;

        // A ready-by that has already passed when a step starts is dropped, not lit late: nothing was tending the fire when its
        // time came (fire states or the mod were off, the engine was off the map), and lighting hours or days after the time
        // asked for only burns coal. StaleSeconds is the tick's own slack: a fire at temperature is due at
        // the ready-by itself, which a one-second step can overshoot by its length. A light time that has passed while the
        // ready-by has not is another thing: that fire is lit at once and arrives late.
        internal const double StaleSeconds = 60.0;
        internal static bool Stale(double stepStart, double wake) => stepStart - wake > StaleSeconds;

        // What the light time's coming does: a Hot fire is left as it is whatever the tender holds (Fired, nothing to light); any
        // other fire is lit when the tender has coal and water, and is not lit when it lacks either (or there is no tender).
        internal static int Decide(FireMode mode, int lack) => mode == FireMode.Hot || lack == LackNone ? Fired : NotLit;

        // One step of the heat balance ending at game second `end`, with a ready-by pending. The step is walked from its start:
        // the moment the light time has come (Due, asked of the boiler as it is at that moment) the fire is lit there, and the
        // rest of the step runs lit, with the lit fire's inputs (`lit`: its Generating and its auxiliaries; both inputs carry
        // whole-step figures and each piece takes its share by time, the work at the step's start as Balance.Step has it).
        // While it waits the walk goes a balance sub-step at a time (a minute), and the minute the light time falls in is
        // walked in seconds, so a skip lights within a second of where the same time played in seconds does. A light time
        // already past lights at the step's start. `lack` (House.Lack) other than none: the time comes and the fire is not lit.
        // fired: Waiting, Fired (lit, or Hot already), NotLit, or Dropped (the ready-by had passed before the step began: Stale;
        // the step runs as a plain one). A light time exactly at the step's end is the next step's.
        internal static BalanceOut Step(Boiler b, ref BoilerState s, BalanceIn x, BalanceIn lit, double seconds, double end, double wake, int lack,
                                        int outMin, int bankMin, out int fired)
        {
            fired = Waiting;
            var o = new BalanceOut();
            double total = double.IsNaN(seconds) ? 0.0 : Math.Max(0.0, seconds);
            double t = end - total, left = total, done = 0.0;
            if (Stale(t, wake)) { fired = Dropped; return Balance.Step(b, ref s, x, total); }
            BalanceIn cur = x;
            bool any = false;
            while (left > 1e-9 || !any)
            {
                if (fired == Waiting && Due(b, s, t, wake, outMin, bankMin))
                {
                    fired = Decide(s.Mode, lack);
                    if (fired == Fired) { s = Lit(b, s, outMin, bankMin); cur = lit; }
                }
                double h = fired != Waiting ? left : Math.Min(Balance.MaxSubSeconds, left);
                if (fired == Waiting && h > 1.0)
                {
                    BoilerState ahead = s;
                    BalanceOut oa = Balance.Step(b, ref ahead, Part(cur, done, h, total), h);
                    if (!Due(b, ahead, t + h, wake, outMin, bankMin)) { s = ahead; Add(ref o, oa); t += h; done += h; left -= h; any = true; continue; }
                    h = 1.0;
                }
                Add(ref o, Balance.Step(b, ref s, Part(cur, done, h, total), h));
                t += h; done += h; left -= h; any = true;
            }
            return o;
        }

        // A piece of a step's inputs: `h` seconds starting `done` seconds into a step of `total`.
        private static BalanceIn Part(BalanceIn x, double done, double h, double total)
        {
            BalanceIn p = x;
            p.WorkSeconds = Math.Max(0.0, Math.Min(h, x.WorkSeconds - done));
            p.AuxLb = h >= total ? x.AuxLb : x.AuxLb * (h / total);
            p.AtHours = x.AtHours + done / 3600.0;   // Weather: the piece starts that far into the step, so it works in the air of its own time
            return p;
        }

        // The walk's total: what a step adds up (coal, steam, blown, fed) summed over the pieces, the rates and the rest as the last piece left them.
        private static void Add(ref BalanceOut o, BalanceOut piece)
        {
            piece.Coal += o.Coal; piece.Steam += o.Steam; piece.Blown += o.Blown; piece.Burned += o.Burned; piece.Bed += o.Bed; piece.Fed += o.Fed;
            o = piece;
        }

        // ======== the Engine House window, game-free (the rows' figures, bars, colours, texts, order and bulk rules) ========
        // src/HouseTable.cs reads the game's engines into HouseRow objects and puts the texts HouseSheet works out on the game's
        // table cells; everything a cell says is decided here, where tests/HouseCheck.cs can see it.

        // ---- the palette: the game's own colours, no other (TextStyles.cs at the root of the game's code) ----
        internal const string Green = "82A550";    // Green: good
        internal const string Amber = "DBB95C";    // Yellow: caution
        internal const string Orange = "A97A48";   // Orange: warning
        internal const string Red = "B46457";      // BoxcarRed: bad
        internal const string Muted = "8D8A81";    // Muted
        internal const string Light = "D9C6A6";    // button text
        internal const string Empty = "4E493E";    // the rule bar, the nearest dark neutral the game has
        internal const int ToneLight = 0, ToneGreen = 1, ToneAmber = 2, ToneRed = 3, ToneOrange = 4, ToneMuted = 5;
        private static readonly string[] ToneHex = { Light, Green, Amber, Red, Orange, Muted };

        // ---- the glyphs: ONE switch ----
        // 0: the table cell font's own squares and diamond (Montserrat-Regular's source font holds U+25A0, U+25A1 and U+25C6, the way the
        //    dynamic atlas already draws Industry Inspector's diamonds; it has no U+2588, U+2585 or U+25CF: notes, house_cmaps.txt).
        // 1: plain ASCII, certain to draw in any font ("|" bars, "*" dots, "[x]" boxes, "^" and "v" sort arrows).
        internal const int Glyphs = 0;
        private static readonly string[] BarGlyph = { "■", "|" }, DotGlyph = { "◆", "*" }, BoxOnGlyph = { "■", "[x]" }, BoxOffGlyph = { "□", "[ ]" };
        // the sort arrows on a column title (U+25B2 and U+25BC are in the font's source too)
        private static readonly string[] SortUpGlyph = { " ▲", " ^" }, SortDownGlyph = { " ▼", " v" };
        // the squares sit 0.21 em apart in the font (0.6 em advance, 0.39 em of ink); drawn 0.13 em closer they read as one segmented bar
        private static readonly string[] BarOpen = { "<cspace=-0.13em>", "" }, BarClose = { "</cspace>", "" };
        internal const int BarCells = 10;

        // ---- bars ----

        // How many of a bar's cells are lit: amount / capacity to the nearest cell, never none while there is any, all at full.
        // -1 (no bar) when the capacity isn't known.
        internal static int Fill(double amount, double capacity)
        {
            if (!(capacity > 0) || double.IsInfinity(capacity)) return -1;
            if (!(amount > 0)) return 0;
            if (amount >= capacity) return BarCells;
            int n = (int)Math.Floor(amount / capacity * BarCells + 0.5);
            return n < 1 ? 1 : n;
        }

        // A bar's colour by the hours its load lasts (fixed thresholds): green above 2 h, amber from 1 to 2 h, red at 1 h or less;
        // the plain light text colour when the hours aren't known. An engine with no last-hour figure is coloured by its
        // estimate (below), so plain is left for a row with nothing to estimate from (fire states off, no tender, another mod's engine).
        internal const double GreenAboveHours = 2.0, RedAtHours = 1.0;
        internal static int ToneFor(double hours) =>
            double.IsNaN(hours) ? ToneLight : (hours > GreenAboveHours ? ToneGreen : (hours > RedAtHours ? ToneAmber : ToneRed));

        // A bar is also coloured by how full its tank is, the game's own low fuel and water marks
        // Thresholds 0.2 / 0.1 / 0.05 / 0.01, a notice when the share is no longer above one): amber at 20% of capacity or under, red at 10% or
        // under. The colour shown is the worse of the two (the tone numbers run Light, Green, Amber, Red in that order). No capacity: no opinion.
        internal const double AmberAtLevel = 0.20, RedAtLevel = 0.10;
        internal static int LevelTone(double amount, double capacity)
        {
            if (!(capacity > 0) || double.IsInfinity(capacity)) return ToneLight;
            double share = Math.Max(0.0, amount) / capacity;
            return share <= RedAtLevel ? ToneRed : (share <= AmberAtLevel ? ToneAmber : ToneGreen);
        }
        internal static int BarTone(double hours, double amount, double capacity) => Math.Max(ToneFor(hours), LevelTone(amount, capacity));

        // the estimates below are for an engine that is standing: the fire at its standing burn draws nothing, and "nothing drawn" is
        // honest only then. What the window already reads: the Auto Engineer's orders enabled (Orders.Enabled: it is driving the engine, even
        // while it waits at a stop) or the engine moving (|velocity| over Move.MovingMph) means it is working. Working, with no last-hour figure
        // yet: no estimate, a dash in the Run time cell, the bars coloured by level alone.
        internal static bool IsStanding(HouseRow r) => !r.Ae && !r.Moving;
        internal const string NoFigure = "-";

        // The hours a load lasts at the last hour's average: the Fire and Engine tabs' own rule (Text.FuelRow: a figure only with
        // five minutes of history, a rate above 0.01 an hour and something left). Not a number when it isn't known.
        internal static double HoursLeft(bool haveAverage, double avgPerHour, double quantity) =>
            haveAverage && avgPerHour > 0.01 && quantity > 0 ? quantity / avgPerHour : double.NaN;

        // The rate a run time uses, the last hour's or (more than double or less than half the hour's) the last five minutes'
        // (Rolling.Pick; the numbers are Rolling.RecentMinutes and Rolling.RecentRatio). recent says the five minutes' was used.
        internal static double CoalRate(HouseRow r, out bool recent) => Rolling.Pick(r.AvgFuel, r.HaveRecent, r.RecentFuel, out recent);
        internal static double WaterRate(HouseRow r, out bool recent) => Rolling.Pick(r.AvgWater, r.HaveRecent, r.RecentWater, out recent);

        // The lesser of two "hours left" (a steam engine's coal and water); one unknown: the other.
        internal static double Lesser(double a, double b) => double.IsNaN(a) ? b : (double.IsNaN(b) ? a : Math.Min(a, b));

        // ---- run time for an engine with no last-hour figure ----
        // When the last hour gives no figure (HoursLeft is not a number: under five minutes of history, or about no use) the
        // window estimates one instead of leaving the row plain:
        //  - Hot or Banked: the load at that fire's own standing burn (Standing: the heat balance's rates for a settled fire with
        //    nothing drawn; a banked fire draws no water, so its water lasts without end);
        //  - Out: what is left once a relight from now is paid (the Fire tab's quote, and the bed the tender lays on the grate,
        //    which the quote leaves out), at the Hot standing burn: "if it is lit now, how long does it last". A tender that
        //    holds less than that relight: ShortOfRelight (the game still lights it; it runs dry before the bed is paid);
        //  - a diesel, running or not: at its idle rate (a start charges nothing: Control.Start only starts the engine).
        // Shown with "~" and the bars coloured by it at the same thresholds. A measured figure replaces it, each load by itself.

        // A settled fire's standing rates, lb of coal and gal of water an hour with nothing drawn: one zero-length step of the
        // balance on a boiler at the fire's own level, so the figure is the model's own (no second formula). No auxiliaries: the
        // pump, the dynamo and the leaks are the engine's doing, not the fire's.
        internal static void Standing(Boiler b, FireMode mode, out double coalPerH, out double waterPerH)
        {
            var s = new BoilerState { Mode = mode, T = b.Target(mode), Water = b.Mw, M = double.NaN };
            BalanceOut o = Balance.Step(b, ref s, new BalanceIn { Generating = true }, 0.0);
            coalPerH = o.CoalRate; waterPerH = (o.FeedRate + o.BlowRate) / Burn.LbPerGal;
        }

        // The coal (lb) a fire standing Hot carries on its grate: what a relight's bed comes to once it has settled.
        internal static double StandingBed(Boiler b, double hotCoalPerH) => b.Grate > 0 ? b.BedFor(hotCoalPerH / b.Grate) * b.Grate : 0.0;

        // Hours a quantity lasts at an estimated rate: nothing left is 0, a rate of about nothing is without end, an unknown rate
        // is not a number.
        internal static double Lasts(double quantity, double perHour) =>
            double.IsNaN(perHour) ? double.NaN : (!(quantity > 0) ? 0.0 : (perHour > 0.01 ? quantity / perHour : double.PositiveInfinity));

        // What the tender pays to bring an Out fire to Hot from now: the quote, and the settled bed less what is on the grate (a
        // bed never measured is taken as paid, as the balance takes it).
        internal static double RelightNeed(HouseRow r) =>
            r.RelightCoal + (double.IsNaN(r.Bed) || double.IsNaN(r.IdleBed) ? 0.0 : Math.Max(0.0, r.IdleBed - Math.Max(0.0, r.Bed)));

        // The Relight column's coal: what the tender pays. An Out fire's is RelightNeed (the bed it lays is tender coal too), the
        // one figure the estimate and the red "Needs" text use; a Banked or Hot fire's is the quote.
        // The Fire tab and the feed keep the quote.
        internal static double RelightShown(HouseRow r) => r.Mode == (int)FireMode.Out ? RelightNeed(r) : r.RelightCoal;

        // An Out engine with no last-hour figure whose tender holds less coal than the relight takes. The fire can still be lit
        // (any coal and water lights it: Lack, Decide); it then runs dry before the bed is paid, so the cell says what it needs.
        internal static bool ShortOfRelight(HouseRow r) =>
            r.Steam && r.Fire && r.Tender && r.Mode == (int)FireMode.Out && !double.IsNaN(r.IdleCoal) && IsStanding(r)
            && double.IsNaN(CoalLeft(r, out bool _)) && r.Fuel < RelightNeed(r);

        // The measured hours (the hour's rate or the recent one); not a number when there is no figure.
        private static double CoalLeft(HouseRow r, out bool recent) { double a = CoalRate(r, out recent); return HoursLeft(r.HaveAvg, a, r.Fuel); }
        private static double WaterLeft(HouseRow r, out bool recent) { double a = WaterRate(r, out recent); return HoursLeft(r.HaveAvg, a, r.Water); }
        private static double DieselLeft(HouseRow r, out bool recent) { double a = CoalRate(r, out recent); return HoursLeft(r.HaveAvg, a, r.Fuel); }

        internal static double CoalEstimate(HouseRow r)
        {
            if (!r.Fire || !r.Tender) return double.NaN;   // coal: no fire to stand (fire states off), or no tender
            if (r.Mode == (int)FireMode.Hot) return Lasts(r.Fuel, r.IdleCoal);
            if (r.Mode == (int)FireMode.Banked) return Lasts(r.Fuel, r.BankCoal);
            return Lasts(r.Fuel - RelightNeed(r), r.IdleCoal);
        }

        internal static double WaterEstimate(HouseRow r)
        {
            if (!r.Fire || !r.Tender) return double.NaN;   // water: the same
            if (r.Mode == (int)FireMode.Banked) return double.IsNaN(r.BankCoal) ? double.NaN : Lasts(r.Water, 0.0);
            return Lasts(r.Water, r.IdleWater);
        }

        // Each load's hours: the last hour's figure, else the estimate (est says which was asked; the answer may still be unknown).
        internal static double CoalHours(HouseRow r, out bool est) => CoalHours(r, out est, out bool _);
        internal static double CoalHours(HouseRow r, out bool est, out bool recent)
        {
            double h = CoalLeft(r, out recent);
            est = double.IsNaN(h);
            return est ? (IsStanding(r) ? CoalEstimate(r) : double.NaN) : h;
        }

        internal static double WaterHours(HouseRow r, out bool est) => WaterHours(r, out est, out bool _);
        internal static double WaterHours(HouseRow r, out bool est, out bool recent)
        {
            double h = WaterLeft(r, out recent);
            est = double.IsNaN(h);
            return est ? (IsStanding(r) ? WaterEstimate(r) : double.NaN) : h;
        }

        internal static double DieselHours(HouseRow r, out bool est) => DieselHours(r, out est, out bool _);
        internal static double DieselHours(HouseRow r, out bool est, out bool recent)
        {
            double h = DieselLeft(r, out recent);
            est = double.IsNaN(h);
            return est ? (IsStanding(r) ? Lasts(r.Fuel, r.IdleGph) : double.NaN) : h;
        }

        // The Run time cell: a measured figure as the Fire tab writes a duration; an estimate with "~", in hours to one decimal
        // under ten hours ("~6.2 h") and in whole hours or days from there ("~14 h", "~3 d"). Nothing when unknown or without end.
        internal static void RunText(StringBuilder sb, double hours, bool est)
        {
            if (double.IsNaN(hours) || double.IsInfinity(hours)) return;
            if (!est) { Duration(sb, hours); return; }
            sb.Append(EstimateMark);
            if (hours < 9.95) { OneDecimal(sb, hours); sb.Append(" h"); } else Duration(sb, Math.Max(10.0, hours));
        }
        internal const string MissedText = "Missed ";   // "Missed 06:00": a wake up dropped because its time had passed
        internal const string NeedsText = "Needs ";   // "Needs 1,620 lb": the Relight column's own figure
        internal const string EstimateMark = "~";

        private static string[][] _bars;   // [tone][cells lit], made once
        internal static string Bar(int tone, int fill)
        {
            if (fill < 0) return "";
            if (_bars == null)
            {
                var all = new string[ToneHex.Length][];
                for (int t = 0; t < all.Length; t++)
                {
                    all[t] = new string[BarCells + 1];
                    for (int n = 0; n <= BarCells; n++)
                    {
                        var b = new StringBuilder(BarOpen[Glyphs]);
                        if (n > 0) { b.Append("<color=#").Append(ToneHex[t]).Append('>'); b.Append(Repeat(BarGlyph[Glyphs], n)).Append("</color>"); }
                        if (n < BarCells) b.Append("<color=#").Append(Empty).Append('>').Append(Repeat(BarGlyph[Glyphs], BarCells - n)).Append("</color>");
                        all[t][n] = b.Append(BarClose[Glyphs]).ToString();
                    }
                }
                _bars = all;
            }
            return _bars[tone][fill > BarCells ? BarCells : fill];
        }

        private static string Repeat(string s, int n) { var b = new StringBuilder(); for (int i = 0; i < n; i++) b.Append(s); return b.ToString(); }

        private static string[] _dots;     // [tone], made once
        internal static string Dot(int tone)
        {
            if (_dots == null)
            {
                var all = new string[ToneHex.Length];
                for (int t = 0; t < all.Length; t++) all[t] = "<color=#" + ToneHex[t] + ">" + DotGlyph[Glyphs] + "</color>";
                _dots = all;
            }
            return _dots[tone];
        }

        private static string[] _boxes;    // [0 off, 1 on, 2 off and not the player's to change, 3 on and not theirs]
        internal static string Box(bool on, bool may)
        {
            if (_boxes == null)
                _boxes = new[] { BoxOffGlyph[Glyphs], BoxOnGlyph[Glyphs], "<color=#" + Muted + ">" + BoxOffGlyph[Glyphs] + "</color>", "<color=#" + Muted + ">" + BoxOnGlyph[Glyphs] + "</color>" };
            return _boxes[(on ? 1 : 0) + (may ? 0 : 2)];
        }

        // ---- numbers into a buffer: no string is made until a cell's text really changes ----

        private static readonly char[] Digits = new char[24];

        // 1972 as "1,972" (or "1972"): whole numbers, main thread only (one shared digit buffer)
        internal static void Whole(StringBuilder sb, long v, bool commas)
        {
            if (v < 0) { sb.Append('-'); v = -v; }
            int n = 0;
            do { Digits[n++] = (char)('0' + (int)(v % 10)); v /= 10; } while (v > 0);
            while (n > 0)
            {
                n--;
                sb.Append(Digits[n]);
                if (commas && n > 0 && n % 3 == 0) sb.Append(',');
            }
        }

        // Text.Rate's figure (whole numbers under 100, tens above), the Fire tab's own; tests/HouseCheck.cs holds the two together
        internal static void Rate(StringBuilder sb, double perHour)
        {
            if (!(perHour > 0) || double.IsInfinity(perHour)) { sb.Append('0'); return; }
            Whole(sb, (long)(perHour < 100 ? Math.Round(perHour) : Math.Round(perHour / 10.0) * 10.0), true);
        }

        // Text.SteamRate's figure ("4,210", "27.4k")
        internal static void SteamRate(StringBuilder sb, double perHour)
        {
            if (!(perHour > 0) || double.IsInfinity(perHour)) { sb.Append('0'); return; }
            if (Math.Round(perHour / 10.0) * 10.0 < 10000.0) { Rate(sb, perHour); return; }
            long tenths = (long)Math.Round(perHour / 100.0);
            Whole(sb, tenths / 10, false);
            sb.Append('.').Append((char)('0' + (int)(tenths % 10))).Append('k');
        }

        // Text.Duration's form ("45 m", "3 h 10 m", "9 h", "3 d")
        internal static void Duration(StringBuilder sb, double hours)
        {
            if (double.IsNaN(hours) || hours < 0) hours = 0;
            if (hours >= 48) { Whole(sb, (long)Math.Floor(hours / 24.0), false); sb.Append(" d"); return; }
            if (hours >= 10) { Whole(sb, (long)Math.Floor(hours), false); sb.Append(" h"); return; }
            int mins = (int)Math.Floor(hours * 60.0 + 1e-6);
            int h = mins / 60, m = mins % 60;
            if (h == 0) { Whole(sb, m, false); sb.Append(" m"); return; }
            Whole(sb, h, false); sb.Append(" h");
            if (m != 0) { sb.Append(' '); Whole(sb, m, false); sb.Append(" m"); }
        }

        // Text.Eta's form: whole minutes rounded up
        internal static void Eta(StringBuilder sb, double hours) => Duration(sb, Math.Ceiling(Math.Max(0.0, hours) * 60.0 - 1e-6) / 60.0);

        // "2.5": one decimal, halves up
        internal static void OneDecimal(StringBuilder sb, double v)
        {
            if (!(v > 0) || double.IsInfinity(v)) { sb.Append("0.0"); return; }
            long tenths = (long)Math.Floor(v * 10.0 + 0.5);
            Whole(sb, tenths / 10, true);
            sb.Append('.').Append((char)('0' + (int)(tenths % 10)));
        }

        // "06:00": the time of day of a game second (the day starts at every multiple of 86,400, as NextAt has it)
        internal static void TimeOfDay(StringBuilder sb, double second)
        {
            double inDay = second - Math.Floor(second / DaySeconds) * DaySeconds;
            int m = (int)Math.Floor(inDay / 60.0);
            if (m < 0) m = 0;
            if (m >= MinutesPerDay) m = MinutesPerDay - 1;
            sb.Append((char)('0' + m / 60 / 10)).Append((char)('0' + m / 60 % 10)).Append(':').Append((char)('0' + m % 60 / 10)).Append((char)('0' + m % 60 % 10));
        }

        internal static bool Same(StringBuilder sb, string s)
        {
            if (s == null || sb.Length != s.Length) return false;
            for (int i = 0; i < s.Length; i++) if (sb[i] != s[i]) return false;
            return true;
        }

        // ---- the columns ----

        internal const int ColSelect = 0, ColEngine = 1, ColState = 2, ColFuel = 3, ColWater = 4, ColRun = 5, ColBoiler = 6, ColAuto = 7,
                           ColPerHour = 8, ColWake = 9, ColGlass = 10, ColSteam = 11, ColRelight = 12, ColCount = 13;
        internal const int FilterAll = 0, FilterSteam = 1, FilterDiesel = 2, FilterSelected = 3;
        internal static readonly string[] FilterNames = { "All", "Steam", "Diesel", "Selected" };
        // the columns a player turns on and off (the chips over the table), in chip order; the first two start on
        internal static readonly int[] Optional = { ColPerHour, ColWake, ColGlass, ColSteam, ColRelight };
        internal static readonly string[] OptionalNames = { "Per hour", "Wake up", "Glass", "Steam", "Relight" };
        internal const int DefaultToggles = (1 << ColPerHour) | (1 << ColWake);
        private const int SteamOnly = (1 << ColWater) | (1 << ColBoiler) | (1 << ColWake) | (1 << ColGlass) | (1 << ColSteam) | (1 << ColRelight);
        private const int DieselOnly = 1 << ColAuto;
        private const int OptionalBits = (1 << ColPerHour) | (1 << ColWake) | (1 << ColGlass) | (1 << ColSteam) | (1 << ColRelight);
        private const int Always = (1 << ColSelect) | (1 << ColEngine) | (1 << ColState) | (1 << ColFuel) | (1 << ColRun) | (1 << ColWater) | (1 << ColBoiler) | (1 << ColAuto);

        // The columns shown, as bits: the fixed ones and the chips turned on, less the steam-only ones under the Diesel filter and the
        // diesel-only one under the Steam filter. fire false (fire states off in this world): no Wake up column, there is no fire to light.
        internal static int Mask(int filter, int toggles, bool fire)
        {
            int m = Always | (toggles & OptionalBits);
            if (filter == FilterDiesel) m &= ~SteamOnly;
            if (filter == FilterSteam) m &= ~DieselOnly;
            if (!fire) m &= ~(1 << ColWake);
            return m;
        }

        // px, for the game's 16 pt table text (the bar is 10 squares at 0.47 em: about 75 px). Wake up is 145: its
        // widest text, "Missed 00:00", is 6.6 em of the cell font by the font's own advance widths, 106 px at 16, and the every day
        // box and its space before it are about 14 more; what the cell's own padding takes of the rest only the game can show.
        internal static readonly float[] Widths = { 34f, 230f, 120f, 175f, 175f, 90f, 150f, 60f, 100f, 145f, 100f, 150f, 150f };

        internal static string Title(int col, int filter)
        {
            switch (col)
            {
                case ColEngine: return "Engine";
                case ColState: return "State";
                case ColFuel: return filter == FilterSteam ? "Coal" : (filter == FilterDiesel ? "Fuel" : "Coal / fuel");
                case ColWater: return "Water";
                case ColRun: return "Run time";
                case ColBoiler: return "Boiler";
                case ColAuto: return "Auto";
                case ColPerHour: return "Per hour";
                case ColWake: return "Wake up";
                case ColGlass: return "Glass";
                case ColSteam: return "Steam";
                case ColRelight: return "Relight";
                default: return "";
            }
        }

        internal static string Pct(double share) => Math.Round(share * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";

        // One short sentence each, or none when the title says it.
        internal static string Tip(int col)
        {
            switch (col)
            {
                case ColFuel: case ColWater: return "Amber at " + Pct(AmberAtLevel) + " full or less, red at " + Pct(RedAtLevel) + ".";
                case ColRun: return "How long the coal, water or fuel lasts at the last hour's rate; ~ is an estimate for a standing engine.";
                case ColBoiler: return "Green when the engine can start its train.";
                case ColAuto: return "Auto start-stop.";
                case ColPerHour: return "Coal or fuel used, the last hour's average.";
                case ColWake: return "Ready by this time, every day when ticked.";
                case ColGlass: return "Water borrowed from the glass.";
                case ColSteam: return Units.Now.Weight == UMode.Original ? "Steam used and made, lb an hour." : "Steam used and made, " + Units.WeightUnit() + " an hour.";
                case ColRelight: return "Coal and time to raise steam from now; Out includes the bed it lays.";
                default: return null;
            }
        }

        // ---- a cell's text ----

        internal static void Header(StringBuilder sb, int col, HouseSheet sheet)
        {
            if (col == ColSelect) { sb.Append(Box(sheet.AllSelected(), true)); return; }
            sb.Append(Title(col, sheet.Filter));
            if (col == sheet.SortCol) sb.Append(sheet.SortDesc ? SortDownGlyph[Glyphs] : SortUpGlyph[Glyphs]);
        }

        internal static void Cell(StringBuilder sb, HouseRow r, int col)
        {
            if (col == ColSelect) { sb.Append(Box(r.Selected, true)); return; }
            if (col == ColEngine)
            {
                sb.Append(r.Name);
                if (r.Ae || r.Mu || !string.IsNullOrEmpty(r.Train))
                {
                    // the roster's own crew label: "AE | MU | train crew"
                    sb.Append("  <color=#").Append(Muted).Append('>');
                    bool any = false;
                    if (r.Ae) { sb.Append("AE"); any = true; }
                    if (r.Mu) { if (any) sb.Append(" | "); sb.Append("MU"); any = true; }
                    if (!string.IsNullOrEmpty(r.Train)) { if (any) sb.Append(" | "); sb.Append(r.Train); }
                    sb.Append("</color>");
                }
                return;
            }
            if (!r.On) return;   // the mod is off in this world: the name alone, never a made-up figure
            if (r.Steam) SteamCell(sb, r, col); else DieselCell(sb, r, col);
        }

        // The fire's dot: Hot green, Banked amber, an Out bed burning down orange, Out muted.
        internal static int FireTone(int mode, bool burning) =>
            mode == (int)FireMode.Hot ? ToneGreen : (mode == (int)FireMode.Banked ? ToneAmber : (burning ? ToneOrange : ToneMuted));

        // A steam engine's hours on what is in the tender: the lesser of its coal's and its water's (each the last hour's figure,
        // else the estimate). est: the lesser one is an estimate.
        internal static double SteamRun(HouseRow r, out bool est) => SteamRun(r, out est, out bool _);
        internal static double SteamRun(HouseRow r, out bool est, out bool recent)
        {
            est = false; recent = false;
            if (!r.Tender) return double.NaN;
            bool ce, we, cr, wr;
            double c = CoalHours(r, out ce, out cr), w = WaterHours(r, out we, out wr);
            double run = Lesser(c, w);
            est = !double.IsNaN(run) && ((ce && c == run) || (we && w == run));
            recent = !est && !double.IsNaN(run) && ((cr && !ce && c == run) || (wr && !we && w == run));
            return run;
        }

        // The Run time cell's tooltip: set only when the figure is the last five minutes' rate. Not a figure, an estimate or
        // the hour's: none.
        internal static readonly string RecentTip = "At the last " + ((int)Rolling.RecentMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture) + " minutes' rate.";
        internal static string RunTip(HouseRow r)
        {
            if (r == null || !r.On) return null;
            bool est, recent;
            if (r.Steam) SteamRun(r, out est, out recent); else DieselHours(r, out est, out recent);
            return recent && !est ? RecentTip : null;
        }

        // What the Run time column sorts by: the figure shown (an engine that can't relight has none left: 0).
        internal static double RunValue(HouseRow r)
        {
            bool est;
            return r.Steam ? SteamRun(r, out est) : DieselHours(r, out est);
        }

        private static void SteamCell(StringBuilder sb, HouseRow r, int col)
        {
            bool est;
            switch (col)
            {
                case ColState:
                    if (!r.Fire) return;   // fire states off: no fire to show
                    bool burning = r.Mode == (int)FireMode.Out && !double.IsNaN(r.BedLeft);
                    sb.Append(Dot(FireTone(r.Mode, burning))).Append(' ');
                    sb.Append(r.Mode == (int)FireMode.Hot ? "Hot" : (r.Mode == (int)FireMode.Banked ? "Banked" : "Out"));
                    if (burning) { sb.Append(' '); Whole(sb, Text.BedPct(r.BedLeft), false); sb.Append('%'); }
                    return;
                case ColFuel:
                    if (!r.Tender) { sb.Append("No tender"); return; }
                    Loaded(sb, BarTone(CoalHours(r, out est), r.Fuel, r.FuelCap), r.Fuel, r.FuelCap);
                    if (r.OilCe > 0) { if (Units.Now.Volume != UMode.Original) { sb.Append(Units.Volume(Math.Max(0.0, r.Fuel / r.OilCe), NF.Whole)); return; } Whole(sb, (long)Math.Round(Math.Max(0.0, r.Fuel / r.OilCe)), true); sb.Append(" gal"); return; }
                    if (Units.Now.Weight != UMode.Original) { sb.Append(Units.Tons(r.Fuel)); return; }
                    OneDecimal(sb, r.Fuel / 2000.0); sb.Append(" T");
                    return;
                case ColWater:
                    if (!r.Tender) return;
                    Loaded(sb, BarTone(WaterHours(r, out est), r.Water, r.WaterCap), r.Water, r.WaterCap);
                    if (Units.Now.Volume != UMode.Original) { sb.Append(Units.Volume(Math.Max(0.0, r.Water), NF.Whole)); return; }
                    Whole(sb, (long)Math.Round(Math.Max(0.0, r.Water)), true); sb.Append(" gal");
                    return;
                case ColRun:
                    if (ShortOfRelight(r) && (r.OilCe > 0 ? Units.Now.Volume != UMode.Original : Units.Now.Weight != UMode.Original)) { sb.Append("<color=#").Append(Red).Append('>').Append(NeedsText).Append(r.OilCe > 0 ? Units.Volume(RelightNeed(r) / r.OilCe, NF.Rate) : Units.Weight(RelightNeed(r), NF.Rate)).Append("</color>"); return; }
                    if (ShortOfRelight(r)) { sb.Append("<color=#").Append(Red).Append('>').Append(NeedsText); Rate(sb, r.OilCe > 0 ? RelightNeed(r) / r.OilCe : RelightNeed(r)); sb.Append(r.OilCe > 0 ? " gal</color>" : " lb</color>"); return; }
                    RunText(sb, SteamRun(r, out est), est);
                    if (sb.Length == 0 && r.Tender && !IsStanding(r)) sb.Append(NoFigure);
                    return;
                case ColBoiler:
                    if (!r.Fire) return;   // fire states off: the game's own boiler, always full
                    Loaded(sb, r.CanMove ? ToneGreen : ToneAmber, r.Psi, r.Pmax);
                    if (Units.Now.Pressure != PUnit.Psi) { sb.Append(Units.Press(Math.Max(0.0, r.Psi), "#,0")); return; }
                    Whole(sb, (long)Math.Round(Math.Max(0.0, r.Psi)), true); sb.Append(" psi");
                    return;
                case ColPerHour:
                    if (!r.HaveAvg) return;
                    if (r.OilCe > 0 ? Units.Now.Volume != UMode.Original : Units.Now.Weight != UMode.Original) { sb.Append(r.OilCe > 0 ? Units.Volume(r.AvgFuel / r.OilCe, NF.Rate) : Units.Weight(r.AvgFuel, NF.Rate)); return; }
                    Rate(sb, r.OilCe > 0 ? r.AvgFuel / r.OilCe : r.AvgFuel); sb.Append(r.OilCe > 0 ? " gal" : " lb");
                    return;
                case ColWake:
                    if (!r.Fire) return;
                    // a pending ready-by carries the every day box (ticked: it repeats); with none there is no box
                    bool pending = !double.IsNaN(r.Wake);
                    if (pending) sb.Append(Box(r.Daily, r.May)).Append(' ');
                    if (r.WakeLack != LackNone) { sb.Append("<color=#").Append(Red).Append('>').Append(LackText(r.WakeLack)).Append("</color>"); return; }
                    // a ready-by that was dropped because its time had passed (the host's, for the session: HouseRow.Missed): a
                    // daily engine has the next one pending, and says it was missed until that one comes
                    if (!double.IsNaN(r.Missed) && (!pending || r.Daily)) { sb.Append("<color=#").Append(Red).Append('>').Append(MissedText); TimeOfDay(sb, r.Missed); sb.Append("</color>"); return; }
                    if (pending) { sb.Append("by "); TimeOfDay(sb, r.Wake); }
                    return;
                case ColGlass:
                    if (!r.Fire || !r.Glass) return;
                    if (Units.Now.Weight != UMode.Original) { sb.Append(Units.Weight(r.Borrowed, NF.Rate)).Append(" low"); return; }
                    Rate(sb, r.Borrowed); sb.Append(" lb low");
                    return;
                case ColSteam:
                    if (!r.Fire) return;
                    if (Units.Now.Weight != UMode.Original) { sb.Append(Units.Weight(r.Using, NF.Steam, "", false)).Append(" / ").Append(Units.Weight(r.Making, NF.Steam, "", false)); return; }
                    SteamRate(sb, r.Using); sb.Append(" / "); SteamRate(sb, r.Making);
                    return;
                case ColRelight:
                    if (!r.Fire || !(r.RelightHours > 0)) return;
                    if (r.OilCe > 0 ? Units.Now.Volume != UMode.Original : Units.Now.Weight != UMode.Original) { sb.Append(r.OilCe > 0 ? Units.Volume(RelightShown(r) / r.OilCe, NF.Rate) : Units.Weight(RelightShown(r), NF.Rate)).Append(", "); Eta(sb, r.RelightHours); return; }
                    Rate(sb, r.OilCe > 0 ? RelightShown(r) / r.OilCe : RelightShown(r)); sb.Append(r.OilCe > 0 ? " gal, " : " lb, "); Eta(sb, r.RelightHours);
                    return;
            }
        }

        private static void DieselCell(StringBuilder sb, HouseRow r, int col)
        {
            bool est;
            switch (col)
            {
                case ColState:
                    sb.Append(Dot(!r.Off ? ToneGreen : (r.ByAuto ? ToneAmber : ToneMuted))).Append(' ');
                    sb.Append(!r.Off ? "Running" : (r.ByAuto ? Text.AutoStopNote : Text.ShutNote));
                    return;
                case ColFuel:
                    Loaded(sb, BarTone(DieselHours(r, out est), r.Fuel, r.FuelCap), r.Fuel, r.FuelCap);
                    if (Units.Now.Volume != UMode.Original) { sb.Append(Units.Volume(Math.Max(0.0, r.Fuel), NF.Whole)); return; }
                    Whole(sb, (long)Math.Round(Math.Max(0.0, r.Fuel)), true); sb.Append(" gal");
                    return;
                case ColRun:
                    RunText(sb, DieselHours(r, out est), est);
                    if (sb.Length == 0 && !IsStanding(r)) sb.Append(NoFigure);
                    return;
                case ColAuto:
                    sb.Append(Box(r.AutoOn, r.May));
                    return;
                case ColPerHour:
                    if (!r.HaveAvg) return;
                    if (Units.Now.Volume != UMode.Original) { sb.Append(Units.Volume(r.AvgFuel, NF.Rate)); return; }
                    Rate(sb, r.AvgFuel); sb.Append(" gal");
                    return;
            }
        }

        // a bar and a space before its amount (no bar when the capacity isn't known)
        private static void Loaded(StringBuilder sb, int tone, double amount, double capacity)
        {
            int fill = Fill(amount, capacity);
            if (fill >= 0) sb.Append(Bar(tone, fill)).Append(' ');
        }

        // ---- order ----

        // What a column sorts by; not a number: no value, last both ways. The Engine column sorts by the roster's own sort name.
        internal static double SortValue(HouseRow r, int col)
        {
            if (!r.On) return double.NaN;
            switch (col)
            {
                case ColState:
                    if (!r.Steam) return 10 + (!r.Off ? 0 : (r.ByAuto ? 1 : 2));
                    return !r.Fire ? double.NaN : (r.Mode == (int)FireMode.Out && double.IsNaN(r.BedLeft) ? 3 : r.Mode);
                case ColFuel: return r.Steam && !r.Tender ? double.NaN : Share(r.Fuel, r.FuelCap);
                case ColWater: return r.Steam && r.Tender ? Share(r.Water, r.WaterCap) : double.NaN;
                case ColRun: return RunValue(r);
                case ColBoiler: return r.Steam && r.Fire ? Share(r.Psi, r.Pmax) : double.NaN;
                case ColAuto: return r.Steam ? double.NaN : (r.AutoOn ? 1 : 0);
                case ColPerHour: return r.HaveAvg ? r.AvgFuel : double.NaN;
                case ColWake: return r.Steam && r.Fire ? r.Wake : double.NaN;
                case ColGlass: return r.Steam && r.Fire && r.Glass ? r.Borrowed : double.NaN;
                case ColSteam: return r.Steam && r.Fire ? r.Using : double.NaN;
                case ColRelight: return r.Steam && r.Fire && r.RelightHours > 0 ? r.RelightHours : double.NaN;
                default: return double.NaN;
            }
        }

        private static double Share(double amount, double capacity) => capacity > 0 ? Math.Max(0.0, amount) / capacity : double.NaN;

        // The usual order (no column chosen): steam first, then diesels, each by the roster's sort name.
        internal static int Usual(HouseRow a, HouseRow b)
        {
            if (a.Steam != b.Steam) return a.Steam ? -1 : 1;
            int c = string.Compare(a.Sort, b.Sort, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
        }

        internal static int Compare(HouseRow a, HouseRow b, int col, bool desc)
        {
            if (col == ColEngine)
            {
                int n = string.Compare(a.Sort, b.Sort, StringComparison.OrdinalIgnoreCase);
                if (n == 0) n = string.CompareOrdinal(a.Id, b.Id);
                return desc ? -n : n;
            }
            if (col > ColEngine && col < ColCount)
            {
                double x = SortValue(a, col), y = SortValue(b, col);
                bool hx = !double.IsNaN(x), hy = !double.IsNaN(y);
                if (hx != hy) return hx ? -1 : 1;
                if (hx && x != y) return (x < y ? -1 : 1) * (desc ? -1 : 1);
            }
            return Usual(a, b);
        }

        // ---- bulk actions ----

        // A request code is a steam engine's (the fire, wake up) or a diesel's (start, shut down, auto start-stop).
        internal static bool ForSteam(int code) => IsWake(code) || Requests.ValidFor(true, code);

        // Whether a bulk action goes to this row: selected, shown, the mod on, and the code its kind of engine takes.
        internal static bool Takes(HouseRow r, int code) =>
            r.Selected && r.Shown && r.On && (r.Steam ? ForSteam(code) : Requests.ValidFor(false, code));

        // The line under the buttons after a bulk action: "Light: 3 engines", "Light: 2 engines, 1 not allowed",
        // "Light: not allowed" (none sent), "Light: none selected".
        internal static string BulkLine(string what, int sent, int refused)
        {
            if (sent == 0) return what + (refused == 0 ? ": none selected" : (refused == 1 ? ": not allowed" : ": " + refused + " not allowed"));
            string s = what + ": " + sent + (sent == 1 ? " engine" : " engines");
            return refused > 0 ? s + ", " + refused + " not allowed" : s;
        }

        // The Wake up cell's tooltip: only where the cell has the every day box.
        internal const string DailyTitle = "Every day", DailyTip = "Ready at this time every day.";
        internal static bool HasDailyBox(HouseRow r) => r != null && r.On && r.Fire && r.Steam && !double.IsNaN(r.Wake);

        // The wake up picker: minutes of the day in steps of five; "05:55" for 355.
        internal const int WakeStepMinutes = 5, WakeDefaultMinute = 360;
        internal static string MinuteText(int minute)
        {
            var sb = new StringBuilder(5);
            TimeOfDay(sb, minute * 60.0);
            return sb.ToString();
        }
    }

    // One engine's row in the Engine House: what the reader (src/HouseTable.cs) last read of it. Game-free: `Car` is the reader's own
    // (the game's locomotive), an object here.
    internal sealed class HouseRow
    {
        internal string Id, Name = "", Sort = "";
        internal bool Steam;
        internal object Car, FuelCar;             // the reader's: the locomotive, and the car whose capacities were read
        internal int FuelSlot = -1, WaterSlot = -1;   // the reader's: that car's load slots (-1: none)
        internal int MayReads;                    // the reader's: reads as a client since the authority was last asked
        internal bool Seen, Shown, Selected;      // met by this read; in the sheet's view; ticked
        internal bool On, Fire, May;              // the mod on in this world; fire states on; this player may change it
        internal bool Ae, Mu; internal string Train;
        internal bool Moving;                     // |velocity| over Move.MovingMph (the reader's)
        // steam: the fire (FireMode as a number), the share of an Out bed still burning (not a number: none), the tender
        internal int Mode; internal double BedLeft = double.NaN;
        internal bool Tender;
        // coal lb (steam) or fuel gal (diesel), its capacity, the last hour's average an hour; water gal the same
        internal double Fuel, FuelCap, AvgFuel, Water, WaterCap, AvgWater;
        internal double OilCe;   // Lb of coal as fired a gallon of an oil-fired engine's fuel stands for (0: coal). Fuel, FuelCap and the rates stay lb of coal as fired; only the words and figures shown are gallons
        internal bool HaveAvg;
        internal bool HaveRecent; internal double RecentFuel, RecentWater;   // The last five minutes' rates (HaveRecent: there is that much history)
        internal double Psi, Pmax; internal bool CanMove = true;
        internal bool Glass; internal double Borrowed, Using, Making, RelightCoal, RelightHours;
        internal double Wake = double.NaN; internal int WakeLack;
        internal bool Daily;                      // the pending ready-by repeats every day
        internal double Missed = double.NaN;      // a dropped wake up's ready-by (the host's memory of this session; not a number: none)
        // for the estimate (not a number: none to give). Steam: the standing burn Hot (coal lb and water gal an hour) and
        // Banked (coal), the coal a settled Hot bed holds and the coal on the grate now (lb); the boiler and tuning they were
        // worked for (the reader's: worked again only when either changes).
        internal double IdleCoal = double.NaN, IdleWater = double.NaN, BankCoal = double.NaN, IdleBed = double.NaN, Bed = double.NaN;
        internal object RatesFor, RatesTune;
        internal int RatesAir;   // Weather: the air the standing rates were worked in (Boiler.AirKey: whole degrees and rain), so they are worked again as it moves a degree
        // diesel: the idle burn, gal an hour (not a number: the mod doesn't charge this engine's fuel)
        internal double IdleGph = double.NaN;
        // diesel
        internal bool Off, ByAuto, AutoOn = true;
    }

    // The table behind the Engines tab: which rows show, in what order, which columns, and the text each cell last got. A refresh
    // works every cell's text out into one buffer and hands on only the ones that changed (Put); the cells themselves are made
    // again only when the shape changes (the count of rows shown, or the columns). The order is decided when the player asks (a
    // column title, a filter, a build of the window (its first show in a world, a settings change): Thaw) and kept between, so no row jumps under the pointer; a row that goes is
    // taken out and a new one joins at the end.
    internal sealed class HouseSheet
    {
        internal readonly List<HouseRow> Rows = new List<HouseRow>();   // every engine (the reader's)
        internal readonly List<HouseRow> View = new List<HouseRow>();   // the rows shown, in order
        internal int Filter, SortCol = -1, Toggles = House.DefaultToggles;
        internal bool SortDesc, Fire = true;
        internal int Lines = -1, Shape = -1;      // what the cells were last made for (Bound)
        internal int[] Cols = new int[0];
        internal int Puts;                        // the cell texts the last Refresh handed on
        private string[][] _text;
        private bool _thaw = true;
        private readonly StringBuilder _sb = new StringBuilder(200);
        private readonly Comparison<HouseRow> _order;

        internal HouseSheet() { _order = (a, b) => House.Compare(a, b, SortCol, SortDesc); }

        internal void Thaw() { _thaw = true; }

        internal static bool Shows(HouseRow r, int filter) =>
            filter == House.FilterAll || (filter == House.FilterSteam && r.Steam) || (filter == House.FilterDiesel && !r.Steam)
            || (filter == House.FilterSelected && r.Selected);

        internal int Mask => House.Mask(Filter, Toggles, Fire);

        // Decides the rows shown and their order. True when the shape differs from the cells' (the caller makes the cells again,
        // then calls Bound); false: Refresh may run.
        internal bool Arrange()
        {
            if (_thaw)
            {
                _thaw = false;
                View.Clear();
                for (int i = 0; i < Rows.Count; i++) { Rows[i].Shown = Shows(Rows[i], Filter); if (Rows[i].Shown) View.Add(Rows[i]); }
                View.Sort(_order);
            }
            else
            {
                for (int i = View.Count - 1; i >= 0; i--)
                    if (!View[i].Seen || !Shows(View[i], Filter)) { View[i].Shown = false; View.RemoveAt(i); }
                for (int i = 0; i < Rows.Count; i++)
                    if (!Rows[i].Shown && Shows(Rows[i], Filter)) { Rows[i].Shown = true; View.Add(Rows[i]); }
            }
            return View.Count != Lines || Mask != Shape;
        }

        // The cells were made for the view as it is now: line 0 the titles, then a line a row; every text is put again.
        internal void Bound()
        {
            Lines = View.Count; Shape = Mask;
            int n = 0;
            for (int c = 0; c < House.ColCount; c++) if ((Shape & (1 << c)) != 0) n++;
            Cols = new int[n];
            n = 0;
            for (int c = 0; c < House.ColCount; c++) if ((Shape & (1 << c)) != 0) Cols[n++] = c;
            _text = new string[Lines + 1][];
            for (int i = 0; i <= Lines; i++) _text[i] = new string[Cols.Length];
        }

        // Every cell's text worked out; `put` gets each one that differs from what its cell holds. Returns how many.
        internal int Refresh(Action<int, int, string> put)
        {
            Puts = 0;
            if (_text == null || View.Count != Lines) return 0;
            for (int line = 0; line <= Lines; line++)
                for (int c = 0; c < Cols.Length; c++)
                {
                    _sb.Length = 0;
                    if (line == 0) House.Header(_sb, Cols[c], this); else House.Cell(_sb, View[line - 1], Cols[c]);
                    string was = _text[line][c];
                    if (was != null && House.Same(_sb, was)) continue;
                    string now = _sb.Length == 0 ? "" : _sb.ToString();
                    _text[line][c] = now;
                    if (put != null) put(line, c, now);
                    Puts++;
                }
            return Puts;
        }

        internal string TextAt(int line, int c) => _text[line][c] ?? "";

        internal bool AllSelected()
        {
            if (View.Count == 0) return false;
            for (int i = 0; i < View.Count; i++) if (!View[i].Selected) return false;
            return true;
        }

        internal int SelectedShown()
        {
            int n = 0;
            for (int i = 0; i < View.Count; i++) if (View[i].Selected) n++;
            return n;
        }

        internal const int Nothing = 0, Done = 1, Jump = 2, Auto = 3, EveryDay = 4;

        // A click on a cell. Done: the sheet took it (a tick box; a column title: sort by it one way, then the other, then the usual
        // order; the title of the tick column: all or none). Jump, Auto and EveryDay are the caller's, with the row.
        internal int Click(int line, int c, out HouseRow row)
        {
            row = null;
            if (line < 0 || line > View.Count || c < 0 || c >= Cols.Length) return Nothing;
            int col = Cols[c];
            if (line == 0)
            {
                if (col == House.ColSelect)
                {
                    bool all = !AllSelected();
                    for (int i = 0; i < View.Count; i++) View[i].Selected = all;
                    return Done;
                }
                if (SortCol != col) { SortCol = col; SortDesc = false; }
                else if (!SortDesc) SortDesc = true;
                else SortCol = -1;
                Thaw();   // a title click sorts afresh
                return Done;
            }
            row = View[line - 1];
            if (col == House.ColSelect) { row.Selected = !row.Selected; return Done; }
            if (col == House.ColEngine) return Jump;
            if (col == House.ColAuto && !row.Steam && row.On) return Auto;
            if (col == House.ColWake && House.HasDailyBox(row)) return EveryDay;
            return Nothing;
        }
    }
}
