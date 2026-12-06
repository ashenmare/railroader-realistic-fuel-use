using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Effects;
using HarmonyLib;
using Model;
using RollingStock.Steam;
using UnityEngine;

namespace RealisticFuelUse
{
    // A steam engine's electric lamps are dark while its turbo-generator does not run.
    // The rule is the one the dynamo's own steam already uses (Burn.DynamoRuns: has a dynamo, fire not Banked, not idle, HasFuel), worked once a second per engine in Steam.Tick on
    // every machine from the saved fire state and the game's own idle key, kept on the engine's record (Rec.LampsDark). No pressure figure of its own: HasFuel already holds RFU's
    // start-pressure rule, and what a real turbo-generator needs is an estimate (README), not a second rule.
    // What is dimmed (the packs' Definitions.json): the Headlight components (HeadlightController, forward and rear lamps, the tender's too) and the cab light fixtures
    // (BulbController, LightFixture). The class and marker lamps are not touched: they only change a lens colour, no bulb (ClassLightToggle, MarkerLampToggle), oil lamps of the era.
    // How: the game keeps the player's switch in the car's "headlight" key and writes each lamp's LightIntent.Level from it only when the key changes
    // (LocomotiveLightingController.KeyDidChange), and HeadlightController.Update reads that Level once, at its top. So a prefix on Update puts 0 there for the
    // duration of that one call and a finalizer puts the player's Level back (the finalizer runs on a throw too): the key and the Level are never left changed, so there is nothing to put
    // back when the dynamo runs again, when the mod stands down or is off. The lamp's own fade (FadeOffSeconds) makes the dimming gradual. BulbController reads its private
    // _targetParameter (set from its bool key by an observer) at the top of Update (BulbController.cs): the same swap. A lamp on a car that is neither a steam engine nor its tender is a
    // single field read after the first frame.
    // Visual only: nothing is written to any car, no network traffic; every machine works the answer from the same saved state.
    internal static class Lamps
    {
        private const int MaxFailures = 5;
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        internal static bool On;                 // both patches are on
        internal static MethodInfo HeadM, BulbM; // the game's Update of each
        private static int _failures;
        internal static int Dimmed, Seen;        // the gate reads them: lamp frames dimmed, lamps looked up

        // the gate's seam: the answer for a lamp's component (null in the game: the real lookup)
        internal static Func<object, bool> DarkSeam = null;
        // gate only: the two Update methods to patch in place of the game's (the real controllers' static fields are native, Unity's Shader ids, and can't be set up under plain mono)
        internal static Func<MethodInfo[]> TargetSeam = null;

        internal static bool Live => On && Switch.Live && _failures < MaxFailures && Main.Settings.enabled;

        internal sealed class Holder
        {
            internal Car Car;           // the car the lamp is on (null: not found yet)
            internal Rec Rec;           // a steam engine's record
            internal bool Tender;       // the lamp is on a tender: its engine's record answers
            internal bool None;         // a car that is neither: never dark
            internal int Wait;          // frames until a lamp with no car is looked at again
        }

        private static ConditionalWeakTable<object, Holder> _holders = new ConditionalWeakTable<object, Holder>();
        private static ConditionalWeakTable<Car, Rec> _tenders = new ConditionalWeakTable<Car, Rec>();

        internal static void Reset()
        {
            _failures = 0; Dimmed = Seen = 0;
            _holders = new ConditionalWeakTable<object, Holder>();
            _tenders = new ConditionalWeakTable<Car, Rec>();
        }

        // HeadlightController.Update() private reads its private LightIntent _intent (Mathf.Clamp01(_intent.Level)), and LightIntent.Level is a public
        // float property with a setter (LightIntent.cs); BulbController.Update() private (BulbController.cs) reads its private float _targetParameter at its top.
        internal static bool Resolve()
        {
            HeadM = BulbM = null;
            try
            {
                var h = typeof(HeadlightController);
                var b = typeof(BulbController);
                MethodInfo hm = h.GetMethod("Update", Inst, null, Type.EmptyTypes, null);
                MethodInfo bm = b.GetMethod("Update", Inst, null, Type.EmptyTypes, null);
                PropertyInfo lv = typeof(LightIntent).GetProperty("Level");
                bool ok = hm != null && hm.ReturnType == typeof(void) && bm != null && bm.ReturnType == typeof(void)
                    && h.GetField("_intent", Inst)?.FieldType == typeof(LightIntent) && lv != null && lv.PropertyType == typeof(float) && lv.GetSetMethod() != null && lv.GetGetMethod() != null
                    && b.GetField("_targetParameter", Inst)?.FieldType == typeof(float);
                if (ok) { HeadM = hm; BulbM = bm; }
                return ok;
            }
            catch (Exception) { return false; }
        }

