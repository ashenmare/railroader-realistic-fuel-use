using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game;
using Game.Messages;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.AI;
using Model.Definition.Components;
using Model.Definition.Data;
using Model.Ops;
using Model.Physics;
using RollingStock;
using RollingStock.Steam;

namespace RealisticFuelUse
{
    // A reference-identity comparer: the tables below are keyed by game objects without calling Unity's Equals.
    internal sealed class RefEq : IEqualityComparer<object>
    {
        internal static readonly RefEq Instance = new RefEq();
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
    }

    // The pull factor of one steam engine (pressure / working pressure), read by the physics hook every tick.
    internal sealed class Factor { internal volatile float F = 1f; }

    // What the mod knows about one locomotive this session: its specs (once), the rolling average, the fuel not yet
    // written, the current draw (host) and the observers it keeps. Game-typed: reached only from NoInlining code.
    internal sealed class Rec
    {
        internal double Pmax, Grate, Hs, Te0, MaxHp;
        internal bool Era567;               // diesel: of the 567 era (Burn.Is567 on its definition id): its fuel rates are the 567's
        internal double IdleRatio = double.NaN, TopRpm;   // diesel: the idle rpm over the full-throttle rpm, and the full-throttle rpm, from the definition's notch table (the aux load follows rpm)
        internal float[] NotchRpm;
        internal int LtMeaning = -1; internal double LtMeaningAt = double.NaN;   // diesel: what Tetz's Diesel Traction says this car's engine load holds (LtLoad.Meaning), asked again every 60 game seconds
        // Fireless: the store's own most pressure (Pmax stays the engine's working one, the reducer's), whether the engine is one, and the slot's quantity as this mod last wrote or saw it
        internal bool Fireless;
        internal double Pcap, QLast = double.NaN;
        // Steam from a hot engine (Warm.cs): the receiver's switch (the saved "hs"), the steam this engine as a donor owes its balance (lb, taken as auxiliary steam at its next step),
        // the last second's give and take (lb an hour, for the Fire tab and the log), the partner's number as last written, and the why of the last stop
        internal bool ShareOn;
        internal double GiveDebt;   // Host: steam a receiver took that the donor has not paid yet (a skip: the donor stepped first, the receiver's take of the whole jump came after)
        internal double WarmBtuH, WarmDPsi;   // Host: the heat a hose put into the store this second (BTU an hour), and the psi that rose with it before the balance step (so RateU counts it)
        internal double GivePend, GiveRate, TakeRate, ShareTotal, Draft, PubShareRate, GiveUsed, PubShareAt = double.NegativeInfinity;
        internal bool Generated;   // host: the last balance step had a fire with coal and water (the donor's spare steam, Share.Spare); GiveUsed: the hose's lb an hour inside that step's draw
        internal string SharePartner = "", GivePartner = "";
        internal SteamLocomotive ShareDonor;   // the donor this receiver was last served by
        internal int ShareWhy = -1;
        // Passenger heat (PaxHeat.cs): this engine can heat now (set each second), its line pressure, the steam its cars draw (lb an hour, line loss in), the diesel an hour of its generator,
        // the cars it heats and the air they were worked at, the cars as of its last second (and the next one's, swapped), its id on their rows, and what was last written for a client
        internal bool HeatReady;
        internal bool HeatHeld, HeatHeldLogged;   // diesel, host: auto stop is held back because the generator heats cars (AutoStop.HeatHolds); and that was said in the debug log
        internal double HeatPsig, HeatLbH, HeatGalH, HeatOutF, ShownHeat = -1, ShownHeatGal = -1, ShownHeatAt = double.NegativeInfinity;
        internal int HeatCars, HeatFreeCars, HeatGen, ShownHeatCars = -1;
        // The steam generator (GenTank.cs, PaxHeat.cs): this second's ceiling in lb an hour (infinity for a boiler, whose pressure is its limit), the cars that engine's line
        // leaves short, why it heats nothing (Heat.Why*), what was last written for a client, and, for a diesel, its model's ceiling and tank (set once, every machine), the tank's level
        // in gallons (NaN: not known yet, read as full), the level last written, and the weight adjustment last applied to the car
        internal double HeatCap = double.PositiveInfinity, GenCapLbH, GenTankGal, GenGal = double.NaN, GenWritten = double.NaN, GenAppliedLb, ShownHeatCap = -1;
        internal bool HeatCutOn, Working;   // The heat is held cut for the grade (HeatCut.Step); the cylinders drew steam in the last second
        internal double HeatCutF = 1.0, HeatCutIdle;   // the factor on the heat now, and the seconds since the engine last worked
        internal int HeatShort, HeatWhy, ShownHeatShort = -1, ShownHeatWhy = -1;
        internal bool GenWeightRow;
        internal double GenCapWritten = double.NaN;   // The tank capacity as last written to the car's GenCapKey
        internal Car[] HeatServed, HeatServedNext;
        internal string HeatId;
        internal bool Dynamo, AutoSuperheat;
        internal bool PumpDraws = true;   // the air pump takes steam from the boiler (false: the engine data says airPump false, it still makes air)
        internal double HeatLogT = double.NaN;    // The game second of this heat source's last "heat" debug line (one a game minute while it serves cars)
        internal int FanLogged;                   // The fans' state last seen for the debug line (0 not seen, 1 stopped, 2 turning)
        internal int PlumeWait;                   // calls of Dead.Plume left before a model that had no whistle controller is searched again
        internal bool ChuffDead; internal object PlumeCtl;   // No working steam (HasFuel false by this mod's rule): the exhaust beats are silent (Dead); the whistle controller found for the plume
        internal bool LampsDark; internal object LampTender;   // The engine's dynamo does not run, so its electric lamps are dark (Lamps), and the tender car they cover
        internal SteamEngine[] Engines;
        internal Factor Factor;
        internal readonly Rolling Roll = new Rolling();
        internal readonly ChargeWatch Fill = new ChargeWatch();   // A fireless engine: the slot being filled from outside (the charging point), every machine
        internal readonly Pending Pend = new Pending();
        internal double LastT = double.NaN;
        internal double DrawCoal, DrawWater, DrawFuel;          // host: this second's draw, per hour
        internal double ShownCoal = -1, ShownWater = -1, ShownFuel = -1, ShownAt = double.NegativeInfinity;
        internal LocomotiveAirSystem Air;
        internal float AirRate = float.NaN;                      // the game's own compressorRate, put back when done
        internal bool PumpAsked, PumpHas;                        // The engine's pumps (Burn.Pump.TryFit), asked once
        internal Burn.Pump.Fit Pump;
        internal float PumpIdleRpm = float.NaN, PumpTopRpm = float.NaN;   // a diesel's idle and top notch RPM (its definition's notchRpm), read with the fit
        internal double PfNow = double.NaN;                      // The boiler's pressure fraction as of the last once-a-second step, p over Pmax held to 0..1 (Api.PressureFraction)
        internal IDisposable RequestObserver, OrdersObserver;
        internal double IdleSince = double.NaN;   // diesel, host: the game second its idle spell began (AutoStop.Track); NaN while off or unknown
        internal float IdleMark = float.NaN;      // diesel, host: the game's _idleTimerLastReset as last seen; NaN until first seen; re-read after our own stop and start
        internal bool IuHeld;                     // diesel: idle up holds its notch (IdleUp); the look's run of the same answer, the game second the Auto Engineer last left Stopped, and the game second the hold began
        internal int IuArm;
        internal string IuAeBy, IuSkipWhy;   // how the Auto Engineer's latch was set (loop-end, no-engineer); the last why logged by idle-up-skip
        internal double IuSkipFor = double.NaN, IuSkipAt = double.NegativeInfinity;
        internal double IuAeAt = double.NegativeInfinity, IuStartAt = double.NegativeInfinity, IuSince;
        internal bool ModelIn;                    // diesel, host: the engine's model was loaded at the last tick (the tick that first finds it loaded is not a touch, AutoStop.Touched)
        internal int[] EngineIdx;                // each Engines entry's engine set index (BaseLocomotive.DriverWheelStates)
        internal double DrawSteam, DrawMaking;   // host: steam used and made now, per hour
        internal double ShownSteam = -1, ShownMaking = -1;
        internal bool CocksOpen;                 // host: the cylinder cocks as last seen
        internal double CocksClosedAt = double.NaN, Condensate;
        internal float HornV;                    // host: the horn value since HornT (game seconds); HornAcc: horn-seconds since the last tick
        internal double HornT = double.NaN, HornAcc;
        internal IDisposable HornObserver;
        // The heat balance
        internal Boiler B;                       // the boiler's numbers (Make)
        internal BoilerState S;                  // host: the boiler now
        internal bool Known;                     // host: S read from the save this session
        internal double RateU;                   // host: psi an hour the pressure moves at, averaged (Balance.Smooth)
        internal BalanceOut Last;                // host: the last step's rates
        internal EtaAvg Eta;                     // Host: the net heat and the hose's heat averaged for the time to move and to full (EtaAvg)
        internal double Pull = 1.0;              // host: the share of the pull the steam on hand allows (1 - Last.Short), 1 with fire states off
        internal double Ihp, SteamRate;          // host: indicated hp now, and the steam per ihp-hour chosen for it
        internal double PubP = double.NaN, PubAt, PubU, PubT;   // host: the boiler as last written
        internal double PubM = double.NaN;   // the coal on the grate as last written (lb a sq ft)
        // The steam smoke (every machine; SteamSmokeHooks.Feed sets them once a second, the chuff controller's postfix reads them): whether the fire is
        // read at all (fire states on), the mode, the coal burned a sq ft of grate an hour, the pressure share, the coal burned not yet a firing (the
        // fireman fires as the coal goes), the game seconds since the last firing (NaN: none yet), the puff left at the real time it was last set, and
        // the first-sight and case marks for the debug log
        internal bool SmokeOn, SmokeSeen;
        internal bool Stoker;      // Stoker-fed (Steam.StokerFed: engines.json's firing word, a switcher's notation, the weight on the drivers): no firings counted, so no firing puff and no firebox door
        internal string FiringWhy;   // which of the three decided (setting, switcher, weight), for the debug line
        internal int SmokeFired;   // the firings counted this session (the gate reads it)
        internal int SmokeKind = -1, SmokeCase = -1;
        internal float SmokeBurn, SmokePf = 1f, SmokeFresh;
        internal double SmokeOwed, SmokeGap = double.NaN, SmokeFreshT, SmokeCaseT;
        internal float EaseVd, EaseWhite = 1f, EaseRate = 1f, EaseSize = 1f;   // the plume as shown (PlumeEase): the raise of the effort the curves are read at, the grey, the rate and size factors
        internal double EaseT = double.NaN;   // the real time they were last eased (NaN: none yet)
        internal FireMode PubMode; internal int PubPace, PubN; internal bool PubLit, ForceWrite, PubBed, PubCarry;   // PubN: an Out bed's "N% left" step as last written (0 for none)
        internal bool CanMove = true;            // host: can start its train (Move); decided at a stand
        internal Tuning TuneSeen;                // the settings' numbers r.B was last worked with (Steam.Fresh)
        internal bool Express;                   // an Express engine (this mod's own table and SuperHook's sizes): its pull table; its boiler is the plain one unless the row gives a steam figure (OwnSeen)
        internal bool OwnBoiler, OwnSeen;        // an Express engine whose row gives its own steam figure, and whether r.B was last worked as that boiler (Steam.Fresh, as SuperSeen)
        internal bool Modern, SuperSeen;         // a modern engine (this mod's own table and SuperHook's sizes), and whether r.B was last worked as the modern boiler (Steam.Fresh)
        internal string GrateFrom;               // where the grate came from: "data", "evaporative" or "total" (Burn.GrateFor)
        // The booster (BoosterHook): whether this engine may have one (set once), cut in at the last physics step and whether there was a last step (every machine), its size, the load
        // on its axle and its limit (lb, set once), and the pull it added at the last step (lb); both sizes are the shipped table's
        internal bool BoostCan, BoostIn, BoostKnown;
        internal double BoostLb, BoostAxle, BoostLimit, BoostPull;
        internal double Need = Move.MaxNeed, TeStart, Tons, Grade, ConsistAt = double.NegativeInfinity;
        internal string DefId;
        // The slack-aware start: the consist as the walk found it, the starting resistance it asks (lb), the group's pull at
        // full pressure and at the pressures it has now (lb; NaN before the first walk), and this engine's working partners (its
        // multiple-unit group: steam and diesel) with each one's rated pull
        internal Consist Load;
        internal double StartFlatLb, GravityLb, GroupTe, GroupTeNow = double.NaN;   // StartFlatLb: the need to start with no grade (Move keeps the graded one, along the move); GravityLb: the consist's summed gravity force in this engine's frame (lb), for the gentle start's signed grade
        internal int SlackSeen = -1;
        internal readonly List<BaseLocomotive> Partners = new List<BaseLocomotive>();
        internal readonly List<double> PartnerTe = new List<double>();
        // Hook Up (host): the multiple-unit source this engine follows (the walk's), its Auto Engineer orders on (an observer
        // of the game's own key), the record whose drop-down this engine works to (itself as the Auto Engineer's engine, or its
        // multiple-unit lead's; null: the game's own cutoff), the drop-down, the economical cutoff at its pressure, the most-pull
        // reverser per half mph (made once), and a gentle start's clock
        internal BaseLocomotive MuLead;
        internal bool AeOn;
        internal string AeMode;                  // host: the Auto Engineer's mode name while its orders are on (for the debug log), else null
        internal bool AeFwd = true;              // host: the Auto Engineer's order is forward (Orders.Forward), kept with AeOn by the orders' observer
        internal int Dir, DirSrc;                // host: the way the coming move goes in this engine's frame (+1, -1, 0 unknown) and where that came from (Steam.Direction)
        internal double AlongLb, OwnGravity;       // host: the train's gravity along the move in lb (negative helps), and the engine's own share of GravityLb as last read
        internal bool WasMoving;                 // host: the last second was a moving one (the train is walked again at the stand)
        internal double AlongPct = double.NaN;   // host: the grade along that move the need was worked with (Move.Along)
        internal IDisposable AeObserver;
        internal Rec HookLead;
        internal HookState Hook;
        internal double Crun = HookUp.CRun(120.0);
        internal float[] MostPull;
        internal double StartT = double.NaN, StartLast = double.NegativeInfinity;
        // The injector trick (host): the water borrowed as last written, and whether any was
        internal double PubB; internal bool PubGb;
        // The fuel car the slots were found on, and its coal and water slots (-1: none requires it)
        // The firebox door (host; FireboxDoor.Step): the door's property key and where it was found (null: none), the definition looked at once, the model it was looked for on, whether
        // WE opened it (in memory only: a door found open is never ours) and the real time of the last firing that kept it open
        internal string DoorKey, DoorSrc, DoorDefKey; internal bool DoorDefLooked, DoorUp; internal object DoorBody; internal double DoorAt;
        // The firebox glow (every machine; FireGlow.Step): the controllers found on the model and the body they were found on, whether the glow is the mod's now, the last factors written
        // (colour, light, flicker; NaN: none yet or the game wrote its own since), the state last logged, and the real time of the last firing
        internal object GlowSet, GlowBody; internal bool GlowOn, GlowLooked; internal float GlowC = float.NaN, GlowL = float.NaN, GlowS = float.NaN; internal int GlowCase = -1; internal double GlowFlareT = double.NegativeInfinity;
        // The superheated upkeep's debug line is written once per engine and kind (repair) in each debug log
        internal int UpkeepRepairGen = -1;   // the debug log's generation (Main.DebugGen) each was last written in
        internal int SoundLatch; internal object SoundHandle;   // Start-up and shutdown sounds (SoundEdge's latch; the playing source, SoundPlay)
        internal object HoldPlayer; internal double HoldUntil;   // The prime mover player turned off while the start-up sound plays (SoundPlay.HoldLoop), and the real time it is let go
        internal double FanShare = 1.0; internal object FanSet, FanBody, FanLoco; internal bool FanLooked, FanSeeded, FanTouched;   // The radiator fans' share of their own speed, the animators found on the loaded model and the model they were found on (Fans)
        internal object SwapPlayer, SwapOrig, SwapProf, SwapSkip; internal float SwapVol = float.NaN;   // The engine sound: the locomotive's prime mover audio player, the profile it had, the set's profile the mod put there, a player left alone, the volume applied (SoundPlay.Sync)
        internal bool RtbOn; internal Car FuelSeen; internal int CoalSlot = -1, WaterSlot = -1;
        // Cylinders: the per-set counts the data asks for (null: the game's two, nothing written) and each engine's own count before the mod wrote one (null: nothing written now)
        internal int[] Cyl, CylWas;
        // Weight on the drivers: the DEFINITION's figure for the main engine (the stoker rule keeps reading the definition, never the live one), the live figure last written (NaN: none),
        // the share of the burned fuel that rode on the drivers (NaN: not worked out), the data's own share (NaN: none), the full coal and water in lb, and each one's lb a unit
        internal float WodDef = float.NaN, WodSet = float.NaN, WodLogged = float.NaN;
        internal double WodShare = double.NaN, ShareSpec = double.NaN, FullLb = double.NaN;
        internal float CoalPer, WaterPer;
        internal bool WodOn;
        // Oil firing: lb of coal as fired that one unit (a gallon) of the fuel stands for (Oil.CePerGal); 0 for coal, the game's own fuel. The whole model works in lb of coal as fired and
        // the tender is read and charged in the fuel's own units at the one boundary in Tick.
        internal double OilCe;
        // The 1916 rule (host): the engine itself (to put its regulator back), the speed its pull fades by (the main
        // engine's MaximumSpeedMph), superheated as last read, the low-speed floor's state (Rule.Low), whether the mod has the
        // engine's regulator field off the throttle property now (Steam.Trim; put back by Steam.Untrim), and the throttle
        // cost factor of the last charged second (Rule.Throttle; 1: none)
        internal SteamLocomotive Loco;
        internal float MaxMph = 75f;
        internal bool Sh, Low = true, Trimmed;
        // Wake up (host): the ready-by game second (NaN: none; the saved "wk"), why the last one didn't light the fire (the saved
        // "wkn", House.Lack), and what this second's tender lacks for a light-up (set by Tick before the step)
        internal double Wake = double.NaN;
        internal int WakeLack, WakeFuel;
        internal bool WakeDaily;   // the ready-by repeats every day (the saved "wkd")
        // An engine that arrives (host; ArrivalHook): the game second of the order that made it, from its saved data (NaN: not an arrival); used up on its first tick out of the bardo
        internal double ArriveMark = double.NaN;
        // round 4 (host, this session only, never saved): the ready-by of a wake up that was dropped because its time had already
        // passed (House.Stale), for the Engine House row's note; a new or canceled wake up clears it. Not a number: none.
        internal double Missed = double.NaN;
        // The underblown whistle (every machine): the share of the cord's pull the whistle gets at the boiler's pressure
        // (Burn.WhistleShare, set by each second's Tick from the pressure this machine has for the engine: the host's own, a
        // client's from the host's writes; 1 until a Tick has set it, and with fire states or the mod off), the cord as the game
        // last set it and what the mod passed on to the whistle for it (Steam.Blow)
        internal float Blow = 1f, Cord, CordSent;
        // round 5, the pitch apart from the loudness (every machine): how flat the boiler's pressure makes the whistle, in cents
        // (Burn.WhistleCents, set with Blow; 0 until a Tick has set it, and with fire states or the mod off); the figure in
        // force since the cord was last pulled (kept while it is held and through the tail after it is let go, like the share);
        // where the glide toward that is now, the frequency ratio of that, and the clock's reading at the glide's last move
        // (0: at rest); and the whistle player the engine's cord last drove (Steam.Voice)
        internal float Flat, CordFlat, Glide, Ratio = 1f;
        internal long GlideAt;
        internal object Player;
        internal bool Compound;                  // A compound engine (the definition's articulation type or engines.json): its work uses CompoundSteam of the simple rate
        internal double Throttle = 1.0;
        internal DbgRec Trace;                   // the debug log's baselines for this engine (Dbg); null until the log has seen it
    }

