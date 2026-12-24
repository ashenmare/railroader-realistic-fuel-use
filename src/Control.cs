using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Game;
using Game.State;
using KeyValue.Runtime;
using Model;
using Model.Physics;

namespace RealisticFuelUse
{
    // Changing a fire or an engine. The host changes the saved state itself; a client asks the host by writing one request
    // code to the locomotive's request key, the game's own property-change path: the game checks the sender's level on
    // the host against the level the host chose (Hooks.AfterAuth) and refuses anyone below it, and the host then takes
    // the code only if it is one of the known codes for that kind of locomotive, applies it and clears the key. A client
    // can't write the saved state (host-only "_" key) or any number: the boiler and the times are the host's own.
    internal static class Control
    {
        // Host: watch this locomotive's request key, once per session. A request already there (saved with the game, or
        // left from a session whose host couldn't take it) is old: it is cleared, never applied.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Watch(Car loco, Rec r)
        {
            if (r.RequestObserver != null) return;
            Observe(loco, r);
        }

        // Its own method: the lambda below is allocated when its method is entered, and Watch runs every second.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Observe(Car loco, Rec r)
        {
            if (!loco.KeyValueObject[State.RequestKey].IsNull) loco.KeyValueObject[State.RequestKey] = Value.Null();
            r.RequestObserver = loco.KeyValueObject.Observe(State.RequestKey, v =>
            {
                try { OnRequest(loco, v); }
                catch (Exception e) { Hooks.Failed("a fire or engine request", e); }
            }, false);
        }

        private static void OnRequest(Car loco, Value v)
        {
            if (!Switch.Live || !StateManager.IsHost || v.IsNull) return;
            int code = v.Type == KeyValue.Runtime.ValueType.Int ? v.IntValue : -1;
            loco.KeyValueObject[State.RequestKey] = Value.Null();
            Report(loco, code, loco is BaseLocomotive bl ? Take(bl, code) : HeaterCar.Take(loco, code));   // The steam heater car takes the heat switch through the same key
        }

        // The host's own change (from its window): the same as a request, with no result written.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Apply(Car loco, int code) { if (loco is BaseLocomotive bl) Take(bl, code); else HeaterCar.Take(loco, code); }

        // The host's answer to a request it took, on the car (State.ResultKey). Only on a request, never on a tick.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Report(Car loco, int code, string why)
        {
            try
            {
                var d = new Dictionary<string, Value>(4)
                {
                    { "code", Value.Int(code) }, { "ok", Value.Bool(Requests.Landed(why)) }, { "why", Value.String(why) },
                    { "t", Value.Int((int)Math.Max(0, Math.Min(int.MaxValue, Math.Floor(TimeWeather.Now.TotalSeconds)))) }
                };
                loco.KeyValueObject[State.ResultKey] = Value.Dictionary(d);
            }
            catch (Exception e) { Hooks.Failed("a request's result", e); }
        }

        // the train heat switch. Saved on the engine (State "th"), the host's word, seen by every player. A fireless engine and a diesel with no engine to run heat nothing.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string HeatSwitch(BaseLocomotive loco, bool off)
        {
            if (loco is SteamLocomotive st && FuelOil.IsFireless(st.LocoDefinition)) return Requests.WhyWrongEngine;
            if (loco is DieselLocomotive d && !Diesel.Engine(d)) return Requests.WhyNoEngine;
            if (State.ReadHeatOff(loco.KeyValueObject) == off) return Requests.WhySame;
            State.WriteHeatOff(loco.KeyValueObject, off);
            if (DebugLog.On) Dbg.HeatSwitch(loco.id, off);
            return Requests.WhyApplied;
        }

