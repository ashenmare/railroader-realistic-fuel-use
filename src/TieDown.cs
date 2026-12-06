using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Physics;

namespace RealisticFuelUse
{
    // The crew ties down a cut it leaves. With real air leaks a parked car's brake cylinder bleeds off (AirLeaks), so a cut left on air alone lets go in time; the game does not move a car at rest,
    // so it stands until something wakes it (the game's own set setter, when a neighbour is coupled on or taken away), and then it rolls. In the base game the cylinder
    // never leaks and the car stands.
    // A STANDING CUT IS TIED WHEN NOTHING IN IT CAN MAKE AIR (CanMakeAir): a steam engine whose fire is lit (Hot or Banked, at any pressure) or a diesel that is running can; a locomotive
    // that can't (steam with the fire Out, a shut-down diesel, a slug, an engine cut out) counts as no locomotive. A cut with one that can is never tied, so an engine raising steam
    // is not held by hand brakes. Cars first, and every dead locomotive's own hand brake on top (the game gives a placed locomotive its independent brake,
    // but that is air and bleeds off with the rest). When something in the cut can make air again the mod's own hand brakes come off, the locomotives' too.
    // THE RULE: a cut with nothing in it that can make air, that has stood for a minute, gets hand brakes, once. How many is the game's own figure, TrainController.CalculateNumHandbrakes (private
    // static: by car count, 1 for 5 to 9 cars, 2 for 10 to 19, 3 for 20 and more, or by the cut's grade force, one for every 5 tons, whichever is more, never
    // under 1); the game's own ceiling of 3 is lifted to the number of cars (its own parameter), so a heavy cut on a steep grade gets what its grade force asks for. Which cars: as the game
    // tops up a cut it leaves (TeleportLoadingIndustry.ApplyHandbrakesToCut): the hand brakes already set count, the missing ones go on the
    // first cars without one, tenders skipped (as TrainController.ApplyHandbrakesAsNeeded skips them). Only what is missing is set; a hand brake is never released here unless
    // this mod set it. The write is the game's own (Car.SetHandbrake).
    // A CUT THAT LOSES CARS (the interchange takes some, a player uncouples some) is a new cut: it is looked at again at once, not after a minute, because the cars that held it may
    // be the ones that left. The cut's size when it was tied is kept on each car for that.
    // THE PLAYER IS OBEYED: a tied cut is not tied again while it stands as the same cut in the same session, so a hand brake the player releases stays off (the cut may roll, as
    // real). When it has moved and stands again it is a cut left standing again, and is tied again. After a load every standing cut is looked at again (below).
    // AN ENGINE COMES: the Auto Engineer will not move a train with a hand brake set outside yard mode ("N handbrakes applied", AutoEngineerPlanner.ShouldStopForPitfall)
    // and in yard mode drags it (a hand brake is three times a full service application, CarAirSystem.CalculateTargetBrakePercent),
    // and nothing in the base game releases one. So when a locomotive is coupled to a cut, the hand brakes THIS MOD set come off (the crew is there); one the
    // player or another mod set is left alone.
    // THE CUT IS A RUN OF COUPLED CARS, AND THE MOD KEEPS NO MEMORY OF IT BUT THE CARS' OWN MARKS. The game's integration set is not the cut, and memory kept per set object ("has an engine / tied / waiting")
    // fails twice. (1) A set also holds cars that merely stand within about 2 m of each
    // other, coupled or not (TrainController.UpdateSetForCar), so an engine stopped beside a cut was "an engine has come". (2) When an engine runs
    // onto a standing cut the game queues the car that MOVED and joins with Union(moved car, other), which keeps the moved
    // car's set and re-homes the other's cars into it: the ENGINE's set survives, its memory already said "engine",
    // so the release never ran, the marks stayed, and a car set down again with a stale mark read as "the same cut, the player released it" and was never tied (a runaway).
    // Now: each look walks every set's cars in order and cuts them where two neighbours are not coupled (both end gears, the game's own test); each
    // run is judged on what it is at that look (Burn.AirLeak.TieVerdict has the table) from its cars' marks, their stopped clocks and whether its locomotives can make air. The only memory in the
    // mod is per LOCOMOTIVE (the same object whatever set it is in): how many looks in a row it has, or has not, made air.
    //  - The mark's cut size carries the stamp of the session that wrote it. Only a size this session wrote for this very cut says "tied, leave it alone". A size from another
    //    session (a load, a mark of 1.6.0 or 1.6.1, a while with the mod or the setting off) decides nothing: it never skips a tie (the cut is tied again when it has stood,
    //    only missing hand brakes are set) and never brings one forward. Cars tied in THIS session that stand in another cut (cars have left or joined) are tied at once.
    //  - An engine coupled to a marked cut releases and clears at EVERY look in which it is ready, never on a change of memory; while it is not ready and the cut moves, the sizes go.
    //  - READY: the mod's hand brakes come off only when a coupled locomotive has been able to make air for Burn.AirLeak.TieLiveLooks looks in a row AND its main reservoir is at the
    //    feed valve pressure (Burn.Hold's line): a relit cut on a grade must not let go with no air to hold it. One look is not enough: the game's default HasFuel true at a load
    //    could release before the mod's first tick. A steam engine's own hand brake waits one step more, for its hold (Untie).
    //  - THE NOTE: the note "this mod set this hand brake" dies at the look that finds that hand brake released, so one the player sets later on that car is the player's.
    // Host only; once a second from the air leaks' own physics hook; no allocation in a look once its tables have grown (the game's count is asked only when a cut is tied).
    internal static class TieDown
    {
        private const int MaxFailures = 5;
        internal const string Key = "_ashenmare.rfu.tied";   // on a car: Burn.AirLeak.TieMark (bit 0 this mod set this car's hand brake; the cut's size when tied; the session's stamp)
        internal static bool Ready;                           // the game's count was found
        internal delegate int CountFn(List<Car> cars, int minimumHandbrakes, int maximumHandbrakes);
        internal static CountFn Count;                        // TrainController.CalculateNumHandbrakes
        private static int _failures;
        private static float _timer;
        private static bool _gap;                             // the mod was not watching (off, stood down, a client) since the last look: every size is another session's now
        internal static int Stamp;                            // this session's stamp (1 to Burn.AirLeak.TieStampMax; a new one at every world load and after every gap)
        // the only memory: each locomotive's looks in a row able to make air or not (Burn.AirLeak.AirLooks), last look's and this look's
        private static Dictionary<object, int> _was = new Dictionary<object, int>(RefEq.Instance), _now = new Dictionary<object, int>(RefEq.Instance);
        private static readonly HashSet<object> Seen = new HashSet<object>(RefEq.Instance);   // the sets walked in this look
        private static readonly List<Car> Cut = new List<Car>();

