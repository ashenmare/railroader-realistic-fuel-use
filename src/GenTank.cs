using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using HarmonyLib;
using KeyValue.Runtime;
using Model;

namespace RealisticFuelUse
{
    // A diesel's steam generator, the game side (the numbers and rules are Heat in src/Logic.cs): the ceiling derated by the engine's condition, the water tank that drains
    // as steam is made and fills at a passenger stop, and the tank's weight on the car. The tank is simulated by the host once a second in Diesel.Tick; every machine reads its level from
    // the saved key (State.GenKey) for the Generator row and for the car's weight.
    //
    // the game's own condition-to-pull curve is Config.Shared.tractiveEffortMultForCondition (public AnimationCurve field) evaluated at the locomotive's
    // Car.Condition (public float), the factor BaseLocomotive.UpdateTractiveEffortWheelState and the Auto Engineer's plant
    // multiply the pull by. The code default is Linear(0,0,1,1), NOT what the game ships: the asset (sharedassets4.assets, MonoBehaviour path 1904 in the game version this was checked against) has three keys
    // (0,0,slope 8.80443), (0.0922595, 0.25, 1.59975) and (0.998901, 0.998383, 0), unweighted Hermite, so condition 27 percent reads 0.5087 (51 percent), as read in game.
    // Breaks if wrong: the generator's ceiling is not derated like the pull (a missing config reads as no derate, factor 1).
    // Car.Weight is Definition.WeightEmpty + _loadWeight, the private _loadWeight (float) is rebuilt by the private Car.UpdateLoadWeight() (no parameters, void)
    // each time any "load.N" key changes, and UpdateSwayMassCoeff() (private, void) is the only other reader of Weight in it. The postfix adds the water's weight to _loadWeight
    // (Harmony's ___ field injection by ref) and a recompute is asked by calling UpdateLoadWeight again; the stock WeightEmpty of the F7 (230,000 lb) and the SD7 (360,000 lb) is the manual's "fully
    // loaded" weight, so a full tank is already in it and only the water under full is added (Heat.TankWeightLb: 0 full, minus the tank's weight at empty). Breaks if wrong: the weight is not
    // adjusted (a member missing: the patch stays off with one log line, the tank still runs).
    internal static class GenTank
    {
        internal static bool On;   // the weight postfix is on
        private static Action<Car> _recalc;
        private static Action<Car> _sway;
        // the gate's seam: the condition factor of a locomotive (null in the mod: the game's own curve)
        internal static Func<BaseLocomotive, double> FactorSeam = null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            On = false; _recalc = null; _sway = null;
            string why = Resolve(out MethodInfo m);
            if (why != null) { Main.WarnOnce("gen-weight-off", "Realistic Steam and Fuel Use: the generator water's weight is off (" + why + "); the rest of the mod works"); return; }
            harmony.Patch(m, postfix: new HarmonyMethod(typeof(GenTank).GetMethod(nameof(After), BindingFlags.Static | BindingFlags.NonPublic)));
            On = true;
        }

