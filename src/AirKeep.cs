using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game.Events;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Physics;

namespace RealisticFuelUse
{
    // THE MAIN RESERVOIR IN THE SAVE. The game saves each car's brake pipe, auxiliary reservoir and brake cylinder (Snapshot.CarAir) but not a locomotive's main reservoir, and a
    // world load builds every engine's at 140 psi, so a save made while an engine was still raising air came back with air it never built and Air until pressure (Hold) lifted at its first
    // look. The save keeps what the game forgets, for every locomotive with a LocomotiveAirSystem, steam and diesel:
    //  - SAVE: the game publishes WorldWillSave first thing when it captures a save (WorldStore.CaptureWorldSnapshot), before it reads any car's data into the snapshot. The host's handler writes each
    //    engine's main reservoir, to 0.1 psi, into the engine's own key-value data (Key), so it rides in the save with the car's other data and the mod keeps no file. Written only then, never per tick:
    //    a write of an equal value sends nothing, and a value that moved goes out once per save.
    //  - LOAD: the mod's world load runs after the game has restored the snapshot (EnterWorld, from OnWorldLoad), in the same call that restored it with no step of the game's between, so the engine has
    //    its 140 and nothing has run on it yet. The host puts the stored pressure back (held to 0..140), tells the air graph (IntegrationSet.MarkAirActive, as AirLeaks does) and clears the key, so a
    //    second run of this step in the same session (a mod ticked in game) finds nothing. An engine with no key (an older save, a new engine) keeps the game's 140: today's behavior.
    // Host only (the game's air follows the host on every machine). Off when the mod or its switch is off. No setting: it is the game forgetting, not a steam rule.
    // WorldWillSave is published before any car's data is read into a save: Game.Persistence.WorldStore.CaptureWorldSnapshot publishes it first, then TrainController.PopulateSnapshotForSave
    // reads each car's KeyValueObject.SnapshotValues(); EventBus.Subscribe<T>(Action<T>) answers an IDisposable; a "_" key is host-write-only and rides in the save like the mod's other keys.
    // A save keeps no main reservoir and a load builds it at 140: LocomotiveAirSystem.MainReservoir is built with 140 psi, the snapshot's air is the brake line, auxiliary reservoir and cylinder only,
    // and a load runs StateManager.PopulateFromRemoteSnapshot (cars, air and properties restored) and then ExecuteMainScriptsOnWorldLoad which reaches every mod's OnWorldLoad (ModAssemblyManager.WorldLoad),
    // no await between the two.
    internal static class AirKeep
    {
        internal const string Key = "_ashenmare.realistic-fuel-use.mr";   // Float psi, host-written at a save, consumed at the world load
        private const int MaxFailures = 5;
        private static int _failures;
        private static IDisposable _sub;
        internal static int Saved, Restored;   // counts the gate reads: engines written at the last save, engines put back at the last world load

        internal static bool Live => Switch.Live && _failures < MaxFailures && Main.Settings.enabled && StateManager.IsHost;

        // A world was entered (Hooks.EnterWorld, after the game's restore): the stored pressures go back, then the save hook goes on.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EnterWorld()
        {
            _failures = 0; Saved = Restored = 0;
            LeaveWorld();
            if (!StateManager.IsHost) return;
            try { if (Live) Restored = Restore(); }   // the mod off here: the game's own 140 (the key stays for a world loaded with it on)
            catch (Exception e) { Fail("restore", PathClean.CleanText(e.ToString(), 2000)); }
            try { _sub = Subscribe(); }
            catch (Exception e) { Fail("subscribe", PathClean.CleanText(e.ToString(), 2000)); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void LeaveWorld()
        {
            IDisposable s = _sub;
            _sub = null;
            try { if (s != null) s.Dispose(); } catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IDisposable Subscribe() => EventBus.Subscribe<WorldWillSave>(OnWillSave);

        // the save: the host writes (Live), and a throw is counted, never let into the game's save
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void OnWillSave(WorldWillSave message)
        {
            if (!Live) return;
            try { Saved = Save(); if (DebugLog.On) Dbg.MainSaved(Saved); }
            catch (Exception e) { Fail("save", PathClean.CleanText(e.ToString(), 2000)); }
        }

        // every engine's main reservoir into its saved data; returns the engines written
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Save()
        {
            TrainController tc = TrainController.Shared;   // 
            if ((object)tc == null) return 0;
            int n = 0;
            foreach (Car car in tc.Cars)
            {
                var air = car.air as LocomotiveAirSystem;
                if ((object)air == null || (object)air.MainReservoir == null || (object)car.KeyValueObject == null) continue;
                double psi = MainKeep.Keep(air.MainReservoir.Pressure);
                if (double.IsNaN(psi)) continue;
                car.KeyValueObject[Key] = Value.Float((float)psi);
                n++;
            }
            return n;
        }

        // every engine with a stored pressure gets it back and the key is cleared; returns the engines put back
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Restore()
        {
            TrainController tc = TrainController.Shared;   // 
            if ((object)tc == null) return 0;
            int n = 0;
            foreach (Car car in tc.Cars)
            {
                var air = car.air as LocomotiveAirSystem;
                if ((object)air == null || (object)air.MainReservoir == null || (object)car.KeyValueObject == null) continue;
                Value v = car.KeyValueObject[Key];
                if (v.IsNull) continue;
                double stored = v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int ? v.FloatValue : double.NaN;
                car.KeyValueObject[Key] = Value.Null();
                double psi = MainKeep.Restore(stored);
                if (double.IsNaN(psi)) continue;
                air.MainReservoir.Pressure = (float)psi;
                Model.Physics.IntegrationSet set = car.set;
                if ((object)set != null) set.MarkAirActive();
                n++;
                if (DebugLog.On) Dbg.MainBack(car.id, air.MainReservoir.Pressure);
            }
            return n;
        }

        private static void Fail(string where, string cleaned)
        {
            try
            {
                Main.WarnOnce("fail-airkeep-" + where, "Realistic Steam and Fuel Use: keeping the main reservoir in the save (" + where + ") failed (logged once): " + cleaned);
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the main reservoir is not kept in saves for this session after repeated errors");
            }
            catch (Exception) { }
        }
    }
}
