using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Railroader.Modding;

namespace RealisticFuelUse
{
    // This machine's settings (settings.json, edited in Preferences > Mods). In a multiplayer game the host's settings
    // decide: the host publishes them to every player (World) and a client follows them, not its own.
    internal sealed class Settings
    {
        public bool enabled = true;
        public bool honestSteam = true;
        public bool fireStates = true;
        public int outToHotMinutes = 120;
        public int bankedToHotMinutes = 30;
        public bool dieselIdleBurn = true;
        // No autoStartStop here any more (each diesel has its own switch, on unless turned off). A settings.json that still
        // has the key reads as before: the read ignores a key that is no field, and a save in Preferences > Mods keeps it in the file.
        public string controlLevel = Requests.LevelNames[Requests.DefaultLevelIndex];
        public int restartSteamPercent = 15;   // Extra working steam while the Auto Engineer's cocks are open after a stand
        public int openCocksPercent = 15;      // Extra working steam while a player has the cocks open
        // Real air leaks, modeled on Diesel Compressor RPM (AirLeaks, Burn.AirLeak); the host's. airLeakPercent (a steam tax for an assumed leak, written by version 1.3.0 or older) is gone: a settings.json that
        // still has it is read once into airLeaks (Burn.AirLeak.Migrated: 0 is off, anything else on); the read ignores a key that is no field
        public bool airLeaks = true;
        public double brakePipeLeakPsiMin = Burn.AirLeak.PipeBase;     // psi a minute a car's brake pipe loses, before its hose ends and condition
        public double cylinderBleedPsiMin = Burn.AirLeak.BleedBase;    // psi a minute an unattended brake cylinder loses, before condition
        // Real air pumps (Burn.Pump: each engine's own pumps, a diesel's following its RPM), a multiplier on every pump's rate, and MU main reservoirs joined (MuAir); the host's
        public bool realAirPumps = true;
        public double airPumpRate = Burn.Pump.MultDefault;             // times every pump's rate, 0.25 to 4
        public bool joinMuReservoirs = true;
        public bool idleUpForAir = true;                               // A diesel standing still with its air short idles up, the reverser in neutral (IdleUp, 1.9.6); the host's
        public bool tieDownCars = true;                                // A cut left standing with no locomotive gets hand brakes (TieDown); the host's
        public bool bleedDefaultMoved = true;                          // The bleed's old default moved to 0.3 once; a file without this key is moved at load (Burn.AirLeak.MigrateBleed), then gets it
        public int minimumPressurePercent = 0; // No start under this share of working pressure; 0 = off (Move.Need)
        // The model's judgment numbers, each default the number it replaced
        public int grateLimit = Tuning.GrateCapDefault;              // lb coal per sq ft of grate an hour the fire can burn
        public int bankedLevelPercent = Tuning.BankDefault;          // pressure a banked fire holds, % of working
        public int hotStandingLossPercent = Tuning.HotLossDefault;   // a hot fire's loss, % of the boiler's own heat loss (100 up)
        public int litRelightPercent = Tuning.LitDefault;            // coal for a banked relight, % of a cold start's per BTU
        public int startingResistance = Tuning.StartDefault;         // lb a ton to start a train
        public int coolingLossPercent = Tuning.CoolDefault;          // the boiler's heat loss, % (cooling, standing, the bank)
        // The crew
        public bool packEngineData = true;                            // read engine data that mod packs ship for us (EngineData, Packs)
        public bool hookUp = true;                                    // the Auto Engineer drives steam by the 1916 rule, hooks up, drops down and starts gently (Rule, HookUp)
        public bool pistonCurve = true;                               // a steam engine's pull falls gently at high piston speed, not the game's steep drop (Piston, PistonHook); the host's
        public bool superPower = true;                                // an engine this mod's table marks modern pulls and steams as such engines did on test (SuperPower, SuperHook); the host's
        public bool booster = true;                                   // a trailing truck booster can be bought for an engine and pulls while cut in (Booster, BoosterHook); off, none pulls and the row is gone, the bought ones kept; the host's
        public int boosterPricePercent = Booster.PricePercentDefault; // the booster's price, % of its period price (0 is free; Booster.Price); the host's
        public string injectorTrick = Tuning.InjectorNames[Tuning.InjectorDefault];   // Off, Cautious or Bold (Balance.Sub)
        public int slackStartCars = Tuning.SlackDefault;              // cars behind the engines that take starting resistance (Move)
        public double injectorSize = Tuning.InjSizeDefault / 100.0;   // The most the injectors feed, x the fire's top steam (Boiler repay), 1.3 to 1.5
        // The Auto Engineer's rate of acceleration (AccelCap): a comfortable figure in mph a second that a light train is held to from a stop, x1.5 for a passenger train; the host's
        public bool aeAccelLimit = true;
        public double aeAccelMphps = 0.30;                            // AccelCap.DefaultMphps (a literal here: Settings is game-free); the slider is 0.10 to 1.50
        public bool aeAccelDiesels = true;
        // this computer's own (read here, never published to the other players through World's cfg)
        public bool engineHouseButton = true;                         // the Engine House button on the top toolbar (ToolbarButton)
        // This mod's copy of the house's one toolbar-menu switch (HouseToolbar.cs, ToolbarHook): the switch is shared with the other
        // ashenmare mods and wins over this file's value at load. On: beside another ashenmare mod the Engine House is a row in one shared button.
        public bool toolbarMenu = true;
        // The Auto Engineer steps a throttle no faster than the planner's own interval (the host's planner, so this computer's own); the diesel
        // exhaust's smoke ("Diesel smoke", Vanilla, Realistic or Smoky; local, visual; its saved key stays "smoke", so a file saved by the first 0.5.3 build
        // carries over) and the steam locomotive's ("Steam smoke", saved as "steamSmoke"; the same three levels)
        public bool notchesLikeACrew = true;
        public int notchDelaySeconds = 2;                             // The seconds between a diesel's throttle steps, 2 (the game's) to 10 (Notch.Seconds clamps); needs notchesLikeACrew; the host's
        public string smoke = SmokeLevel.Names[SmokeLevel.Default];
        public string steamSmoke = SmokeLevel.Names[SmokeLevel.Default];
        public string units = Units.Names[0];                   // US (today's units) or Metric: how this mod's own figures read, display only; this computer's own (UnitsSource)
        public string pressureUnit = Units.PressureNames[0];   // bar or kPa, used under Metric and under the translation mod's metric weight or volume
        // The diesel engine sounds (the whole sound, start-up and shutdown too) of an optional audio pack (Sounds.cs, SoundPlay.cs; this computer's own), and their volume, % of the pack's own
        public bool engineSounds = true;
        public int engineSoundVolume = 100;
        public bool fireboxDoor = true;                               // On an engine with a firebox door, the host swings it open while the fireman fires (FireboxDoor); the host's own setting
        public bool fireGlow = true;                                  // The firebox glow follows the fire (FireGlow); a look, this computer's own
        public bool generatorTank = true;                              // a diesel's steam generator has a water tank that drains as it heats and fills at passenger stops (GenTank); the host's
        public int generatorFillGalPerMin = 100;                      // the gallons a minute a passenger stop's hydrant fills the tank (Heat.TankFillGalPerMin is the default); the host's
        public bool platformFuel = true;                              // A station's diesel stand tops up the fuel tanks of a train standing at the stop (PlatformFuel; Bryson's by default); the host's
        public int platformFuelGalPerMin = Platform.RateDefault;      // The gallons a minute the stand passes, shared by the units at the stop; the host's
        public bool keepHeatingRunning = true;                        // auto start-stop does not stop a diesel whose steam generator is heating cars now (AutoStop.HeatHolds); the host's
        public int idleStopMinutes = 10;                             // A diesel standing still this many GAME minutes untouched is stopped by auto start-stop (AutoStop); the host's
        public int superheatRepairPercent = 15;                       // And an ordinary repair of it takes this many percent more repair parts per percent repaired (Upkeep); the host's
        public int convertLaborPercent = OilTwin.DefaultLaborPercent;   // The shop's labor for an oil conversion, % of the engine's price (OilConvert); the host's
        public int convertLaborMinimum = OilTwin.DefaultLaborMinimum;   // and the least it costs, dollars
        public int superheaterFeePercent = Superheater.DefaultPercent;   // The shop's fee for adding a superheater, % of the engine's price (SuperheatShop); the host's
        public int superheaterFeeMinimum = Superheater.DefaultMinimum;   // and the least it costs, dollars
        public string steamHoseSize = Share.HoseNames[Share.HoseDefault];   // The hose between two engines, 2 in or 2.5 in bore (Share.HoseFull); the host's
        public string passengerHeat = Heat.SettingNames[Heat.SettingDefault];   // Steam heat for passenger cars (PaxHeat): Auto (on with Passenger Classes installed), On or Off; the host's
        public bool arriveCold = true;                                   // A steam engine bought new or used arrives cold and dead, and a fireless one empty (ArrivalHook); the host's, read at the purchase
        public bool arrivePartial = false;                               // And with a random share of a full load of coal and water (Arrival.Pick); the host's
        public int arriveMinPercent = Arrival.PartMinDefault;            // the least that share is, % of a full load
        public int arriveMaxPercent = Arrival.PartMaxDefault;            // and the most
        public bool heaterCarFirst = true;                               // A steam heater car heats the train first, an engine only what the car can't (PaxHeat, Heat.Serve's first array); the host's
        public int arriveDieselFuelPercent = 100;                        // A bought diesel locomotive arrives with this share of its tank (100: the game's full tank, nothing written); the host's
        public bool shareSteam = true;                                   // A hot engine warms or charges the engine coupled to it (Warm); the host's
        public int steamChargeMinutes = Fireless.ChargeMinutesDefault;   // The minutes a full charge takes at the steam charging point (SteamCharger, read as the map loads); the host's
        // The steam charging points, one switch per site (SteamSites, Scripts/Data.rl reads these keys from settings.json at every map load); off for a new player; a settings.json without a key keeps that site on, except Whittier (SteamSites.Read)
        public bool steamSylva = false;
        public bool steamWhittier = false;
        public bool steamBryson = false;
        public bool steamGovIsland = false;
        public bool steamAndrews = false;
        public bool whistleFollowsPressure = true;                    // a steam whistle is weaker and flat under Burn.WhistleKnee of working pressure (Steam.Blow, Steam.Pitch)
        // The shared debug log's switch (DebugLog.cs): one switch for every ashenmare mod, so this is only this mod's copy of it (this computer's own).
        public bool debugLog = false;
    }