    internal static class Steam
    {
        internal static Func<Rec, double> HeatCutForce = null;   // the gate's seam (CutRows.cs): the heat cut factor of an engine, NaN for the pressure's own
        private static ConditionalWeakTable<BaseLocomotive, Rec> _recs = new ConditionalWeakTable<BaseLocomotive, Rec>();
        // round 5: the whistle player of each steam engine whose cord has been pulled, to its record (Voice)
        private static ConditionalWeakTable<object, Rec> _players = new ConditionalWeakTable<object, Rec>();
        private static readonly List<Rec> _all = new List<Rec>();
        // copy on write: the physics hook reads it without a lock
        private static volatile Dictionary<object, Factor> _factors = new Dictionary<object, Factor>(RefEq.Instance);
        private const double PublishEvery = 10.0;   // game seconds between writes of the draw for clients, at most

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Reset()
        {
            Restore();
            _recs = new ConditionalWeakTable<BaseLocomotive, Rec>();
            lock (_all) _all.Clear();
        }

        // A copy of every record this session made (Fans.RestoreAll walks it).
        internal static Rec[] AllRecs() { lock (_all) return _all.ToArray(); }

        // The game's own values back: every pump rate, every pull factor 1, every observer gone.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Restore()
        {
            _factors = new Dictionary<object, Factor>(RefEq.Instance);
            InTable = 0;
            Rec[] all;
            lock (_all) all = _all.ToArray();
            foreach (Rec r in all)
            {
                try { if (r.Factor != null) r.Factor.F = 1f; } catch (Exception) { }
                try { if ((object)r.Air != null && !float.IsNaN(r.AirRate)) r.Air.compressorRate = r.AirRate; } catch (Exception) { }   // a plain field: put back even on a destroyed car's object
                try { r.RequestObserver?.Dispose(); } catch (Exception) { }
                try { r.OrdersObserver?.Dispose(); } catch (Exception) { }
                try { r.HornObserver?.Dispose(); } catch (Exception) { }
                try { r.AeObserver?.Dispose(); } catch (Exception) { }
                try { if (r.Trimmed && (object)r.Loco != null) Untrim(r.Loco, r); } catch (Exception) { }   // the regulator back on the throttle property
                try { if (r.GlowOn && (object)r.Loco != null) FireGlow.Release(r.Loco, r); } catch (Exception) { }   // a firebox glow this session changed is the game's own again
                try { if (r.DoorUp && (object)r.Loco != null) FireboxDoor.Release(r.Loco, r); } catch (Exception) { }   // a firebox door this session opened is shut (world leave, mod unload, stand-down)
                try { GameBack(r); } catch (Exception) { }   // The game's own cylinder count and weight on the drivers
                r.RequestObserver = r.OrdersObserver = r.HornObserver = r.AeObserver = null;
                r.AeOn = false; r.HookLead = null; r.Hook = default(HookState); r.MuLead = null; r.Partners.Clear(); r.PartnerTe.Clear();
                r.Trimmed = false; r.Low = true; r.Throttle = 1.0;
                r.HornT = double.NaN; r.HornAcc = 0; r.HornV = 0f;
                r.Blow = 1f; r.Cord = 0f; r.CordSent = 0f;   // the game's own whistle again
                r.Flat = 0f; r.CordFlat = 0f; r.Glide = 0f; r.Ratio = 1f; r.GlideAt = 0; r.Player = null;   // and its own pitch
            }
            Underblown = 0;
            Flats = 0;
            _players = new ConditionalWeakTable<object, Rec>();
        }

        internal static float FactorOf(SteamEngine e)
        {
            Dictionary<object, Factor> map = _factors;
            if (map.Count == 0 || (object)e == null) return 1f;
            Factor f;
            return map.TryGetValue(e, out f) ? f.F : 1f;
        }

        internal static Rec Find(BaseLocomotive loco)
        {
            Rec r;
            return _recs.TryGetValue(loco, out r) ? Fresh(r) : null;
        }

        // The boiler's constants follow the settings in force (a change reaches every engine the next time it is looked at).
        private static Rec Fresh(Rec r)
        {
            Tuning t = Cfg.Now.Tune;
            if (r.B != null && !ReferenceEquals(r.TuneSeen, t)) { r.B.Retune(t); r.TuneSeen = t; }   // a diesel's record has no boiler
            if (r.Modern && r.B != null)
            {
                bool sp = SuperHook.Live;   // the modern boiler follows the switch (the host's value on a client) and the rule's stand-down
                if (sp != r.SuperSeen) { r.B.Modernize(sp, r.B.Fwh, r.B.SteamOwn); r.SuperSeen = sp; }
            }
            else if (r.OwnBoiler && r.B != null)
            {
                bool sp = SuperHook.Live;   // an Express engine's own boiler follows the same switch and stand-down
                if (sp != r.OwnSeen) { r.B.Expressify(sp, r.B.Fwh, r.B.SteamOwn); r.OwnSeen = sp; }
            }
            return r;
        }

        internal static Rec RecOf(BaseLocomotive loco, Func<Rec> make)
        {
            Rec r;
            if (_recs.TryGetValue(loco, out r)) return Fresh(r);
            r = make();
            _recs.Add(loco, r);
            lock (_all) _all.Add(r);
            return r;
        }

        // A new locomotive's record. Its own method so the closure over `loco` is made only here, on a miss: a lambda that captures
        // a parameter is allocated when its method is entered, and Tick, Look and RecFor run every second.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rec Add(SteamLocomotive loco) => RecOf(loco, () => Make(loco));

        // The specs, once per locomotive per session, from the game's own engine sets and definition.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rec Make(SteamLocomotive loco)
        {
            var engines = new List<SteamEngine> { loco.engine };
            var idx = new List<int> { 0 };
            // an articulated's extra set j is the game's engine set j + 1
            if (loco is ArticulatedSteamLocomotive art && art.AdditionalEngineSets != null)
                for (int j = 0; j < art.AdditionalEngineSets.Count; j++)
                {
                    SteamEngineSet set = art.AdditionalEngineSets[j];
                    if (set != null && (object)set.Engine != null) { engines.Add(set.Engine); idx.Add(j + 1); }
                }
            var r = new Rec { Engines = engines.ToArray(), EngineIdx = idx.ToArray(), Pmax = loco.engine.maximumBoilerPressure, Loco = loco, MaxMph = loco.engine.MaximumSpeedMph };
            EngineSpec spec = EngineData.For(loco.DefinitionInfo?.Identifier, out string source);
            // The data's cylinder count goes to the game's field first, so everything read below (the starting pull, the grate estimate) is the engine's own
            r.Cyl = spec.Cyl; r.ShareSpec = spec.Share; r.WodDef = loco.LocoDefinition.WeightOnDrivers;
            CylApply(r);
            double te0 = 0, swept = 0;
            for (int i = 0; i < r.Engines.Length; i++)
            {
                SteamEngine e = r.Engines[i];
                te0 += Burn.Te0(e.pistonDiameterInches, e.pistonStrokeInches, e.maximumBoilerPressure, e.driverDiameterInches, e.numberOfCylinders);
                swept += Burn.SweptCuFt(e.pistonDiameterInches, e.pistonStrokeInches, e.maximumBoilerPressure, r.Pmax, e.numberOfCylinders);
            }
            SteamLocomotiveDefinition def = loco.LocoDefinition;
            r.Te0 = te0;
            r.Hs = Burn.HsOrEstimate(def.TotalHeatingSurface, te0);
            // the grate: the data's own, else the estimate from the data's evaporating surface (the definition's total holds the superheater too), else from that total
            r.Grate = Burn.GrateFor(spec.Grate, spec.Hs, te0, def.TotalHeatingSurface, swept, r.Pmax, GrateSuper(spec, def, loco.DefinitionInfo?.Metadata?.Name, loco.DefinitionInfo?.Metadata?.Description), out r.GrateFrom);
            // The boiler's numbers, the player's engines.json and the shipped table over the estimates (EngineData), and
            // the starting pull the move check weighs (every engine set's own at 0 mph and full pressure)
            r.DefId = loco.DefinitionInfo?.Identifier;
            r.OilCe = Oil.CePerGal(def.FuelLoadId, double.IsNaN(spec.Eff) ? Oil.Efficiency : spec.Eff);   // FuelLoadId is the game's "rr/coal" unless this mod's oil postfix answers (FuelOil)
            r.Stoker = StokerFed(loco, out r.FiringWhy) || r.OilCe > 0;   // an oil burner is never fired by hand   // (the weight): the DEFINITION's figure (DefinitionWod), the game's AdhesiveWeight before; the live one now follows the tanks
            if (spec.Hs > 0) r.Hs = spec.Hs;
            if (spec.Grate > 0) r.Grate = spec.Grate;
            r.Compound = IsCompound(spec, def);
            r.TuneSeen = Cfg.Now.Tune;
            r.Fireless = FuelOil.IsFireless(def);   // 
            if (r.Fireless) r.Stoker = true;         // no fire to hand-fire: no firings for the smoke, the firebox door or the glow
            if (!r.Fireless && spec.Fireless == true) Main.WarnOnce("fireless-slot-" + r.DefId, "Realistic Steam and Fuel Use: " + PathClean.CleanText(r.DefId ?? "an engine") + " is marked fireless in the engine data but " + FuelOil.FirelessProblem(def) + ", so it runs as a plain steam engine.");
            if (r.Fireless)
            {
                r.B = Fireless.Make(spec, r.TuneSeen);
                r.Pcap = r.B.Pw;
                r.B.Source = source;
                r.S = Fireless.Full(r.B);
            }
            else
            {
                r.B = Boiler.Make(r.Hs, r.Grate, r.Pmax, spec.Water, spec.Steel, spec.Ua, r.TuneSeen, r.OilCe > 0);
                r.B.Source = source;
                // A modern engine (this mod's own table, SuperHook) gets the modern boiler while the rule is in force (Fresh follows the switch)
                r.Modern = spec.Modern == true && SuperHook.Find(loco.engine.pistonDiameterInches, loco.engine.pistonStrokeInches, loco.engine.driverDiameterInches, loco.engine.heatingSurfaceShare) != null;
                r.SuperSeen = r.Modern && SuperHook.Live;
                r.Express = !r.Modern && spec.Express == true && spec.Modern != true && SuperHook.Find(loco.engine.pistonDiameterInches, loco.engine.pistonStrokeInches, loco.engine.driverDiameterInches, loco.engine.heatingSurfaceShare) != null;
                if (r.SuperSeen) r.B.Modernize(true, spec.Fwh == true, spec.SteamLbH);
                r.B.Fwh = spec.Fwh == true; r.B.SteamOwn = spec.SteamLbH;
                r.OwnBoiler = r.Express && spec.SteamLbH > 0;   // the oil twin too: SuperHook gives it the same pull
                r.OwnSeen = r.OwnBoiler && SuperHook.Live;
                if (r.OwnSeen) r.B.Expressify(true, spec.Fwh == true, spec.SteamLbH);
                r.S = BoilerState.Vanilla(r.B);
            }
            foreach (SteamEngine e in engines) r.TeStart += e.MaximumTractiveEffort;
            r.GroupTe = r.TeStart;
            // Hook Up's most-pull reverser per half mph, at the speed the game fades the main set's pull by (the main
            // engine's MaximumSpeedMph, as and SteamEngine.CalculateTractiveEffort read it)
            r.MostPull = HookUp.MostPullTable(loco.engine.MaximumSpeedMph);
            bool dynInModel = false;
            foreach (DynamoComponent unused in def.ComponentsOfType<DynamoComponent>()) { dynInModel = true; break; }
            r.Dynamo = Burn.DynamoOn(dynInModel, spec.Dynamo);   // data dynamo false: no steam for it and its lamps stay as the game draws them (a battery); Burn.LampsDark reads r.Dynamo
            r.PumpDraws = Burn.PumpDraws(spec.AirPump);
            if (DebugLog.On) Dbg.Aux(loco.id, r.PumpDraws, r.Dynamo, dynInModel);
            // engines.json (over a shipped table's), then the detection below; the shop's fitting adds one (Fitted)
            r.AutoSuperheat = DefaultSuperheat(spec, def, loco.DefinitionInfo.Metadata?.Name, loco.DefinitionInfo.Metadata?.Description);   // what the definition says; a shop-fitted superheater (Fitted) is the car's own
            r.Factor = new Factor();
            BoosterHook.Setup(loco, r, spec);   // whether a booster may be bought for it, its size and its axle's limit
            if (DebugLog.On) PistonLines(loco, r);
            if (DebugLog.On) BoilerLines(loco, r, te0, swept, def.TotalHeatingSurface, spec.Hs);
            return r;
        }

        // The debug line of each engine's piston speed curve (PistonHook.Describe), once, when the record is made
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PistonLines(SteamLocomotive loco, Rec r)
        {
            try
            {
                for (int i = 0; i < r.Engines.Length; i++)
                {
                    SteamEngine e = r.Engines[i];
                    PistonHook.Describe(loco.id, e.pistonDiameterInches, e.pistonStrokeInches, e.driverDiameterInches, r.EngineIdx[i]);
                }
            }
            catch (Exception) { }
        }

        // The debug lines of the boiler's grate (every steam engine) and of a modern engine's pull and boiler (SuperHook.Describe), once, when the record is made
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void BoilerLines(SteamLocomotive loco, Rec r, double te0, double swept, double totalHs, double dataHs)
        {
            try
            {
                if (DebugLog.On) Dbg.Grate(loco.id, r.Grate, r.GrateFrom, te0, swept, r.Pmax, r.GrateFrom == "evaporative" ? dataHs : totalHs, r.B != null ? r.B.SteamMax : double.NaN, r.B != null && r.B.Mod, Burn.GameGrate(loco.engine.MaximumTractiveEffort));
                SteamEngine e = loco.engine;
                SuperHook.Describe(loco.id, e.pistonDiameterInches, e.pistonStrokeInches, e.driverDiameterInches, e.heatingSurfaceShare, 0);
            }
            catch (Exception) { }
        }

        // Whether the engine is a compound: engines.json's "compound" when it gives one, else the game's own word for an articulated, the
        // definition's ArticulationType (the Virginian pack sets Compound; the GN M-2 pack is Simple). Never from a name. Designs and the
        // purchase window don't use it (it changes the steam an engine's work is charged, not its boiler).
        // ArticulatedSteamLocomotiveDefinition.ArticulationType (public; enum
        // ArticulationType Simple 0 / Compound 1, ArticulationType.cs); the game's own use: FuelConsumptionMultiplier.
        internal static bool IsCompound(EngineSpec spec, ObjectDefinition def) =>
            spec.Cp.HasValue ? spec.Cp.Value : def is ArticulatedSteamLocomotiveDefinition art && art.ArticulationType == ArticulationType.Compound;

        // A pack's definition data that says superheated: a component whose type is named ...ArticulatedSteamEngine...
        // (today l42a, l50 and gn-m2l carry one) with a bool field isSuperheated, read as data by FieldInfo; no getter or
        // other code of the pack's is called. Add each new known field here, the same way.
        private static readonly string[] SuperheatFields = { "isSuperheated", "IsSuperheated", "<isSuperheated>k__BackingField", "<IsSuperheated>k__BackingField" };

