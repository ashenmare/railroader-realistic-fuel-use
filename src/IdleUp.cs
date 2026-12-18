using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Game;
using Game.Messages;
using Game.State;
using HarmonyLib;
using KeyValue.Runtime;
using Model;
using Model.AI;
using Model.Physics;
using RollingStock;
using UnityEngine;

namespace RealisticFuelUse
{
    // Idle up for air: a diesel standing still with its engine running, its compressor working and the train's air short has its throttle opened with the reverse lever in
    // neutral, as the EMD "pumping up air" instruction says (Burn.Pump's comment). The decision and its figures are game-free (Burn.IdleUp); this is the game side.
    // THE SEAM: the notch is the prime mover's own (IPrimeMover.Notch), never the saved throttle. The game's observer copies the saved throttle onto the prime mover only when that key
    // CHANGES (KeyValueStorage.Set returns early on an equal value), so the Auto Engineer's "throttle 0, reverser 0" every second while Stopped and every half
    // second in StopAndHold is an equal write and does nothing: no fight, no flicker. The Auto Engineer, the planner's rollout and this mod's notch timer read the
    // SAVED throttle (LocomotiveControlHelper.Throttle, KeyValueObject), so they see an engine at 0. What is shown in the cab, heard and burned follows the prime mover's notch
    // (DieselLocomotive.UpdateCabControls, DieselPrimeMover.FuelConsumptionRate), and the RPM, and this mod's pump rate (Pump.DieselRate) with it.
    // LETTING GO is the game's own observers: any change of the saved throttle or reverser writes the prime mover through DieselLocomotiveControl's setters, and a
    // postfix on each puts the notch back from the saved throttle in the same call, so the player's lever, the Auto Engineer's first write on a start (its reverser, StartMovement
    //), another mod's write and a unit in multiple copying its lead all let go at once, before the next physics step. The Auto Engineer leaving Stopped is told by
    // the game's own notice (PostStopNotice(null), seen at NoticeExtensions.PostNotice), which holds a new start off for 90 s.
    // IN MULTIPLE: the lead decides. A unit following a lead copies the lead's AbstractThrottle (the prime mover's notch) once a second, so the followers idle up with the
    // lead and let go with it; their reverser is the lead's, which in the game is +1 when the lead is in neutral (Mathf.Sign(0) is 1): MuSign puts neutral there, and
    // idle up stands down on any engine unless that fix is on.
    // HOST decides; a client (with the mod) puts the same notch on its own copy while the host's "iu" key says so and its saved throttle and reverser are 0, so it sees and hears the notch.
    // Nothing is saved but that key, which the host clears at a world load, and the prime mover's notch is never saved (the game derives it from the saved throttle at a load).
    internal static class IdleUp
    {
        private const int MaxFailures = 5;
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static bool On;        // the two setters' postfixes went on
        internal static bool MuFixOn;   // the transpiler found its one Mathf.Sign read in PeriodicUpdateForMu and replaced it
        internal static MethodInfo RevSetM, ThrSetM, SignM, MuUpdateM;
        internal delegate BaseLocomotive SourceFn(BaseLocomotive follower);
        internal static SourceFn MuSource;   // BaseLocomotive.FindMuSourceLocomotive()
        internal static FieldInfo EngineerF;                       // AutoEngineerPlanner._engineer (private)
        internal static Func<AutoEngineer, bool> RunGet, WaitGet;  // AutoEngineer.Run, AutoEngineer.WaitingForBrakes (public)
        private static int _failures;
        private static readonly List<DieselLocomotive> Held = new List<DieselLocomotive>();
        internal static int Starts, Drops;   // the gate's counts
        private static readonly string ReverserKey = PropertyChange.KeyForControl(PropertyChange.Control.Reverser);

        // the gate's seams: the clock (the game's own seconds), null in the game
        internal static Func<double> NowSeam = null;

