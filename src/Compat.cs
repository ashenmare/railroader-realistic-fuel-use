using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace RealisticFuelUse
{
    // 1.4.0: Diesel Compressor RPM by Doc (MIT), another mod that runs the air: it leaks the brake line itself and writes every pump's rate. When it is loaded and its hooks are on, this mod's
    // own air leaks stand down (one leak model, his) and the steam pump's rate is left to him (Steam.SetAir writes nothing); this mod keeps the HasFuel gate and the pump's steam charge.
    // Found by reflection, no reference: his assembly "DieselCompressorRpm" holding the type "DieselCompressorRpm.DieselCompressorManager", AND his Harmony id on one of two game methods
    // (the steam pump's once-a-second step, and TrainController.FixedUpdate: the two places he patches for the pump and the leaks). The second test is for a mod-set change: an
    // assembly stays loaded after its mod is switched off, but his unload takes his hooks off. Worked at each world load (his assembly may load after this one's OnModLoad) and not before.
    internal static class Compat
    {
        internal const string DocAssembly = "DieselCompressorRpm", DocType = "DieselCompressorRpm.DieselCompressorManager", DocHarmonyId = "doc.railroader.dieselcompressorrpm";

        private static int _state;      // 0 not worked out this world, 1 absent, 2 present and running
        private static bool _said;

        // the gate's seams: the assemblies to look in (null: the AppDomain's) and the methods his Harmony id is looked for on (null: the game's two)
        internal static Func<Assembly[]> AssemblySeam = null;
        internal static Func<MethodBase[]> TargetSeam = null;

        internal static void Reset() { _state = 0; _said = false; }

        // Diesel Compressor RPM is loaded and running in this world
        internal static bool DocRuns
        {
            get { if (_state == 0) Detect(); return _state == 2; }
        }

        // Once per world load (Hooks.EnterWorld), after every mod is loaded. One Player.log line when he is there.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Detect()
        {
            _state = 1;
            try
            {
                if (Loaded() && HooksOn()) _state = 2;
            }
            catch (Exception) { _state = 1; }
        }

        internal static void Say()
        {
            if (_state != 2 || _said) return;
            _said = true;
            Main.Log?.Info("Realistic Steam and Fuel Use: Diesel Compressor RPM is loaded, so its air leaks and its pump rates are used; this mod's air leaks and pump rate stand down (its pump steam charge stays)");
        }

        private static bool Loaded()
        {
            Assembly[] all = AssemblySeam != null ? AssemblySeam() : AppDomain.CurrentDomain.GetAssemblies();
            foreach (Assembly a in all)
            {
                AssemblyName n = a.GetName();
                if (n.Name != DocAssembly) continue;
                if (a.GetType(DocType, false) != null) return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HooksOn()
        {
            MethodBase[] targets = TargetSeam != null ? TargetSeam() : new MethodBase[] { Reflect.ConsumeFuel, AirLeaks.FixedM };
            foreach (MethodBase m in targets)
            {
                if (m == null) continue;
                Patches p = Harmony.GetPatchInfo(m);
                if (p == null) continue;
                if (Owned(p.Prefixes) || Owned(p.Postfixes) || Owned(p.Finalizers)) return true;
            }
            return false;
        }

        private static bool Owned(System.Collections.Generic.IList<Patch> list)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++) if (list[i].owner == DocHarmonyId) return true;
            return false;
        }
    }
}
