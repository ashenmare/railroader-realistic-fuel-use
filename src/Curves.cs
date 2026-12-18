using System;
using System.Collections.Generic;

namespace RealisticFuelUse
{
    // PERFORMANCE CURVES, the game-free core (part 1: no window yet). One steam engine's pull, power and steam against speed, worked from the same inputs the live code reads and
    // through the same functions it calls. Compiles with src/Logic.cs alone, no Unity or game type, so it runs offline (tools/curves), in a unit check (tests/curves.sh) and later in a window.
    //
    // WHAT IS CALLED, NOT RE-DERIVED (every number below comes out of Logic.cs):
    //   the game's pull's falloff ...... SuperPower.GameFalloff (Logic.cs), the game's own TrainMath.TractiveEffortFalloff worked in double
    //   the reverser's multiplier ...... HookUp.PowerMultiplierAt, the game's ReverserPowerMultiplier in its float arithmetic
    //   the most-pull cutoff ........... SuperPower.Best (the cutoff the Modern table is made at)
    //   the piston speed factor ........ Piston.Speed, Piston.Factor, Piston.Result, Piston.GameFactor (RFU's replacement of TrainMath.PistonSpeedEfficiency, PistonHook.After)
    //   a Modern engine's pull ......... SuperPower.Design, SuperPower.Table, SuperPower.Pull (SuperHook.After, SuperHook.Make)
    //   the steam an ihp-hour .......... Burn.Working (Steam.Draws), Burn.Rescale (Modern boiler), Burn.AddSteam (booster)
    //   the boiler's most steam ........ Boiler.Make, Boiler.Modernize, Boiler.SteamMax (Boiler.Derive)
    //   the grate and the surface ...... Burn.Te0, Burn.SweptCuFt, Burn.GrateFor, Burn.HsOrEstimate (Steam.Make)
    //   the booster .................... Booster.Pull, Booster.SteamLbH, Booster.Limit
    // WHAT THE GAME-TYPED FILES DO AND THIS FILE REPEATS (they name game types, so a game-free file cannot call them; each is pinned by tests/CurveCheck.cs):
    //   the starting pull: the definition's published pull when it has one, else 0.85 D^2 n S P / (2 d); in float, as the game works it
    //   the engine's pull: regulator x MaximumTractiveEffortAtVelocity x reverser multiplier x piston factor
    //   the grate and surface the live engine is made with, SuperHook.Make's table inputs
    //   the adhesion limit: dry rail, wheel speed = train speed
    //   the top speed's fade: TE x lerp(1, 0) from the top speed to one mph over it
    //
    // THE STATE ASSUMED (the live path depends on all of it; this is the steady state the curves describe):
    //   full boiler pressure held (the pressure factor of Hooks.AfterEngineTe is 1; beyond the boiler's limit the live engine's pressure sags, it does not stop at the limit), a hot fire at the grate limit
    //   setting (Tuning default 150 lb a sq ft an hour), water in the glass, the injector keeping up, the cylinder cocks shut (no extra steam), no pump, dynamo or whistle (AuxLbH adds them, 0 by default),
    //   full regulator (no throttling cost, Rule.Throttle 1), the reverser at the cutoff of most pull where the cylinders are the limit and shortened to the cutoff that makes the pull the boiler
    //   can hold where the boiler is (a shorter cutoff is the only way a full-regulator engine draws less steam), the engine in perfect condition and the track dry, the wheels at the train's speed (no slip), the
    //   top speed the middle of the game's roll (driver diameter in inches + 7; it draws 5 to 9 at each engine's first look), the weight on the drivers the definition's (a
    //   full tender), a booster, when asked for, cut in from a start and held to its 35 mph cut-out.
    // AN ARTICULATED: the game runs every engine set as a simple engine of its own (its own cylinders, pressure, drivers, weight and share of the heating surface), all on the one reverser and
    //   regulator, and adds their pulls; each set meets the rail with its own weight.
    //   This mod charges ONE boiler for the work of all of them together (Steam.cs Draws: the sets' horsepower summed, the main set's pressure and cutoff, a compound's
    //   factor on the sum). The core repeats exactly that: CurveEngine.Sets holds the sets besides the main one, Pull adds them, the boiler's limit is found on the sum. Nothing is modeled that the
    //   game does not run: a compound's low pressure set is a simple engine at the pressure its definition gives, there is no receiver. notes/ARTICULATED-CURVES.md has the file:line of each.
    // HP is RIM horsepower, the game's TrainMath convention: tractive effort at the wheel rim x mph / 375, before the engine's and tender's own running resistance.
    // It is not drawbar horsepower; a real dynamometer figure is lower by that resistance. ihp = rim hp / 0.87 (Burn.MachineEff).
    // One engine set of an articulated besides the main one, as the game's SteamEngine of it stands: its own cylinders, drivers and pressure, the share of the heating surface the game gave it
    // (ArticulatedSteamLocomotive.DistributeBoilerCapacity), its share of a published pull (DistributePublishedTractiveEffort; 0 is none: the formula), its own weight on the rail, and the top speed its
    // reverser multiplier is worked with (the SteamEngine field's own 75 mph: the game rolls a top speed for the main engine only).
    internal struct CurveSet
    {
        internal double BoreIn, StrokeIn, DriverIn, Psi, HsShare, WodLb, PublishedTe, TopMph;
        internal int Cylinders;
        internal const double GameTopMph = 75.0;   // SteamEngine.MaximumSpeedMph's initial value
    }

