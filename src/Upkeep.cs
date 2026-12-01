using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using Model.Ops;
using RollingStock.Steam;

namespace RealisticFuelUse
{
    // Superheated upkeep (since 0.5.4, the repair parts only, no extra wear). A superheater's units and flues needed cleaning and renewing, and hot dry steam
    // was hard on the valves and cylinders without good lubrication; the railroads paid it because the coal and water saved dwarfed it. One setting, in percent and 15 by default: an ordinary repair of
    // a superheated engine (the per-engine flag, Steam.Superheated: engines.json, the shop's superheater job or the detection) takes that much more repair parts per percent of condition. An overhaul
    // is the same as a saturated engine's, and the wear per mile is the game's own. The host's (the game does it there, on the shop's tick).
    // Repair: Service gives each car a day's work (repairAvailable: the parts on hand or the shop's rate, whichever is less) and TickCar turns it into condition through
    //     CalculateRepairStep, whose carRepairSpeed divides the work a percent costs; parts taken and the shop's bill are both the work used (Service). So
    //     the same day's work and parts buy 1/factor of the condition: carRepairSpeed divided by the factor, for the one call TickCar makes to CalculateRepairStep with work to spend (a
    //     finite repairAvailable). The overhaul's work (HasOverhaulWorkRemaining, WorkForFullOverhaul: an infinite repairAvailable, and the overhaul branch of TickCar which never calls the step) and the
    //     estimates (infinite) are never touched. The window is a prefix on TickCar to its finalizer, the engine's factor kept in it.
    // Its own latch (UpkeepFailures): a throw gives the game its own numbers, five and it is the game's for the session (reset at world load).
    internal static class Upkeep
    {
        internal const int MaxPercent = 100;
        private const int MaxFailures = 5;
        private static int _failures;
        internal static bool RepairOn;   // the patch is on
        [ThreadStatic] private static float _scale;   // the factor for the car TickCar is working on (1: none), set from the prefix to the finalizer
        [ThreadStatic] private static object _window; // and its engine
        internal static int RepairScaled;   // the gate reads it

        // The factor for a setting in percent: 1 + percent / 100, the percent kept between 0 and MaxPercent (a hand-edited file).
        internal static float Factor(int percent) => 1f + (percent < 0 ? 0 : percent > MaxPercent ? MaxPercent : percent) / 100f;

        internal static void Reset() { _failures = 0; RepairScaled = 0; _scale = 1f; _window = null; }

        private static bool Live => Switch.Live && Main.Settings.enabled && _failures < MaxFailures;

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-upkeep", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the superheated upkeep is the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // ---- finding and patching (apart from the rest of the mod: one that can't be found or applied leaves the game's own numbers and one log line) ----

        private static MethodInfo _tickM, _beforeTick, _finalTick, _stepM, _beforeStep;

        internal static void Patch(Harmony harmony)
        {
            RepairOn = false;
            const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                _tickM = typeof(RepairTrack).GetMethod("TickCar", Inst, null, new[] { typeof(IIndustryContext), typeof(Car), typeof(float), typeof(float).MakeByRefType() }, null);
                _stepM = typeof(RepairTrack).GetMethod("CalculateRepairStep", Stat, null,
                    new[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(CarType), typeof(float).MakeByRefType(), typeof(float).MakeByRefType() }, null);
                if (_tickM == null || _tickM.ReturnType != typeof(bool) || _stepM == null || _stepM.ReturnType != typeof(void))
                    Main.Log?.Warning("Realistic Steam and Fuel Use: the superheated repair parts stay the game's own on this game version (RepairTrack.TickCar isn't as expected); the rest of the mod works");
                else
                {
                    _beforeTick = typeof(Upkeep).GetMethod(nameof(BeforeTick), Stat);
                    _finalTick = typeof(Upkeep).GetMethod(nameof(AfterTick), Stat);
                    _beforeStep = typeof(Upkeep).GetMethod(nameof(BeforeStep), Stat);
                    harmony.Patch(_tickM, prefix: new HarmonyMethod(_beforeTick), finalizer: new HarmonyMethod(_finalTick));
                    harmony.Patch(_stepM, prefix: new HarmonyMethod(_beforeStep));
                    RepairOn = true;
                }
            }
            catch (Exception e)
            {
                try { if (_tickM != null && _beforeTick != null) harmony.Unpatch(_tickM, _beforeTick); } catch (Exception) { }
                try { if (_tickM != null && _finalTick != null) harmony.Unpatch(_tickM, _finalTick); } catch (Exception) { }
                try { if (_stepM != null && _beforeStep != null) harmony.Unpatch(_stepM, _beforeStep); } catch (Exception) { }
                RepairOn = false;
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: the superheated repair parts stay the game's own (their hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
            }
        }

        // ---- the hooks ----

        // the shop begins an ordinary repair or overhaul step on a car: the window opens with the engine's factor (1 for any other car)
        private static void BeforeTick(Car __1)
        {
            _scale = 1f; _window = null;
            if (!RepairOn || !Live) return;
            try
            {
                float f = ScaleFor(__1, Main.Settings.superheatRepairPercent, out SteamLocomotive loco, out Rec r);
                if (f == 1f) return;
                _scale = f; _window = loco;
            }
            catch (Exception failure) { Failed("the superheated repair parts", failure); }
        }

        // the window closes, whatever happened inside (a void finalizer: an exception passes through unchanged)
        private static void AfterTick() { _scale = 1f; _window = null; }

        // the one call to the step that has work to spend: a percent of condition costs more work
        private static void BeforeStep(float __1, ref float __3)
        {
            float f = _scale;
            if (f <= 1f || float.IsInfinity(__1)) return;   // no window, or an overhaul's or an estimate's call (all work: infinite)
            try
            {
                float was = __3;
                __3 = was / f;
                RepairScaled++;
                if (DebugLog.On) LogRepair(was, __3);
            }
            catch (Exception failure) { Failed("the superheated repair parts", failure); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogRepair(float was, float now)
        {
            SteamLocomotive loco = _window as SteamLocomotive;
            if ((object)loco == null) return;
            Rec r = Steam.Find(loco);
            if (r == null || r.UpkeepRepairGen == Main.DebugGen) return;
            r.UpkeepRepairGen = Main.DebugGen;
            if (DebugLog.On) Dbg.Upkeep(loco, "repair", Main.Settings.superheatRepairPercent, was, now);
        }

        // The factor for a car and a setting: more than 1 for a steam locomotive the mod handles that is superheated (and the setting is above 0), else exactly 1.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float ScaleFor(Car car, int percent, out SteamLocomotive loco, out Rec r)
        {
            loco = null; r = null;
            if (percent <= 0) return 1f;
            loco = car as SteamLocomotive;
            if ((object)loco == null) return 1f;
            if (!Cfg.Now.On) return 1f;
            r = Steam.Find(loco);
            if (r == null || !Steam.Superheated(loco, r)) return 1f;
            return Factor(percent);
        }
    }
}
