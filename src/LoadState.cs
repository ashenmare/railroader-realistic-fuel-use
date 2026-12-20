using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // How much of the notch's power an engine has taken up: 0 to 1, or NaN when nobody can say. The Auto Engineer's notch timer (Notch.UpHold) holds a step up while it is under
    // Notch.LoadedEnough. (The gentle ramp is not worked from it: the planner builds its profile when a route is set, not as an engine loads, so a share read then would hold the ramp low after the engine had loaded.) NaN (no source, an answer that throws) means the meter alone, as before.
    // The one source is Locomotive Traction, asked by reflection (no reference, no load order, the way LtLoad and Slug bind): the assembly named TetzsDieselTraction, its type
    // TetzsDieselTraction.Api with the const int Version at 6 or more, and a public static float LoadTakenUp(Model.Car): the share of the current notch's power the engine has taken up,
    // 0 to 1 (1 for a car that is not its own, an engine not running or with no fuel, a reverser in neutral, and once the share is at 0.98). Its SecondsToLoad(Car) is not asked.
    // the assembly named TetzsDieselTraction has TetzsDieselTraction.Api with a const int Version of 6 or more and a public static float LoadTakenUp(Model.Car) (2.21.2). Breaks if wrong: no answer (NaN), the meter alone.
    // An older Locomotive Traction (Version 5 or less) or none: the answer is NaN and nothing changes. Bound once per world load; one delegate, no allocation per ask.
    internal interface ILoadState { float Loaded(object car); }

    internal static class LoadState
    {
        internal const string ApiMethod = "LoadTakenUp";
        internal const int ApiVersion = 6;
        // the gate's seams: a source of its own (a function of the car), and the assemblies to look in (null in the mod: the AppDomain's)
        internal static Func<object, float> Source = null;
        internal static Func<Assembly[]> Seam = null;
        private static ILoadState _bound;

        private abstract class Caller : ILoadState { public abstract float Loaded(object car); }
        private sealed class Caller<T> : Caller
        {
            private readonly Func<T, float> _f;
            internal Caller(Func<T, float> f) { _f = f; }
            public override float Loaded(object car) => _f((T)car);
        }

        internal static bool Bound => _bound != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResetWorld()
        {
            _bound = null;
            try
            {
                Assembly[] all = Seam != null ? Seam() : AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length && _bound == null; i++)
                {
                    if (all[i].GetName().Name != "TetzsDieselTraction") continue;
                    Type api = all[i].GetType("TetzsDieselTraction.Api", false);
                    FieldInfo ver = api?.GetField("Version", BindingFlags.Static | BindingFlags.Public);
                    if (ver == null || !ver.IsLiteral || !(ver.GetRawConstantValue() is int v) || v < ApiVersion) continue;
                    MethodInfo mm = api?.GetMethod(ApiMethod, BindingFlags.Static | BindingFlags.Public);
                    ParameterInfo[] mp = mm?.GetParameters();
                    if (mm == null || mm.ReturnType != typeof(float) || mp.Length != 1 || mp[0].ParameterType.FullName != "Model.Car") continue;
                    Type p = mp[0].ParameterType;
                    Delegate d = Delegate.CreateDelegate(typeof(Func<,>).MakeGenericType(p, typeof(float)), mm);
                    _bound = (ILoadState)Activator.CreateInstance(typeof(Caller<>).MakeGenericType(p), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { d }, null);
                }
                if (_bound != null) Main.InfoOnce("load-state", "Realistic Steam and Fuel Use: Locomotive Traction says how much of a notch's power each engine has taken up, so the Auto Engineer waits for it before the next notch.");
            }
            catch (Exception) { _bound = null; }
        }

        // The answer for this car, 0 to 1, or NaN (no source; an answer outside 0 to 1 or that throws is no answer).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float Of(object car)
        {
            Func<object, float> f = Source;
            ILoadState s = _bound;
            if (f == null && s == null) return float.NaN;
            try
            {
                float v = f != null ? f(car) : s.Loaded(car);
                return float.IsNaN(v) || v < 0f || v > 1f ? float.NaN : v;
            }
            catch (Exception) { return float.NaN; }
        }
    }
}
