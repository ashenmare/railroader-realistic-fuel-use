using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Audio;
using Model;
using UnityEngine;

namespace RealisticFuelUse
{
    // Diesel start-up and shutdown sounds (0.5.3), on the game. The sounds are the player's own optional audio pack (Sounds.cs finds it and says which
    // engine gets which); this plays the one a change asks for, from the locomotive, on the game's own audio: the same pooled source kind, mixer
    // group, distance band, priority, distances and rolloff curve its prime mover sound uses (PrimeMoverAudioPlayer.StartPlaying), so the game's
    // volume settings apply and a far engine costs nothing. Every machine plays its own: Diesel.Tick sees the saved off flag change on each of them.
    // The sound is decoration: nothing of the engine's timing, fuel or pull is touched. A throw gives silence; five and it is off for the session.
    // the pick is the whole engine sound. Sync (every second, from Diesel.Tick, on every machine from the saved pick) puts a PrimeMoverAudioProfile made from the set on
    // the locomotive's PrimeMoverAudioPlayer in place of the one it has, and puts that one back for None, a changed pick, the setting off and the mod off.
    // Audio.VirtualAudioSourcePool.Checkout(string, AudioClip, bool loop, AudioController.Group, int priority, Transform parent, AudioDistance, Vector3 = default,
    // bool = true) (public static), Return(IAudioSource) and ReturnAfterFinished(IAudioSource); the game's own one-shots;
    // IAudioSource volume, rolloffMode, minDistance, maxDistance, rolloffCurve, Play, Stop (IAudioSource.cs); AudioController.Group.Locomotive (the prime mover's group),
    // AudioDistance.Distant with priority 10, rolloff Custom, 50 to 500 and profile.rolloffCurve, parented to its own transform;
    // PrimeMoverAudioPlayer.profile (public PrimeMoverAudioProfile with the rolloffCurve and volume fields, PrimeMoverAudioProfile.cs), found as DieselLocomotive finds its audio
    // player (BodyTransform.GetComponentInChildren); BaseLocomotive.BodyTransform, DefinitionInfo.Identifier. A returned source returned
    // again is harmless (VirtualAudioSourcePool.ActualReturn, VirtualAudioSource.ReturnAudioSource). AudioClip.Create(string, int, int, int, bool) and the float[] SetData(float[], int)
    // returning bool (UnityEngine.AudioModule), which BindsAudio resolves and the gate calls.
    // Audio.PrimeMoverAudioPlayer (MonoBehaviour; public PrimeMoverAudioProfile profile) reads profile at each use (notchLoops, transitionsUp and
    // transitionsDown, volume) but the loop playing was set up with the old one (PlayNext) and the rolloff curve once (StartPlaying), so
    // a swap is followed by OnDisable (which runs StopPlaying) and OnEnable (which runs UpdatePlayStop and starts only with fuel), the game's own pair; PlayNext reads the
    // clip's length unchecked, so a notch slot is never null; PrimeMoverAudioProfile (ScriptableObject): AudioClip[9] notchLoops, AudioClip[8] transitionsUp and transitionsDown,
    // AnimationCurve rolloffCurve, float volume; ScriptableObject.CreateInstance, AnimationCurve(Keyframe[]) with keys and the wrap modes, Behaviour.enabled and isActiveAndEnabled.
    internal static class SoundPlay
    {
        private const int MaxFailures = 5;
        private static int _failures;
        private static readonly Dictionary<string, double> Seconds = new Dictionary<string, double>(StringComparer.Ordinal);   // a decoded file's length in seconds (samples over the rate: AudioClip.length)
        private static readonly List<Rec> Held = new List<Rec>();   // the records whose player is held for a start-up sound: what RestoreAll releases
        private static readonly Dictionary<string, object> Clips = new Dictionary<string, object>(StringComparer.Ordinal);   // by file; a clip, or null for a file that failed (not tried again)
        private static object _setData;   // a Func<AudioClip, float[], int, bool>
        private static object _fallbackCurve;   // an AnimationCurve (an object here: this type is reached from the world-load reset)

