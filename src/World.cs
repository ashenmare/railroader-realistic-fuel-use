using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game.AccessControl;
using Game.State;
using KeyValue.Runtime;

namespace RealisticFuelUse
{
    // The host's settings as every player sees them: a world-level key-value object of this mod's own, registered the way
    // the game registers its own world objects (RegisterPropertyObject, host-only writes), holding one dictionary key,
    // "cfg". The host writes it from its settings at every world load and every save of the settings; the game sends it
    // to every client and into the snapshot a joining client gets. A client follows it, value by value: a value observer
    // on "cfg" (a key observer fires only when a key is added or removed, never on a new value).
    // No object, or "on" false, means the mod stays off on that client: no tab, no request.
    // A host without the mod: a client that joins adopts the host's own mod set before the world loads
    // (ReconcileModsForSnapshot, AdoptModConfig; AssetPackManager.ApplyConfigs ->
    // ClearLoadedPacks -> ModAssemblyManager.UnloadAll calls every mod's OnModUnload), so its copy of this mod
    // is off for that game; the object's saved data is never read there. A host whose mod stands down mid-session, or
    // leaves the world, writes "on" false first, so its clients turn off with it.
    // StateManager.Shared (static), RegisterPropertyObject(string, IKeyValueObject,
    // AuthorizationRequirement, object) (a host then sends the object's keys to every client; later
    // local writes go out through OnSetValueLocal), UnregisterPropertyObject(string),
    // StateManager.IsHost (static bool, true in single player). PropertyObjectManager hands data restored before the
    // registration to the new object, RestoreProperties. KeyValueStorage() and
    // Observe(key, action, callInitial); Value equality is deep, so
    // writing the same settings again sends nothing.
    internal static class World
    {
        internal const string ObjectId = "ashenmare.realistic-fuel-use";
        internal const string CfgKey = "cfg";
        private static KeyValueStorage _kv;
        private static IDisposable _observer, _airObserver;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Register()
        {
            Detach();
            var kv = new KeyValueStorage();
            StateManager.Shared.RegisterPropertyObject(ObjectId, kv, AuthorizationRequirement.HostOnly);
            _kv = kv;
            if (StateManager.IsHost)
            {
                DropOldKeys(kv);
                // before Publish writes this version's cfg over the saved one
                try { MoveAuto(kv); }
                catch (Exception e) { Main.WarnOnce("auto-move", "Realistic Steam and Fuel Use: couldn't carry the old auto start-stop setting over to the engines (logged once): " + PathClean.CleanText(e.Message)); }
                Publish();
            }
            else { _observer = Follow(kv); _airObserver = kv.Observe(Outdoor.AirKey, v => { try { Outdoor.ClientSet(v); } catch (Exception) { Outdoor.Client = default(Air); } }, true); }   // Weather: the host's air
        }

        // Host (weather): the air the boilers work in, for the clients' quotes: "air" { f: outside F, w: tender water F (whole degrees), r: true while it rains }. Written when it changes.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool PublishAir(int outsideF, int waterF, bool rain)
        {
            KeyValueStorage kv = _kv;
            if (kv == null || !StateManager.IsHost) return false;
            var d = new Dictionary<string, Value> { { "f", Value.Int(outsideF) }, { "w", Value.Int(waterF) } };
            if (rain) d["r"] = Value.Bool(true);
            kv[Outdoor.AirKey] = Value.Dictionary(d);
            return true;
        }