        // the gate's seams: the stopped clock (Car.StoppedDuration reads Time.fixedTime, native) and the hand brake write (StateManager.ApplyLocal)
        internal static Func<Car, float?> StoppedSeam = null;
        internal static Action<Car, bool> BrakeSeam = null;
        // counts the gate reads: looks made, cuts tied, hand brakes set, hand brakes released, cuts whose sizes were forgotten, notes that died with their hand brake, and the
        // steam engines' own hand brakes the last release left for their hold
        internal static int Looks, Cuts, Set, Released, Forgot, Died, Held;

        internal static bool Live => Ready && Switch.Live && _failures < MaxFailures && Main.Settings.enabled && Main.Settings.tieDownCars && StateManager.IsHost;

        internal static void Reset()
        {
            _failures = 0; _timer = 0f; _gap = false; Looks = Cuts = Set = Released = Forgot = Died = Held = 0; _was.Clear(); _now.Clear(); Seen.Clear(); Cut.Clear();
            NewStamp();
        }

        private static void NewStamp() { Stamp = Burn.AirLeak.TieNextStamp(Stamp, Environment.TickCount ^ (int)(DateTime.UtcNow.Ticks >> 16)); }

        // TrainController.CalculateNumHandbrakes(List<Car>, int, int) is a private static int.
        internal static bool Resolve()
        {
            Ready = false; Count = null;
            try
            {
                MethodInfo m = typeof(TrainController).GetMethod("CalculateNumHandbrakes", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new[] { typeof(List<Car>), typeof(int), typeof(int) }, null);
                if (m == null || m.ReturnType != typeof(int)) return false;
                Count = (CountFn)Delegate.CreateDelegate(typeof(CountFn), m);
                Ready = true;
                return true;
            }
            catch (Exception) { Ready = false; Count = null; return false; }
        }

