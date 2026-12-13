using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace ArKaosBackup
{
    /// <summary>What the launcher knows about an extracted backup folder.</summary>
    public class ShowFolderInfo
    {
        /// <summary>Folder where the backup zip was extracted (contains manifest.xml and library\).</summary>
        public string Folder;
        /// <summary>The extracted library: MediaMaster uses it in place.</summary>
        public string Library;
        public Manifest Manifest;
        /// <summary>MediaMaster version the show needs (e.g. 6.1.1), or null if unknown.</summary>
        public string RequiredVersion;
        /// <summary>Where RequiredVersion comes from, for the user.</summary>
        public string RequiredSource;
        public List<MediaMasterExe> Installed = new List<MediaMasterExe>();
        /// <summary>Installed MediaMaster with the required version, or null.</summary>
        public MediaMasterExe Match;
        /// <summary>Library data files listed in the manifest but missing from the folder.</summary>
        public List<string> MissingData = new List<string>();
        /// <summary>Media files of the library not in the folder (data-only backup).</summary>
        public List<MediaRec> MissingMedia = new List<MediaRec>();
        public LauncherState State;
        /// <summary>Library MediaMaster opens on this PC right now (from the preferences), or null.</summary>
        public string ActiveLibrary;

        public bool PrefsPointHere
        {
            get { return ActiveLibrary != null && string.Equals(Util.NormalizeDir(ActiveLibrary), Library, StringComparison.OrdinalIgnoreCase); }
        }
    }

    /// <summary>_launcher\launcher.xml in the show folder: what the launcher changed, to adapt again or switch back.</summary>
    public class LauncherState
    {
        /// <summary>Library path the files of the folder were last adapted to (the folder may have been moved since).</summary>
        public string AdaptedTo;
        /// <summary>Library MediaMaster used before the launcher switched it to this folder.</summary>
        public string PreviousLibrary;
        public DateTime LastLaunch;
        public string LastExe;
    }

    public class LaunchOptions
    {
        public MediaMasterExe MediaMaster;
        /// <summary>VideoMapper outputs of the show: output ID -> monitor key | VideoOutputs.None | VideoOutputs.Keep. null = unchanged.</summary>
        public Dictionary<string, string> VideoAssignments;
    }

    /// <summary>
    /// Launches MediaMaster directly on the library of an extracted backup, without copying it:
    /// adapts the absolute paths inside the extracted files, points the MediaMaster preferences of this user
    /// to the extracted library (keeping a copy of the previous preferences in the folder) and starts the
    /// installed MediaMaster whose version matches the backup. It can switch the preferences back afterwards.
    /// </summary>
    public static class Launcher
    {
        public const string StateFolderName = "_launcher";
        public const string MappingFile = "library/VideoMapper/Mapping.xml";

        public static bool IsShowFolder(string dir)
        {
            try
            {
                return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "manifest.xml")) &&
                       Directory.Exists(Path.Combine(dir, "library"));
            }
            catch { return false; }
        }

        public static ShowFolderInfo Inspect(EnvInfo env, string folder)
        {
            folder = Util.NormalizeDir(folder);
            if (!IsShowFolder(folder))
                throw new InvalidOperationException("This is not an extracted backup: " + folder + " has no manifest.xml and library folder. Extract the WHOLE backup zip and choose the folder.");
            var info = new ShowFolderInfo { Folder = folder, Library = Path.Combine(folder, "library") };
            info.Manifest = Manifest.FromXml(XDocument.Load(Path.Combine(folder, "manifest.xml")));
            var m = info.Manifest;
            if (!Locator.LooksLikeLibrary(info.Library))
                throw new InvalidOperationException("The extracted library is not complete (no SimpleModeShow): " + info.Library);

            // required version: the one that last opened the show, otherwise what the source PC had installed
            if (m.MediaMasterUsed != null) { info.RequiredVersion = m.MediaMasterUsed; info.RequiredSource = "last opened with this version (backup)"; }
            if (info.RequiredVersion == null)
            {
                string v = Locator.LastUsedVersion(Path.Combine(folder, "roaming"));
                if (v != null) { info.RequiredVersion = v; info.RequiredSource = "last opened with this version (MediaMaster log in the backup)"; }
            }
            if (info.RequiredVersion == null && m.MediaMasterInstalls.Count > 0)
            {
                var vs = m.MediaMasterInstalls.Select(RestoreEngine.VersionOf).Distinct().OrderByDescending(Locator.VersionKey).ToList();
                info.RequiredVersion = vs[0];
                info.RequiredSource = vs.Count == 1 ? "installed on the source PC" : "newest of the versions installed on the source PC (" + string.Join(", ", vs) + ")";
            }

            info.Installed = env.IsSandbox ? new List<MediaMasterExe>() : Locator.MediaMasterExecutables();
            if (info.RequiredVersion != null)
                info.Match = info.Installed.FirstOrDefault(x => x.Version == info.RequiredVersion);

            foreach (var f in m.Files.Where(x => x.Root == "library"))
                if (!File.Exists(Path.Combine(info.Library, f.Rel))) info.MissingData.Add(f.Rel);
            foreach (var x in m.Media.Where(x => x.Root == "library"))
            {
                var fi = new FileInfo(Path.Combine(info.Library, x.Rel));
                if (!fi.Exists || fi.Length != x.Size) info.MissingMedia.Add(x);
            }

            info.State = ReadState(folder);
            info.ActiveLibrary = Locator.ActiveLibraryFromPrefs(env);
            return info;
        }

        public static string Summary(ShowFolderInfo info)
        {
            var m = info.Manifest;
            var lines = new List<string>();
            lines.Add("Show folder:      " + info.Folder);
            lines.Add("Backup of:        " + m.Created.ToLocalTime().ToString("dd/MM/yyyy HH:mm") + " from " + m.Machine + " / " + m.User);
            lines.Add("Library:          " + info.Library + "  (used in place, not copied)");
            lines.Add("MediaMaster:      " + (info.RequiredVersion == null ? "version unknown" : info.RequiredVersion + "  - " + info.RequiredSource));
            lines.Add("Installed here:   " + (info.Installed.Count == 0 ? "no MediaMaster" : string.Join(", ", info.Installed.Select(x => x.Version))));
            if (info.MissingData.Count > 0) lines.Add("WARNING: " + info.MissingData.Count + " data files of the library are missing (was the zip fully extracted?)");
            if (info.MissingMedia.Count > 0)
                lines.Add("Media files missing in the folder: " + info.MissingMedia.Count + " (" + Util.FormatSize(info.MissingMedia.Sum(x => x.Size)) + ")" +
                          (m.MediaIncluded ? "" : " - data-only backup: copy them with \"Copy missing media...\""));
            else lines.Add("Media files:      all present");
            lines.Add("Now MediaMaster opens: " + (info.ActiveLibrary ?? "(no preferences on this PC)") + (info.PrefsPointHere ? "  = this show" : ""));
            if (info.State != null && info.State.PreviousLibrary != null && info.PrefsPointHere)
                lines.Add("Before the launcher: " + info.State.PreviousLibrary);
            return string.Join(Environment.NewLine, lines);
        }

        /// <summary>VideoMapper outputs of the extracted library.</summary>
        public static List<MappedOutput> MappedOutputs(ShowFolderInfo info)
        {
            string f = Path.Combine(info.Library, "VideoMapper", "Mapping.xml");
            if (!File.Exists(f)) return new List<MappedOutput>();
            return VideoOutputs.ReadMapping(File.ReadAllBytes(f), MappingFile);
        }

        /// <summary>
        /// Prepares the folder and the preferences, then starts MediaMaster. Returns the started process.
        /// Nothing of the show is copied: only the preferences file of this user is changed (a copy of it is kept
        /// in the show folder, _launcher\PreLaunch_*).
        /// </summary>
        public static Process Launch(EnvInfo env, ShowFolderInfo info, LaunchOptions o, Action<string> L)
        {
            if (o.MediaMaster == null || !File.Exists(o.MediaMaster.Exe)) throw new InvalidOperationException("Choose an installed MediaMaster.");
            var running = env.IsSandbox ? new List<string>() : Util.RunningArKaosProcesses();
            if (running.Count > 0)
                throw new InvalidOperationException("Close these ArKaos programs first: " + string.Join(", ", running) +
                                                    " (MediaMaster writes its preferences on exit and would undo the switch).");
            if (info.MissingData.Count > 0)
                throw new InvalidOperationException(info.MissingData.Count + " data files of the library are missing: extract the whole zip again.");
            string err = Util.CheckWritable(info.Library);
            if (err != null) throw new UnauthorizedAccessException("MediaMaster must be able to write in the show folder: " + info.Library + " (" + err + ")");

            var m = info.Manifest;
            var state = info.State ?? new LauncherState();
            string stamp = Util.Stamp();
            L("Launching the show in " + info.Folder);

            // ---- 1. paths inside the extracted files -> this folder
            var mapper = new PathMapper();
            if (!string.IsNullOrEmpty(m.LibraryDir)) mapper.Add(m.LibraryDir, info.Library);
            if (!string.IsNullOrEmpty(state.AdaptedTo) && !string.Equals(state.AdaptedTo, info.Library, StringComparison.OrdinalIgnoreCase))
                mapper.Add(state.AdaptedTo, info.Library);   // the folder was moved after an earlier launch
            string docs = Path.Combine(info.Folder, "documents");
            if (Directory.Exists(docs) && !string.IsNullOrEmpty(m.Documents)) mapper.Add(m.ArKaosDocuments, docs);
            foreach (var x in m.External)
            {
                string local = Path.Combine(info.Folder, x.Entry.Replace('/', '\\'));
                if (File.Exists(local)) mapper.Add(x.Original, local);
            }
            int adapted = 0;
            foreach (var f in m.Files.Where(x => x.Root == "library"))
            {
                string ext = Path.GetExtension(f.Rel);
                if (!Util.TextExtensions.Contains(ext) || f.Size > 50L * 1024 * 1024) continue;
                string path = Path.Combine(info.Library, f.Rel);
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    int n;
                    byte[] outBytes = mapper.MapTextFile(bytes, out n);
                    if (n == 0 || ReferenceEquals(outBytes, bytes)) continue;
                    var t = File.GetLastWriteTimeUtc(path);
                    File.WriteAllBytes(path, outBytes);
                    File.SetLastWriteTimeUtc(path, t);
                    adapted++;
                    L("  " + n + " paths adapted in library\\" + f.Rel);
                }
                catch (Exception ex) { L("WARNING: " + f.Rel + " not adapted: " + ex.Message); }
            }
            L("Files adapted to this folder: " + adapted);

            // ---- 2. VideoMapper outputs
            if (o.VideoAssignments != null)
            {
                string mf = Path.Combine(info.Library, "VideoMapper", "Mapping.xml");
                if (File.Exists(mf))
                {
                    var changes = new List<string>();
                    byte[] mapped = VideoOutputs.Apply(File.ReadAllBytes(mf), o.VideoAssignments, changes);
                    if (changes.Count > 0)
                    {
                        var t = File.GetLastWriteTimeUtc(mf);
                        File.WriteAllBytes(mf, mapped);
                        File.SetLastWriteTimeUtc(mf, t);
                    }
                    foreach (var c in changes) L("  VideoMapper: " + c);
                    if (changes.Count == 0) L("  VideoMapper: outputs left unchanged");
                }
            }

            // ---- 3. preferences of this user -> the extracted library
            string previous = info.PrefsPointHere ? state.PreviousLibrary : info.ActiveLibrary;
            var prefs = Locator.PrefsFiles(env);
            string keepDir = Path.Combine(info.Folder, StateFolderName, "PreLaunch_" + stamp);
            if (prefs.Count > 0)
            {
                foreach (var p in prefs)
                {
                    string copy = Path.Combine(keepDir, Path.GetFileName(Path.GetDirectoryName(p)), Path.GetFileName(p));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.Copy(p, copy, true);
                    var changes = new List<string>();
                    string active = info.ActiveLibrary;
                    byte[] b = File.ReadAllBytes(p);
                    byte[] nb = PrefsFile.RemapPaths(b, s => SamePath(s, active) || SamePath(s, state.AdaptedTo) ? info.Library : s, changes);
                    if (!ReferenceEquals(nb, b)) File.WriteAllBytes(p, nb);
                    foreach (var c in changes) L("  preferences " + Path.GetFileName(p) + ": " + c);
                }
                L("Copy of the previous preferences: " + keepDir);
            }
            else
            {
                // MediaMaster never ran for this user: start from the preferences of the show
                string src = Path.Combine(info.Folder, "roaming");
                var showPrefs = Directory.Exists(src)
                    ? Directory.GetDirectories(src, "ArKaos MediaMaster*").SelectMany(d => Directory.GetFiles(d, "*.prefs")).ToList()
                    : new List<string>();
                var libs = new HashSet<string>(m.LibraryPathsInPrefs.Select(x => x.TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
                foreach (var p in showPrefs)
                {
                    string target = Path.Combine(env.Roaming, Path.GetFileName(Path.GetDirectoryName(p)), Path.GetFileName(p));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    var changes = new List<string>();
                    byte[] b = File.ReadAllBytes(p);
                    byte[] nb = PrefsFile.RemapPaths(b, s => libs.Contains(s.TrimEnd('\\', '/')) ? info.Library : s, changes);
                    File.WriteAllBytes(target, nb);
                    L("No MediaMaster preferences for this user: the show's preferences were written to " + target);
                }
                if (showPrefs.Count == 0)
                    L("WARNING: no MediaMaster preferences here or in the backup: in MediaMaster choose the library " + info.Library + " in the preferences.");
            }
            string now = Locator.ActiveLibraryFromPrefs(env);
            if (now == null || !SamePath(now, info.Library))
                L("WARNING: the preferences do not point to the show (" + (now ?? "none") + "): in MediaMaster choose the library " + info.Library);
            else L("MediaMaster will open the library " + info.Library);

            state.AdaptedTo = info.Library;
            state.PreviousLibrary = previous;
            state.LastLaunch = DateTime.Now;
            state.LastExe = o.MediaMaster.Exe;
            WriteState(info.Folder, state);
            info.State = state;
            info.ActiveLibrary = now;

            // ---- 4. start the matching MediaMaster
            if (info.RequiredVersion != null && o.MediaMaster.Version != info.RequiredVersion)
                L("WARNING: starting MediaMaster " + o.MediaMaster.Version + ", the show needs " + info.RequiredVersion + ".");
            L("Starting " + o.MediaMaster.Exe);
            var psi = new ProcessStartInfo(o.MediaMaster.Exe) { WorkingDirectory = Path.GetDirectoryName(o.MediaMaster.Exe), UseShellExecute = true };
            return Process.Start(psi);
        }

        /// <summary>Points the MediaMaster preferences back to the library used before the launcher.</summary>
        public static bool SwitchBack(EnvInfo env, ShowFolderInfo info, Action<string> L)
        {
            var state = info.State ?? ReadState(info.Folder);
            if (state == null || string.IsNullOrEmpty(state.PreviousLibrary)) { L("No previous library recorded: nothing to switch back."); return false; }
            if (!env.IsSandbox && Util.RunningArKaosProcesses().Contains("MediaMaster")) throw new InvalidOperationException("Close MediaMaster first.");
            int n = 0;
            foreach (var p in Locator.PrefsFiles(env))
            {
                var changes = new List<string>();
                byte[] b = File.ReadAllBytes(p);
                byte[] nb = PrefsFile.RemapPaths(b, s => SamePath(s, info.Library) ? state.PreviousLibrary : s, changes);
                if (!ReferenceEquals(nb, b)) { File.WriteAllBytes(p, nb); n++; }
                foreach (var c in changes) L("  preferences " + Path.GetFileName(p) + ": " + c);
            }
            info.ActiveLibrary = Locator.ActiveLibraryFromPrefs(env);
            L(n > 0 ? "MediaMaster will open again " + state.PreviousLibrary : "The preferences did not point to the show: nothing changed.");
            return n > 0;
        }

        static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a.Replace('/', '\\').TrimEnd('\\'), b.Replace('/', '\\').TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static string StateFile(string folder) { return Path.Combine(folder, StateFolderName, "launcher.xml"); }

        static LauncherState ReadState(string folder)
        {
            try
            {
                string f = StateFile(folder);
                if (!File.Exists(f)) return null;
                var x = XDocument.Load(f).Root;
                var s = new LauncherState
                {
                    AdaptedTo = (string)x.Attribute("adaptedTo"),
                    PreviousLibrary = (string)x.Attribute("previousLibrary"),
                    LastExe = (string)x.Attribute("lastExe")
                };
                DateTime t;
                if (DateTime.TryParse((string)x.Attribute("lastLaunch"), System.Globalization.CultureInfo.InvariantCulture,
                                      System.Globalization.DateTimeStyles.RoundtripKind, out t)) s.LastLaunch = t;
                if (string.IsNullOrEmpty(s.PreviousLibrary)) s.PreviousLibrary = null;
                return s;
            }
            catch { return null; }
        }

        static void WriteState(string folder, LauncherState s)
        {
            string f = StateFile(folder);
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            new XDocument(new XElement("Launcher",
                new XAttribute("adaptedTo", s.AdaptedTo ?? ""),
                new XAttribute("previousLibrary", s.PreviousLibrary ?? ""),
                new XAttribute("lastLaunch", s.LastLaunch.ToString("o")),
                new XAttribute("lastExe", s.LastExe ?? ""))).Save(f);
        }
    }
}
