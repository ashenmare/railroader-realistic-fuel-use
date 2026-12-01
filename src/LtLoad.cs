using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // Tetz's Diesel Traction and what its engine load holds (per car from API 4). Its MechanicalLoadHp can already hold the generator's loss (0.95) and the auxiliaries, so the
    // diesel fuel is charged on it as it is (Burn.DieselGph, loadHasAux) for the cars where it does, and on the game's own V x I / 746 (our 0.93 and auxiliary rise) for the rest.
    // The meaning is asked of LT per car: TetzsDieselTraction.Api.EngineLoadMeaning(Car), added in its Api 4 (posted as 2.8.0):
    //   2 = the load holds the generator's loss and the auxiliaries (charge as it is), 1 = the loss but no auxiliaries (as it is, with our auxiliary rise), 0 = the game's electrical output (divide by 0.93, add the rise).
    // LT answers 0 for every car it has no scheme for (a slug, a hydraulic, a steam engine, a diesel it models nothing of, another mod's definition), 2 for the ones it drives.
    // Without that method (an LT build with Api.Version 3): the old private or internal static Electrics.Auxiliaries(Motors, float) present means 2 for every diesel, as it did, else 0.
    // The method is bound once per world load by reflection (public static, returns int, one parameter of type Model.Car); a car's answer is kept 60 game seconds (Diesel.cs, Rec.LtMeaning).
    // the assembly named TetzsDieselTraction (any loaded one) has the type TetzsDieselTraction.Api with a public static int EngineLoadMeaning(Model.Car), else the type
    // TetzsDieselTraction.Electrics with a static method Auxiliaries returning float whose last parameter is float. Breaks if wrong: the old charge (0.93 and the auxiliary rise) on LT's own cars reads 13 percent high.
    internal static class LtLoad
    {
        internal const double RefreshS = 60.0;
        private static MethodInfo _meaning;   // the bound EngineLoadMeaning, null when LT has none
        private static Caller _call;          // 1.4.0: the same method as a delegate made once per world load (MethodInfo.Invoke built an object[] and boxed the answer at every call)
        private static bool _hasAux;          // the old Electrics.Auxiliaries is there (no meaning method: every diesel counts as 2)
        // the gate's seam: the assemblies to look in (null in the mod: the AppDomain's)
        internal static Func<Assembly[]> Seam = null;
        // A delegate over the method with the game's own Car as its parameter type, behind a type the class names no game type for: Caller<T> closes over the parameter's type found by reflection.
        private abstract class Caller { internal abstract int Call(object car); }
        private sealed class Caller<T> : Caller
        {
            private readonly Func<T, int> _f;
            internal Caller(Func<T, int> f) { _f = f; }
            internal override int Call(object car) => _f((T)car);
        }
        private static Caller MakeCaller(MethodInfo mm)
        {
            Type p = mm.GetParameters()[0].ParameterType;
            Type ft = typeof(Func<,>).MakeGenericType(p, typeof(int));
            Delegate d = Delegate.CreateDelegate(ft, mm);
            return (Caller)Activator.CreateInstance(typeof(Caller<>).MakeGenericType(p), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { d }, null);
        }
        internal static bool HasMethod => _meaning != null;
        internal static bool HasAuxFallback => _hasAux;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResetWorld()
        {
            _meaning = null; _call = null; _hasAux = false;
            try
            {
                Assembly[] all = Seam != null ? Seam() : AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length && _meaning == null && !_hasAux; i++)
                {
                    if (all[i].GetName().Name != "TetzsDieselTraction") continue;
                    Type api = all[i].GetType("TetzsDieselTraction.Api", false);
                    MethodInfo mm = api?.GetMethod("EngineLoadMeaning", BindingFlags.Static | BindingFlags.Public);
                    ParameterInfo[] mp = mm?.GetParameters();
                    if (mm != null && mm.ReturnType == typeof(int) && mp.Length == 1 && mp[0].ParameterType.FullName == "Model.Car") { _meaning = mm; _call = MakeCaller(mm); continue; }
                    Type t = all[i].GetType("TetzsDieselTraction.Electrics", false);
                    MethodInfo m = t?.GetMethod("Auxiliaries", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    ParameterInfo[] ps = m?.GetParameters();
                    _hasAux = m != null && m.ReturnType == typeof(float) && ps.Length == 2 && ps[1].ParameterType == typeof(float);
                }
            }
            catch (Exception) { _meaning = null; _call = null; _hasAux = false; }
            if (_meaning != null) Main.InfoOnce("lt-load", "Realistic Steam and Fuel Use: Tetz's Locomotive Traction API 4 tells per engine what its load holds, so diesel fuel is charged on that.");
            else if (_hasAux) Main.InfoOnce("lt-load", "Realistic Steam and Fuel Use: Tetz's Locomotive Traction already counts the generator's loss and the auxiliaries in its engine load, so diesel fuel is charged on that load as it is.");
        }

        // What the load of this car holds: 0, 1 or 2 (see above). `car` is the game's Car, passed as object so this class names no game type. A throw, a null or an answer outside 0 to 2 reads as 0.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Meaning(object car)
        {
            if (_meaning == null || _call == null) return _hasAux ? 2 : 0;
            try
            {
                int v = _call.Call(car);
                return v < 0 || v > 2 ? 0 : v;
            }
            catch (Exception) { return 0; }
        }

        // the meaning kept in a Rec and asked again after RefreshS game seconds (or at once: `at` is NaN); the new value and time are returned through the refs
        internal static int Cached(object car, double now, ref int kept, ref double at)
        {
            if (kept >= 0 && !double.IsNaN(at) && now >= at && now - at < RefreshS) return kept;
            kept = Meaning(car); at = now;
            return kept;
        }
    }
}
