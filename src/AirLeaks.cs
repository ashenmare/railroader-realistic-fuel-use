using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Game.State;
using HarmonyLib;
using Model;
using Model.Physics;
using UnityEngine;

namespace RealisticFuelUse
{
    // Real air leaks in the game's air graph, modeled on Diesel Compressor RPM by Doc (MIT). The
    // game's air never leaks; here the host, once a second, takes air out of every car and locomotive in the world, so a long train really draws on its pump and the pump's steam
    // (Steam.Tick: charged while the pump runs) pays for it. Two leaks, the numbers and the formulas his defaults (Burn.AirLeak has them, game-free):
    //  1. the brake pipe and its gladhand hoses: (base 1.2 + 0.15 x connected hose ends) x lerp(1.85, 0.75, condition) psi a minute out of each car's BrakeLine;
    //  2. an unattended brake cylinder: 2.2 x lerp(1.60, 0.80, condition) psi a minute out of BrakeCylinder when the cut has no cut-in, fueled locomotive with main reservoir over 20 psi and
    //     its brake pipe is not charging the car (pipe under 20 psi, or not above the auxiliary reservoir by more than 0.1): the car is also taken out of rest (a car on a grade then rolls).
    //     Out of rest means the at-rest countdown alone (Unrest below), never the car's stopped clock. An earlier version called Car.ResetAtRest() here, once a second for every bleeding
    //     car, and that also clears _velocityZeroTime, the start of Car.StoppedDuration: a train whose engines were shut down (no supply, so its cylinders bleed)
    //     never counted as stopped for the 10 seconds a platform asks, so its station steam, its water fill and its platform fuel stopped, and the game's own boarding with them.
    // The air is taken from the car's own Reservoir.Pressure, which the air graph copies in at the top of each update (SetAirGraph.SyncToGraph); a graph that is asleep (idle for 100 ticks,
    // SetAirGraph.IsAirActive) stops syncing, so the drop is told to it (IntegrationSet.MarkAirActive) in the three cases Burn.AirLeak.Wake* name, or the pump would never start.
    // A postfix on TrainController.FixedUpdate with a one second accumulator: the leak needs no more than a second's tick, there is no once-a-second event for a car with no locomotive, and a
    // car standing alone on a grade is what the bleed is for. Host only (the game's air runs on every machine and the host's pressures reach the others). Off when the mod or the setting
    // is off, and while Diesel Compressor RPM is running (his leaks, no double leak, Compat).
    // THE CYLINDER BLEED IS TAKEN ONCE A MINUTE A CUT, NOT ONCE A SECOND. The game's own Car.FixedUpdate clears a car's at-rest countdown at every
    // drop of its cylinder from over 0.1 psi, and a car is at rest only 3 s after the countdown starts, so a cut bled every second was never at rest:
    // the game integrated it at every physics step (IntegrationSet.ShouldSkipTick false) and ran its air graph at every step
    // (CanSkipAirWhenInactive), for the whole bleed, for every parked cut in the world (about 200 of 278 cars in one save). Now each set bleeds at one
    // sweep in Burn.AirLeak.BleedEvery (60), by its id, for the seconds since its last turn: the same psi a minute, the game's own line wakes the cut for about 3 s after each step
    // (the physics then says whether it still holds, and the air graph runs and lets the auxiliary reservoir follow the cylinder, as it did every step before), and for the other 57
    // seconds of the minute the cut is at rest and skipped. The turns are spread over the minute by set id, so the cuts do not all wake in the same second.
    internal static class AirLeaks
    {
        private const int MaxFailures = 5;
        internal static bool On;                    // the patch is on
        internal static MethodInfo FixedM;          // TrainController.FixedUpdate
        private static int _failures;
        private static float _timer;
        private static int _loggedBled = -1;            // the number of cars bled in the round last put in the debug log (-1: none yet)
        private static int _loggedGen = -1;             // the debug log's generation at that line (a log switched on writes its first round)
        // The bleed's turns. Since[k]: the seconds gone by since the sets of turn k last bled. The round: the sweeps of one pass through the turns.
        private static readonly double[] Since = new double[Burn.AirLeak.BleedEvery];
        private static int _roundBled, _roundWoke;
        private static string _pipeCar, _cylCar;        // the debug line's two sample cars of the round (written only with the debug log on)
        private static float _pipeWas, _pipeNow, _cylWas, _cylNow;
        private static double _cylSeconds;
        private static readonly Dictionary<object, bool> Supply = new Dictionary<object, bool>(RefEq.Instance);
        // Clears a car's at-rest countdown and nothing else, the game's own line for a cylinder that loses pressure (Car.FixedUpdate). Null when this game's Car
        // has no such field: then nothing is cleared here (the game's own line still takes a car out of rest at every drop from over 0.1 psi).
        internal static Action<Car> Unrest;