    internal struct CurveEngine
    {
        internal string Id;
        internal double BoreIn, StrokeIn, DriverIn, Psi, TotalHs, WodLb;   // inches, inches, inches, psi, sq ft (the definition's total, superheater included), lb on the drivers
        internal int Cylinders;                                            // the engine's cylinders (2 is the game's; Burn.CylDefault)
        internal double PublishedTe;                                       // the definition's published starting pull (SteamLocomotiveDefinition.PublishedTractiveEffort); 0 is none
        internal EngineSpec Row;                                           // this mod's own table's row (EngineTable), with engines.json's fields over it when a player has any
        internal bool Compound;                                            // a compound (Burn.CompoundSteam on the work); the CLI takes it from the row, else not
        internal bool Sh;                                                  // superheated (the work's steam rate); Make takes the row's, the live reader the engine's own (Steam.Superheated)
        internal bool ModernOn;                                            // the modern rule is in force for this engine (the row marks it, its size is in SuperHook's list and the rule is on); Make takes the row's mark
        internal bool ExpressOn;                                           // the Express rule is in force for this engine (the row marks it Express and not Modern, its size is in SuperHook's list and the rule is on); Make takes the row's mark. Its boiler is its own with a steam figure in the row, else the plain one
        internal Boiler Live;                                              // the live engine's own boiler (Rec.B), used as it stands when given: its grate, surface, modern state and burner cap; the window reads it, the CLI makes one (BoilerOf)
        internal bool Oil;                                                 // an oil burner (the boiler is made with the burner's cap, Boiler.Make's oil flag; Oil.BurnerCapShare is 1 today, so no number moves)
        internal double TopMph;                                            // the engine's top speed, mph; NaN: driver + SuperPower.TopAdd
        internal bool PistonFix;                                           // RFU's piston speed curve (the setting, default on); off: the game's own
        internal bool UseBooster;                                          // the booster fitted (needs a row with its figures)
        internal int GrateCap;                                             // the Grate limit setting, lb a sq ft an hour
        internal double AuxLbH;                                            // steam an hour the pump, dynamo and whistle take besides the work (0: none)
        internal CurveSet[] Sets;                                          // an articulated's engine sets besides the main one; null: a rod engine. The fields above are then the MAIN set's (PublishedTe its share of a published pull)
        internal double HsShare;                                           // an articulated's main set's share of the heating surface (the pull's falloff); read only when Sets is given (TotalHs stays the definition's total, for the boiler)
        internal Tuning Tune;                                              // the settings' tuning the boiler is made with when the engine has no live boiler (a library model, 1.8.1); null: the default, with GrateCap

        internal static CurveEngine Make(string id, double bore, double stroke, double driver, double psi, double totalHs, double wod, double published, EngineSpec row)
        {
            return new CurveEngine
            {
                Id = id, BoreIn = bore, StrokeIn = stroke, DriverIn = driver, Psi = psi, TotalHs = totalHs, WodLb = wod, PublishedTe = published, Row = row,
                Cylinders = Burn.CylOf(row.Cyl, 0), Compound = row.Cp == true, Sh = row.Sh ?? false, ModernOn = row.Modern == true, ExpressOn = row.Express == true && row.Modern != true, Oil = false, TopMph = double.NaN, PistonFix = true, UseBooster = false, GrateCap = Tuning.GrateCapDefault, AuxLbH = 0.0,
            };
        }
    }

    internal struct CurveRow
    {
        internal double Mph;
        internal double Cutoff;          // the most-pull cutoff (SuperPower.Best): the reverser the curve is drawn at
        internal double GamePull;        // lb: the game's pull at full regulator and that cutoff, with RFU's piston curve (and the Modern table where the row marks it), before slip. The rest of the curve is worked from it; it is NOT the Vanilla line
        internal double GameHp;          // rim hp of GamePull
        internal double VanillaPull;     // lb: what the game ALONE gives this engine at full regulator, unlimited steam: no table, the game's own piston factor and cylinder count, at the cutoff of most pull for that pull. The window's thin line
        internal double VanillaHp;       // rim hp of VanillaPull
        internal double Adhesion;        // lb: the dry rail's limit on the drivers (weight x friction)
        internal double BoilerPull;      // lb: the pull whose working steam (and the booster's, and the auxiliaries') is the boiler's most WITH THE REVERSER LEFT AT MOST PULL (scaled from the game's pull; it is a part-
                                         // regulator point, not a full-regulator one, and is shown for comparison only); NaN at a stand
        internal double TunedPull;       // lb: the pull the boiler holds at FULL regulator: the shortest cutoff that makes it, the most-pull cutoff beyond the game's pull; NaN at a stand
        internal double TunedCutoff;     // the cutoff at that pull
        internal double Drivers;         // lb: the drivers' pull delivered: the least of GamePull, TunedPull and Adhesion
        internal double BoosterPull;     // lb: the booster's pull, after the slip step, 0 when out or not fitted
        internal double Avail;           // lb: Drivers + BoosterPull
        internal double RailHp;          // rim hp of Avail
        internal double Ihp;             // the drivers' indicated hp the steam is charged on (the pull before the slip step / 0.87)
        internal double SteamPerIhp;     // lb of steam an ihp-hour (Burn.PerIhp x compound x Modern rate) at the cutoff run
        internal double SteamWork, SteamBooster, SteamAux, SteamDrawn;   // lb an hour: the cylinders, the booster, the auxiliaries, their sum
        internal double SteamMax;        // lb an hour, the boiler's most
        internal double RunCutoff;       // the cutoff the engine runs at: the most-pull one, or the shortened one where the boiler limits
        internal string Limit;           // what binds: "cylinders" (the game's pull), "boiler" or "adhesion"
        internal double FuelGph;         // a diesel: the fuel an hour RFU charges at full notch at this speed (gal), 0 for a steam engine
        internal double AeCutoff, AePull;   // the Auto Engineer's most-pull notch on its 0.05 grid (HookUp.MostPullTable), and the pull there: for comparison only
    }

