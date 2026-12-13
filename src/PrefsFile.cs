using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ArKaosBackup
{
    /// <summary>
    /// Reads and changes strings in MediaMaster FlatBuffers files
    /// (MediaMasterPreferences.prefs, file identifier "MMP7").
    ///
    /// The library path is a FlatBuffers string: [uint32 length][UTF-8 bytes][0].
    /// Its users reach it through a uint32 offset relative to their own position.
    /// To change it without rebuilding the whole buffer, the new string is appended at the
    /// end of the file, the offsets that pointed to the old one are redirected to the new one
    /// and the buffer size prefix is updated. The old string stays as unreferenced data
    /// (allowed by the format). MediaMaster rewrites the whole file on exit anyway.
    /// </summary>
    public static class PrefsFile
    {
        public class FbString
        {
            public int Pos;
            public int Length;
            public string Value;
            public List<int> Refs = new List<int>();
        }

        static readonly Regex AbsPath = new Regex(@"^(?:[A-Za-z]:[\\/]|\\\\)", RegexOptions.Compiled);

        public static bool LooksLikePath(string s)
        {
            return s != null && AbsPath.IsMatch(s);
        }

        public static List<FbString> FindStrings(byte[] d)
        {
            var result = new List<FbString>();
            var strict = new UTF8Encoding(false, true);
            for (int s = 0; s + 5 <= d.Length; s += 4)
            {
                uint len = BitConverter.ToUInt32(d, s);
                if (len < 1 || len > 4096) continue;
                long end = (long)s + 4 + len;
                if (end >= d.Length || d[end] != 0) continue;
                bool ok = true;
                for (int i = s + 4; i < end; i++)
                {
                    if (d[i] < 0x20 || d[i] == 0x7F) { ok = false; break; }
                }
                if (!ok) continue;
                string value;
                try { value = strict.GetString(d, s + 4, (int)len); }
                catch (ArgumentException) { continue; }

                var fs = new FbString { Pos = s, Length = (int)len, Value = value };
                for (int p = 0; p + 4 <= d.Length; p += 4)
                {
                    if (p == s) continue;
                    uint off = BitConverter.ToUInt32(d, p);
                    if (off != 0 && (long)p + off == s) fs.Refs.Add(p);
                }
                if (fs.Refs.Count > 0) result.Add(fs);
            }
            return result;
        }

        /// <summary>Strings of the file that are absolute paths (e.g. the library folder).</summary>
        public static List<string> ReadPaths(string file)
        {
            var list = new List<string>();
            try
            {
                byte[] d;
                using (var fs = Util.OpenShared(file)) d = Util.ReadAll(fs);
                foreach (var s in FindStrings(d))
                    if (LooksLikePath(s.Value)) list.Add(s.Value);
            }
            catch { }
            return list;
        }

        /// <summary>
        /// Applies map() to every path string. Returns the original bytes if nothing changes.
        /// </summary>
        public static byte[] RemapPaths(byte[] d, Func<string, string> map, List<string> changes)
        {
            var strings = FindStrings(d);
            var output = new List<byte>(d);
            bool changed = false;
            foreach (var s in strings)
            {
                if (!LooksLikePath(s.Value)) continue;
                string nv = map(s.Value);
                if (nv == null || nv == s.Value) continue;

                while (output.Count % 4 != 0) output.Add(0);
                int newPos = output.Count;
                byte[] nb = Encoding.UTF8.GetBytes(nv);
                output.AddRange(BitConverter.GetBytes((uint)nb.Length));
                output.AddRange(nb);
                output.Add(0);
                foreach (int r in s.Refs)
                {
                    byte[] off = BitConverter.GetBytes((uint)(newPos - r));
                    for (int i = 0; i < 4; i++) output[r + i] = off[i];
                }
                if (changes != null) changes.Add(s.Value + "  ->  " + nv);
                changed = true;
            }
            if (!changed) return d;
            while (output.Count % 4 != 0) output.Add(0);
            byte[] res = output.ToArray();

            // Buffer size prefix (FlatBuffers "size prefixed")
            if (d.Length >= 4 && BitConverter.ToUInt32(d, 0) == (uint)(d.Length - 4))
            {
                byte[] size = BitConverter.GetBytes((uint)(res.Length - 4));
                Array.Copy(size, 0, res, 0, 4);
            }

            // Check: every new value must be reachable from the same fields
            var check = FindStrings(res);
            foreach (var s in strings)
            {
                if (!LooksLikePath(s.Value)) continue;
                string nv = map(s.Value);
                if (nv == null || nv == s.Value) continue;
                bool found = false;
                foreach (var c in check)
                {
                    if (c.Value == nv && c.Refs.Count >= s.Refs.Count) { found = true; break; }
                }
                if (!found) throw new InvalidDataException("Preferences file check failed for the string " + s.Value);
            }
            return res;
        }
    }
}
