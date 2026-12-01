using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // 1.6.4: is this unit a slug? A slug is a cabless unit with traction motors and no engine of its own, fed by the diesel it is coupled to. The plain game has no such idea: the
    // mod Locomotive Traction makes one, and answers it in its public API, TetzsDieselTraction.Api.IsSlug(Model.Car) (public static bool). It is bound here by reflection, once
    // per world load, the way LtLoad binds EngineLoadMeaning: the assembly named TetzsDieselTraction, its type TetzsDieselTraction.Api, a public static method IsSlug that returns
    // bool and takes one parameter of type Model.Car. Anything else (no such mod, a missing or changed member, an answer that throws) means "not a slug": one log line when the mod is
    // there but the member is not as expected, never a throw, nothing changes for any unit. No type of that mod is named, and this class names no game type (the car is an object).
    // Only a "yes, a slug" is kept for the life of the world, in a weak table keyed by the car (1.6.6): a "no" is never kept, because the other mod fills in its own answer when it
    // sets a unit up, so a car asked before that would keep a wrong no for the world. The ask is on every locomotive's once-a-second step, the air looks and the tie-down, and the
    // call is a delegate made once (the other mod's own test is one dictionary lookup), so a car that is no slug costs that call and nothing allocated; the first ask of a slug
    // allocates its small box once. A throw is not kept (asked again next time), and logged once.
    // the assembly named TetzsDieselTraction (any loaded one) has the type TetzsDieselTraction.Api with a public static bool IsSlug(Model.Car) (the keeper's check of its 2.12.0 source).
    // Breaks if wrong: a slug is taken for an engine again (1.6.3): it is auto stopped, which stops its own prime mover, and it keeps a train untied.
    internal static class Slug
    {
        private static Caller _call;   // the bound IsSlug as a delegate, null when there is none
        // the gate's seam: the assemblies to look in (null in the mod: the AppDomain's)
        internal static Func<Assembly[]> Seam = null;
        private abstract class Caller { internal abstract bool Call(object car); }
        private sealed class Caller<T> : Caller
        {
            private readonly Func<T, bool> _f;
            internal Caller(Func<T, bool> f) { _f = f; }
            internal override bool Call(object car) => _f((T)car);
        }
        private sealed class Box { internal bool Yes; internal bool Said; }
        private static ConditionalWeakTable<object, Box> _seen = new ConditionalWeakTable<object, Box>();
        // the definition ids of units seen to be slugs this world (a delivery has no car yet to ask about: ArrivalHook)
        private static readonly HashSet<string> Defs = new HashSet<string>();
        internal static int Asked;   // how many times the traction mod's own test was called this world (the gate: a slug is asked once, a car that is no slug every time)

        internal static bool Bound => _call != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void ResetWorld()
        {
            _call = null; _seen = new ConditionalWeakTable<object, Box>(); Defs.Clear(); Asked = 0;
            try
            {
                Assembly[] all = Seam != null ? Seam() : AppDomain.CurrentDomain.GetAssemblies();
                bool there = false;
                for (int i = 0; i < all.Length && _call == null; i++)
                {
                    if (all[i].GetName().Name != "TetzsDieselTraction") continue;
                    there = true;
                    Type api = all[i].GetType("TetzsDieselTraction.Api", false);
                    MethodInfo mm = api?.GetMethod("IsSlug", BindingFlags.Static | BindingFlags.Public);
                    ParameterInfo[] mp = mm?.GetParameters();
                    if (mm != null && mm.ReturnType == typeof(bool) && mp.Length == 1 && mp[0].ParameterType.FullName == "Model.Car") _call = MakeCaller(mm);
                }
                if (_call != null) Main.InfoOnce("slug-bound", "Realistic Steam and Fuel Use: Locomotive Traction says which units are slugs, so a slug is no engine here (no fuel burn, no auto stop, no Engine tab).");
                else if (there) Main.WarnOnce("slug-missing", "Realistic Steam and Fuel Use: Locomotive Traction is installed but has no IsSlug(Car) as expected, so slugs are treated as plain diesels (logged once)");
            }
            catch (Exception) { _call = null; }
        }

        private static Caller MakeCaller(MethodInfo mm)
        {
            Type p = mm.GetParameters()[0].ParameterType;
            Delegate d = Delegate.CreateDelegate(typeof(Func<,>).MakeGenericType(p, typeof(bool)), mm);
            return (Caller)Activator.CreateInstance(typeof(Caller<>).MakeGenericType(p), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { d }, null);
        }

        // True when the traction mod says this car is a slug. `car` is the game's Car, passed as an object. False for a null, with no such mod, and after any throw.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Is(object car)
        {
            Caller call = _call;
            if (call == null || car == null) return false;
            if (_seen.TryGetValue(car, out Box b)) return b.Yes;
            bool yes;
            try { yes = call.Call(car); Asked++; }
            catch (Exception) { Main.WarnOnce("slug-throw", "Realistic Steam and Fuel Use: Locomotive Traction's IsSlug threw, the unit is taken as no slug (logged once)"); return false; }
            if (yes) { try { _seen.Add(car, new Box { Yes = true }); } catch (ArgumentException) { } }   // a no is never kept (1.6.6)
            return yes;
        }

        // True the first time this car is announced, for the debug line only (the caller asks only while the log is on): once a car, never again this world.
        internal static bool Announce(object car)
        {
            if (car == null || !_seen.TryGetValue(car, out Box b) || !b.Yes || b.Said) return false;
            b.Said = true;
            return true;
        }

        // A unit with this definition id was seen to be a slug: a delivery of the same definition is no tank to fill (ArrivalHook). Allocates only for a new id.
        internal static void Learn(string defId) { if (defId != null) Defs.Add(defId); }
        internal static bool KnownDef(string defId) => defId != null && Defs.Count > 0 && Defs.Contains(defId);
    }
}