        // the hooks' own gate: the setters' postfixes let go whatever the setting says (a held notch is always put back), and stop only when the mod is unloaded (Held is emptied first)
        internal static bool Armed => On && Switch.Live;
        // the host's rule to start or keep a notch: every switch up, every hook on
        internal static bool Allowed => Armed && MuFixOn && _failures < MaxFailures && Cfg.Now.On && Cfg.Now.Diesel && Main.Settings.idleUpForAir && Main.Settings.realAirPumps && !Compat.DocRuns;
        internal static int Count => Held.Count;

        internal static void ResetWorld() { _failures = 0; Held.Clear(); Starts = Drops = 0; }

        // DieselLocomotiveControl (public, RollingStock): AbstractReverser and AbstractThrottle are public virtual overrides with setters; the game's
        // observers on the saved throttle and reverser call them through the LocomotiveControlAdapter base, a virtual call, so a postfix always runs. IPrimeMover
        // (Notch, Reverser, Running, HasFuel, Rpms) (IPrimeMover.cs); BaseLocomotive.FindMuSourceLocomotive() is an internal instance method returning BaseLocomotive.
        // The Auto Engineer as idle up asks it: BaseLocomotive.AutoEngineerPlanner (public) holds its AutoEngineer in the private field _engineer; AutoEngineer.Run
        // (public bool) is true while its loop works and false when the loop ends; AutoEngineer.WaitingForBrakes (public bool) is true while StartMovement waits for the train's brake
        // cylinders to fall under 5 psi after it set the train brake to 0. PostStopNotice(null) is posted on Stopped to Starting (Run true) and when the loop ended (Run false).
        // BaseLocomotive.PeriodicUpdateForMu() reads Mathf.Sign(float) exactly once (its AbstractReverser), a static call to UnityEngine.Mathf.Sign(float32); the
        // mod's transpiler changes that one call in place (MuNeutral), and says so in MuFixOn; any other count leaves the game's own and turns idle up off.
        internal static bool Resolve()
        {
            RevSetM = ThrSetM = SignM = MuUpdateM = null; MuSource = null; EngineerF = null; RunGet = WaitGet = null;
            try
            {
                FieldInfo eng = typeof(AutoEngineerPlanner).GetField("_engineer", Inst);
                PropertyInfo run = typeof(AutoEngineer).GetProperty("Run", Inst), wait = typeof(AutoEngineer).GetProperty("WaitingForBrakes", Inst);
                if (eng == null || eng.FieldType != typeof(AutoEngineer) || run == null || run.PropertyType != typeof(bool) || run.GetGetMethod() == null
                    || wait == null || wait.PropertyType != typeof(bool) || wait.GetGetMethod() == null) return false;
                RunGet = (Func<AutoEngineer, bool>)Delegate.CreateDelegate(typeof(Func<AutoEngineer, bool>), run.GetGetMethod());
                WaitGet = (Func<AutoEngineer, bool>)Delegate.CreateDelegate(typeof(Func<AutoEngineer, bool>), wait.GetGetMethod());
                EngineerF = eng;
                PropertyInfo rev = typeof(DieselLocomotiveControl).GetProperty("AbstractReverser", Inst | BindingFlags.DeclaredOnly);
                PropertyInfo thr = typeof(DieselLocomotiveControl).GetProperty("AbstractThrottle", Inst | BindingFlags.DeclaredOnly);
                MethodInfo find = typeof(BaseLocomotive).GetMethod("FindMuSourceLocomotive", Inst, null, Type.EmptyTypes, null);
                MethodInfo sign = typeof(Mathf).GetMethod("Sign", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(float) }, null);
                MethodInfo mu = typeof(BaseLocomotive).GetMethod("PeriodicUpdateForMu", Inst, null, Type.EmptyTypes, null);
                MethodInfo rs = rev?.GetSetMethod(), ts = thr?.GetSetMethod();
                if (rs == null || !rs.IsVirtual || rev.PropertyType != typeof(float) || ts == null || !ts.IsVirtual || thr.PropertyType != typeof(float)
                    || find == null || find.ReturnType != typeof(BaseLocomotive) || find.IsStatic
                    || sign == null || sign.ReturnType != typeof(float) || mu == null || mu.ReturnType != typeof(void))
                    return false;
                MuSource = (SourceFn)Delegate.CreateDelegate(typeof(SourceFn), find);
                RevSetM = rs; ThrSetM = ts; SignM = sign; MuUpdateM = mu;
                return true;
            }
            catch (Exception) { RevSetM = ThrSetM = SignM = MuUpdateM = null; MuSource = null; EngineerF = null; RunGet = WaitGet = null; return false; }
        }

