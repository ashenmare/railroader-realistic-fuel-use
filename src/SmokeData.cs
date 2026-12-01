using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;

namespace RealisticFuelUse
{
    internal static partial class SmokeClass
    {
        internal const string FileName = "smoke.json";
        internal static string Dir;

        // {"<definition id>": "roots" | "turbo" | "neutral"}, read at every world load from this mod's own folder. A line that isn't one of the
        // three words is ignored with one log line; a file that can't be read is skipped with one line.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Load()
        {
            _over = new Dictionary<string, Aspiration>(StringComparer.Ordinal);
            string dir = Dir;
            if (string.IsNullOrEmpty(dir)) return;
            string path = Path.Combine(dir, FileName);
            try
            {
                if (!File.Exists(path)) return;
                JObject o = JObject.Parse(File.ReadAllText(path));
                foreach (JProperty p in o.Properties())
                {
                    if (p.Value.Type == JTokenType.String && Parse((string)p.Value, out Aspiration a)) _over[p.Name] = a;
                    else Main.Log?.Warning("Realistic Steam and Fuel Use: smoke.json: \"" + PathClean.CleanText(p.Name) + "\" isn't roots, turbo or neutral; ignored.");
                }
            }
            catch (Exception e) { Main.Log?.Warning("Realistic Steam and Fuel Use: couldn't read smoke.json: " + PathClean.CleanText(e.Message)); }
        }
    }
}