        private static void Failed(string where, Exception e)
        {
            try
            {
                Main.WarnOnce("fail-tiedown", "Realistic Steam and Fuel Use: " + where + " failed (logged once): " + PathClean.CleanText(e.ToString(), 2000));
                if (++_failures == MaxFailures) Main.Log?.Warning("Realistic Steam and Fuel Use: standing cars are no longer tied down this session after repeated errors");
            }
            catch (Exception) { }
        }

        // every physics step in which the tie-down is not live (from the air leaks' hook): one write. What the cars did meanwhile was not seen.
        internal static void Idle() { _gap = true; }

        // every physics step (from the air leaks' hook): one add and a compare; the look runs when a second has gone by
        internal static void Step(float dt)
        {
            if (!Live) { _gap = true; return; }
            try
            {
                _timer += dt;
                if (_timer < 1f) return;
                _timer = 0f;
                if (_gap) { _gap = false; NewStamp(); _was.Clear(); }   // back after a gap: the sizes on the cars are another session's, the locomotives' air memory starts over
                Look();
            }
            catch (Exception e) { Failed("tying down standing cars", e); }
        }

        private static float? Stopped(Car car) => StoppedSeam != null ? StoppedSeam(car) : car.StoppedDuration;
        private static void Brake(Car car, bool apply) { if (BrakeSeam != null) BrakeSeam(car, apply); else car.SetHandbrake(apply); }
        private static bool Applied(Car car) => (object)car.air != null && car.air.handbrakeApplied;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Look()
        {
            TrainController tc = TrainController.Shared;
            if ((object)tc == null) return;
            IReadOnlyCollection<Car> all = tc.Cars;
            if (all == null) return;
            Looks++;
            _now.Clear(); Seen.Clear();
            List<Car> list = all as List<Car>;
            if (list != null) { for (int i = 0; i < list.Count; i++) One(list[i]); }
            else foreach (Car car in all) One(car);
            Seen.Clear();
            Dictionary<object, int> t = _was; _was = _now; _now = t;   // the locomotives seen this second are next second's memory; one that is gone is forgotten
        }

        // two neighbours in a set's order are coupled when both facing end gears say so (the game's own test, IntegrationSet.AreCouplersConnected)
        private static bool Coupled(Car a, Car b)
        {
            if ((object)a == null || (object)b == null) return false;
            Car.EndGear ea = a.EndGearB, eb = b.EndGearA;
            return ea != null && eb != null && ea.IsCoupled && eb.IsCoupled;
        }

        // a car's set, once a look: its cars in the set's own order (IntegrationSet.Cars, a cached list), cut into runs of coupled cars
        private static void One(Car car)
        {
            if ((object)car == null || car.IsInBardo) return;
            IntegrationSet set = car.set;
            if ((object)set == null || !Seen.Add(set)) return;
            IReadOnlyList<Car> cars = set.Cars;
            if (cars == null) return;
            int n = cars.Count, from = 0;
            for (int i = 0; i < n; i++)
            {
                if (i + 1 < n && Coupled(cars[i], cars[i + 1])) continue;
                Run(cars, from, i + 1);
                from = i + 1;
            }
        }

