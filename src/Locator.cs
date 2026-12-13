using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ArKaosBackup
{
    /// <summary>An installed MediaMaster.exe.</summary>
    public class MediaMasterExe
    {
        public string Exe;
        /// <summary>Product version of the executable, e.g. 6.1.1.5078.</summary>
        public string FullVersion;
        /// <summary>First three parts, e.g. 6.1.1.</summary>
        public string Version;
        /// <summary>Installation folder name, e.g. "ArKaos MediaMaster 6.1.1".</summary>
        public string Folder;
        public override string ToString() { return "MediaMaster " + Version + "  (" + Exe + ")"; }
    }

    /// <summary>Finds MediaMaster libraries, preferences and installations without assuming anything.</summary>
    public static class Locator
    {
        /// <summary>Preferences files of every MediaMaster version found in the profile.</summary>
        public static List<string> PrefsFiles(EnvInfo env)
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(env.Roaming)) return list;
                foreach (var d in Directory.GetDirectories(env.Roaming, "ArKaos MediaMaster*"))
                    foreach (var f in Directory.GetFiles(d, "*.prefs"))
                        list.Add(f);
            }
            catch { }
            return list;
        }

        /// <summary>Library paths written in the MediaMaster preferences.</summary>
        public static List<string> LibraryPathsFromPrefs(EnvInfo env)
        {
            var list = new List<string>();
            foreach (var f in PrefsFiles(env))
                foreach (var p in PrefsFile.ReadPaths(f))
                    if (!list.Contains(p, StringComparer.OrdinalIgnoreCase)) list.Add(p);
            return list;
        }

        public static bool LooksLikeLibrary(string dir)
        {
            try
            {
                return Directory.Exists(dir) &&
                       (Directory.Exists(Path.Combine(dir, "SimpleModeShow")) ||
                        File.Exists(Path.Combine(dir, "LibraryState.mlsn")));
            }
            catch { return false; }
        }

        /// <summary>
        /// Candidate libraries, most likely first: those named in the preferences,
        /// then those found in Documents\ArKaos\MediaMaster.
        /// </summary>
        public static List<string> LibraryCandidates(EnvInfo env)
        {
            var list = new List<string>();
            Action<string> add = p =>
            {
                if (string.IsNullOrEmpty(p)) return;
                string n;
                try { n = Util.NormalizeDir(p); } catch { return; }
                if (LooksLikeLibrary(n) && !list.Contains(n, StringComparer.OrdinalIgnoreCase)) list.Add(n);
            };
            foreach (var p in LibraryPathsFromPrefs(env)) add(p);
            string mm = Path.Combine(env.ArKaosDocuments, "MediaMaster");
            add(Path.Combine(mm, "Library v6"));
            try
            {
                if (Directory.Exists(mm))
                    foreach (var d in Directory.GetDirectories(mm).OrderByDescending(x => x)) add(d);
            }
            catch { }
            return list;
        }

        /// <summary>Library MediaMaster will open on this machine (from the preferences), or null.</summary>
        public static string ActiveLibraryFromPrefs(EnvInfo env)
        {
            var paths = LibraryPathsFromPrefs(env);
            return paths.Count > 0 ? paths[0] : null;
        }

        /// <summary>Installed MediaMaster executables, newest version first.</summary>
        public static List<MediaMasterExe> MediaMasterExecutables()
        {
            var list = new List<MediaMasterExe>();
            var roots = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            }.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                try
                {
                    foreach (var d in Directory.GetDirectories(r, "ArKaos*"))
                    {
                        string exe = Path.Combine(d, "MediaMaster.exe");
                        if (!File.Exists(exe) || list.Any(x => string.Equals(x.Exe, exe, StringComparison.OrdinalIgnoreCase))) continue;
                        string ver = "";
                        try { ver = FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? ""; } catch { }
                        list.Add(new MediaMasterExe { Exe = exe, FullVersion = ver, Version = ShortVersion(ver), Folder = Path.GetFileName(d) });
                    }
                }
                catch { }
            }
            return list.OrderByDescending(x => VersionKey(x.Version)).ToList();
        }

        /// <summary>First three parts of a version number ("6.1.1.5078" -> "6.1.1").</summary>
        public static string ShortVersion(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            var parts = v.Replace(',', '.').Split('.').Select(p => p.Trim()).Where(p => p.Length > 0).Take(3);
            return string.Join(".", parts);
        }

        public static long VersionKey(string v)
        {
            long k = 0;
            var parts = (v ?? "").Split('.');
            for (int i = 0; i < 3; i++)
            {
                int n = 0;
                if (i < parts.Length) int.TryParse(parts[i], out n);
                k = k * 100000 + n;
            }
            return k;
        }

        static readonly System.Text.RegularExpressions.Regex LogVersion =
            new System.Text.RegularExpressions.Regex(@"version:\s*ArKaos MediaMaster\s+(\d+\.\d+(?:\.\d+)?)");

        /// <summary>
        /// MediaMaster version that last ran, from "version: ArKaos MediaMaster 6.1.1" in the log.txt of the
        /// ArKaos MediaMaster* folders under roamingDir (AppData\Roaming, or the roaming folder of an extracted backup).
        /// </summary>
        public static string LastUsedVersion(string roamingDir)
        {
            try
            {
                if (!Directory.Exists(roamingDir)) return null;
                var logs = Directory.GetDirectories(roamingDir, "ArKaos MediaMaster*")
                    .Select(d => Path.Combine(d, "log.txt")).Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTimeUtc);
                foreach (var f in logs)
                {
                    string text;
                    using (var fs = Util.OpenShared(f))
                    using (var sr = new StreamReader(fs)) text = sr.ReadToEnd();
                    var mm = LogVersion.Matches(text);
                    if (mm.Count > 0) return mm[mm.Count - 1].Groups[1].Value;
                }
            }
            catch { }
            return null;
        }

        static readonly System.Text.RegularExpressions.Regex SettingsDirVersion =
            new System.Text.RegularExpressions.Regex(@"^ArKaos MediaMaster\s*(\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>A folder that belongs to a MediaMaster version older than the one in use.</summary>
        public class OlderVersionFolder
        {
            public string Path;
            /// <summary>Major version, e.g. 4.</summary>
            public int Version;
            /// <summary>"settings" (AppData\...\ArKaos MediaMaster N) or "library" (library named by its preferences).</summary>
            public string Kind;
        }

        /// <summary>
        /// Data of MediaMaster versions older than the one in use (e.g. MediaMaster 4 next to MediaMaster 6):
        /// the AppData folders "ArKaos MediaMaster N" with a lower N, and the libraries named in their preferences
        /// (LIBRARYROOTFOLDER). A library in use, or containing / contained in one, is never returned.
        /// currentVersion: version in use (e.g. 6.1.1); if null, the highest "ArKaos MediaMaster N" folder is taken as current.
        /// </summary>
        public static List<OlderVersionFolder> OlderVersionFolders(EnvInfo env, string currentVersion, IEnumerable<string> librariesInUse)
        {
            var result = new List<OlderVersionFolder>();
            var inUse = librariesInUse.Where(x => !string.IsNullOrEmpty(x)).Select(Util.NormalizeDir).ToList();
            var dirs = new List<KeyValuePair<int, string>>();
            foreach (var root in new[] { env.Roaming, env.Local })
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var d in Directory.GetDirectories(root, "ArKaos MediaMaster*"))
                    {
                        var mm = SettingsDirVersion.Match(System.IO.Path.GetFileName(d));
                        if (mm.Success) dirs.Add(new KeyValuePair<int, string>(int.Parse(mm.Groups[1].Value), d));
                    }
                }
                catch { }
            }
            int current = 0;
            if (!string.IsNullOrEmpty(currentVersion)) int.TryParse(currentVersion.Split('.')[0], out current);
            if (current <= 0 && dirs.Count > 0) current = dirs.Max(x => x.Key);
            foreach (var kv in dirs.Where(x => x.Key < current))
            {
                result.Add(new OlderVersionFolder { Path = kv.Value, Version = kv.Key, Kind = "settings" });
                string[] prefs;
                try { prefs = Directory.GetFiles(kv.Value, "*preferences*.xml"); }
                catch { continue; }
                foreach (var xml in prefs)
                {
                    try
                    {
                        foreach (var a in System.Xml.Linq.Extensions.Attributes(System.Xml.Linq.XDocument.Load(xml).Descendants(), "LIBRARYROOTFOLDER"))
                        {
                            if (string.IsNullOrWhiteSpace(a.Value)) continue;
                            string lib = Util.NormalizeDir(a.Value.Trim());
                            if (!Directory.Exists(lib) || !LooksLikeLibrary(lib)) continue;
                            if (inUse.Any(u => Util.IsUnder(u, lib) || Util.IsUnder(lib, u))) continue;
                            if (result.Any(r => string.Equals(r.Path, lib, StringComparison.OrdinalIgnoreCase))) continue;
                            result.Add(new OlderVersionFolder { Path = lib, Version = kv.Key, Kind = "library" });
                        }
                    }
                    catch { }
                }
            }
            return result;
        }

        /// <summary>Installed MediaMaster versions (folder and executable version).</summary>
        public static List<string> MediaMasterInstalls()
        {
            var list = new List<string>();
            var roots = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            }.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                try
                {
                    foreach (var d in Directory.GetDirectories(r, "ArKaos*"))
                    {
                        string exe = Path.Combine(d, "MediaMaster.exe");
                        if (!File.Exists(exe)) continue;
                        string ver = "";
                        try { ver = FileVersionInfo.GetVersionInfo(exe).ProductVersion; } catch { }
                        string s = Path.GetFileName(d) + (string.IsNullOrEmpty(ver) ? "" : " (" + ver + ")");
                        if (!list.Contains(s)) list.Add(s);
                    }
                }
                catch { }
            }
            return list;
        }
    }
}