    internal sealed class CurveResult
    {
        internal CurveEngine Engine;
        internal double StartTe, Te0Own, Grate, Hs, SteamMax, TopMph, TopMin, TopMax, Qloss, LossLbH;   // Qloss: BTU an hour the hot boiler loses standing; LossLbH: that over the heat a lb of steam takes (Boiler.Lref)
        internal string GrateFrom;
        internal bool Modern, Superheated;
        internal bool Express;                 // an Express engine's table is in the pull; never with Modern
        internal bool Diesel;                  // a diesel's curve (Curves.RunDiesel): GamePull is the game's own maximum, Avail the simulation's steady pull, FuelGph the fuel; no steam, boiler or crossover
        internal double MaxHp, HpKneeMph, PeakFuelGph;   // a diesel: the definition's horsepower, the speed the horsepower limit takes over from the starting pull, the most fuel an hour
        internal double BoostSize, BoostLimit;
        internal double CrossoverBoilerMph;    // the speed the working steam at the game's pull first passes what the boiler can make (NaN: never); at the most-pull cutoff
        internal double CrossoverEndMph;       // the speed above it where the steam at the game's pull is back under what the boiler can make (NaN: it never is, or never passed)
        internal double CrossoverTableMph;     // a Modern engine: the speed the table's boiler term first drops under its cylinder term (NaN: not Modern, or never)
        internal double PeakHp, PeakHpMph;     // the most rim hp of Avail and where
        internal List<CurveRow> Rows = new List<CurveRow>();
    }

    internal static class Curves
    {
        internal const double MphToKmh = 1.609344;   // the game's wheel speed is meters a second, x 3.6 for km/h, x 2.23694 for mph
        // the dry rail's coefficient of friction: 7.5 / (km/h + 44) + 0.161
        // the adhesion limit and the top speed's fade are the game's, repeated here
        internal static double Friction(double mph) => 7.5 / (Math.Abs(mph) * MphToKmh + 44.0) + 0.161;
        internal static double Adhesion(double wodLb, double mph) => Math.Max(0.0, wodLb) * Friction(mph);

        // the game's fade over the top speed: lerp(1, 0, inverseLerp(top, top + 1, mph))
        internal static double Fade(double mph, double top)
        {
            double x = mph - top;
            return x <= 0.0 ? 1.0 : (x >= 1.0 ? 0.0 : 1.0 - x);
        }

        // the starting pull, SteamEngineCharacteristics.StartingTractiveEffort in float: the published pull, else 0.85 D^2 n S P / (2 d)
        internal static float StartTe(double bore, double stroke, double psi, double driver, int cylinders, double published)
        {
            if (published > 0) return (float)published;
            float d = (float)bore;
            return 0.85f * (float)Math.Pow(d, 2.0) * (float)cylinders * (float)stroke * (float)psi / (2f * (float)driver);
        }

        // the top speed: the engine's own rolled one when the window gives it, else the middle of the game's roll (driver in inches + a random 5 to 9)
        internal static float TopOf(CurveEngine e) => double.IsNaN(e.TopMph) ? (float)e.DriverIn + SuperPower.TopAdd : (float)e.TopMph;

        // the grate and the heating surface the live engine's boiler is made with: the estimate from the cylinders' own starting pull (never the published one), the row over it
        internal static void GrateAndSurface(CurveEngine e, out double grate, out double hs, out string from, out double te0Own)
        {
            te0Own = Burn.Te0(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, e.Cylinders);
            double swept = Burn.SweptCuFt(e.BoreIn, e.StrokeIn, e.Psi, e.Psi, e.Cylinders);
            // an articulated: every set's own starting pull and swept volume, added (Steam.cs Make: a low pressure set's volume weighted by its pressure over the main one's)
            if (e.Sets != null)
                foreach (CurveSet s in e.Sets) { te0Own += Burn.Te0(s.BoreIn, s.StrokeIn, s.Psi, s.DriverIn, s.Cylinders); swept += Burn.SweptCuFt(s.BoreIn, s.StrokeIn, s.Psi, e.Psi, s.Cylinders); }
            hs = Burn.HsOrEstimate(e.TotalHs, te0Own);
            grate = Burn.GrateFor(e.Row.Grate, e.Row.Hs, te0Own, e.TotalHs, swept, e.Psi, Burn.GrateSuper(e.Row, e.Sh), out from);
            if (e.Row.Hs > 0) hs = e.Row.Hs;
            if (e.Row.Grate > 0) grate = e.Row.Grate;
        }

        // The boiler as the live engine has it (Steam.Make :370-375): made from the surface, grate and pressure, modernized when the row marks it
        internal static Boiler BoilerOf(CurveEngine e, double grate, double hs)
        {
            Tuning tune = e.Tune != null ? e.Tune : e.GrateCap == Tuning.GrateCapDefault ? Tuning.Default : new Tuning(e.GrateCap, Tuning.BankDefault, Tuning.HotLossDefault, Tuning.LitDefault, Tuning.StartDefault, Tuning.CoolDefault);
            Boiler b = Boiler.Make(hs, grate, e.Psi, e.Row.Water, e.Row.Steel, e.Row.Ua, tune, e.Oil);
            if (e.ModernOn) b.Modernize(true, e.Row.Fwh == true, e.Row.SteamLbH);
            b.Fwh = e.Row.Fwh == true; b.SteamOwn = e.Row.SteamLbH;
            if (e.ExpressOn && !e.ModernOn) b.Expressify(true, e.Row.Fwh == true, e.Row.SteamLbH);   // an Express engine with its own steam figure
            return b;
        }

        // A Modern engine's pull table, made as SuperHook.Make makes it: the published pull or the formula with two cylinders, the shipped row's design boiler at the default grate limit
        internal static float[] ModernTable(CurveEngine e, out double ratedPull, out double designSteam, out double ask)
        {
            ratedPull = StartTe(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, 2, e.PublishedTe);
            if (e.ExpressOn && !e.ModernOn)
            {
                // an Express engine's table, as SuperHook.Make makes it: the engine's own boiler at the default grate limit (its row's steam figure, else the plain boiler's)
                designSteam = ExpressPower.Design(e.Row, e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, e.TotalHs, out double ge, out double he);
                return ExpressPower.Table(ratedPull, (float)e.StrokeIn, (float)e.DriverIn, e.Psi, e.Row.Sh ?? true, designSteam, he, e.TotalHs, out ask);
            }
            designSteam = SuperPower.Design(e.Row, e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, e.TotalHs, out double g, out string f);
            return SuperPower.Table(ratedPull, (float)e.StrokeIn, (float)e.DriverIn, e.Psi, e.Row.Sh ?? true, e.Row.Valves == 2, designSteam, out ask);
        }