        // Can this locomotive make air? A steam engine: its fire is lit, Hot or Banked, at any pressure (Out: no). A diesel: its prime mover is running and has fuel (a shut-down one, or one
        // with an empty tank, no). Never a slug, never an engine that is cut out. One with no locomotive air system, or of another kind, is taken by the game's own pump gate (HasFuel); one
        // with no air system to read counts as able, so its cut is never tied.
        internal static bool CanMakeAir(Car c)
        {
            var la = c.air as LocomotiveAirSystem;
            if (Slug.Is(c)) return false;
            if ((object)la == null) return true;
            if (la.IsCutOut) return false;
            var steam = c as SteamLocomotive;
            if ((object)steam != null && Cfg.Now.Fire) return State.ReadMode(steam.KeyValueObject) != FireMode.Out;
            var diesel = c as DieselLocomotive;
            if ((object)diesel != null && (object)diesel.primeMover != null) return diesel.primeMover.Running && diesel.primeMover.HasFuel;
            return la.HasFuel;
        }

        // one cut: cars[from] to cars[to - 1], coupled each to the next
        private static void Run(IReadOnlyList<Car> cars, int from, int to)
        {
            int n = to - from;
            bool air = false, dead = false, ready = false, moving = false, stood = true, bardo = false;
            int sized = 0, same = 0, fresh = 0, ours = 0, readyLooks = 0;
            Car engine = null;
            for (int i = from; i < to; i++)
            {
                Car c = cars[i];
                if ((object)c == null) { bardo = true; continue; }   // a hole in the set's list: the cut is left as it is
                if (c.IsInBardo) bardo = true;
                if (c.IsLocomotive)
                {
                    bool makes = CanMakeAir(c);
                    if (!makes) dead = true;
                    int before;
                    if (!_was.TryGetValue(c, out before)) before = 0;
                    int looks = Burn.AirLeak.AirLooks(before, makes);
                    _now[c] = looks;
                    if (makes)
                    {
                        air = true;
                        var la = c.air as LocomotiveAirSystem;
                        bool main = (object)la != null && (object)la.MainReservoir != null;
                        if (!ready && Burn.AirLeak.TieReady(looks, main, main ? la.MainReservoir.Pressure : 0.0, main ? la.brakeFeedValvePressure : 0.0)) { ready = true; engine = c; readyLooks = looks; }
                    }
                }
                float? s = Stopped(c);
                if (!s.HasValue) moving = true;
                if (!Burn.AirLeak.TieDue(s)) stood = false;
                Value v = c.KeyValueObject[Key];
                if (v.Type != KeyValue.Runtime.ValueType.Int) continue;
                int mark = v.IntValue, seen = Burn.AirLeak.TieMarkSeen(mark, Applied(c));
                if (seen != mark)
                {
                    // The note: the hand brake this note stood for was released by someone else: the note dies, the size (the cut as it was tied) stays
                    Write(c, seen); mark = seen; Died++;
                    if (DebugLog.On) Dbg.TieNote(c.id, n);
                }
                if (Burn.AirLeak.TieOurs(mark)) ours++;
                int size = Burn.AirLeak.TieSize(mark);
                if (size > 0) { sized++; if (size == n) same++; if (Burn.AirLeak.TieStamp(mark) == Stamp) fresh++; }
            }
            if (bardo) return;   // a cut partly in transit: left as it is
            switch (Burn.AirLeak.TieVerdict(air, ready, n, sized, same, fresh, ours, moving, stood))
            {
                case Burn.AirLeak.TieSet: Tie(cars, from, to, Burn.AirLeak.TieChanged(n, sized, same, fresh) ? "cars-changed" : (dead ? "dead-train" : "stood")); break;
                case Burn.AirLeak.TieForget: Forget(cars, from, to); break;
                case Burn.AirLeak.TieRelease: Untie(cars, from, to, engine, readyLooks); break;
            }
        }

        private static void Write(Car car, int mark)
        {
            Value v = car.KeyValueObject[Key];
            if (mark == 0) { if (!v.IsNull) car.KeyValueObject[Key] = Value.Null(); return; }
            if (v.Type != KeyValue.Runtime.ValueType.Int || v.IntValue != mark) car.KeyValueObject[Key] = Value.Int(mark);
        }