        // The host's change, and what came of it (Requests.Why*).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Take(BaseLocomotive loco, int code)
        {
            Cfg c = Cfg.Now;
            if (!StateManager.IsHost) return Requests.WhyRefused;
            if (!c.On) return Requests.WhyModOff;
            if (code == Requests.HeatOn || code == Requests.HeatOff) return HeatSwitch(loco, code == Requests.HeatOff);
            if (loco is SteamLocomotive steam)
            {
                // Steam from a hot engine, its own codes (the receiver's switch), a fireless engine too
                if (Warm.IsCode(code)) return Warm.Take(steam, code);
                // A fireless engine has no fire to change or light and no superheater to switch
                if (FuelOil.IsFireless(steam.LocoDefinition)) return Requests.WhyWrongEngine;
                // Wake up: its codes are outside Requests (House), tested first; with fire states off there is no fire to light
                if (House.IsWake(code)) { if (!c.Fire) return Requests.WhyFireOff; Wake(steam, code); return Requests.WhyApplied; }
                if (House.IsDaily(code)) { if (!c.Fire) return Requests.WhyFireOff; return Daily(steam, code == House.DailyOn); }
                if (!Requests.ValidFor(true, code)) return Requests.ValidFor(false, code) ? Requests.WhyWrongEngine : Requests.WhyRefused;
                if (code == Requests.SuperheatOn || code == Requests.SuperheatOff)
                {
                    return Requests.WhyRemoved;   // The Fire tab's switch is gone, an engine is superheated by its design or the shop's job; codes 4 and 5 stay numbered, change nothing and say so
                }
                if (!c.Fire) return Requests.WhyFireOff;
                if (code == Requests.DumpFire)
                {
                    // Drop a burning Out bed at once (the grate dropped into the ashpan; `/rfu fire out`'s own Jump), only for a bed that burns
                    Rec dump = Steam.RecFor(steam);
                    if (dump.S.Mode != FireMode.Out || !(dump.S.M > 0)) return Requests.WhySame;
                    BoilerState dumped = dump.S; double dumpCoal = DebugLog.On ? Steam.TenderCoal(steam) : double.NaN;
                    dump.S = Balance.Jump(dump.B, dump.S, FireMode.Out);
                    if (DebugLog.On) Dbg.FireChange(steam.id, "dump", (int)dumped.Mode, (int)FireMode.Out, code, dumped, dump.S, dumpCoal, Steam.TenderCoal(steam));
                    Steam.PublishBoiler(steam, dump, TimeWeather.Now.TotalSeconds);
                    Steam.Tick(steam, false, 0f);
                    return Requests.WhyApplied;
                }
                FireMode mode = code == Requests.Hot ? FireMode.Hot : (code == Requests.Banked ? FireMode.Banked : FireMode.Out);
                Rec rec = Steam.RecFor(steam);
                if (rec.S.Mode == mode) return Requests.WhySame;
                BoilerState was = rec.S; double coalWas = DebugLog.On ? Steam.TenderCoal(steam) : double.NaN;
                // The player's Out burns the fire down (the bed gives its heat on a falling curve); the other drops stay instant
                rec.S = mode == FireMode.Out ? Balance.OutBurn(rec.B, rec.S, rec.Last.Fire, c.OutMin, c.BankMin)
                                             : Balance.Change(rec.B, rec.S, mode, c.OutMin, c.BankMin);
                Steam.PublishBoiler(steam, rec, TimeWeather.Now.TotalSeconds);
                if (rec.WakeLack != House.LackNone) Steam.SetWake(steam, rec, rec.Wake, House.LackNone);   // The last wake up's "not lit" note is old news
                Steam.Tick(steam, false, 0f);   // stop or free the engine now, not at the next second
                if (DebugLog.On) Dbg.FireChange(steam.id, "request", (int)was.Mode, (int)mode, code, was, rec.S, coalWas, Steam.TenderCoal(steam));
                return Requests.WhyApplied;
            }
            else if (loco is DieselLocomotive diesel)
            {
                if (!Requests.ValidFor(false, code)) return Requests.ValidFor(true, code) ? Requests.WhyWrongEngine : Requests.WhyRefused;
                // a diesel with no engine to run (a slug has no horsepower: Diesel.Engine): nothing to change
                if (!Diesel.Engine(diesel)) return Requests.WhyNoEngine;
                bool off, byAuto, autoOn;
                State.ReadDiesel(loco.KeyValueObject, out off, out byAuto, out autoOn);
                if (code == Requests.Start) { Start(diesel); return off ? Requests.WhyApplied : Requests.WhySame; }
                if (code == Requests.ShutDown) { ShutDown(diesel, false); return off && !byAuto ? Requests.WhySame : Requests.WhyApplied; }
                if (code == Requests.SoftStop) return SoftStop(diesel, off, autoOn);
                State.Write(loco.KeyValueObject, d => { if (code == Requests.AutoOn) d.Remove("auto"); else d["auto"] = Value.Bool(false); });
                return (code == Requests.AutoOn) == autoOn ? Requests.WhySame : Requests.WhyApplied;
            }
            return Requests.WhyWrongEngine;
        }

        // Code 11: shut down as auto start-stop does (byAuto: the Auto Engineer's orders are kept, new orders or a touch start it again, the
        // game's startable contract reads `off` and `by` 2). Already shut down (by hand or by auto) is left as it is: a hand shutdown is never made
        // restartable. Not stood still, or with its auto start-stop off, the next tick would start it again (Diesel.Tick), and with orders that want movement nothing would start it until new orders, so those are refused.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SoftStop(DieselLocomotive diesel, bool off, bool autoOn)
        {
            if (off) return Requests.WhySame;
            if (!autoOn) return Requests.WhyAutoOff;
            if (!(Math.Abs(diesel.velocity) < 0.01f)) return Requests.WhyMoving;   // the game's own still test, as Diesel.Tick's
            // auto stop's other two conditions (Diesel.Tick): orders that want movement (an arrived waypoint doesn't), and an engine another mod stopped
            if (!Diesel.OrdersAllowStop(diesel)) return Requests.WhyOrders;
            if (Diesel.RtbStopped(diesel)) return Requests.WhyRefused;
            if (DebugLog.On) Dbg.Why = "soft-stop";
            ShutDown(diesel, true);
            Rec r = Steam.Find(diesel);
            if (r != null) { r.IdleSince = double.NaN; r.IdleMark = Reflect.IdleReset(diesel); }   // as the idle stop does: our own change is not a touch
            return Requests.WhyApplied;
        }