        // The Fire tab's default for a design (the player's switch comes on top, per car): engines.json or the shipped table, then
        // the definition's own data, then the word in its name or description. The purchase window and the feed's designs read it too.
        // Whether the engine is stoker-fed: the player's firing word in engines.json, else a switcher (the Whyte notation in the definition's description) is hand-fired, else the weight on the drivers
        // (SteamSmokeModel.Fed). The Fire tab's Firing row and the smoke read it the same way.
        // The weight on the drivers the DEFINITION gives, the figure the stoker rule reads (the game's AdhesiveWeight follows the tanks now, so a rule on it
        // would flip as they drain): the main set's, which the game copies to the engine, plus an articulated's other sets'
        // definition figures, summed by the game. 
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float DefinitionWod(SteamLocomotive loco)
        {
            float w = loco.LocoDefinition.WeightOnDrivers;
            if (loco is ArticulatedSteamLocomotive art && art.AdditionalEngineSets != null)
                foreach (SteamEngineSet set in art.AdditionalEngineSets) if (set != null) w += set.WeightOnDrivers;   // the game's own sum: each set's DEFINITION figure
            return w;
        }

        // The engine sets' cylinder counts from the data (Rec.Cyl, Burn.CylOf), written to the game's field, with the engine's own maximum pull worked again (the game works it
        // once, at setup, with its two: SteamEngine.UpdateMaximumTractiveEffort). Each engine's own count is kept to put back. An engine the data does not name is not touched.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CylApply(Rec r)
        {
            if (r.Cyl == null || r.CylWas != null) return;
            int[] was = null;
            for (int i = 0; i < r.Engines.Length; i++)
            {
                SteamEngine e = r.Engines[i];
                int want = Burn.CylOf(r.Cyl, r.EngineIdx[i]);
                if (e.numberOfCylinders == want) continue;
                if (was == null) { was = new int[r.Engines.Length]; for (int k = 0; k < was.Length; k++) was[k] = r.Engines[k].numberOfCylinders; }
                e.numberOfCylinders = want;
                e.UpdateMaximumTractiveEffort();
            }
            r.CylWas = was;
            if (DebugLog.On && was != null) Dbg.Cylinders(r.Loco, r.Engines, was);
        }

        // The game's own count, and weight on the drivers, back (world leave, mod unload, the mod stood down).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GameBack(Rec r)
        {
            if (r.CylWas != null)
            {
                int[] was = r.CylWas; r.CylWas = null;
                for (int i = 0; i < r.Engines.Length && i < was.Length; i++)
                    if (r.Engines[i].numberOfCylinders != was[i]) { r.Engines[i].numberOfCylinders = was[i]; r.Engines[i].UpdateMaximumTractiveEffort(); }
            }
            if (r.WodOn && (object)r.Loco != null) WodPut(r.Loco, r.WodDef);
            r.WodOn = false; r.WodSet = float.NaN; r.WodLogged = float.NaN;
        }

        //// Write the weight on the drivers where the game reads it. Its own physics reads the engine's field, and so do the plant builder and
        // the track wear, but the wheel slip reads a copy made once at setup (BaseLocomotive.InitializeDriverWheelStates into
        // DriverWheelState.AdhesiveWeight, used), so both are written; the main set only (an articulated's other sets read their definitions).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WodPut(SteamLocomotive loco, float w)
        {
            loco.engine.weightOnDrivers = w;
            DriverWheelState[] ws = Reflect.Wheels(loco);
            if (ws != null && ws.Length > 0) ws[0].AdhesiveWeight = w;
        }

        // Once a second where the fuel is known: the weight on the drivers from what is on board (Burn.Wod). No allocation. `coal` and `water` are the loads' quantities.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WodStep(SteamLocomotive loco, Rec r, float coal, float water)
        {
            if (float.IsNaN(r.WodDef) || !(r.WodShare > 0) || !(r.FullLb > 0))
            {
                if (r.WodOn) { WodPut(loco, r.WodDef); r.WodOn = false; r.WodSet = float.NaN; }
                return;
            }
            float w = (float)Burn.Wod(r.WodDef, r.FullLb, coal * r.CoalPer + water * r.WaterPer, r.WodShare);
            if (r.WodOn && w == r.WodSet) return;
            WodPut(loco, w);
            r.WodOn = true; r.WodSet = w;
            if (DebugLog.On && !(Math.Abs(w - r.WodLogged) < 1000f)) { r.WodLogged = w; Dbg.Grip(loco, w, r.WodDef, r.WodShare, coal * r.CoalPer + water * r.WaterPer, r.FullLb); }
        }

        // The fuel car's loads in pounds (once per fuel car): what a unit of coal and of water weighs (the game's own Load.Pounds), and the pounds of both when the slots are full (the game's own CalculateMaximumCapacity); the share
        // of what burns off that rode on the drivers: the data's own, else by the axles for an engine that carries its fuel itself (Burn.DefaultShare; an articulated's 0 unless the data says).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WodFuel(SteamLocomotive loco, Rec r, Car fuel, string coalId)
        {
            r.FullLb = double.NaN; r.CoalPer = r.WaterPer = 0f; r.WodShare = double.NaN;
            if (r.Fireless) return;   // A fireless engine's tank weighs about the same charged or spent; the weight on the drivers is the definition's
            Model.Ops.Definition.Load coal = Model.Ops.Definition.CarLoadLibrary.GetLoad(coalId), water = Model.Ops.Definition.CarLoadLibrary.GetLoad("rr/water");
            List<LoadSlot> slots = fuel.Definition.LoadSlots;
            if (coal != null && water != null && slots != null && r.CoalSlot >= 0 && r.WaterSlot >= 0 && r.CoalSlot < slots.Count && r.WaterSlot < slots.Count)
            {
                r.CoalPer = coal.Pounds(1f); r.WaterPer = water.Pounds(1f);
                r.FullLb = coal.Pounds(slots[r.CoalSlot].CalculateMaximumCapacity(coalId, fuel)) + water.Pounds(slots[r.WaterSlot].CalculateMaximumCapacity("rr/water", fuel));   // the game's own capacity of a slot (C36: a weight load is also held to its density and the slot's volume)
            }
            if (r.ShareSpec >= 0) { r.WodShare = r.ShareSpec; return; }
            SteamLocomotiveDefinition def = loco.LocoDefinition;
            int total = 0, drivers = 0;
            if (def.Wheelsets != null && def.MainDriverIndex >= 0 && def.MainDriverIndex < def.Wheelsets.Count)
            {
                foreach (WheelsetDefinition w in def.Wheelsets) total += w.NumberOfAxles;
                drivers = def.Wheelsets[def.MainDriverIndex].NumberOfAxles;
            }
            r.WodShare = Burn.DefaultShare(ReferenceEquals(fuel, loco) && !(loco is ArticulatedSteamLocomotive), drivers, total);
        }

        internal static bool StokerFed(SteamLocomotive loco, out string why) =>
            SteamSmokeModel.Fed(DefinitionWod(loco), loco.DefinitionInfo?.Metadata?.Description, EngineData.For(loco.DefinitionInfo?.Identifier, out string _).Firing, out why);

        // Whether the definition's total heating surface counts a superheater for the grate estimate (Burn.GrateFor, 1.9.8): a modern or Express engine is superheated unless its data says not (as SuperPower.Design and ExpressPower.Design
        // take it), any other as DefaultSuperheat says; never a stock row (Burn.ShareOn), whose estimate stays as it was
        internal static bool GrateSuper(EngineSpec spec, ObjectDefinition def, string name, string description) =>
            Burn.GrateSuper(spec, DefaultSuperheat(spec, def, name, description));

        internal static bool DefaultSuperheat(EngineSpec spec, ObjectDefinition def, string name, string description) =>
            spec.Sh.HasValue ? spec.Sh.Value : DataSaysSuperheated(def) || Text.MentionsSuperheat(name, description);

        private static bool DataSaysSuperheated(ObjectDefinition def)
        {
            if (def?.Components == null) return false;
            foreach (KeyValuePair<string, Model.Definition.Component> kv in def.Components)
            {
                object c = kv.Value;
                if (c == null) continue;
                Type t = c.GetType();
                if (t.Name.IndexOf("ArticulatedSteamEngine", StringComparison.Ordinal) < 0) continue;
                foreach (string n in SuperheatFields)
                {
                    FieldInfo f = t.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (f != null && f.FieldType == typeof(bool) && (bool)f.GetValue(c)) return true;
                }
            }
            return false;
        }

        // A superheater is fitted when the definition says superheated (engines.json over the table, pack data, the name: the record's AutoSuperheat, or the same
        // rule worked here when the engine has no record yet) or the shop fitted one (the car's "shf"). The engine is superheated when one is fitted; nothing else decides it.
        internal static bool Fitted(SteamLocomotive loco, Rec r) =>
            State.ReadFitted(loco.KeyValueObject) || (r != null ? r.AutoSuperheat : DefinitionSuperheat(loco));

        internal static bool DefinitionSuperheat(SteamLocomotive loco) =>
            DefaultSuperheat(EngineData.For(loco.DefinitionInfo?.Identifier, out string _), loco.LocoDefinition, loco.DefinitionInfo?.Metadata?.Name, loco.DefinitionInfo?.Metadata?.Description);

        internal static bool Superheated(SteamLocomotive loco, Rec r) => Fitted(loco, r);   // A fact of the engine; the old per-car "sh" key (the removed Fire tab switch) is ignored

        private static void SetFactor(Rec r, float f)
        {
            if (r.Factor.F == f) return;
            r.Factor.F = f;
            Dictionary<object, Factor> map = _factors;
            bool listed = true;
            foreach (SteamEngine e in r.Engines) if (!map.ContainsKey(e)) { listed = false; break; }
            if (listed || f >= 1f) return;
            var copy = new Dictionary<object, Factor>(map, RefEq.Instance);
            foreach (SteamEngine e in r.Engines) copy[e] = r.Factor;
            _factors = copy;
        }

        // Host: the air pump's rate follows the boiler pressure. A changed rate or fuel flag is told to the train's air graph
        // (an idle graph stops syncing; see IntegrationSet.MarkAirActive).
        // With Diesel Compressor RPM running, the rate is his (he writes it every physics step); this writes nothing and records nothing, so Restore puts nothing back either
        // Real air pumps: the rate is the engine's own pumps' (Burn.Pump: its row, the setting's multiplier, the pressure fraction, a simple pump's stall against the main
        // reservoir); an engine with no row keeps the game's rate (times the multiplier). Off, or the mod off: the game's rate times the pressure fraction.
        private static void SetAir(BaseLocomotive loco, Rec r, double fraction)
        {
            if (Compat.DocRuns) return;
            var air = loco.air as LocomotiveAirSystem;
            if ((object)air == null) return;   // reference test: Unity's == would ask the engine
            if (float.IsNaN(r.AirRate)) { r.AirRate = air.compressorRate; r.Air = air; }
            float want;
            if (Cfg.Now.On && Main.Settings.realAirPumps)
            {
                AskPump(loco, r);
                double mult = Main.Settings.airPumpRate;
                if (r.PumpHas)
                {
                    Reservoir main = air.MainReservoir;
                    want = (float)Burn.Pump.SteamRate(r.Pump, mult, fraction, fraction >= 1.0 || !(r.Pmax > 0) ? double.NaN : fraction * r.Pmax, (object)main != null ? main.Pressure : double.NaN);
                }
                else want = (float)Burn.Pump.OtherRate(r.AirRate, mult, fraction);
            }
            else want = fraction >= 1.0 ? r.AirRate : (float)(r.AirRate * Burn.Clamp01(fraction));
            if (air.compressorRate != want) { air.compressorRate = want; MarkAir(loco); }
        }

        // The engine's pumps, asked once per record (the definition id never changes); a diesel's idle and top RPM with them
        internal static void AskPump(BaseLocomotive loco, Rec r)
        {
            if (r.PumpAsked) return;
            r.PumpAsked = true;
            r.PumpHas = Burn.Pump.TryFit(loco.DefinitionInfo.Identifier, SmokeClass.BaseOf(loco.DefinitionInfo.Identifier), out r.Pump);
            float[] rpm = (loco.DefinitionInfo.Definition as Model.Definition.Data.DieselLocomotiveDefinition)?.NotchRpm;
            if (rpm != null && rpm.Length == 9) { r.PumpIdleRpm = rpm[0]; r.PumpTopRpm = rpm[8]; }
            if (DebugLog.On) Dbg.AirPump(loco.id, loco.DefinitionInfo.Identifier, r.PumpHas, r.PumpHas ? r.Pump.Rate : r.AirRate, r.PumpHas && r.Pump.Diesel);
        }

        // Host: a diesel's compressor turns with its engine. Real air pumps on: the idle rate of its row times RPM over idle RPM (Burn.Pump.DieselRate; the prime mover's own
        // Rpms); a diesel with no row keeps the game's rate (times the multiplier). Off, or the mod off: the game's own rate, put back. With Diesel Compressor RPM
        // running the rate is his and nothing is written or recorded. An engine that is shut down pumps nothing by the game's own gate (HasFuel).
        internal static void SetAirDiesel(BaseLocomotive loco, Rec r, double rpm, bool on)
        {
            bool doc = Compat.DocRuns;
            if (doc) return;
            var air = loco.air as LocomotiveAirSystem;
            if ((object)air == null) return;
            bool real = on && Main.Settings.realAirPumps;
            if (!real && float.IsNaN(r.AirRate)) return;   // never touched: nothing to put back
            if (float.IsNaN(r.AirRate)) { r.AirRate = air.compressorRate; r.Air = air; }
            float rate = r.AirRate;
            if (real)
            {
                AskPump(loco, r);
                double mult = Main.Settings.airPumpRate;
                rate = (float)(r.PumpHas ? Burn.Pump.DieselRate(r.Pump, mult, rpm, r.PumpIdleRpm, r.PumpTopRpm) : Burn.Pump.OtherRate(r.AirRate, mult, 1.0));
            }
            if (air.compressorRate != rate) { air.compressorRate = rate; MarkAir(loco); }
        }

        private static void MarkAir(Car car)
        {
            Model.Physics.IntegrationSet set = car.set;
            if ((object)set != null) set.MarkAirActive();
        }

        // The game's own HasWaterAndCoal step, with the fire's say added. The air system's
        // HasFuel is the game's own gate on the pump's fill: AIR UNTIL PRESSURE is this gate,
        // false under a third of working pressure.
        // The two gates part: the engine takes steam when it can start its train, the pump fills from a third.
        private static void ApplyHasFuel(SteamLocomotive loco, bool has, bool air)
        {
            if (loco.engine.HasWaterAndCoal != has)
            {
                loco.engine.HasWaterAndCoal = has;
                Reflect.HasFuelChanged(loco);
            }
            if (loco.air is LocomotiveAirSystem a && a.HasFuel != air) { a.HasFuel = air; MarkAir(loco); }
        }

        // Host, once a second per engine: the handbrake hold's flag in the engine's saved data (Hold.Next), written only when
        // it changes. canBuildAir false (no coal or no water, no tender, fire states off): no hold, the engine is dead in tow.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void KeepHold(SteamLocomotive loco, bool canBuildAir)
        {
            KeyValueObject kv = loco.KeyValueObject;
            bool was = State.ReadHold(kv);
            bool now = false;
            if (canBuildAir && loco.air is LocomotiveAirSystem air)
            {
                // Cut out, or in a charged train: the train brakes it, no hold (the player's handbrake is never written here)
                float mr = air.MainReservoir.Pressure, feed = air.brakeFeedValvePressure;
                double line = air.IsCutOut || !(mr < feed + Hold.Margin) ? double.NaN : NeighborLine(loco);
                now = Hold.Next(was, true, mr, feed, air.IsCutOut, line);
            }
            if (now != was) WriteHold(kv, now);
            if (DebugLog.On && now != was) Dbg.HandHold(loco, now);   //: one line when the hold goes on or off
        }

        // The brake line pressure of the cars next to this engine on open hoses (hoses connected, both angle cocks open, as the
        // air graph links them), the higher end; NaN when none. Once a second at most, no allocation.
        private static double NeighborLine(SteamLocomotive loco)
        {
            double best = double.NaN;
            if ((object)loco.set == null) return best;
            foreach (Car.LogicalEnd end in Ends)
            {
                Car next = loco.AirConnectedTo(end);
                if ((object)next == null || (object)next.air == null || (object)next.air.BrakeLine == null) continue;
                float mine = end == Car.LogicalEnd.A ? loco.EndGearA.AnglecockSetting : loco.EndGearB.AnglecockSetting;
                float theirs = end == Car.LogicalEnd.A ? next.EndGearB.AnglecockSetting : next.EndGearA.AnglecockSetting;
                if (Math.Min(mine, theirs) < 0.01f) continue;
                double p = next.air.BrakeLine.Pressure;
                if (double.IsNaN(best) || p > best) best = p;
            }
            return best;
        }

        // The writes below are their own methods: a lambda is allocated (with the variables it captures) when the method that
        // holds it is entered, so one beside a per-second path would allocate every second whether it writes or not.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteHold(KeyValueObject kv, bool now) => State.Write(kv, d => State.PutHold(d, now));

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteBoiler(SteamLocomotive loco, BoilerState s, double p, double now, double u, double borrowed, bool store = false) => State.Write(loco.KeyValueObject, d => State.PutBoiler(d, s, p, now, u, borrowed, store ? s.Water : double.NaN));

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteNoMove(SteamLocomotive loco, bool can) => State.Write(loco.KeyValueObject, d => State.PutNoMove(d, !can));

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WriteDry(KeyValueObject kv, double mark) => State.Write(kv, d => State.PutDry(d, mark));

