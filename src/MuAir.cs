using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.State;
using HarmonyLib;
using Model;
using Model.Physics;
using UnityEngine;

namespace RealisticFuelUse
{
    // Since 1.6.0 the main reservoirs of diesel units running in multiple are joined, as their main reservoir equalizing pipe joins them
    // [E, not looked up], so every unit's compressor helps charge the train. In the game each locomotive's main reservoir feeds its own brake line and its own tender only:
    // a trailing unit's pump fills a reservoir nothing draws from.
    // WHAT IS MU: the game's own notion. A unit is in multiple when its MU switch is on (BaseLocomotive.IsMuEnabled, the car's Mu control key; the car window's MU
    // toggle sets it and cuts the unit out) and it follows a source: the nearest locomotive that is not cut out, found through coupled cars with air, tenders
    // skipped, stopping at the first car that is no locomotive (FindMuSourceLocomotive). The air system keeps the answer: a cut-out unit with MU on defers to
    // its source's air (LocomotiveAirSystem._ShouldDeferToLocomotiveAir, cached once a second by PeriodicUpdateForMu, and read
    // back with TryGetDeferredLocomotiveAir). That cached answer is what is asked here, once a second for every diesel.
    // WHO IS JOINED: a DIESEL unit that defers to a DIESEL source. A steam engine is never joined, as a unit or as a source: double-headed steam engines and helpers had no main
    // reservoir pipe between them [E], each pump fills its own reservoir.
    // HOW: a postfix on TrainController.FixedUpdate (the air graph has just copied its pressures back to the cars; a pressure written to a car's own Reservoir is
    // what the next update starts from; the way AirLeaks writes). Every physics step each group (a source and the units that defer to it) is set to its volume-weighted mean
    // (Burn.Pump.Joined); a group within 0.01 psi of its mean is not written, so a settled group costs a few compares. A sleeping graph is woken when the shared pressure is at a
    // pump's start (Burn.AirLeak.WakePump), or that pump would never start. No allocation in the step: the pairs are kept in two lists, refilled once a second.
    // Host only. Off with the mod, the setting, or after five errors.
    internal static class MuAir
    {
        private const int MaxFailures = 5;
        internal delegate bool DeferredFn(LocomotiveAirSystem unit, out LocomotiveAirSystem source);
        internal static bool On;                    // the patch is on
        internal static MethodInfo FixedM;          // TrainController.FixedUpdate
        internal static DeferredFn Deferred;        // LocomotiveAirSystem.TryGetDeferredLocomotiveAir
        private static int _failures;
        private static float _timer = 1f;           // the first step looks
        private static readonly List<LocomotiveAirSystem> Unit = new List<LocomotiveAirSystem>(), Source = new List<LocomotiveAirSystem>();
        private static bool[] _done = new bool[16];

        // the gate's seams and counts: the physics step (Time.fixedDeltaTime is native); looks made, pairs found at the last look, groups written, graphs woken
        internal static Func<float> StepSeam = null;
        internal static int Looks, Pairs, Writes, Woke;

        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Main.Settings.enabled && Main.Settings.joinMuReservoirs && StateManager.IsHost;

        internal static void Reset() { _failures = 0; _timer = 1f; Looks = Pairs = Writes = Woke = 0; Unit.Clear(); Source.Clear(); }