        // The engine's tractive effort at a speed and a cutoff, full regulator: the maximum pull at the speed x the reverser's multiplier x the piston factor (1 for a marked engine,
        // whose table carries it, PistonHook.After), faded over the top speed. Before the slip step.
        // An articulated: the main set's pull and every other set's, added, as the game adds them. One cutoff for all (UpdateEngineSetControls copies the main
        // engine's reverser and regulator to every set).
        internal static double Pull(CurveEngine e, float[] table, double ratedPull, double cutoff, double mph, float top)
        {
            double p = MainPull(e, table, ratedPull, cutoff, mph, top);
            if (e.Sets != null) for (int i = 0; i < e.Sets.Length; i++) p += SetPull(e, e.Sets[i], cutoff, mph, top);
            return p;
        }

        // An articulated from its definition's figures, as a fresh car of it is made, in the game's own order and float arithmetic. `e` holds the main set (PublishedTe the definition's whole
        // published pull, 0 for none), `sets` the others' own pistons, drivers, pressure and weight:
        //   InitializeAdditionalEngineSets: one SteamEngine a set, two cylinders, the field's own 75 mph top speed;
        //   DistributePublishedTractiveEffort: a published pull is shared between every engine by its formula pull, and is each engine's override;
        //   DistributeBoilerCapacity (:339-356): the heating surface is shared by each engine's start pull (LINQ's Sum of floats adds in double and casts to float);
        //   then this mod's cylinder counts (Steam.CylApply, after the shares are fixed: they are not shared again).
        internal static void Articulate(ref CurveEngine e, CurveSet[] sets, int published, double totalHs, int[] cyl)
        {
            int n = sets.Length;
            var formula = new float[n + 1];
            formula[0] = StartTe(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, 2, 0.0);
            for (int i = 0; i < n; i++) formula[i + 1] = StartTe(sets[i].BoreIn, sets[i].StrokeIn, sets[i].Psi, sets[i].DriverIn, 2, 0.0);
            var start = (float[])formula.Clone();   // each engine's MaximumTractiveEffort
            float pub = published;
            e.PublishedTe = published > 0 ? pub : 0.0;
            if (published > 0)
            {
                float sum = 0f;
                for (int i = 0; i <= n; i++) sum += formula[i];
                if (sum > 0f)
                {
                    for (int i = 0; i <= n; i++) start[i] = pub * (formula[i] / sum);
                    e.PublishedTe = start[0];
                    for (int i = 0; i < n; i++) sets[i].PublishedTe = start[i + 1];
                }
                else start[0] = pub;   // not shared: the main engine keeps the whole published pull
            }
            double all = 0.0;
            for (int i = 0; i <= n; i++) all += start[i];
            float total = (float)all, hs = (float)totalHs;
            e.TotalHs = totalHs;
            e.HsShare = total > 0f ? hs * start[0] / total : hs;
            for (int i = 0; i < n; i++)
            {
                sets[i].HsShare = total > 0f ? hs * start[i + 1] / total : hs;
                sets[i].TopMph = CurveSet.GameTopMph;
                sets[i].Cylinders = Burn.CylOf(cyl, i + 1);
            }
            e.Sets = sets;
        }

        // the start pull of every set together (the live engine's: each SteamEngine.MaximumTractiveEffort, added)
        internal static double StartAll(CurveEngine e)
        {
            double t = StartTe(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, e.Cylinders, e.PublishedTe);
            if (e.Sets != null) foreach (CurveSet s in e.Sets) t += StartTe(s.BoreIn, s.StrokeIn, s.Psi, s.DriverIn, s.Cylinders, s.PublishedTe);
            return t;
        }

        // One other set's pull: its own start pull at its own pressure, the falloff on its share of the heating surface, the reverser's multiplier at
        // the set engine's own top speed (75), the piston factor of its own stroke and drivers, and the locomotive's fade over its top speed (one maxSpeedMph for every set).
        // Never a Modern table: the modern rule leaves articulated engines out (SuperHook.Build).
        internal static double SetPull(CurveEngine e, CurveSet s, double cutoff, double mph, float top)
        {
            float v = (float)mph;
            float start = StartTe(s.BoreIn, s.StrokeIn, s.Psi, s.DriverIn, s.Cylinders, s.PublishedTe);
            double max = v < 0.001f ? start : SuperPower.GameFalloff(start, s.HsShare, v);
            float ps = Piston.Speed((float)s.StrokeIn, (float)s.DriverIn, v);
            float pf = e.PistonFix ? Piston.Result((float)s.StrokeIn, (float)s.DriverIn, v, e.Row.Valves == 2, Piston.GameFactor(ps)) : Piston.GameFactor(ps);
            float mult = HookUp.PowerMultiplierAt((float)cutoff, v, (float)s.TopMph);
            return max * mult * pf * Fade(mph, top);
        }

        // THE GAME ALONE (the window's thin "Vanilla" line): the pull the game gives this engine with none of this mod's changes and steam without limit. Every piece is the game's own:
        //   the starting pull with the game's cylinder count, 2 (SteamLocomotive for the main engine, SteamEngine's default for an articulated's other sets, which nothing sets), or the definition's
        //   published pull (SteamEngine, TrainMath); the falloff on the engine's heating surface (TrainMath, SteamLocomotive; an articulated's shares, SteamEngine set up by
        //   ArticulatedSteamLocomotive); the reverser's multiplier (TrainMath); the game's own piston factor (SteamEngine, TrainMath: Piston.GameFactor); the fade over the top
        //   speed. Never this mod's table (Modern or Express), piston curve or cylinder count. Worked from the definition's figures as the rest of this file is, not read from a patched
        //   method, so another mod's patch (a boiler or a pull of its own) is not in it. (the same arithmetic as MainPull and SetPull less this mod's parts).
        internal static double VanillaPull(CurveEngine e, double cutoff, double mph, float top)
        {
            double p = VanillaMain(e, cutoff, mph, top);
            if (e.Sets != null) for (int i = 0; i < e.Sets.Length; i++) p += VanillaSet(e.Sets[i], cutoff, mph, top);
            return p;
        }

