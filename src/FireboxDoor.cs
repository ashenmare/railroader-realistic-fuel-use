using System;
using System.Runtime.CompilerServices;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Definition.Components;
using RollingStock;

namespace RealisticFuelUse
{
    // The firebox door (0.5.3), on the game. An engine whose model has a firebox door gets it swung open while the fireman fires and shut again after. The host does it, on
    // the engine's own key-value property for the door, which the game replicates and the door's animator observes on every machine, so every player sees it and no client
    // writes. It is decoration: nothing of the fire, the fuel or the pull is touched. Support is read from the game, never from a name: (1) the engine's definition has a
    // ToggleAnimation component keyed "firebox", "firebox.door" or "fireboxdoor" (20 of the 23 stock steam engines, with a cab click; found from the definition, so it needs no model loaded), or (2) its loaded model
    // has a FireboxDoorAnimator (the game's own door animator; its key field names the property). No door: nothing is written, ever.
    // The door is the player's too: a door already open when a firing would open it is left alone (and never shut by us), a door we opened is shut only if it is still open
    // then, and a banked or out fire never opens it. A throw counts toward the steam failure latch (CrewHooks.SteamSmokeFailed) and never touches the rest of the mod.
    // Model.Definition.Components.ToggleAnimationComponent (public, Key string, ToggleAnimationComponent.cs) is what the engine's definition says a click-to-open door
    // is (a KeyValuePickableToggle on the collider and a KeyValueBoolAnimator on the animator, both on that Key; the true value plays
    // the clip forward, the pick's own message for true is "Click to Close"), read with ObjectDefinition.ComponentsOfType<T>(); the stock keys are in DefinitionKeys below
    // (rr/ls-262-g16 Definitions.json). RollingStock.FireboxDoorAnimator (MonoBehaviour; public string key, default "fireboxDoor"; OnEnable observes the car's KeyValueObject
    // for it, true to half the clip, false to the end then back to the start) is looked for on the car's model (Car.BodyTransform, public, set when a model loads, and
    // reloaded with it); nothing in the game's C# writes the key. A key not starting "_" is any player's to write and the host's own write replicates;
    // KeyValueObject's indexer and Value.Bool, Value.Type, BoolValue (Value.cs); an equal write sends nothing.
    internal static class FireboxDoor
    {
        // How long the door stays open after the last firing (a firing sooner than this keeps it open). A design value for a look: the fireman's shovelling takes about this, and
        // the door's own animation (the G-16's clip at 0.25 speed) is slower, so it reads as a swing. The door is shut on the engine's own once-a-second step, so the real time
        // open is this to a second more.
        internal const double DoorOpenSeconds = 6.0;
        // The keys the stock engines' firebox-door ToggleAnimation components carry (read from all 23 stock steam definitions: "firebox" on 15, "firebox.door" on 4 (F-71, C-25, T-17, C-40),
        // "fireboxdoor" on the G-16; the K-28T, K-35 and P-18 have none). Matched whole and without regard to case, so "door.f" (a fireman's side door) and the like are never taken. The key written is the component's own.
        internal static readonly string[] DefinitionKeys = { "firebox", "firebox.door", "fireboxdoor" };
        internal static bool IsDoorKey(string key)
        {
            if (key == null) return false;
            for (int i = 0; i < DefinitionKeys.Length; i++) if (string.Equals(key, DefinitionKeys[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        internal const string ModelKey = "fireboxDoor";        // FireboxDoorAnimator's own default key, used when its field is empty

        internal static int Opens, Shuts;   // the doors opened and shut this session (the gate reads them)

        // gate only (tools/gamecheck): the model's body (null: none loaded), and what the search of that model finds (the animator, or null)
        internal static Func<SteamLocomotive, UnityEngine.Object> BodySeam = null;
        internal static Func<SteamLocomotive, object> SearchSeam = null;   // an object: this class names FireboxDoorAnimator only in the NoInlining helper below

        internal static void Reset() { Opens = Shuts = 0; }

        // The door is wanted: the setting, on the host (a client never writes: this is the one place that says so), the mod live and the steam latch not stood down. Read once a second per engine.
        internal static bool On => Switch.Live && Main.Settings.fireboxDoor && Main.Settings.enabled && StateManager.IsHost && CrewHooks.SteamLatchOk;

        // Once a second per steam engine, from Steam.Tick on the host: `fired` firings counted this second, the fire's mode (0 Hot). Opens at a firing, shuts after DoorOpenSeconds.
        // Never throws into the caller: a throw is counted on the steam latch.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Step(SteamLocomotive loco, Rec r, bool fire, int mode, int fired)
        {
            try
            {
                if (!On) { if (r.DoorUp) Shut(loco, r, SteamSmokeHooks.Real(), "off"); return; }
                double now = SteamSmokeHooks.Real();
                bool firing = fired > 0 && fire && mode == SteamSmokeModel.Hot;
                if (r.DoorUp)
                {
                    if (firing) r.DoorAt = now;                                // another firing inside the time: the door stays
                    else if (now - r.DoorAt >= DoorOpenSeconds) Shut(loco, r, now, "timer");
                    return;
                }
                if (!firing) return;
                if (!Detect(loco, r)) return;
                KeyValueObject kv = loco.KeyValueObject;
                Value cur = kv[r.DoorKey];
                if (!Closed(cur))
                {
                    if (DebugLog.On) Dbg.FireboxDoor(loco, "left", r.DoorKey, r.DoorSrc, 0.0);   // open already, by a player or another mod: not ours, not touched
                    return;
                }
                kv[r.DoorKey] = Value.Bool(true);
                r.DoorUp = true; r.DoorAt = now; Opens++;
                if (DebugLog.On) Dbg.FireboxDoor(loco, "open", r.DoorKey, r.DoorSrc, 0.0);
            }
            catch (Exception e) { CrewHooks.SteamSmokeFailed("the firebox door", e); }
        }

        // The engine isn't handled any more (the mod or the fire states are off in this world): a door we opened is shut.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Release(SteamLocomotive loco, Rec r)
        {
            try { if (r.DoorUp && StateManager.IsHost) Shut(loco, r, SteamSmokeHooks.Real(), "off"); }
            catch (Exception e) { CrewHooks.SteamSmokeFailed("the firebox door's release", e); }
        }

        // Shut the door we opened, but only if it is still open: a player who shut it already has it as they left it. The marker goes either way.
        private static void Shut(SteamLocomotive loco, Rec r, double now, string why)
        {
            r.DoorUp = false;
            KeyValueObject kv = loco.KeyValueObject;
            Value cur = kv[r.DoorKey];
            double held = now - r.DoorAt;
            if (cur.Type == KeyValue.Runtime.ValueType.Bool && cur.BoolValue)
            {
                kv[r.DoorKey] = Value.Bool(false);
                Shuts++;
                if (DebugLog.On) Dbg.FireboxDoor(loco, "shut", r.DoorKey, r.DoorSrc, held, why);
            }
            else if (DebugLog.On) Dbg.FireboxDoor(loco, "taken", r.DoorKey, r.DoorSrc, held, why);
        }

        // Shut by the game's own words: nothing there, or a bool that is false. Anything else (open, or a value that isn't a door's) is somebody's.
        private static bool Closed(Value v) => v.IsNull || (v.Type == KeyValue.Runtime.ValueType.Bool && !v.BoolValue);

        // Whether this engine has a door, and its key (r.DoorKey, r.DoorSrc). The definition says once per engine (it can't change); the model is looked at again when it
        // reloads (its body changed), and not while none is loaded (a far engine on a host that doesn't see it: nothing is written).
        private static bool Detect(SteamLocomotive loco, Rec r)
        {
            if (!r.DoorDefLooked)
            {
                r.DoorDefLooked = true;
                r.DoorDefKey = DefinitionDoor(loco);
            }
            if (r.DoorDefKey != null) { r.DoorKey = r.DoorDefKey; r.DoorSrc = "definition"; return true; }
            UnityEngine.Object body = BodySeam != null ? BodySeam(loco) : Body(loco);
            if (!IsAlive(body)) { r.DoorBody = null; r.DoorKey = null; return false; }
            if (!ReferenceEquals(body, r.DoorBody))
            {
                r.DoorBody = body;
                r.DoorKey = ModelDoor(loco);
                r.DoorSrc = "model";
            }
            return r.DoorKey != null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string DefinitionDoor(SteamLocomotive loco)
        {
            foreach (ToggleAnimationComponent t in loco.Definition.ComponentsOfType<ToggleAnimationComponent>())
                if (IsDoorKey(t.Key)) return t.Key;
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object Body(SteamLocomotive loco) => loco.BodyTransform;

        // The door's key on the loaded model: its FireboxDoorAnimator's own key field (the game's default when empty), or null for none.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ModelDoor(SteamLocomotive loco)
        {
            FireboxDoorAnimator a = (SearchSeam != null ? SearchSeam(loco) : loco.GetComponentInChildren<FireboxDoorAnimator>(true)) as FireboxDoorAnimator;
            return (object)a == null ? null : string.IsNullOrEmpty(a.key) ? ModelKey : a.key;
        }

        // Unity's own "is it still there" (a destroyed object reads null)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsAlive(UnityEngine.Object o) => o != null;
    }
}