    // The settings in force in this world, one immutable snapshot swapped whole (the physics hooks read it from the
    // main thread; the planner may read it from elsewhere). Off outside a world, and on a client whose host doesn't run
    // the mod. Game-free.
    internal sealed class Cfg
    {
        internal readonly bool On, Honest, Fire, Diesel, HookUp, PistonCurve, SuperPower, Booster;
        internal readonly int BoosterPct;   // the booster's price, % of its period price (the host's, so a client's greyed button shows the host's price)
        // The mod's steam model is working on the engines: on with Honest steam or Fire states (the per-second step takes over; with both off the game's own runs and the mod's cylinder count, weight on the drivers and exhaust beats are the game's)
        internal bool SteamModel => On && (Honest || Fire);
        internal readonly int Level, OutMin, BankMin, RestartPct, CocksPct, MinPct;
        internal readonly Tuning Tune;   // the model's judgment numbers (clamped by Tuning)

        // retiredAuto: the railroad-wide auto start-stop setting's old place (read by nothing); retiredLeak: airLeakPercent's (read by nothing); the parameters stay so the
        // list keeps its shape for the game-code gate, which makes a Cfg by its parameter types.
        internal Cfg(bool on, bool honest, bool fire, bool diesel, bool retiredAuto, int level, int outMin, int bankMin,
                     int restartPct, int cocksPct, int retiredLeak, int minPct,
                     int grateCap, int bankedPct, int hotLossPct, int litPct, int startLb, int coolPct,
                     bool hookUp = true, int injector = Tuning.InjectorDefault, int slackCars = Tuning.SlackDefault,
                     int injectorSize = Tuning.InjSizeDefault, bool pistonCurve = true, bool superPower = true,
                     bool booster = true, int boosterPricePct = RealisticFuelUse.Booster.PricePercentDefault)
        {
            Tune = new Tuning(grateCap, bankedPct, hotLossPct, litPct, startLb, coolPct, injector, slackCars, injectorSize);
            On = on; Honest = on && honest; Fire = on && fire; Diesel = on && diesel;
            // Hook Up rides the per-second step, which the game's own runs unless Honest steam or Fire states is on: with both off it
            // is off, here, in the feed and for the clients
            HookUp = on && hookUp && (honest || fire);
            // the piston speed curve is the pull's own, not the steam model's: it needs neither Honest steam nor Fire states
            PistonCurve = on && pistonCurve;
            // the modern engines' pull and boiler: the pull's own too, and a switch of its own (a marked engine's curve carries its piston speed whatever the piston curve's switch says)
            SuperPower = on && superPower;
            // the booster: a pull of its own on the engines that have one bought, needing neither the steam model nor the other two switches
            Booster = on && booster;
            BoosterPct = Math.Max(RealisticFuelUse.Booster.PricePercentMin, Math.Min(RealisticFuelUse.Booster.PricePercentMax, boosterPricePct));
            Level = level; OutMin = Math.Max(1, outMin); BankMin = Math.Max(1, bankMin);
            RestartPct = Math.Max(0, Math.Min(100, restartPct)); CocksPct = Math.Max(0, Math.Min(100, cocksPct));
            MinPct = Math.Max(0, Math.Min(100, minPct));
        }

        internal static readonly Cfg Off = new Cfg(false, false, false, false, false, 13, 120, 30, 0, 0, 0, 0,
            Tuning.GrateCapDefault, Tuning.BankDefault, Tuning.HotLossDefault, Tuning.LitDefault, Tuning.StartDefault, Tuning.CoolDefault);
        internal static volatile Cfg Now = Off;

        internal static Cfg From(Settings s) =>
            new Cfg(s.enabled, s.honestSteam, s.fireStates, s.dieselIdleBurn, true, Requests.Requirement(s.controlLevel),
                    s.outToHotMinutes, s.bankedToHotMinutes, s.restartSteamPercent, s.openCocksPercent, 0,
                    s.minimumPressurePercent, s.grateLimit, s.bankedLevelPercent, s.hotStandingLossPercent, s.litRelightPercent,
                    s.startingResistance, s.coolingLossPercent, s.hookUp, Tuning.InjectorOf(s.injectorTrick), s.slackStartCars,
                    (int)Math.Round(s.injectorSize * 100.0), s.pistonCurve, s.superPower, s.booster, s.boosterPricePercent);

