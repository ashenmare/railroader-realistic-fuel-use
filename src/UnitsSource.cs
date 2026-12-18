using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace RealisticFuelUse
{
    // Where the Units come from. The Units formatter (Logic.cs) is pure; this picks its UnitSet.
    //  1. The German translation mod's own choices, when it is loaded (its pack identifier, from the game's pack list) AND its settings file reads
    //     (<Railroader home>/ModSettings/enusde-translation.json, UnitsFile.Parse): weight, volume, distance and force follow it, C and the pressure pick follow its weight and volume.
    //  2. Otherwise this mod's own Units setting (US or Metric) and Pressure setting (bar or kPa).
    // The file is read at each world load and again when its time or size changes (a stat at most once every PollMs), never written. A failure of any kind falls back to
    // the own setting and is one log line a change. Reached from every figure's formatter through Units.PollSeam, so it allocates nothing between checks.
    internal static class UnitsSource
    {
        internal const int PollMs = 3000;

        // the gate's seams (null in the game): the Railroader home, whether the translation mod is loaded (null: not known yet), the file's text (null: no file) and its stamp
        internal static Func<string> HomeSeam = null;
        internal static Func<bool?> LoadedSeam = null;
        internal static Func<long> ClockSeam = null;

        private static long _nextAt;
        private static string _unitsName, _pressName, _state;   // the own setting as last built, and everything the last build read
        private static string _fileKey = "";               // the file as last read: "" none, else its length and write time
        private static bool _worldKnown;                // a world has loaded (the pack list can be asked)
        private static bool? _loaded;                      // whether the translation mod is loaded, as at the last world load
        private static string _said;                       // the last source line said (one line a change)

        private static long Now => ClockSeam != null ? ClockSeam() : System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000);

        internal static PUnit PressureOf(string name) => string.Equals(name, "kPa", StringComparison.OrdinalIgnoreCase) ? PUnit.KPa : PUnit.Bar;
        internal static bool MetricOf(string name) => string.Equals(name, "Metric", StringComparison.OrdinalIgnoreCase);

        // At each world load, and on a settings change: everything is worked again
        internal static void Refresh()
        {
            _worldKnown = true;
            _loaded = LoadedNow();
            _state = null;   // read it all again
            _nextAt = 0;
            Build();
        }

        // Units.PollSeam: a cheap clock check, then (at most every PollMs) a changed own setting or file
        internal static void Poll()
        {
            long t = Now;
            if (t < _nextAt) return;
            _nextAt = t + PollMs;
            try { Build(); } catch (Exception) { Fallback(); }
        }

        // the settings changed: worked again at the next figure
        internal static void Changed() { _nextAt = 0; }
        internal static void Install() { Units.PollSeam = Poll; _nextAt = 0; _state = null; }
        internal static void Remove() { Units.PollSeam = null; Units.Set(new UnitSet()); _fileKey = ""; _unitsName = _pressName = _state = null; _said = null; _loaded = null; _worldKnown = false; }

        private static void Build()
        {
            if (_loaded == null && _worldKnown) _loaded = LoadedNow();
            string u = Main.Settings?.units, p = Main.Settings?.pressureUnit;
            string key = "";
            string path = null;
            if (_loaded == true) { path = FilePath(); key = path == null ? "" : Stamp(path); }
            string state = u + "|" + p + "|" + key + "|" + (_loaded == true ? "L" : "n");
            if (state == _state) return;   // nothing this reads has changed
            _state = state; _unitsName = u; _pressName = p; _fileKey = key;
            PUnit press = PressureOf(p);
            UnitSet set = null; string why = null;
            if (_loaded == true && path != null && key.Length > 0 && key != "\0")
            {
                string text = ReadAll(path);
                if (text == null) why = "the file couldn't be read";
                else if (!UnitsFile.Parse(text, press, out set, out why)) set = null;
            }
            else if (_loaded == true) why = "no settings file";
            if (set != null) { Units.Set(set); Say("units follow the translation mod: weight " + set.Weight + ", volume " + set.Volume + ", distance " + set.Distance + ", force " + set.Force + (set.Celsius ? ", C and " + set.Pressure : ", F and psi")); }
            else
            {
                Units.Set(UnitSet.Own(MetricOf(u), press, CultureInfo.CurrentCulture));
                if (_loaded == true && why != null) Say("units follow this mod's own setting (the translation mod's file: " + why + ")");
                else Say(null);
            }
        }

        private static void Fallback()
        {
            try { Units.Set(UnitSet.Own(MetricOf(Main.Settings?.units), PressureOf(Main.Settings?.pressureUnit), CultureInfo.CurrentCulture)); } catch (Exception) { Units.Set(new UnitSet()); }
        }

        private static void Say(string line)
        {
            if (line == null || line == _said) { if (line == null) _said = null; return; }
            _said = line;
            Main.Log?.Info("Realistic Steam and Fuel Use: " + line);
        }

        // whether the translation mod is loaded: the game's pack list holds its identifier. Asked at the world load only (null: the list doesn't exist yet, asked again at the next poll)
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool? LoadedNow()
        {
            if (LoadedSeam != null) return LoadedSeam();
            try { return Packs.Has(UnitsFile.PackId); }
            catch (Exception) { return false; }
        }

        // The Railroader home the way the game resolves it (Game.UserPaths.RailroaderDirectory; the translation mod looks the type up under both of its names), else -homedir or
        // Documents/Railroader as DebugLog does
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Home()
        {
            if (HomeSeam != null) return HomeSeam();
            try
            {
                foreach (string tn in new[] { "Game.HomeDirectory.UserPaths", "Game.UserPaths" })
                {
                    Type t = typeof(Model.Car).Assembly.GetType(tn, false);
                    if (t == null) continue;
                    PropertyInfo pr = t.GetProperty("RailroaderDirectory", BindingFlags.Static | BindingFlags.Public);
                    FieldInfo fi = t.GetField("RailroaderDirectory", BindingFlags.Static | BindingFlags.Public);
                    string home = (pr != null ? pr.GetValue(null, null) : fi?.GetValue(null)) as string;
                    if (!string.IsNullOrWhiteSpace(home) && Path.IsPathRooted(home)) return home;
                }
            }
            catch (Exception) { }
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                    if (string.Equals(args[i], "-homedir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && Path.IsPathRooted(args[i + 1])) return args[i + 1];
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return string.IsNullOrEmpty(docs) ? null : Path.Combine(docs, "Railroader");
            }
            catch (Exception) { return null; }
        }

        private static string FilePath()
        {
            string home = Home();
            return string.IsNullOrWhiteSpace(home) ? null : Path.Combine(home, "ModSettings", UnitsFile.FileName);
        }

        // the file's length and write time (a stat), "" when it isn't there or can't be seen
        private static string Stamp(string path)
        {
            try { var fi = new FileInfo(path); return fi.Exists ? fi.Length.ToString(CultureInfo.InvariantCulture) + "/" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture) : ""; }
            catch (Exception) { return ""; }
        }

        private static string ReadAll(string path)
        {
            try { return File.ReadAllText(path); }
            catch (Exception) { return null; }
        }
    }
}