        // the gate's seams: the physics step (Time.fixedDeltaTime is native); the sweeps between a set's bleeds (0: the rule's own, Burn.AirLeak.BleedEvery; the rows that prove the
        // amounts sweep by sweep set 1)
        internal static Func<float> StepSeam = null;
        internal static int EverySeam = 0;
        // counts the gate reads: sweeps made, cars whose pipe lost air, cars whose cylinder bled, sets woken
        internal static int Sweeps, Leaked, Bled, Woke;

        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Main.Settings.enabled && Main.Settings.airLeaks && StateManager.IsHost && !Compat.DocRuns;

        internal static void Reset()
        {
            _failures = 0; _timer = 0f; _loggedBled = -1; _loggedGen = -1; Sweeps = Leaked = Bled = Woke = 0; Supply.Clear();
            Array.Clear(Since, 0, Since.Length); _roundBled = _roundWoke = 0; _pipeCar = _cylCar = null;
        }

        // TrainController.FixedUpdate() is a private instance void with no parameters, run on the main thread at every physics step.
        internal static bool Resolve()
        {
            FixedM = null;
            try
            {
                MethodInfo m = typeof(TrainController).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (m != null && m.ReturnType == typeof(void)) FixedM = m;
                return FixedM != null;
            }
            catch (Exception) { return false; }
        }

        // Car._atRestCountdownStart is a private float?; IsAtRest reads it alone, StoppedDuration reads _velocityZeroTime alone.
        internal static bool ResolveRest()
        {
            Unrest = null;
            try
            {
                FieldInfo f = typeof(Car).GetField("_atRestCountdownStart", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null || f.FieldType != typeof(float?)) return false;
                var dm = new DynamicMethod("RfuUnrest", typeof(void), new[] { typeof(Car) }, typeof(AirLeaks).Module, true);
                ILGenerator il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldflda, f); il.Emit(OpCodes.Initobj, typeof(float?)); il.Emit(OpCodes.Ret);
                Unrest = (Action<Car>)dm.CreateDelegate(typeof(Action<Car>));
                return true;
            }
            catch (Exception) { Unrest = null; return false; }
        }

