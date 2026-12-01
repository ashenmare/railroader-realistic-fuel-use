using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Helpers.Animation;
using KeyValue.Runtime;
using Model;
using RollingStock.Controls;
using UnityEngine;

namespace RealisticFuelUse
{
    // Since 1.3.0 a diesel shut down (the auto start-stop's, or Control's own shut down) has its radiator fans slow to a stop, and they spin up again when it starts.
    // The game has no engine-off idea for its fans (the game's code and the packs' bundles): SD7's fans are a looping state in an AnimatorController ("RadiatorFans", no parameters,
    // two layers at speed 4) on the model's "engine" Animator; the GP9's are a looping KeyValueBoolAnimator on the key "gp9.radiator_fans.running" that the pack's own script
    // sets true at every model load; the F7 and the SW1 have no fan animation (static meshes), the compressor's fan animation follows the compressor (the game stops it at HasFuel false).
    // So the speeds are scaled here: Animator.speed for a fan controller, the animator's playable speed for a fan KeyValueBoolAnimator. Once a second per diesel from Diesel.Tick, on every
    // machine, read from the saved engine-off state (State.ReadDiesel, the host's word, already replicated); nothing is written to any car, so a client only moves its own models.
    // No work at all for an engine running at full speed, none for a model not loaded, none for a diesel with no fan animation (the search finds nothing, once per model).
    internal static class Fans
    {
        internal static bool Broken;   // a throw turns the feature off for the session (a visual one never counts toward the mod's stand-down)
        internal static int Seen, Applied, Restored;   // the gate reads them: models searched, steps applied, animators put back to full speed

        // gate only (tools/gamecheck): the model's body, and what the search finds (a Set), in place of the real components Unity can't make under plain mono
        internal static Func<DieselLocomotive, UnityEngine.Object> BodySeam = null;
        internal static Func<DieselLocomotive, object> SearchSeam = null;
        internal static Action<object, double, Car> ApplySeam = null;   // gate only: what the share was applied to, with the car whose key reads on or off
        internal static void Reset() { Seen = Applied = Restored = 0; Broken = false; }

        internal sealed class Set
        {
            internal readonly List<KeyValueBoolAnimator> Keyed = new List<KeyValueBoolAnimator>();
            internal readonly List<Animator> Controlled = new List<Animator>();
            internal readonly List<float> ControlledOrig = new List<float>();   // each controlled Animator's own speed when found, put back by RestoreAll
            internal bool Empty => Keyed.Count == 0 && Controlled.Count == 0;
        }

        private static FieldInfo _playableF;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sync(DieselLocomotive loco, Rec r, bool off, double dt)
        {
            if (Broken) return;
            try
            {
                if (!r.FanSeeded) { r.FanSeeded = true; r.FanShare = off ? 0.0 : 1.0; }   // 1.3.0: first sight of this engine (a world loaded with it already shut down): start from the saved state, no spin and stop
                r.FanLoco = loco;
                if (DebugLog.On && r.FanLogged != 0 && r.FanLogged != (off ? 1 : 2)) Dbg.Fans(loco.id, off, r.FanShare);   // 1.6.2: one line when the fans are told to stop or turn again
                r.FanLogged = off ? 1 : 2;
                bool moving = FanRamp.Moving(r.FanShare, off);
                if (!off && !moving) { if (r.FanSet != null || r.FanLooked) { r.FanSet = null; r.FanBody = null; r.FanLooked = false; } return; }   // running, fans at their own speed: nothing held, nothing found
                UnityEngine.Object body = Body(loco);
                if (body == null) { r.FanSet = null; r.FanBody = null; r.FanLooked = false; r.FanShare = FanRamp.Step(r.FanShare, off, dt); return; }   // no model: the share still moves
                if (!ReferenceEquals(r.FanBody, body) || !IsAlive(r.FanBody as UnityEngine.Object)) { r.FanBody = body; r.FanSet = null; r.FanLooked = false; }
                if (!r.FanLooked) { r.FanLooked = true; Seen++; r.FanSet = Search(loco); }   // once per loaded model and shutdown
                Set set = r.FanSet as Set;
                double share = FanRamp.Step(r.FanShare, off, dt);
                r.FanShare = share;
                if (set == null || set.Empty) return;   // a model with no fan animation: nothing to move
                Apply(loco, set, share, false);
                Applied++;
                r.FanTouched = share < 1.0;   // 1.3.0: an animator this mod scaled is put back by RestoreAll
            }
            catch (Exception failure)
            {
                Broken = true;
                try { RestoreAll(); } catch (Exception) { }   // 1.3.0: no animator is left slowed when the feature turns itself off
                Main.WarnOnce("fail-fans", "Realistic Steam and Fuel Use: the radiator fans' follow of the engine-off state failed and is off for this session (logged once): " + PathClean.CleanText(failure.ToString(), 2000));
            }
        }

