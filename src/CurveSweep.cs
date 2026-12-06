using System;
using Model.DieselSim;

namespace RealisticFuelUse
{
    // PERFORMANCE CURVES, a diesel's steady pull from the game's own simulation. The game works a diesel's pull in time (a governor, a load regulator, the generator and the traction motors, a
    // series to parallel transition), so nothing of it is repeated here: a NEW copy of the game's own DieselSimulation (never the locomotive's live one, which is left as it is) is made from the locomotive's own
    // spec, run at full notch forward from a stand through the speeds a mph at a time with each held long enough to settle, and what it gives is read back: the pull, the generator's output hp
    // (MechanicalLoadHp, which the fuel is charged on), the rpm and the hp the engine has. Uses only the game's pure simulation types (Model.DieselSim, no Unity), so the offline tool can run it too.
    // `DieselSimulation(in LocomotiveSpec)`, `Step(in SimulationInputs, float)` and its `SimulationOutputs`, `State.PrimeMover.MechanicalLoadHp`, `Spec.PrimeMover.NotchMaxHp`, `NotchRpm`, `IdleRpm`
    internal static class CurveSweep
    {
        internal const int Notch = 8;
        internal const float Dt = 0.05f;
        internal const float SpoolSeconds = 20f, HoldSeconds = 12f;

        // the simulation's steady figures for whole mph 0 to `top` at full notch: pull (lb, the starting-pull scale `startingTe` / the spec's applied, as DieselPrimeMover does), generator hp, rpm over full rpm, available hp
        internal static void Run(LocomotiveSpec spec, double startingTe, int top, out double[] te, out double[] load, out double[] rpmRatio, out double[] availHp)
        {
            te = new double[top + 1]; load = new double[top + 1]; rpmRatio = new double[top + 1]; availHp = new double[top + 1];
            var sim = new DieselSimulation(in spec);
            double scale = spec.StartingTe > 0f && (int)startingTe != (int)spec.StartingTe ? startingTe / spec.StartingTe : 1.0;
            float full = spec.PrimeMover.NotchRpm[8];
            int spool = (int)(SpoolSeconds / Dt), hold = (int)(HoldSeconds / Dt);
            SimulationInputs at0 = new SimulationInputs(Notch, ReverserPosition.Forward, 0f);
            for (int i = 0; i < spool; i++) sim.Step(in at0, Dt);
            for (int m = 0; m <= top; m++)
            {
                SimulationInputs inp = new SimulationInputs(Notch, ReverserPosition.Forward, m);
                SimulationOutputs o = default(SimulationOutputs);
                for (int i = 0; i < hold; i++) o = sim.Step(in inp, Dt);
                te[m] = Math.Abs(o.TractiveEffortLbs) * scale;
                load[m] = sim.State.PrimeMover.MechanicalLoadHp;
                rpmRatio[m] = full > 0f ? o.EngineRpm / full : double.NaN;
                availHp[m] = o.AvailableHp;
            }
        }
    }
}