        // Host, during Tick: true once this step's fuel has left the tender (Hooks.BeforeConsume: then a throw must not let
        // the game's own step charge it again). Main thread only.
        internal static bool TookFuel;

        // The record with its specs, the saved boiler read on the host (Control's changes reach it this way).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Rec RecFor(SteamLocomotive loco)
        {
            Rec r = Find(loco) ?? Add(loco);
            if (StateManager.IsHost) Load(loco, r, TimeWeather.Now.TotalSeconds);
            return r;
        }

        // Host, once per engine per session: the boiler as saved (a 0.1.x save read at its own curve's pressure, then written
        // in its first published form), the start verdict, and what was last written.
        private static void Load(SteamLocomotive loco, Rec r, double now)
        {
            if (r.Known) return;
            if (!(now > 0)) return;   // the game's clock reads zero until the save's is applied (map 2171): read at the first real second
            KeyValueObject kv = loco.KeyValueObject;
            r.S = State.ReadBoiler(kv, r.B, now, Cfg.Now.OutMin, Cfg.Now.BankMin, out bool legacy);
            if (r.Fireless) r.S = FirelessState(r.B, r.S);
            r.CanMove = !State.ReadNoMove(kv);
            r.Wake = State.ReadWake(kv, out r.WakeLack);
            r.WakeDaily = State.ReadDaily(kv);
            r.ArriveMark = ArrivalHook.ReadMark(kv);   // An engine ordered new or used is seated cold on its first tick out of the bardo (ArrivalHook.Seat)
            r.Known = true;
            Warm.Load(loco, r);   // The saved switch, left-over partner figures cleared
            if (BedBurning(r.S) && !State.ReadOutBed(kv)) r.ForceWrite = true;   // round G: an old save's heat bed is written again as the coal on the grate
            r.PubB = r.S.Borrowed(r.B); r.PubGb = r.PubB >= Boiler.GlassOffLb;   // a saved "b" only exists with the flag on
            if (!legacy && State.ReadWritten(kv, out double p, out double t, out double u, out double temp))
            { r.PubP = p; r.PubAt = t; r.PubU = u; r.PubT = temp; r.PubMode = r.S.Mode; r.PubPace = r.S.Pace; r.PubLit = r.S.Lit; r.PubBed = BedBurning(r.S); r.PubN = BedStep(r.S); r.PubM = r.S.M; r.PubCarry = Balance.Carried(r.S) > 0; }
            else if (!legacy)
            {
                // nothing saved: the vanilla engine, which every machine reads as hot at full pressure; nothing to write
                r.PubP = r.Fireless ? SteamTable.PsigAt(r.S.T) : r.Pmax; r.PubAt = Math.Floor(now); r.PubU = 0; r.PubT = r.S.T; r.PubMode = r.S.Mode; r.PubPace = 0; r.PubLit = false;
            }
            else r.PubP = double.NaN;
        }

        // An Out bed burns (the tab's shape), and the step of its "N% left" (Text.BedPct), so the host writes when either changes
        private static bool BedBurning(BoilerState s) => s.Mode == FireMode.Out && s.M > 0;
        private static int BedStep(BoilerState s) => BedBurning(s) ? Text.BedPct(Balance.BedLeft(s)) : 0;

        // A Hot or Banked fire's grate coal ("fw") is written when it has moved BedWriteStep lb a sq ft since the last write, so a
        // reload never re-charges a bed the tender paid for or hands back one it didn't. (An Out bed has its own write steps, BedStep.)
        internal const double BedWriteStep = 2.0;
        private static bool BedMoved(Rec r)
        {
            if (r.S.Mode == FireMode.Out || double.IsNaN(r.S.M)) return false;
            if (double.IsNaN(r.PubM)) { r.PubM = r.S.M; return false; }   // a new engine's bed, worked out at its first step and taken as paid: the baseline, no write
            return Math.Abs(r.S.M - r.PubM) >= BedWriteStep;
        }

        // Fireless: the state of a store as a fireless engine holds it: no fire, ever, and a store that has water
        private static BoilerState FirelessState(Boiler b, BoilerState s)
        {
            s.Mode = FireMode.Out; s.M = 0.0; s.Start = 0.0; s.Pace = 0; s.PaceMin = 0.0; s.Lit = false; s.Live = 0.0; s.Boost = 0.0;
            if (double.IsNaN(s.T) || s.T > b.Ts) s.T = b.Ts;
            return s;
        }

        // The slot and the store are one thing. The slot is the usable charge; this mod writes it from the store (FirelessWrite) and, between its writes, anything else may
        // change it (a charging plant, /rfu charge): a change that isn't ours moves the store to the slot's figure. The first look after a load takes the saved store as it is when it
        // agrees with the slot to within a write's step, and moves it to the slot's figure when it doesn't (a new engine, a save from before).
        internal const double FirelessStepLb = 2.0, FirelessMatchLb = 3.0;
        internal static void FirelessSync(Rec r, double units)
        {
            if (double.IsNaN(units)) return;
            if (double.IsNaN(r.QLast))
            {
                if (Math.Abs(Fireless.Usable(r.B, r.S.T, r.S.Water) - units) > FirelessMatchLb) Fireless.Fit(r.B, ref r.S, units);
                r.QLast = units;
            }
            else if (Math.Abs(units - r.QLast) > 0.5)
            {
                Fireless.Fit(r.B, ref r.S, units);
                r.QLast = units;
            }
        }

        // The charge the store holds now, written to the slot when it has moved a step (or reached nothing)
        private static void FirelessWrite(SteamLocomotive loco, Rec r, Car fuel, int slot, string id, ref float units, ref float coal)
        {
            double q = Fireless.Usable(r.B, r.S.T, r.S.Water);
            if (double.IsNaN(r.QLast)) return;
            if (Math.Abs(q - r.QLast) < FirelessStepLb && !(q <= 0.001 && r.QLast > 0.001)) return;
            TookFuel = true;
            units = (float)q; coal = units;
            fuel.SetLoadInfo(slot, new CarLoadInfo(id, units));
            r.QLast = units;
        }

        // The pressure on this machine: the host's own store, a client's carried-on figure from the host's last write.
        private static double Pressure(SteamLocomotive loco, Rec r, double now, out double u)
        {
            if (StateManager.IsHost) { u = r.RateU; return SteamTable.PsigAt(r.S.T); }
            return State.ReadPressure(loco.KeyValueObject, r.Pmax, now, out u);
        }

        // Host: the boiler written for every machine (and the save) when a client's carried-on figure would be a psi out, the
        // store has moved 2 F under boiling (where the pressure reads 0), the fire's mode or relight changed, or the clock went
        // back. A write of the whole state goes to every player, so it is kept to these.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PublishBoiler(SteamLocomotive loco, Rec r, double now)
        {
            if (!r.Known) return;   // the saved boiler isn't read yet (clock at zero): never write the vanilla one over it
            double p = SteamTable.PsigAt(r.S.T);
            bool force = double.IsNaN(r.PubP) || r.ForceWrite || r.PubMode != r.S.Mode || r.PubPace != r.S.Pace || r.PubLit != r.S.Lit || r.PubBed != BedBurning(r.S) || r.PubN != BedStep(r.S) || r.PubCarry != (Balance.Carried(r.S) > 0) || BedMoved(r);
            // The water borrowed is written when the Glass flag turns on or off (Boiler.GlassFlag: on at 50 lb, off when repaid) and when it has moved a tenth of the reserve
            double bor = r.S.Borrowed(r.B);
            bool gb = Boiler.GlassFlag(r.PubGb, bor);
            if (gb != r.PubGb || Math.Abs(bor - r.PubB) >= Math.Max(50.0, 0.1 * r.B.Reserve)) force = true;
            if (!force)
            {
                double carried = Math.Max(0.0, Math.Min(r.Fireless ? r.Pcap : r.Pmax, r.PubP + r.PubU * Math.Max(0.0, now - r.PubAt) / 3600.0));
                if (Math.Abs(carried - p) < 1.0 && Math.Abs(r.S.T - r.PubT) < 2.0) return;
            }
            // steady at working pressure, or settled: no drift to carry
            double u = Math.Abs(r.RateU) < 0.05 ? 0.0 : r.RateU;
            BoilerState s = r.S;
            WriteBoiler(loco, s, p, now, u, gb ? bor : 0.0, r.Fireless);
            r.PubP = p; r.PubAt = Math.Floor(now); r.PubU = u; r.PubT = s.T; r.PubMode = s.Mode; r.PubPace = s.Pace; r.PubLit = s.Lit; r.PubBed = BedBurning(s); r.PubN = BedStep(s); r.PubM = s.M; r.PubCarry = Balance.Carried(s) > 0;
            r.PubB = gb ? bor : 0.0; r.PubGb = gb;
            r.ForceWrite = false;
        }

        // Wake up (host): the ready-by set, canceled or used up, saved for every machine ("wk"), with why a wake up didn't light the
        // fire ("wkn"). Its own method: the write's closure is made only when one of those happens, never on a plain second.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void SetWake(SteamLocomotive loco, Rec r, double at, int lack)
        {
            r.Wake = at; r.WakeLack = lack; r.Missed = double.NaN;
            if (double.IsNaN(at)) r.WakeDaily = false;   // no ready-by, no tick
            bool daily = r.WakeDaily;
            State.Write(loco.KeyValueObject, d => State.PutWake(d, at, lack, daily));
        }

        // Wake up (host): a ready-by has come and gone (House.Fired, NotLit or Dropped). One time only: cleared. Every day: moved
        // on (House.NextWake). Why a fire wasn't lit, or that the time was dropped, stays for the row either way.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WakeDone(SteamLocomotive loco, Rec r, double now, int fired, int lack, FireMode was)
        {
            double at = r.Wake, next = House.NextWake(r.WakeDaily, at, now);
            SetWake(loco, r, next, lack);
            if (fired == House.Dropped) r.Missed = at;   // the row says so for the session ("Missed 06:00")
            if (DebugLog.On && r.WakeDaily) Dbg.WakeNext(loco.id, House.DailyReason(fired, was), at, next);
        }

        // Every machine, once a second: what the engine needs to start its train (Move.Need), the train walked every 10 game
        // seconds at most ([R] couplings change seldom; the walk asks each car for its neighbor), or at once when the Slack start
        // setting changes. A logical end is the set's, not the car's: GetCouplerConnection gives the element one index down for
        // A and one up for B, so one end walks the set one way, never back (NeighborLine's air walk is
        // the same, GetAirConnection). The host decides the verdict at a stand and writes it when it changes; a client
        // reads the host's. The need is slack-aware (Move.Consist) and the pull is the engine's working group's, each
        // partner at its own pressure (Move.GroupFraction); with fire states off (Hook Up alone) only the figures are kept.
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool Gate(SteamLocomotive loco, Rec r, double fraction, double now, int minPct, double startLb, int slackCars, bool fire)
        {
            bool moving = Math.Abs(loco.velocity) * 2.23694 > Move.MovingMph;
            // the train is walked again when it comes to a stand (a stop on a slope after a flat stretch has the slope's grade, not
            // the last walk's), and the engine's own grade is read each second (its share of the gravity sum moves with it)
            if (Math.Abs(now - r.ConsistAt) >= 10.0 || r.SlackSeen != slackCars || (!moving && r.WasMoving)) Walk(loco, r, now, slackCars);
            else { r.GravityLb += loco.GravityForce - r.OwnGravity; r.OwnGravity = loco.GravityForce; r.Grade = 100.0 * loco.Grade; }
            r.WasMoving = moving;
            r.Dir = Direction(loco, r, out r.DirSrc);
            // the train's gravity along the move, not the engine's own grade over every ton
            r.AlongLb = Move.AlongLb(r.GravityLb, r.Grade, r.Dir, r.Load.AllTons);
            r.AlongPct = r.Load.AllTons > 0 ? r.AlongLb / (Move.GradeLbPerTonPct * r.Load.AllTons) : 0.0;
            r.Need = Move.NeedLb(r.GroupTe, r.Load, r.AlongLb, minPct, startLb);
            r.StartFlatLb = Move.Resistance(r.Load, 0.0, startLb);
            double others = 0.0;
            for (int i = 0; i < r.Partners.Count; i++) others += r.PartnerTe[i] * PartnerFraction(r.Partners[i], fire);
            double fg = Move.GroupFraction(r.TeStart, fraction, others, r.GroupTe);
            r.GroupTeNow = r.GroupTe * fg;
            if (!fire) return true;
            if (!StateManager.IsHost) return !State.ReadNoMove(loco.KeyValueObject);
            bool can = Move.Can(r.CanMove, moving, fg, r.Need);
            if (DebugLog.On) Dbg.StartCheck(loco.id, r, now, fg, can, moving, minPct, loco.velocity);
            if (can != r.CanMove)
            {
                r.CanMove = can;
                WriteNoMove(loco, can);
            }
            return can;
        }

        // The way the coming move goes, in this engine's own frame (the sign Move.Along wants; the game's: a positive reverser and
        // an Auto Engineer order "forward" both go the way a positive tractive effort and a positive gravity do). The Auto Engineer's order
        // while it drives (the observer's copy, AeFwd); else the reverser off centre (the game's own centered mark:
        //  under 0.1 is "Centered"; a follower in multiple unit has its lead's, set by the game);
        // else unknown (0): the move check keeps counting the grade against the move. src: 1 orders, 2 reverser, 3 lead, 0 unknown.
        // A multiple-unit follower has no orders and the game copies its lead's reverser as sign(lead reverser) x its own cutoff,
        // and Sign(0) is +1: a centered lead would give it a direction nobody chose. So a follower takes
        // its lead's own answer, turned end for end when the two face opposite ways (the game's own FrontIsA test); a lead the
        // mod has no record of (a diesel's, say) is unknown.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Direction(SteamLocomotive loco, Rec r, out int src)
        {
            if (r.AeOn) { src = 1; return r.AeFwd ? 1 : -1; }
            Rec lr;
            if (IsMu(loco))
            {
                if (r.MuLead is SteamLocomotive ls && (object)ls.engine != null && !ReferenceEquals(ls, loco) && _recs.TryGetValue(ls, out lr) && lr.Dir != 0)
                { src = 3; return loco.FrontIsA == ls.FrontIsA ? lr.Dir : -lr.Dir; }
                src = 0; return 0;
            }
            float rev = loco.engine.reverser;
            if (Math.Abs(rev) >= 0.1f) { src = 2; return rev < 0f ? -1 : 1; }
            src = 0;
            return 0;
        }

        // A working partner's pressure share: a steam engine's own pull factor (1 before its first second, or with fire states
        // off), a diesel's 1 while it has fuel (running), else 0.
        private static double PartnerFraction(BaseLocomotive l, bool fire)
        {
            if (l is SteamLocomotive st)
            {
                if (!fire) return 1.0;
                Rec pr;
                return _recs.TryGetValue(st, out pr) && pr.Factor != null ? pr.Factor.F : 1.0;
            }
            return l.HasFuel ? 1.0 : 0.0;
        }

        // The walk: every ton coupled; each locomotive and tender, and the first `slackCars` cars outward from each group of them,
        // take starting resistance, the rest only roll (Move.Starts). The working partners: with this engine's multiple-unit
        // switch off (a lead, or an engine alone) every locomotive coupled with its switch on (its followers); with it on (a
        // follower) those and the lead it follows (the game's own source walk), not every engine with its switch off: a dead
        // engine in tow, or another crew's, does not pull this train. [G] The game copies a lead's throttle to each
        // follower whose MU is on and finds the lead with FindMuSourceLocomotive, which
        // the mod asks too, for Hook Up (MuLead).
        private static void Walk(SteamLocomotive loco, Rec r, double now, int slackCars)
        {
            r.ConsistAt = now; r.SlackSeen = slackCars;
            r.Partners.Clear(); r.PartnerTe.Clear();
            r.MuLead = null;
            bool muSelf = IsMu(loco);
            if (muSelf) r.MuLead = Reflect.MuSource(loco);
            double lb = loco.Weight, start = loco.Weight, rest = 0.0;
            // the consist's summed gravity force as the game sums it (AutoEngineer.SumGravityForce): each car's
            // own, signed by whether its F end is this engine's F end; the gentle start signs the grade by it (the move check signs the engine's own grade along the move, Move.Along)
            Car.LogicalEnd frontEnd = loco.EndToLogical(Car.End.F);
            double gravity = loco.GravityForce;
            int restCars = 0;
            if ((object)loco.set != null)   // CoupledTo asks the car's integration set
            foreach (Car.LogicalEnd end in Ends)
            {
                Car cur = loco;
                int since = 0;
                for (int n = 0; n < 1000; n++)
                {
                    Car next = cur.CoupledTo(end);
                    if ((object)next == null || ReferenceEquals(next, loco)) break;
                    float w = next.Weight;
                    lb += w;
                    gravity += next.GravityForce * (next.EndToLogical(Car.End.F) == frontEnd ? 1.0 : -1.0);
                    if (next is BaseLocomotive bl)
                    {
                        start += w; since = 0;
                        if (IsMu(bl) || (muSelf && ReferenceEquals(bl, r.MuLead))) { r.Partners.Add(bl); r.PartnerTe.Add(Math.Max(0.0, RatedOf(bl))); }
                    }
                    else if (next.CarType.IsTender) { start += w; since = 0; }
                    else if (Move.Starts(since, slackCars)) { start += w; since++; }
                    else { rest += w; restCars++; }
                    cur = next;
                }
            }
            r.Load = new Consist { StartTons = start / 2000.0, RestTons = rest / 2000.0, AllTons = lb / 2000.0, RestCars = restCars };
            r.Tons = lb / 2000.0;
            r.Grade = loco.Grade * 100.0;
            r.GravityLb = gravity; r.OwnGravity = loco.GravityForce;
            r.GroupTe = r.TeStart;
            for (int i = 0; i < r.PartnerTe.Count; i++) r.GroupTe += r.PartnerTe[i];
        }