        internal string Describe() =>
            !On ? "off" : "honest steam " + Honest + ", fire states " + Fire + " (Out to Hot " + OutMin + " min, Banked to Hot "
                          + BankMin + " min), restart steam " + RestartPct + "%, open cocks " + CocksPct + "%, minimum pressure " + (MinPct > 0 ? MinPct + "%" : "off") + ", grate limit " + Tune.GrateCap
                          + ", banked level " + Math.Round(Tune.BankFraction * 100) + "%, hot standing loss " + Math.Round(Tune.HotLoss * 100)
                          + "%, lit relight " + Math.Round(Tune.LitFactor * 100) + "%, starting resistance " + Tune.StartLbPerTon
                          + ", cooling " + Math.Round(Tune.CoolMult * 100) + "%, hook up " + HookUp + ", piston curve " + PistonCurve + ", modern steam " + SuperPower + ", booster " + Booster + " (price " + BoosterPct + "%), injector trick "
                          + Tuning.InjectorNames[Tune.Injector].ToLowerInvariant() + ", injector size " + Tune.InjectorShare.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", slack start " + Tune.SlackCars + " cars, diesel idle burn " + Diesel + ", controls level " + Level;
    }

    // The off state, game-free: every hook returns the game's own behavior at once while it is false. True after every
    // patch is in; false from the first line of OnModUnload, and when the mod stands down (Hooks.Failed).
    internal static class Switch
    {
        internal static volatile bool Live;
        // The LOAD-ONLY gate. True from the end of OnModLoad's patching to the first line of OnModUnload; nothing else changes it (a stand-down after repeated errors and a
        // failed world load clear Live, never this). The two hooks that answer whatever the mod's switches say, because the game asks before any world or setting exists (the fireless fuel
        // id, the steam charging point's map object), gate on this one: they keep answering through a stand-down, as they always did, and do nothing once the mod is unloaded.
        internal static volatile bool Loaded;
        internal static int MainThreadId = -1;   // the feed answers only on the thread that loaded the mod (Unity's main thread)
    }

    // Railroader 0.6 entry point.
    // The class-load rule: Mono loads every class a method names when it compiles that method, before the method's own
    // try runs, so the lifecycle methods here name no game-typed class of ours and reach them only through the NoInlining
    // trampolines below, each called inside a try. Settings, Cfg, Switch and Logic are game-free.
    // Railroader.Modding's IModEntryPoint, IWorldLifecycle, IModContext (ModDirectory, Log) and IModLogger, as
    // the other house mods use them (map OnModLoad at boot, OnWorldLoad after the restore, unloads in reverse order).
    public sealed class Main : IModEntryPoint, IWorldLifecycle
    {
        private const string HarmonyId = "ashenmare.realistic-fuel-use";
        internal const string Id = "realistic-fuel-use";   // the mod's name in the debug log
        internal static int DebugGen;                      // counts every change of the debug log's switch: a per-engine baseline from before it is stale (Dbg)
        internal static IModLogger Log;
        internal static Settings Settings = new Settings();
        private static readonly HashSet<string> Logged = new HashSet<string>();
        private static Harmony _harmony;   // kept for the process: nothing is ever unpatched (src/PatchOnce.cs)
        private static bool _ready;

        internal static void WarnOnce(string key, string text) { if (Logged.Add(key)) Log?.Warning(text); }
        internal static void InfoOnce(string key, string text) { if (Logged.Add(key)) Log?.Info(text); }   // normal operation, one line

        // the mods folder: the one this mod's own folder sits in (where an audio pack for the engine sounds would be)
        internal static string ModsFolderOf(string modDir)
        {
            if (string.IsNullOrEmpty(modDir)) return null;
            try { return Path.GetDirectoryName(Path.GetFullPath(modDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)); }
            catch (Exception) { return null; }
        }

        public void OnModLoad(IModContext context)
        {
            // Assemblies never unload and statics survive a disable/enable: reset everything here.
            Log = context.Log;
            Switch.MainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            string settingsPath = Path.Combine(context.ModDirectory, "settings.json");
            EngineData.Dir = context.ModDirectory;
            HeatTable.Dir = context.ModDirectory;
            SmokeClass.Dir = context.ModDirectory;
            Platform.Dir = context.ModDirectory;
            SoundPacks.ModsDir = ModsFolderOf(context.ModDirectory);
            Settings = LoadSettings(settingsPath);
            UnitsSource.Install();
            try { StartDebug(settingsPath); } catch (Exception) { }
            Logged.Clear();
            _ready = false;
            Switch.Live = false;
            Switch.Loaded = false;
            Cfg.Now = Cfg.Off;
            // The patch-once rule (src/PatchOnce.cs): a load patches only what this process has not patched yet and never takes a patch off. The game reloads every
            // pack when a mod is ticked in game (OnModUnload, then OnModLoad again on this same assembly), and an unpatch followed by a re-patch of a detoured method crashed the game.
            // Switch.Live stays false from the first line of this load until the patches are in and the settings, feeds and registrations below are read again.
            if (_harmony == null) _harmony = new Harmony(HarmonyId);
            string missing;
            try { missing = ResolveGame(); }
            catch (Exception e)
            {
                Log.Warning("Realistic Steam and Fuel Use is incompatible with this game version; nothing is patched: " + PathClean.CleanText(e.ToString(), 4000));
                return;
            }
            if (missing != null)
            {
                Log.Warning("Realistic Steam and Fuel Use is incompatible with this game version (not found: " + missing + "); nothing is patched");
                return;
            }
            string held;
            if (PatchOnce.Begin(HarmonyId, out held))
            {
                try { PatchGame(_harmony); PatchOnce.Done(HarmonyId); }
                catch (Exception e)
                {
                    PatchOnce.Failed(HarmonyId);   // whatever went on stays, inert (Switch.Live stays false); a reload says so and does not try again
                    Log.Warning("Realistic Steam and Fuel Use is incompatible with this game version (the hooks wouldn't go on); its hooks do nothing: "
                                + PathClean.CleanText(e.ToString(), 4000));
                    return;
                }
            }
            else if (held != null)
            {
                Log.Warning("Realistic Steam and Fuel Use can't start again in this game (" + held + "); its hooks do nothing");
                return;
            }
            _ready = true;
            Switch.Loaded = true;
            Switch.Live = true;
            // The feed goes on the shared list (ModFeeds.cs) so any mod can find and read it. ModFeeds and Api name no game
            // type at class level, so this is safe here; a refusal (another mod holds the id) is one log line.
            try { if (!PublishFeed()) Log.Warning("Realistic Steam and Fuel Use: another mod already publishes the feed id \"" + Api.Feed + "\", so this one isn't listed"); }
            catch (Exception) { }
            Log.Info("Realistic Steam and Fuel Use loaded: " + Cfg.From(Settings).Describe() + OffNote(Settings));
            if (DebugLog.On) LogSettings("load", Cfg.From(Settings));
            // The shared toolbar's switch, before the settings section reads the file (the copy of it there is made to match first). The
            // registry names no game type; this mod's row goes in with the window (HouseUi.Start below).
            try { ToolbarHook.Start(context.ModDirectory, settingsPath); }
            catch (Exception) { WarnOnce("load-toolbar-hook", "Realistic Steam and Fuel Use: the shared toolbar button is unavailable"); }
            try { SettingsUi.Start(_harmony, settingsPath); }
            catch (Exception e)
            {
                StopSettings();
                Log.Warning("Realistic Steam and Fuel Use: the settings aren't in Preferences > Mods on this game version (the mod works without them): "
                            + PathClean.CleanText(e.Message));
            }
            // the Engine House window: its toolbar button's patch goes on after the mod's own, best effort (the fuel,
            // the fires and the tabs don't depend on it)
            try
            {
                string noHouse = StartHouse();
                if (noHouse != null) Log.Warning("Realistic Steam and Fuel Use: no Engine House window on this game version (not found: " + noHouse + "); the rest of the mod works");
            }
            catch (Exception e)
            {
                StopHouse();
                Log.Warning("Realistic Steam and Fuel Use: no Engine House window on this game version (the rest of the mod works): " + PathClean.CleanText(e.Message));
            }
        }

