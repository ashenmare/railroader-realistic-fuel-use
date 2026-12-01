using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Model;
using RollingStock.Steam;
using UnityEngine;

namespace RealisticFuelUse
{
    // The firebox glow (0.5.4), on the game. The game's FireboxEffectController gives the firebox its glow (a material colour, a flicker speed in the shader's _Speed and a light) and
    // only knows two states: the engine has fuel (the full look, kept in its private _color, _speed and _lightIntensity) or it has none (black, a tenth of the flicker, no light;
    // HasFuelDidChange). This follows the fire: once a second per steam engine, on every machine (a look, so no host rule), from the fire state the engine's record already holds
    // (SteamSmokeHooks.Feed: the mode, the burn and the firings, the same on every machine), the factors of FireGlowModel scale those three values on each controller of the engine's model.
    // Nothing of the fire, the fuel or the pull is touched. The game's own look is the base: an engine with no fuel is left to the game, and a glow the mod changed is put back (the
    // game's full look, or its no-fuel look) when the setting is switched off, the world is left or the mod is unloaded. A throw counts toward the steam failure latch
    // (CrewHooks.SteamSmokeFailed) and never touches the rest of the mod.
    // RollingStock.Steam.FireboxEffectController (public MonoBehaviour; private fields meshRenderer MeshRenderer, light Light, _material Material (made in Awake from the
    // renderer), _color Color, _speed Vector4, _lightIntensity float, all set in Awake; FireboxEffectController.cs). Its OnHasFuelDidChange handler is the only writer, on a change of
    // BaseLocomotive.HasFuel: colour _color or black, _Speed _speed or _speed x 0.1, light _lightIntensity or 0. Those fields are read once per controller (they are the game's own
    // full values) and the material and light are written; resolved by name when the mod loads, so a game that changed them leaves the glow the game's own with one log line.
    internal static class FireGlow
    {
        internal static int Writes, Restores;   // the writes made and the restorations (the gate reads them)

        // gate only (tools/gamecheck): the engine's controllers (null: none), and where a look is written (null in the game)
        internal static Func<SteamLocomotive, object> FindSeam = null;
        internal static Action<object, float, float, float> WriteSeam = null;

        internal static void Reset() { Writes = Restores = 0; }

        // the glow is wanted: the setting, the mod live and the steam latch not stood down (every machine)
        internal static bool On => Switch.Live && Main.Settings.fireGlow && Main.Settings.enabled && CrewHooks.SteamLatchOk;

        // Once a second per steam engine, from Steam.Tick: `fired` firings counted this second, the fire's mode (0 Hot). Never throws into the caller.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Step(SteamLocomotive loco, Rec r, bool fire, int mode, int fired)
        {
            try
            {
                if (!On || !fire) { if (r.GlowOn) Release(loco, r); return; }
                double now = SteamSmokeHooks.Real();
                if (fired > 0 && mode == SteamSmokeModel.Hot) r.GlowFlareT = now;
                bool fuel = loco.HasFuel;
                if (!fuel) { r.GlowC = float.NaN; return; }   // the game's own black stands; the next tick with fuel writes again (the game put its look back)
                float flare = mode == SteamSmokeModel.Hot ? FireGlowModel.Flare(now - r.GlowFlareT) : 0f;
                FireGlowModel.Look(mode, r.SmokeBurn, flare, out float c, out float l, out float s);
                int cs = FireGlowModel.Case(mode, r.SmokeBurn, flare);
                if (c == r.GlowC && l == r.GlowL && s == r.GlowS) return;   // nothing changed since the last write
                if (!r.GlowOn && c == 1f && l == 1f && s == 1f) { r.GlowC = c; r.GlowL = l; r.GlowS = s; r.GlowCase = cs; return; }   // the game's own look is what is showing: no write
                object set = Found(loco, r);
                if (set == null) return;   // no glow on this model (or not woken yet)
                Write(set, c, l, s);
                r.GlowC = c; r.GlowL = l; r.GlowS = s; r.GlowOn = true; Writes++;
                if (cs != r.GlowCase) { r.GlowCase = cs; if (DebugLog.On) Dbg.FireGlow(loco, FireGlowModel.CaseNames[cs], c, l, s, r.SmokeBurn); }
            }
            catch (Exception e) { CrewHooks.SteamSmokeFailed("the firebox glow", e); }
        }

