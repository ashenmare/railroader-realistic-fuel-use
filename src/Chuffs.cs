using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Model;
using RollingStock;
using RollingStock.Steam;
using UnityEngine;

namespace RealisticFuelUse
{
    // Since 1.4.0 a cold engine hauled by another is a dead engine until it gets steam, with no chuffs, and the whistle does not steam at 0 psi.
    // The game's exhaust beats: Chuff.FixedUpdate turns the road speed into the filter's engine speed and schedules the smoke puff from the filter's
    // phase; ChuffFilter.OnAudioFilterRead writes silence when that speed is under 0.001. Nothing in the game looks at the engine's fuel there:
    // a hauled dead engine's wheels turn, so it chuffs (the stack's effect and its effort do stop at HasFuel false). So a prefix on Chuff.FixedUpdate
    // puts 0 in its _absVelocity while the engine has no working steam: no beat, no puff, and ApplyDistanceMoved writes the speed again at the next move (nothing to put back).
    // "No working steam" is this mod's own rule, Rec.ChuffDead, set once a second on every machine in Steam.Tick: fire states on and HasFuel false as the mod sets it (no water, or the
    // pressure under what it can start its train on, Move.Can). An engine with steam up chuffs as the game has it.
    // The whistle: the sound already follows the pressure (Steam.Blow, the setting "Whistle follows boiler pressure": the value on its way to the whistle player is the cord x Burn.WhistleShare,
    // 0 with no pressure). The plume does not: the game sets its Rate from the raw cord x 100 in an observer registered after the one that feeds the sound (set up after
    // BaseLocomotive.DidLoadModels), so Dead.Plume re-sets it from Steam.Cord, which the game calls every frame while the cab is loaded.
    // Visual and audio only; nothing is written to any car, no network traffic.
    internal static class Dead
    {
        private const int MaxFailures = 5;
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static bool On;
        internal static MethodInfo FixedM;
        private static int _failures;
        internal static int Silenced;   // the gate reads it: fixed steps silenced

        // the gate's seam: whether a Chuff's engine is dead (null in the game)
        internal static Func<object, bool> DeadSeam = null;
        internal static Action<object, float> PlumeSeam = null;   // gate only: the rate the plume was given
        internal const int PlumeRetry = 120;                       // calls skipped after a search that found no whistle controller

        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Main.Settings.enabled;

        private static ConditionalWeakTable<object, Holder> _holders = new ConditionalWeakTable<object, Holder>();
        private sealed class Holder { internal SteamLocomotive Loco; internal Rec Rec; internal int Wait; }

        internal static void Reset() { _failures = 0; Silenced = 0; _holders = new ConditionalWeakTable<object, Holder>(); }

        // Chuff.FixedUpdate() private with a private float _absVelocity; WhistleController.EffectWrapper (SmokeEffectWrapper, public readonly struct: IsValid, Rate)
        internal static bool Resolve()
        {
            FixedM = null;
            try
            {
                var t = typeof(Chuff);
                MethodInfo m = t.GetMethod("FixedUpdate", Inst, null, Type.EmptyTypes, null);
                bool ok = m != null && m.ReturnType == typeof(void) && t.GetField("_absVelocity", Inst)?.FieldType == typeof(float)
                    && typeof(WhistleController).GetProperty("EffectWrapper")?.PropertyType == typeof(SmokeEffectWrapper)
                    && typeof(SmokeEffectWrapper).GetProperty("Rate")?.GetSetMethod() != null && typeof(SmokeEffectWrapper).GetProperty("IsValid") != null;
                if (ok) FixedM = m;
                return ok;
            }
            catch (Exception) { return false; }
        }

        internal static void Patch(Harmony harmony)
        {
            On = false;
            if (!Resolve()) { Main.Log?.Warning("Realistic Steam and Fuel Use: a hauled dead engine's exhaust stays the game's own on this game version (its chuff isn't as expected); the rest of the mod works"); return; }
            try
            {
                RuntimeHelpers.PrepareMethod(typeof(Dead).GetMethod(nameof(BeforeFixed), BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(FixedM, prefix: new HarmonyMethod(typeof(Dead).GetMethod(nameof(BeforeFixed), BindingFlags.Static | BindingFlags.NonPublic)));
                On = true;
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: a hauled dead engine's exhaust stays the game's own (its hook wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                try { harmony.Unpatch(FixedM, HarmonyPatchType.All, harmony.Id); } catch (Exception) { }
                On = false;
            }
        }

        private static void BeforeFixed(Chuff __instance, ref float ____absVelocity)
        {
            if (!Live) return;
            try
            {
                if (____absVelocity == 0f || !IsDead(__instance)) return;
                ____absVelocity = 0f; Silenced++;
            }
            catch (Exception e)
            {
                try
                {
                    Main.WarnOnce("fail-dead", "Realistic Steam and Fuel Use: the dead engine's silence failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                    if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: a hauled dead engine's exhaust is the game's own for this session after repeated errors");
                }
                catch (Exception) { }
            }
        }

        internal static bool IsDead(Component chuff)
        {
            if (DeadSeam != null) return DeadSeam(chuff);
            if (!_holders.TryGetValue(chuff, out Holder h)) { h = new Holder(); _holders.Add(chuff, h); }
            if (h.Loco == null)
            {
                if (h.Wait > 0) { h.Wait--; return false; }
                SteamLocomotive loco = chuff.GetComponentInParent<SteamLocomotive>();
                if ((object)loco == null) { h.Wait = 300; return false; }
                h.Loco = loco;
            }
            if (h.Rec == null) { h.Rec = Steam.Find(h.Loco); if (h.Rec == null) return false; }
            return h.Rec.ChuffDead;
        }

        // The steam plume of an underblown whistle: the cord as pulled x the same share as the sound. Only with the whistle setting on and fire states on (the share is 1 otherwise).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Plume(SteamLocomotive loco, Rec r)
        {
            if (!Main.Settings.whistleFollowsPressure || !Cfg.Now.Fire || r.Blow >= 1f) return;
            float rate = r.Cord * Math.Max(0f, Math.Min(1f, r.Blow)) * 100f;
            if (PlumeSeam != null) { PlumeSeam(r, rate); return; }
            var wc = r.PlumeCtl as WhistleController;
            if (wc == null)   // Unity's null: a destroyed controller is looked for again
            {
                // Since 1.6.2: an engine with no whistle controller was searched at every frame of an underblown whistle; now a miss waits PlumeRetry calls
                // (a second or two of frames) before the model is searched again, so a controller that turns up late is still found
                if (r.PlumeWait > 0) { r.PlumeWait--; return; }
                Transform body = loco.BodyTransform;
                wc = body == null ? null : body.GetComponentInChildren<WhistleController>();
                r.PlumeCtl = wc;
                if (wc == null) { r.PlumeWait = PlumeRetry; return; }
            }
            SmokeEffectWrapper w = wc.EffectWrapper;
            if (w.IsValid) w.Rate = rate;
        }
    }
}
