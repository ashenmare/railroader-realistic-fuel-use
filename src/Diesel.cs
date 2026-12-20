using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Game.Messages;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.AI;
using Model.Definition.Data;
using Model.Ops;
using Model.Physics;

namespace RealisticFuelUse
{
    // Diesels: the idle burn and the loaded rate charged by the mod (the game's own charge is held at 0 meanwhile), manual
    // shut down and start, and auto start-stop. A shut-down engine reads as out of fuel to the game (HasFuel false): no
    // pull, no compressor, no exhaust, the Auto Engineer won't run it. Nothing else of the engine is touched.
    internal static class Diesel
    {
        // the prime movers of shut-down engines, copy on write (the HasFuel hook reads it)
        private static volatile HashSet<object> _shut = new HashSet<object>(RefEq.Instance);
        private const double PublishEvery = 10.0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Reset() { Posted.Clear(); Restore(); }

        // The cars whose stop note was posted in their present shutdown episode (the car's id). The planner posts it again
        // every 2 s and an X on the tag only clears it until the next post: the first post of an
        // episode shows, the repeats are skipped (Hooks.BeforeNotice), and Control.ShutDown begins a new one (every shutdown goes through it). Allocates
        // only on a first post of a car; the host posts it, so a client's set stays empty.
        private static readonly HashSet<string> Posted = new HashSet<string>();

        // A diesel shut down BY HAND leaves the Auto Engineer (manual), as when the player picks Manual: the game's own command
        // (AutoEngineerMode.Off through StateManager.ApplyLocal, which the host's Handle takes to AutoEngineerPlanner.HandleCommand;
        // the orders value syncs as any
        // other). Should the game's authorization refuse it, or there be no StateManager, the same orders are written as the planner writes
        // them. Orders already off: nothing. Only this locomotive's own orders; an MU'd unit that trails has none of its own on.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AeOff(DieselLocomotive loco)
        {
            AutoEngineerPersistence ap = new AutoEngineerPersistence(loco.KeyValueObject);
            Orders o = ap.Orders;
            if (DebugLog.On && !o.Enabled) Dbg.AeAlreadyOff(loco.id);
            if (!o.Enabled) return;
            if (StateManager.Shared != null) StateManager.ApplyLocal(new AutoEngineerCommand(loco.id, AutoEngineerMode.Off, o.Forward, 0, null, null));
            bool took = DebugLog.On && !ap.Orders.Enabled;   // the debug log only: the game's own command left the orders off
            if (ap.Orders.Enabled) ap.Orders = new Orders(AutoEngineerMode.Off, o.Forward, 0, null);
            if (DebugLog.On) Dbg.AeOff(loco.id, o, StateManager.Shared != null, took);
        }

        // True for the first post of this car's episode (and notes it); false for a repeat.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool FirstPost(Car car)
        {
            bool first = Posted.Add(car.id);
            if (DebugLog.On) Dbg.NoticeDiesel(car.id, StopNote(car as BaseLocomotive), first);
            return first;
        }

        // A shutdown starts a new episode: its first stop note shows.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void EndEpisode(Car car) { if (Posted.Count > 0) Posted.Remove(car.id); }

        // Every engine runs again as far as the game is concerned: its own next second sets HasFuel from the tank.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Restore()
        {
            HashSet<object> old = _shut;
            _shut = new HashSet<object>(RefEq.Instance); _rtb = -1; _rtbAsm = -1;
            // another mod's prime mover is stopped through its Running flag, which nothing else sets again: back to running (only the ones we stopped)
            foreach (object o in old)
            {
                if (o is DieselPrimeMover) continue;
                try { if (o is IPrimeMover other) other.Running = true; } catch (Exception) { }
            }
        }

        // Whether a diesel has an engine the mod runs: the game's own DieselPrimeMover, or another mod's prime mover (Tetz's
        // diesel-hydraulics) reached only through the game's IPrimeMover interface when the definition has horsepower. A diesel with none
        // (Tetz's slugs are written with 0 hp) is left alone: nothing to burn, nothing to shut down. No type of another mod is named.
        // DieselLocomotive.primeMover is an IPrimeMover; DieselLocomotiveDefinition.MaxHorsepower
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Engine(DieselLocomotive loco)
        {
            if (Slug.Is(loco)) return false;   // A slug of Locomotive Traction has no engine of its own: nothing to burn, stop, start or show
            if (Electric.Is(loco)) return false;   // A locomotive the Electrification mod runs as an electric: no diesel to charge, stop, start or show; its air and handling stay a locomotive's
            IPrimeMover pm = loco.primeMover;
            if (pm == null) return false;
            if (pm is DieselPrimeMover) return true;
            return loco.DefinitionInfo.Definition is DieselLocomotiveDefinition def && def.MaxHorsepower > 0;
        }