        internal static void Patch(Harmony harmony)
        {
            On = false;
            ResolveRest();
            if (!TieDown.Resolve()) Main.Log?.Warning("Realistic Steam and Fuel Use: standing cars are not tied down on this game version (its hand brake count isn't as expected); the rest of the mod works");
            if (!Resolve()) { Main.Log?.Warning("Realistic Steam and Fuel Use: air leaks stay off on this game version (TrainController isn't as expected); the rest of the mod works"); return; }
            try
            {
                RuntimeHelpers.PrepareMethod(typeof(AirLeaks).GetMethod(nameof(AfterFixed), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(FixedM, postfix: new HarmonyMethod(typeof(AirLeaks).GetMethod(nameof(AfterFixed), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: air leaks stay off (their hook wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                On = false;   // nothing is ever unpatched (src/PatchOnce.cs): what went on stays and does nothing
            }
        }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-airleaks", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: air leaks are off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // every physics step: one add and a compare; the sweep runs when a second has gone by
        private static void AfterFixed()
        {
            if (!Switch.Live) return;
            bool leaks = Live, tie = TieDown.Live;   // Tying down standing cars rides on this hook, with its own clock and its own switch
            if (!tie) TieDown.Idle();                  // What the cars do while the tie-down is not watching is not seen: its marks' sizes are another session's after it
            if (!leaks && !tie) return;
            float dt;
            try { dt = StepSeam != null ? StepSeam() : Time.fixedDeltaTime; }
            catch (Exception e) { Failed("the air leaks' clock", e); return; }
            if (tie) TieDown.Step(dt);
            if (!leaks) return;
            try
            {
                _timer += dt;
                if (_timer < 1f) return;
                float seconds = _timer;
                _timer = 0f;
                Sweep(seconds);
            }
            catch (Exception e) { Failed("the air leaks", e); }
        }

        // One pass over every car: no allocation after the first (the cars are indexed, not enumerated; the supply table is kept and cleared). The brake pipe leaks at every sweep;
        // a set's cylinders bleed at its own turn, one sweep in Burn.AirLeak.BleedEvery, for the seconds since its last turn.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sweep(double seconds)
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            IReadOnlyCollection<Car> all = tc.Cars;
            if (all == null) return;
            double pipe = Burn.AirLeak.Rate(Main.Settings.brakePipeLeakPsiMin, Burn.AirLeak.PipeBase, Burn.AirLeak.PipeMax);
            double bleed = Burn.AirLeak.Rate(Main.Settings.cylinderBleedPsiMin, Burn.AirLeak.BleedBase, Burn.AirLeak.BleedMax);
            int every = EverySeam > 0 && EverySeam <= Since.Length ? EverySeam : Since.Length;
            int turn = Sweeps % every;
            for (int k = 0; k < every; k++) Since[k] += seconds;
            double bleedSeconds = Since[turn];
            Since[turn] = 0.0;
            Sweeps++;
            Supply.Clear();
            int leaked0 = Leaked, bled0 = Bled, woke0 = Woke;
            List<Car> list = all as List<Car>;
            if (list != null) { for (int i = 0; i < list.Count; i++) One(list[i], seconds, pipe, bleed, every, turn, bleedSeconds); }
            else foreach (Car car in all) One(car, seconds, pipe, bleed, every, turn, bleedSeconds);
            Supply.Clear();
            _roundBled += Bled - bled0; _roundWoke += Woke - woke0;
            if (turn != every - 1) return;
            // the round is over (a minute): one debug line when the number of cars bled in it is not the last line's, or the log has been switched on since (never one a second)
            int bledRound = _roundBled, wokeRound = _roundWoke;
            _roundBled = _roundWoke = 0;
            if (DebugLog.On && (bledRound != _loggedBled || _loggedGen != Main.DebugGen)) { _loggedBled = bledRound; _loggedGen = Main.DebugGen; Dbg.AirLeak(all.Count, Leaked - leaked0, bledRound, wokeRound, every, _pipeCar, _pipeWas, _pipeNow, _cylCar, _cylWas, _cylNow, _cylSeconds); }
            _pipeCar = _cylCar = null;
        }

        // does the cut have a locomotive that feeds it: not cut out, fueled, main reservoir over 20 psi (the table is per sweep)
        private static bool Supplied(IntegrationSet set)
        {
            if (Supply.TryGetValue(set, out bool known)) return known;
            bool any = false;
            IReadOnlyList<Car> cars = set.Cars;
            if (cars != null)
                for (int i = 0; i < cars.Count && !any; i++)
                {
                    Car c = cars[i];
                    if ((object)c == null || !c.IsLocomotive) continue;
                    var la = c.air as LocomotiveAirSystem;
                    if ((object)la != null && Feeds(la)) any = true;
                }
            Supply[set] = any;
            return any;
        }

        // A locomotive that feeds its cut: not cut out, makes air, main reservoir over 20 psi. A cut-in unit that is shut down still feeds when a unit joined to its main
        // reservoir makes air (MuAir). The tie-down asks a different question (TieDown.CanMakeAir: a lit fire or a running engine), so a cut with a lit engine that has little air yet bleeds and is not tied.
        // A slug of Locomotive Traction has no compressor of its own (its own prime mover says it always has fuel, which would read as a unit that makes air): it never feeds a cut.
        internal static bool Feeds(LocomotiveAirSystem la) =>
            (object)la.MainReservoir != null && !Slug.Is(la.car) && Burn.AirLeak.Supplies(la.IsCutOut, la.HasFuel || MuAir.Fed(la), la.MainReservoir.Pressure);

        private static void One(Car car, double seconds, double pipe, double bleed, int every, int turn, double bleedSeconds)
        {
            if ((object)car == null || car.IsInBardo) return;
            CarAirSystem air = car.air;
            if ((object)air == null) return;
            IntegrationSet set = car.set;
            bool supplied = (object)set != null && Supplied(set);
            Reservoir line = air.BrakeLine, aux = air.BrakeReservoir, cyl = air.BrakeCylinder;
            var loco = air as LocomotiveAirSystem;
            if (pipe > Burn.AirLeak.RateFloor && (object)line != null && line.Pressure > Burn.AirLeak.LineFloor)
            {
                int ends = (car.EndGearA.IsAirConnected ? 1 : 0) + (car.EndGearB.IsAirConnected ? 1 : 0);
                float was = line.Pressure;
                float now = (float)Burn.AirLeak.Drop(was, Burn.AirLeak.PipePsiMin(pipe, ends, Burn.Clamp01(car.Condition)), seconds);
                line.Pressure = now;
                if (was - now > 0.0001f)
                {
                    air.NeedsSend = true; Leaked++;
                    if (DebugLog.On && _pipeCar == null) { _pipeCar = car.id; _pipeWas = was; _pipeNow = now; }
                }
                if ((object)set != null)
                {
                    bool feed = (object)loco != null && (object)loco.MainReservoir != null
                        && Burn.AirLeak.WakeFeed(supplied, true, loco.IsCutOut, loco.MainReservoir.Pressure, line.Pressure, loco.LapTrainBrakePressure);
                    if (feed || Burn.AirLeak.WakeApply(supplied, (object)aux != null, (object)aux != null ? aux.Pressure : 0.0, line.Pressure)) { set.MarkAirActive(); Woke++; }
                }
            }
            if ((object)set != null && (object)loco != null && (object)loco.MainReservoir != null
                && Burn.AirLeak.WakePump(loco.IsCutOut, loco.HasFuel, loco.compressorRunning, loco.MainReservoir.Pressure, loco.compressorLimitLower))
            { set.MarkAirActive(); Woke++; }
            if (bleed > Burn.AirLeak.RateFloor && (object)cyl != null && Burn.AirLeak.BleedTurn((object)set != null ? set.Id : 0u, every, turn)
                && Burn.AirLeak.Bleeds(supplied, cyl.Pressure, (object)line != null, (object)line != null ? line.Pressure : 0.0, (object)aux != null, (object)aux != null ? aux.Pressure : 0.0))
            {
                float cylWas = cyl.Pressure;
                cyl.Pressure = (float)Burn.AirLeak.Drop(cylWas, Burn.AirLeak.BleedPsiMin(bleed, Burn.Clamp01(car.Condition)), bleedSeconds);
                if (DebugLog.On && _cylCar == null) { _cylCar = car.id; _cylWas = cylWas; _cylNow = cyl.Pressure; _cylSeconds = bleedSeconds; }
                air.UpdateBrakingForceOnly();
                air.NeedsSend = true;   // the bled cylinder goes to the clients
                if (!air.handbrakeApplied && Unrest != null) Unrest(car);
                Bled++;
            }
        }
    }
}
