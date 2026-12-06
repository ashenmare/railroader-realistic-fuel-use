using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace RealisticFuelUse
{
    // Realistic Steam and Fuel Use's public feed, in the ashenmare feed shape (release/FEEDS.md, shipped in the zip): other mods
    // (Railroad Books, Tag Loads, Conductor) read it by reflection, so neither depends on the other.
    //  - Version (const int): the schema version. Within a version fields are only added. It is 3 since mod version 0.5.0, when autoStartStop changed meaning.
    //  - Feed (const string): the stable feed id, "realistic-fuel-use".
    //  - PressureFraction(carId): a steam locomotive's boiler pressure share, 0 to 1, NaN when unknown (FEEDS.md).
    //  - Read(): the settings in force and one entry per locomotive (FEEDS.md has every key). Plain BCL data, a new
    //    answer on every call; finite numbers or null. Main thread only. Never throws: on a failure it answers
    //    { "api": 3, "feed": "realistic-fuel-use", "error": "..." }. Read only: it writes nothing and replicates nothing.
    //
    // Read names only BCL types and this mod's game-free types (Switch, PathClean); the game is reached through ReadFeed and
    // the log through LogOnce, NoInlining trampolines called inside Read's own try, so FeedReader's (game-typed) and Main's
    // (loader- and Harmony-typed) classes load under that try.
    public static class Api
    {
        public const int Version = 3;
        public const string Feed = "realistic-fuel-use";

        private static bool _logged;   // one log line per load; reset at world load (statics survive a mod-set change)

        private static readonly Dictionary<string, object> Fallback =
            new Dictionary<string, object> { { "api", Version }, { "feed", Feed }, { "error", "the feed failed" } };

        internal static void Reset() => _logged = false;

        public static object Read()
        {
            try
            {
                if (Switch.MainThreadId == -1) return Error("Realistic Steam and Fuel Use isn't loaded");
                if (Thread.CurrentThread.ManagedThreadId != Switch.MainThreadId) return Error("call it on the game's main thread");
                return ReadFeed();
            }
            catch (Exception e)
            {
                string why;
                try { why = e.GetType().Name + ": " + PathClean.CleanText(e.Message); }
                catch (Exception) { why = "the feed failed"; }
                if (!_logged)
                {
                    _logged = true;
                    try { LogOnce(why); } catch (Exception) { }
                }
                try { return Error(why); }
                catch (Exception) { return Fallback; }
            }
        }

        // One locomotive's boiler pressure as a share of working pressure, 0 to 1 (the figure the pump's rate was scaled by: pressurePsi over pullBasePsi in the feed, held to 0..1),
        // as of the last once-a-second step of the mod. NaN when it isn't known: this mod is off or not loaded, no such car, not a steam locomotive, not stepped yet, or off the main
        // thread. Plain double, no allocation, never throws; a reader may call it as often as it likes. Read only.
        public static double PressureFraction(string carId)
        {
            try
            {
                if (carId == null || Switch.MainThreadId == -1) return double.NaN;
                if (Thread.CurrentThread.ManagedThreadId != Switch.MainThreadId) return double.NaN;
                return FractionOf(carId);
            }
            catch (Exception) { return double.NaN; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double FractionOf(string carId) => FeedReader.PressureFraction(carId);

        internal static Dictionary<string, object> Error(string why) =>
            new Dictionary<string, object> { { "api", Version }, { "feed", Feed }, { "error", why } };

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object ReadFeed() => FeedReader.Read();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogOnce(string why) => Main.Log?.Warning("Realistic Steam and Fuel Use: the feed couldn't answer: " + why);
    }
}