        private static double VanillaMain(CurveEngine e, double cutoff, double mph, float top)
        {
            float v = (float)mph;
            float start = StartTe(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, Burn.CylDefault, e.PublishedTe);
            double surface = e.Sets != null ? e.HsShare : e.TotalHs;   // an articulated's main set has its share
            double max = v < 0.001f ? start : SuperPower.GameFalloff(start, surface, v);
            float pf = Piston.GameFactor(Piston.Speed((float)e.StrokeIn, (float)e.DriverIn, v));
            float mult = HookUp.PowerMultiplierAt((float)cutoff, v, top);
            return max * mult * pf * Fade(mph, top);
        }

        private static double VanillaSet(CurveSet s, double cutoff, double mph, float top)
        {
            float v = (float)mph;
            float start = StartTe(s.BoreIn, s.StrokeIn, s.Psi, s.DriverIn, Burn.CylDefault, s.PublishedTe);
            double max = v < 0.001f ? start : SuperPower.GameFalloff(start, s.HsShare, v);
            float pf = Piston.GameFactor(Piston.Speed((float)s.StrokeIn, (float)s.DriverIn, v));
            float setMult = HookUp.PowerMultiplierAt((float)cutoff, v, (float)s.TopMph);   // the set engine's own 75 mph top speed
            return max * setMult * pf * Fade(mph, top);
        }

        // the cutoff of most pull of the game's pull alone: a rod engine's is the multiplier's own best; an articulated's is the best of the sets' pulls added (the sets differ in top speed and piston speed), the first of a tie
        internal static float VanillaCutoff(CurveEngine e, double mph, float top)
        {
            float bestC;
            SuperPower.Best((float)mph, top, out bestC);
            if (e.Sets != null)
            {
                double best = -1.0;
                for (int i = 0; i <= 700; i++)
                {
                    float c = 0.15f + i * 0.001f;
                    double p = VanillaPull(e, c, mph, top);
                    if (p > best) { best = p; bestC = c; }
                }
            }
            return bestC;
        }

        // the cutoff of most pull at a speed: a rod engine's is the reverser multiplier's own best (SuperPower.Best); an articulated's sets work their multipliers with different top speeds, so theirs is
        // the best of the pulls added, over the same 0.150 to 0.850 in steps of 0.001 (the first of a tie)
        internal static float BestCutoff(CurveEngine e, float[] table, double ratedPull, double mph, float top)
        {
            float bestC;
            SuperPower.Best((float)mph, top, out bestC);
            if (e.Sets == null) return bestC;
            double best = -1.0;
            for (int i = 0; i <= 700; i++)
            {
                float c = 0.15f + i * 0.001f;
                double p = Pull(e, table, ratedPull, c, mph, top);
                if (p > best) { best = p; bestC = c; }
            }
            return bestC;
        }

        // The pull the rail lets through: a rod engine's least of the pull and its weight's limit; an articulated's sets each against their own weight (one DriverWheelState a set),
        // the pull `pre` shared between them as their pulls stand at the cutoff run.
        // `held`: the rail holds some set back. With none held the pull is `pre` itself, never the sets' shares added again (their sum can round a hair under it, which is not the rail).
        internal static double Delivered(CurveEngine e, float[] table, double ratedPull, double cutoff, double mph, float top, double pre, out bool held)
        {
            if (e.Sets == null) { double a = Adhesion(e.WodLb, mph); held = a < pre; return Math.Min(pre, a); }
            double main = MainPull(e, table, ratedPull, cutoff, mph, top), all = main;
            var sets = new double[e.Sets.Length];
            for (int i = 0; i < sets.Length; i++) { sets[i] = SetPull(e, e.Sets[i], cutoff, mph, top); all += sets[i]; }
            double k = all > 0.0 ? pre / all : 0.0;
            double lim = Adhesion(e.WodLb, mph), got = Math.Min(main * k, lim);
            held = main * k > lim;
            for (int i = 0; i < sets.Length; i++)
            {
                lim = Adhesion(e.Sets[i].WodLb, mph);
                if (sets[i] * k > lim) held = true;
                got += Math.Min(sets[i] * k, lim);
            }
            return held ? got : pre;
        }

        // the weight on every set's drivers together
        internal static double WodAll(CurveEngine e)
        {
            double w = e.WodLb;
            if (e.Sets != null) foreach (CurveSet s in e.Sets) w += s.WodLb;
            return w;
        }

        internal static double MainPull(CurveEngine e, float[] table, double ratedPull, double cutoff, double mph, float top)
        {
            float v = (float)mph;
            float start = StartTe(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn, e.Cylinders, e.PublishedTe);
            bool marked = (e.ModernOn || e.ExpressOn) && table != null;
            double max = v < 0.001f ? start : SuperPower.GameFalloff(start, e.Sets != null ? e.HsShare : e.TotalHs, v);   // TrainMath.TractiveEffort
            float ps = Piston.Speed((float)e.StrokeIn, (float)e.DriverIn, v);
            bool poppet = e.Row.Valves == 2 && !(e.ExpressOn && !e.ModernOn);   // an Express entry is piston valves (SuperHook.Make)
            float own = e.PistonFix ? Piston.Factor(ps, poppet) : Piston.GameFactor(ps);
            if (marked && v >= 0.001f && max > 0.0) max = SuperPower.Pull((float)max, own, (float)ratedPull, table, v);   // SuperHook.After
            float pf = marked ? 1f : (e.PistonFix ? Piston.Result((float)e.StrokeIn, (float)e.DriverIn, v, poppet, Piston.GameFactor(ps)) : Piston.GameFactor(ps));   // PistonHook.After
            float mult = HookUp.PowerMultiplierAt((float)cutoff, v, top);
            return max * mult * pf * Fade(mph, top);
        }