        // The off state first, so every hook is inert from here; then the game's own values back (air pump rates, the
        // diesel fuel flags). The patches stay on, doing nothing, until the game restarts. What the mod saved stays in the save as keys
        // the game ignores (README).
        public void OnModUnload()
        {
            Switch.Live = false; Switch.Loaded = false;   // the master gate first: from here every hook is inert (the game's own answers) and stays so until the game restarts; nothing is taken off (src/PatchOnce.cs)
            try { DebugLog.Forget(Id); } catch (Exception) { }
            try { ModFeeds.Withdraw(Api.Feed); } catch (Exception) { }
            Switch.MainThreadId = -1;
            Cfg.Now = Cfg.Off;
            UnitsSource.Remove();
            StopSettings();
            StopHouse();   // the Engine House's button and rows go with the mod
            if (_ready)
            {
                try { LeaveWorld(); } catch (Exception) { }
            }
            if (_ready) Log?.Info("Realistic Steam and Fuel Use unloaded; its hooks stay until the game restarts");
            _ready = false;
        }

        // After the save is restored: every cache and latch from the last world is dropped, the host's settings are
        // published (or, on a client, read), and a stand-down from the last session is forgotten.
        public void OnWorldLoad()
        {
            if (!_ready) return;
            Logged.Clear();
            Api.Reset(); RequestApi.Reset();
            Switch.MainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;   // certainly Unity's main thread
            // the Engine House's rows, selection and stand-down latch are per world. First, before LeaveWorld writes the mod off in the
            // old world's settings: the window forgets its root panel, so that write asks no rebuild of a window that is going
            // (OnWorldUnload the same)
            try { ResetHouse(); } catch (Exception) { }
            try { LeaveWorld(); } catch (Exception) { }
            Switch.Live = true;
            try { EnterWorld(); }
            catch (Exception e)
            {
                Log?.Warning("Realistic Steam and Fuel Use couldn't start in this world; it stays off until the next load: " + PathClean.CleanText(e.ToString(), 2000));
                Switch.Live = false;
                Cfg.Now = Cfg.Off;
            }
        }