        // A partner's pull at full pressure: a steam engine's every engine set (its record), else the game's rated figure.
        private static double RatedOf(BaseLocomotive l)
        {
            Rec pr;
            if (l is SteamLocomotive st && _recs.TryGetValue(st, out pr)) return pr.TeStart;
            return l.RatedTractiveEffort;
        }

        internal static readonly string MuKey = PropertyChange.KeyForControl(PropertyChange.Control.Mu);
        internal static bool IsMu(BaseLocomotive l)
        {
            Value v = l.KeyValueObject[MuKey];
            return v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
        }

        private static readonly Car.LogicalEnd[] Ends = { Car.LogicalEnd.A, Car.LogicalEnd.B };

        // Once a second per steam locomotive on every machine, in place of the game's own step; `charge` false re-reads the
        // state only (after a change, so the engine stops or starts at once). realDt: the hook's own interval, the real
        // second the game steps it by, PeriodicUpdate(1f) into the engine's step.
        // False: not handled, the game's own runs.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Tick(SteamLocomotive loco, bool charge, float realDt)
        {
            PlatformFuel.Sweep();   // See Diesel.Tick
            HeaterCar.Sweep();   // The steam heater cars are stepped from whichever engine ticks first (see Diesel.Tick)
            Cfg c = Cfg.Now;
            if ((object)loco.engine == null) return false;
            Rec r = c.On ? (Find(loco) ?? Add(loco)) : Find(loco);
            if (!c.On || !(c.Honest || c.Fire))
            {
                if (r != null)
                {
                    SetFactor(r, 1f);
                    r.Blow = 1f;     // and the game's own whistle
                    r.Flat = 0f;
                    r.Pull = 1.0;   // the mod's own pull factor off with it (round F nit: the host's Pull was left as the last step's)
                    if (StateManager.IsHost) { KeepHold(loco, false); SetAir(loco, r, 1.0); Publish(loco.KeyValueObject, r, TimeWeather.Now.TotalSeconds, 0, 0, 0, 0, 0); }
                    r.DrawCoal = r.DrawWater = r.DrawSteam = r.DrawMaking = 0; r.LastT = double.NaN;   // the game's own step again: no stale rate
                    PaxHeat.Release(r);   // And no heat for its cars
                    r.SmokeOn = false;   // and its own stack
                    Lamps.Clear(r);      // and its own lamps
                    r.ChuffDead = false; // and its own chuffs
                    if (r.DoorUp) FireboxDoor.Release(loco, r);   // and a door the mod opened is shut
                    if (r.GlowOn) FireGlow.Release(loco, r);       // and the game's own firebox glow
                    r.HookLead = null; r.Hook = default(HookState);   // the game's own cutoff again
                    if (r.Trimmed) Untrim(loco, r);                    // and its own regulator
                    GameBack(r);                                       // And its own cylinder count and weight on the drivers
                }
                return false;
            }
            if (r.Cyl != null && r.CylWas == null) CylApply(r);   // The data's cylinders again after a stand-down put the game's back
            bool host = StateManager.IsHost;
            KeyValueObject kv = loco.KeyValueObject;
            if (host) { Control.Watch(loco, r); WatchHorn(loco, r); WatchOrders(loco, r); }
            double now = TimeWeather.Now.TotalSeconds;
            if (host && c.Fire) { Outdoor.Apply(r.B, now); Load(loco, r, now); }   // Weather: the boiler's air for this second (the table, the tender water), before anything reads the boiler
            if (host && c.Fire && r.Known && !double.IsNaN(r.ArriveMark) && !loco.IsInBardo) ArrivalHook.Seat(loco, r, now);   // An engine that has just arrived is cold and dead, in the air of today

            Car fuel = Reflect.FuelCar(loco);
            if ((object)fuel == null)
            {
                // the game does nothing without a tender either; the boiler is held as it is
                r.LastT = now; r.Roll.Clear(); r.Fill.Clear(); r.DrawCoal = r.DrawWater = r.DrawSteam = r.DrawMaking = 0;
                PaxHeat.Release(r);   // No tender, no steam to heat with
                r.SmokeOn = false;
                Lamps.Clear(r);   // No tender, no word on the dynamo: the game's own lamps
                r.ChuffDead = false;
                if (charge) FireboxDoor.Step(loco, r, false, 0, 0);   // a door we opened still shuts on time
                if (r.GlowOn) FireGlow.Release(loco, r);               // and the glow is the game's
                if (r.WodOn) { WodPut(loco, r.WodDef); r.WodOn = false; r.WodSet = float.NaN; }   // No fuel car, no figure to follow: the definition's weight on the drivers
                r.HookLead = null; r.Hook = default(HookState);   // Hook Up is the engine's while it works; the game's own cutoff meanwhile
                if (r.Trimmed) Untrim(loco, r);
                double p0 = c.Fire ? Burn.Clamp01(Pressure(loco, r, now, out double _) / r.Pmax) : 1.0;
                SetFactor(r, (float)p0);
                r.PfNow = p0;
                r.Blow = c.Fire ? (float)Burn.WhistleShare(p0) : 1f;
                r.Flat = c.Fire ? (float)Burn.WhistleCents(p0) : 0f;
                if (host) { KeepHold(loco, false); SetAir(loco, r, p0); }   // no tender: no air by itself, no hold
                // A wake up whose time comes with no tender: a Hot fire is left, any other is not lit, and the ready-by is cleared
                if (host && c.Fire && charge && r.Known && !double.IsNaN(r.Wake) && !loco.IsInBardo && House.Due(r.B, r.S, now, r.Wake, c.OutMin, c.BankMin))
                {
                    int come = House.Decide(r.S.Mode, House.LackTender);
                    WakeDone(loco, r, now, come, come == House.NotLit ? House.LackTender : House.LackNone, r.S.Mode);
                }
                return true;
            }
            string coalId = loco.LocoDefinition.FuelLoadId;
            if (!ReferenceEquals(fuel, r.FuelSeen)) { r.FuelSeen = fuel; r.CoalSlot = SlotFor(fuel, coalId); r.WaterSlot = SlotFor(fuel, "rr/water"); WodFuel(loco, r, fuel, coalId); }
            int cs, ws;
            float coal = LoadAt(fuel, coalId, r.CoalSlot, out cs);
            float water = LoadAt(fuel, "rr/water", r.WaterSlot, out ws);
            float units = coal;   // the tender's own units (lb of coal, or gallons of oil); `coal` below is lb of coal as fired
            bool fl = r.Fireless;   // Units are lb of stored steam, the store's usable charge (Fireless)
            if (fl) r.Fill.Update(units, now);   // every machine: the slot is replicated, so host and client read the same fill (before our own write below, which only lowers it unless a hose fills it)
            if (fl && host && c.Fire && r.Known) FirelessSync(r, units);
            WodStep(loco, r, units, water);   // Every machine, from the loads the game replicates, so the host's physics and a client's view agree
            bool hasCoal = units > 0.001f, hasWater = fl ? units > 0.001f : water > 0.001f;   // a fireless engine has no tender water to run dry: the charge is all it has
            if (r.OilCe > 0) coal = (float)(units * r.OilCe);
            if (host) KeepHold(loco, c.Fire && hasCoal && hasWater);
            if (host && c.Fire && charge && !loco.IsInBardo) TenderStep(loco, r, now, hasCoal, hasWater);   // Not in transit, a tank engine waiting in the bardo has no loads yet (the game fills them when it puts the car on the track), and was put Out for an empty tender
            r.WakeFuel = House.Lack(true, hasCoal, hasWater);
            double dry = c.Fire ? State.ReadDry(kv) : double.NaN;
            FireMode mode = !c.Fire ? FireMode.Hot : (host ? r.S.Mode : State.ReadMode(kv));
            // a fire with coal to burn; with no fire (Out, or the coal gone) the boiler gives what it holds
            bool generating = !c.Fire || (mode != FireMode.Out && hasCoal && double.IsNaN(dry));
            // the step is worked at the boiler and the verdict as they stood over it (the last second's); the pull, the air and
            // the verdict are then set from the boiler after it
            double p = c.Fire ? Pressure(loco, r, now, out double _) : r.Pmax;
            double pf = r.Pmax > 0 ? Burn.Clamp01(p / r.Pmax) : 1.0;
            bool canMove = !c.Fire || (host ? r.CanMove : !State.ReadNoMove(kv));
            // the game's rule with fire states off (coal and water); with them on, water and the boiler's pressure (a fire
            // burning down, or dropped, still has its steam)
            bool had = c.Fire ? hasWater : hasCoal && hasWater;
            double dt = Clock.Since(r.LastT, now);
            if (host && c.Fire && charge && !double.IsNaN(r.LastT) && now + 1e-3 < r.LastT) r.ForceWrite = true;   // the clock went back: no time passed, written again at now
            if (charge) r.LastT = now;

            // (Car.IsInBardo): a locomotive in transit off the map burns nothing and its boiler is held as it was;
            // its clock still moves, so the step after it comes back charges nothing for the trip.
            if (host && charge && !loco.IsInBardo)
            {
                if (c.Fire && (r.ShareOn || r.GivePend > 0 || r.Draft > 0)) Warm.Step(loco, r, now, dt);   // Steam from a hot engine, this second's move
                else { r.WarmBtuH = 0.0; r.WarmDPsi = 0.0; }
                // Passenger heat. An engine heats with fire states on, a boiler (not a fireless store), the water to feed it (had) and 40 psig or more behind the line (Heat.MinLinePsig); the
                // draw is read by Draws as auxiliary steam, so the Balance pays it in coal and water. A fire that is Out or Banked heats from its steam like any other draw.
                // The train heat switch (State.ReadHeatOff): Off, the engine heats no cars and spends nothing on them. A boiler has no ceiling in lb an hour here: the pressure behind the line
                // (Heat.MaxCars) is its limit, and the balance charges every pound in coal and water (a decision, README)
                bool heatOff = State.ReadHeatOff(kv);
                bool heatReady = c.Fire && !fl && had && p >= Heat.MinLinePsig && !heatOff;
                // The train line yields to traction (HeatCut): on a hard climb the pressure falls and the heat is cut back; Off, a standing train and an engine that cannot heat reset it
                double cutF = 1.0;
                if (heatReady && r.Pmax > 0) cutF = Heat.HeatCut.Step(ref r.HeatCutOn, ref r.HeatCutF, ref r.HeatCutIdle, p / r.Pmax, r.Working, Clock.FireStep(dt));
                else { r.HeatCutOn = false; r.HeatCutF = 1.0; r.HeatCutIdle = 0.0; }
                if (HeatCutForce != null && heatReady) { double fz = HeatCutForce(r); if (!double.IsNaN(fz)) { cutF = r.HeatCutF = Math.Max(0.0, Math.Min(1.0, fz)); r.HeatCutOn = cutF < 1.0; } }   // the gate's seam: an engine cut for a row
                r.HeatWhy = heatOff && c.Fire && !fl ? Heat.WhyOff : heatReady && cutF < 1.0 ? Heat.WhyCut : Heat.WhyNone;
                PaxHeat.Step(loco, r, now, dt, p, heatReady);
                PaxHeat.PublishEngine(kv, r, now);
                Burn.Draw total, step;
                Draws(loco, r, c, mode, p, pf, canMove, generating, had, dt, realDt, out total, out step);
                r.DrawCoal = had ? (fl ? total.Steam : total.Coal) : 0; r.DrawWater = had && !fl ? total.Water : 0;   // a fireless engine's 'coal' row is its steam: lb an hour of the charge
                r.DrawSteam = had ? total.Steam : 0; r.DrawMaking = had ? total.Making : 0;
                if (fl && !c.Fire) { step.Coal = step.Steam; step.Water = 0; }   // fire states off: the draws are the honest rates, the charge pays the steam through the coal's own pending step
                if (fl && c.Fire) FirelessWrite(loco, r, fuel, cs, coalId, ref units, ref coal);
                else if (had)
                {
                    r.Pend.Coal += step.Coal;
                    r.Pend.Water += step.Water;
                    if (r.Pend.Due(r.OilCe > 0 ? Pending.DieselStep * r.OilCe : Pending.CoalStep, Pending.WaterStep))
                    {
                        if (r.OilCe > 0)
                        {
                            units = (float)Math.Max(0.0, units - r.Pend.Coal / r.OilCe);   // Oil is charged in gallons, the coal's worth over the factor
                            coal = (float)(units * r.OilCe);
                        }
                        else { coal = (float)Math.Max(0.0, coal - r.Pend.Coal); units = coal; }
                        water = (float)Math.Max(0.0, water - r.Pend.Water);
                        r.Pend.Coal = r.Pend.Water = 0;
                        TookFuel = true;
                        if (cs >= 0) fuel.SetLoadInfo(cs, new CarLoadInfo(coalId, units));
                        if (ws >= 0) fuel.SetLoadInfo(ws, new CarLoadInfo("rr/water", water));
                    }
                }
                Publish(kv, r, now, r.DrawCoal, r.DrawWater, 0, r.DrawSteam, r.DrawMaking);
            }
            else if (host && charge) { r.DrawCoal = r.DrawWater = r.DrawSteam = r.DrawMaking = 0; r.Throttle = 1.0; PaxHeat.Release(r); }   // An engine in transit heats nothing
            if (c.Fire)
            {
                p = Pressure(loco, r, now, out double _);
                pf = r.Pmax > 0 ? Burn.Clamp01(p / r.Pmax) : 1.0;
                canMove = Gate(loco, r, pf * (host ? r.Pull : 1.0), now, c.MinPct, c.Tune.StartLbPerTon, c.Tune.SlackCars, true);
            }
            else if (c.HookUp) Gate(loco, r, 1.0, now, c.MinPct, c.Tune.StartLbPerTon, c.Tune.SlackCars, false);   // the gentle start's figures
            r.PfNow = pf;
            if (host && charge) HookStep(loco, r, c, p, dt);
            SetFactor(r, c.Fire ? (float)(pf * (host ? r.Pull : 1.0)) : 1f);
            // the whistle goes by the pressure alone (not the host's Pull, which a client doesn't have: every machine the same)
            r.Blow = c.Fire ? (float)Burn.WhistleShare(pf) : 1f;
            r.Flat = c.Fire ? (float)Burn.WhistleCents(pf) : 0f;
            if (host) SetAir(loco, r, c.Fire ? pf : 1.0);
            if (host && c.Fire && charge) PublishBoiler(loco, r, now);
            // AIR UNTIL PRESSURE: the pump fills from a third of working pressure (Fire.AirAt); the engine takes steam when
            // it can start its train (Move)
            ApplyHasFuel(loco, had && canMove, had && (!c.Fire || Fire.AirAt(p, r.Pmax)));
            if (DebugLog.On && r.ChuffDead != (c.Fire && !(had && canMove))) Dbg.Chuffs(loco.id, !r.ChuffDead, had, canMove);   //: one line when the exhaust beats go silent or come back
            r.ChuffDead = c.Fire && !(had && canMove);   // HasFuel as this mod just set it, on every machine: an engine with no working steam (cold, or under what it can start on) is silent when hauled
            Lamps.Set(r, (object)fuel == null || ReferenceEquals(fuel, loco) ? null : fuel, c.Fire && Burn.LampsDark(r.Dynamo, mode, loco.IsIdle, had && canMove));   // The lamps follow the dynamo, on every machine, from this step's own answer
            if (charge) r.Roll.Add(now, coal, water, host ? r.DrawCoal : ClientCoalRate(kv));
            // the stack's fire read, in its own try and its own latch (a visual feature never counts toward the mod's stand-down, Hooks.Failed)
            if (charge)
            {
                int firedBefore = r.SmokeFired;
                try { SteamSmokeHooks.Feed(loco, r, c.Fire, host, kv, (int)mode, pf, dt); } catch (Exception failure) { CrewHooks.SteamSmokeFailed("the steam smoke's fire read", failure); }
                FireboxDoor.Step(loco, r, c.Fire, (int)mode, r.SmokeFired - firedBefore);   // the firebox door, in its own try on the same latch
                FireGlow.Step(loco, r, c.Fire, (int)mode, r.SmokeFired - firedBefore);      // the firebox glow, the same
            }
            if (DebugLog.On && charge) Dbg.SteamMinute(loco, loco.id, r, now, host, (int)mode, p, Math.Abs(loco.velocity) * 2.23694, r.AeOn, canMove, coal, water);
            return true;
        }