        // Null when Car.UpdateLoadWeight, Car._loadWeight and Car.UpdateSwayMassCoeff are as this patch needs them and UpdateLoadWeight can be patched; else what is not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve(out MethodInfo m)
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            m = typeof(Car).GetMethod("UpdateLoadWeight", F, null, Type.EmptyTypes, null);
            if (m == null || m.ReturnType != typeof(void)) return "Car.UpdateLoadWeight isn't as expected";
            if (typeof(Car).GetField("_loadWeight", F)?.FieldType != typeof(float)) return "Car._loadWeight isn't as expected";
            MethodInfo sway = typeof(Car).GetMethod("UpdateSwayMassCoeff", F, null, Type.EmptyTypes, null);
            if (sway == null || sway.ReturnType != typeof(void)) return "Car.UpdateSwayMassCoeff isn't as expected";
            if (!Reflect.Patchable(m)) return "Car.UpdateLoadWeight is too small to patch safely";
            _recalc = (Action<Car>)Delegate.CreateDelegate(typeof(Action<Car>), m);
            _sway = (Action<Car>)Delegate.CreateDelegate(typeof(Action<Car>), sway);
            return null;
        }

        // Postfix on Car.UpdateLoadWeight: the water under a full tank, added to the car's load weight. Diesels with a generator row, with the tank setting on.
        private static void After(Car __instance, ref float ____loadWeight)
        {
            if (!Switch.Live) return;
            try
            {
                if (!(__instance is DieselLocomotive d)) return;
                double lb = WeightLb(d);
                if (lb == 0.0) return;
                ____loadWeight += (float)lb;
                _sway?.Invoke(__instance);   // the sway mass reads Weight, which the line above changed
            }
            catch (Exception e) { Hooks.Failed("the generator water's weight", e); }
        }

        // The pounds the saved tank level adds to this diesel (Heat.TankWeightLb): 0 with the tank off, the setting off, no generator row for the model, or no level saved (a full tank).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double WeightLb(DieselLocomotive d)
        {
            if (!Main.Settings.generatorTank) return 0.0;
            Rec r = Steam.Find(d);
            if (r == null || !r.GenWeightRow) return 0.0;
            double gal = State.ReadGenWater(d.KeyValueObject);
            if (double.IsNaN(gal)) return 0.0;
            return Heat.TankWeightLb(gal, r.GenTankGal);
        }

        // The weight asked to be rebuilt now (the game's own routine, which runs the postfix again).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Recalc(Car car) { _recalc?.Invoke(car); }

        // The condition factor of the locomotive's pull, 0 to 1: the game's own curve of its condition. NaN (no derate) when the config or its curve isn't there.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double Factor(BaseLocomotive loco)
        {
            if (FactorSeam != null) return FactorSeam(loco);
            if ((object)TrainController.Shared == null) return double.NaN;   // Config.Shared reads it and throws with none: a world being left
            Config shared = Config.Shared;
            if (shared == null || shared.tractiveEffortMultForCondition == null) return double.NaN;
            return shared.tractiveEffortMultForCondition.Evaluate(loco.Condition);
        }

        // Every machine, once a second: the weight follows the saved level. The adjustment is applied again when it has moved by a hundred gallons of water, or when it reaches or leaves
        // zero (a full tank), or the setting changes it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sync(DieselLocomotive loco, Rec r)
        {
            if (!On) return;
            double want = WeightLb(loco);
            double stepLb = 100.0 * Heat.WaterLbPerGal;
            bool edge = (want == 0.0) != (r.GenAppliedLb == 0.0);
            if (edge || Math.Abs(want - r.GenAppliedLb) >= stepLb)
            {
                r.GenAppliedLb = want;
                Recalc(loco);
                if (DebugLog.On) Dbg.GenWeight(loco.id, want);
            }
        }

        // Host, once a second for a diesel, in place of the bare PaxHeat.Step: works the switch, the tank and the ceiling, runs the step, drains and fills the tank, and returns the seconds of the
        // step the generator made steam for (its fuel is charged for that long). genReady: the engine runs with fuel and the mod charges it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double Step(DieselLocomotive loco, Rec r, IKeyValueProperties kv, double now, double dt, double fdt, bool genReady)
        {
            bool heatOn = HeatTable.On(now);
            bool tankOn = Main.Settings.generatorTank && heatOn;
            bool off = State.ReadHeatOff(kv);
            double tank = r.GenTankGal;
            double level = tank;
            if (tankOn)
            {
                if (double.IsNaN(r.GenGal)) { double saved = State.ReadGenWater(kv); r.GenGal = double.IsNaN(saved) ? tank : Math.Min(tank, saved); if (!double.IsNaN(saved)) r.GenWritten = saved; }
                else
                {
                    // A level changed from outside between our steps (another mod raising it, the contract in FEEDS.md): the saved value is not the one we last wrote, so it is taken, held to the tank
                    double ext = State.ReadGenWater(kv);
                    if (!double.IsNaN(ext) && !double.IsNaN(r.GenWritten) && Math.Abs(ext - r.GenWritten) > 1e-3) { r.GenGal = Math.Min(tank, ext); r.GenWritten = ext; }
                }
                level = r.GenGal;
            }
            double capWant = Main.Settings.generatorTank ? tank : 0.0;   // The tank's size on the car for other mods (0: no tank)
            if (capWant != r.GenCapWritten) { r.GenCapWritten = capWant; State.WriteGenCap(kv, capWant); }
            bool atStop = false;
            if (tankOn && level < tank - 1e-6) { StopWater.Refresh(now); atStop = StopWater.Has(loco); }
            bool dry = tankOn && level <= 0.0 && !atStop;
            bool ready = genReady && !off && !dry;
            r.HeatWhy = !genReady || !heatOn ? Heat.WhyNone : off ? Heat.WhyOff : dry ? Heat.WhyNoWater : Heat.WhyNone;
            double cap = ready ? Heat.DeratedCap(r.GenCapLbH, Factor(loco)) : 0.0;
            PaxHeat.Step(loco, r, now, dt, Heat.GeneratorPsig, ready, cap);
            double lasted = fdt;
            if (tankOn)
            {
                double before = level;
                level = Heat.TankStep(level, tank, ready ? r.HeatLbH : 0.0, fdt, atStop, Main.Settings.generatorFillGalPerMin, out lasted);
                if (!ready) lasted = fdt;
                r.GenGal = level;
                // written when it has moved 10 gal, or reached empty or full: the car's weight and the Generator row read it
                if (double.IsNaN(r.GenWritten) || Math.Abs(level - r.GenWritten) >= 10.0 || (level <= 0.0) != (r.GenWritten <= 0.0) || (level >= tank - 1e-6) != (r.GenWritten >= tank - 1e-6))
                {
                    if (!(double.IsNaN(r.GenWritten) && level >= tank - 1e-6 && double.IsNaN(State.ReadGenWater(kv))))   // a tank never below full writes nothing
                    {
                        r.GenWritten = level;
                        State.WriteGenWater(kv, level);
                        if (DebugLog.On && (before > 0.0) != (level > 0.0)) Dbg.GenTank(loco.id, level, tank, level <= 0.0 ? "empty" : "water");
                    }
                    else r.GenWritten = level;
                }
            }
            return ready ? lasted : fdt;
        }
    }
}
