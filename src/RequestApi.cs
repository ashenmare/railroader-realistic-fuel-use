using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace RealisticFuelUse
{
    // Realistic Steam and Fuel Use's request entry point for other mods, by reflection (release/REQUESTS.md, shipped in the zip). Not on Api: the
    // house feed class is read only, "changes nothing", and this changes the game.
    //  - Request(carId, code): ask the host to change a fire or an engine (codes 1 to 13). Main thread only. Never throws, false on any failure.
    //    The host takes it and writes the answer on the car; a client writes the request for the host (when the game would let it).
    // Same trampoline rule as Api.Read: this class names only BCL types and this mod's game-free types (Switch, PathClean); the game is reached
    // through RequestNow and the log through LogOnce, NoInlining trampolines called inside Request's own try.
    public static class RequestApi
    {
        private static bool _logged;   // one log line per load; reset at world load

        internal static void Reset() => _logged = false;

        // True: the host took it and the engine is as asked (applied or already so), or a client's request was written for the host. False: anything
        // else (unknown car, a code outside 1 to 13, the mod off or stood down, a refusal, the wrong thread). The host also writes the answer on the car.
        public static bool Request(string carId, int code)
        {
            try
            {
                if (Switch.MainThreadId == -1 || Thread.CurrentThread.ManagedThreadId != Switch.MainThreadId) return false;
                return RequestNow(carId, code);
            }
            catch (Exception e)
            {
                if (!_logged)
                {
                    _logged = true;
                    string why;
                    try { why = e.GetType().Name + ": " + PathClean.CleanText(e.Message); }
                    catch (Exception) { why = "failed"; }
                    try { LogOnce(why); } catch (Exception) { }
                }
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool RequestNow(string carId, int code) => Control.RequestById(carId, code);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogOnce(string why) => Main.Log?.Warning("Realistic Steam and Fuel Use: a request from another mod couldn't be made: " + why);
    }
}