        // Oil: the game's own once-a-second step for an oil-fired engine when this mod's own charge isn't running (its settings are off). The game charges
        // the coal it works out, in pounds, from the fuel slot; a gallon tank would be drained about eleven times too fast, so the fuel term goes through the same coal-to-gallons
        // factor (Oil) and nothing else of the game's step changes (water, the host-only charge, HasWaterAndCoal, the air's HasFuel). False: not an oil-fired engine, the game's own runs.
        // The fuel load's key (FuelLoadId), the game's step, and the fuel car (FuelCar, FuelConsumptionMultiplier)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool OilGameStep(SteamLocomotive loco, float dt)
        {
            if ((object)loco.engine == null) return false;
            string id = loco.LocoDefinition.FuelLoadId;
            if (!Oil.Known(id)) return false;
            EngineSpec spec = EngineData.For(loco.DefinitionInfo?.Identifier, out string _);
            double ce = Oil.CePerGal(id, double.IsNaN(spec.Eff) ? Oil.Efficiency : spec.Eff);
            if (!(ce > 0)) return false;
            bool isHost = StateManager.IsHost;
            Car car = Reflect.FuelCar(loco);
            if ((object)car == null) return true;
            int fs = SlotFor(car, id), ws = SlotFor(car, "rr/water");
            float gal = LoadAt(car, id, fs, out int _), water = LoadAt(car, "rr/water", ws, out int _);
            bool had = gal > 0.001f && water > 0.001f;
            float m = Reflect.Multiplier(loco);
            float coalLb = loco.engine.CoalConsumptionRate * dt * m;
            float galUsed = (float)(coalLb / ce);
            float waterUsed = loco.engine.WaterConsumptionRate * dt * m;
            if (isHost && had && (coalLb > 0.001f || waterUsed > 0.001f))
            {
                gal = Math.Max(0f, gal - galUsed);
                water = Math.Max(0f, water - waterUsed);
                TookFuel = true;
                if (fs >= 0) car.SetLoadInfo(fs, new CarLoadInfo(id, gal));
                if (ws >= 0) car.SetLoadInfo(ws, new CarLoadInfo("rr/water", water));
            }
            bool was = loco.engine.HasWaterAndCoal, now = gal > 0.001f && water > 0.001f;
            loco.engine.HasWaterAndCoal = now;
            if (was != now)
            {
                Reflect.HasFuelChanged(loco);
                if (loco.air is LocomotiveAirSystem a) a.HasFuel = now;
            }
            return true;
        }

        // A client's coal burn, lb an hour, as the host last wrote it (for the "left" average).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double ClientCoalRate(KeyValueObject kv) { State.ReadDraw(kv, out double c, out double _, out double _); return c; }

        // Host, once a second (Hook Up): the engine the Auto Engineer runs steps its drop-down (HookUp.Step) and works to
        // it; a multiple-unit follower works to its lead's when that lead is an Auto Engineer engine with a record (the game sets
        // each follower's reverser from its own cutoff call, so the follower hooks up and drops down
        // with its lead, each from its own pressure, and the rollout's table, which asks every engine of the group, plans what
        // they do); anything else works to the game's own cutoff. The economical cutoff follows this engine's pressure.
        // The drop-down steps on the Auto Engineer's notch (its throttle property), not the engine's regulator, which the
        // 1916 rule holds open (Rule); an engine no longer worked to a drop-down gets its regulator back (Untrim); the low-speed
        // floor's state and the superheat are refreshed here, and the regulator's trim (the speed moves under a fixed notch).
        // Any of this engine's driver sets slipping, by the game's own flag (C23: DriverWheelState.IsSlipping, WheelState == Slip); no wheel state yet: not slipping
        private static bool Slipping(SteamLocomotive loco)
        {
            DriverWheelState[] w = Reflect.Wheels(loco);
            if (w == null) return false;
            for (int i = 0; i < w.Length; i++) if (w[i].IsSlipping) return true;
            return false;
        }

        // The lead's drop-down drives this engine and every follower working to it right now (Hooked, read live like Release's
        // membership plus the switch): any of them slipping holds it. No list, no closure: the partners the walk already holds.
        private static bool GroupSlipping(SteamLocomotive loco, Rec r)
        {
            if (Slipping(loco)) return true;
            for (int i = 0; i < r.Partners.Count; i++)
            {
                Rec pr;
                if (r.Partners[i] is SteamLocomotive st && !ReferenceEquals(st, loco) && _recs.TryGetValue(st, out pr) && ReferenceEquals(Hooked(st, pr), r) && Slipping(st)) return true;
            }
            return false;
        }

        private static void HookStep(SteamLocomotive loco, Rec r, Cfg c, double p, double dt)
        {
            if (!c.HookUp) { r.HookLead = null; r.Hook = default(HookState); if (r.Trimmed) Untrim(loco, r); return; }
            if (r.Fireless) p = Math.Min(p, r.Pmax);   // A fireless engine's hook-up works at its working pressure, the reducer's, whatever the tank holds
            r.Crun = HookUp.CRun(c.Fire ? p : r.Pmax);
            double mph = Math.Abs(loco.velocity) * 2.23694;
            r.Sh = Superheated(loco, r);
            r.Low = Rule.Low(r.Low, mph);
            if (r.AeOn)
            {
                HookUp.Step(ref r.Hook, Notch(loco), mph, Clock.WorkStep(dt), GroupSlipping(loco, r), (c.Fire ? p : r.Pmax) / r.Pmax);
                r.HookLead = r;
                Trim(loco, r);
                return;
            }
            r.Hook = default(HookState);   // not the Auto Engineer's engine this second: its drop-down is forgotten
            Rec lead = null;
            if (IsMu(loco) && r.MuLead is SteamLocomotive ls && (object)ls.engine != null && _recs.TryGetValue(ls, out lead) && !lead.AeOn) lead = null;
            r.HookLead = lead;
            if (lead == null) { if (r.Trimmed) Untrim(loco, r); }
            else Trim(loco, r);
        }