        // The engine isn't handled any more (the setting or the mod is off, the world was left, the stand-down): the game's own look goes back.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Release(SteamLocomotive loco, Rec r)
        {
            try
            {
                if (!r.GlowOn) return;
                r.GlowOn = false; r.GlowC = float.NaN; r.GlowCase = -1;
                object set = r.GlowSet;
                if (set == null) return;
                bool fuel = (object)loco != null && loco.HasFuel;
                if (fuel) Write(set, 1f, 1f, 1f); else Write(set, 0f, 0f, FireGlowModel.OutSpeed);
                Restores++;
                if (DebugLog.On && (object)loco != null) Dbg.FireGlow(loco, "restored", fuel ? 1f : 0f, fuel ? 1f : 0f, fuel ? 1f : FireGlowModel.OutSpeed, 0f);
            }
            catch (Exception e) { CrewHooks.SteamSmokeFailed("the firebox glow's release", e); }
        }

        // The engine's controllers, found on its model (null: none, or one not woken yet). The model is looked at again when it reloads (its body changed); an engine whose model has none is
        // not searched again until then, and one with a controller not yet awake is searched on the next tick.
        private static object Found(SteamLocomotive loco, Rec r)
        {
            if (FindSeam != null)
            {
                if (!r.GlowLooked) { r.GlowLooked = true; r.GlowSet = FindSeam(loco); }
                return r.GlowSet;
            }
            UnityEngine.Object body = Body(loco);
            if (!IsAlive(body)) { r.GlowBody = null; r.GlowSet = null; r.GlowLooked = false; return null; }
            if (!ReferenceEquals(body, r.GlowBody)) { r.GlowBody = body; r.GlowSet = null; r.GlowLooked = false; }
            if (!r.GlowLooked)
            {
                r.GlowSet = Search(loco, out bool complete);
                r.GlowLooked = complete;   // a controller not awake yet: looked for again next tick
            }
            return r.GlowSet;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object Body(SteamLocomotive loco) => loco.BodyTransform;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsAlive(UnityEngine.Object o) => o != null;

        // ---- the game's members, by name (resolved once; a missing one leaves the glow the game's own) ----

        private static FieldInfo _fMat, _fLight, _fColor, _fSpeed, _fIntensity;
        private static bool _resolved, _ok;

        // At mod load (Hooks): every member the glow reads, or none and one log line.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Resolve()
        {
            const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            _resolved = true;
            Type t = typeof(FireboxEffectController);
            _fMat = t.GetField("_material", Inst); _fLight = t.GetField("light", Inst); _fColor = t.GetField("_color", Inst); _fSpeed = t.GetField("_speed", Inst); _fIntensity = t.GetField("_lightIntensity", Inst);
            _ok = _fMat != null && _fMat.FieldType == typeof(Material) && _fLight != null && _fLight.FieldType == typeof(Light) && _fColor != null && _fColor.FieldType == typeof(Color)
               && _fSpeed != null && _fSpeed.FieldType == typeof(Vector4) && _fIntensity != null && _fIntensity.FieldType == typeof(float);
            return _ok;
        }

        private sealed class Entry { internal Material Mat; internal Light Lamp; internal Color BaseColor; internal Vector4 BaseSpeed; internal float BaseLight; }
        private sealed class Set { internal Entry[] E; }

        private static object Search(SteamLocomotive loco, out bool complete)
        {
            if (!_resolved) Resolve();
            complete = true;
            if (!_ok) return null;
            FireboxEffectController[] cs = loco.GetComponentsInChildren<FireboxEffectController>(true);
            if (cs == null || cs.Length == 0) return null;
            var list = new Entry[cs.Length]; int n = 0;
            for (int i = 0; i < cs.Length; i++)
            {
                Material m = _fMat.GetValue(cs[i]) as Material;
                if (m == null) { complete = false; continue; }   // Awake hasn't run on it yet
                list[n++] = new Entry { Mat = m, Lamp = _fLight.GetValue(cs[i]) as Light, BaseColor = (Color)_fColor.GetValue(cs[i]), BaseSpeed = (Vector4)_fSpeed.GetValue(cs[i]), BaseLight = (float)_fIntensity.GetValue(cs[i]) };
            }
            if (n == 0) return null;
            if (n != list.Length) Array.Resize(ref list, n);
            return new Set { E = list };
        }

        private static int _speedId;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Write(object set, float color, float light, float speed)
        {
            if (WriteSeam != null) { WriteSeam(set, color, light, speed); return; }
            Set s = (Set)set;
            if (_speedId == 0) _speedId = Shader.PropertyToID("_Speed");
            for (int i = 0; i < s.E.Length; i++)
            {
                Entry ent = s.E[i];
                if (ent.Mat != null)
                {
                    ent.Mat.color = color <= 0f ? Color.black : new Color(ent.BaseColor.r * color, ent.BaseColor.g * color, ent.BaseColor.b * color, ent.BaseColor.a);   // the game's own black when dark
                    ent.Mat.SetVector(_speedId, ent.BaseSpeed * speed);
                }
                if (ent.Lamp != null) ent.Lamp.intensity = ent.BaseLight * light;
            }
        }
    }
}