        // 1.3.0: every animator this mod scaled goes back to its own speed, once: the feature turned itself off (Broken), the mod stood down or was unloaded (Hooks.LeaveWorld), a world left.
        // Never throws; one destroyed animator does not stop the rest.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RestoreAll()
        {
            foreach (Rec r in Steam.AllRecs())
            {
                try
                {
                    Set set = r.FanSet as Set; DieselLocomotive loco = r.FanLoco as DieselLocomotive;
                    bool was = r.FanTouched;
                    r.FanShare = 1.0; r.FanTouched = false; r.FanSet = null; r.FanBody = null; r.FanLooked = false;
                    if (!was || set == null || set.Empty || loco == null) continue;
                    Apply(loco, set, 1.0, true);
                    Restored++;
                }
                catch (Exception) { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object Body(DieselLocomotive loco) => BodySeam != null ? BodySeam(loco) : loco.BodyTransform;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsAlive(UnityEngine.Object o) => o != null;

        // The fan animators of a loaded model: a looping KeyValueBoolAnimator whose key names a fan and is not the compressor's, and an Animator whose controller is a fan's.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object Search(DieselLocomotive loco)
        {
            if (SearchSeam != null) return SearchSeam(loco);
            var set = new Set();
            Transform body = loco.BodyTransform;
            foreach (KeyValueBoolAnimator a in body.GetComponentsInChildren<KeyValueBoolAnimator>(true))
                if (IsFanKey(a.key) && (object)a.animationClip != null && a.animationClip.isLooping) set.Keyed.Add(a);
            foreach (Animator an in body.GetComponentsInChildren<Animator>(true))
                if ((object)an.runtimeAnimatorController != null && IsFanAnimator(an.runtimeAnimatorController.name, an.GetComponent<PlayableGraphAnimatorAdapter>() != null)) { set.Controlled.Add(an); set.ControlledOrig.Add(an.speed); }
            return set;
        }

        internal static bool IsFanKey(string key) => key != null && key.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0;
        // 1.4.0: an Animator is a fan's by its controller's name alone. Its PlayableGraphAnimatorAdapter says nothing: the SD7's only Animator (the model's "engine", controller
        // RadiatorFans, ld-sd7 bundle read with UnityPy) also carries the adapter the game adds at runtime for every KeyValueBoolAnimator and control clip on that model
        // (KeyValueBoolAnimator.cs OnEnableWithProperties: animator.PlayableGraphAdapter().AddPlayable). 1.3.0 skipped any Animator with the adapter, so it skipped the fans and they never stopped.
        // A graph-only Animator (a door) has no controller, which the first test already leaves out.
        internal static bool IsFanAnimator(string controllerName, bool hasGraphAdapter) => IsFanName(controllerName);
        internal static bool IsFanName(string name) => name != null && name.IndexOf("fan", StringComparison.OrdinalIgnoreCase) >= 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Apply(DieselLocomotive loco, Set set, double share, bool restore)
        {
            if (ApplySeam != null) { ApplySeam(set, share, loco); return; }   // the gate's seam (restore too: a share of 1)
            KeyValueObject kv = loco.KeyValueObject;
            for (int i = 0; i < set.Keyed.Count; i++)
            {
                KeyValueBoolAnimator a = set.Keyed[i];
                if ((object)a == null) continue;
                try { ApplyKeyed(kv, a, share); } catch (Exception) { if (!restore) throw; }
            }
            for (int i = 0; i < set.Controlled.Count; i++)
            {
                Animator an = set.Controlled[i];
                if ((object)an == null) continue;
                try { an.speed = restore && i < set.ControlledOrig.Count ? set.ControlledOrig[i] : (float)share; } catch (Exception) { if (!restore) throw; }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyKeyed(KeyValueObject kv, KeyValueBoolAnimator a, double share)
        {
            if (_playableF == null) _playableF = typeof(KeyValueBoolAnimator).GetField("_playable", BindingFlags.Instance | BindingFlags.NonPublic);
            PlayableHandle h = _playableF?.GetValue(a) as PlayableHandle;
            if (h == null) return;   // not enabled yet: its own OnEnable sets its speed
            bool on = kv[a.key].BoolValue;
            if (a.invert) on = !on;
            h.Speed = FanRamp.Speed(on, a.speed, share);
        }
    }
}