        // Host: follow the Auto Engineer's orders key ("aiOrders", the game's own): on or off,
        // once per session per engine, read only when it changes.
        private static void WatchOrders(SteamLocomotive loco, Rec r)
        {
            if (r.AeObserver != null) return;
            ObserveOrders(loco, r);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ObserveOrders(SteamLocomotive loco, Rec r)
        {
            r.AeObserver = loco.KeyValueObject.Observe("aiOrders", v =>
            {
                try
                {
                    Orders o = Orders.FromPropertyValue(v) ?? Orders.Disabled;
                    bool on = o.Enabled;
                    bool was = r.AeOn;
                    r.AeOn = on; r.AeFwd = o.Forward; r.AeMode = on ? o.Mode.ToString() : null;
                    if (was && !on) Release(r);   // A player has it now: its regulator, and its followers', back on the throttle property at once
                }
                catch (Exception failure) { r.AeOn = false; Hooks.Failed("the Auto Engineer's orders", failure); }
            }, true);
        }

        // The game's cutoff call (Hooks.AfterCutoff): Hook Up's reverser for an engine working to an Auto Engineer's
        // drop-down, else false (the game's own stands). Every caller: the Auto Engineer's own, at two call sites and through its wrapper,
        // its rollout's pull table, a follower's copy and the
        // player's simplified controls (never Hook Up's: no Auto Engineer there).
        // The 1916 rule: always a step of the 0.05 grid (the Auto Engineer and the table round to it, a follower rounds
        // up to it, so the three now agree). Inside the rollout's table build (InTable, Hooks.BeforeTable) it is the table's own
        // cutoff, what the engine runs at a full notch: the ladder and the drop-down. For the Auto Engineer and
        // a follower it is the rule's reverser for the notch the Auto Engineer has now (Rule.Split), and the regulator is
        // trimmed for the reverser the engine has (Trim): the caller sets the reverser right after, and the game's own reverser
        // setter trims again (Hooks.AfterReverser).
        internal static int InTable;   // main thread only: over 0 while RolloutPlantBuilder.AccumulateSteamEffort runs
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool HookReverser(SteamLocomotive loco, float velocityMps, out float reverser)
        {
            reverser = 0f;
            Rec r;
            if (!_recs.TryGetValue(loco, out r)) return false;
            Rec lead = Hooked(loco, r);
            if (lead == null) { if (r.Trimmed && InTable <= 0) Untrim(loco, r); return false; }
            double mph = Math.Abs(velocityMps) * 2.23694;
            int planK = PlanStep(r, lead, mph);
            if (InTable > 0 || !StateManager.IsHost) { reverser = planK / 20f; return true; }
            reverser = Rule.Split(Notch(lead.Loco), mph, planK, r.Sh, r.Low, r.MaxMph, out float _) / 20f;
            Trim(loco, r);
            return true;
        }

        // The record whose drop-down this engine works to right now, or null: Hook Up on, a lead whose orders are live, and for a
        // follower its own multiple-unit switch read now (the orders' observer clears AeOn at once,
        // so an engine a player drives, and a follower let off its lead, are never worked by Hook Up in the second before
        // HookStep sees it; the simplified controls ask the same cutoff call).
        private static Rec Hooked(SteamLocomotive loco, Rec r)
        {
            if (!Cfg.Now.HookUp) return null;
            Rec lead = r.HookLead;
            if (lead == null || r.MostPull == null) return null;
            if (!lead.AeOn) return null;
            if (!ReferenceEquals(lead, r) && !IsMu(loco)) return null;
            return (object)lead.Loco == null ? null : lead;
        }

        // The table's own reverser step at this speed: the ladder at this engine's pressure, dropped down as its lead is, on
        // the 0.05 grid as the game rounds it.
        private static int PlanStep(Rec r, Rec lead, double mph) => Rule.GridOf(HookUp.Reverser(mph, r.Crun, lead.Hook.K, r.MostPull));

        // The Auto Engineer drives this engine, or the lead it follows, and Hook Up is not working it by the rule (the Auto Engineer
        // is not charged for what it doesn't understand): it runs the game's own way, a long cutoff and the notch
        // for a regulator, and cannot learn the crew's habit, so the throttle's cost is not charged. A player's engine, and a follower of
        // a player's engine, are charged. The lead is found up the chain of followers whose switch is on (the nearest source of each, as
        // the game finds it); a diesel in the chain ends the walk (its orders aren't watched here).
        private static bool AeGameWay(SteamLocomotive loco, Rec r)
        {
            if (Hooked(loco, r) != null) return false;
            Rec cur = r;
            for (int hop = 0; hop < 8 && cur != null; hop++)
            {
                if (cur.AeOn) return true;
                if ((object)cur.Loco == null || !IsMu(cur.Loco) || !(cur.MuLead is SteamLocomotive next) || !_recs.TryGetValue(next, out cur)) return false;
            }
            return false;
        }

        // The Auto Engineer's notch: the engine's throttle property (LocomotiveControlHelper.Throttle, what its planner sets and
        // reads back), never the engine's regulator field.
        internal static readonly string ThrottleKey = PropertyChange.KeyForControl(PropertyChange.Control.Throttle);
        private static float Notch(BaseLocomotive loco)
        {
            Value v = loco.KeyValueObject[ThrottleKey];
            return v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int
                ? Math.Max(0f, Math.Min(1f, v.FloatValue)) : 0f;
        }

        // Host: the engine's regulator field for the reverser it has now, so its pull is the notch's pull by the planner's table
        // (Rule.Trim). The field is the engine's own (SteamEngine.regulator: the pull, the cab's lever, the exhaust); the
        // throttle property stays the Auto Engineer's notch.
        private static void Trim(SteamLocomotive loco, Rec r)
        {
            if (!StateManager.IsHost) return;
            Rec lead = Hooked(loco, r);
            if (lead == null) { if (r.Trimmed) Untrim(loco, r); return; }
            SteamEngine e = loco.engine;
            double mph = Math.Abs(loco.velocity) * 2.23694;
            float reg = Rule.Trim(Notch(lead.Loco), mph, PlanStep(r, lead, mph), Math.Abs(e.reverser), r.MaxMph);
            if (e.regulator != reg) e.regulator = reg;
            r.Trimmed = true;
        }

        // What a multiple-unit follower copies from its source (Hooks.MuThrottle): for an engine whose regulator the
        // mod has trimmed, its notch (the throttle property), not the trimmed field the game's getter gives. A follower of any kind then
        // gets the notch the planner assumed (a diesel's RoundToInt(x 8), a third engine's copy of an uncut follower), and the follower's
        // property changes only when the notch does.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float MuNotch(LocomotiveControlAdapter source, float game)
        {
            if (!(source is SteamLocomotiveControl sc)) return game;
            SteamLocomotive l = sc.locomotive;
            Rec r;
            if ((object)l == null || !_recs.TryGetValue(l, out r) || !r.Trimmed) return game;
            return Notch(l);
        }

        // The regulator back where the game has it: the engine's own throttle property.
        private static void Untrim(SteamLocomotive loco, Rec r)
        {
            r.Trimmed = false;
            SteamEngine e = loco.engine;
            if ((object)e == null) return;
            float own = Notch(loco);
            if (e.regulator != own) e.regulator = own;
        }

        // The Auto Engineer let go of this engine: it and the followers that worked to it get their regulators back now, not a
        // second later.
        private static void Release(Rec r)
        {
            if (r.Trimmed && (object)r.Loco != null) Untrim(r.Loco, r);
            for (int i = 0; i < r.Partners.Count; i++)
            {
                Rec pr;
                if (r.Partners[i] is SteamLocomotive st && _recs.TryGetValue(st, out pr) && pr.Trimmed && ReferenceEquals(pr.HookLead, r)) Untrim(st, pr);
            }
        }

        // The game set this engine's regulator from its throttle property (Hooks.AfterThrottle, on the game's own setter,
        // called by the property's observer). For the Auto Engineer's
        // own engine that is a new notch: the reverser goes where the rule has it for that notch now (through the game's own
        // control helper, so every machine and the save see it), then the regulator is trimmed. For a follower the property is
        // its lead's regulator: trimmed to its own.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ThrottleSet(SteamLocomotive loco)
        {
            if (!StateManager.IsHost) return;
            Rec r;
            if (!_recs.TryGetValue(loco, out r)) return;
            Rec lead = Hooked(loco, r);
            if (lead == null) { r.Trimmed = false; return; }   // the game has just set the regulator to the property: nothing to put back
            if (ReferenceEquals(lead, r))
            {
                float n = Notch(loco);
                double mph = Math.Abs(loco.velocity) * 2.23694;
                float cur = loco.engine.reverser;
                if (n > Rule.ClosedNotch && Math.Abs(cur) >= 0.1f)
                {
                    float want = Rule.Split(n, mph, PlanStep(r, lead, mph), r.Sh, r.Low, r.MaxMph, out float _) / 20f;
                    if (Math.Abs(cur) != want) loco.ControlHelper.Reverser = cur < 0f ? -want : want;
                }
            }
            Trim(loco, r);
        }

        // The game set this engine's reverser from its property (Hooks.AfterReverser): the
        // regulator is trimmed for it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ReverserSet(SteamLocomotive loco)
        {
            if (!StateManager.IsHost) return;
            Rec r;
            if (_recs.TryGetValue(loco, out r) && r.HookLead != null) Trim(loco, r);
        }

        // The Auto Engineer's starting throttle (Hooks.AfterStartThrottle): the gentle start for a steam engine with a
        // record and the walk's figures; the game's own figure otherwise.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float GentleStart(AutoEngineer ae, float targetMps, float aggressiveness, float game)
        {
            Cfg c = Cfg.Now;
            if (!c.HookUp || !StateManager.IsHost) return game;
            if (!(ae.Locomotive is SteamLocomotive loco)) return game;
            Rec r;
            if (!_recs.TryGetValue(loco, out r) || double.IsNaN(r.GroupTeNow)) return game;
            double now = TimeWeather.Now.TotalSeconds;
            if (now - r.StartLast > 5.0 || now < r.StartLast || double.IsNaN(r.StartT)) r.StartT = now;   // a new start
            r.StartLast = now;
            double mph = Math.Abs(loco.velocity) * 2.23694;
            double still = mph < HookUp.StoppedMph ? now - r.StartT : 0.0;
            return HookUp.StartThrottle(game, aggressiveness, Math.Abs(targetMps) * 2.23694, mph, r.StartFlatLb, r.GroupTeNow, still, HookUp.GradeLb(r.GravityLb, targetMps));
        }

        // The fuel car's loads, read as the game's GetLoadInfo(string, out int) reads them (the first slot
        // whose required load is this one, then by contents) but through cached keys: the game's key, $"load.{slot}"
        // (KeyForLoadInfoSlot), is a new string and a boxed int on every read (64 bytes each, measured in gamecheck), twice a
        // second per engine. A car with no slot requiring the load takes the game's own search each time (no tender the game ships).
        private static readonly string[] LoadKeys = MakeLoadKeys(16);
        private static string[] MakeLoadKeys(int n)
        {
            var k = new string[n];
            for (int i = 0; i < n; i++) k[i] = CarOpsExtensions.KeyForLoadInfoSlot(i);
            return k;
        }

        internal static int SlotFor(Car car, string id)
        {
            List<LoadSlot> slots = car.Definition.LoadSlots;
            if (slots == null) return -1;
            for (int i = 0; i < slots.Count; i++)
            {
                string want = slots[i].RequiredLoadIdentifier;
                if (!string.IsNullOrEmpty(want) && want == id) return i;
            }
            return -1;
        }

        // The debug line only (DebugLog.On): the tender's coal now, lb (NaN with no tender or on any failure). Never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double TenderCoal(SteamLocomotive loco)
        {
            try
            {
                Car fuel = Reflect.FuelCar(loco);
                if ((object)fuel == null) return double.NaN;
                string id = loco.LocoDefinition.FuelLoadId;
                return LoadAt(fuel, id, SlotFor(fuel, id), out int _);
            }
            catch (Exception) { return double.NaN; }
        }

        internal static float LoadAt(Car car, string id, int slot, out int slotOut)
        {
            if (slot < 0 || slot >= LoadKeys.Length) return car.GetLoadInfo(id, out slotOut)?.Quantity ?? 0f;
            slotOut = slot;
            return CarLoadInfo.FromPropertyValue(car.KeyValueObject[LoadKeys[slot]])?.Quantity ?? 0f;
        }

        // Host: the empty tender (Tender.Decide): the time the coal ran out is saved (the fire then makes nothing: Tick's
        // `generating`); 30 game minutes later it goes Out; a refill keeps it; no water drops it at once.
        private static void TenderStep(SteamLocomotive loco, Rec r, double now, bool hasCoal, bool hasWater)
        {
            KeyValueObject kv = loco.KeyValueObject;
            double dry = State.ReadDry(kv);
            TenderAct act = Tender.Decide(hasCoal, hasWater, r.S.Mode, dry, now);
            double mark = dry;
            BoilerState was = r.S; double coalWas = DebugLog.On && (act == TenderAct.OutNow || act == TenderAct.OutAtDryEnd) ? TenderCoal(loco) : double.NaN;
            switch (act)
            {
                case TenderAct.None: return;
                case TenderAct.MarkDry: mark = now; break;
                case TenderAct.ClearDry: mark = double.NaN; break;
                case TenderAct.OutNow:
                case TenderAct.OutAtDryEnd:
                    // round I: out of coal the fireman can't shovel, so a live bed burns down as under Out (OutBurn keeps a measured bed); no water drops it at once
                    r.S = act == TenderAct.OutAtDryEnd ? Balance.OutBurn(r.B, r.S, r.Last.Fire, Cfg.Now.OutMin, Cfg.Now.BankMin, true)
                                                       : Balance.Change(r.B, r.S, FireMode.Out, Cfg.Now.OutMin, Cfg.Now.BankMin);
                    mark = double.NaN;
                    break;
            }
            WriteDry(kv, mark);
            if (act == TenderAct.OutNow || act == TenderAct.OutAtDryEnd)
            {
                PublishBoiler(loco, r, now);
                if (DebugLog.On) Dbg.FireChange(loco.id, "tender-dry", (int)was.Mode, (int)r.S.Mode, 0, was, r.S, coalWas, TenderCoal(loco));
            }
        }

        // This second's draw per hour (`total`, what the window shows) and what this step costs (`step`, lb and gal, and the
        // steam drawn). With fire states on, one step of the heat balance (Balance.Step) over the game step: the working steam
        // for at most a few seconds, the pump for the seconds it made air and its leak make-up, the dynamo for the seconds the
        // game ran it, the whistle for the time it blew; the coal is the fire's, the water every lb of steam drawn and blown.
        private static void Draws(SteamLocomotive loco, Rec r, Cfg c, FireMode mode, double p, double pf, bool canMove,
                                  bool generating, bool had, double dt, float realDt, out Burn.Draw total, out Burn.Draw step)
        {
            var w = new Burn.Work();
            SteamEngine eng = loco.engine;
            double extra = Cocks(loco, r, c, TimeWeather.Now.TotalSeconds);
            double ihp = 0, rate = 0;
            r.Throttle = 1.0;
            r.Pull = 1.0;
            r.Working = false;   // The heat cut reads it next second; the steam model's work (Honest steam on) sets it below
            if (canMove && c.Honest)
            {
                // Each engine set's own pull at its own driving wheels' speed: a slipping set turns its
                // wheels, and uses its steam, at the wheels' speed, not the train's (the game computes the pull there too).
                // With no wheel state yet, the train's speed.
                double trainMph = Math.Abs(loco.velocity) * 2.23694;
                DriverWheelState[] wheels = Reflect.Wheels(loco);
                double hp = 0, mainMph = trainMph;
                for (int i = 0; i < r.Engines.Length; i++)
                {
                    int k = r.EngineIdx != null && i < r.EngineIdx.Length ? r.EngineIdx[i] : i;
                    double mph = wheels != null && k >= 0 && k < wheels.Length ? Math.Abs(wheels[k].WheelVelocity) * 2.23694 : trainMph;
                    if (i == 0) mainMph = mph;
                    hp += Math.Abs(r.Engines[i].tractiveEffort) * mph / Burn.HpLbfMph;
                }
                double cutoff = TrainMath.ReverserToCutoff(Math.Abs(eng.reverser));
                bool sh = Superheated(loco, r);
                if (r.Fireless) p = Math.Min(p, r.Pmax);   // A fireless engine's cylinders take steam through a reducer at the engine's working pressure
                double pw = c.Fire ? p : r.Pmax;
                // The throttle's cost at the engine's own regulator and cutoff (Rule.Throttle), at every cutoff
                double throttle = Rule.Throttle(eng.regulator, Math.Abs(eng.reverser), sh);
                if (throttle != 1.0 && AeGameWay(loco, r)) throttle = 1.0;
                // A compound's work uses CompoundSteam of the simple engine's steam (the pull and the ihp shown are the real ones)
                double kc = r.Compound ? Burn.CompoundFor(sh) : 1.0;
                w = Burn.Working(hp * kc, cutoff, mainMph, throttle, pw, sh, r.Grate, false, extra);
                if (r.B != null && r.B.Rich) w = Burn.Rescale(w, r.B.RateFactor, r.B.Gain, r.Grate);   // a modern boiler: its steam rate and its evaporation
                r.Working = w.Steam > 0.0;
                ihp = hp / Burn.MachineEff;
                rate = hp > 0 ? Burn.PerIhp(pw, sh, cutoff, mainMph, throttle) * kc * (1.0 + Math.Max(0.0, extra)) : 0;
                if (r.B != null && r.B.Mod) rate *= r.B.RateFactor;
                r.Throttle = hp > 0 ? throttle : 1.0;
            }
            else if (canMove)
            {
                // honest rates off: the game's own working draw, as it would have charged it
                double m = Reflect.Multiplier(loco);
                double gps = eng.WaterConsumptionRate * m;
                w.Water = gps * 3600.0;
                w.Steam = w.Water * Burn.LbPerGal;
                w.Coal = eng.CoalConsumptionRate * m * 3600.0;
            }
            // the booster's steam while it is cut in (BoosterHook.SteamLbH: 0 when it is out or has none), drawn as working steam: its water, and its coal at the whole draw's evaporation
            double boost = canMove && had ? BoosterHook.SteamLbH(loco, r) : 0.0;
            if (boost > 0.0) { w = Burn.AddSteam(w, boost, r.Grate); r.Working = true; }
            r.Ihp = ihp; r.SteamRate = rate;
            double wdt = Clock.WorkStep(dt);
            if (!c.Fire)
            {
                total = new Burn.Draw { Coal = w.Coal, Water = w.Water, Steam = w.Steam, Making = w.Steam };
                step = new Burn.Draw { Coal = w.Coal * wdt / 3600.0, Water = w.Water * wdt / 3600.0, Steam = w.Steam * wdt / 3600.0 };
                return;
            }
            double fdt = Clock.FireStep(dt);
            var air = loco.air as LocomotiveAirSystem;
            // the pump: only while it makes air (#9: running, and the game lets it fill)
            bool makesAir = (object)air != null && air.HasFuel && air.compressorRate > 0f;
            bool pumpOn = makesAir && air.compressorRunning;
            Reservoir main = (object)air == null ? null : air.MainReservoir;
            double pumpSec = !pumpOn ? 0
                : Burn.PumpSeconds(true, realDt, dt, main == null ? double.NaN : main.Pressure, air.compressorLimitUpper, air.compressorRate);
            // The leaks are real now (AirLeaks takes the air out of the cars), so the pump runs more and this charge, for the seconds it runs, pays for them; no synthetic leak steam
            double pumpLb = Burn.PumpLb(r.PumpDraws, pf, pumpSec);
            // the dynamo: as the game shows it (#6)
            bool still = Math.Abs(loco.velocity) < 0.01f, skip = Clock.IsSkip(dt, realDt);
            double dynSec = Burn.DynamoSeconds(r.Dynamo, mode, loco.IsIdle, canMove, still, skip, fdt);
            // the whistle (#8): the horn-seconds since the last step (an observer of the game's horn value), at most a working step
            double hornSec = Math.Min(HornSeconds(r, TimeWeather.Now.TotalSeconds), wdt);
            // The donor pays what the hose took at no more than the hose can pass (Share.HoseFull at its own pressure). A receiver's take over a skip (minutes of game time in one step) reaches a
            // donor that already stepped the jump without it, so paying it all in the next second would be a burst the hose never made (in one log the fire flared and made 52,000 lb/h a minute later);
            // the rest is paid on the next seconds. The steam is the same, only when it is paid.
            r.GiveDebt += r.GivePend; r.GivePend = 0.0;
            double giveLb = r.GiveDebt;
            if (giveLb > 0 && fdt > 0)
            {
                double room = Share.HoseFull(SteamTable.PsigAt(r.S.T), Share.SizeOf(Main.Settings.steamHoseSize)) * fdt / 3600.0;
                if (giveLb > room) giveLb = room;
            }
            r.GiveDebt -= giveLb;   // Steam this engine gave a coupled engine since its last step, drawn like any auxiliary steam
            r.GiveUsed = had && fdt > 0 ? giveLb / fdt * 3600.0 : 0.0;
            double heatLb = r.HeatLbH * fdt / 3600.0;   // The steam this engine's heated cars drew over the step (PaxHeat), drawn like any auxiliary steam
            double auxLb = pumpLb + Burn.DynamoSteamLbH * dynSec / 3600.0 + Burn.WhistleLbPerSec(r.Te0) * pf * hornSec + giveLb + heatLb;
            var x = new BalanceIn
            {
                Generating = generating && had, WorkSteam = had ? w.Steam : 0, WorkSeconds = wdt, AuxLb = had ? auxLb : 0,
                DraftSteam = r.Draft,   // the game has no blower control, so an Out bed is drawn by the engine's work alone; a hot engine's steam is a blower (Warm)
                AirAt = r.B.Wx.On ? Outdoor.AirAt : null, AtHours = (TimeWeather.Now.TotalSeconds - fdt) / 3600.0,   // Weather: each part of the step in the air of its own time (a skip across a night cools as the night did)
            };
            r.Generated = x.Generating;
            double before = SteamTable.PsigAt(r.S.T) - r.WarmDPsi;   // The hose's rise just before this step is part of the rate
            r.WarmDPsi = 0.0;
            BalanceOut o;
            if (double.IsNaN(r.Wake)) o = Balance.Step(r.B, ref r.S, x, fdt);
            else
            {
                // Wake up: the step lights the fire at the moment its light time comes, inside the step (House.Step), so a Sleep that
                // passes it arrives as the same time played in seconds does. The lit part's inputs: a fire with coal to burn, and the
                // auxiliaries as a Hot fire has them (the dynamo never runs while Banked).
                BalanceIn xl = x;
                if (mode != FireMode.Hot)
                {
                    xl.Generating = had;
                    xl.AuxLb = had ? pumpLb + Burn.DynamoSteamLbH * Burn.DynamoSeconds(r.Dynamo, FireMode.Hot, loco.IsIdle, canMove, still, skip, fdt) / 3600.0
                                     + Burn.WhistleLbPerSec(r.Te0) * pf * hornSec + heatLb : 0;
                }
                BoilerState wasWake = r.S;
                o = House.Step(r.B, ref r.S, x, xl, fdt, TimeWeather.Now.TotalSeconds, r.Wake, r.WakeFuel, c.OutMin, c.BankMin, out int fired);
                if (DebugLog.On && r.S.Mode != wasWake.Mode) Dbg.FireChange(loco.id, "wake", (int)wasWake.Mode, (int)r.S.Mode, 0, wasWake, r.S, double.NaN, TenderCoal(loco));
                if (fired != House.Waiting) WakeDone(loco, r, TimeWeather.Now.TotalSeconds, fired, fired == House.NotLit ? r.WakeFuel : House.LackNone, wasWake.Mode);
            }
            if (fdt > 0) r.RateU = Balance.Smooth(r.RateU, (SteamTable.PsigAt(r.S.T) - before) / fdt * 3600.0, fdt);
            r.Last = o;
            r.Eta.Update(o.Net, r.WarmBtuH, r.ShareOn, EtaAvg.KeyOf(r.S.Mode, r.S.Pace, x.Generating, r.S.T < r.B.Target(r.S.Mode) - 0.5), fdt);
            r.Pull = 1.0 - o.Short;   // The pull follows the steam the engine could draw
            // the tender's water is what the injector put in (less than the steam while the fireman borrows from the glass,
            // more while he repays it) and the steam blown off
            total = new Burn.Draw { Coal = o.CoalRate, Water = (o.FeedRate + o.BlowRate) / Burn.LbPerGal, Steam = o.SteamRate, Making = o.Making };
            step = new Burn.Draw { Coal = o.Coal, Water = (o.Fed + o.Blown) / Burn.LbPerGal, Steam = o.Steam };
        }

        // Host, once a second: the cylinder cocks (#1). The game's own key (the Auto Engineer opens them on a start;
        // a player toggles them). The condensate is set as they open, from how
        // long they were shut (the game's puff). Returns the extra working steam fraction.
        private static double Cocks(SteamLocomotive loco, Rec r, Cfg c, double now)
        {
            Value v = loco.KeyValueObject[CockKey];
            bool open = v.Type == KeyValue.Runtime.ValueType.Bool && v.BoolValue;
            if (open && !r.CocksOpen) r.Condensate = Burn.Condensate(double.IsNaN(r.CocksClosedAt) ? double.NaN : now - r.CocksClosedAt);
            if (!open && (r.CocksOpen || double.IsNaN(r.CocksClosedAt))) r.CocksClosedAt = now;
            r.CocksOpen = open;
            if (!open) return 0;
            bool byAe = new AutoEngineerPersistence(loco.KeyValueObject).Orders.Enabled;
            return Burn.CockExtra(true, byAe, r.Condensate, c.RestartPct, c.CocksPct);
        }

        internal static readonly string CockKey = PropertyChange.KeyForControl(PropertyChange.Control.CylinderCock);
        internal static readonly string HornKey = PropertyChange.KeyForControl(PropertyChange.Control.Horn);

        // ---- the underblown whistle (every machine: sound is each computer's own) ----
        // How many engines' whistles hold less than their cord right now: the cab cord's read (Cord) has nothing to do while it
        // is 0, which is nearly always (that read runs every frame for every engine whose cab is loaded).
        internal static int Underblown;

        // The game is setting an engine's whistle input to `cord` (LocomotiveControlAdapter.Horn's setter, called by the
        // locomotive's own observer of its horn property on every machine): what the whistle gets.
        // A steam engine this machine has ticked: the cord times the share its boiler's pressure gives (Burn.WhistleInput);
        // anything else (a diesel's horn, an engine not met yet, the setting off): the cord. The share is the one in force when
        // the cord moves; a cord held still keeps it, and so does the pitch (round 5: Tune). No allocation: a cast, a table
        // read, a few floats (a player met for the first time is put in the table once).
        internal static float Blow(RollingStock.LocomotiveControlAdapter adapter, float cord)
        {
            var steam = adapter as RollingStock.Steam.SteamLocomotiveControl;
            if ((object)steam == null) return cord;
            SteamLocomotive loco = steam.locomotive;
            Rec r;
            if ((object)loco == null || !_recs.TryGetValue(loco, out r)) return cord;
            float share = Main.Settings.whistleFollowsPressure && Cfg.Now.Fire ? r.Blow : 1f;
            float sent = share >= 1f ? cord : Burn.WhistleInput(cord, share);
            bool was = r.CordSent != r.Cord, now = sent != cord;
            if (was != now) Underblown += now ? 1 : -1;
            if (cord > 0f)
            {
                float flat = share >= 1f ? 0f : r.Flat;
                bool fresh = r.Cord <= 0f;
                if (fresh || flat != r.CordFlat) Tune(r, flat, fresh);
                Voice(adapter, r);
            }
            r.Cord = cord; r.CordSent = sent;
            return sent;
        }

        // ---- the pitch apart from the loudness ----
        // How many engines' whistles were last pulled flat: the two pitch hooks (every frame for every whistle and horn player)
        // have nothing to do while it is 0.
        internal static int Flats;

        // The cord was pulled, or moved while held, at a pressure that makes the whistle `flat` cents flat (0: its own pitch).
        // A pull from silence starts on its note, and a whistle going back to its own pitch does so at once (so "no figure in
        // force" always means "the game's ratio, untouched"); a figure that changes while the whistle sounds is glided to (Slide).
        private static void Tune(Rec r, float flat, bool fresh)
        {
            if ((r.CordFlat != 0f) != (flat != 0f)) Flats += flat != 0f ? 1 : -1;
            r.CordFlat = flat;
            if (fresh || flat == 0f) { r.Glide = flat; r.Ratio = flat == 0f ? 1f : (float)Burn.WhistleRatio(flat); r.GlideAt = 0; }
        }

        // The whistle player the adapter's cord drives (LocomotiveAudio.AudioInputControl: the synth's player or the legacy
        // one, whichever the engine's WhistleController bound), noted against the engine's record. Only a steam engine's
        // adapter gets here (Blow), so a diesel's horn player is never in the table.
        private static void Voice(RollingStock.LocomotiveControlAdapter adapter, Rec r)
        {
            RollingStock.LocomotiveAudio audio = adapter.audio;
            object player = (object)audio == null ? null : audio.AudioInputControl;
            if (player == null || ReferenceEquals(player, r.Player)) return;
            r.Player = player;
            Rec known;
            if (!_players.TryGetValue(player, out known)) _players.Add(player, r);
        }

        // A whistle or horn player's frequency ratio for this frame (the synth's own Doppler figure, or 1 for the legacy
        // player's pitch): times the ratio of the engine's flat figure when the player is a steam whistle last pulled flat,
        // as it is otherwise. No allocation: a table read, a compare, a multiply; the glide's arithmetic only while it moves.
        internal static float Pitch(object player, float ratio)
        {
            Rec r;
            if (!_players.TryGetValue(player, out r) || r.CordFlat == 0f) return ratio;
            if (r.Glide != r.CordFlat) Slide(r, System.Diagnostics.Stopwatch.GetTimestamp());
            return ratio * r.Ratio;
        }

        // The glide's next move, by the real time since its last one (Burn.WhistleGlide; `now` in Stopwatch ticks; the first
        // call after a change only starts the clock).
        internal static void Slide(Rec r, long now)
        {
            double dt = r.GlideAt == 0 ? 0.0 : (now - r.GlideAt) / (double)System.Diagnostics.Stopwatch.Frequency;
            float g = (float)Burn.WhistleGlide(r.Glide, r.CordFlat, dt);
            r.GlideAt = g == r.CordFlat ? 0 : now;
            if (g != r.Glide) { r.Glide = g; r.Ratio = (float)Burn.WhistleRatio(g); }
        }

        // The game is reading the whistle input back to place the cab's cord (every frame while the cab is
        // loaded): the cord as it was pulled, not the lesser figure the mod gave the whistle, and only when what is read is that
        // figure (so a whistle the game set again by itself, or one bound anew, reads as the game has it).
        internal static float Cord(RollingStock.LocomotiveControlAdapter adapter, float read)
        {
            var steam = adapter as RollingStock.Steam.SteamLocomotiveControl;
            if ((object)steam == null) return read;
            SteamLocomotive loco = steam.locomotive;
            Rec r;
            if ((object)loco == null || !_recs.TryGetValue(loco, out r)) return read;
            if (r.CordSent != r.Cord) { try { Dead.Plume(loco, r); } catch (Exception) { } }   // The game's steam plume follows the cord as pulled: scaled here by the same share as the sound, for the cab that is loaded
            return r.CordSent != r.Cord && read == r.CordSent ? r.Cord : read;
        }

        // Host: follow the game's horn value (#8), once per session: the game's own key, written by the cab, the keyboard and
        // the Auto Engineer's blasts (1 then 0) through the car's property change.
        private static void WatchHorn(SteamLocomotive loco, Rec r)
        {
            if (r.HornObserver != null) return;
            ObserveHorn(loco, r);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ObserveHorn(SteamLocomotive loco, Rec r)
        {
            Value v0 = loco.KeyValueObject[HornKey];
            r.HornV = v0.IsNull ? 0f : HornValue(v0);
            r.HornT = TimeWeather.Now.TotalSeconds;
            r.HornObserver = loco.KeyValueObject.Observe(HornKey, v =>
            {
                try
                {
                    double t = TimeWeather.Now.TotalSeconds;
                    if (!double.IsNaN(r.HornT) && t > r.HornT) r.HornAcc += r.HornV * Math.Min(t - r.HornT, Clock.MaxWorkStep);
                    r.HornV = v.IsNull ? 0f : HornValue(v);
                    r.HornT = t;
                }
                catch (Exception failure) { Hooks.Failed("the whistle", failure); }
            }, false);
        }

        private static float HornValue(Value v) =>
            v.Type == KeyValue.Runtime.ValueType.Float || v.Type == KeyValue.Runtime.ValueType.Int || v.Type == KeyValue.Runtime.ValueType.Bool
                ? Math.Max(0f, Math.Min(1f, v.FloatValue)) : 0f;

        private static double HornSeconds(Rec r, double now)
        {
            double s = r.HornAcc;
            if (!double.IsNaN(r.HornT) && now > r.HornT) s += r.HornV * Math.Min(now - r.HornT, Clock.MaxWorkStep);
            r.HornAcc = 0; r.HornT = now;
            return s;
        }

        // Host: the draw for the window on a client, written only when the shown figure changes and at most every 10 game s.
        // Written only while the game is open to other players (Multiplayer.HostingState): nothing reads it in single player.
        // Network.Multiplayer.HostingState (public static; enum Closed, Opening, Open,
        // HostingState.cs) is Closed in single player.
        internal static void Publish(IKeyValueProperties kv, Rec r, double now, double coal, double water, double fuel, double steam, double making)
        {
            if (Network.Multiplayer.HostingState == Network.HostingState.Closed)
            {
                r.ShownCoal = r.ShownWater = r.ShownFuel = r.ShownSteam = r.ShownMaking = -1; r.ShownAt = double.NegativeInfinity;   // write at once when it opens
                return;
            }
            double sc = State.Shown(coal), sw = State.Shown(water), sf = State.Shown(fuel), ss = State.Shown(steam), sm = State.Shown(making);
            if (sc == r.ShownCoal && sw == r.ShownWater && sf == r.ShownFuel && ss == r.ShownSteam && sm == r.ShownMaking) return;
            if (now - r.ShownAt < PublishEvery && now >= r.ShownAt) return;
            r.ShownCoal = sc; r.ShownWater = sw; r.ShownFuel = sf; r.ShownSteam = ss; r.ShownMaking = sm; r.ShownAt = now;
            State.WriteDraw(kv, coal, water, fuel, steam, making);
        }

        // Host, from BeforeCommand: an order that moves, a banked fire, a train over twice the engine's own weight: the crew opens the fire up to Hot
        // (Control.Take, the player's own Banked to Hot path and cost) and says so once, through the planner's own Say (a message to every player, host only:
        // BeforeCommand is). Read once per order, never per second; no state kept: the fire is Hot after it, so the next order finds nothing banked and the
        // rule can't flap or repeat. Cars coupled later are met at the next order. A Hot or Out engine, a speed of 0 and an engine nobody ordered are never reached.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HeavyBank(AutoEngineerPlanner planner, SteamLocomotive loco, Rec r, int speed)
        {
            double trail = TrailingLb(loco);
            double own = loco.Weight;
            if (!BankedTrain.TooHeavy(r.S.Mode, trail, own)) return;
            string why = Control.Take(loco, Requests.Hot);
            if (DebugLog.On) Dbg.BankedHeavy(loco.id, trail, own, why, speed);
            if (!Requests.Landed(why)) return;
            try { planner.Say(BankedTrain.Say); }
            catch (Exception failure) { Main.WarnOnce("fail-heavy-bank-say", "Realistic Steam and Fuel Use: the heavy train's message couldn't be posted (logged once): " + PathClean.CleanText(failure.ToString(), 2000)); }
        }

        // Every pound coupled to the engine, either end, but its own tender (the fuel car when that is another car: a tank engine has none). The same walk as Walk's.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static double TrailingLb(SteamLocomotive loco)
        {
            if ((object)loco.set == null) return 0.0;
            Car fc = Reflect.FuelCar(loco);
            Car tender = ReferenceEquals(fc, loco) ? null : fc;
            double lb = 0.0;
            foreach (Car.LogicalEnd end in Ends)
            {
                Car cur = loco;
                for (int n = 0; n < 1000; n++)
                {
                    Car next = cur.CoupledTo(end);
                    if ((object)next == null || ReferenceEquals(next, loco)) break;
                    if (!ReferenceEquals(next, tender)) lb += next.Weight;
                    cur = next;
                }
            }
            return lb;
        }

        // Host, from the HandleCommand prefix (Hooks.BeforeAeCommand), before the orders are written: the only thing done here is HeavyBank, a banked fire under a
        // train over twice the engine's own weight. Every order is otherwise left to the game: the mod never judges, keeps, restores or ends an Auto Engineer order.
        // An engine that can't move (fire out, no steam, a fireless engine with none) is stopped by the planner's own fuel check, which says its line and zeroes
        // the order's speed; the order is given again when the engine is ready. An Out fire is never lit here.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void BeforeCommand(AutoEngineerPlanner planner, AutoEngineerMode mode, int cmdMph)
        {
            if (!Cfg.Now.On || !StateManager.IsHost || !Cfg.Now.Fire) return;
            if (!(Reflect.PlannerLoco(planner) is SteamLocomotive loco) || (object)loco.engine == null) return;
            Rec r = Find(loco);
            if (r == null) return;
            int speed = Math.Min(cmdMph, mode.MaxSpeedMph());   // what HandleCommand writes
            Load(loco, r, TimeWeather.Now.TotalSeconds);
            if (mode != AutoEngineerMode.Off && speed > 0 && r.S.Mode == FireMode.Banked) HeavyBank(planner, loco, r, speed);
        }

        // The Auto Engineer's words (Hooks.BeforeSay, BeforeNotice): the reason in our own words when it is the mod's fire that
        // stopped this engine, null otherwise, so the game's own words stand (a real empty tender, the mod off, fire states
        // off, a diesel). Read fresh on the host: the tender must hold coal and water, and the fire must not let it move.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string FireStop(BaseLocomotive loco, bool chat)
        {
            var steam = loco as SteamLocomotive;
            Cfg c = Cfg.Now;
            if ((object)steam == null || !c.On || !c.Fire || (object)steam.engine == null) return null;
            Rec r = Find(steam);
            if (r == null) return null;
            Car fuel = Reflect.FuelCar(steam);
            if ((object)fuel == null) return null;
            float coal = fuel.GetLoadInfo(steam.LocoDefinition.FuelLoadId, out int _)?.Quantity ?? 0f;
            float water = fuel.GetLoadInfo("rr/water", out int _)?.Quantity ?? 0f;
            if (!r.Fireless && !(coal > 0.001f && water > 0.001f)) return null;   // A fireless engine has no tender to be empty: a store with no steam in it is the case its own words are for
            if (!r.Known) return null;
            return Text.FireStop(r.S.Mode, r.S.Rising(r.B), r.CanMove, chat, r.Fireless);   // The words only: the planner has stopped the engine and zeroed the order, so the chat line says to give it again
        }

        internal static readonly string HandbrakeKey = PropertyChange.KeyForControl(PropertyChange.Control.Handbrake);

        // AIR UNTIL PRESSURE: a release of a steam engine's own handbrake (Hold.Refuse) is refused while the host's
        // hold flag is on (KeepHold: its main reservoir under the train line's feed pressure, the engine able to make air, and
        // not cut out and not in a charged train);
        // the toast only on the machine that sent it, and it can't undo the refusal. Fire states on only.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool RefuseHandbrake(PropertyChange pc, Game.PlayerId sender)
        {
            Cfg c = Cfg.Now;
            if (!c.On || !c.Fire || pc.Key != HandbrakeKey || pc.Value == null) return false;
            TrainController tc = TrainController.Shared;
            if ((object)tc == null || !tc.TryGetCarForId(pc.ObjectId, out Car car) || !(car is SteamLocomotive loco)) return false;
            if (!(loco.air is LocomotiveAirSystem air)) return false;
            Value v = PropertyValueConverter.SnapshotToRuntime(pc.Value);
            if (v.Type != KeyValue.Runtime.ValueType.Bool && v.Type != KeyValue.Runtime.ValueType.Float && v.Type != KeyValue.Runtime.ValueType.Int) return false;
            if (!Hold.Refuse(true, Hold.IsRelease(v.FloatValue), air.handbrakeApplied, State.ReadHold(loco.KeyValueObject))) return false;
            // the refusal is decided; the toast is only UI, and its failure can't let the release through
            try { if (sender == PlayersManager.PlayerId) UI.Common.Toast.Present(Text.LowAir, UI.Common.ToastPosition.Middle); }
            catch (Exception) { Main.WarnOnce("fail-hold-toast", "Realistic Steam and Fuel Use: the handbrake hold's note couldn't be shown (logged once)"); }
            if (DebugLog.On) Dbg.HandRefused(loco, sender == PlayersManager.PlayerId);   //: one line a refused release
            return true;
        }

        // Would a release of this car's hand brake be refused just now (the tie-down asks before it releases a steam engine's own hand brake, so its own release is
        // never refused, and the player is not told "low air" for something the player did not do)? The same conditions as RefuseHandbrake above.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool HoldOn(Car car)
        {
            Cfg c = Cfg.Now;
            if (!c.On || !c.Fire || !(car is SteamLocomotive) || !(car.air is LocomotiveAirSystem)) return false;
            return State.ReadHold(car.KeyValueObject);
        }

        // For the window and the feed: the boiler as this machine sees it (the host's own; a client's from the host's last
        // write, carried on), its pressure and the psi an hour it moves at, and whether it can start its train.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Look(SteamLocomotive loco, out BoilerState s, out double p, out double pmax, out double u, out bool canMove, out Rec r)
        {
            r = Find(loco) ?? Add(loco);
            pmax = r.Fireless ? r.Pcap : r.Pmax;   // A fireless store reads against its own most
            double now = TimeWeather.Now.TotalSeconds;
            if (!Cfg.Now.Fire) { s = BoilerState.Vanilla(r.B); p = pmax; u = 0; canMove = true; return; }
            if (StateManager.IsHost)
            {
                Load(loco, r, now);
                s = r.S; p = SteamTable.PsigAt(s.T); u = r.RateU; canMove = r.CanMove;
            }
            else
            {
                s = State.ReadView(loco.KeyValueObject, r.B, now, out p, out u);
                r.B.Wx = Outdoor.Client;   // Weather: the host's air, as published (a client has no weather table)
                canMove = !State.ReadNoMove(loco.KeyValueObject);
            }
        }

        // For the window and the feed: whether the pressure is rising (a relight, or a lit fire climbing back to its level,
        // Fire.Climbing), game hours to full pressure (toward Hot only) and until it can start its train (while it can't), NaN when
        // there is none; the relight to Hot from now: its coal and hours. A climb's time is the heat still missing over the heat
        // the fire is putting in now on the host (the recovery at the cap sets it), and the pressure still missing over its rate
        // on a client (the host's carried figure).
        internal static void Outlook(BoilerState s, bool canMove, Rec r, double p, double u, out bool rising, out double toFull, out double toMove,
                                     out double relightCoal, out double relightHours)
        {
            Cfg c = Cfg.Now;
            Boiler b = r.B;
            bool relight = s.Rising(b);
            // A hose is warming it. The host knows the heat going in (r.WarmBtuH, the whole projection is with it); a client only the pressure's climb the host carried
            bool host = StateManager.IsHost;
            double extra = host && c.Fire ? r.Eta.WarmOr(r.WarmBtuH) : 0.0;   // The hose's heat averaged (EtaAvg); a second's reading swung the estimate
            bool warmed = extra > 0 || (!host && s.Mode != FireMode.Hot && u > 0.5);
            // A fireless store reads against its own most (Pcap, the tank's), not the reducer's (Pmax): at 200 psi a hose filling it is climbing, not "at its level"
            double top = r.Fireless ? r.Pcap : r.Pmax;
            double level = s.Mode == FireMode.Hot || warmed ? top : (s.Mode == FireMode.Banked ? b.Tune.BankFraction * r.Pmax : 0.0);
            bool climb = c.Fire && Fire.Climbing(s.Mode, relight, u, p, level, warmed);
            // and the charging point's spout fills the slot, the store jumping with it (FirelessSync), a rise the rate of the pressure never counts
            bool filling = c.Fire && r.Fireless && r.Fill.Filling(TimeWeather.Now.TotalSeconds);
            rising = relight || climb || filling;
            toFull = double.NaN; toMove = double.NaN;
            // the highest the store can go: its fire's target, or for a warmed one the lower of working temperature and the donor's (the hose stops at level)
            double ceil = warmed && !relight ? Math.Min(b.Ts, DonorT(r)) : b.Target(s.Mode);
            if (s.Mode == FireMode.Hot || warmed && !relight)
                toFull = relight ? Balance.HoursTo(b, s, b.Ts, extra) : (climb && b.Ts <= ceil + 1e-6 ? Climb(r, s, b.Ts, p, top, u, extra) : double.NaN);
            if (!canMove)
            {
                double mt = MoveTemp(r);
                toMove = relight ? Balance.HoursTo(b, s, mt, extra) : (climb && mt <= ceil + 1e-6 ? Climb(r, s, mt, p, r.Need * r.Pmax, u, extra) : double.NaN);
            }
            Balance.Quote(b, s, c.OutMin, c.BankMin, out relightCoal, out relightHours, extra);
        }

        // The room a fireless engine's slot has left: the lower of the slot's capacity (the loader stops there, CarLoadTargetLoader.IsFull) and the tank's full charge, less what it holds
        internal static double ChargeRoom(Car fuel, int slot, Rec r, double units)
        {
            double cap = Fireless.Capacity(r.B);
            List<LoadSlot> slots = fuel.Definition.LoadSlots;
            if (slot >= 0 && slots != null && slot < slots.Count) cap = Math.Min(cap, slots[slot].CalculateMaximumCapacity(Fireless.LoadId, fuel));
            return Math.Max(0.0, cap - units);
        }

        // The donor's store temperature while this engine is being warmed from it (the host knows it), else +infinity (a client can't see it).
        private static double DonorT(Rec r)
        {
            if (!StateManager.IsHost || (object)r.ShareDonor == null) return double.PositiveInfinity;
            Rec d = Find(r.ShareDonor);
            return d == null || double.IsNaN(d.S.T) ? double.PositiveInfinity : d.S.T;
        }

        private static double Climb(Rec r, BoilerState s, double goalT, double p, double goalPsi, double u, double extra = 0.0)
        {
            if (StateManager.IsHost) return Balance.HoursClimb(r.B, s, goalT, r.Eta.NetOr(r.Last.Net) + extra);   // The averaged net
            return u > 0 ? Math.Max(0.0, goalPsi - p) / u : double.NaN;
        }

        // The store temperature at which the engine can start its train (the pressure its need asks).
        internal static double MoveTemp(Rec r) => SteamTable.TsatPsig(Math.Max(0.1, r.Need * r.Pmax));
    }
}