        internal static void Patch(Harmony harmony)
        {
            On = false;
            if (!Resolve()) { Main.Log?.Warning("Realistic Steam and Fuel Use: the engines' lamps stay the game's own on this game version (their controllers aren't as expected); the rest of the mod works"); return; }
            try
            {
                MethodInfo[] seam = TargetSeam != null ? TargetSeam() : null;
                MethodInfo hm = seam != null ? seam[0] : HeadM, bm = seam != null ? seam[1] : BulbM;
                HeadM = hm; BulbM = bm;
                foreach (string n in new[] { nameof(BeforeHead), nameof(FinalHead), nameof(BeforeBulb), nameof(FinalBulb) })
                    RuntimeHelpers.PrepareMethod(typeof(Lamps).GetMethod(n, BindingFlags.Static | BindingFlags.NonPublic).MethodHandle);
                harmony.Patch(HeadM, prefix: Of(nameof(BeforeHead)), finalizer: Of(nameof(FinalHead)));
                harmony.Patch(BulbM, prefix: Of(nameof(BeforeBulb)), finalizer: Of(nameof(FinalBulb)));
                On = true;
            }
            catch (Exception e)
            {
                try { Main.Log?.Warning("Realistic Steam and Fuel Use: the engines' lamps stay the game's own (their hooks wouldn't go on; the rest of the mod works): " + PathClean.CleanText(e.Message)); } catch (Exception) { }
                On = false;   // what went on stays and does nothing (nothing is ever unpatched, src/PatchOnce.cs)
            }
        }

        private static HarmonyMethod Of(string name) => new HarmonyMethod(typeof(Lamps).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-lamps", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: the engines' lamps are the game's own for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // ---- the hooks: nothing is kept between the prefix and the finalizer but the value the game had ----

        // __state NaN: nothing was changed, so the finalizer leaves the Level alone
        private static void BeforeHead(Component __instance, LightIntent ____intent, out float __state)
        {
            if (!Switch.Live) { __state = float.NaN; return; }
            __state = float.NaN;
            if (!Live || ____intent == null) return;
            try
            {
                if (!IsDark(__instance)) return;
                float was = ____intent.Level;
                if (was == 0f) return;   // already dark: no write
                __state = was; ____intent.Level = 0f; Dimmed++;
            }
            catch (Exception e) { __state = float.NaN; Failed("the lamps' dimming", e); }
        }

        private static void FinalHead(LightIntent ____intent, float __state)
        {
            if (!Switch.Live && float.IsNaN(__state)) return;   // unloaded and nothing changed: nothing to give back (a value this mod took is always given back)
            if (!float.IsNaN(__state)) { try { ____intent.Level = __state; } catch (Exception) { } }
        }

        private static void BeforeBulb(Component __instance, ref float ____targetParameter, out float __state)
        {
            if (!Switch.Live) { __state = float.NaN; return; }
            __state = float.NaN;
            if (!Live) return;
            try
            {
                if (!IsDark(__instance)) return;
                float was = ____targetParameter;
                if (was == 0f) return;
                __state = was; ____targetParameter = 0f; Dimmed++;
            }
            catch (Exception e) { __state = float.NaN; Failed("the lamps' dimming", e); }
        }

        private static void FinalBulb(ref float ____targetParameter, float __state)
        {
            if (!Switch.Live && float.IsNaN(__state)) return;
            if (!float.IsNaN(__state)) ____targetParameter = __state;
        }

        // ---- the answer ----

        // Is the engine this lamp is on, or whose tender it is on, dark. The lookup is made once per lamp; afterwards a field read (a steam engine) or one table read (a tender).
        internal static bool IsDark(Component lamp)
        {
            if (DarkSeam != null) return DarkSeam(lamp);
            if (!_holders.TryGetValue(lamp, out Holder h)) { h = new Holder(); _holders.Add(lamp, h); Seen++; }
            if (h.None) return false;
            if (h.Car == null)
            {
                if (h.Wait > 0) { h.Wait--; return false; }
                Car car = lamp.GetComponentInParent<Car>();
                if ((object)car == null) { h.Wait = 300; return false; }
                h.Car = car;
                if (car is SteamLocomotive) { }
                else if (car.CarType != null && car.CarType.IsTender) h.Tender = true;
                else { h.None = true; return false; }
            }
            if (h.Tender)
            {
                return _tenders.TryGetValue(h.Car, out Rec t) && ReferenceEquals(t.LampTender, h.Car) && t.LampsDark;
            }
            if (h.Rec == null) { h.Rec = Steam.Find((SteamLocomotive)h.Car); if (h.Rec == null) return false; }
            return h.Rec.LampsDark;
        }

        // Steam.Tick, once a second per engine on every machine: the answer and the tender it covers.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Set(Rec r, Car tender, bool dark)
        {
            if (DebugLog.On && dark != r.LampsDark) Dbg.Lamps(r, tender, dark);   // one line when an engine's lamps go dark or light again
            r.LampsDark = dark;
            if (!ReferenceEquals(r.LampTender, tender))
            {
                Car old = r.LampTender as Car;
                if ((object)old != null) _tenders.Remove(old);
                r.LampTender = tender;
                if ((object)tender != null) { _tenders.Remove(tender); _tenders.Add(tender, r); }
            }
        }

        internal static void Clear(Rec r) { r.LampsDark = false; }
    }
}