        public void OnWorldUnload()
        {
            if (!_ready) return;
            // The house first: LeaveWorld writes the mod off in the world's settings (World.Unregister), which the window's observer
            // hears; with its root forgotten (HouseWindow.Reset) it queues no rebuild. A rebuild queued here would run in the game's
            // LateUpdate on a window the unload is destroying, and the game's UIPanel.RebuildCore logs "Rebuild can't proceed --
            // _container is null" before the mod's build is even called, so the ask is what has to be skipped.
            try { ResetHouse(); } catch (Exception) { }   // unload: the house first
            try { LeaveWorld(); } catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveGame() => Reflect.Resolve();

        // The feed's entry on the shared list: Api.Read, with a line per top-level key (release/FEEDS.md has the full schema).
        private static bool PublishFeed()
        {
            Version v = typeof(Main).Assembly.GetName().Version;
            string version = v == null ? "" : v.Major + "." + v.Minor + "." + v.Build;
            var fields = new Dictionary<string, string>
            {
                { "enabled", "the mod is on in this world (on a client: the host runs it and has it on)" },
                { "honestSteam", "steam coal and water by the work done, as the host set it" },
                { "fireStates", "Hot, Banked and Out fires with boiler pressure, as the host set it" },
                { "dieselIdleBurn", "diesels burn fuel at idle and at the mod's loaded rate, as the host set it" },
                { "autoStartStop", "true while the mod is on: each diesel has its own switch (autoStartStopHere) since 0.5.0; meaning changed at api 3" },
                { "host", "this game is the host (or single player); rates on a client come from the host, 10 game s apart at most" },
                { "restartSteamPercent", "extra working steam while the Auto Engineer's cylinder cocks blow out after a stand, percent at full condensate" },
                { "openCocksPercent", "extra working steam while a player works with the cylinder cocks open, percent" },
                { "airLeakPercent", "retired in 1.4.0, always 0 (the leaks are real now, see airLeaks)" },
                { "dieselCompressorRpm", "Diesel Compressor RPM is running: its air leaks and pump rates are used, and this mod's stand down (1.4.0)" },
                { "airLeaks", "real air leaks on: brake pipe and unattended brake cylinder losses, as the host set it (1.4.0)" },
                { "brakePipeLeakPsiMin", "the brake pipe's base leak, psi a minute per car, before hose ends and condition (setting, 1.4.0)" },
                { "realAirPumps", "each engine has its own air pumps' rate, a diesel's following its RPM, as the host set it (1.6.0); false with Diesel Compressor RPM running" },
                { "airPumpRate", "the multiplier on every pump's rate (setting, default 1, 1.6.0)" },
                { "joinMuReservoirs", "diesel units in multiple share their main reservoirs, as the host set it (1.6.0)" },
                { "idleUpForAir", "a diesel standing still with its air short idles up, the reverser in neutral, as the host set it (1.9.6)" },
                { "tieDownCars", "a cut left standing with no locomotive gets hand brakes, as the host set it (1.6.0)" },
                { "cylinderBleedPsiMin", "an unattended brake cylinder's leak, psi a minute, before condition (setting, 1.4.0)" },
                { "platformFuel", "a diesel stand tops up the fuel tanks of a train standing at its station (1.5.0, as the host set it)" },
                { "platformFuelGalPerMin", "the gallons a minute a stand passes, shared by the units at the stop (setting, 1.5.0)" },
                { "minimumPressurePercent", "no start under this percent of working pressure as well as the train's need; 0 is off" },
                { "grateLimit", "the most coal the fire burns, lb per sq ft of grate an hour (the Grate limit setting, as the host set it)" },
                { "bankedLevelPercent", "the pressure a banked fire holds, percent of working pressure (setting)" },
                { "hotStandingLossPercent", "a hot fire's standing loss, percent of the boiler's own heat loss (setting)" },
                { "litRelightPercent", "coal for relighting a banked fire, percent of a cold start's per BTU (setting)" },
                { "startingResistance", "what a ton of train takes to start, lb (setting)" },
                { "coolingLossPercent", "the boiler's heat loss, percent: cooling, standing and the bank (setting)" },
                { "hookUp", "the Auto Engineer drives steam by the 1916 rule: regulator open, speed held with the reverser, a gentle start (setting)" },
                { "slackStartCars", "cars behind each group of engines that take starting resistance at once; the rest only roll (setting)" },
                { "injectorSize", "the most the injectors feed, as a multiple of the most steam the fire makes, 1.3 to 1.5 (setting)" },
                { "injectorTrick", "how far the fireman lets the water glass drop on a hard pull: off, cautious or bold (setting)" },
                { "changed", "keys whose meaning changed, each with the api it last changed at (see FEEDS.md); keys added later aren't listed" },
                { "designs", "every steam and diesel locomotive design the game knows, by definition id: max steam lb/h at the Grate limit, boiler psi, superheated, grate and heating surface (sq ft, each sourced or estimated), driver inches, and for a steam design water gal and coal lb a mile, the oil it burns and the fee to convert it; a diesel has driver inches and fuel gal a mile" },
                { "passengerHeat", "passenger steam heat: on, the host's setting, the air now, cars on a steam line, cars heated, steam lb an hour (FEEDS.md)" },
                { "heaterCars", "one entry per steam heater car: its steam, ceiling, tanks and the hours they last, heat switch (FEEDS.md)" },
                { "passengerCars", "one entry per car with a steam line: type, heated, inside and outside F, steam lb an hour, who heats it, comfort (FEEDS.md); empty when the heat is off and on a client" },
                { "convertLaborPercent", "the labor charged to convert a coal engine to oil, percent of the engine's price (setting)" },
                { "convertLaborMinimum", "the least labor charged to convert a coal engine to oil, dollars (setting)" },
                { "locomotives", "one entry per steam or diesel locomotive, sorted by id: fire or engine state, boiler psi and temperature, the heat balance (fire, loss, stack waste, store), times to full and to move, steam used and made, coal lb, water gal, diesel gal, each per hour, hours left, relight cost, engine data, a bought booster's pull, cut-out speed and axle load (FEEDS.md)" },
            };
            var columns = new List<ModFeeds.Column>
            {
                new ModFeeds.Column("insideF", "car", "Inside temperature", "number", "passengerCars[].insideF", key: "id", unit: "F"),
                new ModFeeds.Column("heated", "car", "Steam heated", "bool", "passengerCars[].heated", key: "id"),
                new ModFeeds.Column("heatSource", "car", "Heated by", "text", "passengerCars[].heatSource", key: "id"),
                new ModFeeds.Column("heatedCars", "locomotive", "Cars heated", "number", "locomotives[].heatedCars", key: "id"),
                new ModFeeds.Column("pressurePsi", "locomotive", "Boiler pressure", "number", "locomotives[].pressurePsi", key: "id", unit: "psi"),
                new ModFeeds.Column("coalLbPerHour", "locomotive", "Coal burned", "number", "locomotives[].coalLbPerHour", key: "id", unit: "lb/h"),
                new ModFeeds.Column("waterGalPerHour", "locomotive", "Water used", "number", "locomotives[].waterGalPerHour", key: "id", unit: "gal/h"),
                new ModFeeds.Column("fuelGalPerHour", "locomotive", "Fuel burned", "number", "locomotives[].fuelGalPerHour", key: "id", unit: "gal/h"),
                new ModFeeds.Column("heaterSteam", "car", "Heater steam", "number", "heaterCars[].steamLbPerHour", key: "id", unit: "lb/h"),
                new ModFeeds.Column("heaterWater", "car", "Heater water", "number", "heaterCars[].waterGal", key: "id", unit: "gal"),
                new ModFeeds.Column("heaterFuel", "car", "Heater diesel", "number", "heaterCars[].fuelGal", key: "id", unit: "gal"),
                new ModFeeds.Column("heaterState", "car", "Heater state", "text", "heaterCars[].state", key: "id"),
            };
            bool ok = ModFeeds.Publish(Api.Feed, Api.Read, "Realistic Steam and Fuel Use", "Realistic Steam and Fuel Use", version, Api.Version, fields, columns, out string refused);
            if (!ok && refused != null) Log.Warning("Realistic Steam and Fuel Use: the feed's columns were refused: " + refused);
            return ok;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PatchGame(Harmony harmony) => Hooks.Patch(harmony);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void EnterWorld() => Hooks.EnterWorld();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LeaveWorld() => Hooks.LeaveWorld();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Republish() => World.Publish();

        private static void StopSettings()
        {
            try { SettingsUi.Stop(); } catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string StartHouse() => HouseUi.Start();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ResetHouse() => HouseUi.Reset();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyHouse() => HouseUi.Apply();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StopHouseNow() => HouseUi.Stop();

        private static void StopHouse()
        {
            try { StopHouseNow(); } catch (Exception) { }
        }

        // After a save in Preferences > Mods: the same read as at load. A host publishes the new settings to every player
        // at once; a client's own settings matter only when it hosts or plays alone. A throw here is the section's to report.
        internal static void Applied(JObject saved)
        {
            Settings = saved.ToObject<Settings>() ?? new Settings();
            UnitsSource.Changed();
            MigrateLeaks(saved, Settings);
            Log?.Info("Realistic Steam and Fuel Use: " + Cfg.From(Settings).Describe());
            // The toolbar row is this mod's copy of the shared switch too (an edit here sets it, a stale value says nothing)
            ToolbarHook.Applied(saved);
            // The row is this mod's copy of the shared switch: when the saved file has it and it differs from the switch, the player
            // just changed it here; a file without the key says nothing about it. The row is a Mirror field of the settings section (Revision 11), so it always shows the
            // live switch and what arrives here under the key is the live value unless the player changed the row (a row that showed off over a live log, when no settings.json
            // existed yet, used to be saved as off with any other setting and switched the shared log off for every mod).
            try
            {
                if (!saved.TryGetValue("debugLog", StringComparison.OrdinalIgnoreCase, out _)) Settings.debugLog = DebugLog.On;
                else if (Settings.debugLog != DebugLog.On) DebugLog.Set(Settings.debugLog);
            }
            catch (Exception) { }
            if (DebugLog.On) LogSettings("settings", Cfg.From(Settings));
            if (DebugLog.On) ArrivalLine();   // Whether the delivery hook is on, and why not
            try { ApplyHouse(); } catch (Exception) { }   // the Engine House button follows its setting at once
            if (!_ready) return;
            try { Republish(); }
            catch (Exception e) { Log?.Warning("Realistic Steam and Fuel Use: couldn't apply the settings in this world: " + PathClean.CleanText(e.Message)); }
        }

        private static string _settingsPath;

        // The shared debug log (DebugLog.cs). The switch itself is shared; the row in this mod's settings is a copy of it, so at load
        // the copy is made to match, and whenever any mod changes the switch every loaded mod's copy follows.
        private static void StartDebug(string settingsPath)
        {
            _settingsPath = settingsPath;
            Version v = typeof(Main).Assembly.GetName().Version;
            DebugLog.Init(Id, v == null ? "" : v.Major + "." + v.Minor + "." + v.Build);
            if (Settings.debugLog != DebugLog.On) { Settings.debugLog = DebugLog.On; MirrorDebug(DebugLog.On); }
            DebugLog.OnChanged(Id, on =>
            {
                Settings.debugLog = on;
                MirrorDebug(on);
                DebugGen++;
                if (DebugLog.On && on) LogSettings("on", Cfg.Now.On ? Cfg.Now : Cfg.From(Settings));   // the settings in force when the log starts, whichever mod's row turned it on
            });
        }

        // Writes the switch into this mod's settings.json when the file's own value differs, keeping every other key. A file
        // that can't be read is left alone.
        private static void MirrorDebug(bool on)
        {
            try
            {
                if (_settingsPath == null || !File.Exists(_settingsPath)) return;
                JObject o = JObject.Parse(File.ReadAllText(_settingsPath));
                if (o.TryGetValue("debugLog", StringComparison.OrdinalIgnoreCase, out JToken t) && t.Type == JTokenType.Boolean && (bool)t == on) return;
                o["debugLog"] = on;
                string tmp = _settingsPath + ".tmp";
                File.WriteAllText(tmp, o.ToString(Formatting.Indented));
                File.Replace(tmp, _settingsPath, null);   // the file exists (checked above): one replace, never a moment with no settings.json
            }
            catch (Exception e) { Log?.Warning("Realistic Steam and Fuel Use: couldn't update the debug log row in settings.json: " + PathClean.CleanText(e.Message)); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ArrivalLine()
        {
            try
            {
                if (DebugLog.On) ArrivalHook.ReportLoad();
            }
            catch (Exception) { }
        }

        // Every setting that changes what the model does, so the numbers in the log can be checked against what they ran on.
        internal static void LogSettings(string name, Cfg c)
        {
            DebugLog.Event(Id, name, "enabled", c.On, "honest", c.Honest, "fire", c.Fire, "dieselIdle", c.Diesel, "hookUp", c.HookUp, "pistonCurve", c.PistonCurve, "superPower", c.SuperPower, "booster", c.Booster, "boosterPricePct", c.BoosterPct,
                "injector", Tuning.InjectorNames[c.Tune.Injector], "level", c.Level, "outMin", c.OutMin, "bankMin", c.BankMin,
                "restartPct", c.RestartPct, "cocksPct", c.CocksPct, "airLeaks", Settings.airLeaks, "realPumps", Settings.realAirPumps, "pumpRate", Settings.airPumpRate, "joinMu", Settings.joinMuReservoirs, "idleUp", Settings.idleUpForAir, "tieDown", Settings.tieDownCars, "pipeLeak", Settings.brakePipeLeakPsiMin, "cylBleed", Settings.cylinderBleedPsiMin, "minPct", c.MinPct,
                "grateLimit", c.Tune.GrateCap, "bankedPct", Math.Round(c.Tune.BankFraction * 100), "hotLossPct", Math.Round(c.Tune.HotLoss * 100),
                "litPct", Math.Round(c.Tune.LitFactor * 100), "startLb", c.Tune.StartLbPerTon, "coolPct", Math.Round(c.Tune.CoolMult * 100),
                "injectorSize", c.Tune.InjectorShare, "slackCars", c.Tune.SlackCars, "whistle", Settings.whistleFollowsPressure, "engineHouseButton", Settings.engineHouseButton,
                "arriveCold", Settings.arriveCold, "arrivePartial", Settings.arrivePartial, "arriveMinPct", Settings.arriveMinPercent, "arriveMaxPct", Settings.arriveMaxPercent, "arriveDieselFuelPct", Settings.arriveDieselFuelPercent, "platformFuel", Settings.platformFuel, "platformFuelGalPerMin", Settings.platformFuelGalPerMin, "heaterCarFirst", Settings.heaterCarFirst, "notchCrew", Settings.notchesLikeACrew, "notchDelay", Notch.Seconds(Settings.notchDelaySeconds), "engineSounds", Settings.engineSounds, "engineSoundVolume", Settings.engineSoundVolume, "smoke", SmokeLevel.Names[SmokeLevel.Of(Settings.smoke)], "steamSmoke", SmokeLevel.Names[SmokeLevel.Of(Settings.steamSmoke)], "fireboxDoor", Settings.fireboxDoor, "fireGlow", Settings.fireGlow, "superheatRepairPct", Settings.superheatRepairPercent, "aeAccel", Settings.aeAccelLimit, "aeAccelMphps", Settings.aeAccelMphps, "aeAccelDiesels", Settings.aeAccelDiesels);
        }

        // Mono puts the file's whole path, and so the player's account name, into an IO exception's message, and
        // Player.log goes with bug reports: both logs below take it through PathClean.
        // The file's text as settings. A file with the old airLeakPercent and no airLeaks key sets airLeaks once (Burn.AirLeak.Migrated); the old key is read by nothing else.
        internal static Settings Read(string text)
        {
            Settings s = JsonConvert.DeserializeObject<Settings>(text) ?? new Settings();
            JObject o = JObject.Parse(text);
            MigrateLeaks(o, s);
            SteamSites.Read(o, s);   // an existing file without a site's key: on, except Whittier
            s.cylinderBleedPsiMin = Burn.AirLeak.MigrateBleed(HasBleedMarker(o), o.Property("cylinderBleedPsiMin", StringComparison.OrdinalIgnoreCase) != null, s.cylinderBleedPsiMin);   // The load only, never a save in Preferences
            return s;
        }

        // The default of the steam charge point rows other than Whittier's: off, the new player's. On for this load when a settings.json that is there could not be read or
        // rewritten, so the rows (which show their default for a key the file lacks) say what the map script does with such a file.
        internal static bool SiteRowDefault;

        // The key the file gets once the old bleed default has been moved. The same case-insensitive read the settings class gets.
        internal static bool HasBleedMarker(JObject o) => o.TryGetValue("bleedDefaultMoved", StringComparison.OrdinalIgnoreCase, out _);

        // Writes the marker (and the moved bleed) and any steam charge point key the file lacks (the file predates the key: SteamSites.OnWhenAbsent) into the file,
        // atomically, keeping every other key. A file that can't be written is read the same way next load.
        private static void MarkBleed(string path, string text, Settings s)
        {
            try
            {
                JObject o = JObject.Parse(text);
                bool added = SteamSites.AddMissing(o);
                if (!HasBleedMarker(o))
                {
                    JProperty bp = o.Property("cylinderBleedPsiMin", StringComparison.OrdinalIgnoreCase);
                    if (bp != null) bp.Value = s.cylinderBleedPsiMin;
                    o["bleedDefaultMoved"] = true;
                }
                else if (!added) return;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, o.ToString(Formatting.Indented));
                File.Replace(tmp, path, null);
            }
            catch (Exception e)
            {
                SiteRowDefault = true;   // the file may still lack keys
                Log?.Warning("Realistic Steam and Fuel Use: couldn't update settings.json (the new defaults apply anyway): " + PathClean.CleanText(e.Message));
                try { File.Delete(path + ".tmp"); } catch (Exception) { }
            }
        }

        internal static void MigrateLeaks(JObject o, Settings s)
        {
            bool hasOld = o.TryGetValue("airLeakPercent", StringComparison.OrdinalIgnoreCase, out JToken old) && (old.Type == JTokenType.Integer || old.Type == JTokenType.Float);
            bool hasNew = o.TryGetValue("airLeaks", StringComparison.OrdinalIgnoreCase, out JToken nw) && nw.Type == JTokenType.Boolean;
            s.airLeaks = Burn.AirLeak.Migrated(hasOld, hasOld ? (int)Math.Round((double)old) : 0, hasNew, hasNew ? (bool)nw : s.airLeaks);
        }

        // ", steam charging points off: Whittier, Andrews" for the load line, or nothing when every site is on
        internal static string OffNote(Settings s) { string o = SteamSites.OffList(s); return o == null ? "" : ", steam charging points off: " + o; }

        private static Settings LoadSettings(string path)
        {
            SiteRowDefault = false;
            string text = null;
            try
            {
                if (File.Exists(path))
                {
                    text = File.ReadAllText(path);
                    Settings r = Read(text);
                    MarkBleed(path, text, r);
                    return r;
                }
            }
            catch (Exception e)
            {
                Log?.Warning("Realistic Steam and Fuel Use: couldn't read settings.json, using the defaults: " + PathClean.CleanText(e.Message));
                // a damaged file is not a new player: the charge points stay as the map script reads that file (a readable key is obeyed; else on, Whittier off)
                SiteRowDefault = true;   // the file is damaged
                Settings bad = new Settings();
                SteamSites.ReadDamaged(text, bad);
                return bad;
            }
            // No file yet: write one with the defaults. Never in the zip, so an update can't overwrite someone's choice.
            Settings d = new Settings();
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(d, Formatting.Indented));
                File.Move(tmp, path);
                Log?.Info("Realistic Steam and Fuel Use: wrote settings.json with the defaults");
            }
            catch (Exception e)
            {
                Log?.Warning("Realistic Steam and Fuel Use: couldn't write a default settings.json (the defaults apply anyway): " + PathClean.CleanText(e.Message));
                try { File.Delete(path + ".tmp"); } catch (Exception) { }
            }
            return d;
        }
    }

    // Everything typed by SettingsSection.cs lives here, off Main, behind NoInlining methods called inside a try.
    internal static class SettingsUi
    {
        private static object _section;   // a SettingsSection

        // The rows of the Preferences > Mods section. On its own so the game-code gate can make the real section from the real rows without the Preferences patch
        // (the rows that prove the two shared-switch rows cannot lie, GameCheck.cs MirrorRows).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static SettingField[] Fields()
        {
            var fields = new[]
            {
                SettingField.Bool("enabled", "Enabled", true, true, null),
                SettingField.Bool("honestSteam", "Honest steam rates", true, true, "Coal and water from the power the engine makes."),
                SettingField.Bool("fireStates", "Fire states", true, true, "Hot, Banked and Out, with standing burn."),
                SettingField.Int("outToHotMinutes", "Out to Hot (minutes)", 120, 5, 1440, 5, true, null),
                SettingField.Int("bankedToHotMinutes", "Banked to Hot (minutes)", 30, 1, 720, 5, true, null),
                SettingField.Int("restartSteamPercent", "Restart steam (%)", 15, 0, 30, 1, true, "Extra steam while the cocks blow out after a stand."),
                SettingField.Int("openCocksPercent", "Open cocks waste (%)", 15, 0, 50, 1, true, "Extra steam while you work with the cocks open."),
                SettingField.Bool("airLeaks", "Air leaks", true, true, "Cars lose air and the pumps make it up. The host sets it."),
                SettingField.Float("brakePipeLeakPsiMin", "Brake pipe leak (psi/min)", Burn.AirLeak.PipeBase, 0.0, Burn.AirLeak.PipeMax, 0.1, 1, true, "Per car, before hoses and condition. The host sets it."),
                SettingField.Float("cylinderBleedPsiMin", "Parked brake bleed-off (psi/min)", Burn.AirLeak.BleedBase, 0.0, Burn.AirLeak.BleedMax, 0.1, 1, true, "0.3 lets a good car go from 50 psi in about 12 hours. The host sets it."),
                SettingField.Bool("realAirPumps", "Real air pumps", true, true, "Each engine pumps air as its real pumps did. The host sets it."),
                SettingField.Float("airPumpRate", "Air pump rate (x)", Burn.Pump.MultDefault, Burn.Pump.MultMin, Burn.Pump.MultMax, 0.05, 2, true, "Multiplies every pump's rate. The host sets it."),
                SettingField.Bool("joinMuReservoirs", "Join MU main reservoirs", true, true, "Diesels in MU share their air. The host sets it."),
                SettingField.Bool("idleUpForAir", "Idle up for air", true, true, "A standing diesel with short air idles up. The host sets it."),
                SettingField.Bool("tieDownCars", "Tie down standing cars", true, true, "Cars left with no engine get hand brakes. The host sets it."),
                SettingField.Int("minimumPressurePercent", "Minimum pressure (%)", 0, 0, 100, 5, true, "0 is off: the train's weight decides."),
                SettingField.Int("grateLimit", "Grate limit (lb/sq ft/h)", Tuning.GrateCapDefault, Tuning.GrateCapMin, Tuning.GrateCapMax, 10, true, "The most coal a sq ft of grate burns."),
                SettingField.Int("bankedLevelPercent", "Banked level (%)", Tuning.BankDefault, Tuning.BankMin, Tuning.BankMax, 5, true, "Pressure a banked fire holds, of working."),
                SettingField.Int("hotStandingLossPercent", "Hot standing loss (%)", Tuning.HotLossDefault, Tuning.HotLossMin, Tuning.HotLossMax, 10, true, "100 is the boiler's own loss; more is a draftier fire."),
                SettingField.Int("litRelightPercent", "Lit fire relight (%)", Tuning.LitDefault, Tuning.LitMin, Tuning.LitMax, 5, true, "Coal to raise steam from a banked fire, of a cold start."),
                SettingField.Int("startingResistance", "Starting resistance (lb/ton)", Tuning.StartDefault, Tuning.StartMin, Tuning.StartMax, 5, true, "What each ton of train takes to start."),
                SettingField.Int("coolingLossPercent", "Boiler cooling (%)", Tuning.CoolDefault, Tuning.CoolMin, Tuning.CoolMax, 5, true, "Heat loss: standing, banked and cooling."),
                SettingField.Bool("packEngineData", "Engine data from mod packs", true, false, "Read engine figures that mod packs ship for us."),
                SettingField.Bool("hookUp", "Hook Up", true, true, "The Auto Engineer drives steam like a crew. Needs Honest steam or Fire states."),
                SettingField.Bool("pistonCurve", "Gentle piston speed loss", true, true, "Steam power fades gently at high piston speed. The host sets it."),
                SettingField.Bool("superPower", "Modern steam power", true, true, "Big modern steam engines pull and steam as they did on test. The host sets it."),
                SettingField.Bool("booster", "Trailing truck boosters", true, true, "Buy a booster for an engine with a trailing truck. It helps start and pull up to 35 mph. The host sets it."),
                SettingField.Int("boosterPricePercent", "Booster price (%)", Booster.PricePercentDefault, Booster.PricePercentMin, Booster.PricePercentMax, 10, true, "Of the period price. 0 is free. The host sets it."),
                SettingField.Choice("injectorTrick", "Injector trick", Tuning.InjectorNames, Tuning.InjectorDefault, true, "Let the water glass drop on a hard pull."),
                SettingField.FloatSlider("injectorSize", "Injector size", Tuning.InjSizeDefault / 100.0, Tuning.InjSizeMin / 100.0, Tuning.InjSizeMax / 100.0, 0.05, 2, true,
                    "How much the injectors can feed, against the fire's top steam.", "1.3", "1.5"),
                SettingField.Bool("aeAccelLimit", "Auto Engineer accelerates gently", true, true, "Light trains pull away at a comfortable rate. The host sets it."),
                SettingField.FloatSlider("aeAccelMphps", "Comfortable acceleration (mph/s)", 0.30, 0.10, 1.50, 0.05, 2, true, "The fastest a light train picks up speed.", "0.10", "1.50"),
                SettingField.Bool("aeAccelDiesels", "Also for diesels", true, true, "Steam engines always follow it. The host sets it."),
                SettingField.Int("slackStartCars", "Slack start (cars)", Tuning.SlackDefault, Tuning.SlackMin, Tuning.SlackMax, 1, true, "Cars that take starting resistance at once."),
                SettingField.Bool("dieselIdleBurn", "Diesel fuel rates", true, true, "Fuel at idle and under load by the mod's rates."),
                SettingField.Choice("controlLevel", "Fire and engine controls", Requests.LevelNames, Requests.DefaultLevelIndex, true, "Lowest role that may change them."),
                SettingField.Bool("engineHouseButton", "Engine House button", true, true, "On the top toolbar, this computer only."),
                SettingField.Bool("toolbarMenu", "Toolbar: one ashenmare menu", true, true, "Off: each mod keeps its own toolbar icon.").Mirror(() => HouseToolbar.On ? 1 : 0),
                SettingField.Bool("whistleFollowsPressure", "Whistle follows boiler pressure", true, true, "Weaker and flat below " + (Burn.WhistleKnee * 100).ToString("0") + "% of working pressure, this computer only."),
                SettingField.Bool("notchesLikeACrew", "Auto Engineer notches like a crew", true, true, "Diesels: one notch at a time, a delay before each notch up."),
                SettingField.IntSlider("notchDelaySeconds", "Notch delay (seconds)", 2, 2, 10, 1, true, "The least time between a diesel's notch ups. The host sets it.", "2 s", "10 s", "{0} s"),
                SettingField.Choice("smoke", "Diesel smoke", SmokeLevel.Names, SmokeLevel.Default, true, "Diesel exhaust. This computer only."),
                SettingField.Bool("engineSounds", "Engine sounds from sound packs", true, true, "Needs a 567 audio pack (Nexus mod 1935). This computer only."),
                SettingField.Int("engineSoundVolume", "Engine sound volume (%)", 100, 10, 150, 10, true, "Percent of the pack's own volume; full is the most."),
                SettingField.Bool("fireboxDoor", "Firebox door opens when firing", true, true, "Engines with a firebox door. The host sets it."),
                SettingField.Bool("fireGlow", "Firebox glow follows the fire", true, true, "Brighter at a hard burn, dim banked, dark out. This computer only."),
                SettingField.Bool("generatorTank", "Generator water tank", true, true, "Diesel steam generators use water, refilled at passenger stops. The host sets it."),
                SettingField.Int("generatorFillGalPerMin", "Generator water fill (gal a minute)", 100, 10, 1000, 10, true, "At a passenger stop. The host sets it."),
                SettingField.Bool("platformFuel", "Platform fueling", true, true, "Bryson's station tops up diesel tanks from its diesel stand. The host sets it."),
                SettingField.Int("platformFuelGalPerMin", "Platform fuel (gal a minute)", Platform.RateDefault, Platform.RateMin, Platform.RateMax, 10, true, "At a stop with a diesel stand. The host sets it."),
                SettingField.Bool("keepHeatingRunning", "Keep heating trains running", true, true, "Auto stop waits while a diesel heats cars. The host sets it."),
                SettingField.IntSlider("idleStopMinutes", "Idle before auto stop (game minutes)", 10, 1, 60, 1, true, "Diesels standing still. The host sets it.", "1 min", "60 min", "{0} min"),
                SettingField.Int("superheatRepairPercent", "Superheated repair parts (% more)", 15, 0, 100, 5, true, "Repair parts per percent repaired. The host sets it."),
                SettingField.Int("convertLaborPercent", "Oil conversion labor (% of the engine's price)", OilTwin.DefaultLaborPercent, OilTwin.MinLaborPercent, OilTwin.MaxLaborPercent, 1, true, "Coal to oil and back. The host sets it."),
                SettingField.Int("superheaterFeePercent", "Superheater fee (% of the engine's price)", Superheater.DefaultPercent, Superheater.MinPercent, Superheater.MaxPercent, 1, true, "Adding a superheater. The host sets it."),
                SettingField.Int("superheaterFeeMinimum", "Superheater fee, at least ($)", Superheater.DefaultMinimum, Superheater.MinMinimum, Superheater.MaxMinimum, 50, true, "The least a superheater costs. The host sets it."),
                SettingField.Int("convertLaborMinimum", "Oil conversion labor, at least ($)", OilTwin.DefaultLaborMinimum, OilTwin.MinLaborMinimum, OilTwin.MaxLaborMinimum, 50, true, "The least a conversion costs. The host sets it."),
                SettingField.Int("steamChargeMinutes", "Steam charge time (minutes)", Fireless.ChargeMinutesDefault, Fireless.ChargeMinutesMin, Fireless.ChargeMinutesMax, 5, true, "A full charge at the steam charging point. The host sets it."),
                SettingField.Bool("steamSylva", "Steam charge point: Sylva", Main.SiteRowDefault, false, "For fireless engines, not out yet, from the next world load, same for every player."),
                SettingField.Bool("steamWhittier", "Steam charge point: Whittier Saw Mill", false, false, "For fireless engines, not out yet, from the next world load, same for every player."),
                SettingField.Bool("steamBryson", "Steam charge point: Bryson", Main.SiteRowDefault, false, "For fireless engines, not out yet, from the next world load, same for every player."),
                SettingField.Bool("steamGovIsland", "Steam charge point: Gov Island", Main.SiteRowDefault, false, "For fireless engines, not out yet, from the next world load, same for every player."),
                SettingField.Bool("steamAndrews", "Steam charge point: Andrews", Main.SiteRowDefault, false, "For fireless engines, not out yet, from the next world load, same for every player."),
                SettingField.Bool("arriveCold", "New and used steam engines arrive cold", true, true, "Fire out, no steam. Fireless engines arrive empty. The host sets it."),
                SettingField.Bool("arrivePartial", "Arrive with partial coal and water", false, true, "A random share of a full load. The host sets it."),
                SettingField.IntSlider("arriveMinPercent", "Arrival load, least (%)", 10, 0, 100, 5, true, "Of a full load. The host sets it.", "0%", "100%", "{0}%"),
                SettingField.IntSlider("arriveMaxPercent", "Arrival load, most (%)", 60, 0, 100, 5, true, "Of a full load. The host sets it.", "0%", "100%", "{0}%"),
                SettingField.IntSlider("arriveDieselFuelPercent", "Diesel fuel on delivery (%)", 100, 0, 100, 5, true, "Of a full tank. The host sets it.", "0%", "100%", "{0}%"),
                SettingField.Bool("shareSteam", "Steam from a hot engine", true, true, "A hot engine warms or charges the one coupled to it. The host sets it."),
                SettingField.Choice("passengerHeat", "Passenger heat", Heat.SettingNames, Heat.SettingDefault, true, "Steam heat for passenger cars. The host sets it."),
                SettingField.Bool("heaterCarFirst", "Heater car first", true, true, "A steam heater car heats the train before an engine does. The host sets it."),
                SettingField.Choice("steamHoseSize", "Steam hose size", Share.HoseNames, Share.HoseDefault, true, "The bore of the hose between the engines. The host sets it."),
                SettingField.Choice("steamSmoke", "Steam smoke", SmokeLevel.Names, SmokeLevel.Default, true, "Steam stacks. Needs Fire states. This computer only."),
                SettingField.Heading("Units: following the German translation mod's settings").ShowWhen(s => Units.Hooked),
                SettingField.Choice("units", "Units", Units.Names, 0, true, "US or Metric, unless the translation mod's units apply.").ShowWhen(s => !Units.Hooked),
                SettingField.Choice("pressureUnit", "Pressure in Metric", Units.PressureNames, 0, true, "Used when the figures are metric. This computer only.").ShowWhen(s => !Units.Hooked),
                SettingField.Bool("debugLog", "Debug log (for bug reports)", false, true, "Writes a file in Documents/Railroader/Logs to send with a bug report.").Mirror(() => DebugLog.On ? 1 : 0),
            };
            return fields;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Start(Harmony harmony, string settingsPath)
        {
            Stop();
            SettingField[] fields = Fields();
            _section = new SettingsSection("Realistic Steam and Fuel Use", settingsPath, fields, Main.Applied, m => Main.Log?.Warning("Realistic Steam and Fuel Use: " + m),
                "In multiplayer the host's settings apply.");
            PreferencesModsTab.Add(harmony, b => (_section as SettingsSection)?.Build(b, true), m => Main.Log?.Warning("Realistic Steam and Fuel Use: " + m));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop()
        {
            PreferencesModsTab.Remove();
            _section = null;
        }
    }
}
