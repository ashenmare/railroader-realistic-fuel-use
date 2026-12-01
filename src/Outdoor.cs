using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KeyValue.Runtime;

namespace RealisticFuelUse
{
    // The outside air for the boiler (the boiler model uses the real outside temperature, not a fixed 70 F). The air is the passenger heat's own (PaxHeat.Outside:
    // Heat.OutsideF's day curve over the NOAA daily table, the loaded map's own table when its pack ships one, the weather id for rain), so the cars and the boiler agree on the day. The host
    // works the air into each boiler before its step (Apply); a long step is worked in the air of each of its minutes (Balance.Step with BalanceIn.AirAt). Where the table can't be read
    // there is no weather: the boiler's reference 70 F and no rain, bit for bit the model before weather. A client has no table and shows what the host publishes: the world's "air" key
    // (whole degrees, written when it changes, a few times a game day).
    // (TimeWeather.WeatherId and Now, through PaxHeat), C98 (the loaded map's weather file, through HeatTable).
    internal static class Outdoor
    {
        internal const string AirKey = "air";
        // the clock's air by game hour, for Balance.Step (one delegate, made once)
        internal static readonly Func<double, double> AirAt = Heat.OutsideF;
        private static bool _failed;
        private static double _feedHour = double.NaN, _feedF = double.NaN;
        private static int _pubF = int.MinValue, _pubW = int.MinValue;
        private static bool _pubRain;

        // The air a client works in: the host's, as last published (none: the reference)
        internal static Air Client;

        // Every latch here is a world load's to reset (statics outlive a mod-set change)
        internal static void ResetWorld()
        {
            _failed = false; _feedHour = double.NaN; _feedF = double.NaN;
            _pubF = int.MinValue; _pubW = int.MinValue; _pubRain = false;
            Client = default(Air);
        }

        // Host, before an engine's step at game second `now`: the boiler's air now (and the tender water's temperature). False, with the boiler back to no weather, where there is none:
        // no table, or the first failure here (stood down for the world, one warning).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Apply(Boiler b, double now)
        {
            if (_failed || (object)b == null || !HeatTable.Ensure()) { if ((object)b != null) b.Wx = default(Air); return false; }
            try
            {
                double f = PaxHeat.Outside(now, out bool rain);
                if (double.IsNaN(f) || double.IsInfinity(f)) { b.Wx = default(Air); return false; }
                double hour = Math.Floor(now / 3600.0);
                if (hour != _feedHour) { _feedF = Heat.FeedWaterF(hour); _feedHour = hour; }   // 24 evaluations, once a game hour
                if (double.IsNaN(_feedF)) { b.Wx = default(Air); return false; }
                b.Wx = new Air { On = true, F = f, FeedF = _feedF, Rain = rain };
                Publish(f, _feedF, rain);
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                b.Wx = default(Air);
                Main.WarnOnce("fail-outdoor", "Realistic Steam and Fuel Use: the outside air for the boiler failed, so it works at 70 F for this world (logged once): " + PathClean.CleanText(e.Message));
                return false;
            }
        }

        // Host: the air for the clients, whole degrees, written only when a figure or the rain changes (the world's key-value object; a single-player game has the object too)
        private static void Publish(double f, double feedF, bool rain)
        {
            int rf = (int)Math.Round(f), rw = (int)Math.Round(feedF);
            if (rf == _pubF && rw == _pubW && rain == _pubRain) return;
            if (!World.PublishAir(rf, rw, rain)) return;   // no world object yet (or not the host): asked again at the next second
            _pubF = rf; _pubW = rw; _pubRain = rain;
            if (DebugLog.On) DebugLog.Event(Main.Id, "boiler-air", "outsideF", rf, "feedWaterF", rw, "rain", rain);   // a change of the air the boilers work in: a few a game day
        }

        // Client: the world's "air" key changed (null or anything else but the dictionary: no weather)
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ClientSet(Value v)
        {
            var air = default(Air);
            if (v.Type == KeyValue.Runtime.ValueType.Dictionary)
            {
                IReadOnlyDictionary<string, Value> d = v.DictionaryValue;
                Value f, w, r;
                if (d.TryGetValue("f", out f) && f.Type == KeyValue.Runtime.ValueType.Int && d.TryGetValue("w", out w) && w.Type == KeyValue.Runtime.ValueType.Int)
                {
                    air.On = true; air.F = f.IntValue; air.FeedF = w.IntValue;
                    air.Rain = d.TryGetValue("r", out r) && r.Type == KeyValue.Runtime.ValueType.Bool && r.BoolValue;
                }
            }
            Client = air;
        }
    }
}
