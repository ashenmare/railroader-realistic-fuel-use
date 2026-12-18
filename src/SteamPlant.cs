using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Model;
using Model.Ops;
using Model.Ops.Definition;
using RollingStock;

namespace RealisticFuelUse
{
    // Steam from the steam plant: a cold, banked or low ordinary steam engine standing at the steam charging point (SteamCharger) can take hot steam from the plant's
    // hp-steam store by the same hose a hot engine gives (Warm, Share in src/Logic.cs): the same Take switch, the same rate cap and hose size, the same line ("Warming from the steam plant").
    // The plant is the donor: its steam is the load ashenmare/hp-steam in the supply industry's storage, the one the spout draws from, so the plant burns coal for every pound
    // (its formula refills the holder). It is never short of fire: only of stored steam; with the store empty the hose waits. A fireless engine keeps charging through the spout.
    // [E] the plant's line pressure is Fireless.DefaultTankPsi, 350 psig, the pressure its hp-steam is made for (the store feeds 350 psi tanks); an engine warms to its own working
    // temperature (Share.Warm tops at the lower of the two), at the 200 F an hour cap.
    // "At the charging point" is the loader's own test (CarLoadTargetLoader.LoadLoop): a car of the engine within the loader's radius + 2 m of its point, at no more than its
    // maximum speed (5 mph). The engine's own cars count: the locomotive or a tender coupled to it.
    // SteamCharger keeps the CarLoadTargetLoader of each water column it turned into a steam spout (SteamCharger.Points, 1.9.4 and 1.9.9; one before); its transform position through WorldTransformer.WorldToGame
    // is the point the loader asks TrainController.CheckForCarsAtPointIgnoringElevation(point, radius + 2, cars) about, a public method;
    // the supply industry is OpsController.IndustryForId(its private sourceIndustryId, read by SteamCharger.Apply) and its storage is Industry.Storage (IndustryStorageHelper,
    // public QuantityInStorage(Load) and RemoveFromStorage(Load, float), the calls the loader makes). Breaks if wrong: no engine is ever at the point, and the plant option
    // is never offered (the Take switch says no donor as before).
    internal static class PlantSteam
    {
        internal const string Name = "the steam plant";
        internal const double Psig = Fireless.DefaultTankPsi;

        // the plant's side as three questions the checks answer for themselves: is this engine at the charging point, how much steam is stored (lb, NaN when unknown), take up to this much (the lb removed)
        internal static Func<SteamLocomotive, bool> AtSpout = GameAtSpout;
        internal static Func<double> StoreLb = GameStore;
        internal static Func<double, double> TakeLb = GameTake;
        // the one question about the track the game answers (is this engine at this loader's point): the gate asks it of its own stand-in, the points' list and the stores are the real ones
        internal static Func<SteamLocomotive, CarLoadTargetLoader, bool> AtLoader = GameAtLoader;

        private static readonly HashSet<Car> Cars = new HashSet<Car>();
        // The charging point the engine last asked about stands at (GameAtSpout): the one whose store GameStore and GameTake then read and draw. Warm asks in that order within one
        // engine's step (Offered, then Spare, then TakeLb), on the main thread, so the store is always the point's the engine is at (there are several points).
        private static SteamCharger.Point _at;
        private static bool _off;   // a throw stood the plant option down; reset at world load

        internal static void ResetWorld() { _off = false; Cars.Clear(); _at = null; }

        // Whether this engine may be offered or kept on the plant's steam: not fireless, at the point, the plant's steam in the table's range
        internal static bool Offered(SteamLocomotive loco, Rec r) => !r.Fireless && !_off && Safe(loco);

        private static bool Safe(SteamLocomotive loco)
        {
            try { return AtSpout(loco); }
            catch (Exception e) { Fail(PathClean.CleanText(e.Message)); return false; }
        }

        private static void Fail(string why)
        {
            _off = true;
            Main.WarnOnce("fail-plant-steam", "Realistic Steam and Fuel Use: steam from the steam plant failed and is off until the next load (logged once): " + why);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GameAtSpout(SteamLocomotive loco)
        {
            _at = null;   // the last engine's point is not kept
            List<SteamCharger.Point> points = SteamCharger.Points;
            for (int i = 0; i < points.Count; i++)
            {
                CarLoadTargetLoader l = points[i].Loader;
                if (l == null) continue;   // (Unity's null: a loader the game destroyed with its world)
                if (AtLoader(loco, l)) { _at = points[i]; return true; }
            }
            return false;
        }

        // whether the engine (or a tender coupled to it) stands at one loader's point, as the loader's own loop tests it
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GameAtLoader(SteamLocomotive loco, CarLoadTargetLoader l)
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return false;
            if (Math.Abs(loco.velocity) * 2.23694f > l.maximumSpeedInMph) return false;
            tc.CheckForCarsAtPointIgnoringElevation(Helpers.WorldTransformer.WorldToGame(l.transform.position), l.radius + 2f, Cars);
            if (Cars.Count == 0) return false;
            if (Cars.Contains(loco)) return true;
            // a tender coupled to it (the walk Warm.Neighbor makes)
            if ((object)loco.set == null) return false;
            for (int end = 0; end < 2; end++)
            {
                Car cur = loco;
                for (int n = 0; n < 6; n++)
                {
                    Car next = cur.CoupledTo(end == 0 ? Car.LogicalEnd.A : Car.LogicalEnd.B);
                    if ((object)next == null || ReferenceEquals(next, loco) || next.CarType == null || !next.CarType.IsTender) break;
                    if (Cars.Contains(next)) return true;
                    cur = next;
                }
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Industry Supply()
        {
            string id = _at?.SupplyId;
            return string.IsNullOrEmpty(id) ? null : OpsController.Shared?.IndustryForId(id);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double GameStore()
        {
            Industry ind = Supply();
            Load load = CarLoadLibrary.GetLoad(Fireless.LoadId);
            return ind == null || load == null ? double.NaN : ind.Storage.QuantityInStorage(load);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double GameTake(double lb)
        {
            Industry ind = Supply();
            Load load = CarLoadLibrary.GetLoad(Fireless.LoadId);
            return ind == null || load == null || !(lb > 0) ? 0.0 : ind.Storage.RemoveFromStorage(load, (float)lb);
        }

        // The plant's spare steam for this step, lb an hour: the store over the step (so a step never takes more than is there); 0 when it is empty or unknown
        internal static double Spare(double seconds)
        {
            double s;
            try { s = StoreLb(); } catch (Exception e) { Fail(PathClean.CleanText(e.Message)); return 0.0; }
            return seconds > 0 && s > 0 && !double.IsNaN(s) && !double.IsInfinity(s) ? s * 3600.0 / seconds : 0.0;
        }
    }
}
