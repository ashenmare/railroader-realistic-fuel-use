using System;
using System.Collections.Generic;
using System.Globalization;

namespace RealisticFuelUse
{
    // Everything the mod decides, with no game type: the steam model, the fire states, the diesel burn, the rolling
    // average behind "left", the request codes and the row texts. tests/LogicCheck.csproj compiles this file alone.
    //
    // The steam model is the Phase 2 fit (fit/model_honest.py), ported constant for constant.
    // Each constant keeps the fit's tag: [P] a primary source was opened, [F] fitted from sources (the fit script named),
    // [E] an estimate or assumption, [G] the game's own constant (as of game version 0.6.2), [R] reasoned here (no source; why beside it).
    // Units: lb, gallons, hours, psi, mph, sq ft, cu ft, lbf; rates per hour.
    internal static class Burn
    {
        internal const double LbPerGal = 8.33;          // [G] the game's PoundsPerGallonOfWater
        // Compounds: a compound uses less steam for the same indicated work than the simple engine the
        // per-ihp rates below come from. [P] St. Louis 1904 (Dept. of the Interior, Locomotive Tests and Exhibits): NYC 3000, a four-cylinder
        // compound, against PRR 5266, a simple, saturated both, on 30,000 lb steam an hour at 40 mph: 1,204 ihp against 1,032, so 1,032/1,204 =
        // 0.857 of the steam an ihp. The game's own Compound multiplier is 1.3 for two sets against 2.0, so 0.65,
        // a balance choice, not a measurement; charging only the high-pressure set's work would take 36% off the Virginian AE (0.64), the tests
        // say 14%.
        internal const double CompoundSteam = 1032.0 / 1204.0;
        // A SUPERHEATED compound (the game's l42a, l50 and gn-m2l carry isSuperheated on an articulated, Steam.cs IsCompound) is held at the product it had when the superheat saving was 0.85:
        // 0.857 x 0.85 = 0.729 of the saturated simple engine's steam, not 0.857 x 0.75 = 0.643. No superheated compound test is in the source corpus (the 0.857 is one
        // pair of saturated engines, St. Louis 1904, and compounding saves less on a superheated engine, since both cut the same cylinder condensation), so the product that shipped stays until
        // one turns up. To accept 0.643 later, set SuperheatHeld equal to SuperheatFactor (CompoundFor then equals CompoundSteam).
        internal const double SuperheatHeld = 0.85;
        internal static double CompoundFor(bool superheated) => superheated ? CompoundSteam * SuperheatHeld / SuperheatFactor : CompoundSteam;
        internal const double MachineEff = 0.87;        // [G] the game's own; [P] Illinois 958 dbhp/ihp 0.866
        internal const double HpLbfMph = 375.0;         // [G] the game's HorsepowerLbfMph

        // Steam per indicated hp-hour, saturated, at boiler psi P.
        // [P] Goss, High Steam Pressures (1907) Table 2: 29.1 at 120 .. 24.7 at 240 psi, linear 32.65 - 0.0348 P
        // [F] x1.08, which puts the saturated rate on Illinois 958 (a saturated 2-8-0, 58 tests: the shipped function reads 1.000 of its cells, median 1.007) and about 14 to 16 percent over
        // the Altoona plant's saturated cells and Goss's lab ones (fit_boiler_engine.py). A level chosen, not "halfway between" two sources: LogicCheck holds it.
        internal static double WSat(double p) => 1.08 * (32.65 - 0.0348 * p);

        // The superheat saving at the superheat service engines ran, about 200 F. [P] Goss, Locomotive Performance (1910) p. 64 gives 0.85 (Table 2 against the 1907 Table 2, 0.838-0.847 at 160-200 psi)
        // for steam superheated "approximately 150 F", and pp. 82-83 say the saving grows with the superheat ("proportional to the increase in the degree of superheat"); the engines whose shape
        // this mod is fitted on ran 176 to 254 F (Illinois Bulletin 65, K-29), 97 to 210 F (PRR Bulletin 10, H8sb), 190 to 236 F (Lima A-1, Railway Age 1925-09-12). Nine superheated cells over
        // saturated cells of the same plant, speed, cutoff and 200 psi give 0.72 to 0.77, median 0.74 (the data's ratio over the ratio of this function's own two cells, times 0.85); E6s over E6
        // (Railway Mechanical Engineer 1917-04) 0.73 to 0.78; and the figure designers sized boilers with, 20.8 lb a horsepower-hour at about 200 psi and 200 F superheat (Mr. Cole, Railway Age
        // 1928-03-10), is 27.75 x 0.75 = 20.81 at 200 psi. 0.75 is inside all of them. Not lower: the Lima A-1's road test (20.16) is a Type E engine at 240 psi whose rate, with this saving
        // and SuperPower.TypeERate, is 0.715 of a saturated engine's, and a 1917 engine does not beat it. A superheated compound is held at the old product (CompoundFor).
        internal const double SuperheatFactor = 0.75;

        // The cutoff and speed shape, held to the tested range (cutoff 0.15 to 0.56, the speed term below).
        // Saturated: [F] Illinois 958 (a saturated 2-8-0, 58 tests): least steam at 0.40, 2.06 either side (LOO 5.5% vs flat 6.2%).
        // It was checked against every saturated cell the digs hold (156: Illinois 958, Illinois Bulletin 65 Tables 6 to 8, Goss
        // 1907): rms 3.4% with the speed term free per source (the shipped fixed speed term reads 4.6% on the 156, 4.8% on Illinois 958)
        // and a minimum anywhere from 0.30 to 0.40 fits them alike (3.3 to 3.4%), so it stays as it was.
        // Superheated: [F] least steam at 0.30, 6.0 below it, 1.2 above. PRR Bulletin 10's H8sb (39 tests) and
        // Illinois Bulletin 65's K-29 (18 tests), both piston valves, with the levels and the speed terms free per engine: rms
        // 2.7% (3.05% with the shipped fixed speed term), leave-one-out 3.1%, against 3.2% for the saturated shape on the same cells; with Goss's superheated slide-valve
        // 4-4-0 added (92 cells) 3.6%. The place of the minimum is weak (2.7 to 2.9% for 0.28 to 0.40); the short side is what the
        // cells fix (5.5 from the piston-valve engines, 8.1 with Goss). Grade B-.
        // Refined with the cylinder simulator: least steam at 0.33, 6.0 below it, 1.5 above.
        // The simulator's own fit is 0.35 / 6.2 / 1.7 (0.33 / 6.1 / 1.8 with its other leak model) and it sits about 0.05 long of the
        // K-29 tests (0.30 at 57 mph, at or under 0.31 at 43); 0.33 is inside both and 2% of the simulated minimum's own band. The short
        // side (6.0 to 6.2) both agree on. Grade B.
        // The speed term (from the simulator): steam per ihp-hour against speed is the least at speed and rises as 1/v when slow,
        // a fixed loss per hour (walls, leak) spread over less work: k (1/v - 1/30), k 2.2 superheated and 1.3 saturated. Superheated:
        // x1.24 at 7 mph (the H8sb tests' x1.24), x1.15 at 10, x1.04 at 20, x0.98 at 40; the simulator at 2 mph x1.99 (this form 2.03).
        // Saturated: x1.09 at 10 mph (simulated x1.10; B-1 and H6a at 7 mph x1.14 to x1.18 over 27 to 30 mph, this form 1.14), 1.61 at
        // 2 mph (simulated 1.67), and above 30 mph today's 0.00015 (v - 30)^2 as well (the simulated upturn, x1.016 at 40). Grade B-
        // from 7 mph up (tests), C below (the simulator alone: its 5 mph figure reads 5 to 8 points over this form, and it is known
        // to overstate there). Added to the cutoff term the way the old quadratic was added (the product differs by under 2%).
        // The speed is held to 2..41 mph: 41 is the tested range's top; 2 mph is the lowest the simulator ran and where this form
        // agrees with it. Under 2 mph the rate per ihp-hour stays at its 2 mph value; the steam drawn is that rate times the ihp,
        // which falls with the speed, so the draw is finite at a crawl (1/v could not blow it up) and gentle at a stand (none: no
        // work; the cylinder cocks and the leak at a stand are charged elsewhere).
        internal const double ShapeMinCutoff = 0.15, ShapeMaxCutoff = 0.56;   // [P] the cells' range ([G] 0.15 is also the game's shortest cutoff)
        internal const double SatBest = 0.40, SatCoef = 2.06, SuperBest = 0.33, SuperShort = 6.0, SuperLong = 1.5;   // [F]
        internal const double SpeedMinMph = 2.0, SpeedMaxMph = 41.0, SpeedRefMph = 30.0, SpeedSuper = 2.2, SpeedSat = 1.3;   // [F] the simulator (see above)
        internal static double SpeedTerm(double mph, bool superheated)
        {
            double v = double.IsNaN(mph) ? SpeedRefMph : Math.Min(SpeedMaxMph, Math.Max(SpeedMinMph, mph));
            double t = (superheated ? SpeedSuper : SpeedSat) * (1.0 / v - 1.0 / SpeedRefMph);
            if (!superheated && v > SpeedRefMph) t += 0.00015 * (v - SpeedRefMph) * (v - SpeedRefMph);
            return t;
        }
        internal static double Shape(double cutoff, double mph, bool superheated)
        {
            double c = double.IsNaN(cutoff) ? (superheated ? SuperBest : SatBest) : Math.Min(ShapeMaxCutoff, Math.Max(ShapeMinCutoff, cutoff));   // no cutoff: the least-steam one
            double d = c - (superheated ? SuperBest : SatBest);
            double g = !superheated ? SatCoef : (d < 0 ? SuperShort : SuperLong);
            return 1.0 + g * d * d + SpeedTerm(mph, superheated);
        }

        // Two terms the Illinois shape
        // above doesn't carry (only X is charged, Ft is off, see PerIhp), each setting-free, each multiplying the steam per ihp-hour.
        // X(c), the long cutoffs: Shape's cutoff is clamped to the Illinois tests' 0.56, so a longer cutoff cost nothing more. 1 up
        // to 0.56, above it exp(0.81 [(c - 0.33)^2 - 0.23^2]), 0.23 being 0.56 - 0.33 (continuous at 0.56), the cutoff held to
        // the game's longest 0.85. [F] PRR Test Dept Bulletin 10, class H8sb No. 387 (a superheated
        // 2-8-0, the closest real engine to the C-55), 39 wide-open tests: ln steam per ihp-h = a + b ln v + d (ln v)^2 +
        // g (c - 0.33)^2, g 0.81 above 0.33 (two-sided, rms 1.7%, leave-one-out 1.9%; fit/fit_prr_twoside.py). 0.60 1.016, 0.70
        // 1.070, 0.80 1.146, 0.85 1.19: full gear costs about 19% more per hp than the shape's own charge at 0.56. Grade B: one
        // engine, nothing below 7.2 mph, five of the six tests above 0.6 ran 15 to 30 minutes.
        internal const double XKnee = 0.56, XCentre = 0.33, XCoef = 0.81, XMaxCutoff = 0.85;   // [F] the fit's own; [G] 0.85 is the game's longest cutoff
        internal static double X(double cutoff)
        {
            double c = double.IsNaN(cutoff) ? 0.0 : Math.Min(XMaxCutoff, cutoff);
            return c <= XKnee ? 1.0 : Math.Exp(XCoef * ((c - XCentre) * (c - XCentre) - (XKnee - XCentre) * (XKnee - XCentre)));
        }

        // Ft(r), throttling (off: kept as a function, charged by nothing; see PerIhp): the regulator the game gives (0..1) held to 0.25..1, steam per ihp-h x exp(0.6 (1 - r)^2): 0.8 1.024,
        // 0.7 1.055, 0.5 1.162. [F/E] Goss, Locomotive Performance (1907) Ch. XX, Tables LXXI to LXXV (Purdue Schenectady No. 1,
        // a saturated 4-4-0): cutoff and throttle fitted together, t 0.69 (0.56 to 0.79) coupled, 0.65 with the cutoff fixed by the
        // PRR fit above, and Goss's constant-cutoff table allows 0.3 to 1.0; 0.6 sits inside all three and leans low. No
        // superheated throttle data, nothing below r 0.25 (fit/fit_terms.py). Grade C+.
        internal const double FtCoef = 0.6, FtMinRegulator = 0.25;   // [F/E] the fit's t, rounded (see above); the data stop at r 0.25
        internal static double Ft(double regulator)
        {
            double r = double.IsNaN(regulator) ? 1.0 : Math.Min(1.0, Math.Max(FtMinRegulator, regulator));
            return Math.Exp(FtCoef * (1.0 - r) * (1.0 - r));
        }

        // Steam per indicated hp-hour for an engine at boiler psi `p`: saturated steam's rate, superheat, the shape for the cutoff
        // and speed, the long cutoff, and the throttle's cost. One place for the charge and the feed's steamLbPerIhpHour.
        // `throttle` is Rule.Throttle's factor, 1 or more: what a part-open regulator costs per ihp-hour at the engine's own cutoff
        // (charged at every cutoff, as physics; an earlier version charged only what it cost beyond the 1916 rule's own way of making
        // the same pull). Anything under 1, or not a number, counts as 1. Ft (a flat throttle term) stays a function nothing charges.
        internal static double PerIhp(double p, bool superheated, double cutoff, double mph, double throttle) =>
            WSat(p) * (superheated ? SuperheatFactor : 1.0) * Shape(cutoff, mph, superheated) * X(cutoff) * (throttle > 1.0 ? throttle : 1.0);

        internal const double HsPerGrate = 53.2;        // [F] fit_grate.py: median of 18 classes with evaporative HS (36.5-64.3)
        // the game's own grate estimate from the starting pull, for the debug log: 2.3 + 0.000236 te + 1.427e-8 te^2
        internal static double GameGrate(double te) => 2.3 + 0.000236 * te + 1.427E-08 * te * te;

        // The superheater's share of a definition's TOTAL heating surface (the game's total counts the superheater: the D-46's 2,896 is 2,343 + 553). [F] the median share of the 16 classes in the grate fit's own
        // data that carry both figures (fit/grate-fit-data.csv: sh / (evaporating + sh), USRA, Union Pacific, Chesapeake and Ohio, Soo, Pennsylvania D16 and the others, 0.151 to 0.310), 0.191; the
        // D-46's 553 / 2,896 is 0.191 too. The fit was made on evaporating surfaces, so a total that counts a superheater is taken down by it before the estimate. The Pennsylvania's K4s, L1s and M1 sit
        // near 0.25 (1,205 of 4,891, 1,215 of 4,893, 1,630 of 6,332, [P] the dig of 12-10), so this is the typical share and leans low for them.
        internal const double SuperheaterShare = 0.191;

        // Whether a row's engine has the superheater's share taken off the total: superheated (the row's word, a modern or Express engine being superheated unless it says not) and not a stock row,
        // whose estimates stay as they were (five superheated stock rows give no evaporating surface: S-51, C-55, C-46, A-26, C-40)
        internal static bool ShareOn(EngineSpec row) => (row.Sh ?? true) && !row.Stock;
        internal static bool ShareOn(EngineSpec row, bool superheated) => superheated && !row.Stock;
        // The same for an engine whose superheat is worked out elsewhere (`defaultSuperheat`: the data, the definition and its name): a modern or Express engine is superheated unless its data says not, as the design boilers take it
        internal static bool GrateSuper(EngineSpec row, bool defaultSuperheat) => ShareOn(row, (row.Modern == true || row.Express == true) && !row.Sh.HasValue ? true : defaultSuperheat);

        // The total the estimate is made from: the definition's total less the superheater's share when `superheated`
        internal static double EvapOfTotal(double totalHs, bool superheated) => totalHs > 0 && superheated ? totalHs * (1.0 - SuperheaterShare) : totalHs;

        // The grate an engine's boiler is worked with: the data's own figure when it gives one, else the estimate (Grate) from the evaporating surface when the data gives one (the fit behind
        // the estimate was made on evaporating surfaces, HsPerGrate), else from the definition's total less the superheater's share when `superheated` (the caller passes it only for an engine that
        // is superheated and not a stock row: 1.9.8). `from` says which: "data", "evaporative" or "total".
        internal static double GrateFor(double dataGrate, double dataHs, double te0, double totalHs, double sweptCuFt, double p, bool superheated, out string from)
        {
            if (dataGrate > 0) { from = "data"; return dataGrate; }
            from = dataHs > 0 ? "evaporative" : "total";
            return Grate(te0, dataHs > 0 ? dataHs : EvapOfTotal(totalHs, superheated), sweptCuFt, p);
        }

        // [F] fit_grate.py log-linear over 41 real classes: grate = 0.0346 V^0.761 P^1.006 (V total swept cu ft), LOO rms 12.8%
        internal static double GrateCv(double sweptCuFt, double p) => Math.Exp(-3.365) * Math.Pow(sweptCuFt, 0.761) * Math.Pow(p, 1.006);

        // [F] the real-grate estimate: the swept-volume fit blended (geometric mean) with HS / 53.2, the heating surface held
        // to the real HS/TE0 band 0.044-0.096 (0.066 x TE0 when none is authored); LOO rms 11.2% (n 18)
        internal static double Grate(double te0, double hs, double sweptCuFt, double p)
        {
            double g1 = GrateCv(sweptCuFt, p);
            double hsc = hs > 0 ? Math.Min(Math.Max(hs, 0.044 * te0), 0.096 * te0) : 0.066 * te0;
            return Math.Sqrt(g1 * hsc / HsPerGrate);
        }

        // Cylinders. The game gives every engine set two with `engine.numberOfCylinders = 2`, and reads the count in
        // exactly one formula, the starting tractive effort. The Auto Engineer's plant builder and the
        // articulated setup build the same one. Its water draw has the two baked into a
        // constant, and its exhaust plays four beats a turn (ChuffFilter.cs, four phases a cycle). This mod's per-engine count (engines.json
        // "cylinders", a number for every set or a list of one per set) is written to the game's field, so the pull and the Auto Engineer follow it,
        // and Steam.Make reads the live field for its own estimates. 2 is the game's own and writes nothing.
        internal const int CylDefault = 2;
        internal const int CylMax = 6;
        internal static bool CylOk(int n) => n >= 1 && n <= CylMax;
        // The count for engine set `set` (0 the main set) from a per-set list: a list of one covers every set, a short list repeats its last entry,
        // none or an entry out of range is the game's two.
        internal static int CylOf(int[] cyl, int set)
        {
            if (cyl == null || cyl.Length == 0 || set < 0) return CylDefault;
            int n = cyl[set < cyl.Length ? set : cyl.Length - 1];
            return CylOk(n) ? n : CylDefault;
        }
        // Exhaust beats a turn of the driver: two strokes a cylinder (double acting, one exhaust each). The game's chuff plays four a turn of the
        // speed it is given, so the speed it is given is scaled by beats / 4 (Hooks.AfterDriverDiameter divides the driver diameter by it, the one
        // place the game's chuff and its smoke puffs take the diameter from).
        internal const int GameBeatsPerTurn = 4;
        internal static int BeatsPerTurn(int cylinders) => 2 * cylinders;
        internal static double ChuffScale(int cylinders) => BeatsPerTurn(cylinders) / (double)GameBeatsPerTurn;
        // The driver diameter the game's chuff is configured with for an engine of n cylinders: the real diameter over the scale, so the speed the chuff sees (road speed over the
        // circumference) is the scale times faster and its four beats a turn are 2n beats of the real turn. Two cylinders is the real diameter, bit for bit.
        internal static float ChuffDiameter(float diameter, int cylinders) => cylinders == CylDefault ? diameter : (float)(diameter / ChuffScale(cylinders));

        // Starting tractive effort of one engine set from its cylinders: 0.85 D^2 x n x S x P / (2 d). [G] the game's own formula
        internal static double Te0(double pistonIn, double strokeIn, double psi, double driverIn, int cylinders) =>
            driverIn > 0 ? 0.85 * pistonIn * pistonIn * cylinders * strokeIn * psi / (2.0 * driverIn) : 0.0;
        internal static double Te0(double pistonIn, double strokeIn, double psi, double driverIn) => Te0(pistonIn, strokeIn, psi, driverIn, CylDefault);

        // Swept volume of one engine set's n cylinders in cu ft (n x D^2 pi / 4 x S, the same figure the fit used for two), a
        // low-pressure set weighted by its psi over the main boiler's (a compound's LP cylinders take the HP set's exhaust). [F] model_honest.loco_specs
        internal static double SweptCuFt(double pistonIn, double strokeIn, double psi, double mainPsi, int cylinders) =>
            mainPsi > 0 ? cylinders * Math.PI / 4.0 * pistonIn * pistonIn * strokeIn / 1728.0 * psi / mainPsi : 0.0;
        internal static double SweptCuFt(double pistonIn, double strokeIn, double psi, double mainPsi) => SweptCuFt(pistonIn, strokeIn, psi, mainPsi, CylDefault);

        // Weight on the drivers that follows the fuel and water. The game sets it once from the definition, so a tank
        // engine keeps its full-tank grip empty. The definition's figure is taken as the full-tank one (the data cannot say: the K-28T's 120,500 is
        // 72% of its 168,000 empty weight and 64% of the 189,660 full one). Live = definition - (full - now) x share, `share` the part of what is
        // burned off that rode on the drivers (0 to 1). Pounds of coal plus water on board. Floored where the game's own repair is (a figure under
        // 100 lb is replaced) and never above the definition's. Anything not a number, or a share of 0, is the definition's.
        internal const double WodFloorLb = 100.0;
        internal static double Wod(double defLb, double fullLb, double nowLb, double share)
        {
            if (!(defLb > 0) || double.IsNaN(fullLb) || double.IsNaN(nowLb) || double.IsNaN(share) || !(share > 0) || !(fullLb > 0)) return defLb;
            double s = share > 1.0 ? 1.0 : share;
            double burnt = fullLb - nowLb;
            if (burnt < 0) burnt = 0; else if (burnt > fullLb) burnt = fullLb;
            double w = defLb - burnt * s;
            double floor = defLb < WodFloorLb ? defLb : WodFloorLb;
            return w < floor ? floor : w;
        }
        // The share when the data gives none: an engine that carries its own fuel (a tank engine; its coal and water are on its own car) by its
        // axles, the main drivers' over all its wheelsets' (the K-28T, 2-8-2T with 1, 4 and 1 axles: 4/6); one with a tender 0, the tender rides on its
        // own trucks. An estimate, the README says so.
        internal static double DefaultShare(bool carriesOwnFuel, int driverAxles, int totalAxles) =>
            carriesOwnFuel && driverAxles > 0 && totalAxles >= driverAxles ? driverAxles / (double)totalAxles : 0.0;

        // Evaporation, lb water per lb coal as fired, at W lb water per sq ft grate per hour.
        // [F] Illinois 958 Table 25 (58 tests): per lb dry coal 8.43 - 0.00408 W, r2 0.81; [P] as fired / dry 0.92 (Mikado
        // Table 7, mine run 7.06 / 7.68); floor 3.5 [F]
        internal static double Evap(double w) => Math.Max(3.5, 0.92 * (8.43 - 0.00408 * w));

        // [G] the game's soft cap, 120 to 150 lb/sq ft/h. The fit's capped Working() and its oracle rows use it as it is; the
        // boiler's own fire limit is the grate-limit setting (Tuning.GrateCap, its default 150).
        internal const double FiringCap = 150.0;

        // Auxiliaries: all estimates; the README says so. There is no standing or banked coal figure any
        // more; a standing fire burns what covers the boiler's loss and the steam drawn (Balance).
        internal const double BlowerSteamPerHs = 0.05;  // [E] lb steam / sq ft HS / h while standing hot; no source found
        internal const double PumpSteamLbH = 1400.0;    // [E] 9.5 in pump flat out: 36 cu ft / 100 strokes x 60 lb / 100 cu ft
                                                         //     at ~108 strokes/min (ICS); only while it makes air
        internal const double DynamoSteamLbH = 100.0;   // [E] 500 W turbo-generator, guess 50-120
        internal const double LightupCoalPerGrate = 45.0; // [P/E] Goss 1910: firing up = 1/7-1/6 of test coal, 700-900 lb on 17.25 sq ft

        // Restart and open cylinder cocks:
        // [G] the game's cylinder-cock puff grows with the time the cocks were shut, full after 60 s
        //     as InverseLerp(0, 60, time closed): the condensate a restart blows out.
        internal const double CondensateFullSeconds = 60.0;
        internal static double Condensate(double closedSeconds) => double.IsNaN(closedSeconds) ? 1.0 : Clamp01(closedSeconds / CondensateFullSeconds);

        // The extra working steam, as a fraction of the working steam, while the cocks are open: opened by the game's own
        // Auto Engineer on a start (its only opening) costs the restart percent times the condensate;
        // opened by a player while working costs the open-cocks percent (both settings; [P] Goss 1910: restarts cost 10 to 20%
        // over constant running, the default 15 is its middle; [R] open cocks while working: the same figure by default).
        internal static double CockExtra(bool open, bool byAutoEngineer, double condensate, double restartPct, double cocksPct)
        {
            if (!open) return 0;
            double pct = byAutoEngineer ? restartPct * Clamp01(condensate) : cocksPct;
            return Math.Max(0.0, pct) / 100.0;
        }

        // The whistle: [E] about 0.5 to 1.5 lb steam a second by size (40 to 120 lb/h on road
        // runs). Size is the starting tractive effort, [R] 0.5 lb/s at 20,000 lbf and under, 1.5 at 80,000 and over, linear
        // between. Times how far the cord is pulled (the game's horn value, 0..1) and the pressure fraction ([R] flow through a
        // fixed opening follows the pressure).
        internal static double WhistleLbPerSec(double te0) => Math.Min(1.5, Math.Max(0.5, 0.5 + (te0 - 20000.0) / 60000.0));

        // The underblown whistle (audible and flat). The game's whistle takes one input,
        // 0..1: how far the cord is pulled (LocomotiveControlAdapter.Horn to IAudioInputControl.Value; the synth calls it
        // pressure and sets each chime's pitch and loudness and the breath noise from it).
        // The mod gives it the cord times this share of it: 1 at and above WhistleKnee of working pressure ([R] a whistle is
        // voiced for working pressure and holds its note a good way under it), then the square root of the pressure over the
        // knee, down to none with no pressure (no steam, no whistle). The root keeps a low boiler's whistle heard (a
        // straight line from an 80% knee left 26% of working pressure nearly silent in game): 0.913 at half of working
        // pressure, 0.658 at 26%, 0.408 at 10%. No step at the knee, never over 1. A pressure that isn't known (not a number)
        // gives the game's own whistle.
        internal const double WhistleKnee = 0.6;
        internal static double WhistleShare(double pressureFraction) =>
            !(pressureFraction < WhistleKnee) ? 1.0 : (pressureFraction <= 0 ? 0.0 : Math.Sqrt(pressureFraction / WhistleKnee));

        // What the whistle gets of a cord pulled `cord` at that share: the cord's own pull is the other factor, kept.
        internal static float WhistleInput(float cord, double share) => (float)(cord * Math.Min(1.0, Math.Max(0.0, share)));

        // The pitch apart from the loudness: how far the whistle sinks flat, in cents (a hundredth of a semitone, 0 or
        // less). None at and above the knee; under it -WhistleFlatCents x (1 - p / knee) ^ WhistleFlatPower, with the power set
        // so half of working pressure is 100 cents flat at the 0.6 knee ((1/6)^k = 1/3, k = ln 3 / ln 6; a different knee moves
        // that figure): -100 at 50%, about -212 at 26%, -268 at 10%, -300 with no pressure. It falls all the way, with no step
        // at the knee (steeply just under it: the glide below takes the edge off). Not a number: none.
        internal const double WhistleFlatCents = 300.0, WhistleFlatPower = 0.6131471927654584;
        internal static double WhistleCents(double pressureFraction) =>
            !(pressureFraction < WhistleKnee) ? 0.0 : -WhistleFlatCents * Math.Pow(1.0 - Math.Max(0.0, pressureFraction) / WhistleKnee, WhistleFlatPower);

        // The frequency ratio of that many cents: 2 ^ (cents / 1200). -100: 0.9439; -300: 0.8409.
        internal static double WhistleRatio(double cents) => Math.Pow(2.0, cents / 1200.0);

        // The pitch moves to a new figure over a moment, not in one step (the synth takes its ratio once per audio block): a
        // first-order glide with WhistleGlideSec as its time constant, there at once after WhistleGlideSnapSec or more, and
        // exactly there once within a twentieth of a cent. No time passed (or a time that isn't a number): where it was.
        internal const double WhistleGlideSec = 0.15, WhistleGlideSnapSec = 1.0, WhistleGlideDone = 0.05;
        internal static double WhistleGlide(double at, double target, double dt)
        {
            if (!(dt > 0)) return at;
            if (dt >= WhistleGlideSnapSec) return target;
            double v = target + (at - target) * Math.Exp(-dt / WhistleGlideSec);
            return Math.Abs(v - target) < WhistleGlideDone ? target : v;
        }

        // Air leaks (the game's air never leaks). Real leaks in the air graph, modeled on Diesel Compressor RPM by Doc (MIT): once a second the host takes air out of every car's
        // brake line and, for a cut with no air supply, out of every brake cylinder, so the pumps really cycle and the pump steam (Steam.Tick) pays for it. The numbers and formulas are his
        // defaults: the brake pipe loses (base + 0.15 per connected hose end) x lerp(1.85, 0.75, condition) psi a minute, and an unattended cylinder loses rate x lerp(1.60, 0.80,
        // condition). Game-free here; AirLeaks.cs applies it to the game's cars.
        internal static class AirLeak
        {
            internal const double PipeBase = 1.2, BleedBase = 0.3;              // the defaults of the two rates, psi a minute (the bleed's old default is BleedOld)
            internal const double BleedOld = 2.2;                               // the bleed's old default (written into every settings file by versions 1.4.0 to 1.5.1): a saved file with exactly this and no marker moves to BleedBase once
            internal const double PipeMax = 20.0, BleedMax = 30.0;              // the settings' ceilings
            internal const double EndPsiMin = 0.15;                             // each connected hose end adds this, before the condition factor
            internal const double PipeWorst = 1.85, PipeBest = 0.75, BleedWorst = 1.60, BleedBest = 0.80;
            internal const double SupplyPsi = 20.0, ChargingMargin = 0.1, LineFloor = 0.05, CylFloor = 0.01, RateFloor = 0.001;
            internal const double WakeGap = 0.6, LapMargin = 0.15, PumpMargin = 0.25;

            // Mathf.Lerp: t held to 0..1
            internal static double Lerp(double a, double b, double t) => a + (b - a) * Clamp01(t);

            // The brake pipe's loss on a car, psi a minute. Condition is clamped to 0..1; ends is the number of connected hose ends (0, 1 or 2).
            internal static double PipePsiMin(double basePsiMin, int ends, double condition) =>
                !(basePsiMin > RateFloor) ? 0.0 : (basePsiMin + EndPsiMin * ends) * Lerp(PipeWorst, PipeBest, condition);

            // An unattended brake cylinder's loss, psi a minute.
            internal static double BleedPsiMin(double ratePsiMin, double condition) =>
                !(ratePsiMin > RateFloor) ? 0.0 : ratePsiMin * Lerp(BleedWorst, BleedBest, condition);

            // A pressure after `seconds` at `psiMin`, never under 0
            internal static double Drop(double psi, double psiMin, double seconds) => Math.Max(0.0, psi - psiMin / 60.0 * seconds);

            // A locomotive that feeds its cut: not cut out, has fuel, main reservoir over 20 psi
            internal static bool Supplies(bool cutOut, bool hasFuel, double mainPsi) => !cutOut && hasFuel && mainPsi > SupplyPsi;

            // The cylinder bleeds when the cut has no supply, the cylinder holds air, and the brake pipe is not charging the car: no pipe, a pipe under 20 psi, or a pipe not above the
            // auxiliary reservoir by more than 0.1 psi (no auxiliary reservoir: the pipe's own pressure alone decides)
            internal static bool Bleeds(bool supplied, double cylPsi, bool hasLine, double linePsi, bool hasAux, double auxPsi) =>
                !supplied && cylPsi > CylFloor && (!hasLine || linePsi < SupplyPsi || (hasAux && linePsi <= auxPsi + ChargingMargin));

            // A set's cylinders bleed at one sweep in BleedEvery, its own turn by its id, for the seconds since its last turn: the same psi a minute, and the cut is at
            // rest between its turns (a cylinder that drops takes its car out of rest for 3 s) [E: a minute; a car that can no longer hold starts to
            // roll at most that much later than with a bleed every second]
            internal const int BleedEvery = 60;
            internal static bool BleedTurn(uint setId, int every, int turn) => every <= 1 || setId % (uint)every == (uint)turn;

            // The three reasons to wake a sleeping set so its graph sees the lost air (an idle graph stops syncing and the pump would never start):
            // 1. a supplied cut, this car a cut-in locomotive whose main reservoir is above its line and whose line is under its lap by more than 0.15
            internal static bool WakeFeed(bool supplied, bool isLoco, bool cutOut, double mainPsi, double linePsi, double lapPsi) =>
                supplied && isLoco && !cutOut && mainPsi > linePsi && linePsi < lapPsi - LapMargin;
            // 2. an unsupplied cut whose auxiliary reservoir is more than 0.6 psi over the line (a triple valve will apply)
            internal static bool WakeApply(bool supplied, bool hasAux, double auxPsi, double linePsi) => !supplied && hasAux && auxPsi - linePsi > WakeGap;
            // 3. a cut-in locomotive with fuel whose pump is not running but whose main reservoir is within 0.25 psi of its lower limit
            internal static bool WakePump(bool cutOut, bool hasFuel, bool running, double mainPsi, double lowerPsi) =>
                !cutOut && hasFuel && !running && mainPsi <= lowerPsi + PumpMargin;

            // The old airLeakPercent key (written by versions up to 1.3.0) becomes the new switch once, when a saved file has the old key and not the new: 0 meant no leaks (off), anything else the defaults (on).
            internal static bool Migrated(bool hasOld, int oldPercent, bool hasNew, bool newValue) => hasNew ? newValue : (!hasOld || oldPercent != 0);

            // The old default, saved by the mod itself into every settings.json (LoadSettings wrote the whole file; a save in Preferences > Mods writes every row), cannot be told from a
            // player's own 2.2 by its value alone. The marker key (bleedDefaultMoved) does it: a file without it is from 1.5.1 or older, where 2.2 exactly is the untouched default and becomes the new
            // one once; any other value is the player's and stays. A file with the marker is never moved again (a player who then picks 2.2 keeps it).
            internal static double MigrateBleed(bool hasMarker, bool hasKey, double saved) => !hasMarker && hasKey && saved == BleedOld ? BleedBase : saved;

            // Tying down a standing cut (TieDown): a cut with no locomotive is tied when it has stood this long by the game's own stopped clock [E: a minute, long enough that
            // a cut set down for a moment while switching is not tied, far shorter than any bleed]. A car that is moving has no stopped time.
            internal const double TieAfterSeconds = 60.0;
            internal static bool TieDue(float? stoppedSeconds) => stoppedSeconds.HasValue && stoppedSeconds.Value >= TieAfterSeconds;
            // The hand brakes a cut gets: the game's own count for it, never under 1 and never more than it has cars
            internal static int TieCount(int gameCount, int cars) => cars <= 0 ? 0 : Math.Max(1, Math.Min(cars, gameCount));

            // ---- the tie-down's memory and its verdict, game-free ----
            // A LOCOMOTIVE'S AIR MEMORY, kept per locomotive (the locomotive is the same object whatever set or cut it is in): k, it has been able to make air for k looks in a row (up to
            // TieLiveLooks); 0, it can't or was never looked at (a load). "Can make air" is TieDown.CanMakeAir: a steam engine with its fire lit, Hot or Banked, at any pressure; a diesel
            // that is running; never a slug, never an engine that is cut out.
            internal const int TieLiveLooks = 5;   // [E: five seconds of looks; the game's own default is "makes air" until a locomotive's first once-a-second update has run]
            internal static int AirLooks(int was, bool makesAir) =>
                makesAir ? (was > 0 ? Math.Min(was + 1, TieLiveLooks) : 1) : 0;
            // THE RELEASE: the hand brakes this mod set come off only when a locomotive coupled to the cut has been able to make air for TieLiveLooks looks in a row AND its main reservoir is at
            // the brake pipe's feed pressure (the hold rule's own line, Hold.Next: under it the engine cannot charge the train line, so a relit cut on a grade would let go with no air to hold it).
            // A locomotive with no main reservoir to read (another mod's kind) is taken at its looks alone. A pressure that is not a number never releases.
            internal static bool TieReady(int airLooks, bool hasMain, double mainPsi, double feedPsi) => airLooks >= TieLiveLooks && (!hasMain || mainPsi >= feedPsi);

            // THE MARK on a car (one saved Int): bit 0, this mod set this car's hand brake; bits 1 to 15, the size of the cut it was tied in (0: none, the cut has moved since); bits 16
            // to 30, the stamp of the session that wrote the size. A mark of 1.6.0 or 1.6.1 (2 x size + 1) reads as a size with stamp 0: another session's.
            internal const int TieSizeMax = 0x7FFF, TieStampMax = 0x7FFF;
            internal static int TieMark(int size, bool ours, int stamp) =>
                size <= 0 ? (ours ? 1 : 0) : ((stamp & TieStampMax) << 16) | (Math.Min(size, TieSizeMax) << 1) | (ours ? 1 : 0);
            internal static int TieSize(int mark) => mark <= 0 ? 0 : (mark >> 1) & TieSizeMax;
            internal static bool TieOurs(int mark) => mark > 0 && (mark & 1) == 1;
            internal static int TieStamp(int mark) => mark <= 0 ? 0 : (mark >> 16) & TieStampMax;
            // The note "this mod set this hand brake" dies when the hand brake is found released (the player, another mod or the game released it): a hand brake set on that
            // car later is somebody else's and is never released by this mod
            internal static int TieMarkSeen(int mark, bool handbrakeApplied) => TieOurs(mark) && !handbrakeApplied ? mark - 1 : mark;   // ours: bit 0 is set, so less one clears it
            // the next session's stamp: 1 to TieStampMax, never 0 (0 is a mark of 1.6.0 or 1.6.1) and never the one before
            internal static int TieNextStamp(int was, int seed) { int s = (seed & int.MaxValue) % TieStampMax + 1; return s == was ? s % TieStampMax + 1 : s; }

            // THE VERDICT for one cut (a run of COUPLED cars; an integration set also holds cars that merely stand within about 2 m), once a look.
            // air: a locomotive in the cut can make air; ready: one that can passes TieReady. cars: the cut's size. sized: cars whose mark
            // holds a cut size; same: of those, the size is this cut's; fresh: of those, written in this session; ours: cars noted as braked by this mod. moving: a car has no
            // stopped time; stood: every car has stood its minute.
            //  - a locomotive that can make air is coupled: nothing is tied (one that can't counts as no locomotive). With marks on the cut: ready, RELEASE (this mod's hand brakes come off, every mark goes: every look, not on a change of
            //    memory); not ready and moving, FORGET (the sizes go, so no mark outlives a move).
            //  - tied in this session as this very cut: left alone (a hand brake the player released stays off); once it moves, FORGET: standing again it is a cut left standing again.
            //  - cars tied in this session whose sizes are not this cut's (cars have left or joined): standing, TIE at once, the cars that held it may be the ones that left. Moving,
            //    TIE at once only when EVERY car was tied in this session (cars have left a tied cut and the rest rolls); with a car that was not (something coupled on and it
            //    moves), FORGET.
            //  - no sizes of this session (none at all, a load, 1.6.1's marks, the mod was off for a while): the marks decide NOTHING. TIE when every car has stood its minute, else
            //    wait; moving, FORGET the old sizes.
            // A mark never skips a tie unless this session wrote it for this very cut, and never brings one forward unless this session wrote it.
            internal const int TieNone = 0, TieSet = 1, TieForget = 2, TieRelease = 3;
            internal static int TieVerdict(bool air, bool ready, int cars, int sized, int same, int fresh, int ours, bool moving, bool stood)
            {
                if (cars <= 0) return TieNone;
                if (air)
                {
                    if (sized == 0 && ours == 0) return TieNone;
                    if (ready) return TieRelease;
                    return sized > 0 && moving ? TieForget : TieNone;
                }
                if (sized == cars && same == cars && fresh == cars) return moving ? TieForget : TieNone;
                if (fresh > 0) return !moving || fresh == cars ? TieSet : TieForget;
                if (stood && !moving) return TieSet;
                return moving && sized > 0 ? TieForget : TieNone;
            }
            // why a cut is tied, for the debug line: cars tied in this session stand in a cut that is not the one they were tied in
            internal static bool TieChanged(int cars, int sized, int same, int fresh) => fresh > 0 && !(sized == cars && same == cars && fresh == cars);

            // The settings as read: a rate outside 0..max (or not a number) is the default
            internal static double Rate(double v, double def, double max) => double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > max ? def : v;
        }

        // Real air pumps: the game charges a long train as slowly with two air pumps as with one. It gives every engine the same pump: 0.5 psi a
        // second into a main reservoir of 43. The field is never written and no prefab carries it. Here each engine has the pumps it carried.
        //  - THE SCALE [E]: one game volume unit is about 1,000 cu in. The game's freight car is a brake line of 0.6818 and a reservoir of 2.5; a 50 ft K-brake car
        //    is 852 cu in of pipe and a 2,440 cu in auxiliary reservoir [S, ICS text 598, Freight-Car Brake Equipment, 1935]: 1,035 cu in a unit. So the main reservoir is 43,000 cu in,
        //    24.88 cu ft, and 1 psi a second into it is 24.88 x 60 / 14.7 = 101.6 cu ft of free air a minute (CfmPerPsiSecond).
        //  - STEAM PUMPS [S]: flat out on 200 lb steam against a constant 130 lb main reservoir (the game's pump works between 128 and 140): 9-1/2 in. 39, 11 in. 58, 8-1/2 in.
        //    cross-compound 131 cu ft of free air a minute (ICS Westinghouse Air-Brake Handbook, 1913, p. 46). Two pumps give twice one [E]. So 0.38, 0.77, 1.29 and 2.58 psi a second.
        //  - DIESELS [S]: the compressor is on the engine's shaft. Gardner-Denver WXE "rated at 178 CFM at 800 RPM", the six cylinder WXG 356 (EMD manual 2312, Aug 1951, p. 102; SD7: manual
        //    2314), WBO "234 CFM displacement at 835 RPM" (EMD GP9 manual art. 108); idle is 275 RPM (the same manuals, and the game's own notchRpm). 85 percent of displacement is
        //    delivered [E]. At idle: 0.5, 0.65 and 1.02 psi a second; the rate follows the engine's RPM from there (DieselRate), as the EMD "pumping up air" instruction expects (throttle
        //    to the 4th, 5th or 6th notch with the generator field off and the reverse lever in neutral: SD7 manual art. 208, F7 manual 2310 p. 204 "C. Pumping up air", E9 manual 1954 "5.
        //    Pumping up air"; the GP9 manual's art. 208 (p. 209) and the GP7 manual say the same.) A second source for the WXE row: EMD Specification 8018-A
        //    (the GP7, Nov. 30 1949) section 5 gives the Gardner-Denver compressor as 178 cfm at 800 rpm and 60 cfm at 275 rpm, the figures above (178 x 275 / 800 = 61; x 0.85 / 101.6 = 0.51).
        //  - WHICH ENGINE HAS WHAT: only two fits are sourced (the C-55's kind, the F-71's count); the rest is read off the game's own models, whose pump parts animate one piston rod for a
        //    simple pump, two rods 13 to 15 in. apart for a cross-compound, two rods or bodies 20 to 31 in. apart for a pair of simple pumps (the simple bodies measure 13 x 18 x 41 in.,
        //    a 9-1/2 in. pump is 14-1/2 x 18-1/2 x 42-1/2 [S, Ludy, Air Brakes, 1918, Table I]). Each row says which.
        //  - THE STALL [E from S]: a simple pump cannot pump far above its steam. Held at its rated speed a 9-1/2 in. pump needs 100 lb of steam for 85 lb of air and 120 for 105 (ICS
        //    handbook 1918, pp. 56-58): about 15 lb over the air. So a simple pump adds nothing while the boiler is under the main reservoir's pressure plus 15 lb. No such figure was found
        //    for the cross-compound (it pumped 86 cu ft a minute against 120 lb on 150 lb of steam, Lake Shore test 1906), so it has no stall here.
        //  - The boiler-pressure scaling stays on top (rate x pressure fraction): the same 1906 test at three quarters of the steam gave 0.62 to 0.79 of the air.
        // An engine with no row (another mod's) keeps the game's own rate. Game-free; Steam.SetAir and Diesel.SetAir apply it.
        internal static class Pump
        {
            internal const double GameRate = 0.5;                                   // the game's own, psi a second
            internal const double CfmPerPsiSecond = 101.6;
            internal const double Simple95Cfm = 39.0, CrossCfm = 131.0;             // [S] flat out, 200 lb steam, 130 lb air
            internal const double WxeCfm = 178.0, WxeRpm = 800.0, WboCfm = 234.0, WboRpm = 835.0, SixCfm = 356.0, SixRpm = 800.0, IdleRpm = 275.0;   // [S] displacement at full speed
            internal const double DieselDelivered = 0.85;                           // [E]
            internal const double SimpleStallPsi = 15.0;                            // [E from S]
            internal const double MultDefault = 1.0, MultMin = 0.25, MultMax = 4.0; // the setting's range
            internal const double RateStep = 0.01;                                  // a diesel's rate is written in hundredths, so a wandering RPM does not write every second

            internal struct Fit
            {
                internal double Rate;      // psi a second: a steam pump's at full boiler pressure, a diesel's at idle
                internal double StallPsi;  // a steam pump adds nothing while the boiler is under the main reservoir plus this; NaN: no stall
                internal bool Diesel;      // the rate follows the engine's RPM
            }

            private const double One95 = 0.38, Two95 = 0.77, OneCross = 1.29, TwoCross = 2.58, Wxe = 0.5, Wbo = 0.65, Six = 1.02;
            private static Fit Simple(double rate) => new Fit { Rate = rate, StallPsi = SimpleStallPsi };
            private static Fit Cross(double rate) => new Fit { Rate = rate, StallPsi = double.NaN };
            private static Fit Engine(double rate) => new Fit { Rate = rate, StallPsi = double.NaN, Diesel = true };

            // THE TABLE, by the game's definition id. Standing: "model" = read off the game's model (the fit itself is [E]); "source" = a source names it; "size" = by size and era alone.
            internal static readonly Dictionary<string, Fit> Table = new Dictionary<string, Fit>(StringComparer.Ordinal)
            {
                { "rr/ls-060-s23", Simple(One95) },     // S-23 0-6-0: one 9-1/2 in.; model (one rod)
                { "rr/ls-080-s51", Cross(OneCross) },   // S-51 0-8-0 (USRA): one cross-compound; size (no pump part in the model, a 1918 heavy switcher)
                { "rr/ls-2100-d46", Simple(Two95) },    // D-46 2-10-0 (Great Western 90): two 9-1/2 in. as built; model (the as-built option: two rods 31 in. apart; its rebuilt option is one cross-compound, 1.29)
                { "rr/ls-2102-f71", Cross(OneCross) },  // F-71 2-10-2 (Southern Ss): one cross-compound; model (two rods 14 in. apart); source: Southern Ss, Baldwin 1917 (RME 1917-07); a second air pump on Saluda is a later state from a secondary source, not modeled
                { "rr/ls-2442-l27", Cross(OneCross) },  // L-27 2-4-4-2: one cross-compound; model (two rods 13.4 in. apart)
                { "rr/ls-260-g24", Simple(One95) },     // G-24 2-6-0: one 9-1/2 in.; model (one moving part)
                { "rr/ls-260-g25", Simple(Two95) },     // G-25 2-6-0: two 9-1/2 in.; model (two rods 31 in. apart)
                { "rr/ls-262-g16", Simple(One95) },     // G-16 2-6-2: one 9-1/2 in.; model (one rod)
                { "rr/ls-280-c25", Simple(One95) },     // C-25 2-8-0 (Maryland & Pennsylvania): one 9-1/2 in.; size (no pump part in the model, a light engine)
                { "rr/ls-280-c46", Cross(OneCross) },   // C-46 2-8-0 (Southern Ks-1): one cross-compound; model (two rods 13.8 in. apart)
                { "rr/ls-280-c55", Cross(OneCross) },   // C-55 2-8-0 (LS&I SC-1): one cross-compound; model (two rods 14.6 in. apart, nothing mirrored) and source for the kind ("compound air pumps" after 1924, R&LHS Bulletin 98); the count is open
                { "rr/ls-282-k28t", Cross(OneCross) },  // K-28T 2-8-2T (Hammond 17): one cross-compound; model (one body 45 x 49 in., two rods 13 in. apart)
                { "rr/ls-282-k35", Cross(OneCross) },   // K-35 2-8-2: one cross-compound; model (two rods 13.8 in. apart)
                { "rr/ls-284-b65", Cross(TwoCross) },   // B-65 2-8-4 (L&N M-1): two cross-compounds; size (no pump part in the model, a 1940s heavy road engine)
                { "rr/ls-440-a23", Simple(One95) },     // A-23 4-4-0: one 9-1/2 in.; model (one rod)
                { "rr/ls-442-a26", Cross(OneCross) },   // A-26 4-4-2 (Cotton Belt E-1): one cross-compound; model (two rods 14.6 in. apart)
                { "rr/ls-460-t17", Simple(One95) },     // T-17 4-6-0 (Sierra No. 3): one 9-1/2 in.; model (one body, one rod)
                { "rr/ls-460-t21", Simple(One95) },     // T-21 4-6-0 (Illinois Central 382): one 9-1/2 in.; model (one body)
                { "rr/ls-460-t22", Simple(Two95) },     // T-22 4-6-0: two 9-1/2 in.; model, the least sure reading (two rods 20.5 in. apart)
                { "rr/ls-462-p18", Simple(Two95) },     // P-18 4-6-2 (Little River 110): two 9-1/2 in.; model (two bodies 13 x 18 x 41 in.)
                { "rr/ls-462-p43", Cross(TwoCross) },   // P-43 4-6-2 (Erie K-5): two cross-compounds; model (Left Compressor and Right Compressor)
                { "rr/ls-462-p48", Cross(OneCross) },   // P-48 4-6-2 (Southern Ps-4): one cross-compound; source (the Southern's Specification E-103, 1926: one 8-1/2 in. 120 cu ft pump), and the model (two rods 14 in. apart)
                { "rr/ls-480-c40", Cross(OneCross) },   // C-40 4-8-0: one cross-compound; model (two rods 14 in. apart)
                { "rr/ld-f7a", Engine(Wxe) },           // F7A: Gardner-Denver WXE at idle; source for the kind (EMD: 3-cylinder, two stage, air cooled), the model letters from the F3 and GP7 manuals
                { "rr/ld-f7b", Engine(Wxe) },           // F7B: the same; each unit has its own compressor
                { "rr/ld-sw1", Engine(Wxe) },           // SW1: Gardner-Denver WXE at idle; source (EMD manual 2303)
                { "rr/ld-gp9", Engine(Wbo) },           // GP9: WBO at idle; source (EMD GP9 manual art. 108)
                { "rr/ld-sd7", Engine(Six) },           // SD7: the six cylinder at idle; source (EMD manual 2314)
            };

            // An engine's fit: its own row, else its stock engine's: an oil-fired twin's (OilTwin), or the base model the caller names for a Locomotive Gearing variant (variantOf:
            // SmokeClass.BaseOf, null for none). False: no row, the game's own pump.
            internal static bool TryFit(string id, string variantOf, out Fit fit)
            {
                fit = default(Fit);
                if (id == null) return false;
                if (Table.TryGetValue(id, out fit)) return true;
                string b = OilTwin.BaseOf(id) ?? variantOf;
                return b != null && Table.TryGetValue(b, out fit);
            }

            // The setting as read: outside its range (or not a number) is 1
            internal static double Mult(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < MultMin || v > MultMax ? MultDefault : v;

            // A steam pump's rate now, psi a second: the fit's, times the setting, times the boiler's pressure fraction; nothing while a simple pump's steam is under the main
            // reservoir's air plus its stall margin (boilerPsi NaN: not known, no stall).
            internal static double SteamRate(Fit fit, double mult, double pressureFraction, double boilerPsi, double mainPsi)
            {
                if (!double.IsNaN(fit.StallPsi) && !double.IsNaN(boilerPsi) && !double.IsNaN(mainPsi) && boilerPsi < mainPsi + fit.StallPsi) return 0.0;
                return fit.Rate * Mult(mult) * Clamp01(pressureFraction);
            }

            // A diesel's rate now: the idle rate times RPM over idle RPM, never under the idle rate and never over the top notch's share; in hundredths. An idle RPM that is no
            // number (another mod's prime mover) leaves the idle rate flat.
            internal static double DieselRate(Fit fit, double mult, double rpm, double idleRpm, double topRpm)
            {
                double ratio = 1.0;
                if (idleRpm > 0.0 && !double.IsNaN(rpm) && !double.IsInfinity(rpm))
                {
                    double top = topRpm > idleRpm ? topRpm / idleRpm : 1.0;
                    ratio = Math.Max(1.0, Math.Min(top, rpm / idleRpm));
                }
                return Math.Round(fit.Rate * Mult(mult) * ratio / RateStep, MidpointRounding.AwayFromZero) * RateStep;
            }

            // An engine with no row, Real air pumps on: its own rate times the setting (times the pressure fraction for a steam engine)
            internal static double OtherRate(double own, double mult, double pressureFraction) => own * Mult(mult) * Clamp01(pressureFraction);

            // MU main reservoirs joined: diesel units in multiple are piped together by a main reservoir equalizing pipe [E, not
            // looked up], so every unit's compressor feeds the train. The pressure a group of reservoirs settles at: the volume-weighted mean. Steam engines double-heading had no such
            // pipe [E], and are never joined.
            internal const double JoinEps = 0.01;   // reservoirs within this of their mean are left alone (a settled group writes nothing)
            internal static double Joined(double sumPressureVolume, double sumVolume) => sumVolume > 0.0 ? sumPressureVolume / sumVolume : 0.0;
        }

        // Idle up for air. A diesel standing still with its engine running, its compressor working and the train's air short has its throttle opened with the reverse lever
        // in neutral, as the EMD "pumping up air" instruction says (see Pump above): the engine's RPM follows the notch and so does its compressor (DieselRate), and neutral
        // gives no pull. Everything here is game-free: the decision, its figures and what is put back. The game side is src/IdleUp.cs.
        //  - THE NOTCH [S]: the 5th, the middle of "the 4th, 5th or 6th notch as needed" (SD7 manual art. 208, F7 manual 2310 p. 204, E9 manual 1954).
        //  - SHORT [E]: the pipe more than 2 psi under the feed valve's target (Min(LapTrainBrakePressure, brakeFeedValvePressure), the figure the game's own feed valve works to
        //   , whose dead band is 0.1 psi (AirGraphConfigurator.cs SetLocomotiveValves)), or the main reservoir more than 1 psi under the pump's cut-in
        //    (compressorLimitLower, 128: the pump is behind). A charged train that only makes up its leaks never reads short: the pipe stays within 0.1 of its target.
        //    Held until the pipe is within 0.5 psi of the target AND the main reservoir has come up to within 0.5 psi of the pump's cut-out (compressorLimitUpper, 140: the governor's own stop). The pipe
        //    at the lead sits within about 0.1 psi of its target while the main reservoir is above it (the feed valve), so the reservoir is what says the train is still drawing air; letting go at the
        //    cut-in would start and stop it again every few seconds of a long charge.
        //  - THREE SECONDS of the same answer before it starts, so a lever passed through neutral, a unit in multiple that has not yet copied the lead's reverser (once a second) and a
        //    stop that lasts a moment do not start it.
        internal static class IdleUp
        {
            internal const int Notch = 5;                                   // [S] the 5th notch
            internal const double StartPsi = 2.0, HoldPsi = 0.5, MainBelowPsi = 1.0, MainFullPsi = 0.5;
            internal const int ArmTicks = 3;                                // once-a-second looks of the same answer before it starts
            internal const int PumpOffTicks = 5;                            // held, looks in a row with the pump not working before it lets go
            internal const double StillMps = 0.01, MoveMps = 0.1;           // still (the game's own test), and the speed at which a held notch is let go
            internal const double AeLatchSeconds = 90.0;                    // after the Auto Engineer's loop ends (it is switched off): no new start
            internal const double AeStartSeconds = 90.0;                    // a start sequence that has not reached its reverser by now is over (an aborted start); long enough for its brake wait
            internal const double AeGraceSeconds = 2.5;                     // after Stopped to Starting the engine keeps its notch this long without the brake wait showing: the sequence's own first second is a fixed wait
            internal const int None = 0, Start = 1, Keep = 2, Drop = 3;

            // What the game puts on the prime mover for a saved throttle: the adapter's Mathf.RoundToInt(value x 8) (Mathf.RoundToInt rounds halves to
            // even) and the prime mover's clamp 0..8. What is put back when idle up lets go.
            internal static int NotchOf(float savedThrottle)
            {
                double n = Math.Round((double)(savedThrottle * 8f), MidpointRounding.ToEven);
                return n < 0.0 ? 0 : n > 8.0 ? 8 : (int)n;
            }

            // The same for the reverser: Mathf.RoundToInt and the clamp -1..1
            internal static int ReverserOf(float savedReverser)
            {
                double n = Math.Round((double)savedReverser, MidpointRounding.ToEven);
                return n < -1.0 ? -1 : n > 1.0 ? 1 : (int)n;
            }

            // Is the air short: held says which edge. Not held: the pipe more than 2 under its target, or the main reservoir more than 1 under the cut-in. Held: the pipe more than 0.5 under, or the
            // main reservoir not yet within 0.5 of the cut-out. NaN anywhere: not short.
            internal static bool Short(bool held, double pipe, double target, double main, double cutIn, double cutOut)
            {
                bool pipeShort = !double.IsNaN(pipe) && !double.IsNaN(target) && target - pipe > (held ? HoldPsi : StartPsi);
                bool mainShort = !double.IsNaN(main) && (held ? !double.IsNaN(cutOut) && main < cutOut - MainFullPsi : !double.IsNaN(cutIn) && main < cutIn - MainBelowPsi);
                return pipeShort || mainShort;
            }

            // One look, once a second per diesel. allowed: the setting, the mod, the fuel rates, no other mod's compressor, the hooks (all stood up); engine: running with fuel;
            // follower: a unit in multiple that follows a lead (the lead decides); kvIdle: the saved throttle is 0 and the saved reverser is 0 (the player's, the Auto Engineer's or
            // the lead's own); held, arm counts the looks in a row with the pump not working; aeLatched: the Auto Engineer is not to be worked with now (its loop ended lately, or it started a departure and is not waiting for the brakes); compressor: its pump is working. why: the reason, for the debug line, when the verdict is Start or Drop.
            internal static int Step(bool held, ref int arm, bool allowed, bool engine, bool cutOut, bool follower, bool kvIdle, bool aeLatched, double speedMps, bool compressor, bool airShort, out string why)
            {
                why = null;
                if (!allowed) { arm = 0; if (held) { why = "off"; return Drop; } return None; }
                if (held)
                {
                    int off = compressor ? 0 : arm + 1;
                    arm = 0;
                    if (!engine) { why = "engine-off"; return Drop; }
                    if (cutOut || follower) { why = cutOut ? "cut-out" : "follower"; return Drop; }
                    if (!kvIdle) { why = "control"; return Drop; }
                    if (Math.Abs(speedMps) > MoveMps) { why = "moving"; return Drop; }
                    if (aeLatched) { why = "ae-left"; return Drop; }
                    if (!airShort) { why = "charged"; return Drop; }
                    // A pump that is not working makes no air at any notch. The game forgets that it was working when it rebuilds a train's air graph (a car on or off the
                    // set: AirGraphConfigurator.ConfigureLocomotive writes isRunning false), and starts it again only at the cut-in, so a main reservoir caught between the two would
                    // never reach the cut-out and the notch would be held for good. A few looks, so the governor's own cut out near the end is not a reason; a new start needs the pump working.
                    if (off >= PumpOffTicks) { why = "pump-off"; return Drop; }
                    arm = off;
                    return Keep;
                }
                if (!engine || cutOut || follower || !kvIdle || aeLatched || Math.Abs(speedMps) > StillMps || !compressor || !airShort) { arm = 0; return None; }
                if (++arm < ArmTicks) return None;
                arm = 0; why = "air-short";
                return Start;
            }

            // Why a look did NOT start it (the debug line idle-up-skip): the FIRST condition of Step's start rule that fails, in Step's own order, by name; "arming" when every
            // condition holds and the three looks are not yet in; null when it would start (arm already at the last look) or the air does not need it.
            internal static string SkipWhy(bool allowed, bool engineRunning, bool hasFuel, bool cutOut, bool follower, bool kvIdle, bool aeLatched, double speedMps, bool compressor, bool airShort, int arm)
            {
                if (!allowed) return "not-allowed";
                if (!engineRunning) return "engine";
                if (!hasFuel) return "fuel";
                if (cutOut) return "cut-out";
                if (follower) return "follower";
                if (!kvIdle) return "control";
                if (aeLatched) return "ae-latched";
                if (Math.Abs(speedMps) > StillMps) return "moving";
                if (!compressor) return "compressor-off";
                if (!airShort) return "not-short";
                return arm < ArmTicks ? "arming" : null;
            }

            // The pump's rate at the notch for a row and the engine's own RPM table: the rate the game will be told (Pump.DieselRate), for the debug line and the checks
            internal static double RateAt(Pump.Fit fit, double mult, double notchRpm, double idleRpm, double topRpm) => Pump.DieselRate(fit, mult, notchRpm, idleRpm, topRpm);
        }

        internal struct Work
        {
            internal double Steam, Coal, Water;   // lb/h, lb/h, gal/h
            internal bool Capped;                 // the coal is over 150 lb per sq ft of grate (charged anyway unless `cap`)
        }

        // The working draw at rail power `railHp` (the game's own tractive effort x speed / 375), cutoff, speed and the throttle's cost (Rule.Throttle), for an
        // engine at boiler psi `p` (the pressure it has now) and grate `grate`. Steam = ihp x steam rate
        // x shape x X x (1 + extra) (extra: the restart or open cylinder cocks, CockExtra); coal = steam / evaporation.
        // `cap` holds coal to 150 lb per sq ft of grate (then the steam that coal makes, solved by iteration): the fit's
        // model, kept for the Hook Up build. Production charges the uncapped figure (the pull beyond the boiler
        // is not free). [F] model_honest.working
        internal static Work Working(double railHp, double cutoff, double mph, double throttle, double p, bool superheated, double grate, bool cap, double extra)
        {
            var r = new Work();
            if (!(railHp > 0) || !(grate > 0) || !(p > 0)) return r;
            double ihp = railHp / MachineEff;
            double w = PerIhp(p, superheated, cutoff, mph, throttle);
            double steam = ihp * w * (1.0 + Math.Max(0.0, extra));
            double coal = steam / Evap(steam / grate);
            r.Capped = coal / grate > FiringCap;
            if (cap && r.Capped)
            {
                coal = FiringCap * grate;
                double st = steam;
                for (int i = 0; i < 50; i++) st = coal * Evap(st / grate);
                steam = st;
            }
            r.Steam = steam; r.Coal = coal; r.Water = steam / LbPerGal;
            return r;
        }

        // A working draw (Working, uncapped) for a modern boiler (Boiler.RateFactor, Boiler.Gain): the steam at `rate` of the plain rate, the coal that makes it at `gain` times the
        // evaporation curve's steam a lb. Rate and gain 1 give the draw back as it was.
        internal static Work Rescale(Work w, double rate, double gain, double grate)
        {
            if (rate == 1.0 && gain == 1.0) return w;
            if (!(w.Steam > 0) || !(grate > 0)) return w;
            double steam = w.Steam * rate;
            double coal = CoalForMaking(steam / gain, grate);
            return new Work { Steam = steam, Coal = coal, Water = steam / LbPerGal, Capped = coal / grate > FiringCap };
        }

        // A working draw with `lbH` more steam an hour (a booster's, Booster.SteamLbH): its water, and its coal at the evaporation of the whole draw. None added gives the draw back.
        internal static Work AddSteam(Work w, double lbH, double grate)
        {
            if (!(lbH > 0)) return w;
            double steam = w.Steam + lbH;
            double coal = grate > 0 ? w.Coal + lbH / Evap(steam / grate) : w.Coal;
            return new Work { Steam = steam, Coal = coal, Water = w.Water + lbH / LbPerGal, Capped = grate > 0 && coal / grate > FiringCap };
        }

        internal struct Draw
        {
            internal double Coal, Water;    // lb/h, gal/h (a step: lb, gal)
            internal double Steam, Making;  // steam used, steam the fire makes: lb/h (a step: lb)
        }

        // The heating surface the auxiliaries scale with: the authored total, or 0.066 x TE0 when none ([F] the band's middle).
        internal static double HsOrEstimate(double hs, double te0) => hs > 0 ? hs : 0.066 * te0;

        // The evaporation curve both ways: the steam a fire burning `coal` lb an hour makes on `grate` sq ft (solving
        // steam = coal x Evap(steam / grate) in closed form on the curve's straight part, at the 3.5 floor past it), and the
        // coal an hour that makes `making` lb of steam an hour.
        internal const double EvapFloorW = (8.43 - 3.5 / 0.92) / 0.00408;   // where the curve meets its floor, lb water / sq ft / h
        internal static double MakingFor(double coal, double grate)
        {
            if (!(coal > 0) || !(grate > 0)) return 0.0;
            double s = coal * 0.92 * 8.43 / (1.0 + coal * 0.92 * 0.00408 / grate);
            return s / grate > EvapFloorW ? coal * 3.5 : s;
        }
        internal static double CoalForMaking(double making, double grate) =>
            making > 0 && grate > 0 ? making / Evap(making / grate) : 0.0;

        // The seconds the air pump made air in a step: none when it isn't running or can't fill (the game fills only with
        // fuel; its running flag is not fuel-gated); otherwise the real seconds of
        // the step (the game's air runs in real time and steps once a real second), never more than
        // the game step (a pause) and never more than it needs to fill the main reservoir to its cut-out.
        internal static double PumpSeconds(bool running, double realDt, double gameDt, double reservoirPsi, double cutOutPsi, double psiPerSec)
        {
            if (!running || !(realDt > 0) || !(gameDt > 0) || !(psiPerSec > 0)) return 0;
            double s = Math.Min(realDt, gameDt);
            if (!double.IsNaN(reservoirPsi)) s = Math.Min(s, Math.Max(0.0, cutOutPsi - reservoirPsi) / psiPerSec);
            return s;
        }

        // The pump's steam an hour while it runs: flat out times the pressure fraction (it runs slower on lower steam).
        internal static double PumpLbH(double pf) => PumpSteamLbH * Clamp01(pf);

        // The steam an engine's air pump takes over `pumpSec` seconds of running: none when the engine's data says airPump false (fed from charged air tanks); the pump still makes its air.
        internal static bool PumpDraws(bool? airPumpData) => airPumpData != false;
        internal static double PumpLb(bool draws, double pf, double pumpSec) => draws ? PumpLbH(pf) * pumpSec / 3600.0 : 0.0;
        // Whether the dynamo is one this mod runs on steam: the model has one and the data does not say dynamo false (a battery). With none, the engine's lamps are the game's own (LampsDark).
        internal static bool DynamoOn(bool inModel, bool? dynamoData) => inModel && dynamoData != false;

        // Whether the turbo-generator runs: the one rule for its steam (DynamoSeconds) and for the lamps it feeds (LampsDark). The engine has one in its model, its fire is not
        // Banked, and the game shows it running, that is when !IsIdle && HasFuel, where HasFuel is this mod's own: water, and the pressure to start, on every machine.
        internal static bool DynamoRuns(bool hasDynamo, FireMode mode, bool idle, bool hasFuel) => hasDynamo && mode != FireMode.Banked && !idle && hasFuel;

        // The engine's electric lamps (headlights, cab lights) are dark while its dynamo does not run; an engine with no dynamo in its model keeps its lamps as the game has them.
        internal static bool LampsDark(bool hasDynamo, FireMode mode, bool idle, bool hasFuel) => hasDynamo && !DynamoRuns(hasDynamo, mode, idle, hasFuel);

        // The seconds of a step the game shows the dynamo running with !IsIdle && HasFuel, never while
        // Banked. The game's idle flag counts real seconds, so a skip never makes an engine idle: as auto
        // start-stop does, a skip is idle time for an engine standing still, and the dynamo runs at most the game's 10 minutes
        // of it (Clock.IdleBeforeAutoStop).
        internal static double DynamoSeconds(bool hasDynamo, FireMode mode, bool idle, bool hasFuel, bool still, bool skip, double fireDt)
        {
            if (!DynamoRuns(hasDynamo, mode, idle, hasFuel)) return 0;
            double f = Math.Max(0.0, fireDt);
            return skip && still ? Clock.IdleBeforeAutoStop(f) : f;
        }

        // ---- diesel ----
        // [E] idle gal/h fitted by eye through EPA ETV GP40-3 4.4 at 3000 hp, switchers 2.5-3.5 at 1000-1500 hp, a Cummins
        //     genset engine 1.5 at ~700 hp; [P] 0.36 lb per bhp-h at load (EPA 20.8 bhp-h/gal ~0.34, Frey
        //     0.36, ETV notch 8 0.37) at 7.1 lb/gal. The game's own: 0.4 lb/hp-h / 7 lb/gal x available hp.
        //     These are the modern (645 and 710) figures and stay for every engine that is not of the 567 era (and for one that is unknown).
        internal const double DieselLoadGalPerHpH = 0.36 / 7.1;
        // The EMD 567 era:
        //  - [P] 0.39 lb per bhp-h on TOTAL engine hp, the generator's input plus the auxiliaries: EMD's own 1951 paper (Kettering, ASME) gives .382 at rated load for the 567B, the spec sheet .390 at most,
        //    flat from notch 4 to notch 8; at 7.1 lb/gal. The earlier 0.36 is 8 percent low for these engines.
        //  - [P] idle 3.5 gal/h at 1,500 hp (a published operator table for the 1,500 hp EMD, 3.0 for a 1,000 hp 12-567 switcher) [E] and a straight line through those two: 2.0 + 0.001 x hp.
        //  - [P] the auxiliaries (the aux generator, radiator fans, blowers, compressor) are 125 hp at full throttle on the 1,500 hp unit (EMD's booklet, "a typical division of power"), [E] scaling as the
        //    cube of the engine's rpm (the fan law) and as the unit's rating over 1,500; the auxiliaries at idle are already inside the idle figure, so only the rise above idle is added.
        //    The fuel is charged on the engine output: the generator's input (its electrical output over its efficiency) plus that rise.
        //  Against the operator table (93.1, 75.3, 59.6, 45.7, 33.5, 23.4, 14.5, 6.5, 3.5 gal/h from notch 8 to idle for a 1,500 hp EMD) this is within 5 percent at every notch (LogicCheck).
        // [P] the generator's efficiency, 0.93: the 1951 test cell gave 1,125 hp out of the generator for 1,210 into it. The game's MechanicalLoadHp is V x I / 746, the electrical output
        //, so the engine's load is that over 0.93; the figure with no simulation (the notch's hp) already is the engine's, not divided.
        internal const double Diesel567GeneratorEff = 0.93;
        internal static double Diesel567InputHp(double electricalHp) => Math.Max(0.0, electricalHp) / Diesel567GeneratorEff;
        internal const double Diesel567GalPerHpH = 0.39 / 7.1;
        internal const double Diesel567AuxHp = 125.0, Diesel567AuxRatingHp = 1500.0;
        internal static double DieselIdleGph(double maxHp, bool era567 = false) =>
            era567 ? 2.0 + 0.001 * Math.Max(0.0, maxHp) : 1.0 + 0.0011 * Math.Max(0.0, maxHp);
        // the auxiliaries' hp at an rpm that is `rpmRatio` of the engine's full-throttle rpm
        internal static double Diesel567AuxAt(double maxHp, double rpmRatio) =>
            double.IsNaN(rpmRatio) || rpmRatio <= 0.0 ? 0.0 : Diesel567AuxHp * Math.Max(0.0, maxHp) / Diesel567AuxRatingHp * rpmRatio * rpmRatio * rpmRatio;
        // gal/h at a generator load (loadHp) and the engine's rpm ratio now and at idle (rpm / full-throttle rpm); a non-567 engine ignores both ratios, as it always has
        // Tetz's Diesel Traction from 2.8.0-test6 writes MechanicalLoadHp as V x I / (746 x its generator efficiency 0.95) + its auxiliaries (125 hp x (rpm / full rpm)^2 on a 1,500 hp unit): the load
        // already holds the generator's loss and the auxiliaries, so for such an engine (loadHasAux) the fuel is charged on it as it is, less the auxiliaries at idle rpm that the idle figure holds
        // (that square law at the idle ratio, 14.8 hp for the 1,500 hp unit), with no division by 0.93 and no rise of our own (the SD7 at Run 8 read 104.7 gal/h, EMD's is about 92.8).
        internal static double DieselLtAuxAt(double maxHp, double rpmRatio) =>
            double.IsNaN(rpmRatio) || rpmRatio <= 0.0 ? 0.0 : Diesel567AuxHp * Math.Max(0.0, maxHp) / Diesel567AuxRatingHp * rpmRatio * rpmRatio;
        internal static double DieselGph(double maxHp, double loadHp, bool era567 = false, double rpmRatio = double.NaN, double idleRatio = double.NaN, bool loadHasAux = false)
        {
            if (era567 && loadHasAux) return DieselIdleGph(maxHp, true) + Diesel567GalPerHpH * Math.Max(0.0, Math.Max(0.0, loadHp) - DieselLtAuxAt(maxHp, idleRatio));
            if (!era567) return DieselIdleGph(maxHp) + DieselLoadGalPerHpH * Math.Max(0.0, loadHp);
            double rise = Math.Max(0.0, Diesel567AuxAt(maxHp, rpmRatio) - Diesel567AuxAt(maxHp, idleRatio));
            return DieselIdleGph(maxHp, true) + Diesel567GalPerHpH * (Math.Max(0.0, loadHp) + rise);
        }

        // Which engines are of the 567 era: the definition id's model name, one table. The game's own stock units are rr/ld-f7a, rr/ld-f7b, rr/ld-gp9, rr/ld-sd7 and rr/ld-sw1; a pack's follow the same
        // "ld-<model>" habit or a plain model name. A model matches when the id's last part (after "ld-") starts with one of these and no digit follows (so sw1 is a match and sw1500, which has a
        // 645, and sw1000 are not). The 567 powered the F2 to F9 and E7 to E9 (the E9 has two 567s), the FP7 and FP9, the GP7 and GP9, the SD7 and SD9, the BL2, the NW2 to NW5 and SW switchers to the SW1200.
        // [E] the unlisted ones (GP18, GP20 and the 645s after) are unknown, and unknown keeps the modern figures. One line here adds a model.
        internal static readonly string[] Models567 = { "f2", "f3", "f7", "f9", "fp7", "fp9", "e7", "e8", "e9", "gp7", "gp9", "sd7", "sd9", "bl2", "nw2", "nw3", "nw5", "sw1", "sw7", "sw8", "sw9", "sw600", "sw900", "sw1200" };
        internal static bool Is567(string definitionId)
        {
            if (string.IsNullOrEmpty(definitionId)) return false;
            string m = definitionId.ToLowerInvariant();
            int slash = m.LastIndexOf('/');
            if (slash >= 0) m = m.Substring(slash + 1);
            if (m.StartsWith("ld-", StringComparison.Ordinal)) m = m.Substring(3);
            for (int i = 0; i < Models567.Length; i++)
            {
                string p = Models567[i];
                if (m.StartsWith(p, StringComparison.Ordinal) && (m.Length == p.Length || !char.IsDigit(m[p.Length]))) return true;
            }
            return false;
        }

        // The load the fuel is charged for for: the generator's, V x I / 746
        // MechanicalLoadHp, only in gear with the throttle open: in Neutral the simulation returns
        // early and leaves it at its last value, and at notch 0 there is no load. With no simulation (a prime mover
        // not set up) the notch's AvailableHp, as before. Tetz's Diesel Traction leaves the simulation alone.
        internal static double DieselLoadHp(bool hasSim, int reverser, int notch, double mechHp, double availHp)
        {
            if (reverser == 0 || notch <= 0) return 0.0;
            double hp = hasSim ? mechHp : availHp;
            return double.IsNaN(hp) || double.IsInfinity(hp) ? 0.0 : Math.Max(0.0, hp);
        }

        internal static double Clamp01(double x) => x < 0 ? 0 : (x > 1 ? 1 : (double.IsNaN(x) ? 0 : x));
    }

    internal enum FireMode { Hot = 0, Banked = 1, Out = 2 }

    // Saturated steam, baked from IAPWS-IF97 (the iapws package),
    // every 10 F from 50 to 480 F: absolute pressure (psia), the liquid's and the vapor's enthalpy (BTU/lb, IAPWS reference).
    // Between nodes the pressure is interpolated on its logarithm, the enthalpies linearly: against IAPWS-97 itself, 212 to 470 F,
    // the worst errors are 0.08% (0.14 psi) in pressure and 0.003% in enthalpy (measured the same way).
    internal static class SteamTable
    {
        internal const double T0 = 50.0, Step = 10.0, Atm = 14.696;
        internal static readonly double[] Psia = { 0.1781, 0.2564, 0.3633, 0.5074, 0.6990, 0.9504, 1.2766, 1.6949, 2.2258, 2.8929, 3.7231, 4.7472, 5.9998, 7.5196, 9.3497, 11.5376, 14.1357, 17.2008, 20.7949, 24.9849, 29.8425, 35.4450, 41.8742, 49.2175, 57.5672, 67.0206, 77.6802, 89.6535, 103.0528, 117.9953, 134.6032, 153.0031, 173.3266, 195.7096, 220.2927, 247.2209, 276.6435, 308.7145, 343.5918, 381.4382, 422.4203, 466.7096, 514.4820, 565.9179 };
        internal static readonly double[] Hf = { 18.066, 28.079, 38.078, 48.069, 58.054, 68.037, 78.019, 88.002, 97.987, 107.977, 117.973, 127.977, 137.989, 148.013, 158.049, 168.099, 178.165, 188.248, 198.351, 208.474, 218.620, 228.790, 238.987, 249.212, 259.468, 269.757, 280.082, 290.445, 300.849, 311.297, 321.791, 332.336, 342.936, 353.593, 364.312, 375.097, 385.954, 396.888, 407.903, 419.007, 430.205, 441.505, 452.914, 464.441 };
        internal static readonly double[] Hg = { 1083.075, 1087.437, 1091.785, 1096.115, 1100.426, 1104.716, 1108.981, 1113.220, 1117.428, 1121.603, 1125.740, 1129.836, 1133.886, 1137.886, 1141.831, 1145.716, 1149.535, 1153.282, 1156.952, 1160.538, 1164.035, 1167.436, 1170.735, 1173.926, 1177.002, 1179.958, 1182.787, 1185.483, 1188.040, 1190.452, 1192.711, 1194.811, 1196.744, 1198.503, 1200.079, 1201.463, 1202.646, 1203.618, 1204.368, 1204.885, 1205.157, 1205.170, 1204.911, 1204.365 };
        internal static double TMax => T0 + Step * (Psia.Length - 1);

        private static double Clamp(double t) => double.IsNaN(t) ? T0 : Math.Max(T0, Math.Min(TMax, t));
        private static int Idx(double t) => Math.Min(Psia.Length - 2, (int)Math.Floor((Clamp(t) - T0) / Step));

        internal static double PsiaAt(double t)
        {
            t = Clamp(t);
            int i = Idx(t);
            double f = (t - (T0 + Step * i)) / Step;
            return Math.Exp(Math.Log(Psia[i]) + f * (Math.Log(Psia[i + 1]) - Math.Log(Psia[i])));
        }

        // Gauge pressure; 0 at or below boiling at sea level (212 F).
        internal static double PsigAt(double t) => Math.Max(0.0, PsiaAt(t) - Atm);
        // Weather: the liquid's enthalpy below the table's first node, to LowT (water in a tender or a boiler on a cold night; no table below 50 F was needed while the air was 70).
        // The first interval's slope carries on down (10.013 BTU/lb a 10 F step against 1.0 a degree), which is within 0.05 BTU/lb of IAPWS at 33 F (hf 1.01). Nothing from T0 up changes.
        internal const double LowT = 30.0;
        internal static double HfAt(double t) { if (t < T0) return Hf[0] + (Math.Max(LowT, t) - T0) / Step * (Hf[1] - Hf[0]); t = Clamp(t); int i = Idx(t); return Hf[i] + (t - (T0 + Step * i)) / Step * (Hf[i + 1] - Hf[i]); }
        internal static double HgAt(double t) { t = Clamp(t); int i = Idx(t); return Hg[i] + (t - (T0 + Step * i)) / Step * (Hg[i + 1] - Hg[i]); }

        // The saturation temperature at a gauge pressure (the inverse of PsiaAt on the same interpolation).
        internal static double TsatPsig(double psig)
        {
            double pa = Math.Max(Psia[0], Math.Min(Psia[Psia.Length - 1], (double.IsNaN(psig) ? 0.0 : psig) + Atm));
            int lo = 0, hi = Psia.Length - 1;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (Psia[m] <= pa) lo = m; else hi = m; }
            double f = (Math.Log(pa) - Math.Log(Psia[lo])) / (Math.Log(Psia[lo + 1]) - Math.Log(Psia[lo]));
            return T0 + Step * (lo + f);
        }
    }

    // OIL FIRING. The model stays in pounds of coal as fired, the fit's own coal: everything the fire burns is worked as coal
    // (the evaporation curve, the grate, the smoke), and the tender is charged in the oil's own units at one boundary, gallons per lb of coal.
    // The factor is a heat balance: gallons = coal lb x CoalBtuPerLb / (BTU per gallon x efficiency).
    //  [F] CoalBtuPerLb 13,000: the coal the fit and the heat balance already use ("coal x 13,000 BTU/lb x an efficiency").
    //  [P] DieselBtuPerGal 138,000: the usual figure for No. 2 diesel / fuel oil (EIA / DOE, about 137,000 to 139,000 BTU a US gallon).
    //  [P] BunkerCBtuPerGal 150,000: No. 6 / Bunker C, about 18,500 BTU a pound at about 8 lb a gallon (60 lb a cu ft, the game's own SCOLD load density) = 148,000 to 150,000.
    //  [E] Efficiency 1.0: no bonus. Oil fires burn more completely than hand-fired coal (no firing-door air, no clinker, no cinders), so a real
    //      oil engine needs a little less heat per unit of steam; no locomotive test of that was found (the searches turned up only forum figures),
    //      so the factor stays at equal heat, the conservative side for the player. A per-engine "fuelEfficiency" in engines.json moves it.
    // Worked: 13,000 / 138,000 = 0.0942 gal of diesel per lb of coal; Bunker C 13,000 / 150,000 = 0.0867.
    internal static class Oil
    {
        internal const double CoalBtuPerLb = 13000.0;
        internal const double DieselBtuPerGal = 138000.0;
        internal const double BunkerCBtuPerGal = 150000.0;
        internal const double Efficiency = 1.0;
        internal const double EffMin = 0.5, EffMax = 2.0;   // the range an engines.json "fuelEfficiency" may take
        // the loads an oil engine may burn: the game's diesel, and SCOLD's Bunker C ids (SCOLD's three oils, density 60 and 65 lb a cu ft)
        internal static double BtuPerGal(string id)
        {
            if (id == "rr/diesel-fuel") return DieselBtuPerGal;
            if (id == "scold/bunker-c" || id == "scold/bunker-c-oil" || id == "scold/fuel-oil") return BunkerCBtuPerGal;
            return double.NaN;
        }
        internal static bool Known(string id) => !double.IsNaN(BtuPerGal(id));
        // gallons of the oil per lb of coal as fired, at the engine's efficiency ratio (1.0: equal heat)
        internal static double GalPerLbCoal(string id, double eff) => Known(id) && eff > 0 ? CoalBtuPerLb / (BtuPerGal(id) * eff) : double.NaN;
        // lb of coal as fired that one gallon stands for (0: not an oil)
        internal static double CePerGal(string id, double eff) { double g = GalPerLbCoal(id, eff); return g > 0 ? 1.0 / g : 0.0; }
        // The burner's limit, as a share of the grate-limit setting [E]: no source for a burner tip's limit, so an oil engine may fire as hard as its coal twin
        // and no harder; the grate-limit setting moves both.
        internal const double BurnerCapShare = 1.0;
        // Quick response [E]: no bed to build, so the fire answers a pressure drop and a banked fire answers the work in minutes, not the coal fire's 2 and 12.5
        internal const double RecoverHours = 0.5 / 60.0, LiveHours = 2.0 / 60.0;
    }

    // The game's price of a locomotive (Model/EquipmentPricing.cs, 0.6.3) and the one term this mod replaces. The game prices a steam engine as its capability (the tons it pulls on a 2 percent
    // grade at the road and yard speeds, to the 1.2 power) times a thirst multiplier, plus its on-board supplies (a tank engine's water and coal), and a tender as its water and coal capacity. The thirst
    // multiplier is (the engine's gallons of water a mile over what its pull would expect, 4.029 x tons ^ 0.673) ^ -0.3, held to 0.85 to 1.15 (EquipmentPricing.ThirstMultiplier). The game's gallons a mile
    // are a guess from the cylinders and the driver (GallonsPerMile); this mod puts its own in their place: the water the steam model burns pulling the engine's rated load at the road speeds (PerMile).
    // Everything else is the game's, worked here in the same float arithmetic (Pow as (float)Math.Pow, Mathf.RoundToInt as (int)Math.Round) so the dollars agree with the game's to the dollar.
    // The arithmetic here and in src/Pricing.cs is the game's own, proven against the game's TryExplain on every stock definition with the game's own thirst put back.
    internal static class PriceTerms
    {
        internal const float ThirstMin = 0.85f, ThirstMax = 1.15f, ExpectedCoef = 4.029f, ExpectedExp = 0.673f, ThirstExp = -0.3f;
        internal const float WaterCoefPerK = 200f, WaterExp = 1.3f, CoalCoefPerTon = 100f;
        internal static readonly float[] RoadMph = { 25f, 35f };   // EquipmentPricing.RoadSpeeds
        internal static float Pow(float a, float b) => (float)Math.Pow(a, b);
        internal static int Round(float value, int step) => (int)Math.Round(value / (float)step) * step;
        // the game's multiplier from gallons a mile and the mean net tons at the road speeds (1 with no pull or no gallons)
        internal static float Thirst(float gallonsPerMile, float meanTons)
        {
            if (!(meanTons > 0f) || !(gallonsPerMile > 0f)) return 1f;
            float expected = ExpectedCoef * Pow(meanTons, ExpectedExp);
            return Math.Max(ThirstMin, Math.Min(ThirstMax, Pow(gallonsPerMile / expected, ThirstExp)));
        }
        // the breakdown's "water" term: the thirst's change to the capability, in whole hundreds (the game's CapabilityBreakdown)
        internal static int ThirstTerm(float capability, float thirst) => Round(capability * thirst, 100) - Round(capability, 100);
        // a car's water and coal capacity price before rounding (EquipmentPricing.Capacity): water in gallons, coal in lb
        internal static float Capacity(float waterGal, float coalLb) => WaterCoefPerK * Pow(waterGal / 1000f, WaterExp) + CoalCoefPerTon * coalLb / 2000f;
        // the lb of coal as fired an oil fuel slot stands for, by heat: the coal-equivalent (Oil.CePerGal at efficiency 1); 0 for a load that is not a known oil
        internal static float OilCoalLb(string loadId, float gallons) => (float)(Math.Max(0f, gallons) * Oil.CePerGal(loadId, 1.0));
        // Steam: the water (gal) and coal as fired (lb) a mile at one road speed pulling `teLb` of tractive effort, the steam model's way (Burn.Working: the least-steam cutoff for the work,
        // regulator open, at the working pressure, the engine's own grate, superheat and compound kind). The same pull at both speeds' power: hp = te x mph / 375.
        // A modern boiler's steam rate and evaporation (Boiler.RateFactor, Boiler.Gain) scale the draw (Burn.Rescale); 1 and 1 for every other engine.
        internal static void PerMile(double teLb, double mph, double pw, bool superheated, double grate, bool compound, out double gal, out double coal, double rate = 1.0, double gain = 1.0)
        {
            gal = coal = 0.0;
            if (!(teLb > 0) || !(mph > 0)) return;
            double hp = teLb * mph / Burn.HpLbfMph * (compound ? Burn.CompoundFor(superheated) : 1.0);
            Burn.Work w = Burn.Rescale(Burn.Working(hp, double.NaN, mph, 1.0, pw, superheated, grate, false, 0.0), rate, gain, grate);
            gal = w.Water / mph; coal = w.Coal / mph;
        }
        // A diesel's gallons a mile at a stated reference: every horsepower the engine has, at the road's slower speed (25 mph), no more than the engine's load at that moment would give.
        internal const double DieselRefMph = 25.0;
        internal static double DieselGalPerMile(double maxHp, bool era567) =>
            maxHp > 0 ? Burn.DieselGph(maxHp, maxHp, era567, era567 ? 1.0 : double.NaN, double.NaN, false) / DieselRefMph : 0.0;
    }

    // The shop's superheater job (src/Superheat.cs). The fee is a percent of the engine's price with a floor, both settings; game-balance numbers (the one period cost
    // found was not per engine). Same rounding as the oil conversion's labor: half a dollar up, whole dollars.
    internal static class Superheater
    {
        internal const int DefaultPercent = 8, MinPercent = 0, MaxPercent = 100;
        internal const int DefaultMinimum = 2000, MinMinimum = 0, MaxMinimum = 20000;
        internal const string Entry = "Add superheater";
        internal static int Fee(int price, int percent, int minimum) =>
            Math.Max(Math.Max(MinMinimum, Math.Min(MaxMinimum, minimum)), (int)(((long)Math.Max(0, price) * Math.Max(MinPercent, Math.Min(MaxPercent, percent)) + 50) / 100));
        internal static string Memo(string car) => "Superheater: " + car;
        internal static string Question(string car, int fee) => "Add a superheater to " + car + " for " + OilTwin.Money(fee) + "? It can't be taken off.";
    }

    // Oil conversion, the game-free half. The twins are made by the Oil Conversion pack's Scripts/Data.rl (its own repo, generated there by tools/oiltwins/gen.py): every stock steam car
    // "rr/<name>" has an oil-fired twin "ashenmare/<name>-oil". The id is the whole link between the two, so both directions are this rule.
    internal static class OilTwin
    {
        internal const string BasePrefix = "rr/", TwinPrefix = "ashenmare/", TwinSuffix = "-oil";
        // the twin's id of a stock id, or null for an id that is not a stock "rr/" one (or is already a twin)
        internal static string TwinOf(string id)
        {
            if (id == null || !id.StartsWith(BasePrefix, StringComparison.Ordinal) || id.Length == BasePrefix.Length) return null;
            return TwinPrefix + id.Substring(BasePrefix.Length) + TwinSuffix;
        }
        // the stock id of a twin, or null for an id that is not a twin's
        internal static string BaseOf(string id)
        {
            if (id == null || !id.StartsWith(TwinPrefix, StringComparison.Ordinal) || !id.EndsWith(TwinSuffix, StringComparison.Ordinal)) return null;
            int n = id.Length - TwinPrefix.Length - TwinSuffix.Length;
            return n > 0 ? BasePrefix + id.Substring(TwinPrefix.Length, n) : null;
        }
        // The shop's labor for a conversion, either way: a percent of the engine's price in whole dollars (halves up), never under the minimum.
        // Pattern of Passenger Classes' refit labor (src/Logic.cs RefitLabor there); the twins carry their base's price, so there is no difference to pay.
        // The default is a game-balance number: the one period figure found is about $800 to fit an average locomotive for oil (Scientific American, 30 Sept 1911),
        // against the game's engine prices of $9,700 to $29,000 and up.
        internal const int DefaultLaborPercent = 5, MinLaborPercent = 0, MaxLaborPercent = 100;
        internal const int DefaultLaborMinimum = 800, MinLaborMinimum = 0, MaxLaborMinimum = 5000;
        // the settings are read as the shop is asked (Settings.convertLaborPercent, convertLaborMinimum), clamped to their ranges here
        internal static int Labor(int price, int percent, int minimum) =>
            Math.Max(Math.Max(MinLaborMinimum, Math.Min(MaxLaborMinimum, minimum)), (int)(((long)Math.Max(0, price) * Math.Max(MinLaborPercent, Math.Min(MaxLaborPercent, percent)) + 50) / 100));
        internal static string Money(int amount) => "$" + amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        internal static string Entry(bool toOil) => toOil ? "Convert to oil" : "Convert to coal";
        internal static string Memo(string car, bool toOil) => "Conversion: " + car + (toOil ? " to oil" : " to coal");
        internal static string Question(string car, bool toOil, int fee) =>
            "Convert " + car + " to " + (toOil ? "oil" : "coal") + " for " + Money(fee) + "? The " + (toOil ? "coal" : "oil") + " is lost.";

        // THE FUEL A CONVERSION LEAVES (a converted engine would otherwise arrive with an empty tank). The shop leaves enough in the new bunker to
        // relight that engine from cold and run it light a few miles. Worked on the OIL twin's boiler, in lb of coal as fired (the model's own unit), then turned into
        // the new fuel at the boundary:
        //  - the relight: Balance.Quote on a cold Out boiler (store at the air's temperature, full water, no bed), the figure the Fire tab's Relight row gives an Out
        //    oil engine (the heat the store takes at the evaporation of the fire's hardest firing, plus the loss and the blower over the ramp, at the Raising steam
        //    setting's pace). A cold C-55 comes to about 250 gal at the default 120 minutes.
        //  - the run: CarryMiles at CarryMph [E] with the engine and its tender alone: the game's own Davis resistance for them (TrainPlantModel.DavisResistanceLbs,
        //    1.3 T + 29 n + 0.045 V T + 0.063 V^2 n lb, T tons, n cars) as rail power, the coal Burn.Working charges for it (the engine's least-steam cutoff, regulator
        //    open) plus the fire's standing burn at Hot for the same time. The tender's water is left out of T.
        // Coal to oil: those gallons, rounded UP to the next CarryGalStep, never over the tank. Oil to coal: the same coal as fired, rounded UP to the next
        // CarryLbStep, never over the bunker (a gallon is 0.0942 lb of coal's heat, so a coal engine is not given less heat than the oil engine had).
        internal const double CarryMiles = 3.0, CarryMph = 20.0, CarryGalStep = 50.0, CarryLbStep = 100.0;

        // The game's Davis resistance of a consist, lb
        internal static double DavisLb(double tons, int cars, double mph) => 1.3 * tons + 29.0 * cars + 0.045 * mph * tons + 0.063 * mph * mph * cars;

        // The coal as fired (lb) for the relight and the light run on boiler b; relight and run are the two parts. `tons` is the engine and its tender, `cars` how many cars that is.
        internal static double CarryCoal(Boiler b, int outMin, int bankMin, double tons, int cars, bool superheated, out double relight, out double run)
        {
            relight = run = 0.0;
            if (b == null || !(b.Grate > 0)) return 0.0;
            var cold = new BoilerState { Mode = FireMode.Out, T = Boiler.Tair, Water = b.Mw, M = 0.0 };
            Balance.Quote(b, cold, outMin, bankMin, out relight, out double _);
            double hours = CarryMiles / CarryMph;
            double railHp = DavisLb(Math.Max(0.0, tons), Math.Max(1, cars), CarryMph) * CarryMph / 375.0;
            Burn.Work w = Burn.Working(railHp, double.NaN, CarryMph, 1.0, b.Pw, superheated, b.Grate, false, 0.0);
            // the fire's standing burn at Hot: one zero-length step of the balance with nothing drawn (House.Standing does the same for the Engine House)
            var hot = new BoilerState { Mode = FireMode.Hot, T = b.Target(FireMode.Hot), Water = b.Mw, M = double.NaN };
            double standing = Balance.Step(b, ref hot, new BalanceIn { Generating = true }, 0.0).CoalRate;
            run = (w.Coal + standing) * hours;
            return relight + run;
        }

        // `value` rounded up to the next multiple of `step`, never over `cap`; a value that is not above 0 gives 0. A hair under a multiple (the float's own error) is that multiple.
        internal static double RoundUpTo(double value, double step, double cap)
        {
            if (double.IsNaN(value) || !(value > 0) || !(step > 0) || !(cap > 0)) return 0.0;
            double up = Math.Ceiling(value / step - 1e-9) * step;
            return Math.Min(up, cap);
        }

        internal static float CarryGal(double coalLb, double galPerLbCoal, double tankGal) => (float)RoundUpTo(coalLb * galPerLbCoal, CarryGalStep, tankGal);
        internal static float CarryLb(double coalLb, double bunkerLb) => (float)RoundUpTo(coalLb, CarryLbStep, bunkerLb);
    }

    // The judgment numbers as settings: each in whole units, kept as the
    // fractions the model uses by one division (pct / 100.0), so the defaults are the constants they replaced bit for bit.
    // Immutable; Cfg builds one per settings snapshot, Steam retunes each boiler to it.
    internal sealed class Tuning
    {
        // [E] the setting ranges: wide, only where the model itself breaks (a grate that burns nothing, a bank at or over working
        // pressure, a heat loss under the boiler's own).
        internal const int GrateCapMin = 20, GrateCapMax = 500, GrateCapDefault = 150;      // lb coal / sq ft grate / h
        internal const int BankMin = 5, BankMax = 95, BankDefault = 45;                      // % of working pressure
        internal const int HotLossMin = 100, HotLossMax = 500, HotLossDefault = 100;         // % of the boiler's heat loss
        internal const int LitMin = 10, LitMax = 100, LitDefault = 70;                       // % of the cold coal per BTU
        internal const int StartMin = 0, StartMax = 200, StartDefault = 25;                  // lb a ton
        internal const int CoolMin = 25, CoolMax = 400, CoolDefault = 100;                   // % of the boiler's heat loss
        // The crew: how far the fireman borrows from the water glass on a hard pull (InjectorNames), and how
        // many cars take starting resistance at once behind the engines (Move, the slack-aware start)
        internal const int InjOff = 0, InjCautious = 1, InjBold = 2, InjectorDefault = InjCautious;
        internal static readonly string[] InjectorNames = { "Off", "Cautious", "Bold" };
        internal static readonly string[] InjectorKeys = { "off", "cautious", "bold" };   // the same in lower case, made once: the feed names it on every read
        internal const int SlackMin = 0, SlackMax = 200, SlackDefault = 10;                  // cars
        // The injectors' size, hundredths of the most steam the fire makes (a real injector was sized 1.2 to 1.5 times the
        // boiler's evaporation); the slider runs 1.3 to 1.5, the old constant 1.3 is the default
        internal const int InjSizeMin = 130, InjSizeMax = 150, InjSizeDefault = 130;

        internal readonly double GrateCap;       // lb coal / sq ft grate / h the fire can burn
        internal readonly double BankFraction;   // the pressure share a banked fire holds
        internal readonly double HotLoss;        // x the boiler's loss a hot fire burns for (the extra goes up the stack)
        internal readonly double LitFactor;      // coal per BTU of a lit (banked) fire's relight, x the cold rate
        internal readonly double StartLbPerTon;  // what a ton of train takes to start
        internal readonly double CoolMult;       // x the boiler's heat loss (standing, banked, cooling)
        internal readonly int Injector;          // InjOff, InjCautious or InjBold
        internal readonly int SlackCars;         // cars behind each engine group that take starting resistance
        internal readonly double InjectorShare;  // the most the injectors deliver, x the most steam the fire makes (the Injector size setting)

        internal Tuning(int grateCap, int bankPct, int hotLossPct, int litPct, int startLb, int coolPct, int injector = InjectorDefault, int slackCars = SlackDefault, int injectorSize = InjSizeDefault)
        {
            InjectorShare = Math.Max(InjSizeMin, Math.Min(InjSizeMax, injectorSize)) / 100.0;
            Injector = injector < InjOff || injector > InjBold ? InjectorDefault : injector;
            SlackCars = Math.Max(SlackMin, Math.Min(SlackMax, slackCars));
            GrateCap = Math.Max(GrateCapMin, Math.Min(GrateCapMax, grateCap)) / 1.0;
            BankFraction = Math.Max(BankMin, Math.Min(BankMax, bankPct)) / 100.0;
            HotLoss = Math.Max(HotLossMin, Math.Min(HotLossMax, hotLossPct)) / 100.0;
            LitFactor = Math.Max(LitMin, Math.Min(LitMax, litPct)) / 100.0;
            StartLbPerTon = Math.Max(StartMin, Math.Min(StartMax, startLb)) / 1.0;
            CoolMult = Math.Max(CoolMin, Math.Min(CoolMax, coolPct)) / 100.0;
        }

        internal static readonly Tuning Default = new Tuning(GrateCapDefault, BankDefault, HotLossDefault, LitDefault, StartDefault, CoolDefault);

        // The Injector trick setting's name to its code (unknown: the default).
        internal static int InjectorOf(string name)
        {
            for (int i = 0; i < InjectorNames.Length; i++)
                if (string.Equals(InjectorNames[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return InjectorDefault;
        }
    }

    // One engine's boiler, as numbers (game-free; Steam.Make fills it from the game's definition, the shipped table or the
    // player's override, EngineData). The heat balance: heat in from the fire, heat out as steam drawn and
    // as loss to the air, the store of water and steel between them; temperature from the store's heat, pressure from
    // temperature (SteamTable).
    // The air a boiler is worked in (weather): On false is the reference 70 F and no rain, the model as it was. F the outside air, FeedF the tender water's temperature (a day's mean of the
    // air, Heat.FeedWaterF), Rain whether it is raining (10 percent more loss, Boiler.Wet).
    internal struct Air
    {
        internal bool On, Rain;
        internal double F, FeedF;
    }

    internal sealed class Boiler
    {
        // THE REFERENCE AIR (weather). Tair is 70 F: the zero of Heat(), the air the heat-loss coefficient and the cold light-up's coal per BTU were fitted at (UaPerHs, Ecold, CCold,
        // Lref, Qcap, NatBurn), and the air a boiler with no weather uses everywhere, bit for bit as before. [E] The game has no air temperature (its weather's temperatureWeatherMod is a
        // visual blend), so the mod's weather is the passenger heat's own table (Heat.OutsideF); Wx carries it. The weather moves only what the air really changes:
        // the loss to the air (LossAt: standing, banked hold, a cooling store, the fireless tank), the temperature an Out store settles at (SettleF), the water the injector feeds (FeedH)
        // and where a cold relight starts (BoilerState.PaceDT). The reference does not move with the weather, so the energy ledger closes at every temperature.
        internal const double Tair = 70.0;              // [E] F (see above): the dig's 70 F
        internal const double TFloor = 33.0;            // [E] F: no freezing model, a store or a tender's water never goes below this (weather)
        internal const double SteelCp = 0.12;           // [P] BTU/lb F, carbon steel
        internal static readonly double Hfeed = SteamTable.HfAt(Tair);   // the injector's feed water, at the air's temperature
        // Estimates per sq ft of heating surface:
        internal const double WaterPerHs = 9.0;          // [E] lb: the C-25 class geometry ~9; Goss 1907 Table 3 8.17 [S]
        internal const double SteelPerHs = 15.0;         // [E] lb: C-25 class geometry 13-15 lb/sq ft, range 12-18
        // [S] Goss 1907 Table XLIX, lagged boiler standing: 0.17-0.22 lb steam per sq ft HS an hour at about 200 psig; 0.20
        // taken. As a heat-loss coefficient: 0.20 x hfg(200 psig) / (Tsat(200 psig) - 70 F) = 0.527 BTU/h F per sq ft.
        internal const double LossSteamPerHs = 0.20, LossRefPsig = 200.0;
        internal static double UaPerHs() { double t = SteamTable.TsatPsig(LossRefPsig); return LossSteamPerHs * (SteamTable.HgAt(t) - SteamTable.HfAt(t)) / (t - Tair); }
        internal const double LiveHours = 12.5 / 60.0;  // [E] a worked banked fire livens to Hot over 10 to 15 min
        internal const double RecoverHours = 2.0 / 60.0; // [R] a hot fire makes up a pressure deficit at 1/(2 min), up to its cap
        // The fireman (on the flat after a pull the pressure is down 20 psi but the fire only generates a small
        // extra %): a hot fire with a deficit builds up to its spare capacity (the grate limit less what holding pressure takes)
        // over RampHours [E] (a firebed is thickened and brightened in a few scoops; already at the cap after a hard pull) and
        // makes the deficit up at that rate. The 2-minute tail above stays the floor, so a fire that has just seen a deficit
        // behaves as 0.2.x did until the ramp passes it. A deficit counts once it is over BoostOnF of temperature [R] (about
        // half a psi at working pressure), so the float noise of a steady fire never starts the ramp.
        internal const double RampHours = 30.0 / 3600.0, BoostOnF = 0.25;
        // The injector trick: the water glass's reserve, the water a fireman may let the glass drop by on a
        // hard pull, [E] 8.5% of the boiler's water: a C-55-sized boiler has about 200 sq ft of water surface, so 3 to 4 in of
        // glass is 2,600 to 3,400 lb at 54 lb/cu ft, and 8.5% of its 40,185 lb estimate is 3,416.
        // Below the reserve is the safety floor: the crown sheet's cover, never borrowed in any setting. Cautious borrows half the
        // reserve and feeds at least half the draw; Bold the whole reserve with the feed shut. The injectors can deliver
        // Tuning.InjectorShare [E] of the most steam the fire makes (an injector is sized over the boiler's evaporation, 1.2 to 1.5; the Injector
        // size setting, 1.3 to 1.5, default 1.3).
        internal const double ReserveShare = 0.085;
        // The injector cut is sized to the shortfall, so a pull hovering at the limit borrows and repays a few lb in
        // turn, so the Glass flag (the saved "gb", the Glass row, the Fire tab's shape, a whole-state write each time it flips) turns on at
        // GlassOnLb [R] borrowed and off only when the glass is back (under GlassOffLb), so a few lb either way never flaps it
        internal const double GlassOnLb = 50.0, GlassOffLb = 0.5;
        // Fire weight: a light engine with its fire out must not draft its coal bank away.
        // The coal on the grate, m (lb a sq ft of grate, 47 lb a cu ft [S] so 3.92 lb an inch), follows
        // a thickness the fireman carries: FwIdle 3 in [E] (a thin fire, Goss 1907) at no burn to FwHard 11 in [P/E] (10 to 12 in leaving a
        // terminal, Swingle's Cyclopedia; 6 to 10 in by the work, Ludy) at FwHardBurn [P] 150 lb a sq ft an hour (Ludy's hard burning),
        // over FwBuildHours [E] 10 min (a fire is built up before a grade, Ludy). A banked fire's heap is held at FwBank [E] (a guess: no
        // figure exists; the dig marks it). No coal is charged for any of it: the coal numbers stay "coal for steam made".
        // Out: the bed burns at the rate the DRAFT allows (Boiler.BedRate), a constant rate to FwDead [E] 1 in, where a bed too thin to
        // hold itself is dead. Under working draft that is the PRR Altoona plant's bank "burned out in less than seven minutes" [P]
        // (20 lb at 150) and a full fire's 15 minutes (43 lb at 150); standing, with nothing drawing the fire, it smoulders at the bank's
        // own burn (NatFloor [R] under it): hours, at the heat that holds a banked fire.
        internal const double CoalLbPerCuFt = 47.0, FwPerInch = CoalLbPerCuFt / 12.0;
        internal const double FwIdle = 12.0, FwHard = 43.0, FwHardBurn = 150.0, FwBank = 20.0, FwBuildHours = 10.0 / 60.0;
        internal const double FwDead = FwPerInch;          // 1 in, 3.92 lb a sq ft
        // A lit fire's bed within this many lb a sq ft (1/8 in) of what its burn calls for is built: the "N% left" of a later Out starts again from it
        internal const double BedSettled = 0.5;
        // The last of an Out bed burns down on a taper, not a cliff. Under BedTaper [E] lb a sq ft of coal above FwDead the burn rate
        // (and with it the heat) falls in step with what is left (a thin bed draws less), down to BedFloor [E] of the full rate, which it keeps to
        // the end, so the bed is dead in finite time and the heat drops by a tenth at the end, not by all of it.
        internal const double BedTaper = 1.5, BedFloor = 0.1;
        // The coal (lb a sq ft) an Out bed of weight m burns in h hours when the draft would burn `rate` lb a sq ft an hour from a full bed: rate while
        // more than BedTaper is left above FwDead, then rate x (left / BedTaper) (an exact exponential), then rate x BedFloor until it is gone. Exact for
        // the whole of h at one rate, so a step in minutes burns what the same time in seconds does.
        internal static double BedBurn(double m, double rate, double h)
        {
            double x = m - FwDead;
            if (!(x > 0) || !(rate > 0) || !(h > 0)) return 0.0;
            double x0 = x, rem = h, xf = BedFloor * BedTaper;
            if (x > BedTaper)
            {
                double t1 = (x - BedTaper) / rate;
                if (t1 >= rem) return rate * rem;
                x = BedTaper; rem -= t1;
            }
            if (x > xf)
            {
                double t2 = BedTaper / rate * Math.Log(x / xf);
                if (t2 >= rem) return x0 - x * Math.Exp(-rate * rem / BedTaper);
                x = xf; rem -= t2;
            }
            return Math.Min(x0, x0 - x + rate * BedFloor * rem);
        }
        // the share of the draft's rate a bed of weight m burns at this instant (the taper's own factor)
        internal static double BedFactor(double m) => Math.Min(1.0, Math.Max(BedFloor, (m - FwDead) / BedTaper));
        internal const double FwOldOut = 8.0 * FwPerInch;  // the old saves' bed (8 in), 31.3 lb a sq ft
        internal const double NatFloor = 0.25;             // [R] lb a sq ft an hour: a bed never burns slower than this, whatever the bank's heat is set to
        // the thickness a fire burning `burn` lb a sq ft an hour carries
        internal static double FwFor(double burn) => FwIdle + (FwHard - FwIdle) * Burn.Clamp01(burn / FwHardBurn);
        // An injector starts on 25 to 35 psi steam ([P] Ohio injector "down to 25 pounds"; another make "30 to 35 lbs", Cyclopedia of
        // Locomotive Engineering): 30 psig [E]. Below it, no feed.
        internal const double InjectorMinPsig = 30.0;
        internal static bool GlassFlag(bool was, double borrowedLb) => was ? borrowedLb >= GlassOffLb : borrowedLb >= GlassOnLb;
        // The banked draw: above its level a banked boiler pays the auxiliaries from the store; at the level
        // the bed covers them. BankBandF [R] blends the two over one degree, so the bank settles on its level without chatter.
        internal const double BankBandF = 1.0;
        // the lit relight's 0.7 [E] (a warm fire is not a cold start), the bank's 45%, the grate's 150 and the
        // starting 25 lb a ton are Tuning's defaults

        internal double Hs, Grate, Pw;     // sq ft, sq ft, psig (working)
        // What an oil boiler changes (a coal boiler returns the constants it always had, bit for bit)
        internal double CapRate { get { double c = IsOil ? Tune.GrateCap * Oil.BurnerCapShare : Tune.GrateCap; return Mod ? c * SuperPower.CapMult : Own ? c * OwnMult : c; } }   // lb of coal (as fired) a sq ft of grate, or a burner's share of it, may burn an hour (a modern fire 249/150 of it)
        // A modern engine's boiler (SuperPower), in force while its row marks it and the switch is on (Modernize): the fire's limit, the steam a lb of coal makes, the most steam and the steam an
        // indicated hp-hour take the tested 1940 boiler's figures. Off: every figure is the plain boiler's, bit for bit.
        internal bool Mod, Fwh;
        // An Express engine's own boiler (ExpressPower, 1.9.4), in force while its row gives a steam figure and the rule is on (Expressify): a feedwater heater's gain on the plain evaporation curve (when
        // the row marks one), the fire's limit raised only as far as that figure needs (OwnMult), the most steam the row's figure. Its steam an indicated hp-hour stays the plain rate. Never with Mod.
        internal bool Own;
        internal double OwnMult = 1.0;           // the fire's limit over the setting's while Own (ExpressPower.FireMult)
        internal double SteamOwn = double.NaN;   // the engine's own sourced most steam at the default grate limit (NaN: none)
        internal double Gain => Mod ? SuperPower.Gain(Fwh) : Own && Fwh ? SuperPower.FwhGain : 1.0;   // steam a lb of coal makes, over the evaporation curve's
        internal double RateFactor => Mod ? SuperPower.TypeERate : 1.0;             // steam an indicated hp-hour, over Burn.PerIhp's
        internal bool Rich => Mod || Own;                                           // the draw's steam rate and evaporation are scaled (Burn.Rescale)
        internal void Modernize(bool on, bool fwh, double own)
        {
            Mod = on; Fwh = fwh; SteamOwn = own;
            Derive();
        }
        internal void Expressify(bool on, bool fwh, double own)
        {
            Own = on && own > 0; Fwh = fwh;   // coal or oil: the oil twin has the same pull table, so it needs the same boiler (as Modernize)
            SteamOwn = own;
            Derive();
        }
        internal double RecoverH => IsOil ? Oil.RecoverHours : RecoverHours;
        internal double LiveH => IsOil ? Oil.LiveHours : LiveHours;
        // the coal on the grate a fire burning `burn` lb a sq ft an hour carries: none for a burner
        internal double BedFor(double burn) => IsOil ? 0.0 : FwFor(burn);
        internal double BankBed => IsOil ? 0.0 : FwBank;
        internal double Mw, Ms, UA;        // lb water, lb steel, BTU/h F (UA: the loss as the settings scale it)
        internal double UaBase;            // BTU/h F before the cooling setting (the estimate, or the engine's own figure)
        internal Tuning Tune = Tuning.Default;
        // Weather: the air this boiler is worked in (none: the reference 70 F and no rain, bit for bit the model before weather). The host sets it each step (Outdoor.Apply); a client
        // from the host's published air (World); a test sets it by hand. Balance.Step moves Wx.F by the clock across a long step when BalanceIn.AirAt is given.
        internal Air Wx;
        internal double OutF => Wx.On ? Wx.F : Tair;                                 // the air the loss goes to
        internal double SettleF => Wx.On ? Math.Max(TFloor, Wx.F) : Tair;            // where an Out store settles: the air, never under TFloor
        internal double Wet => Wx.On && Wx.Rain ? 1.0 + RealisticFuelUse.Heat.RainBump : 1.0;         // rain: 10 percent more loss, the factor passenger heat uses (Heat.RainBump, [E])
        internal double FeedH => Wx.On ? SteamTable.HfAt(Math.Max(TFloor, Wx.FeedF)) : Hfeed;   // the injector's feed water: the tender's, not the air's
        internal double UaWet => UA * Wet;
        // the air as a number a cache can compare: whole degrees and rain, int.MinValue with no weather
        internal int AirKey => Wx.On ? (int)Math.Round(Wx.F) * 2 + (Wx.Rain ? 1 : 0) : int.MinValue;
        internal double LossAt(double t) => UA * Wet * (t - OutF);                   // BTU an hour from a store at t (the old UA x (t - 70) when there is no weather)
        internal double QbankNow => Wx.On ? LossAt(Tbank) : Qbank;                  // what a banked fire holds at the bank's level, in this air (Qbank, the field, with no weather)
        // false: no injector (a fireless store: water leaves as steam). Nothing in the shipped mod sets it: the fireless hook
        // (plan "Fireless") is a later release. The store's math is kept and run by LogicCheck on the 4094's tank (the oracle).
        internal bool Feed = true;
        internal double Ts, Lref, Qcap, Tbank, Qbank, Ecold, CCold;
        internal double NatBurn;    // lb coal a sq ft of grate an hour the bed burns standing (a banked fire's own)
        internal double SteamMax;   // lb of steam an hour the fire makes at the grate limit (shown on the Fire tab, in the feed, /rfu)
        internal double BoostOn;    // the store's heat for BoostOnF at working temperature (a recovery's ramp starts over it)
        internal string Source = "estimate";
        internal bool IsOil;        // an oil-fired boiler (Oil): no bed on the grate, a burner's cap, a quick fire, a light-up that costs the heat the store takes

        // hs and grate as the mod estimates them; water (lb), steel (lb) and the loss coefficient (BTU/h F) NaN for the per
        // sq ft estimate (a loss of 0 is allowed: a perfectly lagged store).
        internal static Boiler Make(double hs, double grate, double pw, double water, double steel, double ua, Tuning tune = null, bool oil = false)
        {
            var b = new Boiler { Hs = Math.Max(0.0, hs), Grate = Math.Max(0.0, grate), Pw = Math.Max(1.0, pw), Tune = tune ?? Tuning.Default, IsOil = oil };
            b.Mw = water > 0 ? water : WaterPerHs * b.Hs;
            b.Ms = steel >= 0 ? steel : SteelPerHs * b.Hs;
            b.UaBase = ua >= 0 ? ua : UaPerHs() * b.Hs;
            b.Derive();
            return b;
        }

        // The settings changed: the constants that follow are worked again (the store's state is a temperature, which they
        // don't touch).
        internal void Retune(Tuning tune)
        {
            Tune = tune ?? Tuning.Default;
            Derive();
        }

        // The constants that follow: working temperature, the heat a lb of steam takes from feed water at working pressure
        // (Lref: the evaporation curve counts lb of water at that), the fire's cap (150 lb coal per sq ft grate, its making
        // solved through the evaporation curve), the banked level and bed, the cold store's heat and the cold relight's coal
        // per BTU.
        internal void Derive()
        {
            Ts = SteamTable.TsatPsig(Pw);
            Lref = SteamTable.HgAt(Ts) - Hfeed;
            UA = UaBase * Tune.CoolMult;
            OwnMult = Own && Grate > 0 ? ExpressPower.FireMult(SteamOwn, Gain, Grate) : 1.0;
            double st = Grate > 0 ? Burn.MakingFor(CapRate * Grate, Grate) : 0.0;
            if (Mod) st = SteamOwn > 0 ? SteamOwn * Tune.GrateCap / Tuning.GrateCapDefault : (Hs > 0 ? Math.Min(Gain * st, SuperPower.PerHs * Hs) : Gain * st);
            else if (Own) st = SteamOwn * Tune.GrateCap / Tuning.GrateCapDefault;
            SteamMax = st;
            Qcap = st * Lref;
            // [E] a banked fire holds about 45% of working pressure. No source gives a banked burn (the dig),
            // and under one heat balance the banked level is set by the banked fire, not found by it: 0.010 to 0.018 lb coal per
            // sq ft HS moves a C-25 from 6% to 98%. So the bank's bed is sized to hold that level (the setting, 45%): the loss at
            // that temperature.
            Tbank = SteamTable.TsatPsig(Tune.BankFraction * Pw);
            Qbank = UA * (Tbank - Tair);
            Ecold = Heat(Ts, Mw) - Heat(Tair, Mw);
            BoostOn = BoostOnF * (Heat(Ts + 0.5, Mw) - Heat(Ts - 0.5, Mw));
            // [P/E] the cold light-up: 45 lb coal per sq ft grate brings the cold store to working temperature (Goss 1910, firing
            // up 1/7 to 1/6 of the test coal; cold start stays 1,240 lb on a C-25)
            // oil: no bed to lay and no firing-door waste, so the light-up costs the heat the store takes, at the evaporation the fire gives at its heaviest firing
            CCold = Ecold > 0 ? (IsOil ? (SteamMax > 0 && Lref > 0 ? 1.0 / (Lref * Burn.Evap(SteamMax / Grate)) : 0.0) : Burn.LightupCoalPerGrate * Grate / Ecold) : 0.0;
            NatBurn = Grate > 0 ? Math.Max(NatFloor, CoalFor(Qbank) / Grate) : 0.0;
        }

        // The store's heat (BTU, the steam table's reference) at temperature t with `water` lb of water.
        internal double Heat(double t, double water) => water * SteamTable.HfAt(t) + Ms * SteelCp * (t - Tair);

        // The store's heat above a cold store at this air (what the feed and /rfu call storeHeat; the 70 F store with no weather, as before)
        internal double StoreHeat(double t, double water) => Math.Max(0.0, Heat(t, water) - Heat(SettleF, water));

        // The temperature whose heat is e (exact on the table's linear pieces), clamped to the table.
        internal double TempOf(double e, double water)
        {
            int n = SteamTable.Hf.Length;
            if (e <= NodeHeat(0, water))
            {
                // Weather: under the table's first node the heat is still linear in t (HfAt's first-interval slope), so the temperature is found on that line, never under LowT
                double slope = water * (SteamTable.Hf[1] - SteamTable.Hf[0]) / SteamTable.Step + Ms * SteelCp;
                return slope > 0 ? Math.Max(SteamTable.LowT, SteamTable.T0 - (NodeHeat(0, water) - e) / slope) : SteamTable.T0;
            }
            if (e >= NodeHeat(n - 1, water)) return SteamTable.TMax;
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (NodeHeat(m, water) <= e) lo = m; else hi = m; }
            double a = NodeHeat(lo, water), b = NodeHeat(lo + 1, water);
            return SteamTable.T0 + SteamTable.Step * (lo + (e - a) / (b - a));
        }

        private double NodeHeat(int i, double water) => water * SteamTable.Hf[i] + Ms * SteelCp * (SteamTable.T0 + SteamTable.Step * i - Tair);

        // Coal an hour for heat Q an hour from an established fire: Q as lb of water at Lref, over the evaporation at that rate.
        internal double CoalFor(double q) => q > 0 && Grate > 0 && Lref > 0 ? Burn.CoalForMaking(q / Lref / Gain, Grate) : 0.0;

        internal double Target(FireMode m) => m == FireMode.Hot ? Ts : (m == FireMode.Banked ? Tbank : SettleF);

        // The injector trick: the glass's reserve (lb; none for a store with no feed), what this setting may borrow of
        // it, and the most of the draw the feed may be cut by.
        internal double Reserve => Feed ? ReserveShare * Mw : 0.0;

        // What the Out bed burns, lb a sq ft of grate an hour. Standing (nothing drawing the fire) it smoulders at NatBurn, the
        // coal a banked fire burns to hold its level (Qbank; the bank is the same bed with the dampers shut); `steam` lb an hour sent up the
        // stack (the engine's work, or a blower) draws it harder, by the coal that makes that steam, never past the grate limit.
        internal double BedRate(double steam) => Grate > 0 ? Math.Min(CapRate, NatBurn + Burn.CoalForMaking(Math.Max(0.0, steam) / Gain, Grate) / Grate) : 0.0;
        // the heat (BTU an hour into the water) a bed burning `rate` lb a sq ft an hour gives (the evaporation curve, as the fire's own)
        internal double BedHeat(double rate) => Grate > 0 && Lref > 0 ? Gain * Lref * Burn.MakingFor(Math.Max(0.0, rate) * Grate, Grate) : 0.0;
        internal double BorrowCap => Tune.Injector == Tuning.InjBold ? Reserve : (Tune.Injector == Tuning.InjCautious ? 0.5 * Reserve : 0.0);
        internal double CutMax => Tune.Injector == Tuning.InjBold ? 1.0 : (Tune.Injector == Tuning.InjCautious ? 0.5 : 0.0);

        // The heat an hour a relight puts into the store: the Out to Hot pace brings a cold store to working temperature in
        // its minutes, the Banked to Hot pace a banked one in its (the settings, fixed at the change as 0.1.x fixed its rise
        // rate; time to hot unchanged).
        internal double Pace(int pace, double minutes)
        {
            double h = Math.Max(1.0, double.IsNaN(minutes) ? 1.0 : minutes) / 60.0;
            if (pace == 1) return Ecold / h;
            if (pace == 2) return (Heat(Ts, Mw) - Heat(Tbank, Mw)) / h;
            return 0.0;
        }

        // The fire grows as the boiler warms (the time is the time, the rate follows the boiler's state, not the clock). The relight's net heat rate is
        // r(x) = r0 x g(x), x the store's progress by heat from where the relight starts (the air's temperature for the Out to Hot pace, the banked level for the Banked to Hot) to
        // working temperature, g(x) = G0 + (G1 - G0) x. WHY this shape: the fire's draft comes from the steam the stack gets (the blower, then the engine's own exhaust), which follows the
        // pressure, and the store's heat is a monotone stand-in for the pressure; a cold boiler has natural draft only, so it burns gently (G0 = 0.3 of the mean)
        // and the blower can draw a much hotter fire near working pressure (G1 = 1.7). A straight line in the heat, because the time through it then has a closed form (below), so the
        // Fire tab's quote and the step agree exactly and a skip equals the same time in seconds. r0 is solved so the whole climb from cold takes exactly the setting's minutes
        // (the integral of dE / r over the heat to raise equals them): r0 = (E / h) x ln(G1 / G0) / (G1 - G0); the total heat, so the total relight coal, is unchanged. The grate's cap
        // (Qcap) still limits the fire, in the step as before.
        internal const double PaceG0 = 0.3, PaceG1 = 1.7;
        private static readonly double PaceLn = Math.Log(PaceG1 / PaceG0);
        // the heat the relight must put in from its start (eTot), the heat at its start, and r0, for a pace (1 or 2) and its minutes; false for no relight
        // Weather: for the Out to Hot pace the climb starts at the air's temperature when the relight was lit (dT: that temperature less 70 F, kept in BoilerState.PaceDT), so the setting's
        // minutes are exact from the actual cold store in any weather; the Banked to Hot pace starts at the bank's level whatever the air does. dT 0 is the old 70 F.
        private bool PaceBasis(int pace, double minutes, double water, double dT, out double eStart, out double eTot, out double r0)
        {
            eStart = eTot = r0 = 0.0;
            if (pace != 1 && pace != 2) return false;
            double h = Math.Max(1.0, double.IsNaN(minutes) ? 1.0 : minutes) / 60.0;
            eStart = Heat(pace == 1 ? Tair + dT : Tbank, water);
            eTot = Heat(Ts, water) - eStart;
            if (!(eTot > 0)) return false;
            r0 = eTot / h * PaceLn / (PaceG1 - PaceG0);
            return true;
        }
        private static double PaceX(double e, double eStart, double eTot) => Math.Min(1.0, Math.Max(0.0, (e - eStart) / eTot));

        // the relight's net heat rate (BTU an hour, over the loss and the steam drawn) with the store at temperature t holding `water` lb
        internal double PaceAt(int pace, double minutes, double t, double water, double dT = 0.0)
        {
            if (!PaceBasis(pace, minutes, water, dT, out double e0, out double tot, out double r0)) return 0.0;
            return r0 * (PaceG0 + (PaceG1 - PaceG0) * PaceX(Heat(t, water), e0, tot));
        }

        // the heat (BTU) the fire alone puts in over `hours` from temperature t: exact for the rate above (R = r0 g(x) grows as R(t) = R(0) e^(k t), k = r0 (G1 - G0) / E), never past working temperature
        internal double PaceHeat(int pace, double minutes, double t, double water, double hours, double dT = 0.0)
        {
            if (!PaceBasis(pace, minutes, water, dT, out double e0, out double tot, out double r0)) return 0.0;
            double x0 = PaceX(Heat(t, water), e0, tot), b = PaceG1 - PaceG0;
            if (!(hours > 0)) return 0.0;
            double k = r0 * b / tot;
            double x1 = Math.Min(1.0, (PaceG0 / b + x0) * Math.Exp(k * hours) - PaceG0 / b);
            return tot * (x1 - x0);
        }

        // game hours for the relight to take the store from temperature t to `goal` (at most working temperature), with `extra` BTU an hour of a hose's heat going in as well,
        // constant: with R(x) = r0 g(x) + extra, the time is E / (r0 (G1 - G0)) x ln(R(goal) / R(now)); NaN for no relight
        internal double PaceHours(int pace, double minutes, double t, double water, double goal, double extra = 0.0, double dT = 0.0)
        {
            if (!PaceBasis(pace, minutes, water, dT, out double e0, out double tot, out double r0)) return double.NaN;
            double x0 = PaceX(Heat(t, water), e0, tot), x1 = PaceX(Heat(Math.Min(goal, Ts), water), e0, tot);
            if (x1 <= x0) return 0.0;
            double b = PaceG1 - PaceG0, ex = Math.Max(0.0, extra);
            return tot / (r0 * b) * Math.Log((r0 * (PaceG0 + b * x1) + ex) / (r0 * (PaceG0 + b * x0) + ex));
        }
    }

    // One engine's boiler state: the fire's mode, the store's temperature (F), a relight under way (Pace 1 the Out to Hot pace,
    // 2 the Banked to Hot pace, 0 none; PaceMin its setting's minutes at the change), whether that relight's fire was lit already (a banked fire: 0.7 of the cold coal per
    // BTU), how far a worked banked fire has livened (0..1, memory only), and the water in the store (lb; changes only with
    // no feed).
    internal struct BoilerState
    {
        internal FireMode Mode;
        internal double T;
        internal int Pace;
        internal double PaceMin;
        // Weather: the air's temperature less 70 F when an Out to Hot relight was lit (0 with no weather: the old 70 F start), kept so the climb's minutes stay exact as the air moves
        internal double PaceDT;
        internal bool Lit;
        internal double Live;
        internal double Water;
        internal double Boost;   // how far a hot fire has built up toward its spare capacity for a recovery (0..1, memory only)
        // The coal on the grate, lb a sq ft (NaN: not known yet, worked out at the next step from the fire's burn; a fire that has
        // just been lit builds up from 0). Out with M above 0 is a bed burning down; Out at 0 is dead. Start: M when this Out began (the
        // "N% left" is against it; 0 for a fire that is not a burning bed). Saved ("fw", "fw0").
        internal double M;
        internal double Start;

        // Water the fireman has let the glass drop by (lb; 0 for a store with no feed)
        internal double Borrowed(Boiler b) => b.Feed ? Math.Max(0.0, b.Mw - Water) : 0.0;

        // No saved state: the vanilla engine, hot at full pressure.
        internal static BoilerState Vanilla(Boiler b) => new BoilerState { Mode = FireMode.Hot, T = b.Ts, Water = b.Mw, M = double.NaN };
        internal bool Rising(Boiler b) => Mode != FireMode.Out && Pace > 0 && T < b.Target(Mode) - 1e-6;
    }

    // What one step of the balance takes in, and what it gives back.
    internal struct BalanceIn
    {
        internal bool Generating;     // a fire with coal to burn (not Out, the tender not out of coal)
        internal double WorkSteam;    // lb/h to the cylinders while working
        internal double WorkSeconds;  // how much of the step that is (trains don't move through a skip)
        internal double AuxLb;        // the auxiliaries' steam over the whole step (pump, leaks, dynamo, whistle), lb
        // Weather: the air by the clock. With AirAt given, each sub-step of a Step works in the air at its own middle (AtHours, the game hour the step starts at, plus the time done), so a
        // night's skip cools as the same night in seconds does; NaN there means no weather (the reference 70 F). Null: the boiler's Wx as it stands. The rain and the feed water's
        // temperature stay as Wx has them (rain is only known for now; the tender's water is a day's mean, Heat.FeedWaterF).
        internal Func<double, double> AirAt;
        internal double AtHours;
        internal double DraftSteam;   // steam an hour sent up the stack besides the work (a blower); 0 from the mod (the game has no blower control), drives an Out bed
    }

    internal struct BalanceOut
    {
        internal double Coal, Steam, Blown;         // over the step: lb coal the tender gives (the coal for the steam made, Burned, plus the grate's bed, Bed), lb steam drawn, lb blown at the safety valve
        internal double Burned, Bed;                // over the step, the coal for the steam made, and the coal the tender gave the grate's bed (lb; negative: the bed fed the fire). Coal = Burned + Bed
        // at the end of the step, per hour:
        internal double CoalRate, SteamRate, BlowRate, Loss, Fire, Making, Blower, Waste;   // Loss: to the air; Fire: into the water; Waste: up the stack (the hot-loss setting's extra)
        // The water the injector put in (lb over the step; per hour at its end: the draw, less while the fireman borrows,
        // more while he repays), the heat going into the store (BTU an hour at the end: positive while the pressure climbs) and
        // the water borrowed at the end (lb)
        internal double Fed, FeedRate, Net, Borrowed;
        // The share (0 to 1) of the steam the engine asked for that it cannot draw at the end of the step; 0 unless the fire
        // is Out under the injector's pressure and the glass is at the reserve's floor (1 there). The pull is multiplied by 1 - Short.
        internal double Short;
    }

    // The Fire tab's "can move in" time of a warming engine is worked from the model's own
    // plan, but two of its inputs are one second's reading, and a second's reading follows the pump, the whistle, the injector and a donor's spare steam: the
    // heat a steam hose is putting in (Rec.WarmBtuH) and the net heat of a lit fire climbing back (BalanceOut.Net). Here they are averaged, time constant Tau
    // game seconds [E: a few minutes, long against the pump's cycle, short against a real change]. A real change of the fire starts the average again from
    // the new reading at once: the key is the fire's mode, its relight, whether it has coal to burn and whether the store is under its level (banked, dumped, coal out, a sag begins or ends); a hose switched off reads
    // 0 at once, one that starts reads its first figure, and a second with no spare in a hose still on is only a low reading.
    internal struct EtaAvg
    {
        internal const double Tau = 300.0;
        internal double Net, Warm;
        internal int Key;
        internal bool Seeded;
        internal static int KeyOf(FireMode mode, int pace, bool generating, bool below) => ((int)mode + 1) * 16 + pace * 4 + (generating ? 2 : 0) + (below ? 1 : 0);
        internal static double Avg(double prev, double now, double seconds) =>
            double.IsNaN(now) || double.IsInfinity(now) ? prev : (!(seconds > 0) ? prev : prev + (now - prev) * (1.0 - Math.Exp(-seconds / Tau)));
        internal void Update(double net, double warm, bool hoseOn, int key, double seconds)
        {
            if (double.IsNaN(net) || double.IsInfinity(net)) net = 0.0;
            if (double.IsNaN(warm) || double.IsInfinity(warm) || warm < 0.0) warm = 0.0;
            if (!Seeded || key != Key) { Net = net; Warm = hoseOn ? warm : 0.0; Key = key; Seeded = true; return; }
            Net = Avg(Net, net, seconds);
            Warm = !hoseOn ? 0.0 : (Warm <= 0.0 ? warm : Avg(Warm, warm, seconds));
        }
        // the figure the projections use: the average once there is one, else the reading given
        internal double NetOr(double last) => Seeded ? Net : last;
        internal double WarmOr(double last) => Seeded && Warm > 0.0 ? Warm : last;
    }

    internal static class Balance
    {
        internal const double MaxSubSeconds = 60.0;
        // The pressure's rate of change as everyone sees it (the Fire tab, the feed's psiPerMinute, the client's carried-on figure)
        // is an exponential average of each step's rate, time constant 10 game seconds [E]: a throttle change reads 63% in 10 s
        // and the figure doesn't flicker, yet a pressure that has stopped moving stops reading "falling" within a minute or so. A
        // step of hours (a skip) is all of the step's rate, and a pressure not moving at all (at working pressure, or at
        // nothing: under 0.05 psi an hour, the figure the host writes as none) reads 0 at once.
        internal const double RateTau = 10.0;
        // A figure that isn't a finite number never sticks: a non-finite `now` leaves the average as it was, and a non-finite `prev`
        // (a bad read) starts again from 0.
        internal static double Smooth(double prev, double now, double seconds)
        {
            if (double.IsNaN(prev) || double.IsInfinity(prev)) prev = 0.0;
            if (double.IsNaN(now) || double.IsInfinity(now)) return prev;
            return !(seconds > 0) ? prev : Math.Abs(now) < 0.05 ? 0.0 : prev + (now - prev) * (1.0 - Math.Exp(-seconds / RateTau));
        }

        // One step of `seconds` (a 1 s tick, or a skip of hours) in sub-steps of at most a minute, split where the work ends.
        // Bounded: each sub-step moves the store by its heat at most (the loss as its exact exponential), a minute is 1/1,200 of the cooling time
        // constant, the safety valve caps it at working temperature and nothing can push it under the air's.
        internal static BalanceOut Step(Boiler b, ref BoilerState s, BalanceIn x, double seconds)
        {
            var o = new BalanceOut();
            double left = double.IsNaN(seconds) ? 0.0 : Math.Max(0.0, seconds);
            double work = Math.Min(left, Math.Max(0.0, x.WorkSeconds));
            double aux = left > 0 ? Math.Max(0.0, x.AuxLb) / left * 3600.0 : 0.0;
            double elapsed = 0.0;
            if (left <= 0) { AirFor(b, x, 0.0); Sub(b, ref s, x, 0.0, 0.0, 0.0, ref o); return o; }
            while (left > 1e-9)
            {
                double h = Math.Min(MaxSubSeconds, left);
                if (work > 1e-9 && work < h) h = work;
                AirFor(b, x, elapsed + h / 2.0);
                Sub(b, ref s, x, h, work > 1e-9 ? Math.Max(0.0, x.WorkSteam) : 0.0, aux, ref o);
                left -= h; elapsed += h; work = Math.Max(0.0, work - h);
            }
            return o;
        }

        // The boiler's air for the part of the step `seconds` into it (BalanceIn.AirAt): the clock's temperature, or no weather where the clock has none
        private static void AirFor(Boiler b, BalanceIn x, double seconds)
        {
            if (x.AirAt == null) return;
            double f = x.AirAt(x.AtHours + seconds / 3600.0);
            if (double.IsNaN(f) || double.IsInfinity(f)) { b.Wx.On = false; return; }
            b.Wx.On = true; b.Wx.F = f;
        }

        // One sub-step of h seconds: the rates at its start, then the store moved by them.
        private static void Sub(Boiler b, ref BoilerState s, BalanceIn x, double sec, double ws, double aux, ref BalanceOut o)
        {
            double h = sec / 3600.0;
            if (double.IsNaN(s.T)) s.T = b.Ts;
            if (!(s.Water > 0)) s.Water = b.Mw;
            double t = s.T;
            bool steam = SteamTable.PsigAt(t) > 0;        // nothing can be drawn from a boiler with no pressure
            double blower = s.Mode == FireMode.Hot && x.Generating && steam ? Math.Max(0.0, Burn.BlowerSteamPerHs * b.Hs - ws) : 0.0;
            double draw = steam ? ws + aux + blower : 0.0;
            double hg = SteamTable.HgAt(t);
            double hfd = b.FeedH;   // Weather: the feed water's enthalpy (the tender's temperature), the 70 F figure with no weather
            double perLb = b.Feed ? hg - hfd : hg;
            double qu = draw * perLb;
            double loss = b.LossAt(t);
            double e = b.Heat(t, s.Water), q = 0, coal = 0;
            double waste = 0.0;   // heat a hot fire sends up the stack beyond the boiler's own loss (the hot-loss setting)
            bool tracks = false;   // the fire follows the loss (a relight, a hot fire): the store's change is the fire's own
            // The injector puts in `fed` lb an hour: the draw, unless the fireman borrows from the glass (less) or repays
            // it (more); `injector` says it differs, and only then do the sums below take the new form (bit for bit 0.2.x else)
            double fed = draw;
            bool injector = false;
            double deficit = 0.0;
            bool hot = false;
            double mLeft = s.M;   // the coal on the grate after this sub-step
            if (s.Mode == FireMode.Out && s.M > 0)
            {
                // the player's Out: no coal is fired, the bed burns at the rate the draft allows (the engine's steam up the stack, a blower,
                // else the standing smoulder) down to FwDead, and gives the heat that burn makes. Coal already paid. The rate is constant over
                // the step, so a skip in minute steps burns what the same time in seconds does; the last sub-step burns what is left.
                double rate = b.BedRate((steam ? ws : 0.0) + Math.Max(0.0, x.DraftSteam));
                double burnable = Math.Max(0.0, s.M - Boiler.FwDead);
                double burned = h > 0 ? Boiler.BedBurn(s.M, rate, h) : 0.0;   // the taper (Boiler.BedTaper); coal paid when built, nothing charged here
                mLeft = s.M - burned;
                q = b.BedHeat(h > 0 ? burned / h : (burnable > 0 ? rate * Boiler.BedFactor(s.M) : 0.0));
                coal = 0;
            }
            else if (!x.Generating || s.Mode == FireMode.Out || !(b.Grate > 0)) { q = 0; coal = 0; }
            else if (s.Pace > 0 && t < b.Target(s.Mode))
            {
                // a relight: the store gains the pace's heat; the loss and the steam drawn meanwhile at the fire's own rate
                double r = h > 0 ? b.PaceHeat(s.Pace, s.PaceMin, t, s.Water, h, s.PaceDT) / h : b.PaceAt(s.Pace, s.PaceMin, t, s.Water, s.PaceDT);   // the fire grows as the store warms (Boiler.PaceAt); the average over this sub-step
                q = Math.Min(b.Qcap, loss + qu + r);
                double gain = Math.Max(0.0, Math.Min(r, q - loss - qu));
                double room = Math.Max(0.0, b.Heat(b.Target(s.Mode), s.Water) - e);
                if (h > 0 && gain * h > room) { gain = room / h; q = Math.Min(b.Qcap, loss + qu + gain); }
                coal = b.CoalFor(q - gain) + gain * b.CCold * (s.Lit ? b.Tune.LitFactor : 1.0);
                tracks = q < b.Qcap;
            }
            else if (s.Mode == FireMode.Hot)
            {
                // a hot fire holds working pressure: it covers the loss and the steam drawn, and makes up a deficit, to its cap.
                // The make-up is the larger of the 2-minute tail and the spare capacity the fire has built up to (Boost).
                hot = true;
                deficit = Math.Max(0.0, b.Heat(b.Ts, s.Water) - e);
                waste = (b.Tune.HotLoss - 1.0) * loss;
                double hold = loss + waste + qu;
                double make = deficit / Math.Max(h, b.RecoverH);
                if (s.Boost > 0 && deficit > 0)
                {
                    double push = s.Boost * Math.Max(0.0, b.Qcap - hold);
                    if (h > 0) push = Math.Min(push, deficit / h);
                    if (push > make) make = push;
                }
                q = Math.Min(b.Qcap, hold + make);
                if (b.Feed && ws > 0 && draw > 0 && hold > b.Qcap)
                {
                    // the injector trick: out-working the fire, the fireman feeds less than the draw and the glass drops, so the
                    // fire's heat isn't spent warming cold feed (about a quarter of it at working pressure); never past the
                    // setting's share of the reserve
                    // sized to the shortfall each lb an hour not fed saves the heat that would warm it
                    // from the feed's temperature to the store's (hf(T) - Hfeed), so the cut that closes the gap between what holding
                    // needs and what the fire can give is (hold - Qcap) over that; never more than the setting's share of the draw
                    // or the room left in the reserve. A pull barely over the fire's limit borrows barely anything.
                    double room = s.Water - (b.Mw - b.BorrowCap);
                    double cut = Math.Min(b.CutMax * draw, (hold - b.Qcap) / Math.Max(1.0, SteamTable.HfAt(t) - hfd));
                    if (h > 0) cut = Math.Min(cut, Math.Max(0.0, room) / h);
                    else if (!(room > 0)) cut = 0.0;
                    if (cut > 0) { fed = draw - cut; injector = true; }
                }
                else if (b.Feed && s.Water < b.Mw && q < b.Qcap)
                {
                    // repaying: with the draw down, the spare capacity heats the extra feed, up to what the injectors deliver
                    double per = Math.Max(1.0, SteamTable.HfAt(t) - hfd);
                    double r = Math.Min((b.Qcap - q) / per, Math.Max(0.0, b.Tune.InjectorShare * b.SteamMax - draw));
                    if (h > 0) r = Math.Min(r, (b.Mw - s.Water) / h);
                    if (r > 0) { fed = draw + r; q = Math.Min(b.Qcap, q + r * per); injector = true; }
                }
                coal = b.CoalFor(q);
                tracks = q < b.Qcap;
            }
            else
            {
                // banked: the bed, the auxiliaries' steam (the fireman keeps the pump going), and as much of the work's heat as the
                // fire has livened to (a worked bank livens toward Hot over 10 to 15 min). Above the
                // bank's level the store pays the auxiliaries (a whistle spends the pressure over the bank, not coal); the bed
                // covers them at the level, blended over BankBandF.
                double quAux = steam ? aux * perLb : 0.0;
                double cover = Burn.Clamp01((b.Tbank + Boiler.BankBandF - t) / Boiler.BankBandF);
                double quFire = cover * quAux;
                double qb = b.QbankNow;   // Weather: the bank's hold in this air
                q = Math.Min(b.Qcap, qb + quFire) + Math.Min(Burn.Clamp01(s.Live) * Math.Max(0.0, b.Qcap - qb - quFire), Math.Max(0.0, qu - quAux));
                coal = b.CoalFor(q);
            }
            // With the fire Out the fireman holds off the injector while the glass is in its safe band (feeding cold water costs
            // pressure and there is no fire to win it back), feeds the draw once the glass is at the reserve's floor, and can't feed
            // at all under the injector's working pressure (then the water falls with the steam drawn).
            bool noFeed = false;
            if (b.Feed && s.Mode == FireMode.Out && steam)
            {
                injector = true;
                noFeed = SteamTable.PsigAt(t) < Boiler.InjectorMinPsig;
                fed = noFeed || s.Water > b.Mw - b.Reserve + 1e-6 ? 0.0 : draw;
            }
            // With no feed possible the crew won't uncover the crown sheet, so the steam an engine can draw is
            // capped by the glass above the reserve's floor, and the pull follows (o.Cap: the share of the asked-for draw it gets, 0 at the
            // floor). The heat out, the water and the tender follow the capped draw, so no steam comes from nothing. Fireless (!b.Feed) and
            // every fire with a feed are as before.
            double got = 1.0;
            if (noFeed)
            {
                double avail = s.Water - (b.Mw - b.Reserve);
                if (!(avail > 1e-6)) { got = 0.0; draw = 0.0; }
                else if (h > 0 && draw > 0 && avail / h < draw) { got = avail / h / draw; draw = avail / h; }
            }
            o.Short = 1.0 - got;
            double out_ = injector ? draw * hg - fed * hfd : qu;   // the heat the steam takes out, net of the feed it brings in
            double hfT = injector ? SteamTable.HfAt(t) : 0.0;
            if (!(h > 0))
            {
                o.CoalRate = coal; o.SteamRate = draw; o.BlowRate = 0; o.Loss = loss; o.Waste = waste; o.Fire = q - waste; o.Blower = blower;
                o.Making = injector ? Math.Max(0.0, (q - loss - waste - fed * (hfT - hfd)) / Math.Max(1.0, hg - hfT))
                                    : Math.Max(0.0, (q - loss - waste) / Math.Max(1.0, b.Feed ? hg - hfd : hg));   // zero-length step
                o.FeedRate = fed; o.Net = q - loss - waste - out_; o.Borrowed = s.Borrowed(b);
                return;
            }
            // a fixed fire (none, or a bank's bed): the loss falls as the store cools within the sub-step, so the store moves by
            // its exact exponential at the heat capacity here (a skip in minute steps matches the same time in seconds)
            double cap = Math.Max(1.0, b.Heat(t + 0.5, s.Water) - b.Heat(t - 0.5, s.Water));
            double kh = tracks ? 0.0 : b.UaWet / cap * h;
            double f = kh > 1e-9 ? (1.0 - Math.Exp(-kh)) / kh : 1.0;
            double eNew = e + (q - loss - waste - out_) * h * f;
            double water = !b.Feed || noFeed ? Math.Max(0.0, s.Water - draw * h)
                         : injector ? Math.Max(b.Mw - b.Reserve, Math.Min(b.Mw, s.Water + (fed - draw) * h)) : s.Water;
            double eMax = b.Heat(b.Ts, water), blown = 0;
            if (eNew > eMax) { blown = (eNew - eMax) / Math.Max(1.0, SteamTable.HgAt(b.Ts) - (b.Feed ? hfd : 0.0)); eNew = eMax; }
            double eMin = b.Heat(Math.Min(t, b.SettleF), water);   // Weather: an Out store settles at the air's temperature, never under TFloor
            if (eNew < eMin) eNew = eMin;
            s.Water = water;
            s.T = b.TempOf(eNew, water);
            if (s.Mode == FireMode.Out && s.M > 0) { s.M = mLeft - Boiler.FwDead <= 1e-9 ? 0.0 : mLeft; if (!(s.M > 0)) s.Start = 0.0; }   // dead at FwDead
            else if (s.Mode != FireMode.Out && b.Grate > 0 && x.Generating)
            {
                // the fireman builds the bed to the thickness the burn calls for, over FwBuildHours; a banked heap is held at FwBank. Net
                // zero: the coal for a rise comes out of the tender (dM x grate, on top of the coal for the steam made, in a light-up too); a fall under a live fire feeds it (the fall is held to what the fire burns this step, so the tender
                // pays the steam's coal less the fall, never below 0, and what leaves the grate is burned: tender = burned + on the grate). An
                // unknown bed (a new engine, an old save) starts at the thickness it would have, taken as paid.
                double mt = s.Mode == FireMode.Banked ? b.BankBed : b.BedFor(coal / b.Grate);
                if (double.IsNaN(s.M)) { s.M = mt; s.Start = 0.0; }
                else
                {
                    double mn = mt + (s.M - mt) * Math.Exp(-h / Boiler.FwBuildHours);
                    double dm = mn - s.M;
                    double burnt = coal * h / b.Grate;   // lb a sq ft the fire burns this step
                    if (dm < -burnt) dm = -burnt;
                    o.Bed += dm * b.Grate; o.Coal += dm * b.Grate;
                    s.M += dm;
                    if (s.Start > 0 && Math.Abs(s.M - mt) <= Boiler.BedSettled) s.Start = 0.0;   // the bed is built to what the fire calls for: no old full to measure against
                }
            }
            if (s.Pace > 0 && s.T >= b.Target(s.Mode) - 1e-6) { s.Pace = 0; if (s.Mode != FireMode.Out) s.Start = 0.0; }   // the climb is done: the bed is the fire's own now, an Out from here reads 100%
            if (s.Mode == FireMode.Banked)
                s.Live = Burn.Clamp01(s.Live + (ws > 0 ? h : -h) / b.LiveH);
            else s.Live = 0;
            // the recovery's ramp: up while a hot fire has a deficit, down without one, none for any other fire
            s.Boost = !hot ? 0.0 : deficit > b.BoostOn ? Math.Min(1.0, s.Boost + h / Boiler.RampHours) : Math.Max(0.0, s.Boost - h / Boiler.RampHours);
            o.Burned += coal * h; o.Coal += coal * h; o.Steam += draw * h; o.Blown += blown; o.Fed += fed * h;
            o.CoalRate = coal; o.SteamRate = draw; o.BlowRate = h > 0 ? blown / h : 0.0; o.Loss = loss; o.Waste = waste; o.Fire = q - waste; o.Blower = blower;
            // the steam the fire makes: its heat over the loss, as steam at the boiler's own conditions (at steady pressure
            // this is the steam used; rising, more; with no fire, 0). While the feed differs from the draw: the heat left after
            // warming the feed, over what a lb of the boiler's own water takes to boil.
            o.Making = injector ? Math.Max(0.0, (q - loss - waste - fed * (hfT - hfd)) / Math.Max(1.0, hg - hfT))
                                : Math.Max(0.0, (q - loss - waste) / Math.Max(1.0, b.Feed ? hg - hfd : hg));
            o.FeedRate = fed; o.Net = (eNew - e) / h; o.Borrowed = s.Borrowed(b);
        }

        // A change of the fire at the store's temperature: a fire lit below its level comes up at a pace (the Banked to Hot pace
        // from a banked level or warmer toward Hot, else the Out to Hot pace), its coal per BTU 0.7 of the cold rate when the
        // fire was already lit (a warm fire is not a cold start), the cold rate when it was Out.
        internal static BoilerState Change(Boiler b, BoilerState s, FireMode to, int outMin, int bankMin)
        {
            var n = s;
            n.Live = 0; n.Boost = 0;
            // The reference of "N% left" (Start) rides through a lit fire that is still building its bed back: a tap of Hot or Banked on a burning bed keeps the bed's coal (M) and the full it is measured against
            n.Start = to != FireMode.Out && s.Start > 0 && !double.IsInfinity(s.Start) ? s.Start : 0;
            if (to == FireMode.Out) { n.Mode = to; n.Pace = 0; n.PaceMin = 0; n.PaceDT = 0; n.Lit = false; n.M = 0; return n; }
            if (s.T < b.Target(to) - 0.5)
            {
                n.Pace = to == FireMode.Hot && s.T >= b.Tbank - 0.5 ? 2 : 1;
                n.PaceMin = n.Pace == 2 ? bankMin : outMin;
                // Weather: an Out to Hot relight starts from the air as it is now, or from the store's own temperature when that is lower (a store still colder than a warming day's air);
                // one already under way keeps the start it was lit at (this is asked again at every look at the Fire tab). With no weather the store is never under 70 F: 0, the old start.
                n.PaceDT = n.Pace != 1 ? 0.0 : (s.Mode != FireMode.Out && s.Pace == 1 ? s.PaceDT
                           : Math.Max(Boiler.TFloor, double.IsNaN(s.T) ? b.SettleF : Math.Min(s.T, b.SettleF)) - Boiler.Tair);
                n.Lit = s.Mode != FireMode.Out || s.M > 0;   // a bed still burning is a lit fire (the 0.7 coal rate)
            }
            else { n.Pace = 0; n.PaceMin = 0; n.PaceDT = 0; n.Lit = false; }
            n.Mode = to;
            return n;
        }

        // The player's Out: the fire stops being fired and its bed burns down (the coal on the grate, burned at the
        // rate the draft allows, Boiler.BedRate). The bed is the fire's own M; one never measured (NaN, or 0 on a hand-made state) is
        // the thickness a fire giving q0 (BTU an hour into the water, the last step's Fire) carries. Out from Out, an engine with no grate,
        // a fire giving no heat, or a bed under FwDead is the instant Out (Change), except with keepBed, which lets a measured bed burn without the heat.
        internal static BoilerState OutBurn(Boiler b, BoilerState s, double q0, int outMin, int bankMin, bool keepBed = false)
        {
            BoilerState n = Change(b, s, FireMode.Out, outMin, bankMin);
            if (s.Mode == FireMode.Out) { n.M = s.M; n.Start = s.Start; return n; }
            bool measured = s.M > 0 && !double.IsInfinity(s.M);
            // keepBed (the empty tender's dry end) burns a measured bed whatever the last step's heat was: a fire with no coal gave none, and the bed was paid
            if (!(b.Grate > 0) || (!(keepBed && measured) && (double.IsNaN(q0) || double.IsInfinity(q0) || !(q0 > 0)))) return n;
            double m = measured ? s.M : b.BedFor(b.CoalFor(q0) / b.Grate);
            if (m - Boiler.FwDead <= 1e-9) return n;
            n.M = m; n.Start = Math.Max(m, Carried(s));   // a bed that left Out only a moment ago (its building not done) is still against the full it burned down from
            return n;
        }

        // The full a lit fire's bed is still measured against after an Out (BoilerState.Start; 0 for none, a fire in Out has its own)
        internal static double Carried(BoilerState s) => s.Mode != FireMode.Out && s.Start > 0 && !double.IsInfinity(s.Start) ? s.Start : 0.0;

        // The share (0 to 1) of an Out bed's burnable coal left: the Fire tab's "N% left". 0 for a fire that isn't a burning bed.
        internal static double BedLeft(BoilerState s)
        {
            if (s.Mode != FireMode.Out || !(s.M > 0) || !(s.Start > Boiler.FwDead)) return 0.0;
            return Burn.Clamp01((s.M - Boiler.FwDead) / (s.Start - Boiler.FwDead));
        }

        // /rfu pressure (a test tool): the store at the temperature that makes `psi` (clamped 0 to working), its heat following
        // from the temperature and the water it holds (Boiler.Heat); a banked fire, or a hot one still being relit, that is now
        // under its level comes back up at the relight's pace (Change), one over it falls by the loss. A hot fire that
        // isn't being relit makes its deficit up as it would after a hard pull (the recovery at the cap), with no pace.
        internal static BoilerState SetPressure(Boiler b, BoilerState s, double psi, int outMin, int bankMin)
        {
            double p = double.IsNaN(psi) ? 0.0 : Math.Max(0.0, Math.Min(b.Pw, psi));
            var n = s;
            n.T = SteamTable.TsatPsig(p);
            n.Live = 0; n.Boost = 0;
            if (s.Mode == FireMode.Out) return n;
            if (s.Mode == FireMode.Hot && s.Pace == 0) return n;
            return Change(b, n, s.Mode, outMin, bankMin);
        }

        // /rfu fire (a test tool): the mode at once, no relight cost and no wait. Hot and Banked bring the store up to their
        // level in one step (a store already hotter falls by the loss, as it does); Out leaves the store as it is, to cool.
        internal static BoilerState Jump(Boiler b, BoilerState s, FireMode to)
        {
            var n = s;
            n.Mode = to; n.Pace = 0; n.PaceMin = 0; n.PaceDT = 0; n.Lit = false; n.Live = 0; n.Boost = 0; n.Start = 0;
            if (to == FireMode.Out) n.M = 0; else if (!(s.M > 0)) n.M = double.NaN;   // a fire dropped at once has no bed; one lit at once is worked out at the next step
            if (to != FireMode.Out) n.T = Math.Max(s.T, b.Target(to));
            return n;
        }

        // Game hours until the store reaches temperature `goal` on the relight under way (NaN when none is, 0 when there).
        // `extra`: BTU an hour a hose is putting into the store as well (steam from a hot engine), projected at its present rate with the fire's.
        internal static double HoursTo(Boiler b, BoilerState s, double goal, double extra = 0.0)
        {
            if (s.T >= goal - 1e-6) return 0.0;
            if (!s.Rising(b) || goal > b.Target(s.Mode) + 1e-6) return double.NaN;
            return b.PaceHours(s.Pace, s.PaceMin, s.T, s.Water, goal, extra, s.PaceDT);
        }

        // Game hours until the store reaches temperature `goal` at `net` BTU an hour into it (a lit fire climbing back after
        // a sag, at the rate the last step put heat in); NaN when it isn't climbing, 0 when there.
        internal static double HoursClimb(Boiler b, BoilerState s, double goal, double net)
        {
            if (s.T >= goal - 1e-6) return 0.0;   // at the goal or over it: no time to wait, whatever heat is still going in
            return net > 0 && !double.IsInfinity(net) ? (b.Heat(goal, s.Water) - b.Heat(s.T, s.Water)) / net : double.NaN;
        }

        // What a relight to Hot from now would cost and take: the heat the store still lacks at the cold coal per BTU (x0.7 for
        // a lit fire), plus the loss and the blower over the ramp at the fire's own rate (the loss at the ramp's middle).
        // `extra`: BTU an hour a hose puts into the store as well: the time is the heat missing over the fire's pace and the hose's, the coal only the fire's share of that heat.
        internal static void Quote(Boiler b, BoilerState s, int outMin, int bankMin, out double coal, out double hours, double extra = 0.0)
        {
            coal = hours = 0;
            if (!(b.Grate > 0) || s.T >= b.Ts - 0.5) return;
            BoilerState lit = Change(b, s, FireMode.Hot, outMin, bankMin);
            double heat = b.Heat(b.Ts, s.Water) - b.Heat(s.T, s.Water);
            double x = Math.Max(0.0, extra);
            hours = b.PaceHours(lit.Pace, lit.PaceMin, s.T, s.Water, b.Ts, x, lit.PaceDT);   // the fire's growth and a hose's constant heat (Boiler.PaceHours)
            if (!(hours > 0) || double.IsNaN(hours)) { hours = 0; return; }
            double side = b.LossAt((s.T + b.Ts) / 2.0) + Burn.BlowerSteamPerHs * b.Hs * b.Lref;
            coal = (x > 0 ? Math.Max(0.0, heat - x * hours) : heat) * b.CCold * (lit.Lit ? b.Tune.LitFactor : 1.0) + b.CoalFor(side) * hours;
        }
    }

    internal static class Fire
    {
        internal const double BankFraction = 0.45;     // [E] banked holds about 40-50% of working pressure
        // AIR UNTIL PRESSURE: the pump makes no air under a third of working pressure. The model keeps the third for the
        // pump only (the minimum, 1/3 working); moving is decided by the load (Move).
        internal const double AirFraction = 1.0 / 3.0;
        internal static bool AirAt(double p, double pmax) => p >= AirFraction * pmax - 1e-6;
        // The Fire tab's "falling" and the feed's `falling` (one rule for both): not rising, losing more than half a psi an
        // hour, with pressure to lose.
        internal static bool Falling(bool rising, double psiPerHour, double psi) => !rising && psiPerHour < -0.5 && psi > 0.5;
        // The rising count: a lit fire's pressure climbing back toward its level
        // without a relight (a hot fire after a sag, a bank below its level): gaining more than half a psi an hour, the mirror of
        // Falling, and still short of its level. The Fire tab, the feed's `rising` and /rfu read "rising" for it.
        // `warmed`: a hose is putting steam in, so even an Out fire climbs.
        internal static bool Climbing(FireMode mode, bool relight, double psiPerHour, double psi, double levelPsi, bool warmed = false) =>
            (mode != FireMode.Out || warmed) && !relight && psiPerHour > 0.5 && psi < levelPsi - 0.05;
    }

    // Can it move: its starting pull at the pressure it has against what its train needs to start, not a
    // fixed share of working pressure. Decided at a stand only: a moving engine keeps the last verdict (never cut while moving,
    // the Hook Up dig), so a train that started keeps going on whatever pull its pressure gives (the game's physics).
    //  - Starting pull: the game's own at 0 mph (every engine set's MaximumTractiveEffort, which honors a
    //    published figure) times the pressure fraction, as the pull is scaled (Hooks.AfterEngineTe).
    //  - What its train needs: [S] starting resistance 25 lb a ton, the default of its setting (AREMA via a secondary source: plain journal bearings above
    //    freezing; roller bearings 5) for every ton coupled, engine and tender included, plus [G] 20 lb a ton per percent of
    //    grade, as TractiveEffortRating and Car.GravityForce have it, the grade under the engine signed along the coming
    //    move (Move.Along: a downgrade takes resistance away; direction unknown, the size of the grade). The game itself has no
    //    starting resistance (its Davis at 0 mph is 1.3 lb a ton plus 29 a car), so this is stricter than its physics.
    //  - A train too heavy for the engine even at full pressure is the game's to stall, not the fire's: the share needed is
    //    capped at 99%. The optional minimum (a setting, 0 = off) is a floor under it.
    //  - The slack-aware start (a 61-car, 7,154 T coal drag behind three C-55s could never start): a crew
    //    takes slack, so the cars start one after another, not all at once. Starting resistance applies to every locomotive and
    //    tender and to the first SlackCars cars behind each group of them, counted outward from the engine (the setting,
    //    default 10 [R]: the head end is moving, and picks the next car up with its momentum, well before the tenth car; 0 is
    //    the engines alone, 200 is any real train whole, as 0.2.x had it); the rest of the train only rolls: [G] the game's own
    //    Davis at a stand, 1.3 lb a ton and 29 a car, DavisResistanceLbs. The grade counts on every ton
    //    (on a grade the whole train has to be held and moved). The pull is the engines that work together: this one and its
    //    multiple-unit partners (Steam.Gate), each at its own pressure.
    internal struct Consist
    {
        internal double StartTons, RestTons, AllTons;   // tons that take starting resistance, tons that only roll, every ton
        internal int RestCars;                          // cars that only roll
    }

    internal static class Move
    {
        internal const double GradeLbPerTonPct = 20.0, MaxNeed = 0.99, MovingMph = 0.1;
        internal const double DavisLbPerTon = 1.3, DavisLbPerCar = 29.0;
        // The grade the start works against is the
        // grade ALONG THE COMING MOVE, in percent, positive when it climbs (resists) and negative when it falls (helps). `rawPct` is the
        // engine's own Car.Grade x 100 and `dir` the direction of the move in the engine's own frame: +1 toward its F end, -1 the other
        // way, 0 unknown. [G] Gravity's sign is the game's own: Car.GravityForce is the grade times the weight and the
        // physics adds it to the tractive effort in UpdateAcceleration, so a positive grade pushes the way a
        // positive tractive effort does, which is the way a positive reverser and an Auto Engineer order "forward"
        // go; the game's starting throttle reads it the same way,
        // with SignChanged (the same sign is help). So moving +1 on a positive grade is downhill: along = -dir x raw. Unknown direction keeps the
        // conservative figure the move check always had: the size of the grade, as against the move.
        internal static double Along(double rawPct, int dir)
        {
            double g = double.IsNaN(rawPct) ? 0.0 : rawPct;
            return dir == 0 ? Math.Abs(g) : (dir > 0 ? -g : g);
        }

        // `alongPct` is Along's figure. A grade that helps takes resistance away, never to less than none (a train that rolls needs no pull).
        internal static double Resistance(double tons, double alongPct, double startLbPerTon) =>
            Math.Max(0.0, Math.Max(0.0, tons) * (startLbPerTon + GradeLbPerTonPct * (double.IsNaN(alongPct) ? 0.0 : alongPct)));

        // A train with every ton starting at once is the whole-train sum above, number for number.
        internal static double Resistance(Consist k, double alongPct, double startLbPerTon)
        {
            if (!(k.RestTons > 0) && k.RestCars <= 0) return Resistance(k.AllTons, alongPct, startLbPerTon);
            double g = double.IsNaN(alongPct) ? 0.0 : alongPct;
            return Math.Max(0.0, Math.Max(0.0, k.StartTons) * startLbPerTon + DavisLbPerTon * Math.Max(0.0, k.RestTons) + DavisLbPerCar * Math.Max(0, k.RestCars)
                 + GradeLbPerTonPct * g * Math.Max(0.0, k.AllTons));
        }

        // On a train that straddles a crest the engine's own grade is not the train's. The grade term is
        // the train's whole gravity along the move in lb: `gravityLb` is the consist's summed gravity force in the engine's frame (each car's
        // own, signed by which way its F end faces; the figure the game's own Auto Engineer sums), positive when it
        // pushes toward the engine's F end. With the way known it is -dir x gravityLb (negative when it helps); with the way unknown it is the
        // old conservative figure, the size of the engine's own grade over every ton. A train wholly on one grade gives the same number as
        // Along's percent does (Car.GravityForce is grade x 100 x tons x 20).
        internal static double AlongLb(double gravityLb, double rawPct, int dir, double allTons)
        {
            if (dir == 0 || double.IsNaN(gravityLb))
                return GradeLbPerTonPct * Math.Abs(double.IsNaN(rawPct) ? 0.0 : rawPct) * Math.Max(0.0, allTons);
            return dir > 0 ? -gravityLb : gravityLb;
        }

        // The start's resistance with the grade term given in lb (AlongLb): never under none.
        internal static double ResistanceLb(Consist k, double gradeLb, double startLbPerTon)
        {
            double rolling = DavisLbPerTon * Math.Max(0.0, k.RestTons) + DavisLbPerCar * Math.Max(0, k.RestCars);
            double lb = Math.Max(0.0, k.StartTons) * startLbPerTon + rolling + (double.IsNaN(gradeLb) ? 0.0 : gradeLb);
            return Math.Max(0.0, lb);
        }

        internal static double NeedLb(double groupPull, Consist k, double gradeLb, int minPct, double startLbPerTon) =>
            Share(groupPull > 0 ? ResistanceLb(k, gradeLb, startLbPerTon) / groupPull : MaxNeed, minPct);

        // The share of working pressure: the optional minimum is a floor under it, and 99% a cap over it.
        private static double Share(double need, int minPct)
        {
            need = Math.Max(need, Math.Max(0, Math.Min(100, minPct)) / 100.0);
            return Math.Min(MaxNeed, double.IsNaN(need) ? MaxNeed : need);
        }

        // A car behind a group of engines takes starting resistance while fewer than SlackCars have since the last engine or tender.
        internal static bool Starts(int carsSinceEngine, int slackCars) => carsSinceEngine < slackCars;

        // The share of working pressure a group of engines needs to start this consist (all at the same pressure).
        internal static double Need(double groupPull, Consist k, double gradePct, int minPct, double startLbPerTon)
        {
            return Share(groupPull > 0 ? Resistance(k, gradePct, startLbPerTon) / groupPull : MaxNeed, minPct);
        }

        // The group's pull at the pressures it has, as a share of its pull at full pressure: this engine's own fraction alone,
        // else every partner's rated pull weighted by its own fraction.
        internal static double GroupFraction(double ownPull, double ownFraction, double othersPullNow, double groupPull) =>
            groupPull > ownPull && groupPull > 0 ? (ownPull * ownFraction + othersPullNow) / groupPull : ownFraction;

        // The share of working pressure it needs to start this train (the starting resistance is a setting, 25 lb a ton).
        // The whole train starting at once (a train no longer than the slack): every ton takes starting resistance.
        internal static double Need(double startPull, double tons, double gradePct, int minPct, double startLbPerTon) =>
            Need(startPull, new Consist { StartTons = tons, AllTons = tons }, gradePct, minPct, startLbPerTon);

        internal static bool Can(bool was, bool moving, double fraction, double need) =>
            moving ? was : fraction > 0 && fraction >= need - 1e-9;
    }

    // Hook Up (the engineer was brutal on steam starting up, wide open at almost full reverser no matter
    // the train; it went 12 on the hill instead of 15). The Auto Engineer's engineer works the reverser as a crew does:
    //  - hook up with speed: the dig's ladder, c = c_run + (0.85 - c_run) e^(-v / 6 mph), in place of the game's
    //    BalancedCutoff, Lerp(0.30, 0.85, e^(-3 v / vmax)), about four times slower;
    //  - drop down on a hill: at full throttle and not gaining speed the reverser goes down toward the cutoff that gives the
    //    most pull at this speed (the game's own ReverserPowerMultiplier on the Auto Engineer's 0.05 grid), and hooks back up
    //    once the throttle is eased; k (0..1) is how far down, with hysteresis (HookState);
    //  - a gentle start: the starting throttle sized to the train's slack-aware need (Move) with a margin, not the game's
    //    resistance plus half the engine's pull; the reverser stays in full gear for the start (a crew starts in full gear, so
    //    steam reaches a piston at any crank position, and the game itself cuts the pull of a short cutoff under 15 mph).
    // The game-free decisions are here; Steam and Hooks put them on the game's own cutoff and starting-throttle calls.
    internal struct HookState
    {
        internal double K;              // how far the reverser is dropped toward the most pull (0..1)
        internal double Accel;          // mph a second, averaged
        internal double LastMph, UpS, DownS;
        internal double GainS;          // seconds the train has been gaining speed
        internal double LastShare, ShareTrend;   // boiler pressure over working pressure, and its averaged change a second
        internal bool HasShare, Sag;    // LastShare is a reading; the boiler guard is holding the drop released
        internal bool Has;              // LastMph is a reading
    }

    internal static class HookUp
    {
        internal const double V0 = 6.0;                 // [F] mph: the one point, Sinclair 1884 (PRR K 18x24, 42% at 10 mph wide open)
        internal const float FullGear = 0.85f;          // [G] the longest cutoff, reverser 1, ReverserToCutoff
        internal const double LowFloor = 0.35, LowFloorMph = 15.0;   // [G] the game cuts a cutoff under 0.35 below 15 mph to 0.55 of its pull
        // [P] Goss 1907, High Steam Pressures p.40: the most economical cutoff, 35% at 120 psi, 27% at 200, none shorter paying at
        // 240; straight between, held to 0.22..0.35. The pressure the engine has now, so a sagging boiler runs longer.
        internal static double CRun(double psi) => Math.Max(0.22, Math.Min(0.35, 0.35 - 0.001 * ((double.IsNaN(psi) ? 120.0 : psi) - 120.0)));
        internal static double Ladder(double mph, double crun)
        {
            double v = double.IsNaN(mph) ? 0.0 : Math.Abs(mph);
            double c = crun + (FullGear - crun) * Math.Exp(-v / V0);
            return v < LowFloorMph ? Math.Max(c, LowFloor) : c;
        }

        // The game's own conversions and pull multiplier, in its float arithmetic ([G] the game's TrainMath; Mathf's Lerp and
        // InverseLerp clamp). tools/gamecheck compares them with the game's own.
        private static float Clamp01(float x) => x < 0f ? 0f : (x > 1f ? 1f : x);
        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        private static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0f;
        internal static float ReverserToCutoff(float absReverser) => absReverser < 0.1f ? 0f : Lerp(0.15f, 0.85f, InverseLerp(0.1f, 1f, absReverser));
        internal static float CutoffToReverser(float cutoff) => Lerp(0.1f, 1f, InverseLerp(0.15f, 0.85f, cutoff));
        internal static float PowerMultiplier(float absReverser, float absMph, float maxMph) => PowerMultiplierAt(ReverserToCutoff(absReverser), absMph, maxMph);
        // the same multiplier for a cutoff given as itself (0.15 to 0.85), the game's arithmetic after its ReverserToCutoff
        internal static float PowerMultiplierAt(float c, float absMph, float maxMph)
        {
            if (c <= 0f) return 0f;
            float m = c * (1f + (float)Math.Log(1f / c)) / 0.988f;
            float low = 1f;
            if (c < 0.35f && absMph < 15f) low = Lerp(0.55f, 1f, Math.Max(InverseLerp(0f, 15f, absMph), InverseLerp(0.15f, 0.35f, c)));
            float top = maxMph * Lerp(0.16f, 1f, InverseLerp(0.85f, 0.15f, c));
            float over = absMph / Math.Max(1f, top);
            float fade = over <= 1f ? 1f : (float)Math.Exp(-1.2f * (over - 1f));
            return m * low * fade;
        }

        // The reverser that gives the most pull, per half mph from 0 to 110 (the rollout's own rows),
        // on the Auto Engineer's 0.05 grid; a tie goes to the shorter cutoff. Made once per engine.
        internal const int TableRows = 221;
        internal const float TableStepMph = 0.5f;
        internal static float[] MostPullTable(float maxMph)
        {
            var t = new float[TableRows];
            for (int i = 0; i < TableRows; i++)
            {
                float v = i * TableStepMph, best = 0f, bestRev = 1f;
                for (int k = 2; k <= 20; k++)
                {
                    float rev = k / 20f, m = PowerMultiplier(rev, v, maxMph);
                    if (m > best) { best = m; bestRev = rev; }
                }
                t[i] = bestRev;
            }
            return t;
        }

        internal static float MostPull(float[] table, double mph)
        {
            if (table == null || table.Length == 0) return 1f;
            double v = double.IsNaN(mph) ? 0.0 : Math.Abs(mph);
            int i = (int)Math.Round(v / TableStepMph);
            return table[Math.Max(0, Math.Min(table.Length - 1, i))];
        }

        // The reverser the engineer sets at this speed: the ladder, dropped k of the way toward the most pull (never shorter than
        // the ladder), as the game's cutoff-to-reverser figure (the caller rounds it to its grid, as the game does).
        internal static float Reverser(double mph, double crun, double k, float[] table)
        {
            double lad = Ladder(mph, crun);
            double most = ReverserToCutoff(MostPull(table, mph));
            double kk = double.IsNaN(k) ? 0.0 : Math.Max(0.0, Math.Min(1.0, k));
            double c = lad + Math.Max(0.0, most - lad) * kk;
            return CutoffToReverser((float)c);
        }

        // Drop down and hook back up ([E] the dig's rule; times are judgment): at full throttle and not gaining speed for
        // UpHoldS, the reverser goes down at DropS to the most pull; with the throttle eased to EasyThrottle or less for DownHoldS
        // it comes back up at BackS, and also while the train keeps gaining speed; in between it holds (the hysteresis). Stopped: back to the ladder.
        internal const double AccelTau = 2.0, GainMphPerS = 0.01, FullThrottle = 0.99, EasyThrottle = 0.75;
        internal const double UpHoldS = 2.0, DownHoldS = 4.0, DropS = 10.0, BackS = 20.0, StoppedMph = 0.1;
        // On the level after a hill the Auto Engineer stays at full throttle while it speeds up, so the
        // easing never came and the reverser sat at 85% until set speed, sucking the boiler dry while it slowly accelerated:
        // the drop also comes back up, at the same BackS, while the train has been gaining speed, the throttle open or not. Gaining means
        // the averaged trend over GainReleaseMphPerS (0.02 mph a second, 1.2 mph a minute: a slow creep counts) for GainHoldS in a row; the
        // drop-down needs the trend under GainMphPerS (0.01), so a trend between the two neither drops nor releases (the hysteresis). The
        // trend has a 2 s memory, so a spike of a tenth of a mph in a second is over before the hold. Judgment figures, not measured.
        internal const double GainReleaseMphPerS = 0.02, GainHoldS = 4.0;
        // The boiler guard (a crew will not hold a long cutoff into an empty boiler): with the pressure under BoilerSagShare of working and
        // falling (its averaged change under -BoilerFallPerS a second, 3% a minute) the guard holds, the reverser comes back up at BackS
        // whatever the speed does and no drop starts, until the pressure is back over BoilerRecoverShare (the band is the hysteresis). Not
        // while the train is stalling on a grade (under StallMph and losing more than StallDecelMphPerS): then the pull wins and the
        // drop rule runs as usual. Pressure not known (NaN): no guard.
        internal const double BoilerSagShare = 0.88, BoilerRecoverShare = 0.92, BoilerFallPerS = 0.0005, StallMph = 10.0, StallDecelMphPerS = 0.03;
        // `regulator` is the Auto Engineer's notch, what it asks of the engine (the game's throttle property), not the
        // regulator the 1916 rule then sets (Rule.Split holds that wide open above the floor).
        // `slipping` (any driver set of this engine is slipping, the game's own DriverWheelState.IsSlipping): the train stops gaining while the
        // wheels spin, which is no reason to drop the reverser down (a longer cutoff slips worse). Held: no drop, no hook back, the hold timer at 0.
        internal static void Step(ref HookState h, double regulator, double mph, double dt, bool slipping = false, double boilerShare = double.NaN)
        {
            if (!(dt > 0) || double.IsNaN(mph) || double.IsNaN(regulator)) return;
            double v = Math.Abs(mph);
            if (v < StoppedMph) { h = default(HookState); return; }
            double a = h.Has ? (v - h.LastMph) / dt : 0.0;
            h.LastMph = v; h.Has = true;
            h.Accel += (a - h.Accel) * (1.0 - Math.Exp(-dt / AccelTau));
            double decay = 1.0 - Math.Exp(-dt / AccelTau);
            if (double.IsNaN(boilerShare)) { h.HasShare = false; h.Sag = false; h.ShareTrend = 0.0; }
            else
            {
                double tr = h.HasShare ? (boilerShare - h.LastShare) / dt : 0.0;
                h.LastShare = boilerShare; h.HasShare = true;
                h.ShareTrend += (tr - h.ShareTrend) * decay;
                if (boilerShare >= BoilerRecoverShare) h.Sag = false;
                else if (boilerShare < BoilerSagShare && h.ShareTrend < -BoilerFallPerS) h.Sag = true;
            }
            bool guard = h.Sag && !(v < StallMph && h.Accel < -StallDecelMphPerS);
            if (regulator >= FullThrottle && h.Accel < GainMphPerS && !slipping && !guard) h.UpS += dt; else h.UpS = 0;
            if (regulator <= EasyThrottle) h.DownS += dt; else h.DownS = 0;
            if (h.Accel > GainReleaseMphPerS && !slipping) h.GainS += dt; else h.GainS = 0;   // slipping wheels are not a gain
            if (slipping) return;
            if (h.UpS >= UpHoldS) h.K = Math.Min(1.0, h.K + dt / DropS);
            else if (guard || h.DownS >= DownHoldS || h.GainS >= GainHoldS) h.K = Math.Max(0.0, h.K - dt / BackS);
        }

        // The gentle start: the throttle the game's starting step would set, which is its resistance plus
        // `aggressiveness` of the pull, rounded up to the eighth, replaced by the train's need over the group's pull now, with
        // StartMargin [R] (a crew opens a little past the bare need so the train moves off, not creeps), never under the
        // game's own resistance share (its figure less the aggressiveness, an upper bound of it), and one more eighth every
        // StartStepS once it has stood StartWaitS without moving [R] (a crew opens up when it doesn't go: the game gives up on a
        // start after 30 s). The game's 0 (target reached) stays 0.
        // The grade enters the need signed, as the game signs it (GradeLb): `needLb` is the need
        // on the flat, `gradeLb` the pull of gravity against the start (negative when it helps), and when gravity helps by
        // more than the game's own zero the throttle is never over the game's figure, which already counts that help. The move
        // check (Move) signs the grade along the move too (Move.Along: it asks whether the engine could move the train at all).
        internal const double StartMargin = 1.25, StartWaitS = 3.0, StartStepS = 2.0, Eighth = 0.125;
        internal const double GravityZeroLb = 0.01;     // [G] the game's IsZero: under 0.01 is none
        // The grade's resistance on a start as the game builds it: `gravityLb` is the consist's
        // summed gravity force in the engine's frame (SumGravityForce, lb), `targetMps` the target velocity's sign; against the
        // travel it is the force itself, with it the same force taken away (negative), and a force or target under the game's
        // own zero counts as with (so none).
        internal static double GradeLb(double gravityLb, double targetMps)
        {
            if (double.IsNaN(gravityLb) || double.IsNaN(targetMps)) return 0.0;
            double a = Math.Abs(gravityLb);
            bool changed = a >= GravityZeroLb && Math.Abs(targetMps) >= GravityZeroLb && (gravityLb < 0) != (targetMps < 0);
            return changed ? a : -a;
        }

        internal static float StartThrottle(float game, float aggressiveness, double targetMph, double mph, double needLb, double groupPullNow, double stillSeconds, double gradeLb)
        {
            double err = targetMph - mph;
            if (!(err > 0) || float.IsNaN(game)) return game;
            double ke = InverseLerp(-1f, 3f, (float)err);
            double floor = Math.Max(0.0, game - aggressiveness * ke);
            double grade = double.IsNaN(gradeLb) ? 0.0 : gradeLb;
            double want = groupPullNow > 0 && needLb >= 0 ? Math.Max(0.0, needLb + grade) * StartMargin / groupPullNow : 1.0;
            // The standing escalation is cut by the same cap on a downgrade (the last line): a train that has not moved for 30 s still gets
            // 0.5 where the flat gets 1.0. Meant: gravity carries it, what holds it is Davis drag only, and the game gives up itself at 30 s
            //. Do not "fix" it.
            double extra = stillSeconds > StartWaitS ? Eighth * Math.Floor((stillSeconds - StartWaitS) / StartStepS + 1.0) : 0.0;
            double th = Math.Max(floor, want) + extra;
            if (double.IsNaN(th)) return game;
            float r = (float)Math.Min(1.0, Math.Max(Eighth, Math.Ceiling(th * 8.0 - 1e-9) / 8.0));
            return grade <= -GravityZeroLb ? Math.Min(r, game) : r;
        }
    }

    // The 1916 rule. [P] ARMMA recommended practice, 1916 (Illinois EES Circular 8, 1918, p.46): "The locomotive
    // should be operated with a full throttle opening (except when starting or drifting) when the cut-off is 25 per cent of the
    // stroke, or greater; but if 25 per cent cut-off with full throttle gives more power or speed than is needed, the reverse lever
    // should be left at 25 per cent cut-off and the throttle partly closed as necessary. With locomotives using superheated steam it
    // is well to use 15 per cent cut-off instead of 25 per cent". (PRR Bulletin 6 Rev., 1912, par. 18 says the same with one quarter.)
    //
    // What the game gives to work with ([G], each read in the 0.6.2 code):
    //  - pull = regulator x TE(pressure, speed) x ReverserPowerMultiplier(reverser, speed) x piston speed efficiency
    //   : linear in the regulator, so one pull can be made by many pairs of regulator and reverser;
    //  - the Auto Engineer asks for pull as a throttle notch in eighths, which its planner turns into pull as notch x a table of
    //    the engine's pull at full regulator by speed, the table built at the cutoff the engine's
    //    own CutoffSettingForVelocity gives for each speed, rounded to the 0.05 reverser grid;
    //    it steps the notch one eighth at a time from the throttle property it reads back,
    //    and estimates its own errors from that same property.
    // So the notch stays the planner's: the throttle property is never rewritten. The mod makes the notch's pull the rule's way:
    // the reverser is the shortest grid cutoff, from the floor up to the table's own cutoff, that makes notch x the table's pull at
    // full regulator, and the regulator (the engine's field, which the cab and the pull read) is trimmed so the pull is that
    // number exactly: notch x M(table cutoff) / M(cutoff set). Above the floor that is full regulator but for the trim between two
    // notches of the reverser (0.92 or more); at the floor the regulator closes as needed; a closed notch is a closed regulator
    // (drifting). The same from a stand (the tonnage start): the gentle start's notch is a share of the full-gear pull at a stand
    // (table row 0 is full gear), and the rule gives it the shortest grid cutoff from the start-safe cutoff up that makes it, the regulator
    // trimmed to the number; a heavy train, a notch no shorter step makes, keeps full gear.
    // The floor: 0.20 superheated, 0.25 saturated (below; on the grid 0.228 and 0.267); never under 0.35 below 15 mph ([G] the
    // game cuts a shorter cutoff's pull there), kept until 15 mph is reached and taken again under 14 [R]
    // (a train held at 15 mph would otherwise work the lever every half second; between 14 and 15 the game's cut is under 4% and
    // is in the trim); and from the start-safe cutoff at a stand down to 0.35 at StartMph [R] (a crew hooks up as the train gathers way).
    internal static class Rule
    {
        // The floors. Saturated 0.25 [P] the rule; the simulator's 0.24 to 0.28 at 10 to 20 mph agrees (grade B).
        // Superheated 0.20 [F] in place of the rule's 0.15: the simulator's three loss models give 0.25, 0.20 and under 0.15 at 20 mph, so
        // it cannot fix the figure closer than 0.15 to 0.25 (grade C); 0.20 is within 1.5% of the least steam in all three from 15 mph
        // up, and from 20 mph up the choice between 0.15 and 0.25 moves steam by 4% at most. On the game's 0.05 reverser grid they run at
        // 0.267 and 0.228 (the first step at or over the floor).
        internal const double FloorSuper = 0.20, FloorSat = 0.25;
        internal const double StartMph = 5.0;                           // [R] under this an engine is hooking up from its starting cutoff to the low-speed floor
        internal const double AeStartMph = 1.0;                         // [G] the Auto Engineer's starting loop runs to 1 mph
        // The start-safe cutoff: the shortest cutoff a two-cylinder engine starts on from any crank position, [F] from the
        // geometry: four ends 90 degrees apart, each admitting from its lead to the crank angle
        // its cutoff allows. With no lap and an infinite rod some end admits at every angle from 0.50; with the rod 6 to 8 cranks long
        // (the cutoff taken per end of the stroke) from 0.54 to 0.55, lap and lead as the simulator's gears have them changing nothing
        // there; but at 0.55 the worst crank angle leaves only 3% of the mean torque of full gear, 8% at 0.58, 11% at 0.60, 15% at 0.62.
        // So 0.55 to 0.60 is the bare cover and 0.60 the practice: 0.60 here, which the grid makes 0.617 (the first step at or over
        // it; 0.578 is the one under). The old link-motion cutoffs run 0.05 off an effective cutoff, which reads the safe way here.
        // Grade B for the bare cover (0.54 to 0.55, from the geometry), C for the torque margin (11% of full gear's mean at the worst angle; the
        // practice figure, no test), so 0.60 [F] grade B-.
        internal const double StartSafe = 0.60;
        internal const double LowBackMph = 14.0;                        // [R] the low-speed floor's hysteresis
        internal const float ClosedNotch = 0.001f;                      // [G] RolloutActionLimits.ThrottleClosed
        internal const int GridSteps = 20, GridMin = 2;                 // [G] the 0.05 reverser grid; 0.10 is the shortest that makes pull

        // Whether the low-speed floor holds: from a stand until 15 mph is reached, again once under 14.
        internal static bool Low(bool was, double mph)
        {
            double v = double.IsNaN(mph) ? 0.0 : Math.Abs(mph);
            return v < LowBackMph || (was && v < HookUp.LowFloorMph);
        }

        // The shortest cutoff the rule works at this speed: the floor, never under 0.35 below 15 mph, and from the start-safe cutoff at a
        // stand down to 0.35 at StartMph (a crew hooks up as the train gathers way; an earlier version ran this from full gear).
        internal static double Floor(double mph, bool superheated, bool low)
        {
            double v = double.IsNaN(mph) ? 0.0 : Math.Abs(mph);
            double f = superheated ? FloorSuper : FloorSat;
            if (low) f = Math.Max(f, HookUp.LowFloor);
            if (v < StartMph) f = Math.Max(f, StartSafe - (StartSafe - HookUp.LowFloor) * v / StartMph);
            return f;
        }

        // The first grid step whose cutoff is at least `cutoff`.
        internal static int GridUp(double cutoff)
        {
            for (int k = GridMin; k < GridSteps; k++)
                if (HookUp.ReverserToCutoff(k / (float)GridSteps) >= cutoff - 1e-6) return k;
            return GridSteps;
        }

        // A reverser on the grid as the game rounds it (Mathf.RoundToInt, to the even step at a half)
        // The rollout's plant builder rounds the same way.
        internal static int GridOf(float reverser) => Math.Max(0, Math.Min(GridSteps, (int)Math.Round((double)(Math.Abs(reverser) * 20f))));

        // The rule's reverser (a grid step) and regulator for a notch at this speed; `planK` is the table's own step. The lever is never under the
        // floor's step: a table step under it (the ladder reaches 0.228 at 240 psi and over, the saturated floor is 0.267; the table's 0.344 under
        // 15 mph against the 0.35 low floor) is lifted to the floor's, the regulator closed to the same pull. Where no step at or over the floor makes the
        // pull (above the engine's top speed, where the game fades a long cutoff's) the table's own step stays and the pull is the notch's.
        internal static int Split(float notch, double mph, int planK, bool superheated, bool low, float maxMph, out float regulator)
        {
            regulator = float.IsNaN(notch) ? 0f : notch;
            float v = double.IsNaN(mph) ? 0f : (float)Math.Abs(mph);
            if (!(notch > ClosedNotch) || planK < GridMin) return planK;
            float target = notch * HookUp.PowerMultiplier(planK / 20f, v, maxMph);
            // The table's own step can sit under the floor (the ladder runs to 0.22 at 240 psi and over, the saturated
            // floor's step is 0.267): the lever then starts at the floor's step and the regulator closes to the same pull, never under it.
            int floorK = GridUp(Floor(v, superheated, low));
            for (int k = floorK; k < planK || (planK < floorK && k <= floorK); k++)
            {
                float m = HookUp.PowerMultiplier(k / 20f, v, maxMph);
                if (m > 0f && m >= target) { regulator = Math.Min(1f, target / m); return k; }
            }
            return planK;
        }

        // The regulator that makes the notch's pull at the reverser the engine has: notch x M(table) / M(set), never over full.
        internal static float Trim(float notch, double mph, int planK, float absReverser, float maxMph)
        {
            if (float.IsNaN(notch)) return 0f;
            float v = double.IsNaN(mph) ? 0f : (float)Math.Abs(mph);
            if (!(notch > ClosedNotch) || planK < GridMin) return notch;
            float set = HookUp.PowerMultiplier(Math.Abs(absReverser), v, maxMph), plan = HookUp.PowerMultiplier(planK / 20f, v, maxMph);
            if (!(set > 0f) || set == plan) return notch;   // at the table's own lever the notch is the regulator, to the bit
            return Math.Min(1f, notch * plan / set);
        }

        // The throttle's cost, at every cutoff. A part-open regulator costs steam per ihp-hour exp(K (1 - r)^2) at the
        // engine's own cutoff, r the regulator HELD AT ThrottleTested (0.60) and under it: below the lowest regulator the tests covered the
        // factor stays flat at its value there, it is not extrapolated (an earlier version held r to 0.25 and charged x2.09
        // saturated for light running, far past the data). Pull is linear in the regulator, so r is also the pull over the wide-open pull. The cylinder simulator finds light work costs about 20% more per ihp-hour
        // whichever lever does it, so a throttle that was free at the rule's floor under-charged it: the whole factor
        // is charged, and the Auto Engineer, driving by the rule (the floor cutoff, the regulator closed as the work needs), pays what the model says that
        // costs: not always the cheapest pair the model has (above 30 mph the model has no speed term for a part-closed regulator, LogicCheck RuleCost), and
        // not charged at all when Hook Up is off (Steam.AeGameWay).
        //  - saturated: K 1.3 [F/E], Illinois Bulletin 65 Table 7, B-1 No. 734 (1904, saturated, 21 x 30 in), five part-throttle tests
        //    against their full-throttle neighbours at 160 rpm: x1.15 (1.11 to 1.24, three tests) at cutoff 0.40, x1.05 at 0.30, x1.025
        //    at 0.26, with r 0.67, 0.83 and 0.91 inferred from the power (no chest pressure was printed; r good to 0.07, so K 0.8 to
        //    2.2); the fit reads the three within 1.4%. Grade C. The simulator fails these held-out tests (it puts the cost at 4 to 5%
        //    where they show 15%, and about 0 at cutoff 0.70), so the tests win and K stays flat.
        //  - superheated: K = 0.90 - 0.75 c [F], the simulator's fit over r 0.4 to 0.8 and 15 to 30 mph (within about
        //    0.1 of its table). No superheated throttle test exists to check it. The throttled engine's superheater
        //    delivers less superheat and its walls run cooler, which an ideal cycle does not carry (an earlier 0.15 + 0.075 / c was that
        //    cycle, [R], a least figure: the simulator reads 1.5 to 1.9 times it). Grade C.
        //  - RTested 0.60 [E]: the lowest regulator at which throttle and cutoff were separated by a test. Goss 1907 Table LXXV (p. 361,
        //    35% cutoff held, boiler 155 psi, dry pipe 93: r 0.60; the others 0.74, 0.92; one test, higher boiler pressure, "not clean");
        //    Illinois Bulletin 65 B1/H6a r about 0.67 inferred (0.64 to 0.69, no chest pressure printed). Goss's constant-pull tests reach
        //    r 0.25 but change cutoff with it, so they do not fix K at those r. Held flat: saturated x1.231 and superheated (c 0.25)
        //    x1.12 at the hold (x1.13 at 0.15 cutoff, 1.04 in full gear), whatever the regulator below. Grade C: one unclean Goss test, an
        //    inferred Illinois r. Same hold for both (the superheated K is the simulator's, grade C).
        // Drifting (regulator under 0.01, [G] the game uses no steam) and full regulator pay nothing. Starting is charged like
        // any running: the tonnage start's choice of cutoff is a choice of this cost, and the speed term already carries the slow
        // engine's fixed loss.
        internal const double ThrottleSat = 1.3, ThrottleSuperA = 0.90, ThrottleSuperB = 0.75, ThrottleTested = 0.60, DriftRegulator = 0.01;
        internal static double ThrottleK(double cutoff, bool superheated) =>
            superheated ? ThrottleSuperA - ThrottleSuperB * Math.Max(Burn.ShapeMinCutoff, Math.Min((double)HookUp.FullGear, double.IsNaN(cutoff) ? 1.0 : cutoff)) : ThrottleSat;

        internal static double Throttle(double regulator, double absReverser, bool superheated)
        {
            if (double.IsNaN(regulator) || double.IsNaN(absReverser)) return 1.0;
            if (!(regulator < 1.0) || regulator < DriftRegulator) return 1.0;
            double c = HookUp.ReverserToCutoff((float)Math.Abs(absReverser));
            if (!(c > 0.0)) return 1.0;
            double a = 1.0 - Math.Max(ThrottleTested, regulator);
            return Math.Exp(ThrottleK(c, superheated) * a * a);
        }
    }

    // The piston speed factor: the share of its pull a steam engine keeps at high piston speed. The game's own (TrainMath.PistonSpeedEfficiency)
    // is 1 up to 1,200 ft a minute, then a straight fall to 0.3 at 1,800 and never under 0.1, so an engine with 69 in. drivers and a 32 in. stroke loses 70 percent of its pull between 46 and 69 mph.
    // Period practice and the tests of period engines show a far gentler loss, so this mod puts its own result in the game's place (PistonHook):
    //   the common curve, for every engine: 1 up to 1,200 ft a minute, then 1 - 0.00025 x (speed - 1,200), never under 0.6 (0.90 at 1,600, 0.80 at 2,000). [E] The slope is a fit between two
    //     tests of piston valve engines: the PRR K4s No. 5341 on the Altoona plant, indicated hp held to 1,570 ft/min within 5 percent of its peak and 0.78 of it at 1,960 (a slope of 0.00033)
    //     (Railway Age, March 8 1941, pp. 405-410, Fig. 3, read off the graph), and the NYC L-3 Mohawk's drawbar hp curve, 0.85 of its peak at 1,950 (0.00023) (Railway Age, September 6 1941, pp. 377-379,
    //     Fig. 2, read off the graph); its road test made the most drawbar power at 58 mph, 1,413 ft/min (Railway Age, June 26 1943, p. 1250). Past 2,000 ft/min nothing is sourced, so the floor is a
    //     round figure, 0.6, that no stock engine reaches.
    //   the poppet valve curve, for an engine the data marks (engines.json "valves": "poppet"): 1 up to 1,500, then 1 - 0.0001 x (speed - 1,500), never under 0.6 (0.95 at 2,000). [E] The K4s No. 5399 with Franklin
    //     poppet valves made 4,267 indicated hp at 1,493 ft/min and 4,099 at 1,974, 96 percent of its peak (Railway Age, March 8 1941, pp. 405-410, Table IV).
    // The ALCO speed factor table of the period (Wood, Principles of Locomotive Operation and Train Control, 1916, Fig. 12) holds a superheated engine's indicated hp flat from 1,000 to 1,700 ft/min, and the
    // AAR's 1939 report took indicated hp as constant above 1,000 (Railway Age, April 22 1939, pp. 700-701), so neither curve is above what the period's own method gave.
    // The speed is worked as the game works it, in single precision, from the stroke and driver in inches, so an engine at or under 1,200 ft/min gets the game's own 1, bit for bit.
    internal static class Piston
    {
        internal const float Knee = 1200f, Slope = 0.00025f, Floor = 0.6f;               // [E] the common curve
        internal const float PoppetKnee = 1500f, PoppetSlope = 0.0001f, PoppetFloor = 0.6f;   // [E] the poppet valve curve
        internal const float GameKnee = 1200f, GameSpan = 600f, GameDrop = 0.7f, GameFloor = 0.1f;   // [G]
        internal const float SameInches = 0.001f;   // two engines' dimensions are the same engine's when each differs by less than this many inches (the game works every driver diameter the same way, a wheelset's metres at 39.37008 an inch)

        // ft a minute of both strokes of the piston, as the game works it: the stroke and the driver in feet, rpm from the speed, 2 x stroke x rpm
        internal static float Speed(float strokeIn, float driverIn, float mph)
        {
            float driverFt = driverIn / 12f;
            float strokeFt = strokeIn / 12f;
            float rpm = mph * 88f / ((float)Math.PI * driverFt);
            return 2f * strokeFt * rpm;
        }

        // the curve's factor at a piston speed: 1 up to its knee, a straight fall of its slope, never under its floor
        internal static float Factor(float pistonSpeed, bool poppet)
        {
            float knee = poppet ? PoppetKnee : Knee, slope = poppet ? PoppetSlope : Slope, floor = poppet ? PoppetFloor : Floor;
            if (pistonSpeed <= knee) return 1f;
            float f = 1f - slope * (pistonSpeed - knee);
            return f < floor ? floor : f;
        }

        // the game's own factor at a piston speed, worked here for the debug log and the gate's oracles
        internal static float GameFactor(float pistonSpeed)
        {
            if (pistonSpeed <= GameKnee) return 1f;
            float v = (pistonSpeed - GameKnee) / GameSpan;
            v = v < 0f ? 0f : (v > 1f ? 1f : v);
            float f = 1f - v * GameDrop;
            return f > GameFloor ? f : GameFloor;
        }

        // the result this mod puts in the game's place for an engine's dimensions at a speed: the curve of the engine's valves, or the game's own result when the speed is not a number
        internal static float Result(float strokeIn, float driverIn, float mph, bool poppet, float game)
        {
            float ps = Speed(strokeIn, driverIn, mph);
            return float.IsNaN(ps) ? game : Factor(ps, poppet);
        }

        // two sets of dimensions are one engine's
        internal static bool Same(float a, float b) => Math.Abs(a - b) < SameInches;
    }

    // THE MODERN ENGINE. The game's pull for a steam engine is its starting pull times a falloff that holds the power near what a boiler rule of 1916 gives (12 lb of steam a sq ft of heating
    // surface an hour at 23 lb an indicated hp-hour), times the reverser's multiplier, times the piston speed factor. For an engine of the late 1930s and 1940s that is about half of
    // what such engines made on test. An engine this mod's own table marks Modern (EngineSpec.Modern) gets instead, through one postfix on TrainMath.TractiveEffort (SuperHook):
    //   at the cutoff of most pull, the rated pull x (0.87 / 0.85) x r(piston speed), r the mean effective pressure over boiler pressure of a modern engine, never more than its design boiler carries
    //   and never less than the same engine unmarked. The falloff the game multiplies by its reverser multiplier is that figure over the best multiplier at the speed (so the cutoff of most pull lands on
    //   it and a shorter cutoff costs pull exactly as it does today), and the piston speed factor is 1 (the curve carries the piston speed).
    //   r: curve 3 of the speed factor figure in Railway Age, March 10 1928, p. 575 (Fig. 1, "high speed passenger locomotives when a Type E superheater and a feedwater heater is used"), read off the
    //   graph [E] at 15 points to 1,450 ft a minute. Past its end the indicated power is held (the period practice: Railway Age, April 22 1939, p. 700, "the indicated horsepower remains constant above a
    //   piston speed of 1,000 ft. per min") and falls with the common piston speed curve's slope counted from there (Piston). The 1940 NYC L-3 4-8-2, the B-65's near twin (25 1/2 x 30 in., 250 psi,
    //   69 in., 4,657 sq ft), made 4,120 drawbar hp at 58 mph on the road (Railway Age, June 26 1943, p. 1250); this rule gives that engine 4,166 [C].
    //   The design boiler: the K4s No. 5399 on the Altoona test plant evaporated 77,480 lb an hour (Railway Age, March 8 1941, pp. 405-410, Table IV) on 68.7 sq ft of grate and 3,686 sq ft of
    //   evaporating surface (Table I), at about 17,100 lb of coal an hour [E: Fig. 9, the top point]. Against this mod's evaporation curve at the same coal that is 1.13006 times as much steam [C], and
    //   21.02 lb a sq ft of evaporating surface. So a modern engine's fire may burn 249/150 of the Grate limit setting (17,100 / 68.7 = 249 lb a sq ft), each lb of coal makes 1.13006 times the steam
    //   (1.15 more with a feedwater heater: "increases the maximum evaporative capacity from 15 to 20 per cent on any boiler", Railway Age, March 10 1928, p. 579), never more than 21.02 lb a sq ft of
    //   evaporating surface, or the engine's own sourced figure where the table gives one. Its steam an indicated hp-hour is this mod's own rate x TypeERate (17.5 / 20.8 x 0.85 / 0.75; "20.8 lb. per horsepower-hour has been
    //   used universally" for the old engines; with a Type E superheater, 225 to 275 lb and large grates "a steam rate of 17 1/2 lb. per indicated horsepower including auxiliaries, can be safely used",
    //   Railway Age, March 10 1928, p. 576).
    // The pull's table is made once per marked engine size at each world load, from the game's definition and this mod's own table at the default grate limit (never a setting, a player's file or the
    // boiler's state), so every machine in a game works the same pull.
    internal static class SuperPower
    {
        // curve 3: piston speed ft a minute, and the mean effective pressure over boiler pressure there [E] (the figure's grid found by pixel on a 500 dpi scan)
        internal static readonly double[] CurvePs = { 0, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1100, 1200, 1300, 1400, 1450 };
        internal static readonly double[] CurveRatio = { 0.935, 0.915, 0.890, 0.855, 0.815, 0.775, 0.725, 0.680, 0.640, 0.600, 0.565, 0.530, 0.500, 0.475, 0.460 };
        internal const double CurveEnd = 1450.0;              // [E] the figure's last point
        internal const double RatedShare = 0.85;              // [G] the rated pull's share of boiler pressure
        internal const float TopAdd = 7f;                     // [G] the middle of the game's 5 to 9 mph over the driver's inches it draws each engine's top speed from
        internal const double CylShare = 0.985;               // [E] the cylinders' share of the design boiler's steam (its own loss of 0.20 lb a sq ft an hour and the pump and dynamo take the rest)
        // [P] the steam rate of a Type E engine over the old one's: 17.5 / 20.8 times 0.85 / 0.75, so that its product with the superheat saving is what it was (0.85 x 17.5 / 20.8 = 0.715
        // of a saturated engine's) and the modern engines' steam, coal, pull table and boiler gate do not move with the saving. Its anchor is the Lima A-1's road test: a Type E engine (240 psi,
        // 209 F, a feedwater heater) read 20.16 lb an indicated hp-hour excluding auxiliaries at 16.16 mph and 43.7 percent (Railway Age, September 12 1925, nine runs; this rate reads 0.92 to 1.09 of
        // them). The bare ratio 17.5 / 20.8 would count pressure twice (the 17.5 is a 225 to 275 psi figure and WSat already lowers the rate with pressure), which the old saving of 0.85 hid.
        internal const double TypeERate = 17.5 / 20.8 * 0.85 / 0.75;
        internal const double FiringModern = 249.0;           // [E] lb of coal a sq ft of grate an hour at the most the tested 1940 boiler made
        internal const double K4Evap = 77480.0, K4Grate = 68.7, K4EvapHs = 3686.0, K4Coal = 17100.0;   // [P] the K4s No. 5399's net evaporation, grate and evaporating surface; [E] its coal
        internal static readonly double EvapGain = K4Evap / Burn.MakingFor(K4Coal, K4Grate);         // [C] 1.13006: that boiler's steam over this mod's curve at the same coal and grate
        internal const double PerHs = K4Evap / K4EvapHs;      // [C] 21.0201 lb of steam a sq ft of evaporating surface an hour
        internal const double FwhGain = 1.15;                  // [P] a feedwater heater's gain, the lower figure
        internal static readonly double CapMult = FiringModern / Tuning.GrateCapDefault;   // the modern fire's limit over the setting's (1.66 at the default)
        internal const double BoilerFloor = 0.97, BoilerTop = 1.10;   // the design boiler over what the cylinders ask at their peak must sit here for a marked row (a gate holds it)

        // the curve at a piston speed: linear between its points; past its end the indicated power held (r x speed constant)
        internal static double Ratio(double ps)
        {
            if (double.IsNaN(ps) || ps <= 0.0) return CurveRatio[0];
            double x = ps < CurveEnd ? ps : CurveEnd;
            int i = 1;
            while (i < CurvePs.Length - 1 && x > CurvePs[i]) i++;
            double r = CurveRatio[i - 1] + (CurveRatio[i] - CurveRatio[i - 1]) * (x - CurvePs[i - 1]) / (CurvePs[i] - CurvePs[i - 1]);
            return ps <= CurveEnd ? r : r * CurveEnd / ps;
        }

        // the piston speed curve worked in double (the same knee, slope and floor as Piston's)
        private static double P(double ps, bool poppet)
        {
            double knee = poppet ? Piston.PoppetKnee : Piston.Knee, slope = poppet ? (double)Piston.PoppetSlope : Piston.Slope, floor = poppet ? Piston.PoppetFloor : Piston.Floor;
            return ps <= knee ? 1.0 : Math.Max(floor, 1.0 - slope * (ps - knee));
        }
        // past the curve's end its fall: the valves' piston speed curve counted from the end (piston valves 1 - 0.00025 (ps - 1,200) over its 0.9375 at 1,450; poppet valves are still flat there)
        internal static double Tail(double ps, bool poppet) => ps <= CurveEnd ? 1.0 : P(ps, poppet) / P(CurveEnd, poppet);

        // the cylinders' best-cutoff pull at the rim over the rated pull
        internal static double Cyl(double ps, bool poppet) => Burn.MachineEff / RatedShare * Ratio(ps) * Tail(ps, poppet);

        // the game's reverser multiplier at its best over every cutoff from 0.150 to 0.850 in steps of 0.001, and that cutoff (the first of a tie)
        internal static float Best(float mph, float topMph, out float cutoff)
        {
            float best = 0f; cutoff = HookUp.FullGear;
            for (int i = 0; i <= 700; i++)
            {
                float c = 0.15f + i * 0.001f;
                float m = HookUp.PowerMultiplierAt(c, mph, topMph);
                if (m > best) { best = m; cutoff = c; }
            }
            return best;
        }

        internal static double Gain(bool fwh) => fwh ? EvapGain * FwhGain : EvapGain;

        // The most steam a modern boiler makes, lb an hour, at a grate limit setting: the engine's own figure scaled by the setting when the table gives one, else the lesser of the fire's
        // (Gain x the evaporation curve at the setting x 249/150 on the grate) and the surface's (PerHs a sq ft of evaporating surface)
        internal static double SteamMax(double grate, double hs, bool fwh, double own, double grateCap)
        {
            if (own > 0) return own * grateCap / Tuning.GrateCapDefault;
            double fire = grate > 0 ? Gain(fwh) * Burn.MakingFor(grateCap * CapMult * grate, grate) : 0.0;
            return hs > 0 ? Math.Min(fire, PerHs * hs) : fire;
        }

        // The design boiler of a shipped row (lb an hour at the default grate limit): its grate (the row's, or the estimate from its evaporating surface, else the definition's total) and the most
        // steam of the modern boiler there. Two cylinders, as the game's rating has them.
        internal static double Design(EngineSpec row, double bore, double stroke, double psi, double driver, double totalHs, out double grate, out string from)
        {
            double te0 = Burn.Te0(bore, stroke, psi, driver);
            double swept = Burn.SweptCuFt(bore, stroke, psi, psi);
            double hs = row.Hs > 0 ? row.Hs : Burn.HsOrEstimate(totalHs, te0);
            grate = Burn.GrateFor(row.Grate, row.Hs, te0, totalHs, swept, psi, Burn.ShareOn(row), out from);
            return SteamMax(grate, hs, row.Fwh == true, row.SteamLbH, Tuning.GrateCapDefault);
        }

        // The pull table of one marked size: per half mph from 0 to 110 (the rollout's own rows), the falloff the game's TractiveEffort gives in its place, over the rated pull: the lesser of the
        // cylinders' curve and the design boiler (`steam` lb an hour at full pressure: 375 x 0.87 x CylShare x steam over this mod's Type E rate at the best cutoff x mph x the rated pull), over the
        // best reverser multiplier at that speed for the engine's middle top speed. `ask` is what the cylinders draw at their peak (lb an hour, at the best cutoff, with the pump and the dynamo).
        internal static float[] Table(double te0, float strokeIn, float driverIn, double pmax, bool superheated, bool poppet, double steam, out double ask)
        {
            var t = new float[HookUp.TableRows];
            ask = 0.0;
            float top = driverIn + TopAdd;
            for (int i = 0; i < t.Length; i++)
            {
                float mph = i * HookUp.TableStepMph;
                double ps = Piston.Speed(strokeIn, driverIn, mph);
                float m = Best(mph, top, out float c);
                double w = Burn.PerIhp(pmax, superheated, c, mph, 1.0) * TypeERate;
                double cyl = Cyl(ps, poppet);
                double boil = mph > 0f && w > 0 && te0 > 0 ? Burn.HpLbfMph * Burn.MachineEff * CylShare * steam / (w * mph * te0) : double.PositiveInfinity;
                double env = Math.Min(cyl, boil);
                t[i] = m > 0f && !double.IsNaN(env) ? (float)(env / m) : 0f;
                double draw = te0 * env * mph / Burn.HpLbfMph / Burn.MachineEff * w;
                if (draw > ask) ask = draw;
            }
            ask += Burn.PumpSteamLbH + Burn.DynamoSteamLbH;
            return t;
        }

        // the table's figure at a speed, by a straight step between its rows (the last row past its end; 0 for a speed that is not a number)
        internal static float At(float[] t, float mph)
        {
            if (t == null || t.Length == 0 || !(mph >= 0f)) return 0f;
            float x = mph / HookUp.TableStepMph;
            if (!(x < t.Length - 1)) return t[t.Length - 1];
            int i = (int)x;
            return t[i] + (t[i + 1] - t[i]) * (x - i);
        }

        // what the postfix puts in the game's place: the engine's own result times the piston factor it would have unmarked, or the rated pull at the call's pressure times the table, the greater
        internal static float Pull(float game, float ownFactor, float ratedPull, float[] t, float mph)
        {
            float own = game * ownFactor;
            float marked = ratedPull * At(t, mph);
            return marked > own ? marked : own;
        }

        // the game's own falloff, worked here for the debug log: the rated pull over (1 + (v / vp)^4)^0.25, vp = 375 x (surface x 12 x 0.87 / 23) / rated pull
        internal static double GameFalloff(double te0, double hs, double mph)
        {
            if (!(te0 > 0)) return 0.0;
            if (mph < 0.001) return te0;
            double vp = hs > 0 ? Burn.HpLbfMph * (hs * 12.0 * 0.87 / 23.0) / te0 : 15.0;
            if (!(vp > 0.1)) vp = 15.0;
            return te0 / Math.Pow(1.0 + Math.Pow(mph / vp, 4.0), 0.25);
        }
    }

    // THE EXPRESS ENGINE. A fast passenger engine of the 1920s and 1930s sits between the game's 1916 boiler rule and the modern engine (SuperPower): big cylinders, piston valves, a
    // Type A superheater, a hand-sized grate. An engine this mod's own table marks Express (EngineSpec.Express) gets, through the same postfix as a modern one (SuperHook), a pull curve read from
    // the tested engine of that kind and capped by the engine's OWN boiler. Its steam an indicated hp-hour stays the plain rate and nothing of the modern boiler's evaporation or fire is used; a row that gives its own steam figure (SteamLbH) gets Boiler.Expressify: a feedwater heater's gain on the plain curve and the fire's limit raised only as far as that figure needs (ExpressPower.FireMult).
    //   The cylinders: the Pennsylvania K4s No. 5341 (27 x 28 in., 80 in. drivers, 205 psi, piston valves, the 1914 design) on the Altoona test plant in 1937, at a uniform 70,000 lb of steam
    //   an hour (Railway Age, March 8 1941, pp. 405-410, Fig. 3), indicated horsepower READ OFF THE GRAPH BY EYE [E] at 20 to 100 mph. Each reading is turned into the indicated pull over the
    //   K4s's rated pull at its piston speed [C], and a marked engine takes that share of its own rated pull at the same piston speed (so its own stroke and drivers set the speed).
    //   The figure's line under about 25 mph is dashed (no test), so under the first reading the share is held (it only matters under the join below: there the engine's own unmarked pull is the greater and stands, Pull's max).
    //   THE JOIN (an ESTIMATE, a smooth join and not a reading): the K4s's graph is dashed under 25 mph, so from 215 ft a minute of piston (10 mph on the P-48) to the K4s's piston speed at 25 mph
    //   (490 ft a minute, 22.76 mph on the P-48) the pull is one cubic Hermite curve in speed between the engine's OWN unmarked rim pull at the cutoff of most pull and its slope at the low end (the
    //   game's falloff on the definition's total heating surface, SuperPower.GameFalloff, times the best reverser multiplier; the piston factor there is 1) and the curve below at the high end and its
    //   slope. Without it the held share made a corner and a flat at 16 to 18 mph. It is made in piston speed, so it holds for any marked size; never over the boiler's term; above it every number is
    //   the curve's and the boiler's alone, bit for bit as 1.9.4.
    //   Past the last reading (1,961 ft a minute) the indicated power is held and falls with the piston valves' curve counted from there, as the modern curve's tail does.
    //   The boiler: the engine's own most steam at the default grate limit (the row's SteamLbH where it gives one, else the plain boiler's, Boiler.Derive), less what the air pump, the dynamo and its own standing loss take, over this mod's
    //   own steam rate at the cutoff of most pull. So a marked engine is never asked for more steam than its own fire makes, and the curve replaces the game's ceiling of 0.454 hp a sq ft of
    //   heating surface only for a marked engine, never to less than the same engine unmarked.
    // The table is made once per marked size at each world load from the definition and this mod's own row (never a setting or a player's file), as the modern one is.
    internal static class ExpressPower
    {
        internal const double K4Bore = 27.0, K4Stroke = 28.0, K4Driver = 80.0, K4Psi = 205.0;   // [P] Table I of the same article
        // [E] Fig. 3, the piston valve engine at 70,000 lb of steam an hour: mph and indicated hp
        internal static readonly double[] K4Mph = { 20, 30, 40, 50, 60, 70, 80, 90, 100 };
        internal static readonly double[] K4Ihp = { 2000, 2700, 3150, 3380, 3500, 3520, 3350, 3100, 2750 };
        internal const double LossPerHs = 0.20;                // [E] lb of steam a sq ft of heating surface an hour the boiler's own standing loss takes (SuperPower.CylShare's figure)
        internal const double JoinFromPs = 215.0;              // [E] (ESTIMATE) the join's low end, ft a minute of piston: 10 mph on the P-48
        internal const double JoinK4Mph = 25.0;                // [E] the K4s's graph is dashed (no test) under this speed; the join's high end is its piston speed
        internal static readonly double JoinToPs = 2.0 * (K4Stroke / 12.0) * (JoinK4Mph * 88.0 / (Math.PI * K4Driver / 12.0));   // 490.2 ft a minute
        private const double JoinStepMph = 0.25;               // the half step the join's two slopes are taken over (central differences)
        // [C] the readings as piston speed (ft a minute) and the indicated pull over the rated pull there
        internal static readonly double[] CurvePs = MakePs();
        internal static readonly double[] CurveShare = MakeShare();

        private static double[] MakePs()
        {
            var a = new double[K4Mph.Length];
            for (int i = 0; i < a.Length; i++) a[i] = 2.0 * (K4Stroke / 12.0) * (K4Mph[i] * 88.0 / (Math.PI * K4Driver / 12.0));
            return a;
        }
        private static double[] MakeShare()
        {
            double rated = SuperPower.RatedShare * K4Psi * K4Bore * K4Bore * K4Stroke / K4Driver;
            var a = new double[K4Mph.Length];
            for (int i = 0; i < a.Length; i++) a[i] = K4Ihp[i] * Burn.HpLbfMph / K4Mph[i] / rated;
            return a;
        }

        // the indicated pull over the rated pull at a piston speed: the first reading's share under it, straight lines between readings, past the last the indicated power held (share x speed
        // constant) times the piston valves' fall counted from there
        internal static double Share(double ps)
        {
            int n = CurvePs.Length;
            if (double.IsNaN(ps) || ps <= CurvePs[0]) return CurveShare[0];
            if (ps >= CurvePs[n - 1]) return CurveShare[n - 1] * CurvePs[n - 1] / ps * Valve(ps) / Valve(CurvePs[n - 1]);
            int i = 1;
            while (i < n - 1 && ps > CurvePs[i]) i++;
            return CurveShare[i - 1] + (CurveShare[i] - CurveShare[i - 1]) * (ps - CurvePs[i - 1]) / (CurvePs[i] - CurvePs[i - 1]);
        }
        // the piston valves' common curve in double (Piston.Factor's knee, slope and floor)
        private static double Valve(double ps) => ps <= Piston.Knee ? 1.0 : Math.Max(Piston.Floor, 1.0 - (double)Piston.Slope * (ps - Piston.Knee));

        // the cylinders' pull at the rim over the rated pull
        internal static double Cyl(double ps) => Burn.MachineEff * Share(ps);

        // The fire's limit an Express boiler with its own steam figure needs, over the Grate limit setting: the burn (lb of coal a sq ft of grate an hour) whose evaporation, at the boiler's gain, makes
        // `steam` (lb an hour at the default setting), over the default setting. Worked from the row's figures through the evaporation curve (Burn.CoalForMaking is MakingFor's inverse), so no
        // number is typed here; an engine that needs no more than the setting is not held under it.
        internal static double FireMult(double steam, double gain, double grate)
        {
            if (!(steam > 0) || !(grate > 0) || !(gain > 0)) return 1.0;
            double burn = Burn.CoalForMaking(steam / gain, grate) / grate;
            return Math.Max(1.0, burn / Tuning.GrateCapDefault);
        }

        // The design boiler of a marked row (lb of steam an hour at the default grate limit): the row's own figure where it gives one (SteamLbH, 1.9.4), else the plain boiler's most steam on its
        // grate (the row's, or the estimate as the live boiler makes it)
        internal static double Design(EngineSpec row, double bore, double stroke, double psi, double driver, double totalHs, out double grate, out double hs)
        {
            double te0 = Burn.Te0(bore, stroke, psi, driver);
            double swept = Burn.SweptCuFt(bore, stroke, psi, psi);
            hs = row.Hs > 0 ? row.Hs : Burn.HsOrEstimate(totalHs, te0);
            grate = Burn.GrateFor(row.Grate, row.Hs, te0, totalHs, swept, psi, Burn.ShareOn(row), out string _);
            if (row.SteamLbH > 0) return row.SteamLbH;
            return grate > 0 ? Burn.MakingFor(Tuning.GrateCapDefault * grate, grate) : 0.0;
        }

        // the steam of the design boiler the cylinders get: what is left when the air pump, the dynamo and the boiler's own loss have theirs
        internal static double CylSteam(double steam, double hs) => Math.Max(0.0, steam - Burn.PumpSteamLbH - Burn.DynamoSteamLbH - LossPerHs * Math.Max(0.0, hs));

        // the boiler's pull at the rim over the rated pull at a speed and the cutoff of most pull: 375 x 0.87 x the cylinders' steam over this mod's own rate x mph x the rated pull
        internal static double Boil(double te0, double pmax, bool superheated, double cutoff, double mph, double cylSteam)
        {
            double w = Burn.PerIhp(pmax, superheated, cutoff, mph, 1.0);
            return mph > 0 && w > 0 && te0 > 0 ? Burn.HpLbfMph * Burn.MachineEff * cylSteam / (w * mph * te0) : double.PositiveInfinity;
        }

        // the speed (mph) of a piston speed (ft a minute) on an engine's stroke and drivers: Piston.Speed turned round
        internal static double JoinMph(double ps, double strokeIn, double driverIn) => ps * Math.PI * (driverIn / 12.0) / (2.0 * (strokeIn / 12.0) * 88.0);

        // the engine's own unmarked rim pull at the cutoff of most pull over the rated pull, at a speed: the game's falloff on the definition's total heating surface (the piston factor is 1 under 1,200 ft a minute) times the best reverser multiplier
        internal static double OwnShare(double te0, double totalHs, double mph, float top) => SuperPower.GameFalloff(te0, totalHs, mph) * SuperPower.Best((float)mph, top, out float _) / te0;

        // the curve's own envelope at a speed (the lesser of the cylinders' term and the boiler's), as the table has it outside the join
        private static double Envelope(double te0, float strokeIn, float driverIn, double pmax, bool superheated, double cs, double mph, float top)
        {
            double ps = Piston.Speed(strokeIn, driverIn, (float)mph);
            SuperPower.Best((float)mph, top, out float c);
            return Math.Min(Cyl(ps), Boil(te0, pmax, superheated, c, mph, cs));
        }

        // a cubic Hermite curve from (v0, e0) with slope d0 to (v1, e1) with slope d1 (slopes per mph)
        internal static double Hermite(double v, double v0, double v1, double e0, double e1, double d0, double d1)
        {
            double L = v1 - v0, s = (v - v0) / L, s2 = s * s, s3 = s2 * s;
            return (2.0 * s3 - 3.0 * s2 + 1.0) * e0 + (s3 - 2.0 * s2 + s) * L * d0 + (-2.0 * s3 + 3.0 * s2) * e1 + (s3 - s2) * L * d1;
        }

        // The pull table of one marked size, in the shape of SuperPower.Table (per half mph from 0 to 110, the falloff the game's TractiveEffort gives in its place over the rated pull, over the
        // best reverser multiplier at that speed): the lesser of the cylinders' curve and the engine's own boiler. `ask` is the most the cylinders draw (lb an hour, with the pump and the dynamo).
        internal static float[] Table(double te0, float strokeIn, float driverIn, double pmax, bool superheated, double steam, double hs, double totalHs, out double ask)
        {
            var t = new float[HookUp.TableRows];
            ask = 0.0;
            float top = driverIn + SuperPower.TopAdd;
            double cs = CylSteam(steam, hs);
            // the join: its two ends in speed, and its Hermite terms (v0, v1, the values and the slopes per mph); none when the definition gives no surface or pull to work the game's own falloff with
            double v0 = JoinMph(JoinFromPs, strokeIn, driverIn), v1 = JoinMph(JoinToPs, strokeIn, driverIn), e0 = 0.0, e1 = 0.0, d0 = 0.0, d1 = 0.0;
            bool join = te0 > 0.0 && totalHs > 0.0 && v1 > v0 && v0 > 0.0;
            if (join)
            {
                Func<double, double> own = v => OwnShare(te0, totalHs, v, top);
                Func<double, double> env = v => Envelope(te0, strokeIn, driverIn, pmax, superheated, cs, v, top);
                e0 = own(v0); d0 = (own(v0 + JoinStepMph) - own(v0 - JoinStepMph)) / (2.0 * JoinStepMph);
                e1 = env(v1); d1 = (env(v1 + JoinStepMph) - env(v1 - JoinStepMph)) / (2.0 * JoinStepMph);
            }
            for (int i = 0; i < t.Length; i++)
            {
                float mph = i * HookUp.TableStepMph;
                double ps = Piston.Speed(strokeIn, driverIn, mph);
                float m = SuperPower.Best(mph, top, out float c);
                double env = Math.Min(Cyl(ps), Boil(te0, pmax, superheated, c, mph, cs));
                if (join && mph >= v0 && mph < v1) env = Math.Min(Hermite(mph, v0, v1, e0, e1, d0, d1), Boil(te0, pmax, superheated, c, mph, cs));
                t[i] = m > 0f && !double.IsNaN(env) ? (float)(env / m) : 0f;   // over the best multiplier: the live engine at the cutoff of most pull lands on the envelope
                double draw = te0 * env * mph / Burn.HpLbfMph / Burn.MachineEff * Burn.PerIhp(pmax, superheated, c, mph, 1.0);
                if (draw > ask) ask = draw;
            }
            ask += Burn.PumpSteamLbH + Burn.DynamoSteamLbH;
            return t;
        }
    }

    // The trailing truck booster, the game-free half: a small two-cylinder engine on the trailing truck's rear axle, an option a player buys for one engine (BoosterHook).
    // Its pull is size x F(mph) x (boiler pressure over its most) x regulator, never over a quarter of the load on its axle (Limit), from 0 mph up to its cut-out speed.
    // F is the 1926 chart of a standard long cutoff booster on a 36 in. wheel at 250 psi (Railway Age 1926-06-14 p. 1783), READ OFF THE GRAPH BY EYE as a share of its pull at
    // a start: 1.00 at 0, 0.92 at 6, 0.77 at 12, 0.62 at 16, 0.50 at 20, 0.36 at 25 mph, straight lines between. The chart stops at 25 mph; from 25 to 35 mph the booster's
    // power is held (F = 0.36 x 25 / mph), an extension of the chart, not a reading. The speeds are the Franklin Type E's (Railway Age 1937-06-17): "may be cut in at any speed up
    // to 21 m.p.h. and may be operated up to a speed of 35 m.p.h.": it cuts in at 21 mph or less, stays in to 35 and is out above 35 (F is 0 there).
    // Its size and the load on its axle: the shipped table's figures, an engine with no sourced figure has no booster (Offered). A new engine goes in the table with its size, its axle
    // load and the source of both in a comment; there is no share or split to fall back on.
    // Its steam is REASONED, no printed rate was found: 30 lb an hour for each of its horsepower, the horsepower never taken under its figure at 6 mph (so a standing start
    // costs steam). At 400 hp that is 12,000 lb an hour.
    internal static class Booster
    {
        internal const double CutInMph = 21.0, CutOutMph = 35.0;   // the Type E's speeds
        internal const double HeldFromMph = 25.0;                   // the chart's last reading; its power is held from here to the cut-out
        internal const double AxleShare = 0.25;                     // the most of its axle's load it pulls before its wheels slip
        internal const double LbPerHpHour = 30.0;                   // its steam a horsepower an hour (reasoned)
        internal const double FloorMph = 6.0;                       // its horsepower is never taken under its figure at this speed
        internal const double StandMps = 0.01;                      // under this many meters a second backward is a stand (the game's still test)
        internal const double RegulatorOpen = 0.01;                 // a regulator over this is open
        internal const double ReverserForward = 0.1;                // a reverser at this or more is forward of center (SteamLocomotive.ReverserCenteredThreshold)
        // The price: one order of the same 2-8-4, 10 without a booster at $122,922 each and 5 with one at $130,722 each (Railway Age 1938-01-01 p. 51, "Typical Locomotive
        // Unit Prices"): 7,800 / 122,922 = 0.063455 of the engine's price.
        internal const double PriceShare = 7800.0 / 122922.0;
        internal const int PricePercentDefault = 100, PricePercentMin = 0, PricePercentMax = 300;
        private static readonly double[] ChartMph = { 0.0, 6.0, 12.0, 16.0, 20.0, 25.0 };
        private static readonly double[] ChartF = { 1.00, 0.92, 0.77, 0.62, 0.50, 0.36 };

        // F at a speed (either way): the chart, its held power to 35 mph, 0 above
        internal static double Factor(double mph)
        {
            if (double.IsNaN(mph)) return 0.0;
            mph = Math.Abs(mph);
            if (mph > CutOutMph) return 0.0;
            if (mph >= HeldFromMph) return ChartF[ChartF.Length - 1] * HeldFromMph / mph;
            for (int i = 1; i < ChartMph.Length; i++)
                if (mph <= ChartMph[i]) return ChartF[i - 1] + (ChartF[i] - ChartF[i - 1]) * (mph - ChartMph[i - 1]) / (ChartMph[i] - ChartMph[i - 1]);
            return 0.0;
        }

        internal static double Limit(double axleLb) => AxleShare * Math.Max(0.0, axleLb);

        private static double Clamp01(double x) => x > 0.0 ? (x < 1.0 ? x : 1.0) : 0.0;   // NaN reads 0

        // the pull (lb) at a speed, the boiler pressure over its most and the regulator, held to the axle's limit
        internal static double Pull(double size, double limit, double mph, double pressureShare, double regulator)
        {
            double p = Math.Max(0.0, size) * Factor(mph) * Clamp01(pressureShare) * Clamp01(regulator);
            double cap = Math.Max(0.0, limit);
            return p < cap ? p : cap;
        }

        // its steam, lb an hour, while it is cut in: 30 lb a horsepower an hour, the horsepower never under its figure at 6 mph
        internal static double SteamLbH(double size, double limit, double mph, double pressureShare, double regulator)
        {
            double v = double.IsNaN(mph) ? 0.0 : Math.Abs(mph);
            double hp = Pull(size, limit, v, pressureShare, regulator) * v / Burn.HpLbfMph;
            double floor = Pull(size, limit, FloorMph, pressureShare, regulator) * FloorMph / Burn.HpLbfMph;
            return LbPerHpHour * (hp > floor ? hp : floor);
        }

        // Cut in or out after this look. `was`: cut in at the last look; `known`: there was a last look. The engine moving forward or standing (signedMps, the car's own
        // velocity, positive the way a forward reverser pulls), the regulator open and the reverser forward of center: in at 21 mph or under, held in to 35, out above 35.
        // Out by any other way between 21 and 35 mph (the regulator shut, the reverser to center) it stays out until the engine is under 21 again. Never backward.
        // A first look between 21 and 35 mph (a save loaded, a player joining, the booster just bought) takes it as in: every machine that has no last look decides the same.
        internal static bool Next(bool was, bool known, double signedMps, double regulator, double reverser)
        {
            if (!(signedMps > -StandMps) || !(regulator > RegulatorOpen) || !(reverser >= ReverserForward)) return false;
            double mph = signedMps * 2.23694;
            if (mph > CutOutMph) return false;
            if (mph <= CutInMph) return true;
            return known ? was : true;
        }

        // A steam engine with a trailing truck and not articulated: a wheelset behind the main driver (the game's wheelsets run front to rear) smaller than it.
        internal static bool Eligible(bool articulated, float[] diameters, int mainDriver)
        {
            if (articulated || diameters == null || mainDriver < 0 || mainDriver >= diameters.Length) return false;
            float d = diameters[mainDriver];
            for (int i = mainDriver + 1; i < diameters.Length; i++) if (diameters[i] > 0f && diameters[i] < d) return true;
            return false;
        }

        // Whether an engine is offered one: it has a trailing truck (Eligible) and the shipped table gives both its sourced size and its sourced axle load (lb, over 0; NaN is not given).
        internal static bool Offered(bool articulated, float[] diameters, int mainDriver, double tableLb, double tableAxleLb) =>
            tableLb > 0 && tableAxleLb > 0 && Eligible(articulated, diameters, mainDriver);

        // the price: the period share of the engine's price, scaled by the setting (percent, 0 is free), in whole $50
        internal static int Price(int enginePrice, int percent)
        {
            int pct = Math.Max(PricePercentMin, Math.Min(PricePercentMax, percent));
            double v = PriceShare * Math.Max(0, enginePrice) * pct / 100.0;
            return (int)(Math.Round(v / 50.0, MidpointRounding.AwayFromZero) * 50.0);
        }

        internal static string Memo(string car) => "Booster: " + car;
    }

    // One engine's boiler data beyond the game's definition (a mod pack needs to give nothing). NaN: not given, so the mod's
    // estimate stands (the grate fitted to 41 real classes, water, steel and loss per sq ft of heating surface).
    internal struct EngineSpec
    {
        internal double Grate, Hs, Water, Steel, Ua;   // sq ft, sq ft, lb, lb, BTU/h F
        internal bool? Sh;                             // superheated (engines.json): null is not given
        internal bool? Cp;                             // compound (engines.json): null is not given (the definition's own articulation type then)
        internal int Firing;                           // firing (engines.json): 0 not given, 1 hand-fired, 2 stoker-fed (SteamSmokeModel.Fed)
        internal int[] Cyl;                            // cylinders (engines.json): null is not given (the game's two); else one count a set, Burn.CylOf
        internal string Fuel;                          // fuel (engines.json): the load id an oil engine burns (Oil.Known); null is not given, the coal the game gives
        internal double Eff;                           // fuelEfficiency (engines.json): the oil's heat use against the coal fit's, Oil.EffMin to Oil.EffMax; NaN is not given (Oil.Efficiency)
        internal double Share;                         // fuelOnDrivers (engines.json): the part of the coal and water burned off that rode on the drivers, 0 to 1; NaN is not given (Burn.DefaultShare)
        internal int Valves;                           // valves: 0 not given, 1 piston valves (the common curve), 2 poppet valves (Piston.PoppetKnee). Changes the pull, so only this mod's own table sets it (EngineData.For)
        internal bool? Modern;                         // modern: true marks an engine of the late 1930s and 1940s, its pull curve and boiler (SuperPower); null is not given. This mod's own table only
        internal bool? Express;                        // express: true marks a fast passenger engine of the 1920s and 1930s, its pull curve (ExpressPower); its boiler is its own (a steam figure of its own makes it Boiler.Expressify). null is not given. This mod's own table only; Modern wins where a row has both
        internal bool? Fwh;                            // feedwater heater (SuperPower.FwhGain): null is not given. This mod's own table only
        internal double SteamLbH;                      // the engine's own sourced most steam, lb an hour at the default grate limit (SuperPower.SteamMax); NaN is not given. This mod's own table only
        internal bool Stock;                           // a row of the 23 stock engines (EngineTable.Build); their grate estimate from the total is not taken down by the superheater's share (Burn.ShareOn)
        internal bool? AirPump, Dynamo;                // airPump, dynamo (engines.json): false draws no steam for that auxiliary, an engine on charged air tanks and a battery; null is not given (true, today's draw)
        internal bool? Fireless;                       // fireless (engines.json): true marks a fireless engine, its store numbers below; null is not given
        internal double TankPsi, TankCuFt, TankFill;   // tankPsi (the store's most, psig), tankCuFt (the tank's volume) and tankFill (the water's share of it, 0 to 1), engines.json; NaN is not given (Fireless's 4094 figures)
        internal double BoosterLb, BoosterAxleLb;      // a booster's starting pull and the load on its axle, lb (Booster.Offered, BoosterHook.Fit), both sourced or neither; NaN is not given. This mod's own table only
        internal static EngineSpec None => new EngineSpec { Grate = double.NaN, Hs = double.NaN, Water = double.NaN, Steel = double.NaN, Ua = double.NaN, Share = double.NaN, Eff = double.NaN, TankPsi = double.NaN, TankCuFt = double.NaN, TankFill = double.NaN, SteamLbH = double.NaN, BoosterLb = double.NaN, BoosterAxleLb = double.NaN };
        internal bool Any => Grate > 0 || Hs > 0 || Water > 0 || Steel >= 0 || Ua >= 0 || Sh.HasValue || Cp.HasValue || Firing != 0 || Cyl != null || Share >= 0 || Fuel != null || Eff > 0
                             || Valves != 0 || AirPump.HasValue || Dynamo.HasValue || Fireless.HasValue || TankPsi > 0 || TankCuFt > 0 || TankFill > 0 || Modern.HasValue || Express.HasValue || Fwh.HasValue || SteamLbH > 0 || BoosterLb > 0 || BoosterAxleLb > 0;

        // `over` wins field by field.
        internal static EngineSpec Merge(EngineSpec under, EngineSpec over) => new EngineSpec
        {
            Grate = over.Grate > 0 ? over.Grate : under.Grate, Hs = over.Hs > 0 ? over.Hs : under.Hs,
            Water = over.Water > 0 ? over.Water : under.Water, Steel = over.Steel >= 0 ? over.Steel : under.Steel,
            Ua = over.Ua >= 0 ? over.Ua : under.Ua,
            Sh = over.Sh ?? under.Sh, Cp = over.Cp ?? under.Cp, Firing = over.Firing != 0 ? over.Firing : under.Firing,
            Cyl = over.Cyl ?? under.Cyl, Valves = over.Valves != 0 ? over.Valves : under.Valves, Share = over.Share >= 0 ? over.Share : under.Share,
            Fuel = over.Fuel ?? under.Fuel, Eff = over.Eff > 0 ? over.Eff : under.Eff,
            Fireless = over.Fireless ?? under.Fireless, TankPsi = over.TankPsi > 0 ? over.TankPsi : under.TankPsi,
            TankCuFt = over.TankCuFt > 0 ? over.TankCuFt : under.TankCuFt, TankFill = over.TankFill > 0 ? over.TankFill : under.TankFill,
            AirPump = over.AirPump ?? under.AirPump, Dynamo = over.Dynamo ?? under.Dynamo,
            Modern = over.Modern ?? under.Modern, Express = over.Express ?? under.Express, Fwh = over.Fwh ?? under.Fwh, SteamLbH = over.SteamLbH > 0 ? over.SteamLbH : under.SteamLbH,
            BoosterLb = over.BoosterLb > 0 ? over.BoosterLb : under.BoosterLb, BoosterAxleLb = over.BoosterAxleLb > 0 ? over.BoosterAxleLb : under.BoosterAxleLb,
            Stock = over.Stock || under.Stock,
        };

        // The fields that change an engine's pull. Every machine in a game works the pull itself, so these come from this mod's own table alone, never a player's or a pack's
        // file (EngineData.For puts the table's back over a file's).
        internal static EngineSpec PullFrom(EngineSpec s, EngineSpec table)
        {
            s.Valves = table.Valves; s.Modern = table.Modern; s.Fwh = table.Fwh; s.SteamLbH = table.SteamLbH;
            s.Express = table.Express;
            s.BoosterLb = table.BoosterLb; s.BoosterAxleLb = table.BoosterAxleLb;
            return s;
        }

        // The data layers over the table row, lowest first: this mod's own shipped file for third-party engines (`shipped`), the packs' files (`pack`), the player's files (`player`). The pack layer
        // is in only when `packOn` (the setting "Engine data from mod packs"), the player's only when `playerOn`.
        internal static EngineSpec Over(EngineSpec shipped, EngineSpec pack, EngineSpec player, bool packOn, bool playerOn) =>
            Merge(Merge(shipped, packOn ? pack : None), playerOn ? player : None);

        // One engine from the rows of its stock engine (an oil twin's base; None for an engine that has none) and its own: the table rows, the stock's layers, then its own layers
        internal static EngineSpec Compose(EngineSpec tableStock, EngineSpec tableOwn, EngineSpec overStock, EngineSpec overOwn) =>
            Merge(Merge(Merge(tableStock, tableOwn), overStock), overOwn);

        // The engine as it runs (`live`: every layer the settings allow) with the fields of the pull from `design` (the table, the shipped file and the pack files with no player's file and whatever the
        // setting says: the same on every machine in a game). A player's engines.json and engines folder never reach the pull; a pack's file does.
        internal static EngineSpec Run(EngineSpec live, EngineSpec design) => PullFrom(live, design);
    }

    // The table this mod ships, by the game's definition id (Car.DefinitionInfo.Identifier): a sourced figure for an engine where one
    // exists, each marked with its source. engines.json and the Superheated toggle override it, field by field (EngineData.For,
    // Steam.Superheated); a row here with Sh false beats the name rule (Steam.DefaultSuperheat).
    //
    // The superheat table (a first pass): the 23
    // stock steam engines (AssetPacks ls-*), the 1920s-plus answer for every row, from the sources S1 to S7.
    // Tags: P a period page the dig read (title, year, page), P-sec a modern secondary that names its print source, P-weak a real source with
    // the number missing or the match by size alone, E an estimate from the class and the era (nothing found). The game's
    // totalHeatingSurface INCLUDES the superheater (D-46: 2896 = 2343 + 553), so where the dig has the prototype's evaporating surface it is
    // given here as Hs and RFU's steam-making, water, steel and loss use that part; every other engine keeps the game's total (the
    // superheater part is not known for them, and is a small share of an estimate that carries 11% rms already).
    // Superheated, all 1920s+: S-51, B-65, F-71, C-55, P-43, P-48, C-46 (as rebuilt), D-46, A-26 (as rebuilt), C-40 (lean yes).
    // Saturated: S-23, C-25, K-28T, K-35, P-18, T-17, T-21, T-22, G-16, G-24, G-25, A-23, L-27.
    internal static class EngineTable
    {
        internal static readonly Dictionary<string, EngineSpec> Shipped = Build();
        // Rows for engines a mod pack adds, named by their own id. Kept apart from the 23 stock rows above; nothing needs the engine to exist,
        // a row for an id the game never loads is never read. engines.json and the pack's own file still override it, field by field.
        internal static readonly Dictionary<string, EngineSpec> Mods = BuildMods();

        private static Dictionary<string, EngineSpec> BuildMods()
        {
            var t = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            // ashenmare/shay-poc: the private 80-ton three-truck Shay proof of concept, a clone of the K-28T (from the Lima
            // card of LA&SL 61: 3 cylinders 13.5 x 15, 200 psi, 36 in wheels, all wheels driven). A Shay's coal and water ride on the geared trucks, so the whole of
            // what burns off came off the drivers (share 1). Saturated. Grate 20 sq ft: [E] the dig's figure for small Shays (18 to 22, unsourced), a hair under the
            // 23.7 the estimate gives; the heating surface stays the definition's own.
            EngineSpec shay = EngineSpec.None;
            shay.Sh = false; shay.Cyl = new[] { 3 }; shay.Share = 1.0; shay.Grate = 20.0;
            t["ashenmare/shay-poc"] = shay;
            // ashenmare/ls-280-c55-oil: the private oil-fired C-55 proof of concept (a clone of rr/ls-280-c55, the same superheated boiler as its row above):
            // it burns the game's diesel, whose heat per gallon is Oil's. Nothing else of the coal engine's row changes.
            EngineSpec oil = EngineSpec.None;
            oil.Sh = true; oil.Fuel = "rr/diesel-fuel";
            t["ashenmare/ls-280-c55-oil"] = oil;
            return t;
        }

        private static Dictionary<string, EngineSpec> Build()
        {
            var t = new Dictionary<string, EngineSpec>(StringComparer.Ordinal);
            // id, superheated, evaporating heating surface sq ft (0: the game's total stands)
            Add(t, "rr/ls-080-s51", true, 0);        // S-51 0-8-0: P  USRA 0-8-0, 25x28, 175 psi, "Type A superheater" (RME Oct 1918 p.543, S1); matches the game row
            Add(t, "rr/ls-284-b65", true, 4654);     // B-65 2-8-4: P  L&N M-1, 25x32, 265 psi, superheater 1908 sq ft, evaporating 4,654 (RLHS scrapbook v5, S7; 4,654 + 1,908 = 6,562, the game's 6,579)
            Add(t, "rr/ls-2102-f71", true, 0);       // F-71 2-10-2: P  the Southern Ss, Baldwin 1917: superheater 1,341 sq ft (RME July 1917 p 383; RLHS Fig 100 scan); its grate is set below
            Add(t, "rr/ls-280-c55", true, 0);        // C-55 2-8-0: P  Lake Superior and Ishpeming SC-1, 26x30, 185 psi, 45-element superheater 844 sq ft (R&LE June 1916 p.188, S3)
            Add(t, "rr/ls-462-p43", true, 3824);     // P-43 4-6-2: P  USRA heavy Pacific, 27x28, 200 psi, superheater 887, total 3,824 (RME May 1919 p.235, S2; 3,824 + 887 = 4,711, the game's 4,688)
            Add(t, "rr/ls-462-p48", true, 3690);     // P-48 4-6-2: P  the Southern Ps-4, ALCO 1923-28 (the game's own tags say PS-4 and Southern): 27x28, 73 in., 200 psi, pull 47,500 (Railway Age, October 11 1924, the order, 299,000 lb; May 16 1925, table II). Its surface and grate are Fitt's, below
            Add(t, "rr/ls-280-c46", true, 0);        // C-46 2-8-0: P-sec  Southern Ks-1 as rebuilt 1917-21 with superheaters, 24x30, 190 psi (Wikipedia citing TIES vol 32, S4)
            Add(t, "rr/ls-2100-d46", true, 2343);    // D-46 2-10-0: P-sec  Great Western Ry 90, Baldwin 1924, 24x28, 190 psi, 2,343 evaporating + 553 superheater = the game's 2,896 (railarchive.net, S5)
            Add(t, "rr/ls-442-a26", true, 0);        // A-26 4-4-2: P-sec  Cotton Belt E-1, built saturated 1909, superheated in the mid-1920s rebuilds (american-rails.com, S6)
            Add(t, "rr/ls-480-c40", true, 0);        // C-40 4-8-0: E  no prototype found; 200 psi and 21x30 say a 1910s-plus build (lean yes)
            Add(t, "rr/ls-060-s23", false, 0);       // S-23 0-6-0: E  small 18x24 switcher (the C&NW 0-6-0s of the 1910s were superheated at 21x28, S1; this is an older, smaller design), lean no
            Add(t, "rr/ls-280-c25", false, 0);       // C-25 2-8-0: E  short-line Consolidation (MA&PA, forum list)
            Add(t, "rr/ls-282-k28t", false, 0);      // K-28T 2-8-2T: E  logging tank Mikado (Hammond Lumber 17)
            Add(t, "rr/ls-282-k35", false, 0);       // K-35 2-8-2: E  logging Mikado (Baldwin 90-ton catalogue)
            Add(t, "rr/ls-462-p18", false, 0);       // P-18 4-6-2: E  logging Pacific (Little River 110)
            Add(t, "rr/ls-460-t17", false, 0);       // T-17 4-6-0: E (strong)  an 1891 Rogers (Sierra 3) predates superheaters
            Add(t, "rr/ls-460-t21", false, 0);       // T-21 4-6-0: E  Illinois Central 382, c.1898-1900 Rogers
            Add(t, "rr/ls-460-t22", false, 0);       // T-22 4-6-0: E  no prototype named; lean no
            Add(t, "rr/ls-262-g16", false, 0);       // G-16 2-6-2: E  light short-line, 160 psi
            Add(t, "rr/ls-260-g24", false, 0);       // G-24 2-6-0: E  a Mogul, the 1880s-1900s type
            Add(t, "rr/ls-260-g25", false, 0);       // G-25 2-6-0: E  the same
            Add(t, "rr/ls-440-a23", false, 0);       // A-23 4-4-0: E  an American, a pre-1900 type
            Add(t, "rr/ls-2442-l27", false, 0);      // L-27 2-4-4-2: E  Baldwin 1909 small compound Mallet (Little River 126 / "Skookum"): superheat not stated anywhere found, taken saturated
            // The B-65 is the L&N M-1 of 1942-44 (Baldwin), a modern engine: its grate from the builder's sheet, 90.2 sq ft (RLHS Scrapbook Series 1 vol. 5, the L&N M-1 specification sheet,
            // the same sheet as its evaporating surface above), and the modern mark (SuperPower): a 265 psi design of the early 1940s with a Type E superheater (the sheet's "Superheating surface
            // (Type E)"). The sheet names no feedwater heater and no tested steam figure. The heater is SECONDARY: Locobase 49 (steamlocomotive.com, from the 1947 Locomotive Cyclopedia, Railway Age
            // 1949-09-10 and L&N's 1956 diagrams, none read by us) lists a Worthington Type 5 1/2 SA feedwater heater, so Fwh is set; no tested steam figure, so no SteamLbH.
            // A booster, when one is bought (Booster): 14,000 lb, the figure of the Lima batch of the same class (Nos. 1970-1991, "with Booster", the same sheet); the Baldwin batch the game's
            // engine matches had none. The load on its axle: the sheet's 127,400 lb on the trailing truck, split evenly over its two axles, 63,700 lb (the even split is reasoned).
            EngineSpec b65 = t["rr/ls-284-b65"];
            b65.Grate = 90.2; b65.Modern = true; b65.Fwh = true;
            // Only an engine with a sourced booster figure is in this table's booster columns: the B-65 is the one today.
            b65.BoosterLb = 14000.0; b65.BoosterAxleLb = 127400.0 / 2.0;
            t["rr/ls-284-b65"] = b65;
            // The F-71 is the Southern Ss, Baldwin 1917: grate 88 sq ft (RME July 1917 p 383; the same sheet as its superheater above). The estimate from the game's total surface, which counts the
            // superheater, gave 97.6; the surface stays the definition's own, and the pull and the pressure are not changed.
            EngineSpec f71 = t["rr/ls-2102-f71"];
            f71.Grate = 88.0;
            t["rr/ls-2102-f71"] = f71;
            // The P-48 is the Southern Ps-4, as the 1926 Richmond engines were (1393-1404, 6476-6482, 6688-6691): the game's default tender is their six-axle, 14,000 gallon one. [P] William C. Fitt, Southern Ps-4 Class Pacific Locomotive Drawings (Wildwood, 1973),
            // read in photographs of its pages 12-08: its table gives grate 70.5 sq ft and an evaporating surface of 3,689 (3,399 tubes and flues, 262 firebox, 28 arch tubes), and it reprints the Southern's
            // Specification E-103 of March 1 1926 (a Type A superheater, one 8-1/2 in. 120 cu ft air pump, an Elesco feedwater heater). The table here keeps 3,690 (the web pages' figure, 0.03 percent over).
            // The book prints no superheater surface; 905 sq ft is from web pages [S] and has no field here (the table takes a yes or no). The game's own 3,613 matches no figure found.
            // The Express mark (ExpressPower): a 1930s fast passenger Pacific with piston valves, the K4s's own size of cylinder, its pull the K4s No. 5341's test curve.
            // Fwh: the Elesco above [P]; every engine of the class had a heater of some make. The live boiler makes SuperPower.FwhGain more steam a lb of coal with it, nothing else changes.
            // SteamLbH [R]: REASONED from a sister engine's test, not a Ps-4 test. The K4s No. 5341 made 70,000 lb of steam an hour on 3,686 sq ft of evaporating surface (Railway Age 1941-03-08 pp 405-410,
            // Fig. 3, the plant at its test rate), 18.99 lb a sq ft; the Ps-4's 3,690 sq ft at that rate is 70,076 lb an hour.
            EngineSpec p48 = t["rr/ls-462-p48"];
            p48.Grate = 70.5; p48.Express = true; p48.Fwh = true;
            p48.SteamLbH = 70000.0 / 3686.0 * 3690.0;
            t["rr/ls-462-p48"] = p48;
            return t;
        }

        private static void Add(Dictionary<string, EngineSpec> t, string id, bool superheated, double evaporatingHs)
        {
            EngineSpec s = EngineSpec.None;
            s.Sh = superheated; s.Stock = true;
            if (evaporatingHs > 0) s.Hs = evaporatingHs;
            t[id] = s;
        }
    }

    // Reading a 0.1.x save (fire saved as the pressure at a time, a rise rate, and the 0.1.x curve): the pressure it would read
    // now on the old curve, so the store starts at that pressure's temperature. The old curve, kept for this alone: rising in
    // a straight line at u psi an hour to the target, or decaying toward it with a 4 hour time constant.
    internal static class Legacy
    {
        internal static double Pressure(FireMode mode, double p0, double t0, double u, double now, double pmax)
        {
            if (!(pmax > 0)) return 0;
            double target = mode == FireMode.Hot ? pmax : (mode == FireMode.Banked ? Fire.BankFraction * pmax : 0.0);
            p0 = Math.Max(0.0, Math.Min(pmax, double.IsNaN(p0) ? pmax : p0));
            double h = Math.Max(0.0, now - t0) / 3600.0;
            if (double.IsNaN(h) || double.IsInfinity(h)) h = 0;
            if (p0 < target) return u > 0 ? Math.Min(target, p0 + u * h) : p0;
            return target + (p0 - target) * Math.Exp(-h / TauHours);
        }

        internal const double TauHours = 4.0; // the old curve's time constant, in game hours
        internal const double MaxCoolSeconds = 30.0 * 86400.0;   // a cold boiler is at the air's temperature long before this

        // An Out engine of a 0.1.x save that reads no pressure (under 0.05 psi) now: 212 F at the moment its old curve read
        // none (p0 e^(-h/4) = 0.05; at the save's own time when it was already under), cooled to now by the boiler's own
        // model (no fire, no steam drawn). Continuous with the pressure's temperature before that moment.
        internal static double OutColdT(Boiler b, double p0, double saved, double now, double pmax)
        {
            p0 = Math.Max(0.0, Math.Min(pmax, double.IsNaN(p0) ? pmax : p0));
            double none = p0 > 0.05 ? saved + TauHours * Math.Log(p0 / 0.05) * 3600.0 : saved;
            double secs = Math.Min(MaxCoolSeconds, Math.Max(0.0, now - none));
            if (double.IsNaN(secs)) secs = 0.0;
            var st = new BoilerState { Mode = FireMode.Out, T = 212.0, Water = b.Mw };
            Balance.Step(b, ref st, new BalanceIn(), secs);
            return st.T;
        }
    }

    // An empty tender: with no water the fire is dropped at once (relight to run); with
    // no coal the firebed burns down to Out over about 30 game minutes ([E]), meanwhile the boiler
    // holds its heat but makes nothing (any steam used comes from its store, Balance), then it cools. A refill
    // before then keeps the fire. The time the coal ran out is saved, so a Sleep goes Out at the right moment.
    internal enum TenderAct { None, MarkDry, ClearDry, OutNow, OutAtDryEnd }
    internal static class Tender
    {
        internal const double DryFireSeconds = 1800.0;
        internal static TenderAct Decide(bool hasCoal, bool hasWater, FireMode mode, double dryT, double now)
        {
            bool marked = !double.IsNaN(dryT);
            if (mode == FireMode.Out) return marked ? TenderAct.ClearDry : TenderAct.None;
            if (!hasWater) return TenderAct.OutNow;
            if (hasCoal) return marked ? TenderAct.ClearDry : TenderAct.None;
            if (!marked) return TenderAct.MarkDry;
            return now >= dryT + DryFireSeconds ? TenderAct.OutAtDryEnd : TenderAct.None;
        }
    }

    // The rolling average behind "left": the fuel in the tender sampled about once a game minute, the span the last game
    // hour. A refill (either quantity rises) starts it over. Too short a span (under 5 game minutes) gives no figure.
    internal sealed class Rolling
    {
        private struct Sample { internal double T, Coal, Water, Burnt; }   // Burnt: the coal the fire burned since the first Add, lb
        private readonly List<Sample> _s = new List<Sample>();
        private Sample _now;
        private bool _has;
        internal const double SampleEvery = 60.0, Span = 3600.0, MinSpan = 300.0;

        internal void Clear() { _s.Clear(); _has = false; }

        // coalPerH: the coal the fire burns now, lb an hour: the tender's fall alone reads 0 while a thicker bed feeds a lighter fire, so
        // "left" takes the larger of the tender's fall and the burn, over the same window.
        internal void Add(double t, double coal, double water, double coalPerH = 0.0)
        {
            double burnt = _has ? _now.Burnt + Math.Max(0.0, coalPerH) * Math.Max(0.0, Math.Min(t - _now.T, Span)) / 3600.0 : 0.0;
            if (_has && (t < _now.T - 1.0 || coal > _now.Coal + 0.5 || water > _now.Water + 0.5)) _s.Clear();
            _now = new Sample { T = t, Coal = coal, Water = water, Burnt = burnt };
            _has = true;
            if (_s.Count == 0 || t - _s[_s.Count - 1].T >= SampleEvery) _s.Add(_now);
            // keep one sample at or before the span's start, so the window covers the whole hour
            while (_s.Count > 1 && _s[1].T <= t - Span) _s.RemoveAt(0);
        }

        // Per hour, over the window. False when there isn't 5 minutes of history yet.
        internal bool Rate(out double coalPerH, out double waterPerH)
        {
            coalPerH = waterPerH = 0;
            if (!_has || _s.Count == 0) return false;
            Sample o = _s[0];
            double span = _now.T - o.T;
            if (span < MinSpan) return false;
            coalPerH = Math.Max(0.0, Math.Max(o.Coal - _now.Coal, _now.Burnt - o.Burnt) / span * 3600.0);
            waterPerH = Math.Max(0.0, (o.Water - _now.Water) / span * 3600.0);
            return true;
        }

        // The run time follows a sudden change in use. The recent rate is read from the same samples: from the newest one at least
        // RecentMinutes back to now (the samples are a game minute apart, so the span is five to about six minutes, and the rate is
        // worked over the span actually used). False when no sample is that far back: under five minutes of history, as Rate. These two
        // constants are the one place the rule's numbers live (Logic.cs, because Text.FuelRow, which tools/alloc and LogicCheck compile
        // alone, applies it as well as the Engine House window).
        internal const double RecentMinutes = 5.0, RecentRatio = 2.0;
        internal bool Recent(out double coalPerH, out double waterPerH)
        {
            coalPerH = waterPerH = 0;
            if (!_has) return false;
            for (int i = _s.Count - 1; i >= 0; i--)
            {
                Sample o = _s[i];
                double span = _now.T - o.T;
                if (span < RecentMinutes * 60.0) continue;
                coalPerH = Math.Max(0.0, Math.Max(_now.Burnt - o.Burnt, o.Coal - _now.Coal) / span * 3600.0);
                waterPerH = Math.Max(0.0, (o.Water - _now.Water) / span * 3600.0);
                return true;
            }
            return false;
        }

        // The rate the run time uses: the recent one when it is more than double or less than half the hour's, else the hour's.
        // usedRecent says which. The caller has the hour's figure (Rate gave one) and, if it can, the recent one.
        internal static double Pick(double hourPerH, bool haveRecent, double recentPerH, out bool usedRecent)
        {
            usedRecent = haveRecent && (recentPerH > RecentRatio * hourPerH || recentPerH < hourPerH / RecentRatio);
            return usedRecent ? recentPerH : hourPerH;
        }
    }

    // Fuel taken from the tender is added up here and written when it reaches a whole step, so a tiny standing burn is not
    // lost to float rounding on a full tender and the car's load is written seldom (each write goes to every player).
    internal sealed class Pending
    {
        internal double Coal, Water;
        internal const double CoalStep = 1.0, WaterStep = 0.25, DieselStep = 0.25;
        internal bool Due(double coalStep, double waterStep) => Coal >= coalStep || Water >= waterStep;
    }

    // Whether auto start-stop may shut an idle diesel down with these Auto Engineer orders. Two rules, both the game's:
    //  - the orders want no movement (AutoEngineerPlanner.OrdersWantMovement: Road by its
    //    speed, Waypoint by whether a waypoint is set);
    //  - and the planner won't act on the stop: while its orders are on it checks the fuel on every pass, and with a
    //    speed set it says "All out of fuel." and writes the speed to 0. So an engine with the AE on and a
    //    speed set keeps running (Waypoint mode after an arrival keeps its speed); with the AE off, or on at 0 mph
    //    with no waypoint, it may stop.
    // The RTB layer's rule (game-free so the allocation gate runs it): an engine somebody else shut down, from the game's own state
    internal static class Shutdown
    {
        internal static bool External(bool rtbLoaded, bool ourOff, bool running, bool hasFuel, float fuel) =>
            rtbLoaded && !ourOff && (!running || (fuel > 0.001f && !hasFuel));
    }

    internal static class AutoStop
    {
        // The diesel's idle timer, in game seconds (the game's own flag counts real ones). Pure: Diesel.cs feeds it what it saw.
        internal const int DefaultMinutes = 10, MinMinutes = 1, MaxMinutes = 60;
        internal static double Window(int minutes) => 60.0 * Math.Max(MinMinutes, Math.Min(MaxMinutes, minutes));
        // The game second the engine's idle spell began, after one more look: NaN when unknown (a fresh engine, a clock not applied
        // yet), restarted by movement, by whatever counts as a touch, and when the clock went back (a load).
        internal static double Track(double since, bool still, bool touched, double now) =>
            !(now > 0) ? double.NaN : double.IsNaN(since) || !still || touched || since > now ? now : since;
        // Whether the spell has lasted the window.
        internal static bool Due(double since, bool still, bool touched, double now, double window) =>
            still && !touched && !double.IsNaN(since) && now > 0 && now - since >= window;
        // What is left of the window at game second 'at' (a skip burns only this much before the stop).
        internal static double Left(double since, double at, double window) =>
            double.IsNaN(since) ? window : Math.Max(0.0, window - Math.Max(0.0, at - since));
        // A TOUCH is the
        // game's idle timer having been reset since the last look, but not at the look that first finds the engine's model loaded. The game's own bell and horn observers are
        // made when a model loads (BaseLocomotive.ConnectBodyControls, from DidSetBodyActive), each is called at once with the saved value
        // (KeyValueObject.Observe calls its action when made), and by then the game's own guard against exactly this, IsInDidLoadModels, is already off;
        // the guard sits in ResetIdleTimer. Nobody touched the engine: the player walked or looked that way.
        internal static bool Touched(bool markKnown, bool resetChanged, bool modelWasIn, bool modelIn) => markKnown && resetChanged && !(modelIn && !modelWasIn);
        // Whether the engine's auto stop is held back for heat (EMD E9 Operating Manual 1954 Section 2 art. 219: an engine is kept in operation as long as the steam
        // generator is in use): the setting is on, this engine's generator serves at least one car, and what those cars draw is above nothing now (a warm day heats nothing). A car at a station
        // platform is served like any, so an engine heating cars there is held; one whose cars the station alone is warming (under 60 F) or that draw nothing may stop.
        internal static bool HeatHolds(bool setting, bool engineServesCars, double heatLbPerHour, bool freeWarm = false) => setting && ((engineServesCars && heatLbPerHour > 0.0) || freeWarm);
        // The game's own "orders want movement": Off none; Road by its speed; Yard by its stop distance
        // (aiManualStopDistance, a null or 0 is none); Waypoint by a waypoint being set. Modes as the game's enum: 0 Off, 1 Road, 2 Yard, 3 Waypoint.
        // Auto stop is allowed exactly when the orders want none (an arrived Waypoint keeps its speed and clears the waypoint).
        internal static bool OrdersAllow(int mode, int maxSpeedMph, bool hasWaypoint, float yardDistance) =>
            mode == 1 ? maxSpeedMph <= 0 : mode == 2 ? !(yardDistance > 0f) : mode == 3 ? !hasWaypoint : true;
    }

    // The radiator fans' speed as a share of their own, from the
    // engine being off, stepped once a real second (Fans.Sync). Down 5 s, up 3 s, linear; a share is 0 to 1.
    internal static class FanRamp
    {
        internal const double DownSeconds = 5.0, UpSeconds = 3.0;
        internal static double Step(double share, bool off, double dtSeconds)
        {
            if (double.IsNaN(share)) share = 1.0;
            double dt = double.IsNaN(dtSeconds) ? 0.0 : Math.Max(0.0, Math.Min(10.0, dtSeconds));
            double next = off ? share - dt / DownSeconds : share + dt / UpSeconds;
            return Math.Max(0.0, Math.Min(1.0, next));
        }
        // Whether the second has anything to do: the fans are not where the state wants them (an off engine with fans still turning, or an engine running with its fans slowed).
        internal static bool Moving(double share, bool off) => off ? share > 0.0 : share < 1.0;
        // What a looping KeyValueBoolAnimator's speed is: its own speed when its key reads on (the game's own rule), 0 off, times the share. Nothing is ever started that the key holds stopped.
        internal static float Speed(bool keyOn, float ownSpeed, double share) => keyOn ? (float)(ownSpeed * share) : 0f;
    }

    // A banked fire moves a train of up to twice the
    // engine's own weight (the engine without its tender, as the game weighs it: 220,000 lb is 110 t, so 220 t behind it, 330 t in all). A heavier
    // one, with an Auto Engineer order that moves, opens the fire up to Hot (Steam.BeforeCommand). A constant, not a setting: a judgment number.
    internal static class BankedTrain
    {
        internal const double Factor = 2.0;
        // trailing: every pound coupled to the engine but its own tender (either end); engine: its own weight. At exactly the factor it moves.
        internal static bool TooHeavy(FireMode mode, double trailingLb, double engineLb) =>
            mode == FireMode.Banked && engineLb > 0.0 && trailingLb > Factor * engineLb;
        internal const string Say = "Train too heavy for a banked fire, building the fire up.";
    }

    // AIR UNTIL PRESSURE (only the engine): a steam engine's own handbrake can't be released while its
    // main reservoir is under the brake pipe's feed pressure (the game's brakeFeedValvePressure, 90 psi):
    // below it the engine can't charge the train line to running pressure, so the air brakes
    // can't be relied on to hold. Applying is never refused, nor is anything on any other car.
    // Only the host's main reservoir is real (the pump's rate follows the boiler on the host alone), so the host
    // decides (Next) and tells every machine through the engine's saved data; every machine refuses by that flag (Refuse).
    // An engine that can never raise air by itself (no coal or no water on board) is dead in tow and is not held.
    internal static class Hold
    {
        // the margin over the feed pressure before the hold lifts: the flag doesn't flap around 90 psi
        internal const double Margin = 1.0;

        internal static bool Next(bool was, bool canBuildAir, double mainResPsi, double feedPsi)
        {
            if (!canBuildAir || double.IsNaN(mainResPsi) || double.IsNaN(feedPsi)) return false;
            if (mainResPsi < feedPsi) return true;
            return was && mainResPsi < feedPsi + Margin;
        }

        // The hold is for an engine standing alone (no air, no brakes). A cut-out engine (the player's Cut Out, or MU)
        // and one whose neighbor on open hoses has its line within ChargedBelow psi of the feed are in a train that brakes
        // them (a cut-out engine from its own triple valve): no hold. neighborLinePsi NaN: no neighbor on open hoses.
        // An engine's own line can never rise above its own main reservoir, so a line this near the feed over a main
        // reservoir under the feed is air that came from another engine.
        internal const double ChargedBelow = 5.0;

        internal static bool InTrain(bool cutOut, double neighborLinePsi, double feedPsi) =>
            cutOut || (!double.IsNaN(neighborLinePsi) && !double.IsNaN(feedPsi) && neighborLinePsi >= feedPsi - ChargedBelow);

        internal static bool Next(bool was, bool canBuildAir, double mainResPsi, double feedPsi, bool cutOut, double neighborLinePsi) =>
            Next(was, canBuildAir && !InTrain(cutOut, neighborLinePsi, feedPsi), mainResPsi, feedPsi);

        internal static bool Refuse(bool on, bool isRelease, bool applied, bool held) => on && isRelease && applied && held;
        // a handbrake value releases at 0.001 or less (the game's own test)
        internal static bool IsRelease(double value) => !double.IsNaN(value) && value <= 0.001;
    }

    // THE MAIN RESERVOIR IN THE SAVE. The game saves each car's brake pipe, auxiliary reservoir and brake cylinder but not a locomotive's main reservoir, and a load builds
    // it full, 140 psi: a save made while the pump was raising air came back with 140 it never built, and Hold (above) lifted at the first look. Here the
    // host keeps each engine's main reservoir in the engine's own saved data as it is written (AirKeep) and puts it back at the world load. These two are the numbers' rules, game-free.
    internal static class MainKeep
    {
        internal const double MaxPsi = 140.0;   // what the game's load gives: never more is kept or put back

        // what the save keeps for a reading: held to 0..MaxPsi and rounded to 0.1 psi; a reading that is not a number keeps nothing (NaN)
        internal static double Keep(double psi) =>
            double.IsNaN(psi) || double.IsInfinity(psi) ? double.NaN : Math.Round(Math.Max(0.0, Math.Min(MaxPsi, psi)), 1);

        // what a load puts back for a stored number: held to 0..MaxPsi; absent or not a number (NaN): nothing (NaN), the game's 140 stays
        internal static double Restore(double stored) =>
            double.IsNaN(stored) || double.IsInfinity(stored) ? double.NaN : Math.Max(0.0, Math.Min(MaxPsi, stored));
    }

    internal static class Requests
    {
        internal const int Hot = 1, Banked = 2, Out = 3, SuperheatOn = 4, SuperheatOff = 5, DumpFire = 6, Start = 7, ShutDown = 8,
                           AutoOn = 9, AutoOff = 10, SoftStop = 11, HeatOn = 12, HeatOff = 13;

        // Codes 12 and 13 are the train heat switch, for a steam engine and a diesel alike
        internal static bool ValidFor(bool steam, int code) =>
            code == HeatOn || code == HeatOff || (steam ? (code >= Hot && code <= DumpFire) : (code >= Start && code <= SoftStop));

        // The short machine words the result on the car carries (State.ResultKey), the public contract in release/REQUESTS.md.
        internal const string WhyApplied = "applied", WhySame = "same-state", WhyFireOff = "fire-states-off", WhyModOff = "mod-off",
                              WhyWrongEngine = "wrong-engine", WhyNoEngine = "no-engine", WhyRefused = "refused",
                              WhyAutoOff = "auto-off", WhyMoving = "moving", WhyOrders = "orders", WhyRemoved = "removed";
        // Whether the engine is as the caller asked: done now, or already so.
        internal static bool Landed(string why) => why == WhyApplied || why == WhySame;

        // The minimum access level to change a fire or an engine, as the game's AuthorizationRequirement numbers
        // (Game.AccessControl/AuthorizationRequirement.cs: Crew 11, Dispatcher 12, Trainmaster 13, Officer 14, President 15).
        internal static readonly string[] LevelNames = { "Crew", "Dispatcher", "Trainmaster", "Officer", "President" };
        internal const int DefaultLevelIndex = 2;
        internal static int Requirement(string level)
        {
            for (int i = 0; i < LevelNames.Length; i++)
                if (string.Equals(LevelNames[i], level, StringComparison.OrdinalIgnoreCase)) return 11 + i;
            return 11 + DefaultLevelIndex;
        }
    }

    // ---- Units: what the mod's own texts show their figures in. DISPLAY ONLY: every stored value, the math, the saves and the feeds stay in the game's own
    // (imperial) units; the figures are converted here, at the last step, by this one formatter. The game's own screens have no units setting and stay lb, gal and mi.
    // A UnitSet is what to show: Weight (coal, steam, the grate and its area), Volume (water, fuel), Distance (the driver size), Force (the pull) each Original (today's
    // text), Mixed (metric with the original beside it in brackets, "104 kg (230 lb)/h") or Metric, and the temperature (F or C) and the pressure (psi, bar or kPa). Speed is not
    // here: it stays mph. Original is exactly today's text, whatever the culture; Mixed and Metric number their figures in the set's culture ("104,3" in de-DE).
    internal enum UMode { Original = 0, Mixed = 1, Metric = 2 }
    internal enum PUnit { Psi = 0, Bar = 1, KPa = 2 }
    // the rounding of a figure: Rate is Text.Rate's (whole under 100, tens above), Steam is Text.SteamRate's (a k from 10,000), RateOne a decimal under 10 then Rate, Whole and
    // WholeUp are whole numbers with separators (halves to even, halves up), One is one decimal (halves to even), OneUp one decimal as a plain format rounds it, Plain a whole number with no separator
    internal enum NF { Rate, Steam, RateOne, Whole, WholeUp, One, OneUp, Plain }

    internal sealed class UnitSet
    {
        internal UMode Weight, Volume, Distance, Force;
        internal bool Celsius;
        internal PUnit Pressure;
        internal CultureInfo Culture = CultureInfo.InvariantCulture;
        internal bool Hooked;   // the modes come from the translation mod's own settings file (UnitsFile), not from this mod's setting

        internal bool IsOriginal => Weight == UMode.Original && Volume == UMode.Original && Distance == UMode.Original && Force == UMode.Original && !Celsius && Pressure == PUnit.Psi;

        // this mod's own Units setting: US is today's, Metric is everything metric with the pressure pick (bar or kPa) and the player's culture
        internal static UnitSet Own(bool metric, PUnit pressure, CultureInfo culture)
        {
            var s = new UnitSet();
            if (!metric) return s;
            s.Weight = s.Volume = s.Distance = s.Force = UMode.Metric;
            s.Celsius = true; s.Pressure = pressure == PUnit.Psi ? PUnit.Bar : pressure;
            s.Culture = culture ?? CultureInfo.InvariantCulture;
            return s;
        }
    }

    // The translation mod's settings file (enusde/german-translation, <Railroader home>/ModSettings/enusde-translation.json), read and never written. The pure half: the text
    // of the file to a UnitSet. Its own rules are followed: a mode is "metric", "mixed" or "original" (any case); an empty or missing one is decided by convertExplicitUnitDisplays
    // (default true) and showOriginalUnits (default true): both true is mixed, only the first metric, a false first original; a wrong mode word, a wrong type or a file that is not
    // one JSON object is a file that can't be read, and the mod then runs English with no conversion; a language of "en" (the default) is no translation and no conversion.
    internal static class UnitsFile
    {
        internal const string PackId = "enusde/german-translation", FileName = "enusde-translation.json";
        internal const string DefaultCulture = "de-DE";

        // true and a set when the file is a readable settings file of a mod that converts (language not "en"); false otherwise (why says which)
        internal static bool Parse(string json, PUnit pressure, out UnitSet set, out string why)
        {
            set = null; why = null;
            Dictionary<string, object> kv = Flat(json);
            if (kv == null) { why = "not a JSON object"; return false; }
            string lang = "en";
            if (kv.TryGetValue("language", out object lo))
            {
                if (lo == null) lang = "en"; else if (lo is string ls) lang = string.IsNullOrWhiteSpace(ls) ? "en" : ls.Trim().ToLowerInvariant(); else { why = "language is not text"; return false; }
            }
            if (!ValidLanguage(lang)) { why = "invalid language"; return false; }
            string[] kinds = { "speedUnits", "weightUnits", "distanceUnits", "volumeUnits", "forceUnits", "controlSpeedUnits" };
            var modes = new Dictionary<string, string>();
            foreach (string k in kinds)
            {
                string m = null;
                if (kv.TryGetValue(k, out object mo) && mo != null)
                {
                    if (!(mo is string ms)) { why = k + " is not text"; return false; }
                    m = ms.Trim().ToLowerInvariant();
                    if (m.Length == 0) m = null;
                    else if (m != "metric" && m != "mixed" && m != "original") { why = k + " is not metric, mixed or original"; return false; }
                }
                modes[k] = m;
            }
            bool convert = true, show = true;
            if (!Bool(kv, "convertExplicitUnitDisplays", ref convert, out why) || !Bool(kv, "showOriginalUnits", ref show, out why)) return false;
            CultureInfo culture = null;
            if (kv.TryGetValue("numberCulture", out object co) && co is string cs && cs.Length > 0) { try { culture = CultureInfo.GetCultureInfo(cs); } catch (Exception) { culture = null; } }
            if (culture == null) { try { culture = CultureInfo.GetCultureInfo(DefaultCulture); } catch (Exception) { culture = CultureInfo.InvariantCulture; } }
            if (lang == "en") { why = "language is en: no conversion"; return false; }
            set = new UnitSet { Weight = ModeOf(modes["weightUnits"], convert, show), Volume = ModeOf(modes["volumeUnits"], convert, show), Distance = ModeOf(modes["distanceUnits"], convert, show), Force = ModeOf(modes["forceUnits"], convert, show), Culture = culture, Hooked = true };
            // temperature and pressure are not the translation mod's: C and the pick follow its weight or volume (metric or mixed), F and psi otherwise
            if (set.Weight != UMode.Original || set.Volume != UMode.Original) { set.Celsius = true; set.Pressure = pressure == PUnit.Psi ? PUnit.Bar : pressure; }
            return true;
        }

        // a mode word as the mod's UnitMode decides it: its own word, else from convertExplicitUnitDisplays and showOriginalUnits
        private static UMode ModeOf(string m, bool convert, bool show)
        {
            if (m == null) m = convert ? (show ? "mixed" : "metric") : "original";
            return m == "metric" ? UMode.Metric : (m == "mixed" ? UMode.Mixed : UMode.Original);
        }

        private static bool ValidLanguage(string l)
        {
            // ^[a-z]{2,3}(?:-[a-z0-9]{2,8})*$
            string[] p = l.Split('-');
            if (p[0].Length < 2 || p[0].Length > 3) return false;
            foreach (char ch in p[0]) if (ch < 'a' || ch > 'z') return false;
            for (int i = 1; i < p.Length; i++)
            {
                if (p[i].Length < 2 || p[i].Length > 8) return false;
                foreach (char ch in p[i]) if (!((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))) return false;
            }
            return true;
        }

        private static bool Bool(Dictionary<string, object> kv, string key, ref bool value, out string why)
        {
            why = null;
            if (!kv.TryGetValue(key, out object o) || o == null) return true;
            if (o is bool b) { value = b; return true; }
            why = key + " is not true or false"; return false;
        }

        // A flat reading of one JSON object: key (any case, lower-cased) to a string, a bool, a number (as double), or null; a nested object or array is skipped whole. Null for
        // anything that is not exactly one well-formed object (so a truncated or hand-broken file is refused, as the mod's own reader refuses it).
        internal static Dictionary<string, object> Flat(string s)
        {
            if (s == null) return null;
            int i = 0, n = s.Length;
            if (n > 0 && s[0] == '﻿') i = 1;
            var d = new Dictionary<string, object>();
            Ws(s, ref i);
            if (i >= n || s[i] != '{') return null;
            i++; Ws(s, ref i);
            if (i < n && s[i] == '}') { i++; Ws(s, ref i); return i == n ? d : null; }
            while (true)
            {
                Ws(s, ref i);
                if (i >= n || s[i] != '"') return null;
                string key = Str(s, ref i); if (key == null) return null;
                Ws(s, ref i);
                if (i >= n || s[i] != ':') return null;
                i++; Ws(s, ref i);
                if (i >= n) return null;
                object val;
                char c = s[i];
                if (c == '"') { val = Str(s, ref i); if (val == null) return null; }
                else if (c == '{' || c == '[') { if (!Skip(s, ref i)) return null; val = new object(); }
                else if (Lit(s, ref i, "true")) val = true;
                else if (Lit(s, ref i, "false")) val = false;
                else if (Lit(s, ref i, "null")) val = null;
                else
                {
                    int st = i;
                    while (i < n && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                    if (i == st || !double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double num)) return null;
                    val = num;
                }
                d[key.ToLowerInvariant()] = val;
                Ws(s, ref i);
                if (i >= n) return null;
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; Ws(s, ref i); return i == n ? Keyed(d) : null; }
                return null;
            }
        }

        // the keys are looked up by their usual names (the mod's reader matches a key in any case): the table is lower-cased, so this maps the names asked for
        private static Dictionary<string, object> Keyed(Dictionary<string, object> d)
        {
            var r = new Dictionary<string, object>();
            foreach (var kv in d) r[kv.Key] = kv.Value;
            string[] names = { "language", "speedUnits", "weightUnits", "distanceUnits", "volumeUnits", "forceUnits", "controlSpeedUnits", "convertExplicitUnitDisplays", "showOriginalUnits", "numberCulture" };
            foreach (string nm in names) if (d.TryGetValue(nm.ToLowerInvariant(), out object v)) r[nm] = v;
            return r;
        }

        private static void Ws(string s, ref int i) { while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++; }
        private static bool Lit(string s, ref int i, string w) { if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false; i += w.Length; return true; }

        // a string at s[i] == '"': its text with the common escapes, or null when it never ends
        private static string Str(string s, ref int i)
        {
            var sb = new System.Text.StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (i >= s.Length) return null;
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int cp)) return null;
                            sb.Append((char)cp); i += 4; break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return null;
        }

        // past a nested object or array, whole (strings respected)
        private static bool Skip(string s, ref int i)
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') { if (Str(s, ref i) == null) return false; continue; }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') { depth--; if (depth == 0) { i++; return true; } }
                i++;
            }
            return false;
        }
    }

    internal static class Units
    {
        internal const double KgPerLb = 0.45359237, LPerGal = 3.785411784, MmPerIn = 25.4, M2PerSqFt = 0.09290304;
        internal const double KnPerLbf = 0.0044482216152605, KpaPerPsi = 6.894757293168, BarPerPsi = 0.06894757293168;
        internal const double KgPerM2PerLbSqFt = KgPerLb / M2PerSqFt;

        internal static readonly string[] Names = { "US", "Metric" };
        internal static readonly string[] PressureNames = { "bar", "kPa" };
        // the figures follow the translation mod's file, not this mod's own Units pick
        internal static bool Hooked => _now.Hooked;

        private static UnitSet _now = new UnitSet();
        // the game side sets it (UnitsSource) and, when it is wired, looks for a changed settings file now and then through the poll
        internal static Action PollSeam = null;
        internal static UnitSet Now { get { Action p = PollSeam; if (p != null) p(); return _now; } }
        internal static void Set(UnitSet s) { _now = s ?? new UnitSet(); }

        // the culture the plain figures of a window (the curves' ticks and readouts) are numbered in: today's invariant one while nothing is converted
        internal static CultureInfo NumCulture { get { UnitSet u = Now; return u.IsOriginal ? CultureInfo.InvariantCulture : u.Culture; } }

        private static CultureInfo CultureOf(UnitSet u, UMode m) => m == UMode.Original ? CultureInfo.InvariantCulture : u.Culture;

        // one figure, rounded as nf says, in a culture
        internal static string N(double v, NF nf, CultureInfo c)
        {
            switch (nf)
            {
                case NF.Rate:
                    if (!(v > 0) || double.IsInfinity(v)) return "0";
                    return (v < 100 ? Math.Round(v) : Math.Round(v / 10.0) * 10.0).ToString("#,0", c);
                case NF.Steam:
                    if (!(v > 0) || double.IsInfinity(v)) return "0";
                    if (Math.Round(v / 10.0) * 10.0 < 10000.0) return N(v, NF.Rate, c);
                    return (Math.Round(v / 100.0) / 10.0).ToString("0.0", c) + "k";
                case NF.RateOne:
                    return v > 0 && v < 10 ? v.ToString("0.0", c) : N(v, NF.Rate, c);
                case NF.WholeUp: return Math.Round(v, MidpointRounding.AwayFromZero).ToString("#,0", c);
                case NF.One: return Math.Round(v, 1).ToString("#,0.0", c);
                case NF.OneUp: return v.ToString("#,0.0", c);
                case NF.Plain: return Math.Round(v).ToString("0", c);
                default: return Math.Round(v).ToString("#,0", c);
            }
        }

        // a quantity as the mode shows it: "230 lb/h" (Original), "104 kg/h" (Metric), "104 kg (230 lb)/h" (Mixed; the brackets close before the "per" so the translation
        // mod's own conversion of a lb it finds is not asked to touch it). unit false leaves the unit words out ("of 150"). conv is the figure in the metric unit.
        internal static string Q(UnitSet u, UMode m, double orig, double conv, NF nf, string uo, string um, string per, bool unit, NF? nfc = null)
        {
            CultureInfo c = CultureOf(u, m);
            NF nm = nfc ?? nf;
            // Mixed is read by the translation mod's own converter, which leaves a bracket alone only after a figure with its metric unit on it: no "k" form there (12.9k L (3,400 gal) was
            // converted again), and a compound area unit is not bracketed at all (PerArea)
            if (m == UMode.Mixed && nf == NF.Steam) { nf = NF.Rate; nm = nfc ?? NF.Rate; }
            if (m == UMode.Original) return N(orig, nf, c) + (unit ? " " + uo : "") + per;
            if (m == UMode.Metric) return N(conv, nm, c) + (unit ? " " + um : "") + per;
            return N(conv, nm, c) + (unit ? " " + um : "") + " (" + N(orig, nf, c) + (unit ? " " + uo : "") + ")" + per;
        }

        internal static string Weight(double lb, NF nf, string per = "", bool unit = true) { UnitSet u = Now; return Q(u, u.Weight, lb, lb * KgPerLb, nf, "lb", "kg", per, unit); }
        internal static string Volume(double gal, NF nf, string per = "", bool unit = true) { UnitSet u = Now; return Q(u, u.Volume, gal, gal * LPerGal, nf, "gal", "L", per, unit); }
        // a coal rate over the grate, lb a sq ft: kg a m2 (Mixed shows the kg alone: the translation mod would convert a lb a sq ft written in a bracket again)
        internal static string PerArea(double lbSqFt, NF nf, string per = "", bool unit = true) { UnitSet u = Now; return Q(u, u.Weight == UMode.Mixed ? UMode.Metric : u.Weight, lbSqFt, lbSqFt * KgPerM2PerLbSqFt, nf, "lb/sq ft", "kg/m2", per, unit); }
        internal static string Area(double sqFt, NF nf, bool unit = true) { UnitSet u = Now; return Q(u, u.Weight, sqFt, sqFt * M2PerSqFt, nf, "sq ft", "m2", "", unit); }
        internal static string Pull(double lb, NF nf, string per = "", bool unit = true, NF? nfc = null) { UnitSet u = Now; return Q(u, u.Force, lb, lb * KnPerLbf, nf, "lb", "kN", per, unit, nfc); }
        // short tons of coal (the Engine House's Fuel cell): "9.1 t" metric tonnes, "10.0 T" as it was
        internal static string Tons(double lb) { UnitSet u = Now; return Q(u, u.Weight, lb / 2000.0, lb / 2000.0 * 0.90718474, NF.One, "T", "t", "", true); }
        internal static string Inches(double inches, NF nf, bool unit = true) { UnitSet u = Now; return Q(u, u.Distance, inches, inches * MmPerIn, nf, "in", "mm", "", unit); }

        // the unit words alone, for an axis or a heading ("lb", "kN"; "lb/h", "kg/h"): under Mixed the metric one (a heading has no room for both)
        internal static string WeightUnit(string per = "") { UnitSet u = Now; return (u.Weight == UMode.Original ? "lb" : "kg") + per; }
        internal static string VolumeUnit(string per = "") { UnitSet u = Now; return (u.Volume == UMode.Original ? "gal" : "L") + per; }
        internal static string PullUnit() { UnitSet u = Now; return u.Force == UMode.Original ? "lb" : "kN"; }
        // the numbers an axis or a plot works in: the figure in the unit WeightUnit etc. name
        internal static double WeightIn(double lb) => Now.Weight == UMode.Original ? lb : lb * KgPerLb;
        internal static double VolumeIn(double gal) => Now.Volume == UMode.Original ? gal : gal * LPerGal;
        internal static double PullIn(double lb) => Now.Force == UMode.Original ? lb : lb * KnPerLbf;

        // temperature: whole degrees, "28 F" or "-2 C"; away: halves away from zero (else halves to even, as the Outside row always did); not a number reads "?"
        internal static string Temp(double f, bool away)
        {
            UnitSet u = Now;
            if (double.IsNaN(f)) return u.Celsius ? "? C" : "? F";
            double v = u.Celsius ? (f - 32.0) / 1.8 : f;
            double r = away ? Math.Round(v, MidpointRounding.AwayFromZero) : Math.Round(v);
            string t = r.ToString("0", u.Celsius ? u.Culture : CultureInfo.InvariantCulture);
            if (t == "-0") t = "0";
            return t + (u.Celsius ? " C" : " F");
        }

        // pressure: the number alone and the unit's word. psiFmt formats the psi (a site's own: "0" or "#,0"); bar has one decimal and kPa none
        internal static string PressNum(double psi, string psiFmt = "0")
        {
            UnitSet u = Now;
            switch (u.Pressure)
            {
                case PUnit.Bar: return Math.Round(psi * BarPerPsi, 1).ToString("0.0", u.Culture);
                case PUnit.KPa: return Math.Round(psi * KpaPerPsi).ToString("#,0", u.Culture);
                default: return Math.Round(psi).ToString(psiFmt, CultureInfo.InvariantCulture);
            }
        }
        internal static string PressUnit { get { PUnit p = Now.Pressure; return p == PUnit.Bar ? "bar" : (p == PUnit.KPa ? "kPa" : "psi"); } }
        internal static string Press(double psi, string psiFmt = "0") => PressNum(psi, psiFmt) + " " + PressUnit;
        // a pressure change a minute: one decimal under 10 psi (as the Fire tab always did), bar two, kPa one
        internal static string PressRate(double psiPerMin)
        {
            UnitSet u = Now; double m = Math.Abs(psiPerMin);
            switch (u.Pressure)
            {
                case PUnit.Bar: return Math.Round(m * BarPerPsi, 2).ToString("0.##", u.Culture) + " bar/min";
                case PUnit.KPa: return Math.Round(m * KpaPerPsi, 1).ToString("0.#", u.Culture) + " kPa/min";
                default: return (m < 10 ? Math.Round(m, 1) : Math.Round(m)).ToString("0.#", CultureInfo.InvariantCulture) + " psi/min";
            }
        }
    }

    internal static class Text
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // 120, 1,240: whole numbers under 100, tens above.
        internal static string Rate(double perHour) => Units.N(perHour, NF.Rate, Inv);

        // Passenger heat. The car window's row: "Outside 28 F, heated, 120 lb/h of steam", "Outside 82 F, no heat needed" (on the line, warm air), "Unheated, 28 F outside".
        // The degrees are whole, halves away from zero ("-14").
        internal static string Degrees(double f) => double.IsNaN(f) ? "?" : Math.Round(f, MidpointRounding.AwayFromZero).ToString("0", Inv);

        // The car's row reads the temperature it remembers and which way it is going: "Inside 62 F, warming, outside 28 F, 380 lb/h of steam", "Inside 68 F, steady, outside 20 F, station
        // steam", "Inside 41 F, cooling, outside 20 F, unheated", "Inside 74 F, outside 74 F, no heat needed", a car the generator met in part (share under 1): "..., part heated, 86 lb/h of steam".
        internal static string CarHeat(double outsideF, bool heated, double lbPerHour, bool station, double share, double insideF, int trend, bool shop = false)
        {
            string head = "Inside " + Units.Temp(insideF, true), d = Units.Temp(outsideF, true), tr = trend > 0 ? ", warming" : trend < 0 ? ", cooling" : ", steady";
            if (heated && station) return head + tr + ", outside " + d + (shop ? ", shop steam" : ", station steam");
            if (!heated) return head + tr + ", outside " + d + ", unheated";
            if (!(lbPerHour > 0)) return head + ", outside " + d + ", no heat needed";
            if (share < 0.995) return head + tr + ", outside " + d + ", part heated, " + Units.Weight(lbPerHour, NF.Rate, "/h") + " of steam";
            return head + tr + ", outside " + d + ", " + Units.Weight(lbPerHour, NF.Rate, "/h") + " of steam";
        }
        // a client's row: only what the host saved on the car
        internal static string CarHeatSaved(double insideF, int trend) => "Inside " + Units.Temp(insideF, true) + (trend > 0 ? ", warming" : trend < 0 ? ", cooling" : ", steady");

        // The engine's rows: "1,760 lb/h" a steam engine's draw for its cars, "18 gal/h" a diesel's generator (one decimal under 10); "none" when it heats nothing now.
        internal static string TrainHeat(double lbPerHour) => lbPerHour > 0 ? Units.Weight(lbPerHour, NF.Rate, "/h") : "none";
        // The heat cut back for the grade (Heat.WhyCut)
        internal static string TrainHeatCut(double lbPerHour) => "Cut for the grade, " + TrainHeat(lbPerHour);
        // The generator's Steam row: "2,500 lb/h at capacity, 3 cars short", "800 lb/h, 16% of 5,000", a ceiling lowered by wear is named, "800 lb/h, 57% of 1,400 (worn)";
        // "Heat off" is the switch; an empty tank reads "no water, cars cooling". cap: the ceiling now (0 when it heats nothing), baseCap the model's. heating: it serves cars now. An idle generator with a tank
        // reads "idle", one with none "none". The gallons an hour and each tank are their own rows (TankRow, GalPerHour).
        internal static string GeneratorSteam(double lbPerHour, double cap, double baseCap, int shortCars, int why, bool heating, bool tankOn, double tankGal)
        {
            if (why == Heat.WhyOff) return "Heat off";
            if (why == Heat.WhyNoWater) return "no water, cars cooling";
            if (!heating && !(lbPerHour > 0)) return tankOn && tankGal > 0 ? "idle" : "none";
            string s = Units.Weight(lbPerHour, NF.Rate, "/h");
            if (cap > 0)
            {
                bool worn = baseCap > 0 && cap < baseCap * 0.995;
                if (shortCars > 0 && lbPerHour >= cap * 0.999) s += " at capacity" + (worn ? " (worn)" : "") + ", " + shortCars.ToString(Inv) + (shortCars == 1 ? " car" : " cars") + " short";
                else s += ", " + Math.Round(100.0 * lbPerHour / cap).ToString("0", Inv) + "% of " + Units.Weight(cap, NF.Rate, "", false) + (worn ? " (worn)" : "");
            }
            return s;
        }

        // A tank's row (its own row, the level and not only the time): "1,780 of 1,800 gal, 29 h left", "40 m left, low" under an hour; a tank that draws nothing has no time, "800 of 1,100 gal"; a full tank shows
        // its level too. extra is the fuel's gallons an hour ("13 gal/h"), placed before the time.
        internal static string TankRow(double level, double capacity, double hours, bool low, string extra = "")
        {
            string s = Units.Volume(level, NF.WholeUp, "", false) + " of " + Units.Volume(capacity, NF.WholeUp);
            if (extra.Length > 0) s += ", " + extra;
            if (!double.IsInfinity(hours)) s += ", " + Duration(hours) + " left" + (low ? ", low" : "");
            return s;
        }

        // The Fuel rows of a tank a diesel stand is pumping into (host only)
        internal const string FillingWord = ", filling";

        // "13 gal/h" (one decimal under 10), "" when the generator burns nothing
        internal static string GalPerHour(double galPerHour) => galPerHour > 0 ? Units.Volume(galPerHour, NF.RateOne, "/h") : "";

        internal static string GeneratorHeat(double galPerHour) => galPerHour > 0 ? Units.Volume(galPerHour, NF.RateOne, "/h") : "none";

        // The Fire tab's steam figures: Rate's figure under 10,000 ("4,210"), from 10,000 one decimal and a k
        // ("27.4k"), so the Steam and Max steam rows keep a steady width as the digits change. The threshold is on Rate's own
        // rounded figure, so 9,999 reads "10.0k" and never "10,000".
        internal static string SteamRate(double perHour) => Units.N(perHour, NF.Steam, Inv);

        // 45 m; 3 h 10 m; 9 h (whole hours from 10 h); 3 d (from 48 h).
        internal static string Duration(double hours)
        {
            if (double.IsNaN(hours) || hours < 0) hours = 0;
            if (hours >= 48) return Math.Floor(hours / 24.0).ToString("0", Inv) + " d";
            if (hours >= 10) return Math.Floor(hours).ToString("0", Inv) + " h";
            int mins = (int)Math.Floor(hours * 60.0 + 1e-6);   // 3 h 10 m is 189.99999 minutes in binary
            int h = mins / 60, m = mins % 60;
            if (h == 0) return m.ToString(Inv) + " m";
            return m == 0 ? h.ToString(Inv) + " h" : h.ToString(Inv) + " h " + m.ToString(Inv) + " m";
        }

        // "Coal 120 lb/h, 9 h left": the current draw, then the time the load lasts at the last hour's average (or at the last five
        // minutes' rate when that is more than double or less than half the hour's; Rolling.Pick).
        internal static string FuelRow(double nowPerHour, string unit, bool haveAverage, double avgPerHour, double quantity,
                                       bool haveRecent = false, double recentPerHour = 0.0)
        {
            string s = unit == "lb" ? Units.Weight(nowPerHour, NF.Rate, "/h") : (unit == "gal" ? Units.Volume(nowPerHour, NF.Rate, "/h") : Rate(nowPerHour) + " " + unit + "/h");
            if (!haveAverage) return quantity > 0 ? s + ", left: measuring" : s;
            bool used;
            avgPerHour = Rolling.Pick(avgPerHour, haveRecent, recentPerHour, out used);
            if (avgPerHour > 0.01 && quantity > 0) s += ", " + Duration(quantity / avgPerHour) + " left";
            return s;
        }

        // A fireless engine's Charge row: the charge alone, never the draw (the Steam row has that). At the charging point "charging, full in 12 m" (the room left over
        // the fill's rate; no time when there is none to give, or a hose is the filler, which stops at the donor's pressure, not at the tank's top). Otherwise how long the charge lasts
        // at the draw's average ("2 h 3 m left", the recent rate used as FuelRow does), "measuring" until there is an average, "no draw" when the average is nothing, "empty" with no charge.
        internal static string ChargeRow(bool filling, bool hose, double roomLb, double fillLbPerSecond, bool haveAverage, double avgPerHour, double quantity,
                                         bool haveRecent = false, double recentPerHour = 0.0)
        {
            if (filling)
            {
                if (hose || !(roomLb > 0) || !(fillLbPerSecond > 0.0)) return "charging";
                return "charging, full in " + Eta(roomLb / (fillLbPerSecond * 3600.0));
            }
            if (!(quantity > 0)) return "empty";
            if (!haveAverage) return "measuring";
            avgPerHour = Rolling.Pick(avgPerHour, haveRecent, recentPerHour, out bool _);
            return avgPerHour > 0.01 ? Duration(quantity / avgPerHour) + " left" : "no draw";
        }

        // What the Auto Engineer's stop note and chat line say when the engine stopped because of the mod's fire (fuel in the
        // tender, but too little pressure to start its train) in place of the game's "No fuel" / "Check the tender": the notice
        // has no full stop, the chat line does. The notice repeats every planner pass and the notice list shows a repeat of the
        // same text silently but a changed text as a new notice with a sound, so the notice never
        // carries the pressure; the chat line, said once per order, does. Null when the fire lets the engine move (the stop is
        // not ours).
        internal const string GameChat = "Check the tender, we're empty.", GameNotice = "No fuel";
        internal const string AutoStopNote = "Auto stop", AutoStopButton = "Shut down: auto start-stop", ShutNote = "Shut down", GameChatDiesel = "All out of fuel.";   // the world tag's and the chat's note for an auto stop ("Auto stop"); the Engine tab's two button words (an auto stop names itself there); the planner's diesel chat line
        // The words only. The game's own fuel check has stopped an engine that can't move and zeroed its order, so the
        // chat line says why and to give the order again; the notice never changes (a changed text re-posts with a sound).
        internal const string NoSteamAgain = "No steam, charge it and give the order again", NoSteamNote = "No steam";
        internal const string OutAgain = "Fire is out, light it and give the order again", FarAgain = "Not enough steam yet, give the order again when it is up";
        internal static string FireStop(FireMode mode, bool rising, bool canMove, bool chat, bool fireless = false)
        {
            if (canMove) return null;
            string s;
            if (fireless) s = chat ? NoSteamAgain : NoSteamNote;   // a fireless engine has no fire: its store is its Out mode
            else if (mode == FireMode.Out) s = chat ? OutAgain : "Fire is out";
            else if (chat) s = FarAgain;
            else s = rising ? "Fire coming up" : "Not enough steam";
            return chat ? s + "." : s;
        }

        // "85 of 200 psi, rising, full in 42 m"; while it can't start its train "..., rising, can move in 12 m". Full in:
        // only toward Hot (the caller passes NaN otherwise). Minutes rounded up, so an estimate never reads 0 m too soon.
        internal static string Boiler(double p, double pmax, bool rising, bool falling, double hoursToFull, double hoursToMove, double psiPerMinute = 0.0)
        {
            string s = Units.PressNum(Math.Max(0, p)) + " of " + Units.Press(pmax);
            if (rising)
            {
                double rm = Math.Abs(psiPerMinute);
                s += rm < 0.1 ? ", rising" : ", rising " + Units.PressRate(rm);
                if (hoursToMove > 0) s += ", can move in " + Eta(hoursToMove);
                else if (hoursToFull > 0) s += ", full in " + Eta(hoursToFull);
            }
            else if (falling)
            {
                // "falling 3 psi/min": the rate, one decimal under 10; a drift under 0.1 psi/min is just "falling"
                double m = Math.Abs(psiPerMinute);
                s += m < 0.1 ? ", falling" : ", falling " + Units.PressRate(m);
            }
            return s;
        }

        // An estimate: whole minutes rounded up (then Duration's form).
        internal static string Eta(double hours) => Duration(Math.Ceiling(Math.Max(0.0, hours) * 60.0 - 1e-6) / 60.0);

        // "using 4,210 lb/h, making 4,210 lb/h"; "using 27.4k lb/h, making 25.4k lb/h" from 10,000
        internal static string SteamRow(double usingPerHour, double makingPerHour) =>
            "using " + Units.Weight(usingPerHour, NF.Steam, "/h") + ", making " + Units.Weight(makingPerHour, NF.Steam, "/h");

        // The /rfu readout for a steam engine: three short lines.
        internal static string Rfu(string name, string mode, bool canMove, double needPsi, string boilerRow, double tempF, double storeBtu,
                                   double usingPerHour, double makingPerHour, double maxPerHour) =>
            name + ": fire " + mode + ", can move " + (canMove ? "yes" : "no") + " (needs " + Units.Press(needPsi) + ")\n"
            + "Boiler: " + boilerRow + ", " + Units.Temp(tempF, false) + ", store " + Math.Round(storeBtu).ToString("#,0", Inv) + " BTU\n"
            + "Steam: using " + Units.Weight(usingPerHour, NF.Rate, "/h") + ", making " + Units.Weight(makingPerHour, NF.Rate, "", false) + " of " + Units.Weight(maxPerHour, NF.Rate, "/h") + " max";

        // /rfu's crew line: the water borrowed from the glass and how far the reverser is dropped; none when neither.
        internal static string RfuCrew(double borrowedLb, bool hookUp, double k)
        {
            bool glass = borrowedLb >= 0.5;
            if (!glass && !hookUp) return "";
            string s = "\nCrew: ";
            if (hookUp) s += "Hook Up, reverser dropped " + Math.Round(Math.Max(0.0, Math.Min(1.0, k)) * 100).ToString("0", Inv) + "%";
            if (glass) s += (hookUp ? ", " : "") + "glass " + Glass(borrowedLb);
            return s;
        }

        // "1,200 lb low": the water the fireman has borrowed from the glass (the Fire tab's Glass row)
        internal static string Glass(double borrowedLb) => Units.Weight(borrowedLb, NF.Rate) + " low";

        // The Fire tab's Grate row, how hard the fire is worked: "106 lb/sq ft an hour of 150, bed 38 lb/sq ft" (coal burned
        // an hour over the grate's area, against the engine's limit (the Grate limit setting, 249/150 of it for a modern fire, Boiler.CapRate); the coal lying on the grate, none shown while there is none saved);
        // an oil burner has no grate bed and reads in gallons: "3,400 gal/h of 6,000".
        internal static string GrateRow(double coalLbH, double grateSqFt, double limitLbPerSqFt, double bedLbPerSqFt)
        {
            double per = grateSqFt > 0 ? coalLbH / grateSqFt : 0.0;
            string s = Units.PerArea(Math.Max(0.0, per), NF.Whole, " an hour") + " of " + Units.PerArea(limitLbPerSqFt, NF.Whole, "", false);
            if (bedLbPerSqFt > 0 && !double.IsInfinity(bedLbPerSqFt)) s += ", bed " + Units.PerArea(bedLbPerSqFt, NF.Whole);
            return s;
        }
        internal static string BurnerRow(double galPerHour, double capGalPerHour) => Units.Volume(galPerHour, NF.Steam, "/h") + " of " + Units.Volume(capGalPerHour, NF.Steam, "", false);

        // While the injectors feed more than the engine uses, the row says it is refilling and how long it takes at that
        // rate: "990 lb low, refilling, about 2 m". The rates are the Water and Steam rows' own (lb/h fed, lb/h used), the host's on a client too.
        // A net under RefillMinLbH is noise (the published rates are rounded to tens), so no word. Minutes rounded up, like the Boiler row's.
        internal const double RefillMinLbH = 100.0;
        internal static string Glass(double borrowedLb, double netLbPerHour) =>
            netLbPerHour >= RefillMinLbH && borrowedLb > 0 ? Glass(borrowedLb) + ", refilling, about " + Eta(borrowedLb / netLbPerHour) : Glass(borrowedLb);

        // "6,200 lb/h", "20.5k lb/h": the most steam the fire makes (the Fire tab's Max steam row)
        internal static string MaxRow(double lbPerHour) => Units.Weight(lbPerHour, NF.Steam, "/h");

        // The purchase window's rows. "200 psi"; "Yes"/"No"; "63 in" (whole inches); a list of
        // driver sizes, each size once in the order met ("57, 63 in"); the Max steam tooltip's one sentence.
        internal static string PsiRow(double psi) => Units.Press(psi, "#,0");
        internal static string YesNo(bool v) => v ? "Yes" : "No";
        // Whole inches, halves up ("56 in"); the `designs` feed keeps the number
        internal static string Inch(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", Inv);
        internal static string DriversRow(double[] inches)
        {
            if (inches == null || inches.Length == 0) return "";
            var seen = new List<string>();
            foreach (double d in inches) { string s = Inch(d); if (!seen.Contains(s)) seen.Add(s); }
            if (Units.Now.Distance == UMode.Original) return string.Join(", ", seen.ToArray()) + " in";
            var mm = new List<string>();
            foreach (double d in inches) { string t = Units.N(d * Units.MmPerIn, NF.WholeUp, Units.Now.Culture); if (!mm.Contains(t)) mm.Add(t); }
            string met = string.Join(", ", mm.ToArray()) + " mm";
            return Units.Now.Distance == UMode.Metric ? met : met + " (" + string.Join(", ", seen.ToArray()) + " in)";
        }
        // A steam engine has no fixed top speed; the game gives each one maxSpeedMph = its main driver's diameter in inches + Random.Range(5, 10),
        // so 5 to 9 over it. "74-78 mph" for a 69 in driver; a plain hyphen (house style: no en dashes).
        internal const double TopSpeedOverMin = 5.0, TopSpeedOverMax = 9.0;
        internal static string TopSpeedRow(double driverIn) => Inch(driverIn + TopSpeedOverMin) + "-" + Inch(driverIn + TopSpeedOverMax) + " mph";
        internal static string DesignTip(double grate, bool grateSourced, double hs, bool hsSourced) =>
            "Grate " + Units.Area(grate, NF.One) + " (" + (grateSourced ? "sourced" : "estimated") + "), heating surface "
            + Units.Area(hs, NF.Whole) + " (" + (hsSourced ? "sourced" : "estimated") + ").";

        // The Fire tab's Out row while the bed burns: "burning down, 40% left", the share of the bed's burnable coal in steps of 5
        // (the host's writes follow the same steps, so a client's figure is no more than 5 old); never 0 while there is a bed.
        internal static int BedPct(double left) => (int)Math.Max(5.0, Math.Min(100.0, Math.Ceiling(left * 20.0 - 1e-9) * 5.0));
        internal static string OutBurning(double left) => "burning down, " + BedPct(left).ToString("0", Inv) + "% left";

        // "about 1,240 lb coal, 2 h" (the Out tooltip and the Relight row)
        // Weather: the Fire tab's Outside row, whole degrees and rain; with no weather the model's own 70 F
        internal static string OutsideRow(bool on, double f, bool rain) =>
            on ? Units.Temp(f, false) + (rain ? ", rain" : "") : Units.Temp(RealisticFuelUse.Boiler.Tair, false) + ", no weather";
        internal static string Relight(double coalLb, double hours) => "about " + Units.Weight(coalLb, NF.Rate) + " coal, " + Eta(hours);
        internal static string RelightOil(double gallons, double hours) => "about " + Units.Volume(gallons, NF.Rate) + ", " + Eta(hours);   // an oil-fired engine's light-up, in the tank's own units
        internal const string LowAir = "Low air pressure - no brakes";

        internal static bool MentionsSuperheat(string a, string b) =>
            (a != null && a.IndexOf("superheat", StringComparison.OrdinalIgnoreCase) >= 0)
            || (b != null && b.IndexOf("superheat", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    // Charging time from the game clock: the working draw is charged for at most a few seconds per tick (trains don't move
    // through a time skip), the fire's own burn for the whole step, up to a game day (a fire burns while you sleep; a /wait
    // or Sleep steps the clock an hour at a time). Backward or broken clocks charge nothing, and neither does the first
    // tick or a clock still at zero (the game's clock reads zero until the save's is applied, map 2126).
    internal static class Clock
    {
        internal const double MaxWorkStep = 5.0, MaxFireStep = 86400.0;
        internal static double Since(double last, double now) =>
            double.IsNaN(last) || !(last > 0) || !(now > 0) ? 0.0 : now - last;
        internal static double WorkStep(double gameDt) => double.IsNaN(gameDt) ? 0 : Math.Max(0.0, Math.Min(MaxWorkStep, gameDt));
        internal static double FireStep(double gameDt) => double.IsNaN(gameDt) ? 0 : Math.Max(0.0, Math.Min(MaxFireStep, gameDt));

        // [G] The game marks a locomotive idle after 600 seconds untouched, counted in real seconds.
        internal const double AutoStopSeconds = 600.0;
        // [R] A step whose game time runs well ahead of the real second it took is a Sleep, a wait or a /time jump (the game
        // clock moves in hours there). 30 s of slack keeps a slow frame from counting as one.
        internal const double SkipSlack = 30.0;
        internal static bool IsSkip(double gameDt, double realDt) => !double.IsNaN(gameDt) && gameDt - Math.Max(0.0, realDt) > SkipSlack;
        // An idle diesel during a skip: nobody can touch it, so the skip is idle time and auto start-stop would shut it down
        // within the game's 10 minutes. It burns at most that long of the step.
        internal static double IdleBeforeAutoStop(double fireDt) => Math.Min(Math.Max(0.0, fireDt), AutoStopSeconds);
    }

    // Whether a fireless engine's slot is being filled from outside (the charging point's spout), and how fast. The spout puts a whole step in the slot once a game
    // second (CarLoadTargetLoader.Load, outputRate a pass, WaitForSeconds(1), scaled by the time scale), and the store follows it by FirelessSync's jump, which the rate of the pressure
    // never saw. Update is called with the slot's pounds each second on every machine (the slot is replicated), so host and client read the same fill. A rise of more than MinRise
    // is a pulse; a fill is two pulses no further apart than the gap (GapSeconds, or three looks at a fast game speed; one jump alone, a test's /rfu charge, is no fill); it ends a gap after its last pulse. The rate is the
    // pounds the fill has added over the time since the pulse before its first one, so a pulse that falls between two looks does not make it jump about.
    internal sealed class ChargeWatch
    {
        internal const double MinRise = 0.5, GapSeconds = 4.0;
        private double _prev = double.NaN, _prevAt;     // the last look
        private double _baseUnits, _baseAt;             // the fill's start: the look before its first pulse
        private double _lastPulseAt = double.NegativeInfinity, _lastPulseUnits;
        private int _pulses;
        private double _gap = GapSeconds;               // the longest quiet spell inside a fill: GapSeconds, or three looks at a fast game speed, where the looks are further apart in game time

        internal void Clear() { _prev = double.NaN; _lastPulseAt = double.NegativeInfinity; _pulses = 0; }

        internal void Update(double units, double now)
        {
            if (double.IsNaN(units) || double.IsNaN(now)) return;
            if (double.IsNaN(_prev) || now < _prevAt) { _prev = units; _prevAt = now; _pulses = 0; _lastPulseAt = double.NegativeInfinity; return; }   // first look, or the clock went back (a load)
            _gap = Math.Max(GapSeconds, 3.0 * (now - _prevAt));
            if (units - _prev > MinRise && now > _prevAt)
            {
                if (_pulses == 0 || now - _lastPulseAt > _gap) { _pulses = 1; _baseUnits = _prev; _baseAt = _prevAt; }
                else _pulses++;
                _lastPulseAt = now; _lastPulseUnits = units;
            }
            _prev = units; _prevAt = now;
        }

        // A fill is under way at game second `now`
        internal bool Filling(double now) => _pulses >= 2 && now >= _lastPulseAt && now - _lastPulseAt <= _gap;

        // Pounds a second the fill adds; 0 when none is under way
        internal double Rate(double now)
        {
            if (!Filling(now)) return 0.0;
            double span = _lastPulseAt - _baseAt;
            return span > 0.0 ? (_lastPulseUnits - _baseUnits) / span : 0.0;
        }
    }

    // Fireless engines: a tank of hot water charged with steam from a plant's boiler. No fire, no coal, no injector: the stored steam is the fuel.
    // The game-free half. The engine's fuel slot (the load "ashenmare/hp-steam", pounds) holds the USABLE charge: the steam the store can still give
    // before its pressure falls to the operating floor. This class finds that figure for a store state, and moves a state by a charge added or
    // taken, so the slot and the boiler state stay one thing (Steam.cs keeps them together).
    // [P] The PP&L 0-8-0 fireless 4094 (the store dig): tank 1,080 cu ft, 350 psi, 75% water fill, usable steam
    // 350 to 20 psig 9,101 lb (the exact vessel); it works down to 20 psi; a charge lasts 2 to 10 h.
    internal static class Fireless
    {
        internal const string LoadId = "ashenmare/hp-steam";
        // The charging point's fill rate (src/SteamCharger.cs): the host's setting is the minutes a full 8,997 lb charge takes at normal time. 150 / minutes lb a second,
        // so 15 minutes is 10 lb a second (9,000 lb in the 15, a hair over the 8,997 of a full charge). [P] real charging runs 10 to 30 minutes.
        internal const int ChargeMinutesDefault = 15, ChargeMinutesMin = 5, ChargeMinutesMax = 30;
        internal static float ChargeRate(int minutes) => 150f / Math.Max(ChargeMinutesMin, Math.Min(ChargeMinutesMax, minutes));
        internal const double FloorPsig = 20.0;                    // [P] the 4094 operates down to 20 psi
        internal const double DefaultTankPsi = 350.0;              // [P] the 4094
        internal const double DefaultTankCuFt = 1080.0;            // [P] the 4094
        internal const double DefaultFill = 0.75;                  // [P] the 4094: 6,060 gal of water is 75% of the tank
        internal const double WaterLbPerCuFt = 52.109;             // [E] saturated water at 350 psig (a fill is a share of the tank's volume when hot): the 4094's 810 cu ft is the dig's oracle 42,208 lb
        internal const double SteelPerCuFt = 37300.0 / 1080.0;     // [E] the 4094's shell, 37,300 lb over its 1,080 cu ft, taken for any tank
        internal const double TauHours = 110.0;                    // [E] Heisler's "several days without losing sufficient pressure": 110 h keeps a full store above 60 psig for about 48 h and above 20 psig for about 73 h
        internal const double WaterCp = 1.05;                      // BTU/lb F, water at working temperatures (for the loss figure only)
        internal const double StepF = 1.0;                         // the integration's temperature step
        // the engine's own marks, as the definition says them: no tender, one water slot and one slot of this load, whatever other slots it carries (a pure function of the
        // definition's data, so the game's validation can ask it before any world or any settings exist). The slot COUNT is not part of it: Tetz's
        // Locomotive Traction adds a sand slot to every steam engine after the game validated it (the game's own check wants exactly 2 then)
        internal static bool IsFuelSlotSet(int tenders, int water, int steam) => SlotProblem(tenders, water, steam) == null;
        // what is wrong with the slots, as a phrase for the log, or null when they are the set
        internal static string SlotProblem(int tenders, int water, int steam) =>
            tenders != 0 ? "it takes a tender" : steam == 0 ? "it has no " + LoadId + " slot" : steam > 1 ? "it has " + steam + " " + LoadId + " slots" : water == 0 ? "it has no water slot" : water > 1 ? "it has " + water + " water slots" : null;

        internal static double TankPsi(EngineSpec s) => s.TankPsi > 0 ? s.TankPsi : DefaultTankPsi;
        internal static double CuFt(EngineSpec s) => s.TankCuFt > 0 ? s.TankCuFt : DefaultTankCuFt;
        internal static double Fill(EngineSpec s) => s.TankFill > 0 && s.TankFill <= 1.0 ? s.TankFill : DefaultFill;
        internal static double WaterLb(EngineSpec s) => s.Water > 0 ? s.Water : CuFt(s) * Fill(s) * WaterLbPerCuFt;
        internal static double SteelLb(EngineSpec s) => s.Steel >= 0 ? s.Steel : CuFt(s) * SteelPerCuFt;
        // the loss at which the whole store (water and steel) cools with time constant TauHours, unless the data gives one
        internal static double UaFor(EngineSpec s) => s.Ua >= 0 ? s.Ua : (WaterLb(s) * WaterCp + SteelLb(s) * Boiler.SteelCp) / TauHours;

        internal static Boiler Make(EngineSpec s, Tuning tune)
        {
            Boiler b = Boiler.Make(0.0, 0.0, TankPsi(s), WaterLb(s), SteelLb(s), UaFor(s), tune);
            b.Feed = false;
            return b;
        }

        // A full store: boiling at the tank's pressure with all its water
        internal static BoilerState Full(Boiler b) => new BoilerState { Mode = FireMode.Out, T = b.Ts, Water = b.Mw, M = 0.0 };

        internal static double FloorT => SteamTable.TsatPsig(FloorPsig);

        // Steam leaves the water at the saturated vapor's enthalpy; from (t, water) take at most `want` lb and stop at the floor. Moves the state, returns the lb taken.
        // The water's heat is the store's (Boiler.Heat); each step of StepF degrees solves what the steam takes out for that fall: dm = (E - Heat(t', water)) / (hg - hf(t')).
        internal static double Descend(Boiler b, ref double t, ref double water, double want)
        {
            double taken = 0.0, tf = FloorT;
            if (double.IsNaN(want) || !(want > 0)) return 0.0;
            while (t > tf + 1e-9 && taken < want - 1e-12 && water > 0)
            {
                double tn = Math.Max(tf, t - StepF);
                double e = b.Heat(t, water);
                double dm = (e - b.Heat(tn, water)) / Math.Max(1.0, SteamTable.HgAt(0.5 * (t + tn)) - SteamTable.HfAt(tn));
                if (dm <= 0.0) { t = tn; continue; }
                if (dm > water) dm = water;
                if (taken + dm > want)
                {
                    double part = want - taken;
                    double e2 = e - part * SteamTable.HgAt(t);
                    water -= part; taken = want;
                    t = b.TempOf(e2, water);
                    return taken;
                }
                water -= dm; taken += dm; t = tn;
            }
            return taken;
        }

        // The usable charge: what the store can still give down to the floor (lb)
        internal static double Usable(Boiler b, double t, double water)
        {
            double tt = t, w = water;
            return Descend(b, ref tt, ref w, double.PositiveInfinity);
        }

        internal static double Capacity(Boiler b) => Usable(b, b.Ts, b.Mw);

        // Steam of the tank's own saturation (the plant's line) lets in `dm` lb: its heat comes with it, the temperature rises, never past boiling at the tank's most.
        internal static void Add(Boiler b, ref double t, ref double water, double dm)
        {
            if (!(dm > 0)) return;
            double e = b.Heat(t, water) + dm * SteamTable.HgAt(b.Ts);
            water += dm;
            t = Math.Min(b.Ts, b.TempOf(e, water));
        }

        // From a hot engine: the same store physics as Add, with the steam of the DONOR's saturation (donorT) and a temperature that never passes the donor's.
        internal static void AddFrom(Boiler b, ref double t, ref double water, double dm, double donorT)
        {
            if (!(dm > 0)) return;
            double ceiling = Math.Min(b.Ts, donorT);
            if (t >= ceiling) return;
            double e = b.Heat(t, water) + dm * SteamTable.HgAt(donorT);
            water += dm;
            t = Math.Min(ceiling, b.TempOf(e, water));
        }

        // Move the state until its usable charge is `target` (lb, 0 to the capacity): steam let in when it is short (bisecting the lb let in, the charge
        // rises with it), steam taken out along the discharge path when it is over. Returns the usable charge reached.
        internal static double Fit(Boiler b, ref BoilerState s, double target)
        {
            if (double.IsNaN(target)) return Usable(b, s.T, s.Water);
            double cap = Capacity(b);
            target = Math.Max(0.0, Math.Min(cap, target));
            double have = Usable(b, s.T, s.Water);
            if (Math.Abs(target - have) < 1e-6) return have;
            if (target < have)
            {
                double t = s.T, w = s.Water;
                Descend(b, ref t, ref w, have - target);
                s.T = t; s.Water = w;
                return Usable(b, s.T, s.Water);
            }
            double lo = 0.0, hi = Math.Max(1.0, b.Mw);
            for (int i = 0; i < 60; i++)
            {
                double mid = 0.5 * (lo + hi);
                double t = s.T, w = s.Water;
                Add(b, ref t, ref w, mid);
                if (Usable(b, t, w) < target) lo = mid; else hi = mid;
            }
            double t2 = s.T, w2 = s.Water;
            Add(b, ref t2, ref w2, hi);
            s.T = t2; s.Water = w2;
            return Usable(b, s.T, s.Water);
        }
    }
    // Steam from a hot engine, the game-free half. A hot engine (the donor) coupled directly to another steam engine (the receiver) gives it steam by a hose:
    //  - a cold or relighting boiler gets the steam's HEAT only (no water is added: the game has no fill), so its store warms toward the donor's pressure and no further, and
    //    never faster than WarmCapFPerH on the store's temperature; the relight reads the warmer store (Balance.Quote and the relight's coal go by the store's temperature);
    //  - a fireless engine's store takes the steam by its own store physics (Fireless.AddFrom), up to the donor's pressure, with no rate cap (no fire, a thick tank: plants charge in 10 to 30 minutes);
    //  - once the receiver's fire is lit, the blower (Burn.BlowerSteamPerHs) is served first, up the stack (BalanceIn.DraftSteam, which burns an Out bed harder);
    //  - the donor pays every pound as steam drawn (BalanceIn.AuxLb), so its water and fire are debited by the Balance exactly as for any steam it uses;
    //  - the hose takes only the donor's SPARE steam (Spare): what its fire can make beyond what it is using now, so a working donor never sags for the hose.
    // The hose. Flow through a short hose is Napier's critical flow through the bore, cut by Fanno friction:
    //   Napier [S, the boiler makers' rule for steam through an opening]: W = A P / 70 lb a second, A in sq in, P the donor's absolute pressure in psia (so lb/h = 3,600 A P / 70);
    //   Fanno [D, compressible flow in a duct, choked at the outlet]: the mass flux is the isentropic critical flux times a factor of the duct's total friction length f L / D + K,
    //     found by solving fL*/D(M) = f L / D + K for the inlet Mach number M, k 1.3 [E, near saturated steam's 1.135 to 1.3], then factor = G(M) / G(1) with
    //     G(M) = M (1 + (k - 1) M^2 / 2)^(-(k + 1) / (2 (k - 1)));
    //   inputs [E]: 6 m of hose (backhead pipe to the next engine's, a few metres of hose and rigid pipe), f 0.025 (rough rubber), K 1.5 (two couplers and a cock).
    // The bore [S for 2 in, E for 2.5]: 2 in is the steam-heat line (Vapor Car Heating, Railway Mechanical Engineer, Jan 1928); no source documents an engine-to-engine hose, so
    // 2.5 in is a game choice (the Steam hose size setting). Worked here the same as the dig's sim.py: 2 in gives 17,085 lb/h at 185 psig and 22,650 at 250; 2.5 in 27,890 and 36,970.
    // Full flow while the receiver's absolute pressure is under 0.577 of the donor's (the critical ratio, k 1.135), falling in a straight line to nothing at equal pressure: the same
    // fall the dig's model uses [E]. The donor's floor is the injector's working pressure (Boiler.InjectorMinPsig, 30 psig [P]): under it the donor can no longer feed its own glass.
    internal static class Share
    {
        internal const double HoseLengthM = 6.0, HoseFriction = 0.025, HoseFittingsK = 1.5, FannoK = 1.3, NapierDivisor = 70.0, CriticalRatio = 0.577;
        // the bores the setting offers (inches, and the setting's own words), the first the default
        internal static readonly double[] HoseBoresIn = { 2.0, 2.5 };
        internal static readonly string[] HoseNames = { "2 in", "2.5 in" };
        internal const int HoseDefault = 0;
        // a boiler receiver's warm-up rate cap on the store's temperature, F an hour (200 [E]; the sourced rates are Sinclair's 20 ideal and about 77 in careful practice)
        internal const double WarmCapFPerH = 200.0;
        internal const double FloorPsig = Boiler.InjectorMinPsig;
        internal const double EqualPsi = 0.05;   // a receiver within this of the donor's pressure is level with it
        // the stop reasons (Why)
        internal const int Go = 0, DonorCold = 1, DonorLow = 2, ReceiverHot = 3, Level = 4;

        // each bore's Fanno factor, worked once
        private static readonly double[] Factors = MakeFactors();
        private static double[] MakeFactors()
        {
            var f = new double[HoseBoresIn.Length];
            for (int i = 0; i < f.Length; i++) f[i] = FannoFactor(HoseFriction * HoseLengthM / (HoseBoresIn[i] * 0.0254) + HoseFittingsK, FannoK);
            return f;
        }

        // the hose's setting name to its index (an unknown name is the default 2 in)
        internal static int SizeOf(string name)
        {
            for (int i = 0; i < HoseNames.Length; i++)
                if (string.Equals(HoseNames[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return HoseDefault;
        }

        // Fanno flow choked at the outlet: the mass flux through a duct of total friction length fLD, over the isentropic critical flux (0 to 1)
        internal static double FannoFactor(double fLD, double k)
        {
            double lo = 0.01, hi = 1.0;
            for (int i = 0; i < 80; i++)
            {
                double m = 0.5 * (lo + hi), m2 = m * m;
                double fl = (1.0 - m2) / (k * m2) + (k + 1.0) / (2.0 * k) * Math.Log((k + 1.0) * m2 / (2.0 + (k - 1.0) * m2));
                if (fl > fLD) lo = m; else hi = m;
            }
            double e = (k + 1.0) / (2.0 * (k - 1.0));
            return lo * Math.Pow(1.0 + (k - 1.0) / 2.0 * lo * lo, -e) / Math.Pow((k + 1.0) / 2.0, -e);
        }

        // lb of steam an hour the hose passes at the donor's pressure with nothing in the way (size: index into HoseBoresIn)
        internal static double HoseFull(double donorPsig, int size)
        {
            double bore = HoseBoresIn[size];
            return Math.PI / 4.0 * bore * bore * (Math.Max(0.0, donorPsig) + SteamTable.Atm) / NapierDivisor * 3600.0 * Factors[size];
        }

        // lb an hour that really flows: full under the critical ratio, a straight fall to 0 at level pressure, 0 under the donor's floor
        internal static double HoseFlow(double donorPsig, double receiverPsig, int size)
        {
            if (double.IsNaN(donorPsig) || double.IsNaN(receiverPsig) || donorPsig < FloorPsig) return 0.0;
            double ratio = (Math.Max(0.0, receiverPsig) + SteamTable.Atm) / (donorPsig + SteamTable.Atm);
            if (ratio >= 1.0) return 0.0;
            double f = ratio <= CriticalRatio ? 1.0 : (1.0 - ratio) / (1.0 - CriticalRatio);
            return HoseFull(donorPsig, size) * f;
        }

        // The donor's spare steam, lb an hour: what its fire can make beyond what it uses now. A hot fire holds pressure while loss + stack waste + steam drawn x heat a lb takes
        // stays under the fire's cap (Boiler.Qcap; Balance.Sub's hot branch), and it first spends its cap on its own pressure's recovery (the deficit over RecoverH, the same make-up
        // Sub uses). `last` is the donor's last balance step, `giveBack` the lb an hour of that step's draw that was the hose's own (so the hose's steam isn't counted as the donor's use),
        // `generating` that step's fire (no fire, no tender coal or no water: nothing to give). Never negative.
        internal static double Spare(Boiler d, BoilerState s, BalanceOut last, bool generating, double giveBack)
        {
            if (!generating || double.IsNaN(s.T)) return 0.0;   // (a fireless store has no fire cap, Qcap 0, and gives none either)
            double perLb = Math.Max(1.0, SteamTable.HgAt(s.T) - d.FeedH);
            double own = Math.Max(0.0, last.SteamRate - Math.Max(0.0, giveBack));
            double recover = Math.Max(0.0, d.Heat(d.Ts, s.Water) - d.Heat(s.T, s.Water)) / Math.Max(1e-9, d.RecoverH);
            return Math.Max(0.0, (d.Qcap - last.Loss - last.Waste - recover) / perLb - own);
        }

        // Why the hose runs or not, from the donor's mode and pressure and the receiver's store: a donor not Hot, a donor under its floor, a receiver already at working
        // temperature, a receiver level with the donor.
        internal static int Why(FireMode donorMode, double donorPsig, double receiverT, double receiverTs, double donorT)
        {
            if (donorMode != FireMode.Hot) return DonorCold;
            if (!(donorPsig >= FloorPsig)) return DonorLow;
            if (receiverT >= receiverTs - 0.5) return ReceiverHot;
            if (receiverT >= donorT - 0.05 || SteamTable.PsigAt(receiverT) >= donorPsig - EqualPsi) return Level;
            return Go;
        }

        // One step of `seconds` for a boiler receiver (a feed boiler with a fire): the steam asked of the donor, lb. The flow is the hose's, or the donor's spare steam if less (`spare`, lb
        // an hour). The blower is served first when the fire is lit (lit: a fire that isn't Out, or an Out bed still burning), the rest warms the store: each lb gives hg(donor) less the
        // water's own heat at the store's temperature, never past the donor's temperature and never faster than WarmCapFPerH (the donor is charged for the steam that rise took, by the
        // first law). Returns the lb taken from the donor; `blower` the lb an hour of draft the receiver had (for BalanceIn.DraftSteam), `heated` the lb that warmed it.
        internal static double Warm(Boiler b, ref BoilerState s, double donorPsig, double donorT, double seconds, int size, double spare, out double blower, out double heated)
        {
            blower = 0.0; heated = 0.0;
            if (!(seconds > 0) || double.IsNaN(s.T)) return 0.0;
            double flow = Math.Min(HoseFlow(donorPsig, SteamTable.PsigAt(s.T), size), Math.Max(0.0, spare));   // lb an hour
            if (!(flow > 0)) return 0.0;
            bool lit = s.Mode != FireMode.Out || s.M > 0;
            double want = lit ? Math.Min(flow, Burn.BlowerSteamPerHs * b.Hs) : 0.0;
            blower = want;
            double dm = (flow - want) * seconds / 3600.0;
            double top = Math.Min(b.Ts, donorT);
            if (s.T < top && dm > 0)
            {
                double e0 = b.Heat(s.T, s.Water);
                double perLb = SteamTable.HgAt(donorT) - SteamTable.HfAt(s.T);
                double tn = b.TempOf(e0 + dm * perLb, s.Water);
                double lim = Math.Min(top, s.T + WarmCapFPerH * seconds / 3600.0);   // the donor's temperature, or the cap's rise if that is less
                if (tn >= lim) { tn = lim; dm = Math.Min(dm, Math.Max(0.0, (b.Heat(lim, s.Water) - e0) / perLb)); }
                s.T = tn;
                heated = dm;
            }
            return heated + want * seconds / 3600.0;
        }

        // The same for a fireless receiver: the steam goes into the store (water and heat), never past the donor's temperature, no rate cap. Returns the lb taken from the donor.
        // A long step (a skip) goes in slices of a minute at most, the flow worked again for each as the store's pressure rises, so an hour's step takes what the store can hold
        // and no more (the flow falls to nothing at level pressure), the way the same time in seconds would.
        internal static double Charge(Boiler b, ref BoilerState s, double donorPsig, double donorT, double seconds, int size, double spare)
        {
            if (!(seconds > 0) || double.IsNaN(s.T)) return 0.0;
            double left = seconds, taken = 0.0, ceiling = Math.Min(b.Ts, donorT);
            while (left > 1e-9 && s.T < ceiling)
            {
                double h = Math.Min(60.0, left);
                double flow = Math.Min(Math.Max(0.0, spare), HoseFlow(donorPsig, SteamTable.PsigAt(s.T), size));
                double dm = flow * h / 3600.0;
                if (!(dm > 0)) break;
                double t = s.T, w = s.Water;
                Fireless.AddFrom(b, ref t, ref w, dm, donorT);
                s.T = t; s.Water = w;
                taken += dm;
                left -= h;
            }
            return taken;
        }
    }

    // Passenger steam heat, the game-free half.
    //  - Outside temperature: the real daily highs and lows of the Sylva area, NC (Cullowhee, USC00312200), 1940-04-01 to 1959-12-31 (Weather/Cullowhee-daily-1940-1959.csv, NOAA GHCN-Daily),
    //    read by the game's own date (TimeWeather.StartDateTime, a constant 1940-04-01, + Day x 24 + Hours). A third-party map's pack may ship realistic-fuel-use-weather.csv in the same form beside its
    //    Definitions.json (Packs.MapPackFolders and HeatTable.LoadWeather say which pack); the file is one start line then a high,low line a day from 1940-04-01, and its last line must be a Dec 31
    //    of 1941 or later, so a file that lost or gained a day is refused rather than read a day out of step. Past the file's end its years repeat (the loop is the file's own whole years: 20 for the
    //    shipped table; a Feb 29 with no leap day in its source year reads Feb 28; Jan to Mar of the first repeat has no 1940 rows, so those months read 1941's, [E]). Within a day the air is a half-cosine from yesterday's high (15:30) down to today's low (06:00) up to today's high and down to tomorrow's low,
    //    continuous across midnight [E, the dig names the hours only].
    //  - A heated car draws 2.85 lb of steam an hour for each F that 70 F is over the outside air [S, Railway Age 1927, Intl Railway Congress Bulletin May 1928, a steel coach], times a type factor
    //    [E], 10 percent more for rain [E], and nothing at 70 F or more. A train's total is its cars' sum plus 10 percent line loss [E].
    //  - The line's reducing valve: 40 psig carries 8 cars, 5 psig more each car after [S, the 1912 rule]; the valve's setting tops out at 130 psig [S, 1927 test]; a source whose own pressure is
    //    lower tops out there. Cars farther down the line than that are not heated.
    //  - A diesel's steam generator burns 10.4 gal of diesel for every 1,000 lb of steam [E] estimated: a thermal check (about 74 percent boiler efficiency) gives a band of 9 to 13 gal per 1,000 lb; the Amtrak OK-4625 figure it was first taken from (30 gal at 2,894 lb an hour) is unverified, another snippet rates that unit at 2,000 lb an hour.
    // Station steam: at the big stations a passenger car standing at the platform is heated by the station's own steam line, free, with no engine (EMD E9 Operating
    // Manual 1954 has a "connection to the yard steam line" for a train standing at a terminal). Everywhere else a car is heated only by a running engine's steam. THE LIST: the passenger stop
    // components (the keys under "ops.stations" in the stock map's Data/Map.json (nc-bryson-terrain pack, 0.6.3; the 0.6.2 file had them as the keys of a depot's
    // "components"), which the game makes PassengerStop.identifier from: IndustryDataLoader.CreatePassengerStop in 0.6.3. THE LIST IS A DESIGN CHOICE (Sylva, Whittier and Bryson, then
    // Andrews, then Dillsboro); it is not a rule from the map's figures: the other stops, the flag stops among them, are not on it. Adding a station is one entry here and the README line.
    internal static class StationSteam
    {
        internal static readonly string[] Stops = { "sylva", "whittier", "bryson", "andrews", "dillsboro" };
        // a car counts as standing when it has been stopped this long, game seconds: the game's own test for a stopped passenger car (PassengerStop.IsStopped, Car.IsStopped(10f))
        internal const double StoppedSeconds = 10.0;
        internal static bool IsStop(string stopIdentifier)
        {
            if (stopIdentifier == null) return false;
            for (int i = 0; i < Stops.Length; i++) if (string.Equals(Stops[i], stopIdentifier, StringComparison.Ordinal)) return true;
            return false;
        }
        // The station heats a car when it is stopped on one of the stop's spans long enough (or coupled to such a car, which the caller finds); the engine heats it otherwise
        internal static bool Heats(bool onStationSpan, double stoppedSeconds) => onStationSpan && stoppedSeconds >= StoppedSeconds;
    }

    internal static class Heat
    {
        internal const double InsideF = 70.0, CoachLbHPerF = 2.85, LineLoss = 0.10, RainBump = 0.10, GenGalPer1000Lb = 10.4;
        internal const double MinLinePsig = 40.0, MaxLinePsig = 130.0, PsigPerCar = 5.0;
        internal const int FreeCars = 8;
        internal const double GeneratorPsig = 200.0;   // a steam generator makes steam at 200 psig [E, from the same unverified OK-4625 figure]; the line valve tops out lower
        // the day's curve: the low at 06:00, the high at 15:30
        internal const double LowHour = 6.0, HighHour = 15.5;
        // the setting's words, the first the default (Auto: on with Passenger Classes installed)
        internal static readonly string[] SettingNames = { "Auto", "On", "Off" };
        internal const int SettingDefault = 0;
        internal const string PassengerClassesFeed = "passenger-classes";

        // The setting as the feed says it: "auto", "on" or "off" (null and any other word are auto, as HeatOn reads them).
        internal static string SettingWord(string setting) =>
            string.Equals(setting, "On", StringComparison.OrdinalIgnoreCase) ? "on" : string.Equals(setting, "Off", StringComparison.OrdinalIgnoreCase) ? "off" : "auto";

        // Whether the heat is on: On and Off are the player's word. Auto follows Passenger Classes: on when it is installed and its own Steam heat switch is on (a
        // Passenger Classes with no such key counts as on). An unknown word is Auto.
        internal static bool HeatOn(string setting, bool passengerClassesInstalled, bool passengerClassesSteamHeat)
        {
            if (string.Equals(setting, "On", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(setting, "Off", StringComparison.OrdinalIgnoreCase)) return false;
            return passengerClassesInstalled && passengerClassesSteamHeat;
        }

        // Whether the setting is Auto (the only word that looks at Passenger Classes at all)
        internal static bool IsAuto(string setting) => SettingWord(setting) == "auto";

        // ---- the car kinds ----
        internal const int None = 0, Coach = 1, CoachLight = 2, Sleeper = 3, SleeperLight = 4, Parlor = 5, Diner = 6, Baggage = 7, Rpo = 8;
        internal static readonly string[] KindNames = { "none", "coach", "lightweight coach", "sleeper", "lightweight sleeper", "parlor", "diner", "baggage", "mail" };
        private static readonly double[] Factors = { 0.0, 1.00, 0.85, 1.15, 1.00, 1.10, 1.20, 0.40, 0.70 };   // the dig's factors on the coach [E]
        internal const double KitchenLbH = 50.0;   // a diner's kitchen, steam an hour while the car is heated [E, no source]
        internal static double Factor(int kind) => kind > None && kind < Factors.Length ? Factors[kind] : 0.0;

        // The kind of a car from its car type text, its definition id and whether its definition has a passenger load slot (the game's IsPassengerCar). The game's own cars: PB (coach,
        // heavyweight or by its id lightweight), PBO (observation, a parlor's factor), CB (baggage); the rest is for the mod cars whose type text or id says it. A car that is none of
        // them has no steam line in the model (None): freight, tenders, engines, work cars.
        internal static int KindOf(string carType, string id, bool passengerSlot)
        {
            string t = carType ?? "", i = (id ?? "").ToLowerInvariant();
            if (t.StartsWith("CB", StringComparison.Ordinal)) return Baggage;
            if (t.StartsWith("RPO", StringComparison.Ordinal)) return Rpo;
            if (i.Contains("diner")) return Diner;
            if (!passengerSlot) return None;
            bool light = i.Contains("lightweight") || i.Contains("-lw-") || i.EndsWith("-lw", StringComparison.Ordinal);
            // Passenger Classes' twins: ashenmare/sl- is a sleeper (of the heavyweight coach), ashenmare/fc- a first-class car (a parlor); both keep the coach's car type
            if (i.Contains("sleeper") || t.StartsWith("PS", StringComparison.Ordinal) || i.StartsWith("ashenmare/sl-", StringComparison.Ordinal)) return light ? SleeperLight : Sleeper;
            if (t == "PBO" || t.StartsWith("PO", StringComparison.Ordinal) || t.StartsWith("PP", StringComparison.Ordinal) || i.Contains("parlor") || i.StartsWith("ashenmare/fc-", StringComparison.Ordinal)) return Parlor;
            return light ? CoachLight : Coach;
        }

        // ---- the draw ----

        // One car's steam an hour at this outside temperature, lb, before line loss. 0 at 70 F or more, for a car with no steam line, and for an unknown temperature.
        internal static double CarLbH(int kind, double outsideF, bool rain)
        {
            if (kind <= None || kind >= Factors.Length || double.IsNaN(outsideF) || !(outsideF < InsideF)) return 0.0;
            return CoachLbHPerF * Factors[kind] * (InsideF - outsideF) * (rain ? 1.0 + RainBump : 1.0) + (kind == Diner ? KitchenLbH : 0.0);
        }

        // The same car's share of the train's steam with the line loss (the cars' shares add up to the train's total).
        internal static double CarShareLbH(int kind, double outsideF, bool rain) => CarLbH(kind, outsideF, rain) * (1.0 + LineLoss);

        // The most cars the line serves from a source whose own pressure is psig: none under 40, 8 at 40, 5 psig more each car after, the valve's top 130 (26 cars).
        internal static int MaxCars(double psig)
        {
            if (double.IsNaN(psig) || !(psig >= MinLinePsig)) return 0;
            return FreeCars + (int)Math.Floor((Math.Min(psig, MaxLinePsig) - MinLinePsig) / PsigPerCar + 1e-9);
        }

        // Diesel an hour a steam generator burns to make that steam, gallons.
        internal static double GenGalPerH(double steamLbH) => Math.Max(0.0, steamLbH) * GenGalPer1000Lb / 1000.0;

        // Rain in the game's weather ids: Rain 5, RainLight 9, RainMedium 10, RainSpray 11, RainStorm 12.
        internal static bool IsRain(int weatherId) => weatherId == 5 || (weatherId >= 9 && weatherId <= 12);

        // A step longer than this is worked over its whole span (a sleep or a skip hands the engine an hour or a day at once), the air taken at the middle of each minute of it.
        internal const double LongStepSeconds = 90.0, SliceSeconds = 60.0;
        internal const int MaxSlices = 1440;

        // The air a step of `seconds` ending at game hour `endHours` is worked at: the air at its end for an ordinary step, and for a long one 70 F less the MEAN of how far 70 F is over the
        // air across the step (an hour of a morning's rise is not charged at the air it ended in), 70 F when it never was. A draw is that deficit times a car's share, so the mean deficit is
        // the whole of it (a diner's kitchen steam is the one term that isn't, and is counted for the step if any of it was cold).
        internal static double MeanOutsideF(double endHours, double seconds)
        {
            if (!(seconds > LongStepSeconds)) return OutsideF(endHours);
            int n = (int)Math.Min((double)MaxSlices, Math.Ceiling(seconds / SliceSeconds));
            double span = seconds / 3600.0, h = span / n, start = endHours - span, sum = 0.0;
            for (int k = 0; k < n; k++)
            {
                double t = OutsideF(start + (k + 0.5) * h);
                if (double.IsNaN(t)) return double.NaN;
                sum += Math.Max(0.0, InsideF - t);
            }
            double mean = sum / n;
            return mean > 0.0 ? InsideF - mean : InsideF;
        }

        // ---- the steam generator ----
        // A diesel's generator has a ceiling in lb of steam an hour and a water tank, by model. The rating of the Vapor OK-4625 is 2,750 lb/h [S, SD7 Operating Manual No. 2314 p.600: "rated
        // evaporative capacity of 2750 pounds per hour"]; an F7 A unit carries a 2,500 lb/h generator [S, Farrington 1951, EMD booklet]; a GP7 or GP9 the same 2,500 class with an 800 gal tank [S, Farrington 1951;
        // the 2,500 is inferred from the booklet's OCR "2,550"]; the E-units: one generator in service, 3,250 lb/h on the E8 and E9 (the OK-4630 the E8 Operator Manual, Manual 2311, section 6, draws and describes; its table of Vapor-Clarkson models is OK-4740 4,500, OK-4630 3,250, OK-4625 2,750, OK-4616 1,700;
        // the E9 Manual of 1954 says one large or two small generators may be furnished, two OK-4616 being 3,400) and 3,000 on the E7 (Manual 2300, section 6: the 4630 series rated 3,000, the 4616 1,600). Farrington 1951 says the E8 has two generators for a
        // 100 percent factor of safety, a spare and not a second ceiling, so the table does not add them [E, a standard fit chosen where the books list options]. Water: E7 1,200 gal [S, Manual 2300 general data]; E8 and E9 1,350 gal basic and 1,950 with the
        // hatch tank (Manual 2311 and the E9 Manual general data; Farrington 1951: the roof hatch holds a 600 gal tank, 1,950 a unit), both counted like the F7's. Water: SD7 1,200 gal [S, SD7 manual general data]; F7 A unit 500 gal vertical + 600 gal hatch tank = 1,100, B unit 1,200 + 600 = 1,800, both tanks
        // counted [S, F7 Operating Manual general data]. A model not in the table (the SW1 and the rest) has the F7's 2,500 lb/h and 1,200 gal [E]; no table row is a statement that the model
        // has no generator, only that nobody wrote one down (the mod has always let any diesel heat).
        // why an engine heats nothing (or less) now (Rec.HeatWhy): 0 it heats or is just not asked, 1 the train heat switch is Off, 2 the generator's tank is empty, 3 the heat is cut back for the grade (steam, HeatCut)
        internal const int WhyNone = 0, WhyOff = 1, WhyNoWater = 2, WhyCut = 3;   // WhyCut: a steam engine's heat is cut back for the grade (HeatCut)
        internal const double WaterLbPerGal = 8.34, TankFillGalPerMin = 100.0, TankLowHours = 1.0, DefaultCapLbH = 2500.0, DefaultTankGal = 1200.0;
        // model prefix, cap lb/h, tank gal; the longest prefix first, a match when no digit follows the prefix (as Burn.Is567)
        private static readonly string[] GenModels = { "fp7b", "fp9b", "f7b", "f9b", "fp7", "fp9", "f7", "f9", "sd7", "sd9", "gp7", "gp9", "e7", "e8", "e9" };
        private static readonly double[] GenCap = { 2500, 2500, 2500, 2500, 2500, 2500, 2500, 2500, 2750, 2750, 2500, 2500, 3000, 3250, 3250 };
        private static readonly double[] GenTank = { 1800, 1800, 1800, 1800, 1100, 1100, 1100, 1100, 1200, 1200, 800, 800, 1200, 1950, 1950 };
        private static int GenRow(string definitionId)
        {
            if (string.IsNullOrEmpty(definitionId)) return -1;
            string m = definitionId.ToLowerInvariant();
            int slash = m.LastIndexOf('/');
            if (slash >= 0) m = m.Substring(slash + 1);
            if (m.StartsWith("ld-", StringComparison.Ordinal)) m = m.Substring(3);
            for (int i = 0; i < GenModels.Length; i++)
            {
                string p = GenModels[i];
                if (m.StartsWith(p, StringComparison.Ordinal) && (m.Length == p.Length || !char.IsDigit(m[p.Length]))) return i;
            }
            return -1;
        }
        // The generator's ceiling for a model (the definition id, or its base model's), lb of steam an hour; the F7's for a model not in the table.
        internal static double GeneratorCapLbH(string definitionId) { int r = GenRow(definitionId); return r < 0 ? DefaultCapLbH : GenCap[r]; }
        // The generator's water tank for a model, gallons.
        internal static double TankGal(string definitionId) { int r = GenRow(definitionId); return r < 0 ? DefaultTankGal : GenTank[r]; }
        // Whether the model has a row of its own (the README names the rest).
        internal static bool HasGeneratorRow(string definitionId) => GenRow(definitionId) >= 0;

        // ---- the train line yields to traction ----
        // A fireman cut the train line on a hard grade: the cars lose a little heat, the engine keeps its steam. So on a STEAM engine, while it is working (its cylinders draw steam) and its boiler
        // pressure has fallen under load, the heat it gives is scaled down: all of it at 95 percent of the working pressure and over, none at 85 percent and under, a straight line between. It is
        // not a model of a real valve setting [E: no source for the percentages, the crew practice only]; the numbers are an example. Once the pressure has fallen under 95 percent while
        // working the cut stays on (Engaged) until the pressure is back to 97 percent, or the engine has not worked for 30 seconds and is back to 95, and the factor moves slowly: down by a twentieth
        // a second, up by a sixtieth, so a pressure that hovers on the line does not flicker the heat. A standing train, a coasting engine that never worked under 95 percent, station steam, a diesel
        // (its generator is separate) and the Heat valve (Off heats nothing, cut or not) are all as they were. The cars then cool on their own memory (Thermal) and the ride-average fare does the rest.
        // In src/Steam.cs and src/PaxHeat.cs too, the heat the engine's cars draw is the steam it is served at a ceiling of the factor times the heat it would give, solved by the whole consist's split
        // (Heat.Serve), so the cars short of it cool or are served by another able engine.
        internal static class HeatCut
        {
            internal static bool Off = false;   // the gate's seam: the cut is never made (a reference run with no cut)
            internal const double FullAt = 0.95, ZeroAt = 0.85, ReleaseAt = 0.97, IdleReleaseS = 30.0, DownPerS = 1.0 / 20.0, UpPerS = 1.0 / 60.0;
            // the factor the pressure alone asks for, 0 to 1 (NaN reads as full)
            internal static double Ramp(double pressureFraction) =>
                double.IsNaN(pressureFraction) ? 1.0 : Math.Max(0.0, Math.Min(1.0, (pressureFraction - ZeroAt) / (FullAt - ZeroAt)));
            // One step of `dt` seconds: the pressure as a fraction of the working pressure and whether the cylinders draw steam. Returns the factor now (kept in f); engaged and idleS are the state.
            internal static double Step(ref bool engaged, ref double f, ref double idleS, double pressureFraction, bool working, double dt)
            {
                if (double.IsNaN(f) || f < 0.0 || f > 1.0) f = 1.0;
                if (Off) { engaged = false; f = 1.0; idleS = 0.0; return 1.0; }
                dt = Math.Max(0.0, double.IsNaN(dt) ? 0.0 : dt);
                if (working) { idleS = 0.0; if (!engaged && pressureFraction < FullAt) engaged = true; }
                else idleS += dt;
                if (engaged && (pressureFraction >= ReleaseAt || (!working && idleS >= IdleReleaseS && pressureFraction >= FullAt))) engaged = false;
                double target = engaged ? Ramp(pressureFraction) : 1.0;
                f = target < f ? Math.Max(target, f - DownPerS * dt) : Math.Min(target, f + UpPerS * dt);
                return f;
            }
        }

        // The generator derated by the engine's condition like its pull: the cap times the factor the game applies to the locomotive's tractive effort
        // (Config.tractiveEffortMultForCondition.Evaluate(Condition), read live by the game side), kept in 0 to 1. NaN reads as no derate.
        internal static double DeratedCap(double capLbH, double conditionFactor) =>
            double.IsNaN(conditionFactor) ? capLbH : capLbH * Math.Max(0.0, Math.Min(1.0, conditionFactor));

        // A worn car needs more steam: 1.0 at condition 1, 1.5 at 0.
        internal static double WearFactor(double condition) => 1.0 + 0.5 * (1.0 - Math.Max(0.0, Math.Min(1.0, double.IsNaN(condition) ? 1.0 : condition)));

        // A car's inside temperature: the outside air plus the share of its need that the steam met times the rise to 70 F. At 70 F or more outside it is the outside air.
        internal static double InsideAt(double outsideF, double share)
        {
            if (double.IsNaN(outsideF) || double.IsNaN(share)) return double.NaN;
            if (!(outsideF < InsideF)) return outsideF;
            return outsideF + Math.Max(0.0, Math.Min(1.0, share)) * (InsideF - outsideF);
        }

        // ---- the generator's tank ----
        // gallons of water a steam rate uses in the seconds given, and the seconds a level lasts at a steam rate (an infinite time when none is drawn)
        internal static double WaterGal(double lbPerH, double seconds) => Math.Max(0.0, lbPerH) / WaterLbPerGal * Math.Max(0.0, seconds) / 3600.0;
        internal static double HoursLeft(double gal, double lbPerH) => lbPerH > 0.0 ? Math.Max(0.0, gal) * WaterLbPerGal / lbPerH : double.PositiveInfinity;
        // The tank's level after a step: it fills at a passenger stop (fillGalPerMin, the setting; TankFillGalPerMin is its default) and the generator draws `drawLbPerH`; never past the tank or under empty. `lasted` is the part of the step the
        // water covered (seconds, at most `seconds`): the steam and the diesel are charged for that time only. A skip that empties the tank charges the time it lasted, not the day.
        internal static double TankStep(double gal, double tankGal, double drawLbPerH, double seconds, bool atStop, double fillGalPerMin, out double lasted)
        {
            lasted = Math.Max(0.0, seconds);
            double level = Math.Max(0.0, Math.Min(tankGal, double.IsNaN(gal) ? tankGal : gal));
            double fill = atStop ? Math.Max(0.0, fillGalPerMin) / 60.0 : 0.0;           // gal per s
            double use = Math.Max(0.0, drawLbPerH) / WaterLbPerGal / 3600.0;  // gal per s
            double net = fill - use;
            if (net >= 0.0) return Math.Min(tankGal, level + net * lasted);
            double toEmpty = level / -net;
            if (toEmpty >= lasted) return level + net * lasted;
            lasted = toEmpty;
            return 0.0;
        }
        // The pounds the water adds to the car, against the stock weight. The game's stock empty weights are the manuals' "fully loaded" weights (F7 230,000 lb, SD7 360,000 lb), which carry a
        // full tank, so the adjustment is the water under full: 0 at a full tank, minus the tank's weight at empty.
        internal static double TankWeightLb(double gal, double tankGal) => (Math.Max(0.0, Math.Min(tankGal, double.IsNaN(gal) ? tankGal : gal)) - tankGal) * WaterLbPerGal;

        // ---- who heats which car ----
        // The consist as arrays in its own order (index 0 to n-1 along the logical ends). kind[i] is a car's kind (0 for a car with no steam line), able[i] true for an engine that can heat
        // now, psig[i] its line pressure, cap[i] its generator's steam ceiling now in lb an hour with the line loss in (null: none, a boiler's own pressure is its limit), cond[i] a car's condition
        // 0 to 1 (null: new). The WHOLE consist is worked out, the same whichever engine asks and whichever way it is read, so every car's steam has known payers: the cars in order of how near
        // they are to their nearest able engine (a tie to the lower index), each taking its need from its nearest engine that has steam and line left, then the next nearest for what is left (a
        // car can be served by two engines in part). An engine's line serves PsigCars(psig) cars from it outward on each side (a car it serves in any part counts). need = CarShareLbH x
        // WearFactor(condition) (line loss in). For the engine at `self` (it must be able, with a cap above 0) share[i] gets the lb an hour it gives car i, served[i] the cars it gives some
        // to (a car that needs none at 70 F or more is served by its nearest engine with line left, drawing nothing); frac[i] (null: not asked) each car's whole served fraction from every
        // engine, and `short` the cars whose nearest able engine is `self` and that are not fully served. Returns the cars `self` serves.
        private static double[] _need = new double[0], _left = new double[0];
        private static int[] _md = new int[0], _cnt = new int[0], _eng = new int[0];
        private static bool[] _vis = new bool[0];
        // `demand` (null: the old steady need of every car at this air) is each car's own steam an hour with the line loss in, from its remembered temperature (Thermal): a cold car asks for its
        // warm-up draw. With it null the answer is the old steady one bit for bit (tests keep it as the oracle).
        internal static int Serve(int[] kind, bool[] able, double[] psig, double[] cap, double[] cond, int n, int self, double outsideF, bool rain,
                                  double[] share, bool[] served, double[] frac, out int short_, double[] demand = null, bool[] first = null)
        {
            short_ = 0;
            for (int i = 0; i < n; i++) { share[i] = 0.0; served[i] = false; if (frac != null) frac[i] = 0.0; }
            if (self < 0 || self >= n || !able[self] || (cap != null && !(cap[self] > 0.0))) return 0;
            if (_need.Length < n) { _need = new double[n]; _left = new double[n]; _md = new int[n]; _cnt = new int[2 * n]; _eng = new int[n]; _vis = new bool[n]; }
            int m = 0;
            bool anyFirst = false;   // Heater car first: a source marked first, able now, is every car's first payer, whatever its distance
            for (int i = 0; i < n; i++) if (able[i] && (cap == null || cap[i] > 0.0)) { _eng[m++] = i; _left[i] = cap == null ? double.PositiveInfinity : cap[i]; _cnt[2 * i] = 0; _cnt[2 * i + 1] = 0; if (first != null && first[i]) anyFirst = true; }
            int cars = 0, maxd = 0;
            for (int j = 0; j < n; j++)
            {
                _md[j] = int.MaxValue; _need[j] = -1.0;
                if (kind[j] <= None) continue;
                int d = int.MaxValue;
                for (int k = 0; k < m; k++) if (!anyFirst || first[_eng[k]]) d = Math.Min(d, Math.Abs(j - _eng[k]));   // the cars are taken in order of their distance to the first payers when there are any
                _md[j] = d;
                _need[j] = demand != null ? Math.Max(0.0, demand[j]) : CarShareLbH(kind[j], outsideF, rain) * WearFactor(cond == null ? 1.0 : cond[j]);
                if (d != int.MaxValue) { cars++; if (d > maxd) maxd = d; }
            }
            int done = 0, mine = 0;
            for (int dist = 1; dist <= maxd && done < cars; dist++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (_md[j] != dist) continue;
                    done++;
                    double remaining = _need[j], want = remaining;
                    for (int k = 0; k < m; k++) _vis[k] = false;
                    bool any = false;
                    int lastServed = -1, lastReach = -1, firstPayer = -1;   // the shortage is the first payer's (the nearest engine) with no Heater car first, as before; with it the shortage is the last payer's that served the car (else the last that could reach it, else the first payer)
                    for (int rank = 0; rank < m; rank++)
                    {
                        int best = -1, bd = int.MaxValue; bool bf = false;
                        for (int k = 0; k < m; k++)
                        {
                            if (_vis[k]) continue;
                            int dd = Math.Abs(j - _eng[k]);
                            bool fk = anyFirst && first[_eng[k]];
                            if (best < 0 || (fk && !bf) || (fk == bf && dd < bd)) { bd = dd; best = k; bf = fk; }   // first payers before the rest, then the nearest; ascending index: the first of an equal distance is the lower index
                        }
                        _vis[best] = true;
                        int e = _eng[best];
                        int side = j < e ? 0 : 1;
                        if (rank == 0) firstPayer = e;
                        if (_cnt[2 * e + side] >= MaxCars(psig[e])) continue;
                        lastReach = e;
                        if (want > 0.0)
                        {
                            if (!(_left[e] > 0.0)) continue;
                            double g = Math.Min(remaining, _left[e]);
                            _left[e] -= g; remaining -= g;
                            _cnt[2 * e + side]++;
                            lastServed = e;
                            any = true;
                            if (e == self) { share[j] += g; served[j] = true; mine++; }
                            if (remaining <= 1e-9) { remaining = 0.0; break; }
                        }
                        else
                        {
                            _cnt[2 * e + side]++;
                            any = true;
                            if (e == self) { served[j] = true; mine++; }
                            break;
                        }
                    }
                    if (frac != null) frac[j] = want > 0.0 ? Math.Max(0.0, Math.Min(1.0, (want - remaining) / want)) : (any ? 1.0 : 0.0);
                    if (want > 0.0 && remaining > 1e-9 && (anyFirst ? (lastServed >= 0 ? lastServed : lastReach >= 0 ? lastReach : firstPayer) : firstPayer) == self) short_++;
                }
            }
            return mine;
        }
        // ---- the outside air ----
        internal static readonly DateTime Start = new DateTime(1940, 4, 1);   // TimeWeather.StartDateTime
        private static short[] _hi = new short[0], _lo = new short[0];
        private static int _years = 20;   // the loop: the table's own whole years (its first year to the year of its last day)
        internal static int Days => _hi.Length;
        internal static int LoopYears => _years;
        internal const string MapFileName = "realistic-fuel-use-weather.csv";
        internal const int MaxDays = 40000;   // about 109 years: more is not a daily table of any map's time

        // The table emptied (a world load's: statics outlive a mod-set change, and a second world may be on another map)
        internal static void Clear() { _hi = new short[0]; _lo = new short[0]; _years = 20; }

        internal static bool Load(string text) => Load(text, out string _);

        // Reads the table: comment lines (#), "start,1940-04-01", then one "high,low" line a day, whole degrees F, the last day a Dec 31 of 1941 or later. False for anything else (the table is
        // left empty), with `error` naming the first bad line ("line 12: ...") or what is wrong with the whole.
        internal static bool Load(string text, out string error)
        {
            Clear();
            error = null;
            var hi = new List<short>(8000); var lo = new List<short>(8000);
            bool started = false;
            string[] lines = (text ?? "").Split('\n');
            for (int ln = 0; ln < lines.Length; ln++)
            {
                string line = lines[ln].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split(',');
                if (!started)
                {
                    DateTime d;
                    if (p.Length != 2 || p[0] != "start" || !DateTime.TryParseExact(p[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d != Start)
                    { error = "line " + (ln + 1) + ": the first line must be start,1940-04-01"; return false; }
                    started = true; continue;
                }
                short h, l;
                if (p.Length != 2 || !short.TryParse(p[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out h) || !short.TryParse(p[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out l))
                { error = "line " + (ln + 1) + ": expected a day as high,low in whole degrees F"; return false; }
                if (h < l) { error = "line " + (ln + 1) + ": the high is under the low"; return false; }
                if (h > 140 || l < -80) { error = "line " + (ln + 1) + ": a temperature out of range (-80 to 140 F)"; return false; }
                if (hi.Count >= MaxDays) { error = "line " + (ln + 1) + ": more than " + MaxDays + " days"; return false; }
                hi.Add(h); lo.Add(l);
            }
            if (!started) { error = "no start line"; return false; }
            if (hi.Count == 0) { error = "no day lines"; return false; }
            DateTime last = Start.AddDays(hi.Count - 1);
            if (last.Month != 12 || last.Day != 31 || last.Year < Start.Year + 1)
            { error = "the " + hi.Count + " days end on " + last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ", not on a Dec 31 of 1941 or later (a day is missing or extra)"; return false; }
            _hi = hi.ToArray(); _lo = lo.ToArray(); _years = last.Year - Start.Year + 1;
            return true;
        }

        // Which weather file a loaded map's packs give. `files` are (pack identifier, full path of its realistic-fuel-use-weather.csv), the loaded map's own pack first, then the packs its map layers
        // come from, topmost layer first; the first whose file exists wins. A pack listed twice (one pack, two map definitions) counts once. `ignored` gets the identifiers of the other packs that also
        // have the file. Returns the winner's index in `files`, or -1 for none (the shipped table then).
        internal static int PickMapFile(IList<KeyValuePair<string, string>> files, Func<string, bool> exists, List<string> ignored)
        {
            int pick = -1;
            var seen = new List<string>();
            for (int i = 0; files != null && i < files.Count; i++)
            {
                string path = files[i].Value ?? "";
                bool dup = false;
                for (int k = 0; k < seen.Count; k++) if (string.Equals(seen[k], path, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (dup) continue;
                seen.Add(path);
                if (!exists(path)) continue;
                if (pick < 0) pick = i; else if (ignored != null) ignored.Add(files[i].Key);
            }
            return pick;
        }

        internal static bool IsLeap(int y) => y % 4 == 0 && (y % 100 != 0 || y % 400 == 0);

        // The table row a calendar date reads: the date itself inside the table, else the date moved back a whole loop (the table's years) at a time into the table's years (Feb 29 reads Feb 28 where the source year
        // has no leap day; a date that lands before the table's first day, Jan to Mar 1940, reads the same day of the next year).
        internal static int RowFor(DateTime date)
        {
            int n = _hi.Length;
            if (n == 0) return -1;
            DateTime end = Start.AddDays(n);   // the first day past the table
            if (date < Start) return 0;
            if (date < end) return (int)(date - Start).TotalDays;
            int y = Start.Year + (date.Year - Start.Year) % _years, m = date.Month, d = date.Day;
            for (int tries = 0; tries < 3; tries++)
            {
                int dd = m == 2 && d == 29 && !IsLeap(y) ? 28 : d;
                DateTime t = new DateTime(y, m, dd);
                if (t >= Start && t < end) return (int)(t - Start).TotalDays;
                y++;
            }
            return 0;
        }

        // The tender's water temperature, F, for the boiler's feed (weather): the mean of the air over the 24 hours before game hour `endHours` (hourly middles). [E] A tank of water holds a
        // day's weather, not the hour's: it is warmer than a cold night's air and cooler than an afternoon's. A trailing day, so it moves smoothly (a calendar day's mean would step at midnight).
        // NaN with no table.
        internal const double FeedLagHours = 24.0;
        internal static double FeedWaterF(double endHours)
        {
            double sum = 0.0;
            int n = (int)FeedLagHours;
            for (int k = 0; k < n; k++)
            {
                double t = OutsideF(endHours - FeedLagHours + k + 0.5);
                if (double.IsNaN(t)) return double.NaN;
                sum += t;
            }
            return sum / n;
        }

        // The air temperature, F, at game hour h counted from the game's start (Day x 24 + Hours): NaN with no table.
        internal static double OutsideF(double hours)
        {
            if (_hi.Length == 0 || double.IsNaN(hours) || double.IsInfinity(hours)) return double.NaN;
            double day = Math.Floor(hours / 24.0), h = hours - day * 24.0;
            DateTime date = Start.AddDays(day);
            int r = RowFor(date), rp = day > 0 ? RowFor(date.AddDays(-1)) : r, rn = RowFor(date.AddDays(1));
            double lo = _lo[r], hi = _hi[r], a, b, f;
            if (h < LowHour) { a = _hi[rp]; b = lo; f = (h + 24.0 - HighHour) / (24.0 - HighHour + LowHour); }
            else if (h < HighHour) { a = lo; b = hi; f = (h - LowHour) / (HighHour - LowHour); }
            else { a = hi; b = _lo[rn]; f = (h - HighHour) / (24.0 - HighHour + LowHour); }
            return a + (b - a) * (1.0 - Math.Cos(Math.PI * f)) / 2.0;
        }
    }

    // ---- the car's own temperature ----
    // A passenger car keeps its inside temperature T. Each step: C dT/dt = Q - UA (T - air), all in lb of steam an hour (a pound of low-pressure steam is about 970 BTU, so UA = 2.85 lb/h/F x the
    // kind factor is 2,765 BTU/h/F x the factor; the unit cancels in tau). UA is the car's heat loss as the old steady model had it (CoachLbHPerF x factor, x1.1 in rain, x the wear factor of a worn car);
    // C = tau x UA (no rain, no wear: mass does not change), so tau = C/UA is the time constant in hours. The tau is by KIND (Heat.KindOf from the definition id and car type): the heavyweight coach, the
    // sleeper, the parlor/observation and the diner 3.0 h; the lightweight coach and lightweight sleeper (a definition id with "lightweight", "-lw-" or ending "-lw") 2.0 h; baggage and mail 1.5 h [E: the dig
    // computed 2.5 and 1.7 from the car's weights and rounded up for a standing car, which loses less than the moving-train UA; these are the figures used, 3.0 / 2.0 / 1.5].
    // The steam it may take: a car under its target takes up to WarmCapMult (2.0) x its own 0 F steady need, 2.85 x factor x 70 x wear = 399 lb/h x factor, however warm the air (the radiation's
    // capacity), until it reaches the target (70 F, no overshoot); at the target it takes the steady need that holds it there (what the old model drew); above the target (warm air) it takes none.
    // A diner's kitchen steam is a flat draw beside the car's (Heat.KitchenLbH) that never enters its temperature. Station steam (StationSteam, a free line at a few platforms) is a FLOOR: it keeps a
    // standing car from falling under StationHoldF (60 F, the practice the dig found: stand-by thermostats near 60) and warms a colder one to it at the same capacity, for nothing; an engine's steam is
    // what takes the car on from there to 70.
    internal static class Thermal
    {
        internal const double TargetF = Heat.InsideF, StationHoldF = 60.0, WarmCapMult = 2.0;
        internal const double TauHeavyH = 3.0, TauLightH = 2.0, TauBaggageH = 1.5;
        // The comfort a fare reads (Passenger Classes' curve: full marks at 70, no penalty until below 62): +1 at 70 F and over, sliding to 0 at 62, then to -1 at 50 and under.
        // The mod publishes its integral over time per car (comfortSeconds) so a fare can use the average over a ride. THE SAME THREE NUMBERS ARE IN Passenger Classes' Logic.Comfort.
        internal const double ComfortFullF = 70.0, ComfortZeroF = 62.0, ComfortCutFullF = 50.0;
        // a car left alone this long is at the air (a heated one at its floor): the coast starts no earlier than this before now; one slice of the air an hour
        internal const double MaxCoastHours = 72.0, CoastSliceSeconds = 3600.0;
        // a step longer than this many slices is worked in this many (10 minutes each at most a day: the engine's skip)
        internal const double HeatSliceSeconds = 600.0;
        internal const int MaxHeatSlices = 144;
        // a rate of change under this many F an hour reads "steady"
        internal const double SteadyFPerHour = 0.5;

        internal static double TauHours(int kind)
        {
            switch (kind)
            {
                case Heat.CoachLight: case Heat.SleeperLight: return TauLightH;
                case Heat.Baggage: case Heat.Rpo: return TauBaggageH;
                case Heat.Coach: case Heat.Sleeper: case Heat.Parlor: case Heat.Diner: return TauHeavyH;
                default: return 0.0;
            }
        }
        internal static double Ua0(int kind) => Heat.CoachLbHPerF * Heat.Factor(kind);
        internal static double RainFactor(bool rain) => rain ? 1.0 + Heat.RainBump : 1.0;
        // heat loss, lb of steam an hour a degree F, now
        internal static double Ua(int kind, bool rain, double wear) => Ua0(kind) * RainFactor(rain) * wear;
        // the thermal mass, lb of steam a degree F
        internal static double MassLbPerF(int kind) => TauHours(kind) * Ua0(kind);
        // the car's time constant now, hours (rain and wear raise the loss, not the mass)
        internal static double TauNow(int kind, bool rain, double wear) => TauHours(kind) / (RainFactor(rain) * wear);
        // the most steam an hour the car takes below its target, lb (before the line loss): 2.0 x its 0 F steady need
        internal static double CapLbH(int kind, double wear) => WarmCapMult * Ua0(kind) * TargetF * wear;
        // the steady need at the target, lb an hour (before the line loss): 0 at the target's air or warmer
        internal static double SteadyLbH(int kind, double outF, bool rain, double wear) => outF < TargetF ? Ua(kind, rain, wear) * (TargetF - outF) : 0.0;
        // a diner's kitchen steam while it is cold enough to heat, lb an hour (the old model's, worn with the car)
        internal static double KitchenLbH(int kind, double outF, double wear) => kind == Heat.Diner && outF < TargetF ? Heat.KitchenLbH * wear : 0.0;

        internal static double Comfort(double t)
        {
            if (double.IsNaN(t)) return 0.0;
            if (t >= ComfortFullF) return 1.0;
            if (t >= ComfortZeroF) return (t - ComfortZeroF) / (ComfortFullF - ComfortZeroF);
            if (t > ComfortCutFullF) return (t - ComfortZeroF) / (ComfortZeroF - ComfortCutFullF);
            return -1.0;
        }

        private static readonly double[] Cut = new double[6];
        // The integral over `hours` of Comfort(T(t)) for T moving from t0 toward ta with time constant tau (hours): T(t) = ta + (t0 - ta) e^(-t/tau). Worked exactly: the time T crosses each of the three
        // corners is solved, and over each stretch between them Comfort is linear in T, whose integral is known. Result in hours (so a stretch at +1 for an hour is 1).
        internal static double ComfortIntegral(double t0, double ta, double tau, double hours)
        {
            if (!(hours > 0.0)) return 0.0;
            if (!(tau > 0.0)) return Comfort(t0) * hours;
            double d0 = t0 - ta;
            int n = 0;
            Cut[n++] = 0.0;
            if (d0 != 0.0)
            {
                for (int b = 0; b < 3; b++)
                {
                    double corner = b == 0 ? ComfortCutFullF : b == 1 ? ComfortZeroF : ComfortFullF;
                    double r = (corner - ta) / d0;
                    if (r > 0.0 && r < 1.0) { double th = -tau * Math.Log(r); if (th > 0.0 && th < hours) Cut[n++] = th; }
                }
            }
            Cut[n++] = hours;
            for (int i = 1; i < n; i++) { double v = Cut[i]; int j = i - 1; while (j >= 0 && Cut[j] > v) { Cut[j + 1] = Cut[j]; j--; } Cut[j + 1] = v; }
            double sum = 0.0;
            for (int i = 0; i + 1 < n; i++)
            {
                double s = Cut[i], e = Cut[i + 1], len = e - s;
                if (!(len > 0.0)) continue;
                double tm = ta + d0 * Math.Exp(-(s + e) / 2.0 / tau);
                if (tm >= ComfortFullF) { sum += len; continue; }
                if (tm <= ComfortCutFullF) { sum -= len; continue; }
                double intT = ta * len + d0 * tau * (Math.Exp(-s / tau) - Math.Exp(-e / tau));   // the integral of T over the stretch
                double slope = tm >= ComfortZeroF ? 1.0 / (ComfortFullF - ComfortZeroF) : 1.0 / (ComfortZeroF - ComfortCutFullF);
                sum += slope * (intT - ComfortZeroF * len);
            }
            return sum;
        }

        // one stretch of exponential motion: T from `t` toward `ta`, at most `hMax` hours, ending early when T reaches `stop` (NaN: none). Returns the hours used; `reached` says it stopped at `stop`.
        private static double Piece(ref double t, double ta, double tau, double hMax, double stop, ref double comfortH, out bool reached)
        {
            reached = false;
            double used = hMax;
            if (!double.IsNaN(stop))
            {
                double d0 = t - ta, ds = stop - ta;
                if (d0 != 0.0 && ds / d0 > 0.0 && ds / d0 < 1.0)
                {
                    double th = -tau * Math.Log(ds / d0);
                    if (th < hMax) { used = th; reached = true; }
                }
            }
            comfortH += ComfortIntegral(t, ta, tau, used);
            t = reached ? stop : ta + (t - ta) * Math.Exp(-used / tau);
            return used;
        }

        // One car's step. t0 is its temperature at the start, `seconds` the step, outF the air (held through it), `availLbH` the steam an hour the engines can give it (before the line loss, the diner's
        // kitchen out; +Infinity: all it asks), floorF the station's floor (NaN: none). Gives the temperature at the end, the steam that went into the car (lb, before the line loss), the integral of
        // Comfort over the step (seconds), and the seconds the car was under steam or held at the station's floor. With availLbH infinite the car warms at its cap to the target in the time that takes
        // (solved, never stepped past) and holds there; with 0 it only loses heat; in between it follows the thermostat with that much steam. Exact for a constant air, so one long step and many short ones agree.
        internal static void Advance(double t0, int kind, double outF, bool rain, double wear, double availLbH, double floorF, double seconds,
                                     out double t1, out double steamLb, out double comfortS, out double heldS)
        {
            t1 = t0; steamLb = 0.0; comfortS = 0.0; heldS = 0.0;
            if (!(seconds > 0.0) || kind <= Heat.None || double.IsNaN(t0) || double.IsNaN(outF)) return;
            if (double.IsNaN(availLbH) || availLbH < 0.0) availLbH = 0.0;
            double hl = seconds / 3600.0, comfortH = 0.0, heldH = 0.0, steam = 0.0;
            double ua = Ua(kind, rain, wear), tau = TauNow(kind, rain, wear), cap = CapLbH(kind, wear), steady = SteadyLbH(kind, outF, rain, wear);
            bool warmAir = !(outF < TargetF), hasFloor = !double.IsNaN(floorF);
            double t = t0;
            bool reached;
            if (hasFloor && outF < floorF && t < floorF - 1e-9)
            {
                // the station's line warms it, free, at the same capacity, to the floor
                double used = Piece(ref t, outF + cap / ua, tau, hl, floorF, ref comfortH, out reached);
                heldH += used; hl -= used;
            }
            for (int guard = 0; hl > 1e-12 && guard < 8; guard++)
            {
                bool below = t < TargetF - 1e-9, above = t > TargetF + 1e-9;
                double q = warmAir ? 0.0 : below ? Math.Min(availLbH, cap) : above ? 0.0 : Math.Min(availLbH, steady);
                double ta = outF + q / ua, stop = double.NaN;
                if (hasFloor && t <= floorF + 1e-9 && ta < t)
                {
                    // already at the floor and losing heat: the station holds it there for the rest of the step, the engine's steam going on beside it
                    t = floorF; comfortH += Comfort(floorF) * hl; steam += q * hl; heldH += hl; hl = 0.0;
                    break;
                }
                if (ta > t) { if (below && !warmAir && ta > TargetF) stop = TargetF; }
                else if (ta < t)
                {
                    if (above && !warmAir) stop = TargetF;
                    else if (hasFloor && t > floorF + 1e-9 && ta < floorF) stop = floorF;
                }
                double used = Piece(ref t, ta, tau, hl, stop, ref comfortH, out reached);
                steam += q * used; if (q > 0.0) heldH += used;
                hl -= used;
                if (reached && stop == floorF && hasFloor)
                {
                    // held at the floor by the station, the engine's steam going on beside it
                    comfortH += Comfort(floorF) * hl; steam += q * hl; heldH += hl; hl = 0.0; t = floorF;
                }
            }
            t1 = t; steamLb = steam; comfortS = comfortH * 3600.0; heldS = heldH * 3600.0;
        }

        // A car left alone from game second `from` to `to` (no steam; the station's floor if floorF is set): the air at the middle of each hour (Heat.OutsideF), no rain. A car left more than
        // MaxCoastHours starts at the air then (or the floor). t, the comfort integral and the held seconds are carried through; NaN air (no weather table) leaves them as they were.
        internal static void Coast(ref double t, ref double comfortS, ref double heldS, int kind, double wear, double floorF, double from, double to)
        {
            if (!(to > from) || kind <= Heat.None) return;
            if (to - from > MaxCoastHours * 3600.0)
            {
                from = to - MaxCoastHours * 3600.0;
                double a = Heat.OutsideF(from / 3600.0);
                if (double.IsNaN(a)) return;
                t = double.IsNaN(floorF) ? a : Math.Max(a, Math.Min(floorF, TargetF));
            }
            for (double s = from; s < to - 1e-9; s += CoastSliceSeconds)
            {
                double len = Math.Min(CoastSliceSeconds, to - s);
                double air = Heat.OutsideF((s + len / 2.0) / 3600.0);
                if (double.IsNaN(air)) return;
                Advance(t, kind, air, false, wear, 0.0, floorF, len, out double t1, out double _, out double cs, out double hs);
                t = t1; comfortS += cs; heldS += hs;
            }
        }
    }
}