        // gate only (tools/gamecheck): the request after the choice of pack and before anything native; the clip made; the source started; the source cut off
        internal static Action<string, int, int, string, float> RequestSeam = null;   // (locomotive id, SoundEdge.Start or Shutdown, PackKind as a number, pack folder, volume)
        internal static Func<string, float[], int, object> MakeClipSeam = null;            // (name, mono samples, rate) -> a stand-in clip
        internal static Func<object, DieselLocomotive, float, object> StartSeam = null;    // (clip, locomotive, volume) -> a stand-in source
        internal static Action<object> StopSeam = null;
        internal static int Decodes;   // files decoded this session (the gate: once per file)
        // the engine sound, gate only: the locomotive's audio player; a new profile; a copy of an AnimationCurve; the player's enabled turned off and on
        internal static Func<DieselLocomotive, PrimeMoverAudioPlayer> PlayerSeam = null;
        internal static Func<PrimeMoverAudioProfile> NewProfileSeam = null;
        internal static Func<AnimationCurve, AnimationCurve> CurveSeam = null;
        internal static Action<PrimeMoverAudioPlayer> RestartSeam = null;
        // the start-up hold (gate only): the player's enabled turned off (returns whether it was on) and on
        internal static Func<PrimeMoverAudioPlayer, bool> HoldSeam = null;
        internal static Action<PrimeMoverAudioPlayer> ReleaseSeam = null;
        internal static int Holds, Releases;   // the gate reads them

        internal static bool On => Switch.Live && _failures < MaxFailures && Main.Settings.engineSounds;

        // The Tick found a start (SoundEdge.Start) or a shutdown (SoundEdge.Shutdown) on this engine. audible: it has fuel and is on the map. Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Changed(DieselLocomotive loco, Rec r, int dir, bool audible)
        {
            try
            {
                if (!Switch.Live) return;
                Cut(r);   // a shutdown ends a start still playing, and a start a shutdown
                ReleaseHold(r, loco, "cut");   // and the held loop is let go with it
                if (!On || !audible) return;
                string id = loco.DefinitionInfo.Identifier;
                PackKind kind = SoundMap.KindFor(id);
                string pick = State.ReadSound(loco.KeyValueObject);
                SoundPack pack = SoundPacks.Pick(kind, pick);
                float vol = pack == null ? 0f : SoundVolume.Of(pack.Volume, Main.Settings.engineSoundVolume);
                if (DebugLog.On) Dbg.EngineSound(loco.id, id, dir, kind.ToString(), pick, pack == null ? null : pack.Folder, vol);
                if (pack == null || !(vol > 0f)) return;
                if (RequestSeam != null) { RequestSeam(loco.id, dir, (int)kind, pack.Folder, vol); return; }
                object clip = ClipFor(dir == SoundEdge.Start ? pack.StartPath : pack.StopPath, dir == SoundEdge.Start ? "start-up" : "shutdown");
                if (clip == null) return;
                r.SoundHandle = StartSeam != null ? StartSeam(clip, loco, vol) : Begin((AudioClip)clip, loco, vol);
                if (dir == SoundEdge.Start && r.SoundHandle != null) HoldLoop(loco, r, pack.StartPath, id);   // the idle loop waits for the start-up sound
            }
            catch (Exception e) { Failed(PathClean.CleanText(e.ToString(), 2000)); }
        }

        // the player's OnEnable and OnDisable, the exhaust it drives, the clip's length.
        // The start-up sound is playing: the engine's prime mover player (the idle and notch loops) is turned off for its length, so the loop does not run under it, and turned on again
        // at Release (the game's own OnEnable starts it again if the engine has fuel). The clip's length is its samples over its rate, read when the file was decoded.
        // Holds nothing when the engine has no player or the clip no length. Called with the start-up sound already started. Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HoldLoop(DieselLocomotive loco, Rec r, string startPath, string id)
        {
            try
            {
                ReleaseHold(r, null, null);
                if (startPath == null || !Seconds.TryGetValue(startPath, out double secs) || !(secs > 0.0)) return;
                PrimeMoverAudioPlayer pl = FindPlayer(loco);
                if (pl == null || !Disable(pl)) return;
                r.HoldPlayer = pl; r.HoldUntil = SteamSmokeHooks.Real() + secs;
                Exhaust(r);
                if (!Held.Contains(r)) Held.Add(r);
                Holds++;
                if (DebugLog.On) Dbg.EngineSoundHold(loco.id, id, "hold", secs);
            }
            catch (Exception e) { Failed(PathClean.CleanText(e.ToString(), 2000)); }
        }

