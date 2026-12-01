using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace RealisticFuelUse
{
    // Diesel start-up and shutdown sounds (0.5.3), game-free. The sounds are not ours: they come from an optional audio pack the player installs
    // (a mod folder holding Audio/PrimeMoverConfig.json and a WAV named "Start up ..." and one named "Shutdown ..."). This file reads the WAV,
    // finds the packs, says which kind of engine a pack is for and which pack an engine gets, and detects the change that makes a sound.
    // SoundPlay.cs (src/SoundPlay.cs) plays them on the game's audio.

    internal enum PackKind { Unknown = 0, Cyl6 = 1, Cyl12 = 2, Cyl16 = 3 }

    // RIFF PCM 16-bit, mono or stereo, any rate, to mono floats. Anything else is refused with a reason.
    internal static class SoundWav
    {
        internal const long MaxBytes = 64L * 1024 * 1024;   // a bigger file is refused unread

        // The mono samples (stereo: the two channels averaged), -1 to just under 1 (a sample / 32768), and the rate. false with a reason if it isn't a plain
        // 16-bit PCM WAV with at least one whole frame. A data chunk longer than the file (a cut-off file) plays what is there.
        internal static bool Decode(byte[] b, out float[] mono, out int rate, out string why)
        {
            mono = null; rate = 0; why = null;
            if (b == null || b.Length < 12) { why = "not a WAV file"; return false; }
            if (b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F' || b[8] != 'W' || b[9] != 'A' || b[10] != 'V' || b[11] != 'E') { why = "not a RIFF WAVE file"; return false; }
            int channels = 0, bits = 0, fmtTag = 0; bool haveFmt = false;
            long pos = 12;
            while (pos + 8 <= b.Length)
            {
                uint size = U32(b, pos + 4);
                long body = pos + 8;
                if (b[pos] == 'f' && b[pos + 1] == 'm' && b[pos + 2] == 't' && b[pos + 3] == ' ')
                {
                    if (size < 16 || body + 16 > b.Length) { why = "the fmt chunk is cut off"; return false; }
                    fmtTag = U16(b, body); channels = U16(b, body + 2); rate = (int)Math.Min(U32(b, body + 4), int.MaxValue); bits = U16(b, body + 14);
                    haveFmt = true;
                }
                else if (b[pos] == 'd' && b[pos + 1] == 'a' && b[pos + 2] == 't' && b[pos + 3] == 'a')
                {
                    if (!haveFmt) { why = "no fmt chunk before the data"; return false; }
                    if (fmtTag != 1) { why = "not plain PCM (format " + fmtTag + ")"; return false; }
                    if (bits != 16) { why = bits + "-bit, not 16-bit"; return false; }
                    if (channels != 1 && channels != 2) { why = channels + " channels, not mono or stereo"; return false; }
                    if (rate < 1) { why = "no sample rate"; return false; }
                    long avail = b.Length - body;
                    long len = size < avail ? size : avail;
                    int frame = 2 * channels;
                    long frames = len / frame;
                    if (frames < 1) { why = "no audio data"; return false; }
                    mono = new float[frames];
                    for (long i = 0; i < frames; i++)
                    {
                        long o = body + i * frame;
                        int s = (short)(b[o] | (b[o + 1] << 8));
                        if (channels == 2) s += (short)(b[o + 2] | (b[o + 3] << 8));
                        mono[i] = (channels == 2 ? s / 2f : (float)s) / 32768f;
                    }
                    return true;
                }
                long next = body + size + (size & 1);   // chunks sit on even offsets: an odd size has a pad byte
                if (next <= pos) break;
                pos = next;
            }
            why = haveFmt ? "no data chunk" : "no fmt chunk";
            return false;
        }

        private static uint U32(byte[] b, long o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        private static int U16(byte[] b, long o) => b[o] | (b[o + 1] << 8);

        // A file, read and decoded. Never throws; a bad file is a reason.
        internal static bool Load(string path, out float[] mono, out int rate, out string why)
        {
            mono = null; rate = 0; why = null;
            try
            {
                long len = new FileInfo(path).Length;
                if (len > MaxBytes) { why = "the file is over " + (MaxBytes / (1024 * 1024)) + " MB"; return false; }
                return Decode(File.ReadAllBytes(path), out mono, out rate, out why);
            }
            catch (Exception) { why = "the file couldn't be read"; return false; }
        }
    }

    internal static class SoundVolume
    {
        // the pack's volume (0 to 1) times the setting's percent, kept to the 0 to 1 a source takes
        internal static float Of(float pack, int percent)
        {
            if (percent < 0) percent = 0;
            float v = pack * percent / 100f;
            return float.IsNaN(v) || v < 0f ? 0f : v > 1f ? 1f : v;
        }
    }

    internal sealed class SoundPack
    {
        internal string Folder, DisplayName, StartPath, StopPath;
        internal float Volume = 1f;
        internal PackKind Kind;
        internal SoundSlots Slots;   // the engine's own sound: the files of the config's 9 notch loops and 16 transitions (a slot with no file is null)
    }

    // The set's whole engine sound: the file of each slot of the game's prime mover profile, from the pack's PrimeMoverConfig.json: notchLoops (9),
    // transitionsUp (8) and transitionsDown (8), the lengths the game's profile has whatever the config holds (a longer list is cut, a shorter one leaves its last
    // slots empty). A name that is missing, isn't a string or matches no file of the Audio folder itself (so a name with a path in it never does; case apart, the files may come from Windows) is an
    // empty slot: the game's own clip fills it.
    internal sealed class SoundSlots
    {
        internal const int Notches = 9, Transitions = 8, Total = Notches + 2 * Transitions;
        internal readonly string[] Notch = new string[Notches], Up = new string[Transitions], Down = new string[Transitions];
        internal int Missing;

        internal static SoundSlots Read(JObject cfg, string audioDir)
        {
            var s = new SoundSlots();
            string[] files;
            try { files = Directory.GetFiles(audioDir); Array.Sort(files, StringComparer.Ordinal); }
            catch (Exception) { files = new string[0]; }
            Fill(cfg, "notchLoops", s.Notch, files);
            Fill(cfg, "transitionsUp", s.Up, files);
            Fill(cfg, "transitionsDown", s.Down, files);
            foreach (string[] a in new[] { s.Notch, s.Up, s.Down }) foreach (string p in a) if (p == null) s.Missing++;
            return s;
        }

        private static void Fill(JObject cfg, string key, string[] into, string[] files)
        {
            JArray a = cfg == null ? null : cfg[key] as JArray;
            for (int i = 0; i < into.Length; i++)
            {
                JToken t = a != null && i < a.Count ? a[i] : null;
                into[i] = t != null && t.Type == JTokenType.String ? Find(files, (string)t) : null;
            }
        }

        private static string Find(string[] files, string name)
        {
            foreach (string f in files) if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }
    }

    internal static class SoundPacks
    {
        internal static string ModsDir;   // the folder this mod's own folder sits in
        private static List<SoundPack> _packs = new List<SoundPack>();
        internal static List<SoundPack> All => _packs;

        // which engine a pack is for, from its display name and then its folder name: the number before "567" ("16-567B", "6 567A", "12_567")
        internal static PackKind KindOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return PackKind.Unknown;
            int at = 0;
            while (true)
            {
                int i = text.IndexOf("567", at, StringComparison.Ordinal);
                if (i < 0) return PackKind.Unknown;
                at = i + 3;
                int j = i - 1;
                if (j >= 0 && (text[j] == '-' || text[j] == ' ' || text[j] == '_')) j--;
                int end = j;
                while (j >= 0 && text[j] >= '0' && text[j] <= '9') j--;
                int digits = end - j;
                if (digits < 1 || digits > 2) continue;
                int n = int.Parse(text.Substring(j + 1, digits));
                if (n == 16) return PackKind.Cyl16;
                if (n == 12) return PackKind.Cyl12;
                if (n == 6) return PackKind.Cyl6;
            }
        }

        internal static PackKind KindOf(string displayName, string folder)
        {
            PackKind k = KindOf(displayName);
            return k != PackKind.Unknown ? k : KindOf(folder);
        }

        // The packs in the mods folder, in folder-name order. A folder with no Audio/PrimeMoverConfig.json, or no "Start up" or no "Shutdown" WAV in
        // Audio, is not a pack (no line: most folders aren't); a config that can't be read is skipped with one line. log gets folder names only.
        internal static List<SoundPack> Scan(string modsDir, Action<string> log)
        {
            var found = new List<SoundPack>();
            if (string.IsNullOrEmpty(modsDir)) return found;
            string[] dirs;
            try { dirs = Directory.GetDirectories(modsDir); }
            catch (Exception) { return found; }
            Array.Sort(dirs, (x, y) =>
            {
                int c = string.Compare(Path.GetFileName(x), Path.GetFileName(y), StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(Path.GetFileName(x), Path.GetFileName(y));
            });
            foreach (string dir in dirs)
            {
                string folder = Path.GetFileName(dir);
                try
                {
                    string audio = Child(dir, "Audio", true);
                    if (audio == null) continue;
                    string cfg = Child(audio, "PrimeMoverConfig.json", false);
                    if (cfg == null) continue;
                    string start = Starting(audio, "Start up"), stop = Starting(audio, "Shutdown");
                    if (start == null || stop == null) continue;
                    var p = new SoundPack { Folder = folder, DisplayName = folder, StartPath = start, StopPath = stop };
                    JObject o;
                    try { o = JObject.Parse(File.ReadAllText(cfg)); }
                    catch (Exception) { log?.Invoke("the engine sound pack in \"" + folder + "\" has a PrimeMoverConfig.json that can't be read; skipped"); continue; }
                    JToken dn = o["displayName"], vol = o["volume"];
                    if (dn != null && dn.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)dn)) p.DisplayName = (string)dn;
                    if (vol != null && (vol.Type == JTokenType.Float || vol.Type == JTokenType.Integer))
                    {
                        float v = (float)vol;
                        p.Volume = float.IsNaN(v) ? 1f : v < 0f ? 0f : v > 1f ? 1f : v;
                    }
                    p.Kind = KindOf(p.DisplayName, folder);
                    p.Slots = SoundSlots.Read(o, audio);
                    found.Add(p);
                }
                catch (Exception) { log?.Invoke("the folder \"" + folder + "\" couldn't be read for an engine sound pack; skipped"); }
            }
            return found;
        }

        // the entry of dir named name, any case (the files may come from Windows; this runs on a case-sensitive file system too), the first in name order
        private static string Child(string dir, string name, bool folder)
        {
            string[] all = folder ? Directory.GetDirectories(dir) : Directory.GetFiles(dir);
            Array.Sort(all, StringComparer.Ordinal);
            foreach (string p in all) if (string.Equals(Path.GetFileName(p), name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        // the first .wav of dir whose name starts with prefix, any case
        private static string Starting(string dir, string prefix)
        {
            string[] all = Directory.GetFiles(dir);
            Array.Sort(all, StringComparer.Ordinal);
            foreach (string p in all)
            {
                string n = Path.GetFileName(p);
                if (n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && n.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return p;
            }
            return null;
        }

        // Read at every world load: the packs, and a line for a kind with more than one (the first by folder name is used).
        internal static void Load(Action<string> log)
        {
            _packs = Scan(ModsDir, log);
            for (int k = (int)PackKind.Cyl6; k <= (int)PackKind.Cyl16; k++)
            {
                SoundPack first = null; int n = 0;
                foreach (SoundPack p in _packs) if ((int)p.Kind == k) { if (first == null) first = p; n++; }
                if (n > 1) log?.Invoke("engine sound packs: " + n + " for the " + ((PackKind)k) + " engines; using \"" + first.Folder + "\"");
            }
        }

        internal static void Reset() { _packs = new List<SoundPack>(); }

        // the pack an engine of this kind gets: the first by folder name, or none
        internal static SoundPack For(PackKind kind)
        {
            if (kind == PackKind.Unknown) return null;
            List<SoundPack> l = _packs;
            for (int i = 0; i < l.Count; i++) if (l[i].Kind == kind) return l[i];
            return null;
        }

        // The set a locomotive plays: its saved pick (State.ReadSound: null is Automatic, "n:" None, "s:<display name>" the set of that name, first by folder
        // order; a name no installed set has is silent, no error) or, Automatic, the set its kind of engine gets.
        internal static SoundPack Pick(PackKind autoKind, string stored)
        {
            if (string.IsNullOrEmpty(stored)) return For(autoKind);
            if (stored == SoundPick.NoneValue) return null;
            if (!stored.StartsWith(SoundPick.NamePrefix, StringComparison.Ordinal)) return For(autoKind);   // a value no version of this mod wrote: as if unset
            int at = SoundPick.NamePrefix.Length, n = stored.Length - at;   // compared in place: a change allocates nothing
            List<SoundPack> l = _packs;
            for (int i = 0; i < l.Count; i++)
                if (l[i].DisplayName.Length == n && string.Compare(l[i].DisplayName, 0, stored, at, n, StringComparison.OrdinalIgnoreCase) == 0) return l[i];
            return null;   // a named set not installed here: silent
        }

        // internal, for the gate: put a pack list in place
        internal static void Set(List<SoundPack> packs) { _packs = packs ?? new List<SoundPack>(); }
    }

    // Which kind of 567 each of the game's diesels has: the GP7 and GP9, the F7 A and B and the SD7 are 16-cylinder, the SW1 is a 6-cylinder. The
    // game's livery ids are CarStyles, not locomotive definitions, so a locomotive's definition id is one of these. A Locomotive Gearing variant is
    // its base model (SmokeClass.BaseOf). Any other engine (another mod's) has no sound.
    internal static class SoundMap
    {
        private static readonly Dictionary<string, PackKind> Table = new Dictionary<string, PackKind>(StringComparer.Ordinal)
        {
            { "rr/ld-gp7", PackKind.Cyl16 }, { "rr/ld-gp9", PackKind.Cyl16 }, { "rr/ld-f7a", PackKind.Cyl16 }, { "rr/ld-f7b", PackKind.Cyl16 },
            { "rr/ld-sd7", PackKind.Cyl16 }, { "rr/ld-sw1", PackKind.Cyl6 },
        };

        // by id, made once per id (a variant's base id is a new string): asking again allocates nothing
        private static readonly Dictionary<string, PackKind> Seen = new Dictionary<string, PackKind>(StringComparer.Ordinal);

        internal static PackKind KindFor(string definitionId)
        {
            if (definitionId == null) return PackKind.Unknown;
            if (Seen.TryGetValue(definitionId, out PackKind k)) return k;
            if (!Table.TryGetValue(definitionId, out k))
            {
                string bid = SmokeClass.BaseOf(definitionId);
                if (bid == null || !Table.TryGetValue(bid, out k)) k = PackKind.Unknown;
            }
            Seen[definitionId] = k;
            return k;
        }
    }

    // The change that makes a sound: the engine's saved off flag, read on every machine the same way. The latch is per engine: unknown until the
    // first look (a world load, a join, a new engine: that look is a baseline, never a sound), then running or off.
    internal static class SoundEdge
    {
        internal const int Unknown = 0, Running = 1, Off = 2;
        internal const int Start = 1, Shutdown = -1, None = 0;

        // Always moves the latch to what is seen; says whether that was a start, a shutdown or nothing.
        internal static int Step(ref int latch, bool off)
        {
            int now = off ? Off : Running, was = latch;
            latch = now;
            if (was == Unknown || was == now) return None;
            return off ? Shutdown : Start;
        }
    }

    // The Engine tab's choice of sounds for one locomotive: Automatic, None, then each installed set's display name (the first of a repeated name; the same
    // case-blind match as SoundPacks.Pick). Saved as one string on the car: absent is Automatic, "n:" None, "s:<name>" a set. A saved name no set here has
    // is listed last as "<name> (not installed)", so the row never shows a choice it isn't.
    internal static class SoundPick
    {
        internal const string NoneValue = "n:", NamePrefix = "s:";
        internal const int AutomaticAt = 0, NoneAt = 1, FirstSetAt = 2;

        internal static string Named(string displayName) => NamePrefix + displayName;

        // the labels, and which one the saved value is
        internal static List<string> Labels(List<SoundPack> packs, string stored, out int selected)
        {
            var labels = new List<string> { "Automatic", "None" };
            selected = AutomaticAt;
            foreach (SoundPack p in packs)
            {
                bool seen = false;
                for (int i = FirstSetAt; i < labels.Count; i++) if (string.Equals(labels[i], p.DisplayName, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                if (!seen) labels.Add(p.DisplayName);
            }
            if (stored == NoneValue) selected = NoneAt;
            else if (!string.IsNullOrEmpty(stored) && stored.StartsWith(NamePrefix, StringComparison.Ordinal))
            {
                string name = stored.Substring(NamePrefix.Length);
                selected = -1;
                for (int i = FirstSetAt; i < labels.Count; i++) if (string.Equals(labels[i], name, StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
                if (selected < 0) { labels.Add(name + " (not installed)"); selected = labels.Count - 1; }
            }
            return labels;
        }

        // the value to save for the label at index (null: clear the key, Automatic). A "(not installed)" entry keeps the value it was made from.
        internal static string ValueAt(List<string> labels, int index, string stored)
        {
            if (index <= AutomaticAt || index >= labels.Count) return null;
            if (index == NoneAt) return NoneValue;
            string label = labels[index];
            const string tail = " (not installed)";
            if (index == labels.Count - 1 && label.EndsWith(tail, StringComparison.Ordinal) && !string.IsNullOrEmpty(stored) && stored == Named(label.Substring(0, label.Length - tail.Length))) return stored;
            return Named(label);
        }
    }
}
