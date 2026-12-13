using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ArKaosBackup
{
    /// <summary>
    /// Translates absolute paths of the source machine into those of the target machine
    /// (library, Documents, AppData, user profile, external files).
    /// The longest prefix always wins; matching ignores case and slash direction.
    /// </summary>
    public class PathMapper
    {
        class Pair { public string Old; public string New; }

        readonly List<Pair> pairs = new List<Pair>();
        Regex regex;

        public void Add(string oldPath, string newPath)
        {
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath)) return;
            string o = Trim(oldPath), n = Trim(newPath);
            if (pairs.Any(p => p.Old.Equals(o, StringComparison.OrdinalIgnoreCase))) return;
            pairs.Add(new Pair { Old = o, New = n });
            regex = null;
        }

        public IEnumerable<string> Describe()
        {
            foreach (var p in Ordered())
                if (!Same(p.Old, p.New)) yield return p.Old + "  ->  " + p.New;
        }

        static string Trim(string p)
        {
            p = p.Replace('/', '\\');
            if (p.Length > 3) p = p.TrimEnd('\\');
            return p;
        }

        static bool Same(string a, string b)
        {
            return string.Equals(Trim(a), Trim(b), StringComparison.OrdinalIgnoreCase);
        }

        List<Pair> Ordered()
        {
            return pairs.OrderByDescending(p => p.Old.Length).ToList();
        }

        Regex Build(out List<Pair> ordered)
        {
            // Pairs that do not change stay in the regex too: if the target library equals
            // the source one, it must win over a shorter prefix (e.g. the user profile)
            // that does change.
            ordered = Ordered();
            if (ordered.Count == 0) return null;
            var sb = new StringBuilder();
            sb.Append(@"(?<![A-Za-z0-9_])(?:");
            for (int i = 0; i < ordered.Count; i++)
            {
                if (i > 0) sb.Append('|');
                sb.Append("(?<p").Append(i).Append('>');
                foreach (char c in ordered[i].Old)
                {
                    if (c == '\\' || c == '/') sb.Append(@"[\\/]");
                    else sb.Append(Regex.Escape(c.ToString()));
                }
                sb.Append(')');
            }
            // The path must end there (separator, quote, end of text...)
            sb.Append(@")(?=[\\/""'<>|\s;,&]|$)");
            return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        List<Pair> orderedCache;

        /// <summary>Replaces the paths inside a text. count = number of replacements.</summary>
        public string MapText(string text, out int count)
        {
            if (regex == null) regex = Build(out orderedCache);
            int n = 0;
            if (regex == null) { count = 0; return text; }
            string result = regex.Replace(text, m =>
            {
                for (int i = 0; i < orderedCache.Count; i++)
                {
                    if (m.Groups["p" + i].Success)
                    {
                        if (Same(orderedCache[i].Old, orderedCache[i].New)) return m.Value;
                        n++;
                        string nw = orderedCache[i].New;
                        bool forward = m.Value.IndexOf('/') >= 0 && m.Value.IndexOf('\\') < 0;
                        return forward ? nw.Replace('\\', '/') : nw;
                    }
                }
                return m.Value;
            });
            count = n;
            return result;
        }

        /// <summary>Translates a single path (e.g. a registry or preferences string).</summary>
        public string MapPath(string path)
        {
            int n;
            return MapText(path, out n);
        }

        /// <summary>
        /// Adapts the paths in a text file, keeping its encoding.
        /// If the file is not text that decodes losslessly, it is returned unchanged.
        /// </summary>
        public byte[] MapTextFile(byte[] data, out int count)
        {
            count = 0;
            Encoding enc;
            int bom;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) { enc = new UTF8Encoding(false, true); bom = 3; }
            else if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) { enc = new UnicodeEncoding(false, false, true); bom = 2; }
            else if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) { enc = new UnicodeEncoding(true, false, true); bom = 2; }
            else { enc = new UTF8Encoding(false, true); bom = 0; }

            string text;
            try { text = enc.GetString(data, bom, data.Length - bom); }
            catch (ArgumentException) { return data; }

            // The text must round-trip byte for byte, otherwise it is left alone.
            byte[] back = enc.GetBytes(text);
            if (back.Length != data.Length - bom) return data;
            for (int i = 0; i < back.Length; i++) if (back[i] != data[bom + i]) return data;

            int n;
            string mapped = MapText(text, out n);
            if (n == 0) return data;
            count = n;
            byte[] body = enc.GetBytes(mapped);
            byte[] res = new byte[bom + body.Length];
            Array.Copy(data, 0, res, 0, bom);
            Array.Copy(body, 0, res, bom, body.Length);
            return res;
        }
    }
}