        // Once per world, at the host's first load of it on this version: a world saved before version 0.5.0 had a railroad-wide auto start-stop
        // setting over every diesel's own switch, saved in this object's "cfg" ("auto"). If the saved cfg says the
        // mod was on with that setting off (House.MigrateOff), every diesel with an engine and no choice of its own is written
        // off, so the player's old choice holds; a world saved with it on, or never saved with the mod, writes nothing. Once:
        // Publish then writes "auto" true for good (a constant now, kept so a client on an older version still shows the
        // switch), so the next load reads on and moves nothing. The world's cars are there: mods' world load runs after the
        // restore (map 2.18), and a car bought later starts on.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int MoveAuto(KeyValueStorage kv)
        {
            Value v = kv[CfgKey];
            bool has = v.Type == KeyValue.Runtime.ValueType.Dictionary;
            IReadOnlyDictionary<string, Value> d = has ? v.DictionaryValue : null;
            Value on = default(Value), auto = default(Value);
            bool hasOn = has && d.TryGetValue("on", out on) && on.Type == KeyValue.Runtime.ValueType.Bool;
            bool hasAuto = has && d.TryGetValue("auto", out auto) && auto.Type == KeyValue.Runtime.ValueType.Bool;
            if (!House.MigrateOff(has, hasOn && on.BoolValue, hasAuto, hasAuto && auto.BoolValue)) return 0;
            TrainController tc = TrainController.Shared;   // 
            if ((object)tc == null) return 0;
            int n = 0;
            foreach (Model.Car car in tc.Cars)
            {
                if (!(car is Model.DieselLocomotive diesel) || !Diesel.Engine(diesel) || State.HasAuto(diesel.KeyValueObject)) continue;
                State.Write(diesel.KeyValueObject, x => x["auto"] = Value.Bool(false));
                n++;
            }
            Main.Log?.Info("Realistic Steam and Fuel Use: the old railroad-wide auto start-stop setting was off in this save: " + n + " diesel(s) now have their own switch off");
            return n;
        }

        // The first test builds kept each setting as its own key of this object; they now live in "cfg". A save from one still
        // has them: the host takes them out (a Set of null removes a key).
        private static readonly string[] OldKeys = { "on", "steam", "fire", "diesel", "auto", "level" };
        private static void DropOldKeys(KeyValueStorage kv)
        {
            foreach (string k in OldKeys) if (!kv[k].IsNull) kv[k] = Value.Null();
        }

        // A client: Cfg.Now follows the host's "cfg", now and on every change. Its own method so tools/gamecheck can prove
        // it on the game's KeyValueStorage with a write as the network makes it (Set(key, value, Remote),
        // PropertyObjectManager).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IDisposable Follow(KeyValueStorage kv) => kv.Observe(CfgKey, v => { try { Cfg.Now = Read(v); } catch (Exception) { Cfg.Now = Cfg.Off; } }, true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Unregister()
        {
            KeyValueStorage kv = _kv;
            try { if (kv != null && StateManager.IsHost) kv[CfgKey] = Write(Cfg.Off); } catch (Exception) { }   // clients turn off with the host
            Detach();
            Cfg.Now = Cfg.Off;
            if (kv != null) StateManager.Shared?.UnregisterPropertyObject(ObjectId);
        }

        private static void Detach()
        {
            try { _observer?.Dispose(); } catch (Exception) { }
            _observer = null;
            try { _airObserver?.Dispose(); } catch (Exception) { }
            _airObserver = null;
            Outdoor.Client = default(Air);
            _kv = null;
        }

        // For the tab: run `changed` whenever the settings in force change (host and client alike), until disposed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static IDisposable ObserveCfg(Action changed)
        {
            KeyValueStorage kv = _kv;
            return kv?.Observe(CfgKey, _ => changed(), false);
        }

        // Host (and single player): this machine's settings are the world's. A no-op on a client.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Publish()
        {
            KeyValueStorage kv = _kv;
            if (kv == null || !StateManager.IsHost) return;
            Cfg c = Cfg.From(Main.Settings);
            Cfg.Now = c;
            kv[CfgKey] = Write(c);
        }