        // the working steam (lb an hour) the live engine is charged for a pull at a speed and cutoff (Steam.Draws :1606-1607), the compound's and a Modern boiler's factors on it
        internal static double WorkSteam(CurveEngine e, Boiler b, double pull, double cutoff, double mph, bool sh, out double ihp, out double perIhp)
        {
            double hp = pull * mph / Burn.HpLbfMph;
            double kc = e.Compound ? Burn.CompoundFor(sh) : 1.0;
            ihp = hp / Burn.MachineEff;
            perIhp = Burn.PerIhp(e.Psi, sh, cutoff, mph, 1.0) * kc * (b.Mod ? b.RateFactor : 1.0);
            if (!(hp > 0)) return 0.0;
            Burn.Work w = Burn.Working(hp * kc, cutoff, mph, 1.0, e.Psi, sh, b.Grate, false, 0.0);
            if (b.Rich) w = Burn.Rescale(w, b.RateFactor, b.Gain, b.Grate);
            return w.Steam;
        }

        // Run the whole curve: speeds 0 to the top speed in 1 mph steps, then the top speed itself.
        internal static CurveResult Run(CurveEngine e)
        {
            var r = new CurveResult { Engine = e };
            double grate, hs, te0; string from;
            GrateAndSurface(e, out grate, out hs, out from, out te0);
            Boiler b;
            if (e.Live != null) { b = e.Live; grate = b.Grate; hs = b.Hs; from = "live"; }
            else b = BoilerOf(e, grate, hs);
            bool sh = e.Sh;
            r.Grate = grate; r.Hs = hs; r.GrateFrom = from; r.Te0Own = te0; r.SteamMax = b.SteamMax; r.Superheated = sh;
            r.StartTe = StartAll(e);
            r.Modern = e.ModernOn; r.Express = e.ExpressOn && !e.ModernOn;
            r.Qloss = b.LossAt(b.Ts); r.LossLbH = b.Lref > 0 ? r.Qloss / b.Lref : 0.0;
            float top = TopOf(e);
            r.TopMph = top; r.TopMin = e.DriverIn + 5.0; r.TopMax = e.DriverIn + 9.0;
            float[] table = null; double rated = 0, design = 0, ask = 0;
            if (r.Modern || r.Express) table = ModernTable(e, out rated, out design, out ask);
            bool booster = e.UseBooster && e.Row.BoosterLb > 0 && e.Row.BoosterAxleLb > 0;
            r.BoostSize = booster ? e.Row.BoosterLb : 0.0; r.BoostLimit = booster ? Booster.Limit(e.Row.BoosterAxleLb) : 0.0;
            float[] ae = HookUp.MostPullTable(top);
            var speeds = new List<double>();
            for (int m = 0; m <= (int)Math.Floor(top); m++) speeds.Add(m);
            if (top > Math.Floor(top)) speeds.Add(top);
            double prevMph = double.NaN;
            r.CrossoverBoilerMph = double.NaN; r.CrossoverTableMph = double.NaN;
            double prevAsk = 0; bool havePrev = false;
            r.CrossoverEndMph = double.NaN;
            foreach (double mph in speeds)
            {
                var row = new CurveRow { Mph = mph, SteamMax = b.SteamMax };
                float bestC = BestCutoff(e, table, rated, mph, top);
                row.Cutoff = bestC;
                row.GamePull = Pull(e, table, rated, bestC, mph, top);
                row.GameHp = row.GamePull * mph / Burn.HpLbfMph;
                row.VanillaPull = VanillaPull(e, VanillaCutoff(e, mph, top), mph, top);   // the game alone, at its own cutoff of most pull
                row.VanillaHp = row.VanillaPull * mph / Burn.HpLbfMph;
                row.Adhesion = Adhesion(WodAll(e), mph);
                double boostPull = 0.0, boostSteam = 0.0;
                if (booster)
                {
                    // cut in from a start and held to its cut-out (Booster.Next: in at 21 mph or under, held in to 35, out above); SteamLbH is only asked while it is cut in (BoosterHook.SteamLbH),
                    // and its floor (the horsepower at 6 mph) would otherwise charge steam above the cut-out
                    boostPull = Booster.Pull(r.BoostSize, r.BoostLimit, mph, 1.0, 1.0) * Fade(mph, top);
                    boostSteam = mph <= Booster.CutOutMph ? Booster.SteamLbH(r.BoostSize, r.BoostLimit, mph, 1.0, 1.0) : 0.0;
                }
                row.BoosterPull = boostPull; row.SteamBooster = boostSteam;
                // the room the cylinders have: the boiler's most, less the booster's steam and the auxiliaries'
                double room = b.SteamMax - boostSteam - e.AuxLbH;
                double ihp, per;
                double steamAtGame = WorkSteam(e, b, row.GamePull, bestC, mph, sh, out ihp, out per);
                // the boiler's pull at the most-pull cutoff: the work's steam is linear in the pull at a fixed cutoff and speed (Burn.Working: ihp x rate), so scale the game's pull to the room
                row.BoilerPull = mph > 0 && steamAtGame > 0 ? row.GamePull * Math.Max(0.0, room) / steamAtGame : double.NaN;
                // with the cutoff set to the pull (the shortest cutoff that makes it): bisect the pull whose steam is the room
                row.TunedPull = double.NaN; row.TunedCutoff = double.NaN;
                if (mph > 0 && steamAtGame > 0)
                {
                    double lo = 0.0, hi = row.GamePull;
                    if (steamAtGame <= room) lo = hi = row.BoilerPull;   // the game's pull fits: past it the cutoff stays the most-pull one, so the steam is linear in the pull and the limit is the same
                    else
                        for (int i = 0; i < 60; i++)
                        {
                            double mid = 0.5 * (lo + hi);
                            if (TunedSteam(e, b, table, rated, mph, top, bestC, mid, sh) <= room) lo = mid; else hi = mid;
                        }
                    row.TunedPull = lo;
                    row.TunedCutoff = CutoffFor(e, table, rated, mph, top, bestC, lo);
                }
                // the pull delivered: the cylinders' (the game's), the boiler's at full regulator (the shortened cutoff), the rail's. The steam is charged on the pull before the slip step (the engine's
                // tractiveEffort, Steam.Draws), so an engine the rail holds back still draws what its cylinders make
                double pre = double.IsNaN(row.TunedPull) ? row.GamePull : Math.Min(row.GamePull, row.TunedPull);
                bool boilerBinds = !double.IsNaN(row.TunedPull) && row.TunedPull < row.GamePull;
                row.RunCutoff = boilerBinds ? row.TunedCutoff : bestC;
                bool held;
                row.Drivers = Delivered(e, table, rated, row.RunCutoff, mph, top, pre, out held);
                row.Avail = row.Drivers + boostPull;
                row.RailHp = row.Avail * mph / Burn.HpLbfMph;
                row.Limit = held ? "adhesion" : (boilerBinds ? "boiler" : "cylinders");
                row.SteamWork = WorkSteam(e, b, pre, row.RunCutoff, mph, sh, out ihp, out per);
                row.Ihp = ihp; row.SteamPerIhp = per; row.SteamAux = e.AuxLbH;
                row.SteamDrawn = row.SteamWork + boostSteam + e.AuxLbH;
                int ai = Math.Max(0, Math.Min(ae.Length - 1, (int)Math.Round(mph / HookUp.TableStepMph)));
                row.AeCutoff = HookUp.ReverserToCutoff(ae[ai]);
                row.AePull = Pull(e, table, rated, row.AeCutoff, mph, top);
                r.Rows.Add(row);
                if (row.RailHp > r.PeakHp) { r.PeakHp = row.RailHp; r.PeakHpMph = mph; }
                // crossovers: the first speed the steam at the game's pull passes the room (linear between the two speeds)
                if (mph > 0)
                {
                    double askNow = steamAtGame - room;                 // over 0: the boiler is the limit at the game's pull
                    if (double.IsNaN(r.CrossoverBoilerMph) && askNow > 0)
                        r.CrossoverBoilerMph = havePrev && prevAsk <= 0 ? prevMph + (mph - prevMph) * (0.0 - prevAsk) / (askNow - prevAsk) : mph;
                    if (!double.IsNaN(r.CrossoverBoilerMph) && double.IsNaN(r.CrossoverEndMph) && askNow <= 0 && mph > r.CrossoverBoilerMph)
                        r.CrossoverEndMph = prevAsk > 0 ? prevMph + (mph - prevMph) * prevAsk / (prevAsk - askNow) : mph;
                    prevAsk = askNow; prevMph = mph; havePrev = true;
                }
                // a Modern engine: the table's boiler term under its cylinder term (Logic.cs SuperPower.Table's min)
                if ((r.Modern || r.Express) && table != null && mph > 0 && double.IsNaN(r.CrossoverTableMph))
                {
                    double cyl, boil;
                    TableTerms(e, mph, bestC, design, rated, sh, out cyl, out boil);
                    if (boil < cyl) r.CrossoverTableMph = mph;
                }
            }
            return r;
        }