        private static bool Ours(Car car)
        {
            Value v = car.KeyValueObject[Key];
            return v.Type == KeyValue.Runtime.ValueType.Int && Burn.AirLeak.TieOurs(v.IntValue);
        }

        // The crew ties the cut down: the game's own count, the hand brakes already set counted, the missing ones on the first cars without one (tenders skipped); every dead
        // locomotive its own on top; every car is marked with the cut's size and this session's stamp
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Tie(IReadOnlyList<Car> cars, int from, int to, string why)
        {
            int n = to - from;
            Cut.Clear();
            for (int i = from; i < to; i++) Cut.Add(cars[i]);
            int want = Burn.AirLeak.TieCount(Count(Cut, 1, n), n);
            int have = 0;
            for (int i = 0; i < n; i++) if (Applied(Cut[i]) && !Cut[i].IsLocomotive) have++;
            int set = 0, engines = 0;
            System.Text.StringBuilder braked = DebugLog.On ? new System.Text.StringBuilder() : null;
            for (int i = 0; i < n; i++)
            {
                Car c = Cut[i];
                bool applied = Applied(c);
                bool ours = applied && Ours(c);
                bool now = false;
                if (!applied && have + set < want && (object)c.air != null && !c.CarType.IsTender && !c.IsLocomotive) { Brake(c, true); set++; ours = now = true; }
                if (!applied && c.IsLocomotive && (object)c.air != null) { Brake(c, true); engines++; ours = now = true; }   // every dead locomotive, on top of the cars' count
                if (now && braked != null) { if (braked.Length > 0) braked.Append(';'); braked.Append(c.id); }
                Write(c, Burn.AirLeak.TieMark(n, ours, Stamp));
            }
            Cuts++; Set += set + engines;
            if (DebugLog.On) Dbg.TieDown(Cut[0].id, n, want, have, set + engines, engines, why, braked != null ? braked.ToString() : "");
            Cut.Clear();
        }

        // An engine that is ready is coupled on: this mod's own hand brakes come off, and every mark goes. One exception: a steam engine whose own hand brake the mod set and whose
        // hold is still on (the hold refuses that release, with a note to the player, until its main reservoir is a psi over the feed pressure and its own tick has
        // seen it: Hold.Next, Steam.RefuseHandbrake) is not asked yet: it keeps the note that the hand brake is the mod's, and is released at the look that finds the hold off.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Untie(IReadOnlyList<Car> cars, int from, int to, Car engine, int looks)
        {
            int released = 0, cleared = 0, held = 0;
            for (int i = from; i < to; i++)
            {
                Car c = cars[i];
                if ((object)c == null) continue;
                Value v = c.KeyValueObject[Key];
                if (v.IsNull) continue;
                if (v.Type == KeyValue.Runtime.ValueType.Int && Burn.AirLeak.TieOurs(v.IntValue) && Applied(c))
                {
                    if (Steam.HoldOn(c)) { held++; Write(c, Burn.AirLeak.TieMark(0, true, Stamp)); if (v.IntValue != 1) cleared++; continue; }
                    Brake(c, false); released++;
                }
                c.KeyValueObject[Key] = Value.Null();
                cleared++;
            }
            Released += released; Held = held;
            if (DebugLog.On && cleared > 0) Dbg.TieRelease(cars[from].id, to - from, released, cleared, held, engine, looks);
        }

        // The cut has moved: its size is forgotten (it will be tied again when it stands), but a hand brake this mod set is still this mod's to release
        private static void Forget(IReadOnlyList<Car> cars, int from, int to)
        {
            int kept = 0;
            for (int i = from; i < to; i++)
            {
                Car c = cars[i];
                if ((object)c == null) continue;
                bool keep = Ours(c) && Applied(c);
                if (keep) kept++;
                Write(c, Burn.AirLeak.TieMark(0, keep, Stamp));
            }
            Forgot++;
            if (DebugLog.On) Dbg.TieForget(cars[from].id, to - from, kept);
        }
    }
}
