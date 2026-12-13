using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ArKaosBackup
{
    public class RestoreOptions
    {
        /// <summary>Backup to restore (.zip).</summary>
        public string BackupFile;
        /// <summary>Folder where the library is restored (may differ from the source one).</summary>
        public string TargetLibrary;
        public bool RestoreLibrary = true;
        public bool RestoreDocuments = true;
        public bool RestoreAppData = true;
        public bool RestoreRegistry = true;
        public bool RestoreExternal = true;
        /// <summary>Activation/licence data in the registry: normally only on the same machine.</summary>
        public bool RestoreLicence;
        /// <summary>Remove from the library the data files that are not in the backup (they stay in the safety backup).</summary>
        public bool MirrorLibrary = true;
        /// <summary>Allows restoring into a non-empty folder that does not look like a library.</summary>
        public bool AllowNonLibraryTarget;
        /// <summary>Folder for the pre-restore safety backup and for the log.</summary>
        public string SafetyDir;
        public bool SkipProcessCheck;
        /// <summary>
        /// VideoMapper outputs: Mapping.xml entry in the backup -> (output ID -> monitor key | VideoOutputs.None | VideoOutputs.Keep).
        /// null = Mapping.xml files restored unchanged.
        /// </summary>
        public Dictionary<string, Dictionary<string, string>> VideoAssignments;
    }

    public class RestoreResult
    {
        public Manifest Manifest;
        public string TargetLibrary;
        public string SafetyBackup;
        public string LogFile;
        public int Written;
        public int Remapped;
        public int Deleted;
        public int SkippedSame;
        public int VideoOutputsChanged;
        public int Errors;
        public List<MediaRec> MissingMedia = new List<MediaRec>();
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Restores a backup on this machine for the current user, adapting absolute paths
    /// (library, Documents, AppData, profile) to the new location.
    /// A safety backup of the current state is always created before writing anything.
    /// </summary>
    public static class RestoreEngine
    {
        public const string SafetyFolderName = "ArKaosBackup restores";
        public const string ExternalFolderName = "_ExternalFiles";

        public static Manifest Inspect(string backupFile)
        {
            using (var zip = ZipFile.OpenRead(backupFile)) return BackupEngine.ReadManifest(zip);
        }

        /// <summary>Proposed library folder: the one MediaMaster uses here, otherwise Documents.</summary>
        public static string SuggestTargetLibrary(EnvInfo env, Manifest m)
        {
            string active = Locator.ActiveLibraryFromPrefs(env);
            if (!string.IsNullOrEmpty(active) && Directory.Exists(active)) return Util.NormalizeDir(active);
            string leaf = string.IsNullOrEmpty(m.LibraryDir) ? "Library v6" : Path.GetFileName(m.LibraryDir);
            return Path.Combine(env.ArKaosDocuments, "MediaMaster", leaf);
        }

        public static RestoreResult Run(EnvInfo env, RestoreOptions o, Action<string> log, Action<ProgressInfo> progress)
        {
            var logLines = new List<string>();
            Action<string> L = s => { logLines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log(s); };
            var res = new RestoreResult();
            string lib = Util.NormalizeDir(o.TargetLibrary);
            res.TargetLibrary = lib;
            string stamp = Util.Stamp();
            Directory.CreateDirectory(o.SafetyDir);
            res.LogFile = Path.Combine(o.SafetyDir, "Restore_" + Util.SafeFileName(env.MachineName) + "_" + stamp + ".log");

            try
            {
                RunCore(env, o, res, lib, stamp, L, progress);
            }
            catch (Exception ex)
            {
                res.Errors++;
                L("RESTORE ABORTED: " + ex.Message);
                throw;
            }
            finally
            {
                try { File.WriteAllLines(res.LogFile, logLines); } catch { }
            }
            return res;
        }

        static void RunCore(EnvInfo env, RestoreOptions o, RestoreResult res, string lib, string stamp,
                            Action<string> L, Action<ProgressInfo> progress)
        {
            L("Restoring from " + o.BackupFile);
            L("Target: machine " + env.MachineName + ", user " + env.UserName + ", library " + lib);

            // ---- preliminary checks
            if (!o.SkipProcessCheck)
            {
                var running = Util.RunningArKaosProcesses();
                if (running.Count > 0)
                    throw new InvalidOperationException("Close these ArKaos programs first: " + string.Join(", ", running));
            }
            if (Util.IsUnder(lib, o.SafetyDir) || Util.IsUnder(o.SafetyDir, lib))
                throw new InvalidOperationException("The safety backup folder cannot be inside the library (or vice versa).");
            if (Directory.Exists(lib) && !Locator.LooksLikeLibrary(lib) && Directory.EnumerateFileSystemEntries(lib).Any() && !o.AllowNonLibraryTarget)
                throw new InvalidOperationException("The folder " + lib + " is not empty and does not look like a MediaMaster library (no SimpleModeShow). Choose the right folder.");

            using (var zip = ZipFile.OpenRead(o.BackupFile))
            {
                Manifest m = BackupEngine.ReadManifest(zip);
                res.Manifest = m;
                XElement reg = BackupEngine.ReadRegistry(zip);
                L("Backup of " + m.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " from " + m.Machine + " (user " + m.User + "), library " + m.LibraryDir +
                  (m.MediaIncluded ? ", FULL (media included)" : ""));

                var targetOf = new Dictionary<string, string>
                {
                    { "library", lib }, { "documents", env.ArKaosDocuments }, { "roaming", env.Roaming }, { "local", env.Local }
                };
                var selected = new HashSet<string>();
                if (o.RestoreLibrary) selected.Add("library");
                if (o.RestoreDocuments) selected.Add("documents");
                if (o.RestoreAppData) { selected.Add("roaming"); selected.Add("local"); }

                foreach (var id in selected.ToList())
                {
                    if (!m.Files.Any(f => f.Root == id)) continue;
                    string err = Util.CheckWritable(targetOf[id]);
                    if (err != null) throw new UnauthorizedAccessException("Cannot write to " + targetOf[id] + ": " + err);
                }

                // ---- 1. backup integrity before touching anything
                L("Verifying the backup integrity...");
                int bad = BackupEngine.Verify(o.BackupFile, L, progress);
                if (bad > 0) throw new InvalidDataException("The backup file is damaged (" + bad + " files do not match). Restore cancelled.");

                // ---- 2. safety backup of the current state (data only: media that would be replaced are moved aside below)
                string safety = Path.Combine(o.SafetyDir, "PreRestore_" + Util.SafeFileName(env.MachineName) + "_" + stamp + ".zip");
                L("Safety backup of the current state to " + safety);
                var sb = BackupEngine.Run(env, new BackupOptions
                {
                    LibraryDir = Directory.Exists(lib) ? lib : null,
                    IncludeDocuments = true,
                    IncludeRoaming = true,
                    IncludeLocal = true,
                    IncludeRegistry = true,
                    IncludeExternal = false,
                    Verify = true,
                    OutputFile = safety
                }, s => L("  [safety] " + s), progress);
                if (!sb.Verified || sb.Manifest.Errors.Count > 0)
                    throw new IOException("The safety backup is not complete (" + sb.Manifest.Errors.Count + " errors). Restore cancelled: no file was changed.");
                res.SafetyBackup = safety;

                // ---- 3. path mapping
                var mapper = new PathMapper();
                mapper.Add(m.LibraryDir, lib);
                mapper.Add(m.ArKaosDocuments, env.ArKaosDocuments);
                mapper.Add(m.Documents, env.Documents);
                mapper.Add(m.Roaming, env.Roaming);
                mapper.Add(m.Local, env.Local);
                mapper.Add(m.UserProfile, env.UserProfile);

                var externalTargets = new Dictionary<int, string>();
                if (o.RestoreExternal)
                {
                    foreach (var x in m.External)
                    {
                        string t = mapper.MapPath(x.Original);
                        if (string.Equals(t, x.Original, StringComparison.OrdinalIgnoreCase))
                        {
                            string root = Path.GetPathRoot(x.Original);
                            bool rootOk = false;
                            try { rootOk = Directory.Exists(root); } catch { }
                            if (!rootOk) t = Path.Combine(lib, ExternalFolderName, x.Id.ToString("0000") + "_" + Path.GetFileName(x.Original));
                        }
                        externalTargets[x.Id] = t;
                        mapper.Add(x.Original, t);
                    }
                }
                foreach (var d in mapper.Describe()) L("Path adapted: " + d);

                // in the preferences the active library must become the restored one
                var prefsLib = new HashSet<string>(m.LibraryPathsInPrefs.Select(p => p.TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
                Func<string, string> prefsMap = s => prefsLib.Contains(s.TrimEnd('\\', '/')) ? lib : mapper.MapPath(s);

                // ---- 4. files
                var files = m.Files.Where(f => selected.Contains(f.Root)).ToList();
                long total = files.Sum(f => f.Size), done = 0;
                foreach (var f in files)
                {
                    string target = Path.Combine(targetOf[f.Root], f.Rel);
                    if (f.Root != "library" && Util.IsUnder(target, lib))
                    {
                        L("Skipped (it would land inside the target library): " + f.Entry);
                        done += f.Size;
                        continue;
                    }
                    var entry = zip.GetEntry(f.Entry);
                    if (entry == null) { res.Errors++; L("ERROR: missing from the backup " + f.Entry); continue; }
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        if (File.Exists(target))
                        {
                            var a = File.GetAttributes(target);
                            if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(target, a & ~FileAttributes.ReadOnly);
                        }
                        if (Util.IsMedia(f.Rel) && File.Exists(target))
                        {
                            // full backup: an identical file is not rewritten, a different one is moved aside
                            var fi = new FileInfo(target);
                            if (fi.Length == f.Size && fi.LastWriteTimeUtc.Ticks == f.MtimeUtc)
                            {
                                res.SkippedSame++;
                                done += f.Size;
                                progress(new ProgressInfo("Restoring files", done, total));
                                continue;
                            }
                            string aside = Path.Combine(o.SafetyDir, "PreRestore_" + stamp + "_media", f.Root, f.Rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(aside));
                            if (string.Equals(Path.GetPathRoot(Path.GetFullPath(aside)), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase))
                                File.Move(target, aside);
                            else
                                File.Copy(target, aside, true);
                            L("  different media file moved aside: " + aside);
                        }
                        string ext = Path.GetExtension(f.Rel);
                        bool text = Util.TextExtensions.Contains(ext), prefs = Util.PrefsExtensions.Contains(ext);
                        if ((text || prefs) && f.Size < 50L * 1024 * 1024)
                        {
                            byte[] bytes;
                            using (var s = entry.Open()) bytes = Util.ReadAll(s);
                            byte[] outBytes = bytes;
                            if (prefs)
                            {
                                var changes = new List<string>();
                                outBytes = PrefsFile.RemapPaths(bytes, prefsMap, changes);
                                foreach (var c in changes) L("  preferences " + f.Rel + ": " + c);
                            }
                            else
                            {
                                int n;
                                outBytes = mapper.MapTextFile(bytes, out n);
                                if (n > 0) L("  " + n + " paths adapted in " + f.Rel);
                                Dictionary<string, string> assign;
                                if (o.VideoAssignments != null && VideoOutputs.IsMappingFile(f.Rel) && o.VideoAssignments.TryGetValue(f.Entry, out assign))
                                {
                                    var changes = new List<string>();
                                    try
                                    {
                                        byte[] mapped = VideoOutputs.Apply(outBytes, assign, changes);
                                        foreach (var c in changes) L("  VideoMapper " + f.Rel + ": " + c);
                                        if (changes.Count == 0) L("  VideoMapper " + f.Rel + ": outputs left unchanged");
                                        res.VideoOutputsChanged += changes.Count;
                                        outBytes = mapped;
                                    }
                                    catch (Exception ex) { Warn(res, L, "VideoMapper " + f.Rel + ": " + ex.Message); }
                                }
                            }
                            if (!ReferenceEquals(outBytes, bytes)) res.Remapped++;
                            using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write)) fs.Write(outBytes, 0, outBytes.Length);
                            done += f.Size;
                        }
                        else
                        {
                            using (var s = entry.Open())
                            using (var fs = new FileStream(target, FileMode.Create, FileAccess.Write))
                                Util.CopyWithHash(s, fs, n => { done += n; progress(new ProgressInfo("Restoring files", done, total)); });
                        }
                        File.SetLastWriteTimeUtc(target, new DateTime(f.MtimeUtc, DateTimeKind.Utc));
                        res.Written++;
                        progress(new ProgressInfo("Restoring files", done, total));
                    }
                    catch (Exception ex)
                    {
                        res.Errors++;
                        L("ERROR writing " + target + ": " + ex.Message);
                    }
                }
                L("Files restored: " + res.Written + " (with adapted paths: " + res.Remapped + ")");

                // ---- 5. align the library: remove data files that are not in the backup (media files are never removed)
                if (o.RestoreLibrary && o.MirrorLibrary && m.Files.Any(f => f.Root == "library"))
                {
                    var keep = new HashSet<string>(m.Files.Where(f => f.Root == "library").Select(f => f.Rel), StringComparer.OrdinalIgnoreCase);
                    foreach (var file in Directory.EnumerateFiles(lib, "*", SearchOption.AllDirectories))
                    {
                        if (Util.IsMedia(file) || BackupEngine.IsOwnBackupFile(Path.GetFileName(file))) continue;
                        string rel = Util.Relative(lib, file);
                        if (rel.StartsWith(ExternalFolderName + "\\", StringComparison.OrdinalIgnoreCase) ||
                            rel.StartsWith("_FileEsterni\\", StringComparison.OrdinalIgnoreCase)) continue;
                        if (keep.Contains(rel)) continue;
                        try
                        {
                            File.SetAttributes(file, FileAttributes.Normal);
                            File.Delete(file);
                            res.Deleted++;
                            L("  removed (not in the backup, kept in the safety backup): " + rel);
                        }
                        catch (Exception ex) { res.Errors++; L("ERROR removing " + file + ": " + ex.Message); }
                    }
                }

                // ---- 6. registry
                if (o.RestoreRegistry && reg != null)
                {
                    int written, skipped;
                    RegistryIO.Import(reg, env, mapper, o.RestoreLicence, L, out written, out skipped);
                    L("Registry: " + written + " values written to HKCU\\" + env.RegistryKey +
                      (skipped > 0 ? ", " + skipped + " activation/licence values NOT restored (different machine)" : ""));
                }

                // ---- 7. external files
                if (o.RestoreExternal)
                {
                    foreach (var x in m.External)
                    {
                        string t = externalTargets[x.Id];
                        try
                        {
                            if (File.Exists(t))
                            {
                                string keepCopy = Path.Combine(o.SafetyDir, "PreRestore_" + stamp + "_external", x.Id.ToString("0000") + "_" + Path.GetFileName(t));
                                Directory.CreateDirectory(Path.GetDirectoryName(keepCopy));
                                File.Copy(t, keepCopy, true);
                            }
                            Directory.CreateDirectory(Path.GetDirectoryName(t));
                            using (var s = zip.GetEntry(x.Entry).Open())
                            using (var fs = new FileStream(t, FileMode.Create, FileAccess.Write)) s.CopyTo(fs);
                            File.SetLastWriteTimeUtc(t, new DateTime(x.MtimeUtc, DateTimeKind.Utc));
                            L("External file restored: " + t);
                        }
                        catch (Exception ex) { res.Errors++; L("ERROR external file " + t + ": " + ex.Message); }
                    }
                }

                // ---- 8. final checks
                PostChecks(env, m, lib, o, res, L);
            }
        }

        static void PostChecks(EnvInfo env, Manifest m, string lib, RestoreOptions o, RestoreResult res, Action<string> L)
        {
            string active = Locator.ActiveLibraryFromPrefs(env);
            if (active == null)
                Warn(res, L, "There are no MediaMaster preferences for this user: on first start choose the library " + lib + " in the preferences, BEFORE changing the show.");
            else if (!string.Equals(Util.NormalizeDir(active), lib, StringComparison.OrdinalIgnoreCase))
                Warn(res, L, "MediaMaster on this machine will open the library " + active + ", not the restored one (" + lib + "). Restore the preferences too, or change the library in MediaMaster.");
            else
                L("The MediaMaster preferences point to the restored library: " + lib);

            if (!env.IsSandbox)
            {
                string vw = VersionWarning(m);
                if (vw != null) Warn(res, L, vw);
            }

            if (o.VideoAssignments != null)
                L("VideoMapper outputs reassigned as chosen: " + res.VideoOutputsChanged + " changes.");
            else if (!string.Equals(m.Machine, env.MachineName, StringComparison.OrdinalIgnoreCase))
                Warn(res, L, "Different machine and VideoMapper outputs not reassigned: in VideoMapper check that every output is assigned to the right physical display.");
            if (res.SkippedSame > 0) L("Media files already present and identical (not rewritten): " + res.SkippedSame);

            foreach (var p in m.MissingReferences)
                L("Note: the backup references a file that was already missing on the source: " + p);

            res.MissingMedia = MissingMedia(env, m, lib);
            if (res.MissingMedia.Count > 0)
                Warn(res, L, res.MissingMedia.Count + " media files (" + Util.FormatSize(res.MissingMedia.Sum(x => x.Size)) +
                             ") are not in the library: copy them back (\"Copy missing media\" button).");
            else if (m.Media.Count > 0)
                L("All " + m.Media.Count + " media files are present.");

            L(res.Errors == 0 ? "Restore completed without errors." : "Restore completed with " + res.Errors + " errors.");
            L("Safety backup of the previous state: " + res.SafetyBackup);
        }

        /// <summary>Version number (e.g. 6.1.1) from a description like "ArKaos MediaMaster 6 (6.1.1.5078)": first three parts.</summary>
        public static string VersionOf(string install)
        {
            var mm = Regex.Match(install ?? "", @"\((\d+(?:[.,]\d+)*)");
            if (!mm.Success) return install;
            var parts = mm.Groups[1].Value.Replace(',', '.').Split('.').ToList();
            return string.Join(".", parts.Take(3));
        }

        /// <summary>Warning if the MediaMaster version on this PC differs from the backup's one (null if equal or unknown).</summary>
        public static string VersionWarning(Manifest m)
        {
            if (m.MediaMasterInstalls.Count == 0 && m.MediaMasterUsed == null) return null;
            var here = Locator.MediaMasterInstalls();
            // the version that last opened the show counts; otherwise every version installed on the source PC
            var vb = m.MediaMasterUsed != null ? new List<string> { m.MediaMasterUsed } : m.MediaMasterInstalls.Select(VersionOf).Distinct().ToList();
            var vh = here.Select(VersionOf).Distinct().ToList();
            if (vb.All(v => vh.Contains(v))) return null;
            return "Different MediaMaster version: the backup was made with " + string.Join(", ", vb) +
                   ", this PC has " + (here.Count == 0 ? "no MediaMaster installed" : string.Join(", ", vh)) +
                   ". Different versions may not read shows, presets and effects correctly: install the same version before opening the show.";
        }

        /// <summary>Outputs listed in the VideoMapper Mapping.xml files of the backup (for the given roots).</summary>
        public static List<MappedOutput> MappedOutputs(string backupFile, Manifest m, ICollection<string> roots, Action<string> log)
        {
            var list = new List<MappedOutput>();
            using (var zip = ZipFile.OpenRead(backupFile))
                foreach (var f in m.Files.Where(x => roots.Contains(x.Root) && VideoOutputs.IsMappingFile(x.Rel)))
                {
                    var e = zip.GetEntry(f.Entry);
                    if (e == null) continue;
                    try
                    {
                        byte[] b;
                        using (var s = e.Open()) b = Util.ReadAll(s);
                        list.AddRange(VideoOutputs.ReadMapping(b, f.Entry));
                    }
                    catch (Exception ex) { if (log != null) log("WARNING: " + f.Entry + " not readable: " + ex.Message); }
                }
            return list;
        }

        static void Warn(RestoreResult res, Action<string> L, string s)
        {
            res.Warnings.Add(s);
            L("WARNING: " + s);
        }

        static string MediaTarget(EnvInfo env, MediaRec x, string lib)
        {
            string root = x.Root == "library" ? lib : x.Root == "documents" ? env.ArKaosDocuments : x.Root == "roaming" ? env.Roaming : env.Local;
            return Path.Combine(root, x.Rel);
        }

        public static List<MediaRec> MissingMedia(EnvInfo env, Manifest m, string lib)
        {
            var list = new List<MediaRec>();
            foreach (var x in m.Media)
            {
                string t = MediaTarget(env, x, lib);
                try
                {
                    var fi = new FileInfo(t);
                    if (!fi.Exists || fi.Length != x.Size) list.Add(x);
                }
                catch { list.Add(x); }
            }
            return list;
        }

        /// <summary>
        /// Copies the missing media files from a folder (e.g. the old library or an external disk):
        /// first by the same relative path, then by matching name and size.
        /// </summary>
        public static List<MediaRec> CopyMissingMedia(EnvInfo env, Manifest m, string lib, List<MediaRec> missing, string sourceDir,
                                                      Action<string> L, Action<ProgressInfo> progress)
        {
            Dictionary<string, string> index = null;
            var still = new List<MediaRec>();
            long total = missing.Sum(x => x.Size), done = 0;
            int copied = 0;
            foreach (var x in missing)
            {
                string src = null;
                string direct = Path.Combine(sourceDir, x.Rel);
                if (File.Exists(direct) && new FileInfo(direct).Length == x.Size) src = direct;
                if (src == null)
                {
                    if (index == null)
                    {
                        progress(new ProgressInfo("Indexing " + sourceDir, 0, 0));
                        index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        try
                        {
                            foreach (var f in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
                            {
                                if (!Util.IsMedia(f)) continue;
                                try
                                {
                                    string key = Path.GetFileName(f) + "|" + new FileInfo(f).Length;
                                    if (!index.ContainsKey(key)) index[key] = f;
                                }
                                catch { }
                            }
                        }
                        catch (Exception ex) { L("WARNING: folder not fully readable: " + ex.Message); }
                    }
                    string found;
                    if (index.TryGetValue(Path.GetFileName(x.Rel) + "|" + x.Size, out found)) src = found;
                }
                if (src == null) { still.Add(x); done += x.Size; continue; }
                string target = MediaTarget(env, x, lib);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var s = Util.OpenShared(src))
                    using (var d = new FileStream(target, FileMode.Create, FileAccess.Write))
                        Util.CopyWithHash(s, d, n => { done += n; progress(new ProgressInfo("Copying media files", done, total)); });
                    File.SetLastWriteTimeUtc(target, new DateTime(x.MtimeUtc, DateTimeKind.Utc));
                    copied++;
                }
                catch (Exception ex)
                {
                    L("ERROR copying " + src + ": " + ex.Message);
                    still.Add(x);
                }
            }
            L("Media files copied: " + copied + ", still missing: " + still.Count);
            foreach (var x in still.Take(50)) L("  missing: " + x.Rel + " (" + Util.FormatSize(x.Size) + ")");
            if (still.Count > 50) L("  ... and " + (still.Count - 50) + " more");
            return still;
        }
    }
}