        //: a unit seen to be a slug. Its definition is learned (a delivery has no car to ask: ArrivalHook), and with the debug log on, one line the first time this car is seen.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SlugSeen(DieselLocomotive loco)
        {
            Slug.Learn(loco.DefinitionInfo.Identifier);
            if (DebugLog.On && Slug.Announce(loco)) Dbg.Slug(loco.id, loco.DefinitionInfo.Identifier, loco.primeMover is DieselPrimeMover);
        }

        // The RTB layer: whether Rex's Tool Box is among the enabled mods, by its identifier in the game's own list and
        // nothing more of it (its license forbids reading its code, and none of its types is named here). Asked once per world (the latch
        // is reset with the shut-down set). Without it nothing below runs and diesels behave as before.
        internal const string RtbId = "rex/components-enhancements";
        private static int _rtb = -1;
        private static bool RtbLoaded()
        {
            if (_rtb < 0)
            {
                bool? ask = AskRtb();
                if (ask == null) return false;   // No pack list yet: not decided (asked again next second), never latched as "no RTB"
                _rtb = ask.Value ? 1 : 0;
            }
            return _rtb == 1;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool? AskRtb()
        {
            try { return Packs.Has(RtbId); }
            catch (Exception e) { Main.WarnOnce("rtb-list", "Realistic Steam and Fuel Use: couldn't read the mod list for the RTB layer (logged once): " + PathClean.CleanText(e.Message)); return false; }   // a throw is decided (no RTB): not asked every second
        }

        // An engine somebody else shut down, read from the GAME's state only (RTB loaded, our own state saying it runs): the prime mover's
        // Running flag, which nothing in the game's own code ever clears (no caller in 0.6.2), or HasFuel false
        // with fuel in the tank right after the game's own step (the game sets HasFuel from the tank every second,
        // so only a patch of the setter leaves it false). Whether RTB uses either is only the game's to show. Such an engine burns no
        // idle fuel and the mod leaves its HasFuel alone.
        // DieselPrimeMover.Running (public bool, true at start) and Packs.Has above
        internal static bool ExternalStop(bool rtb, bool off, bool running, bool hasFuel, float fuel) => Shutdown.External(rtb, off, running, hasFuel, fuel);

        // Rex's Tool Box's own Stop, which leaves the game's Running and HasFuel true and writes the car's KeyValue key below as an Int 0
        // (read from the reviewed 1.6.59b build only: Int 0 is stopped; null, 1 or anything else is not). Read only while an assembly named
        // RexsRealisticTrucks is loaded (by name, never referenced; asked once per world, the latch reset with the shut-down set), so a stale key
        // after RTB is removed means nothing. The mod only reads the key and never writes it. Known limit: RTB itself leaves the BeeMan GP38's
        // own controller out of this; the mod does not copy that exception.
        internal const string RtbAssembly = "RexsRealisticTrucks", RtbKey = "rex.realistictrucks.diesel.running";
        private static int _rtbAsm = -1;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool AskRtbAssembly()
        {
            try
            {
                foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (string.Equals(a.GetName().Name, RtbAssembly, StringComparison.Ordinal)) return true;
            }
            catch (Exception) { }
            return false;
        }

        // Whether RTB has stopped this engine (its key an Int 0 with RTB loaded). Cheap and allocation free after the first ask of a world.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool RtbStopped(Car car)
        {
            if (_rtbAsm < 0) _rtbAsm = AskRtbAssembly() ? 1 : 0;
            if (_rtbAsm == 0) return false;
            Value v = car.KeyValueObject[RtbKey];
            return v.Type == KeyValue.Runtime.ValueType.Int && v.IntValue == 0;
        }

        internal static bool IsShut(object pm)
        {
            HashSet<object> s = _shut;
            return s.Count > 0 && s.Contains(pm);
        }

        private static void SetShut(object pm, bool off)
        {
            HashSet<object> s = _shut;
            if (s.Contains(pm) == off) return;
            var copy = new HashSet<object>(s, RefEq.Instance);
            if (off) copy.Add(pm); else copy.Remove(pm);
            _shut = copy;
        }

        // A new locomotive's record, its own method so the closure is made only on a miss (as Steam.Add)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rec Add(DieselLocomotive loco) => Steam.RecOf(loco, () => Make(loco));

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rec Make(DieselLocomotive loco)
        {
            var def = loco.DefinitionInfo.Definition as DieselLocomotiveDefinition;
            string defId = loco.DefinitionInfo.Identifier;
            string model = SmokeClass.BaseOf(defId) ?? defId;   // a Locomotive Gearing variant is its base model's engine
            var r = new Rec { MaxHp = def != null ? def.MaxHorsepower : 0, Era567 = Burn.Is567(defId),
                              GenCapLbH = Heat.GeneratorCapLbH(model), GenTankGal = Heat.TankGal(model), GenWeightRow = Heat.HasGeneratorRow(model) };   // The generator's ceiling and tank by model
            float[] table = def?.NotchRpm;
            if (table != null && table.Length == 9 && table[8] > 0f) { r.NotchRpm = table; r.TopRpm = table[8]; r.IdleRatio = table[0] / (double)table[8]; }
            return r;
        }

        //: the engine's own fuel load, read through the cached key (Steam.LoadAt, the tender's way): the game's own
        // GetLoadInfo(string, out int) builds a key string and boxes an int on every read, 64 bytes, and this runs twice a second per diesel.
        // The slot is found once per engine; an engine with no slot requiring the fuel takes the game's own search each time.
        private static float FuelOf(DieselLocomotive loco, string fuelId, out int slot)
        {
            Rec r = Steam.Find(loco);
            if (r == null) return loco.GetLoadInfo(fuelId, out slot)?.Quantity ?? 0f;
            if (!ReferenceEquals(r.FuelSeen, loco)) { r.FuelSeen = loco; r.CoalSlot = Steam.SlotFor(loco, fuelId); }
            return Steam.LoadAt(loco, fuelId, r.CoalSlot, out slot);
        }

        // Applies the saved shut-down state to the game's HasFuel at once (the game's own change step).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Apply(DieselLocomotive loco, IPrimeMover pm, bool off)
        {
            if (!(pm is DieselPrimeMover)) { ApplyOther(pm, off); return; }
            SetShut(pm, off);
            float fuel = FuelOf(loco, loco.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel", out int _);
            bool has = !off && fuel > 0.001f;
            if (pm.HasFuel == has) return;
            pm.HasFuel = has;
            Reflect.HasFuelChanged(loco);
            if (loco.air is LocomotiveAirSystem air) air.HasFuel = has;
        }

        // Another mod's prime mover (Tetz's diesel-hydraulics), through the game's IPrimeMover only. The game rewrites HasFuel
        // from the tank every second and this mod patches that setter on its own DieselPrimeMover only, so for
        // this one the stop is its Running flag, which the game's code never sets again (the dig, NOTES-G): no pull, no fuel (its own
        // FuelConsumptionRate reads 0), no rpm. Only an engine this mod stopped is started again here.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyOther(IPrimeMover pm, bool off)
        {
            if (off) { if (pm.Running) { pm.Running = false; SetShut(pm, true); } }
            else if (IsShut(pm)) { pm.Running = true; SetShut(pm, false); }
        }

        // Auto start-stop may shut it down with these orders (AutoStop.OrdersAllow: the game's own rule for orders that
        // want movement, and the planner's fuel check). AutoEngineerPersistence(KeyValueObject).Orders (public
        // struct, key "aiOrders"); Orders.Enabled (Mode != Off), MaxSpeedMph and
        // Waypoint (OrderWaypoint?); the planner's rule and fuel check;
        // an arrival keeps Waypoint mode and the speed and clears the waypoint.
        internal static bool OrdersAllowStop(DieselLocomotive loco)
        {
            var ap = new AutoEngineerPersistence(loco.KeyValueObject);
            Orders o = ap.Orders;
            int mode = o.Mode == AutoEngineerMode.Road ? 1 : o.Mode == AutoEngineerMode.Yard ? 2 : o.Mode == AutoEngineerMode.Waypoint ? 3 : 0;
            return AutoStop.OrdersAllow(mode, o.MaxSpeedMph, o.Waypoint.HasValue, ap.ManualStopDistance ?? 0f);
        }

        // The planner's stop note ("No fuel", under the planner's stop note key) on a diesel auto start-stop shut down
        // while the Auto Engineer is on at 0 mph (a stop the game's own rule allows): the fuel is fine, so the note says the
        // engine auto stopped ("Auto stop"; the Engine tab's button has the longer words). Null for any other engine or stop, so the game's
        // words stand (a shut down by hand, a really empty tank, the mod or its diesel rates off).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string StopNote(BaseLocomotive loco)
        {
            Cfg c = Cfg.Now;
            if (!(loco is DieselLocomotive d) || !c.On || !c.Diesel || Electric.Is(d)) return null;
            bool off, byAuto, autoOn;
            State.ReadDiesel(d.KeyValueObject, out off, out byAuto, out autoOn);
            return off ? (byAuto ? Text.AutoStopNote : Text.ShutNote) : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool AeOrdersOn(DieselLocomotive loco) => new AutoEngineerPersistence(loco.KeyValueObject).Orders.Enabled;

        // A diesel this mod's auto start-stop shut down with fuel in the tank: the planner's fuel check treats it as fueled (PlannerFuel), so its
        // orders stand while it waits. The contract for other mods (no reference to this dll needed): the car's key "_ashenmare.realistic-fuel-use"
        // holds a dictionary with "off" true and "by" 2 for this state (1 is a stop by hand).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool AutoStopped(BaseLocomotive loco)
        {
            Cfg c = Cfg.Now;
            if (!(loco is DieselLocomotive d) || !c.On || !c.Diesel || Electric.Is(d)) return false;
            bool off, byAuto, autoOn;
            State.ReadDiesel(d.KeyValueObject, out off, out byAuto, out autoOn);
            if (!off || !byAuto) return false;
            string fuelId = d.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel";
            int slot;
            return FuelOf(d, fuelId, out slot) > 0.001f;
        }

        // The planner's chat line "All out of fuel." (said when orders with a speed meet HasFuel false): for an
        // engine the mod shut down, the same words as the note with a full stop; null for any other engine (a really empty tank keeps the
        // game's line).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string StopSay(BaseLocomotive loco)
        {
            string n = StopNote(loco);
            return n == null ? null : n + ".";
        }

        // Once a second per diesel on every machine, after the game's own step. realDt: the hook's own interval, the real
        // second the game steps it by in PeriodicUpdate(1f).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Tick(DieselLocomotive loco, float realDt)
        {
            PlatformFuel.Sweep();   // The stand tops up the tanks of a train at a paired stop, before any tick below has read a level (host, once a second, never throws)
            HeaterCar.Sweep();   // The steam heater cars are stepped from whichever engine ticks first, even with the mod off (it lets them go): HeaterCar.Sweep, about once a real second, host only
            Cfg c = Cfg.Now;
            IPrimeMover pm = loco.primeMover;
            if (pm == null) return;
            bool own = pm is DieselPrimeMover;
            if (!Engine(loco))
            {
                // A slug is no engine here (Slug.Is): not even when it carries the game's own prime mover. The one debug line of the first sight, and its definition is learned for deliveries.
                if (Slug.Is(loco)) SlugSeen(loco);
                else if (Electric.Is(loco))
                {
                    if (IsShut(pm)) { if (own) SetShut(pm, false); else ApplyOther(pm, false); }   // A diesel this mod had shut down and Electrification then marked: its HasFuel is no longer held false by the prefix (the game's own step sets it from the tank, Electrification's from the wire), and another mod's stopped engine runs again
                    // Everything this mod had put on the diesel goes back to the game's, the way the mod-off branch below does it: the compressor's own rate (Real air
                    // pumps scaled it by RPM; an electric's compressor runs off the wire, and the game never rewrites the field), the heat, the sound and the fans. Idempotent.
                    IdleUp.Off(loco);   // a notch Idle up held goes back, as when the mod is off
                    Rec e0 = Steam.Find(loco);
                    if (e0 != null) { if (StateManager.IsHost) Steam.SetAirDiesel(loco, e0, double.NaN, false); PaxHeat.Release(e0); e0.LastT = double.NaN; e0.SoundLatch = SoundEdge.Unknown; SoundPlay.Sync(loco, e0, false); Fans.Sync(loco, e0, false, realDt); }
                }
                return;   // another mod's prime mover with no engine (a slug): not ours
            }
            if (!c.On) IdleUp.Off(loco);   // the mod switched off in this world: a held notch goes back
            if (!c.On) { if (IsShut(pm)) { if (own) SetShut(pm, false); else ApplyOther(pm, false); } Rec off0 = Steam.Find(loco); if (off0 != null) { if (StateManager.IsHost) Steam.SetAirDiesel(loco, off0, double.NaN, false); PaxHeat.Release(off0); off0.LastT = double.NaN; off0.SoundLatch = SoundEdge.Unknown; SoundPlay.Sync(loco, off0, false); Fans.Sync(loco, off0, false, realDt); } return; }   // no stale gap when it is switched on again
            Rec r = Steam.Find(loco) ?? Add(loco);
            GenTank.Sync(loco, r);   // The car's weight follows the saved tank level, on every machine
            SoundPlay.Sync(loco, r, true);   // The engine's whole sound from its set, on every machine from the saved pick
            bool host = StateManager.IsHost;
            KeyValueObject kv = loco.KeyValueObject;
            if (host) Control.Watch(loco, r);
            double now = TimeWeather.Now.TotalSeconds;
            double dt = Clock.Since(r.LastT, now);
            r.LastT = now;
            // Car.IsInBardo (public bool): a car in transit off the map keeps its periodic step
            // (bardo only hides it), so the mod charges nothing there.
            bool bardo = loco.IsInBardo;
            bool off, byAuto, autoOn;
            State.ReadDiesel(kv, out off, out byAuto, out autoOn);
            bool rtbStop = RtbStopped(loco);   // Stopped by Rex's Tool Box: no fuel, and the auto start-stop leaves it alone
            Fans.Sync(loco, r, off || rtbStop, realDt);   // The radiator fans follow the saved engine-off state (or Rex's stop), on every machine, nothing written
            bool skipStop = false;
            double skipLeft = 0;
            if (DebugLog.On && rtbStop != r.RtbOn) { r.RtbOn = rtbStop; Dbg.RtbStop(loco.id, rtbStop); }
            if (host)
            {
                bool still = Math.Abs(loco.velocity) < 0.01f;   // the game's own still test
                // The idle spell runs on the game clock (AutoStop). A touch is the game's _idleTimerLastReset changing (a control change),
                // read against the value seen last tick; it is re-read right after we stop or start, so a reset our own change causes is not a touch.
                float reset = Reflect.IdleReset(loco);
                bool modelIn = !SoundPlay.ModelOut(loco);
                bool touched = AutoStop.Touched(!float.IsNaN(r.IdleMark), reset != r.IdleMark, r.ModelIn, modelIn);   // The game resets its timer itself when a model loads; that is not a touch
                if (DebugLog.On && !touched && modelIn && !r.ModelIn && !float.IsNaN(r.IdleMark) && reset != r.IdleMark) Dbg.ModelLoadNoTouch(loco.id, off, byAuto);
                r.ModelIn = modelIn;
                // with the Auto Engineer on, its own control writes (brake, throttle, bell) reset the game's timer: they are not a touch (movement and new orders decide)
                if (touched && AeOrdersOn(loco)) touched = false;
                r.IdleMark = reset;
                double window = AutoStop.Window(Main.Settings.idleStopMinutes);
                if (off && byAuto)
                {
                    // restart: moved, touched since our stop, or this engine's auto start-stop turned off (never the game's real-time IsIdle: a stop of ours
                    // while that flag is still false would start again at once)
                    r.IdleSince = double.NaN;
                    if (!autoOn || !still || touched)
                    {
                        if (DebugLog.On) Dbg.Why = !autoOn ? "auto-off" : "touched";
                        Control.Start(loco);
                        off = false;
                        r.IdleMark = Reflect.IdleReset(loco);
                    }
                }
                else if (off) r.IdleSince = double.NaN;
                else
                {
                    bool skip = still && !touched && Clock.IsSkip(dt, realDt);
                    double since = skip && double.IsNaN(r.IdleSince) ? now - dt : r.IdleSince;   // a skip is idle time, from its start
                    bool due = AutoStop.Due(since, still, touched, now, window);
                    r.IdleSince = AutoStop.Track(since, still, touched, now);
                    if (r.IuHeld) due = false;   // an engine idling up for air is working: it is not stopped for being idle
                    // Held back while this engine's generator heats cars that need it (last second's figures; Passenger heat's own step comes later in the tick)
                    bool held = due && autoOn && !rtbStop && AutoStop.HeatHolds(Main.Settings.keepHeatingRunning, r.HeatReady && r.HeatCars > 0, r.HeatLbH, r.HeatReady && r.HeatFreeCars > 0) && OrdersAllowStop(loco);
                    r.HeatHeld = held;
                    if (held && DebugLog.On && r.HeatHeldLogged != true) { r.HeatHeldLogged = true; Dbg.StopHeld(loco.id, r.HeatCars, r.HeatLbH); }
                    if (!held) r.HeatHeldLogged = false;
                    if (due && autoOn && !rtbStop && !held && OrdersAllowStop(loco))
                    {
                        if (skip) { skipStop = true; skipLeft = AutoStop.Left(since, now - dt, window); }
                        else
                        {
                            if (DebugLog.On) Dbg.Why = "idle";
                            Control.ShutDown(loco, true);
                            off = true; byAuto = true;
                            r.IdleSince = double.NaN; r.IdleMark = Reflect.IdleReset(loco);
                        }
                    }
                }
            }
            string fuelId = loco.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel";
            int slot;
            float fuel = FuelOf(loco, fuelId, out slot);
            // An engine somebody else shut down (the RTB layer): its HasFuel is left as it was and it burns nothing
            bool ourOff = off || IsShut(pm);
            bool ext = ExternalStop(RtbLoaded(), ourOff, pm.Running, pm.HasFuel, fuel) || (rtbStop && !ourOff);   // our own shut set is never an external stop (its prefix holds HasFuel false; a client must still Apply when the host starts the engine)
            if (!ext) Apply(loco, pm, off);
            if (host) Steam.SetAirDiesel(loco, r, pm.Rpms, true);   // The compressor's rate follows the engine's RPM (Real air pumps)
            IdleUp.Tick(loco, r, pm, host, own && !off && !ext && !rtbStop && !bardo, now);   // Idle up for air: the host decides and puts the notch up, a client copies it; every one lets go on its own
            if (host)
            {
                double idle = 0, gph = 0;
                if (!own)
                {
                    // Another mod's prime mover charges its own fuel through FuelConsumptionRate (the game's step, which covers its idle
                    // and its load), so nothing is added here; the draw is only what the Engine tab reads (gal an hour)
                    float rate = pm.FuelConsumptionRate;
                    gph = !off && !bardo && !ext && pm.HasFuel && fuel > 0.001f && rate > 0f ? rate * 3600.0 : 0.0;
                }
                else if (c.Diesel && !off && !bardo && !ext && pm.HasFuel && fuel > 0.001f)
                {
                    idle = Burn.DieselIdleGph(r.MaxHp, r.Era567);
                    int ltm = ((DieselPrimeMover)pm).Simulation != null ? LtLoad.Cached(loco, now, ref r.LtMeaning, ref r.LtMeaningAt) : 0;   // 2: the engine load holds the generator's loss and the auxiliaries, 1: the loss only, 0: the game's own V x I / 746
                    gph = Burn.DieselGph(r.MaxHp, EngineLoadHp((DieselPrimeMover)pm, r, ltm), r.Era567, RpmRatio((DieselPrimeMover)pm, r), r.IdleRatio, ltm == 2);
                    double fdt = skipStop ? Math.Min(Clock.FireStep(dt), skipLeft) : Clock.FireStep(dt);
                    r.Pend.Water += (idle * fdt + (gph - idle) * Clock.WorkStep(dt)) / 3600.0;
                    if (r.Pend.Water >= Pending.DieselStep && slot >= 0)
                    {
                        fuel = (float)Math.Max(0.0, fuel - r.Pend.Water);
                        r.Pend.Water = 0;
                        loco.SetLoadInfo(slot, new CarLoadInfo(fuelId, fuel));
                    }
                }
                // Passenger heat. The steam generator runs only while the prime mover does (EMD E9 Operating Manual 1954, Section 2 art. 219: "the steam generator may be used but at least one engine should be kept in operation as long as the steam generator is in use"): an engine shut down, by hand or by auto start-stop, burns no diesel for heat and its
                // cars are served by no one (they read Unheated, as with any engine that cannot heat). Only where this mod charges the fuel (its own prime mover, Diesel fuel rates on), the engine is
                // running with fuel (the same test as the idle burn above) and the tank has some. A skip that ends in an auto stop burns the heat only for the time the engine was still running.
                bool genReady = own && c.Diesel && !off && !bardo && !ext && pm.HasFuel && fuel > 0.001f;
                // The train heat switch, the generator's tank and its ceiling (GenTank.Step), then the diesel for the steam made, for as long as the water lasted
                double heatFdt = skipStop ? Math.Min(Clock.FireStep(dt), skipLeft) : Clock.FireStep(dt);
                double heatSec = GenTank.Step(loco, r, kv, now, dt, heatFdt, genReady);
                r.HeatGalH = genReady && r.HeatReady ? Heat.GenGalPerH(r.HeatLbH) : 0.0;
                if (r.HeatGalH > 0)
                {
                    r.Pend.Water += r.HeatGalH * heatSec / 3600.0;
                    if (r.Pend.Water >= Pending.DieselStep && slot >= 0)
                    {
                        fuel = (float)Math.Max(0.0, fuel - r.Pend.Water);
                        r.Pend.Water = 0;
                        loco.SetLoadInfo(slot, new CarLoadInfo(fuelId, fuel));
                    }
                }
                PaxHeat.PublishEngine(kv, r, now);
                if (skipStop)
                {
                    if (DebugLog.On) Dbg.Why = "skip";
                    Control.ShutDown(loco, true);
                    off = true; byAuto = true;
                    r.IdleSince = double.NaN; r.IdleMark = Reflect.IdleReset(loco);
                    gph = 0;
                }
                if (off && byAuto) WatchOrders(loco, r);
                else { try { r.OrdersObserver?.Dispose(); } catch (Exception) { } r.OrdersObserver = null; }
                r.DrawFuel = gph;
                Steam.Publish(kv, r, now, 0, 0, gph, 0, 0);
            }
            // The start-up and shutdown sounds: the saved off flag, as this machine sees it, changing. The latch moves whatever the setting, so turning the
            // setting on never plays an old change; an engine seen for the first time (a world load, a join, a new car) is a baseline, never a sound.
            int edge = SoundEdge.Step(ref r.SoundLatch, off);
            if (edge != SoundEdge.None) SoundPlay.Changed(loco, r, edge, fuel > 0.001f && !bardo);
            r.Roll.Add(now, fuel, 0);
            if (DebugLog.On) Dbg.DieselMinute(loco, loco.id, r, now, host, off, byAuto, fuel, own ? LoadHp((DieselPrimeMover)pm) : double.NaN);
        }

        // The host's own Start or ShutDown (Control, on a click or from the Tick's own auto start-stop): the start or stop sound's edge is taken here, at once, and not at the next once-a-second
        // Tick. The game's own prime mover loop starts in Apply (HasFuel changes, the audio player hears it), so a start-up sound taken a second later would play over up to a second of idle loop
        // before it held it. The latch moves here, so the Tick that follows finds no edge. A client has no Control: its game's own step changes HasFuel and its Tick, run after that step, sees the edge.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SoundNow(DieselLocomotive loco)
        {
            try
            {
                if (!Cfg.Now.On || loco.primeMover == null) return;
                Rec r = Steam.Find(loco);
                if (r == null) return;   // the Tick has not seen this engine yet: its first look is a baseline, no sound
                State.ReadDiesel(loco.KeyValueObject, out bool off, out bool _, out bool _);
                float fuel = FuelOf(loco, loco.DefinitionInfo.Definition is LocomotiveDefinition ld ? ld.FuelLoadId : "rr/diesel-fuel", out int _);
                int edgeNow = SoundEdge.Step(ref r.SoundLatch, off);
                if (edgeNow != SoundEdge.None) SoundPlay.Changed(loco, r, edgeNow, fuel > 0.001f && !loco.IsInBardo);
            }
            catch (Exception e) { SoundPlay.Failed(PathClean.CleanText(e.ToString(), 2000)); }   // (the sound's own counted failure: five and the sounds are off, the engine untouched)
        }

        // The load the fuel is charged for (Burn.DieselLoadHp): the generator's MechanicalLoadHp, in gear with the throttle
        // open; the notch's AvailableHp when the prime mover has no simulation.
        private static double LoadHp(DieselPrimeMover pm)
        {
            Model.DieselSim.DieselSimulation sim = pm.Simulation;
            double mech = sim == null ? 0.0 : sim.State.PrimeMover.MechanicalLoadHp;
            return Burn.DieselLoadHp(sim != null, pm.Reverser, pm.Notch, mech, pm.AvailableHp);
        }

        // The load the fuel is charged on: the generator's electrical output (the simulation's MechanicalLoadHp, V x I / 746) over the 567's generator efficiency, the notch's hp as it is
        // when there is no simulation; any other engine's figure is as it was.
        private static double EngineLoadHp(DieselPrimeMover pm, Rec r, int ltMeaning)
        {
            double load = LoadHp(pm);
            return r.Era567 && pm.Simulation != null && ltMeaning == 0 ? Burn.Diesel567InputHp(load) : load;
        }

        // The engine's rpm over its full-throttle rpm, for the 567's auxiliary load: the prime mover's own rpm (DieselPrimeMover.Rpms, the governor's, from the simulation), else its notch's from
        // the definition's table. NaN when the definition has no table. A non-567 engine does not ask.
        private static double RpmRatio(DieselPrimeMover pm, Rec r)
        {
            if (!r.Era567 || r.TopRpm <= 0.0) return double.NaN;
            double rpm = pm.Simulation != null ? pm.Rpms : double.NaN;
            if (double.IsNaN(rpm) || rpm <= 0.0) { int n = Math.Max(0, Math.Min(8, pm.Notch)); rpm = r.NotchRpm != null ? r.NotchRpm[n] : double.NaN; }
            return rpm / r.TopRpm;
        }

        // An engine auto start-stop shut down starts again when anything writes Auto Engineer orders that it may not
        // stay stopped under (a direct write by another mod, or the planner's own). The player's and Conductor's orders
        // come through AutoEngineerPlanner.HandleCommand, where the mod starts the engine before the orders are written
        // (BeforeCommand): this observer runs after the planner's own (insertion order), so
        // it can't be first for a loop the orders start.
        private static void WatchOrders(DieselLocomotive loco, Rec r)
        {
            if (r.OrdersObserver != null) return;
            ObserveOrders(loco, r);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ObserveOrders(DieselLocomotive loco, Rec r)
        {
            r.OrdersObserver = loco.KeyValueObject.Observe("aiOrders", v =>
            {
                try
                {
                    if (!Switch.Live || !StateManager.IsHost) return;
                    bool off, byAuto, autoOn;
                    State.ReadDiesel(loco.KeyValueObject, out off, out byAuto, out autoOn);
                    if (DebugLog.On && off && byAuto && !OrdersAllowStop(loco)) Dbg.Why = "orders";
                    if (off && byAuto && !OrdersAllowStop(loco)) { Control.Start(loco); r.IdleMark = Reflect.IdleReset(loco); r.IdleSince = double.NaN; }
                }
                catch (Exception e) { Hooks.Failed("the diesel restart", e); }
            }, false);
        }

        // Host: the Auto Engineer is given orders (any player's, Conductor's): an engine auto start-stop shut down starts
        // first, so the planner, whose fuel check runs inside the orders write when the orders turn on
        // (StartCoroutine runs Loop to its first yield), finds it running.
        // AutoEngineerPlanner.HandleCommand(AutoEngineerCommand, IPlayer) is public, host only, and writes the
        // orders itself, by way of TrainController.HandleAutoEngineerCommand, which is called from
        // StateManager: every AutoEngineerOrdersHelper command reaches it through StateManager.ApplyLocal;
        // AutoEngineerCommand is a struct with Mode;
        // the planner's private BaseLocomotive _locomotive. Large: not inlined.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BeforeCommand(AutoEngineerPlanner planner, AutoEngineerMode mode)
        {
            if (mode == AutoEngineerMode.Off || !Cfg.Now.On || !StateManager.IsHost) return;
            if (!(Reflect.PlannerLoco(planner) is DieselLocomotive loco)) return;   // (steam engines: Steam.BeforeCommand)
            bool off, byAuto, autoOn;
            State.ReadDiesel(loco.KeyValueObject, out off, out byAuto, out autoOn);
            if (!off || !byAuto) return;
            if (DebugLog.On) Dbg.Why = "ae-command";
            Control.Start(loco);
            Rec r = Steam.Find(loco);
            if (r != null) { r.IdleMark = Reflect.IdleReset(loco); r.IdleSince = double.NaN; }
        }
    }
}