        // ---- a diesel ----
        // What the game's own simulation gives at full notch, one entry a whole mph from 0 to the top speed (src/CurveSweep.cs steps the game's own DieselSimulation, so none of its arithmetic is repeated
        // here): the steady pull (lb, before the slip step, the prime mover's own scale for a changed starting pull applied), the generator's output hp (the simulation's MechanicalLoadHp, which the fuel is charged on), and the engine's rpm over its
        // full-notch rpm (the 567's auxiliary load).
        internal struct DieselInput
        {
            internal string Id;
            internal double MaxHp;            // the definition's MaxHorsepower (RFU's fuel curve is made on it)
            internal double Hp8;              // the game's notch 8 maximum hp (PrimeMoverSpec.NotchMaxHp[8])
            internal double StartingTe;       // the starting pull the engine is rated at (DieselPrimeMover.StartingTractiveEffort)
            internal double WodLb;            // the weight the rail holds (the car's weight: the game's AdhesiveWeight for a diesel is the whole car)
            internal double TopMph;           // the definition's MaxSpeedMph
            internal bool Era567;             // the 567-era fuel rates (Burn.Is567)
            internal bool GameFuel;           // the Diesel fuel rates setting is off: the game's own fuel rate stands (FuelConsumptionRate)
            internal double IdleRatio;        // idle rpm over full rpm, NaN with no table
            internal double[] Te, LoadHp, RpmRatio, AvailHp;
        }

        // the game's maximum pull at a speed: the starting pull under 0.1 mph, else the lesser of it and 0.95 x the top notch's hp x 375 / mph (DieselSimulation.CalculateMaxTractiveEffort)
        // the diesel's maximum pull, the starting scale, the fuel the game charges and the adhesion the diesel meets are the game's, repeated here
        internal static double DieselMaxTe(double mph, double hp8, double startingTe)
        {
            if (mph < 0.1) return startingTe;
            return Math.Min(startingTe, hp8 * 0.95 * 375.0 / mph);
        }