        // The loop is let go: the player turned on again, if it is still there. A record that holds nothing does nothing. why: for the debug line (null: none).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ReleaseHold(Rec r, DieselLocomotive loco, string why)
        {
            object po = r.HoldPlayer;
            if (po == null) return;
            r.HoldPlayer = null;
            Held.Remove(r);
            Releases++;
            try
            {
                if (IsAlive(po)) Enable((PrimeMoverAudioPlayer)po);
                if (DebugLog.On && loco != null && why != null) Dbg.EngineSoundHold(loco.id, loco.DefinitionInfo.Identifier, "release", Math.Max(0.0, r.HoldUntil - SteamSmokeHooks.Real()), why);
            }
            catch (Exception e) { Failed(PathClean.CleanText(e.ToString(), 2000)); }
        }

        // While the player is held its coroutine does not run, and that coroutine is what tells the engine's exhaust the notch (PrimeMoverAudioPlayer.SetExhaust, C71): so the exhaust is told here,
        // once a second and at the hold, the way the coroutine would (the notch over 8, 0 to 1).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Exhaust(Rec r)
        {
            object po = r.HoldPlayer;
            if (po == null || !IsAlive(po)) return;
            var pl = (PrimeMoverAudioPlayer)po;
            Action<float> tell = pl.NormalizedExhaustOutputEvent;
            if (tell != null) tell(Math.Max(0f, Math.Min(1f, pl.Notch / 8f)));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Disable(PrimeMoverAudioPlayer pl)
        {
            if (HoldSeam != null) return HoldSeam(pl);
            if (!pl.isActiveAndEnabled) return false;   // not running (no fuel or the model is off): nothing to hold, and nothing of the game's own to turn on later
            pl.enabled = false;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Enable(PrimeMoverAudioPlayer pl)
        {
            if (ReleaseSeam != null) { ReleaseSeam(pl); return; }
            pl.enabled = true;
        }

        internal static void Failed(string text)
        {
            try
            {
                Main.WarnOnce("fail-sound", "Realistic Steam and Fuel Use: an engine start or stop sound failed (logged once): " + text);
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: engine start and stop sounds are off for this session after repeated errors");
            }
            catch (Exception) { }
        }

        // The file's clip, decoded and made once. A file that can't be read or decoded is logged once and stays null.
        private static object ClipFor(string path, string what)
        {
            if (path == null) return null;
            if (Clips.TryGetValue(path, out object have)) return have;
            object clip = null;
            if (SoundWav.Load(path, out float[] mono, out int rate, out string why))
            {
                Decodes++;
                try { clip = MakeClipSeam != null ? MakeClipSeam("RFU " + what, mono, rate) : Make("RFU " + what, mono, rate); }
                catch (Exception e) { clip = null; Main.Log?.Warning("Realistic Steam and Fuel Use: the engine " + what + " sound couldn't be made into a clip (" + PathClean.CleanText(e.Message) + "); it isn't used"); }
            }
            else Main.Log?.Warning("Realistic Steam and Fuel Use: the engine " + what + " sound \"" + PathClean.CleanText(System.IO.Path.GetFileName(path)) + "\" isn't used: " + why);
            Clips[path] = clip;
            if (clip != null && rate > 0) Seconds[path] = mono.Length / (double)rate;
            return clip;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object Make(string name, float[] mono, int rate)
        {
            AudioClip c = AudioClip.Create(name, mono.Length, 1, rate, false);
            BindsAudio();
            ((Func<AudioClip, float[], int, bool>)_setData)(c, mono, 0);
            return c;
        }

        // The game's AudioModule has a ReadOnlySpan overload of SetData too, a type the net472 references this mod builds against don't have, so the float[] one is bound by
        // reflection, once: true when it, and AudioClip.Create, are there with the shapes used above. The gate calls it (the clip itself is native).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool BindsAudio()
        {
            if (_setData != null) return true;
            System.Reflection.MethodInfo set = typeof(AudioClip).GetMethod("SetData", new[] { typeof(float[]), typeof(int) });
            System.Reflection.MethodInfo create = typeof(AudioClip).GetMethod("Create", new[] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(bool) });
            if (set == null || create == null || set.ReturnType != typeof(bool) || create.ReturnType != typeof(AudioClip)) return false;
            _setData = Delegate.CreateDelegate(typeof(Func<AudioClip, float[], int, bool>), set);
            return true;
        }

        // the game's model is unloaded when a car is out of view: Car.UnloadModels sets BodyTransform and its AudioReparenter.BodyTransform to null, and
        // HandleModelsLoaded sets both again; there is no public flag, ReloadModel itself asks BodyTransform != null (_modelLoadPending is private and the body is
        // null until the load ends). VirtualAudioSourcePool.ResolveParent hands any parent under the car's AudioReparenter to Reparent, which reads BodyTransform.InverseTransformPoint
        // and throws on null. So an engine with no body has no sound made for it: nobody can see or hear it, and it is not a failure (MaxFailures counts real ones).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ModelOut(DieselLocomotive loco) => loco.BodyTransform == null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object Begin(AudioClip clip, DieselLocomotive loco, float volume)
        {
            if (ModelOut(loco)) return null;   // 1.5.1: no model, no sound, and no failure (see ModelOut)
            Transform body = loco.BodyTransform;
            PrimeMoverAudioPlayer pl = body.GetComponentInChildren<PrimeMoverAudioPlayer>();
            Transform parent = pl != null ? pl.transform : body;
            AnimationCurve curve = pl != null && pl.profile != null && pl.profile.rolloffCurve != null ? pl.profile.rolloffCurve : (AnimationCurve)(_fallbackCurve ?? (_fallbackCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f)));
            IAudioSource s = VirtualAudioSourcePool.Checkout("RFU engine start stop", clip, false, AudioController.Group.Locomotive, 10, parent, AudioDistance.Distant);
            if (s == null) return null;
            s.volume = volume;
            s.rolloffMode = AudioRolloffMode.Custom;
            s.minDistance = 50f;
            s.maxDistance = 500f;
            s.rolloffCurve = curve;
            s.Play();
            VirtualAudioSourcePool.ReturnAfterFinished(s);   // a far source is returned at once, a near one when it has played
            return s;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Cut(Rec r)
        {
            object h = r.SoundHandle;
            if (h == null) return;
            r.SoundHandle = null;
            if (StopSeam != null) { StopSeam(h); return; }
            End((IAudioSource)h);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void End(IAudioSource s)
        {
            s.Stop();
            VirtualAudioSourcePool.Return(s);
        }

        // ---- the engine's whole sound ----

        // a set's profile for one engine model's own profile (the key is both: the slots a pack has no file for, and the rolloff curve, come from the engine's own); Prof null: can't be built
        private sealed class Built { internal SoundPack Pack; internal PrimeMoverAudioProfile Orig, Prof; }
        private static readonly List<Built> Profiles = new List<Built>();
        private static readonly List<Rec> Tracked = new List<Rec>();   // the records that hold a player (swapped or not): what RestoreAll visits

        // Once a second per diesel, on every machine, from the saved pick (Diesel.Tick): the engine's PrimeMoverAudioPlayer plays the pick's set (its profile, built once) or its
        // own profile. Idempotent: a call that finds the right profile and volume already there does nothing. cfgOn: the mod's rates are on in this world. Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Sync(DieselLocomotive loco, Rec r, bool cfgOn)
        {
            try
            {
                if (r.HoldPlayer != null)   // a start-up sound holds the loop: let it go when the sound is over, or the sound or the mod is off
                {
                    if (!(cfgOn && On)) ReleaseHold(r, loco, "off");
                    else if (SteamSmokeHooks.Real() >= r.HoldUntil) ReleaseHold(r, loco, "done");
                    else Exhaust(r);
                }
                if (!(cfgOn && On)) { if (r.SwapPlayer != null) Unswap(r, loco); return; }
                string id = loco.DefinitionInfo.Identifier;
                string pick = State.ReadSound(loco.KeyValueObject);
                SoundPack pack = SoundPacks.Pick(SoundMap.KindFor(id), pick);
                if (pack == null) ReleaseHold(r, loco, "no-pack");   // None picked (or the pack gone) during the start-up: no hold
                if (pack == null || pack.Slots == null) { if (r.SwapPlayer != null) Unswap(r, loco); return; }
                PrimeMoverAudioPlayer pl;
                object po = r.SwapPlayer;
                if (po != null && IsAlive(po)) pl = (PrimeMoverAudioPlayer)po;
                else
                {
                    if (po != null) Drop(r);   // its player is gone (the model unloaded): nothing to put back on it
                    pl = FindPlayer(loco);
                    if (pl == null) return;
                    r.SwapPlayer = pl; r.SwapProf = null; r.SwapVol = float.NaN;
                    if (!Tracked.Contains(r)) Tracked.Add(r);
                }
                if (ReferenceEquals(r.SwapSkip, pl)) return;
                if (r.SwapProf == null) r.SwapOrig = pl.profile;   // not ours yet: whatever is there is the engine's own
                else if (!ReferenceEquals(pl.profile, r.SwapProf)) { r.SwapSkip = pl; Drop(r); return; }   // something else took the player's profile: left alone, never fought over
                var orig = r.SwapOrig as PrimeMoverAudioProfile;
                if ((object)orig == null) return;
                PrimeMoverAudioProfile prof = ProfileFor(pack, orig);
                if ((object)prof == null) { if (r.SwapProf != null) Unswap(r, loco); return; }   // (reference compares: a profile is made by the game's CreateInstance and is never asked about its native side)
                float vol = SoundVolume.Of(pack.Volume, Main.Settings.engineSoundVolume);
                bool newSet = !ReferenceEquals(r.SwapProf, prof);
                if (!newSet && r.SwapVol == vol) return;
                prof.volume = vol;
                pl.profile = prof; r.SwapProf = prof; r.SwapVol = vol;
                // a held player is not restarted (that would play the loop): it starts, with this profile, when it is let go
                if (r.HoldPlayer == null) Restart(pl);   // (apply)
                if (DebugLog.On && newSet) Dbg.EngineSet(loco.id, id, true, pick, pack.Folder, pack.Slots.Missing);
            }
            catch (Exception e) { Failed(PathClean.CleanText(e.ToString(), 2000)); }   // (Sync's: counted, five stand the feature down)
        }

        // the engine's own profile back (only if the mod's is still the one there), the record forgets the player
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Unswap(Rec r, DieselLocomotive loco)
        {
            try
            {
                object po = r.SwapPlayer;
                if (r.SwapProf != null && po != null && IsAlive(po))
                {
                    var pl = (PrimeMoverAudioPlayer)po;
                    if (ReferenceEquals(pl.profile, r.SwapProf))
                    {
                        pl.profile = r.SwapOrig as PrimeMoverAudioProfile;
                        Restart(pl);   // (restore)
                        if (DebugLog.On && loco != null) Dbg.EngineSet(loco.id, loco.DefinitionInfo.Identifier, false, State.ReadSound(loco.KeyValueObject), null, 0);
                    }
                }
            }
            finally { Drop(r); }
        }

        private static void Drop(Rec r)
        {
            r.SwapPlayer = r.SwapOrig = r.SwapProf = null; r.SwapVol = float.NaN;
            Tracked.Remove(r);
        }

        // Every engine's own sound back: the mod off, a world left, the setting or the feature stood down. Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RestoreAll()
        {
            foreach (Rec h in Held.ToArray()) { try { ReleaseHold(h, null, null); } catch (Exception) { } }
            Rec[] all = Tracked.ToArray();
            foreach (Rec r in all) { try { Unswap(r, null); } catch (Exception) { } r.SwapSkip = null; }
            Tracked.Clear();
        }

        // Unity's own "is it still there" (a destroyed player reads null)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsAlive(object o) => (UnityEngine.Object)o != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PrimeMoverAudioPlayer FindPlayer(DieselLocomotive loco)
        {
            if (PlayerSeam != null) return PlayerSeam(loco);
            Transform body = loco.BodyTransform;
            return body != null ? body.GetComponentInChildren<PrimeMoverAudioPlayer>() : null;
        }

        // The game's own off and on of the player: OnDisable stops its two loop sources (StopPlaying), OnEnable starts them again with what is in profile, only if the engine has fuel (UpdatePlayStop).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Restart(PrimeMoverAudioPlayer pl)
        {
            if (RestartSeam != null) { RestartSeam(pl); return; }
            if (pl.isActiveAndEnabled) { pl.enabled = false; pl.enabled = true; }
        }

        private static PrimeMoverAudioProfile ProfileFor(SoundPack pack, PrimeMoverAudioProfile orig)
        {
            List<Built> l = Profiles;
            for (int i = 0; i < l.Count; i++) if (ReferenceEquals(l[i].Pack, pack) && ReferenceEquals(l[i].Orig, orig)) return l[i].Prof;
            PrimeMoverAudioProfile made = Build(pack, orig);   // a throw reaches Sync: not cached, tried again next second, five failures stand the feature down
            l.Add(new Built { Pack = pack, Orig = orig, Prof = made });
            return made;
        }

        // The set's profile: 9 notch loops, 8 transitions up and 8 down, whatever the config held; a slot with no usable file is the engine's own clip. A notch slot with neither
        // is no profile (the game's coroutine reads a notch loop's length unchecked). Decoded on the first use of the set, once per file.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static PrimeMoverAudioProfile Build(SoundPack pack, PrimeMoverAudioProfile orig)
        {
            SoundSlots sl = pack.Slots;
            var notch = new AudioClip[SoundSlots.Notches]; var up = new AudioClip[SoundSlots.Transitions]; var down = new AudioClip[SoundSlots.Transitions];
            int own = 0;
            for (int i = 0; i < notch.Length; i++)
            {
                notch[i] = ClipFor(sl.Notch[i], "notch " + i) as AudioClip;
                if (notch[i] == null) { own++; notch[i] = At(orig.notchLoops, i); }
                if (notch[i] == null) { Main.Log?.Warning("Realistic Steam and Fuel Use: the engine sound set \"" + PathClean.CleanText(pack.Folder) + "\" isn't used on this engine: no sound for notch " + i); return null; }
            }
            for (int i = 0; i < up.Length; i++)
            {
                up[i] = ClipFor(sl.Up[i], "up " + i) as AudioClip; if (up[i] == null) { own++; up[i] = At(orig.transitionsUp, i); }
                down[i] = ClipFor(sl.Down[i], "down " + i) as AudioClip; if (down[i] == null) { own++; down[i] = At(orig.transitionsDown, i); }
            }
            if (own > 0) Main.Log?.Info("Realistic Steam and Fuel Use: the engine sound set \"" + PathClean.CleanText(pack.Folder) + "\": " + own + " of " + SoundSlots.Total + " sounds are the game's own (no usable file)");
            PrimeMoverAudioProfile p = NewProfileSeam != null ? NewProfileSeam() : ScriptableObject.CreateInstance<PrimeMoverAudioProfile>();
            p.notchLoops = notch; p.transitionsUp = up; p.transitionsDown = down;
            if (orig.rolloffCurve != null) p.rolloffCurve = CurveSeam != null ? CurveSeam(orig.rolloffCurve) : CopyCurve(orig.rolloffCurve);
            p.volume = SoundVolume.Of(pack.Volume, Main.Settings.engineSoundVolume);
            return p;
        }

        private static AudioClip At(AudioClip[] a, int i) => a != null && i < a.Length ? a[i] : null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static AnimationCurve CopyCurve(AnimationCurve c)
        {
            var n = new AnimationCurve(c.keys);
            n.preWrapMode = c.preWrapMode; n.postWrapMode = c.postWrapMode;
            return n;
        }

        // A world load: the packs again (a pack added since the last world counts), no failures, the clips made last world gone.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResetWorld()
        {
            _failures = 0;
            RestoreAll();   // the engines' own profiles back before the set profiles and clips go
            DestroyProfiles();
            DestroyClips();
            Clips.Clear();
            Seconds.Clear();
            SoundPacks.Load(m => Main.Log?.Info("Realistic Steam and Fuel Use: " + PathClean.CleanText(m)));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyProfiles()
        {
            foreach (Built b in Profiles)
                if ((object)b.Prof != null) { try { UnityEngine.Object.Destroy(b.Prof); } catch (Exception) { } }
            Profiles.Clear();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyClips()
        {
            foreach (object o in Clips.Values)
                if (o is AudioClip c) { try { UnityEngine.Object.Destroy(c); } catch (Exception) { } }
        }
    }
}