        // TrainController.FixedUpdate() as C135; LocomotiveAirSystem.TryGetDeferredLocomotiveAir(out LocomotiveAirSystem) is an internal instance bool
        // that returns the cached deferral answer.
        internal static bool Resolve()
        {
            FixedM = null; Deferred = null;
            try
            {
                MethodInfo m = typeof(TrainController).GetMethod("FixedUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                MethodInfo d = typeof(LocomotiveAirSystem).GetMethod("TryGetDeferredLocomotiveAir", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new[] { typeof(LocomotiveAirSystem).MakeByRefType() }, null);
                if (m == null || m.ReturnType != typeof(void) || d == null || d.ReturnType != typeof(bool) || !d.GetParameters()[0].IsOut) return false;
                Deferred = (DeferredFn)Delegate.CreateDelegate(typeof(DeferredFn), d);
                FixedM = m;
                return true;
            }
            catch (Exception) { FixedM = null; Deferred = null; return false; }
        }

        internal static void Patch(Harmony harmony)
        {
            On = false;
            if (!Resolve()) { Main.Log?.Warning("Realistic Steam and Fuel Use: MU main reservoirs stay apart on this game version (its MU air isn't as expected); the rest of the mod works"); return; }
            try
            {
                RuntimeHelpers.PrepareMethod(typeof(MuAir).GetMethod(nameof(AfterFixed), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(FixedM, postfix: new HarmonyMethod(typeof(MuAir).GetMethod(nameof(AfterFixed), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: MU main reservoirs stay apart (the hook wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                On = false;
            }
        }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Unit.Clear(); Source.Clear();
                Main.WarnOnce("fail-muair", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: MU main reservoirs stay apart for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // every physics step: the clock, and the groups found at the last look
        private static void AfterFixed()
        {
            if (!Live) { if (Unit.Count > 0) { Unit.Clear(); Source.Clear(); _timer = 1f; } return; }
            try
            {
                _timer += StepSeam != null ? StepSeam() : Time.fixedDeltaTime;
                if (_timer >= 1f) { _timer = 0f; Look(); }
                if (Unit.Count > 0) Join();
            }
            catch (Exception e) { Failed("joining the MU main reservoirs", e); }
        }

        // Once a second: every diesel unit that defers to a diesel source (the lists are kept, nothing is allocated once they have grown)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Look()
        {
            int before = Unit.Count;
            Unit.Clear(); Source.Clear(); Looks++;
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            IReadOnlyCollection<Car> all = tc.Cars;
            if (all == null) return;
            List<Car> list = all as List<Car>;
            if (list != null) { for (int i = 0; i < list.Count; i++) Consider(list[i]); }
            else foreach (Car car in all) Consider(car);
            Pairs = Unit.Count;
            if (DebugLog.On && Unit.Count != before) Dbg.MuJoin(Unit.Count);   // one line when the number of joined units changes, never one a second
        }

        private static void Consider(Car car)
        {
            if ((object)car == null || car.IsInBardo || !(car is DieselLocomotive)) return;
            var unit = car.air as LocomotiveAirSystem;
            if ((object)unit == null || (object)unit.MainReservoir == null || !unit.IsCutOut || !unit.IsMuEnabled) return;
            LocomotiveAirSystem source;
            if (!Deferred(unit, out source) || (object)source == null || ReferenceEquals(source, unit) || (object)source.MainReservoir == null) return;
            if (!(source.car is DieselLocomotive)) return;   // a steam engine at the head: no pipe
            Unit.Add(unit); Source.Add(source);
        }

        // a pair found at the last look still stands: the unit still cut out and in multiple, its source still cut in, both in the same train
        private static bool Stands(LocomotiveAirSystem unit, LocomotiveAirSystem source)
        {
            if (!unit.IsCutOut || !unit.IsMuEnabled || source.IsCutOut) return false;
            Car a = unit.car, b = source.car;
            return (object)a != null && (object)b != null && (object)a.set != null && ReferenceEquals(a.set, b.set);
        }

        // Does this source have a unit joined to it that makes air (for the air leaks' "is this cut supplied": a shut-down lead unit is fed by the units behind it)
        internal static bool Fed(LocomotiveAirSystem source)
        {
            if (!Live) return false;
            for (int i = 0; i < Unit.Count; i++)
                if (ReferenceEquals(Source[i], source) && Unit[i].HasFuel && !Slug.Is(Unit[i].car) && Stands(Unit[i], source)) return true;   // 1.6.4: a slug makes no air
            return false;
        }

        private static bool Put(Reservoir r, double mean, CarAirSystem air)
        {
            if (Math.Abs(r.Pressure - mean) <= Burn.Pump.JoinEps) return false;
            r.Pressure = (float)mean;
            air.NeedsSend = true;
            return true;
        }

        // Every group to its volume-weighted mean
        internal static void Join()
        {
            int n = Unit.Count;
            if (_done.Length < n) _done = new bool[2 * n];
            for (int i = 0; i < n; i++) _done[i] = false;
            for (int i = 0; i < n; i++)
            {
                if (_done[i]) continue;
                LocomotiveAirSystem source = Source[i];
                Reservoir sm = source.MainReservoir;
                double pv = (double)sm.Pressure * sm.Volume, v = sm.Volume;
                int members = 0;
                for (int j = i; j < n; j++)
                {
                    if (!ReferenceEquals(Source[j], source)) continue;
                    _done[j] = true;
                    if (!Stands(Unit[j], source)) continue;
                    Reservoir um = Unit[j].MainReservoir;
                    pv += (double)um.Pressure * um.Volume; v += um.Volume; members++;
                }
                if (members == 0) continue;
                double mean = Burn.Pump.Joined(pv, v);
                bool wrote = Put(sm, mean, source);
                bool wake = Burn.AirLeak.WakePump(false, source.HasFuel, source.compressorRunning, mean, source.compressorLimitLower);
                for (int j = i; j < n; j++)
                {
                    if (!ReferenceEquals(Source[j], source) || !Stands(Unit[j], source)) continue;
                    LocomotiveAirSystem u = Unit[j];
                    if (Put(u.MainReservoir, mean, u)) wrote = true;
                    if (!wake) wake = Burn.AirLeak.WakePump(false, u.HasFuel, u.compressorRunning, mean, u.compressorLimitLower);
                }
                if (!wrote) continue;
                Writes++;
                if (wake) { source.car.set.MarkAirActive(); Woke++; }
            }
        }
    }
}