        internal static CurveResult RunDiesel(DieselInput d)
        {
            var r = new CurveResult { Diesel = true, MaxHp = d.MaxHp, StartTe = d.StartingTe };
            CurveEngine e = CurveEngine.Make(d.Id, 0, 0, 0, 0, 0, d.WodLb, 0, EngineSpec.None);
            r.Engine = e;
            r.TopMph = d.TopMph; r.TopMin = d.TopMph; r.TopMax = d.TopMph;
            r.CrossoverBoilerMph = double.NaN; r.CrossoverEndMph = double.NaN; r.CrossoverTableMph = double.NaN; r.HpKneeMph = double.NaN;
            int n = (int)Math.Floor(d.TopMph);
            for (int m = 0; m <= n; m++)
            {
                double mph = m;
                var row = new CurveRow { Mph = mph, SteamMax = double.NaN, BoilerPull = double.NaN, TunedPull = double.NaN, TunedCutoff = double.NaN, Cutoff = double.NaN, RunCutoff = double.NaN };
                row.GamePull = DieselMaxTe(mph, d.Hp8, d.StartingTe);
                row.GameHp = row.GamePull * mph / Burn.HpLbfMph;
                row.VanillaPull = row.GamePull; row.VanillaHp = row.GameHp;   // a diesel's thin line was already the game alone: its own simulation's maximum (DieselMaxTe), nothing of this mod's in it
                row.Adhesion = Adhesion(d.WodLb, mph);
                double sim = m < d.Te.Length ? d.Te[m] : 0.0;
                double pre = sim * Fade(mph, d.TopMph);
                row.Drivers = Math.Min(pre, row.Adhesion);
                row.Avail = row.Drivers;
                row.RailHp = row.Avail * mph / Burn.HpLbfMph;
                row.Limit = row.Adhesion < pre ? "adhesion" : "cylinders";   // "cylinders" is the engine's own (the simulation's) limit: the word the core uses for "not the rail, not the boiler"
                double load = m < d.LoadHp.Length ? d.LoadHp[m] : 0.0;
                if (d.Era567) load = Burn.Diesel567InputHp(load);   // the 567 is charged on the generator's output over its efficiency (Diesel.EngineLoadHp)
                row.FuelGph = d.GameFuel ? Math.Max(0.0, m < d.AvailHp.Length ? d.AvailHp[m] : 0.0) * 0.4 / 7.0
                                         : Burn.DieselGph(d.MaxHp, load, d.Era567, d.Era567 ? (m < d.RpmRatio.Length ? d.RpmRatio[m] : double.NaN) : double.NaN, d.IdleRatio, false);
                if (!(row.Limit == "adhesion") && double.IsNaN(r.HpKneeMph) && mph >= 0.1 && row.GamePull < d.StartingTe * 0.99) r.HpKneeMph = mph;
                r.Rows.Add(row);
                if (row.RailHp > r.PeakHp) { r.PeakHp = row.RailHp; r.PeakHpMph = mph; }
                if (row.FuelGph > r.PeakFuelGph) r.PeakFuelGph = row.FuelGph;
            }
            return r;
        }

        // the steam (lb an hour) for the drivers' pull `pull` with the cutoff set to the pull: the shortest cutoff that makes it, the most-pull cutoff above the game's pull
        private static double TunedSteam(CurveEngine e, Boiler b, float[] table, double rated, double mph, float top, float bestC, double pull, bool sh)
        {
            double c = CutoffFor(e, table, rated, mph, top, bestC, pull);
            double ihp, per;
            return WorkSteam(e, b, pull, c, mph, sh, out ihp, out per);
        }

        // the shortest cutoff (0.15 to the most-pull one) whose pull reaches `pull`; the most-pull cutoff when the pull is beyond it, 0.15 when under the shortest's
        internal static double CutoffFor(CurveEngine e, float[] table, double rated, double mph, float top, float bestC, double pull)
        {
            double pBest = Pull(e, table, rated, bestC, mph, top);
            if (pull >= pBest) return bestC;
            double lo = Burn.ShapeMinCutoff;   // the game's shortest cutoff, 0.15
            if (pull <= Pull(e, table, rated, lo, mph, top)) return lo;
            double hi = bestC;
            for (int i = 0; i < 50; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Pull(e, table, rated, mid, mph, top) >= pull) hi = mid; else lo = mid;
            }
            return hi;
        }

        // the table's two terms at a speed (SuperPower.Table, Logic.cs :2360-2365): the cylinders' best-cutoff pull and the design boiler's, over the rated pull
        internal static void TableTerms(CurveEngine e, double mph, double cutoff, double designSteam, double rated, bool sh, out double cyl, out double boil)
        {
            double ps = Piston.Speed((float)e.StrokeIn, (float)e.DriverIn, (float)mph);
            if (e.ExpressOn && !e.ModernOn)
            {
                // an Express table's terms (ExpressPower.Table): the tested curve and the engine's own boiler at its own steam rate
                cyl = ExpressPower.Cyl(ps);
                boil = ExpressPower.Boil(rated, e.Psi, e.Row.Sh ?? true, cutoff, mph, ExpressPower.CylSteam(designSteam, e.Row.Hs > 0 ? e.Row.Hs : Burn.HsOrEstimate(e.TotalHs, Burn.Te0(e.BoreIn, e.StrokeIn, e.Psi, e.DriverIn))));
                return;
            }
            double w = Burn.PerIhp(e.Psi, sh, cutoff, mph, 1.0) * SuperPower.TypeERate;
            cyl = SuperPower.Cyl(ps, e.Row.Valves == 2);
            boil = mph > 0 && w > 0 && rated > 0 ? Burn.HpLbfMph * Burn.MachineEff * SuperPower.CylShare * designSteam / (w * mph * rated) : double.PositiveInfinity;
        }

        // ---- the text and the CSV ----

        internal const string CsvHeader = "mph,cutoff,game_pull_lb,game_hp,adhesion_lb,atmostpull_boiler_lb,boiler_pull_lb,boiler_cutoff,drivers_pull_lb,booster_pull_lb,avail_pull_lb,rail_hp,ihp,steam_per_ihp,steam_work_lbh,steam_booster_lbh,steam_aux_lbh,steam_drawn_lbh,steam_max_lbh,steam_pct,run_cutoff,limit,ae_cutoff,ae_pull_lb,fuel_gph,vanilla_pull_lb,vanilla_hp";

        private static string N(double v, string f) => double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);

        internal static string CsvLine(CurveRow r) => string.Join(",", new[]
        {
            N(r.Mph, "0.##"), N(r.Cutoff, "0.000"), N(r.GamePull, "0"), N(r.GameHp, "0"), N(r.Adhesion, "0"), N(r.BoilerPull, "0"), N(r.TunedPull, "0"), N(r.TunedCutoff, "0.000"), N(r.Drivers, "0"),
            N(r.BoosterPull, "0"), N(r.Avail, "0"), N(r.RailHp, "0"), N(r.Ihp, "0"), N(r.SteamPerIhp, "0.00"), N(r.SteamWork, "0"), N(r.SteamBooster, "0"), N(r.SteamAux, "0"),
            N(r.SteamDrawn, "0"), N(r.SteamMax, "0"), N(r.SteamMax > 0 ? 100.0 * r.SteamDrawn / r.SteamMax : double.NaN, "0.0"), N(r.RunCutoff, "0.000"), r.Limit, N(r.AeCutoff, "0.00"), N(r.AePull, "0"), N(r.FuelGph, "0.00"), N(r.VanillaPull, "0"), N(r.VanillaHp, "0"),
        });
    }
}