        private static Value Write(Cfg c) => Value.Dictionary(new Dictionary<string, Value>
        {
            { "on", Value.Bool(c.On) }, { "steam", Value.Bool(c.Honest) }, { "fire", Value.Bool(c.Fire) },
            { "diesel", Value.Bool(c.Diesel) }, { "auto", Value.Bool(true) }, { "level", Value.Int(c.Level) },   // "auto": retired (MoveAuto), a constant
            { "outMin", Value.Int(c.OutMin) }, { "bankMin", Value.Int(c.BankMin) },
            { "restart", Value.Int(c.RestartPct) }, { "cocks", Value.Int(c.CocksPct) }, { "leak", Value.Int(0) },   // retired (airLeakPercent): 0 so a client of an older version, which reads it, charges no synthetic leak
            { "minPct", Value.Int(c.MinPct) },
            { "grate", Value.Int((int)c.Tune.GrateCap) }, { "bank", Value.Int((int)Math.Round(c.Tune.BankFraction * 100)) },
            { "hotLoss", Value.Int((int)Math.Round(c.Tune.HotLoss * 100)) }, { "lit", Value.Int((int)Math.Round(c.Tune.LitFactor * 100)) },
            { "startLb", Value.Int((int)c.Tune.StartLbPerTon) }, { "cool", Value.Int((int)Math.Round(c.Tune.CoolMult * 100)) },
            { "hook", Value.Bool(c.HookUp) }, { "inj", Value.Int(c.Tune.Injector) }, { "slack", Value.Int(c.Tune.SlackCars) },
            { "sz", Value.Int((int)Math.Round(c.Tune.InjectorShare * 100)) },
            { "piston", Value.Bool(c.PistonCurve) }, { "super", Value.Bool(c.SuperPower) },
            { "booster", Value.Bool(c.Booster) }, { "boosterPct", Value.Int(c.BoosterPct) },
        });

        private static readonly Settings Defaults = new Settings();

        private static Cfg Read(Value v)
        {
            if (v.Type != KeyValue.Runtime.ValueType.Dictionary) return Cfg.Off;
            IReadOnlyDictionary<string, Value> d = v.DictionaryValue;
            Func<string, Value> g = k => d.TryGetValue(k, out Value x) ? x : Value.Null();
            if (!g("on").BoolValue) return Cfg.Off;
            int level = g("level").IntValue;
            if (level < 11 || level > 15) level = 13;
            // a key a host of an older version doesn't write reads as that setting's default
            Func<string, int, int> n = (k, def) => d.TryGetValue(k, out Value x) && x.Type == KeyValue.Runtime.ValueType.Int ? x.IntValue : def;
            return new Cfg(true, g("steam").BoolValue, g("fire").BoolValue, g("diesel").BoolValue, true, level,
                           g("outMin").IntValue, g("bankMin").IntValue, n("restart", Defaults.restartSteamPercent),
                           n("cocks", Defaults.openCocksPercent), 0, n("minPct", Defaults.minimumPressurePercent),
                           n("grate", Defaults.grateLimit), n("bank", Defaults.bankedLevelPercent), n("hotLoss", Defaults.hotStandingLossPercent),
                           n("lit", Defaults.litRelightPercent), n("startLb", Defaults.startingResistance), n("cool", Defaults.coolingLossPercent),
                           d.TryGetValue("hook", out Value hk) && hk.Type == KeyValue.Runtime.ValueType.Bool ? hk.BoolValue : Defaults.hookUp,
                           n("inj", Tuning.InjectorOf(Defaults.injectorTrick)), n("slack", Defaults.slackStartCars),
                           n("sz", (int)Math.Round(Defaults.injectorSize * 100.0)),
                           // a host of an older version writes neither key and its pull is the game's own, so a missing key reads as off, not as the default (the piston curve, the modern engines)
                           d.TryGetValue("piston", out Value pc) && pc.Type == KeyValue.Runtime.ValueType.Bool && pc.BoolValue,
                           d.TryGetValue("super", out Value sp) && sp.Type == KeyValue.Runtime.ValueType.Bool && sp.BoolValue,
                           // the booster the same way: a host of an older version has no booster pull
                           d.TryGetValue("booster", out Value bo) && bo.Type == KeyValue.Runtime.ValueType.Bool && bo.BoolValue,
                           n("boosterPct", Defaults.boosterPricePercent));
        }
    }
}