        internal static void Patch(Harmony harmony)
        {
            On = false; MuFixOn = false;
            if (!Resolve()) { Main.Log?.Warning("Realistic Steam and Fuel Use: idle up for air stays off on this game version (the diesel controls aren't as expected); the rest of the mod works"); return; }
            try
            {
                foreach (string n in new[] { nameof(AfterReverserSet), nameof(AfterThrottleSet), nameof(MuNeutralTranspiler), nameof(MuSign) })
                    RuntimeHelpers.PrepareMethod(typeof(IdleUp).GetMethod(n, BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(RevSetM, postfix: new HarmonyMethod(typeof(IdleUp).GetMethod(nameof(AfterReverserSet), BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(ThrSetM, postfix: new HarmonyMethod(typeof(IdleUp).GetMethod(nameof(AfterThrottleSet), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
                // the neutral fix: a second transpiler on the method the mod already changes (Hooks.MuSourceThrottle); it never throws, so a game that is not as expected leaves a method
                // that still works and the flag says so
                harmony.Patch(MuUpdateM, transpiler: new HarmonyMethod(typeof(IdleUp).GetMethod(nameof(MuNeutralTranspiler), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: idle up for air stays off (its hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                MuFixOn = false;
            }
        }

        // ---- the neutral fix (a game bug) ----
        // A follower takes Mathf.Sign(lead's AbstractReverser) times its cutoff, and Mathf.Sign(0) is +1: with the lead in neutral every unit in multiple goes to the lead's FORWARD
        // at the lead's notch and pulls. The one Sign read is changed to MuSign, which says 0 for a lead in neutral (the game's own test of neutral, |reverser| not over 0.001
        //), so the follower is in neutral too. Shape: exactly one read, else nothing is changed and MuFixOn is false.
        private static IEnumerable<CodeInstruction> MuNeutralTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            MethodInfo want = SignM;
            int at = -1, count = 0;
            MuFixOn = false;
            if (want == null) return list;
            for (int i = 0; i < list.Count; i++)
                if ((list[i].opcode == OpCodes.Call || list[i].opcode == OpCodes.Callvirt) && list[i].operand is MethodInfo m && m.MetadataToken == want.MetadataToken && m.Module == want.Module) { at = i; count++; }
            if (count != 1) return list;
            list[at].opcode = OpCodes.Call;
            list[at].operand = typeof(IdleUp).GetMethod(nameof(MuSign), BindingFlags.Static | BindingFlags.NonPublic);
            MuFixOn = true;
            return list;
        }

        // What PeriodicUpdateForMu multiplies a follower's cutoff by: the game's Mathf.Sign, except 0 for a lead in neutral. Once a second per follower; allocates nothing.
        private static float MuSign(float reverser)
        {
            if (Switch.Live && Math.Abs(reverser) <= 0.001f && Cfg.Now.On) return 0f;
            return Mathf.Sign(reverser);
        }

        // ---- letting go ----
        private static void AfterReverserSet(DieselLocomotiveControl __instance, float __0)
        {
            if (!Armed) return;
            if (Held.Count > 0) LetGo(__instance, "reverser");
        }

        private static void AfterThrottleSet(DieselLocomotiveControl __instance, float __0)
        {
            if (!Armed) return;
            if (Held.Count > 0) LetGo(__instance, "throttle");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LetGo(DieselLocomotiveControl adapter, string why)
        {
            try
            {
                for (int i = 0; i < Held.Count; i++)
                {
                    DieselLocomotive loco = Held[i];
                    if (!ReferenceEquals(loco.locomotiveControl, adapter)) continue;
                    Put(loco, why);
                    return;
                }
            }
            catch (Exception e) { Failed("letting go of the notch", e); }
        }

        // The notch back as the game's own saved throttle says it, and the engine off the held list. Never touches the saved keys.
        private static void Put(DieselLocomotive loco, string why)
        {
            Held.Remove(loco);
            Drops++;
            IPrimeMover pm = loco.primeMover;
            int notch = Burn.IdleUp.NotchOf(Saved(loco, Steam.ThrottleKey));
            int was = (object)pm != null ? pm.Notch : -1;
            if ((object)pm != null && pm.Notch != notch) pm.Notch = notch;
            Rec r = Steam.Find(loco);
            if (r != null) { r.IuHeld = false; r.IuArm = 0; if (why == "reverser") r.IuStartAt = double.NegativeInfinity; }
            if (DebugLog.On) Dbg.IdleUpOff(loco, r, why, was, notch);
        }

        private static float Saved(BaseLocomotive loco, string key)
        {
            Value v = loco.KeyValueObject[key];
            return v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int ? v.FloatValue : 0f;
        }

        // The Auto Engineer posted PostStopNotice(null): Stopped to Starting (its loop still runs) or its loop ended (it was switched off). They are told apart by
        // AutoEngineer.Run. A start keeps the notch: it may be the wait for the train's brakes to release, which is what idle up is for (HostLook decides each look: the notch stays while the Auto
        // Engineer says it is waiting for the brakes, and is let go of the look after it is not, and at once when its reverser is written). A loop that ended lets go and holds a new start off 90 s.
        // With no engineer to ask it is read as the loop's end (the safe way).
        internal static void AeLeft(Car car)
        {
            if (!Armed) return;
            try
            {
                if (!(car is DieselLocomotive loco)) return;
                Rec r = Steam.Find(loco);
                AutoEngineer ae = EngineerOf(loco);
                bool run = (object)ae != null && RunGet(ae);
                if (r == null)
                {
                    if (DebugLog.On) Dbg.IdleUpNoRecord(loco, (object)ae != null, run);   // a notice before the engine's first look (a world just loaded): nothing to note it on
                    return;
                }
                double now = Now();
                if (run) { r.IuStartAt = now; return; }
                r.IuAeAt = now; r.IuAeBy = (object)ae == null ? "no-engineer" : "loop-end";
                if (r.IuHeld) Put(loco, "ae-left");
            }
            catch (Exception e) { Failed("the Auto Engineer's start", e); }
        }

        private static AutoEngineer EngineerOf(DieselLocomotive loco)
        {
            AutoEngineerPlanner pl = loco.AutoEngineerPlanner;
            return (object)pl == null || EngineerF == null ? null : EngineerF.GetValue(pl) as AutoEngineer;
        }

        // The mod's switch is off in this world: a notch held for this engine goes back to the saved throttle
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Off(DieselLocomotive loco)
        {
            if (!Armed || Held.Count == 0) return;
            try { if (Held.Contains(loco)) Put(loco, "off"); }
            catch (Exception e) { Failed("letting go of the notch", e); }
        }

        // Everything let go: a world unloads, the mod is unticked
        internal static void LeaveWorld()
        {
            for (int i = Held.Count - 1; i >= 0; i--)
            {
                try { Put(Held[i], "world"); } catch (Exception) { }
            }
            Held.Clear();
        }

        private static double Now() => NowSeam != null ? NowSeam() : TimeWeather.Now.TotalSeconds;

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-idleup", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: idle up for air is off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // ---- the once-a-second look (Diesel.Tick, after the pump's rate is set) ----
        // Host: decide. Client: copy the host's "iu" key. engineOk: this mod's own prime mover, running with fuel, not stopped by the mod or RTB, not in transit.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Tick(DieselLocomotive loco, Rec r, IPrimeMover pm, bool host, bool engineOk, double now)
        {
            if (!Armed) return;
            try
            {
                if (host) HostLook(loco, r, pm, engineOk, now);
                else ClientLook(loco, r, pm, engineOk);
            }
            catch (Exception e) { Failed("the idle up look", e); }
        }

        private static void HostLook(DieselLocomotive loco, Rec r, IPrimeMover pm, bool engineOk, double now)
        {
            var air = loco.air as LocomotiveAirSystem;
            if ((object)air == null || (object)air.MainReservoir == null || (object)air.BrakeLine == null) return;
            bool held = r.IuHeld;
            Steam.AskPump(loco, r);
            bool fits = r.PumpHas && r.Pump.Diesel;
            bool allowed = Allowed && fits && (pm is Model.Physics.DieselPrimeMover);
            float thr = Saved(loco, Steam.ThrottleKey), rev = Saved(loco, ReverserKey);
            bool kvIdle = thr <= 0.001f && Math.Abs(rev) <= 0.001f && pm.Reverser == 0;
            bool follower = false;
            if (air.IsMuEnabled && (object)MuSource != null) follower = (object)MuSource(loco) != null;
            double speed = loco.velocity;
            double target = Math.Min(air.LapTrainBrakePressure, air.brakeFeedValvePressure);
            bool isShort = Burn.IdleUp.Short(held, air.BrakeLine.Pressure, target, air.MainReservoir.Pressure, air.compressorLimitLower, air.compressorLimitUpper);
            // the Auto Engineer: a loop that ended lately blocks; a departure it started (Stopped to Starting) is worked with while it waits for the train's brakes (its cylinders over 5 psi: the
            // air is short by its own word, the pipe at the lead reads charged long before the rear cars' brakes are off), and let go of once it is not waiting
            bool aeLatched = now - r.IuAeAt < Burn.IdleUp.AeLatchSeconds;
            bool starting = false, waiting = false;
            if (!kvIdle) r.IuStartAt = double.NegativeInfinity;   // its reverser or throttle is written: the start is on its way, the game's own
            else
            {
                // The Auto Engineer's brake wait is read at the look itself, whatever the notice did: a notice before the engine had a record (a world just loaded), or with no engineer
                // to ask, no longer matters. An engine that can idle up, standing with both levers at 0, is asked whether its Auto Engineer is running and waiting for the brakes (AutoEngineer.WaitingForBrakes, AutoEngineer.Run):
                // then it is in a start, its own window opens, and a latch set for want of an engineer is cleared.
                bool inWin = now - r.IuStartAt < Burn.IdleUp.AeStartSeconds;
                if (inWin || (allowed && engineOk && Math.Abs(speed) <= Burn.IdleUp.StillMps))
                {
                    AutoEngineer ae = EngineerOf(loco);
                    waiting = (object)ae != null && RunGet(ae) && WaitGet(ae);
                    if (waiting)
                    {
                        if (!inWin) { r.IuStartAt = now; inWin = true; }
                        if (r.IuAeBy == "no-engineer") { r.IuAeAt = double.NegativeInfinity; aeLatched = false; }
                    }
                }
                if (inWin)
                {
                    starting = true;
                    if (!waiting && now - r.IuStartAt >= Burn.IdleUp.AeGraceSeconds) aeLatched = true;
                }
            }
            bool rawShort = isShort;
            if (starting && waiting) isShort = true;
            string why;
            int v = Burn.IdleUp.Step(held, ref r.IuArm, allowed, engineOk && pm.Running && pm.HasFuel, air.IsCutOut, follower, kvIdle, aeLatched, speed, air.compressorRunning, isShort, out why);
            if (v == Burn.IdleUp.None && !held && DebugLog.On && (rawShort || (starting && waiting))) SkipLine(loco, r, air, pm, engineOk, allowed, follower, kvIdle, aeLatched, speed, isShort, target, starting, waiting, now);
            if (v == Burn.IdleUp.Start)
            {
                int notch = Burn.IdleUp.Notch;
                int was = pm.Notch;
                pm.Notch = notch;
                Held.Add(loco);
                r.IuHeld = true; r.IuSince = now;
                Starts++;
                State.WriteIdleUp(loco.KeyValueObject, true);
                if (DebugLog.On) Dbg.IdleUpOn(loco, r, air, target, was, notch, starting && waiting);
            }
            else if (v == Burn.IdleUp.Drop)
            {
                if (r.IuHeld) Put(loco, why);
            }
            else if (v == Burn.IdleUp.Keep)
            {
                if (pm.Notch != Burn.IdleUp.Notch) pm.Notch = Burn.IdleUp.Notch;   // the game wrote the prime mover behind us without a saved change (a model reload): put the notch up again
            }
            // the key follows what is held (a stop is written here, never inside the game's observer)
            if (!r.IuHeld && State.ReadIdleUp(loco.KeyValueObject)) State.WriteIdleUp(loco.KeyValueObject, false);
        }

        // the debug log only: why a look that the air or the Auto Engineer's wait called for did not start idle up. Once per Auto Engineer start for each why that appears, and once a minute for a
        // standing engine with short air. The arm count is the one after the look.
        private static void SkipLine(DieselLocomotive loco, Rec r, LocomotiveAirSystem air, IPrimeMover pm, bool engineOk, bool allowed, bool follower, bool kvIdle, bool aeLatched, double speed, bool isShort, double target, bool starting, bool waiting, double now)
        {
            string w = Burn.IdleUp.SkipWhy(allowed, engineOk && pm.Running, pm.HasFuel, air.IsCutOut, follower, kvIdle, aeLatched, speed, air.compressorRunning, isShort, r.IuArm);
            if (w == null) return;
            double key = starting ? r.IuStartAt : double.NaN;
            bool again = starting ? !(r.IuSkipFor == key) || r.IuSkipWhy != w : now - r.IuSkipAt >= 60.0 || r.IuSkipWhy != w;
            if (!again) return;
            r.IuSkipFor = key; r.IuSkipWhy = w; r.IuSkipAt = now;
            double left = double.NaN; string by = "-";
            if (w == "ae-latched")
            {
                if (now - r.IuAeAt < Burn.IdleUp.AeLatchSeconds) { left = Burn.IdleUp.AeLatchSeconds - (now - r.IuAeAt); by = r.IuAeBy ?? "loop-end"; }
                else { left = Math.Max(0.0, Burn.IdleUp.AeStartSeconds - (now - r.IuStartAt)); by = "not-waiting"; }
            }
            if (DebugLog.On) Dbg.IdleUpSkip(loco, w, starting, waiting, air, target, r.IuArm, left, by);
        }

        private static void ClientLook(DieselLocomotive loco, Rec r, IPrimeMover pm, bool engineOk)
        {
            bool key = State.ReadIdleUp(loco.KeyValueObject);
            bool kvIdle = Saved(loco, Steam.ThrottleKey) <= 0.001f && Math.Abs(Saved(loco, ReverserKey)) <= 0.001f && pm.Reverser == 0;
            bool want = key && engineOk && pm.Running && pm.HasFuel && kvIdle && (pm is Model.Physics.DieselPrimeMover);
            if (want && !r.IuHeld)
            {
                int was = pm.Notch;
                pm.Notch = Burn.IdleUp.Notch;
                Held.Add(loco);
                r.IuHeld = true;
                if (DebugLog.On) Dbg.IdleUpClient(loco, true, was);
            }
            else if (!want && r.IuHeld) Put(loco, key ? "client" : "host");
            else if (want && pm.Notch != Burn.IdleUp.Notch) pm.Notch = Burn.IdleUp.Notch;
        }
    }
}