        // Another mod's call (RequestApi.Request): the host applies and writes the result, a client writes the request as the window does (only
        // when the game would let this player, MayChange). True when the host's answer is applied or same-state, or a client's request was written;
        // false for an unknown car, a code outside 1 to 13, a mod that is off or stood down, or a client the game would refuse. Main thread, never throws.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool RequestById(string carId, int code)
        {
            try
            {
                if (!Switch.Live || carId == null || !(Requests.ValidFor(true, code) || Requests.ValidFor(false, code))) return false;
                TrainController tc = TrainController.Shared;
                if ((object)tc == null || !tc.TryGetCarForId(carId, out Car car)) return false;
                if (!(car is SteamLocomotive || car is DieselLocomotive)) return false;
                BaseLocomotive loco = (BaseLocomotive)car;
                if (StateManager.IsHost)
                {
                    string why = Take(loco, code);
                    Report(loco, code, why);
                    return Requests.Landed(why);
                }
                if (!MayChange(loco)) return false;
                loco.KeyValueObject[State.RequestKey] = Value.Int(code);
                return true;
            }
            catch (Exception e) { Hooks.Failed("another mod's request", e); return false; }
        }

        // Wake up ("ready by"), host: a steam engine's ready-by is set to the next time the game clock reads the asked minute of
        // the day (House.NextAt, from the host's own clock), or cleared. Saved with the engine ("wk"); the step lights the fire a
        // relight before it (Steam.Draws, House.Step). The same request key, so the same authority, as the Fire tab's buttons.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Wake(SteamLocomotive steam, int code)
        {
            Rec rec = Steam.RecFor(steam);
            if (!rec.Known) return;   // the saved boiler isn't read yet (the clock still at zero during a load): nothing to set a time against
            double at = code == House.WakeCancel ? double.NaN : House.NextAt(TimeWeather.Now.TotalSeconds, House.MinuteOf(code));
            bool daily = rec.WakeDaily;   // a new time keeps the tick; a cancel takes it (Steam.SetWake)
            Steam.SetWake(steam, rec, at, House.LackNone);
            if (DebugLog.On && daily && !rec.WakeDaily) Dbg.WakeDaily(steam.id, false, at);
        }

        // Wake up, every day, host: the tick on a pending ready-by. With none there is nothing to repeat: a tick is refused.
        // Unticked, the pending one stays as a one time wake up.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string Daily(SteamLocomotive steam, bool on)
        {
            Rec rec = Steam.RecFor(steam);
            if (double.IsNaN(rec.Wake)) return on ? Requests.WhyRefused : Requests.WhySame;
            if (rec.WakeDaily == on) return Requests.WhySame;
            rec.WakeDaily = on;
            Steam.SetWake(steam, rec, rec.Wake, rec.WakeLack);
            if (DebugLog.On) Dbg.WakeDaily(steam.id, on, rec.Wake);
            return Requests.WhyApplied;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Start(DieselLocomotive loco)
        {
            if (DebugLog.On) Dbg.Start(loco.id);
            State.Write(loco.KeyValueObject, d => { d.Remove("off"); d.Remove("by"); });
            Reflect.ResetIdle(loco);   // started is touched: auto start-stop waits its full 10 minutes again
            if (Diesel.Engine(loco)) { Diesel.Apply(loco, loco.primeMover, false); Diesel.SoundNow(loco); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ShutDown(DieselLocomotive loco, bool byAuto)
        {
            if (DebugLog.On) Dbg.Stop(loco, byAuto);
            if (!byAuto && Cfg.Now.On) { try { Diesel.AeOff(loco); } catch (Exception e) { Hooks.Failed("the Auto Engineer off", e); } }   // a hand shutdown is manual; auto start-stop keeps its orders
            Diesel.EndEpisode(loco); State.Write(loco.KeyValueObject, d => { d["off"] = Value.Bool(true); d["by"] = Value.Int(byAuto ? 2 : 1); });
            if (Diesel.Engine(loco)) { Diesel.Apply(loco, loco.primeMover, true); Diesel.SoundNow(loco); }
        }

        // From the window: the host applies, a client asks.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Ask(Car loco, int code)
        {
            if (StateManager.IsHost) Apply(loco, code);
            else loco.KeyValueObject[State.RequestKey] = Value.Int(code);
        }

        // Whether this player may pick a locomotive's sounds: the same level, the game's own check of the sound key.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool MayPick(BaseLocomotive loco)
        {
            if (!Cfg.Now.On) return false;
            if (StateManager.IsHost) return true;
            return StateManager.CheckAuthorizedToChangeProperty(loco.id, State.SoundKey);
        }

        // Whether this player may change it: the game's own check of the request key (with the host's level in force).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool MayChange(Car loco)
        {
            if (!Cfg.Now.On) return false;
            if (StateManager.IsHost) return true;
            return StateManager.CheckAuthorizedToChangeProperty(loco.id, State.RequestKey);
        }
    }
}
