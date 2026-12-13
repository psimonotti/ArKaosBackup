using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ArKaosBackup
{
    public class BackupOptions
    {
        /// <summary>MediaMaster library folder. May be null (e.g. a machine without a library).</summary>
        public string LibraryDir;
        public bool IncludeDocuments = true;
        public bool IncludeRoaming = true;
        public bool IncludeLocal = true;
        public bool IncludeRegistry = true;
        public bool IncludeExternal = true;
        public bool Verify = true;
        public string OutputFile;
        /// <summary>Also include video, audio, images and the other media files: the whole show in one file.</summary>
        public bool IncludeMedia;
        /// <summary>
        /// Put this program (ArKaosBackup.exe) in the root of the ZIP. Extracting the ZIP then gives a folder
        /// from which the program can launch the show in place (Launch tab) or restore it.
        /// </summary>
        public bool IncludeProgram;
        /// <summary>
        /// Also include the data of MediaMaster versions older than the one in use (e.g. the MediaMaster 4 library
        /// and its AppData settings). Off by default: the show does not use them.
        /// </summary>
        public bool IncludeOlderVersions;
    }

    public class BackupResult
    {
        public Manifest Manifest;
        public string OutputFile;
        public long ZipBytes;
        public bool Verified;
        public int VerifyErrors;
    }

    /// <summary>
    /// Creates the backup: a single ZIP file with
    ///   library/...    the MediaMaster library (everything but media files, unless it is a full backup)
    ///   documents/...  Documents\ArKaos (other libraries, .vmp projects, templates)
    ///   roaming/...    AppData\Roaming\ArKaos* (preferences, settings, logs)
    ///   local/...      AppData\Local\ArKaos*
    ///   external/...   files outside these folders referenced by absolute path
    ///   registry.xml   HKCU\Software\ArKaos
    ///   manifest.xml   source, file list with SHA-256, list of the media files left out
    ///   ArKaosBackup.exe  this program (option)
    /// </summary>
    public static class BackupEngine
    {
        class RootDef
        {
            public RootRec Rec;
            public string TopPrefix;          // if set: only first-level subfolders starting with this prefix
            public List<string> Excluded = new List<string>();
        }

        class DataFile
        {
            public FileRec Rec;
            public string Full;
        }

        /// <summary>Name of this program inside the ZIP (IncludeProgram option).</summary>
        public const string ProgramEntryName = "ArKaosBackup.exe";
        /// <summary>Name of the user guide inside the ZIP (written with the program).</summary>
        public const string GuideEntryName = "ArKaosBackup Guide.html";

        /// <summary>The user guide embedded by build.ps1 (guide\ArKaosBackup_Guide.html), or null if this build has none.</summary>
        public static Stream GuideStream()
        {
            return System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ArKaosBackup.Guide.html");
        }

        static readonly Regex TextPathRegex = new Regex(@"(?<![A-Za-z0-9_])[A-Za-z]:(?:\\\\|[\\/])[^""'<>|\r\n\t*?]+", RegexOptions.Compiled);

        public static bool IsOwnBackupFile(string name)
        {
            return name.StartsWith("ArKaosBackup_", StringComparison.OrdinalIgnoreCase) && (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                || name.StartsWith("PreRestore_", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".zip.partial", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".exe.partial", StringComparison.OrdinalIgnoreCase);
        }

        public static BackupResult Run(EnvInfo env, BackupOptions o, Action<string> log, Action<ProgressInfo> progress)
        {
            var logLines = new List<string>();
            Action<string> L = s => { logLines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log(s); };

            var m = new Manifest();
            m.Created = DateTime.UtcNow;
            m.Tool = Util.ToolName + " " + Util.ToolVersion;
            m.Machine = env.MachineName;
            m.User = env.UserName;
            m.UserProfile = env.UserProfile;
            m.Documents = env.Documents;
            m.Roaming = env.Roaming;
            m.Local = env.Local;
            m.LibraryDir = string.IsNullOrEmpty(o.LibraryDir) ? "" : Util.NormalizeDir(o.LibraryDir);
            m.LibraryPathsInPrefs = Locator.LibraryPathsFromPrefs(env);
            m.MediaMasterInstalls = env.IsSandbox ? new List<string>() : Locator.MediaMasterInstalls();
            m.MediaIncluded = o.IncludeMedia;
            m.MediaMasterUsed = env.IsSandbox ? null : Locator.LastUsedVersion(env.Roaming);

            string outFull = Path.GetFullPath(o.OutputFile);
            if (!outFull.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) outFull = Path.ChangeExtension(outFull, ".zip");
            L("ArKaos backup to " + outFull);
            L("Machine " + env.MachineName + ", user " + env.UserName);
            if (o.IncludeMedia) L("FULL backup: media files included.");
            if (o.IncludeProgram) L("The program " + ProgramEntryName + " is included in the zip.");
            foreach (var p in m.LibraryPathsInPrefs) L("Library named in the MediaMaster preferences: " + p);
            foreach (var p in m.MediaMasterInstalls) L("Installed: " + p);
            if (m.MediaMasterUsed != null) L("Show last opened with MediaMaster " + m.MediaMasterUsed);

            // ---- roots to save
            var roots = new List<RootDef>();
            if (!string.IsNullOrEmpty(m.LibraryDir))
            {
                if (!Directory.Exists(m.LibraryDir)) throw new DirectoryNotFoundException("The library does not exist: " + m.LibraryDir);
                roots.Add(new RootDef { Rec = new RootRec { Id = "library", Path = m.LibraryDir, Description = "MediaMaster library", Included = true } });
            }
            var docs = new RootDef { Rec = new RootRec { Id = "documents", Path = env.ArKaosDocuments, Description = @"Documents\ArKaos", Included = o.IncludeDocuments && Directory.Exists(env.ArKaosDocuments) } };
            if (!string.IsNullOrEmpty(m.LibraryDir) && Util.IsUnder(m.LibraryDir, env.ArKaosDocuments)) docs.Excluded.Add(m.LibraryDir);
            roots.Add(docs);
            roots.Add(new RootDef { Rec = new RootRec { Id = "roaming", Path = env.Roaming, Description = @"AppData\Roaming\ArKaos*", Included = o.IncludeRoaming && Directory.Exists(env.Roaming) }, TopPrefix = "ArKaos" });
            roots.Add(new RootDef { Rec = new RootRec { Id = "local", Path = env.Local, Description = @"AppData\Local\ArKaos*", Included = o.IncludeLocal && Directory.Exists(env.Local) }, TopPrefix = "ArKaos" });
            // the library must not be saved twice if it lies inside another root
            foreach (var r in roots)
                if (r.Rec.Id != "library" && !string.IsNullOrEmpty(m.LibraryDir) && Util.IsUnder(m.LibraryDir, r.Rec.Path) && !r.Excluded.Contains(m.LibraryDir))
                    r.Excluded.Add(m.LibraryDir);

            // data of older MediaMaster versions (e.g. MediaMaster 4 library and settings): left out unless asked
            if (!o.IncludeOlderVersions)
            {
                string current = m.MediaMasterUsed ?? m.MediaMasterInstalls.Select(RestoreEngine.VersionOf).OrderByDescending(Locator.VersionKey).FirstOrDefault();
                var inUse = new List<string>(m.LibraryPathsInPrefs);
                if (!string.IsNullOrEmpty(m.LibraryDir)) inUse.Add(m.LibraryDir);
                foreach (var old in Locator.OlderVersionFolders(env, current, inUse))
                {
                    bool used = false;
                    foreach (var r in roots.Where(r => r.Rec.Id != "library" && r.Rec.Included && Util.IsUnder(old.Path, r.Rec.Path)))
                    {
                        r.Excluded.Add(old.Path);
                        used = true;
                    }
                    if (!used) continue;
                    long n = 0, bytes = 0;
                    try { foreach (var f in new DirectoryInfo(old.Path).EnumerateFiles("*", SearchOption.AllDirectories)) { n++; bytes += f.Length; } }
                    catch { }
                    m.LeftOut.Add(old.Path);
                    L(string.Format("Left out, MediaMaster {0} {1} (older than the version in use, not used by the show): {2} - {3} files, {4}",
                        old.Version, old.Kind, old.Path, n, Util.FormatSize(bytes)));
                }
            }

            // ---- file list
            var data = new List<DataFile>();
            var dataPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var mediaPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in roots)
            {
                m.Roots.Add(r.Rec);
                if (!r.Rec.Included) continue;
                progress(new ProgressInfo("Listing files: " + r.Rec.Description, 0, 0));
                Walk(r, r.Rec.Path, true, outFull, data, dataPaths, m, mediaPaths, L);
                r.Rec.Files = data.Count(d => d.Rec.Root == r.Rec.Id);
                r.Rec.Bytes = data.Where(d => d.Rec.Root == r.Rec.Id).Sum(d => d.Rec.Size);
                L(string.Format("{0}: {1} files ({2}), {3} media files left out",
                    r.Rec.Description, r.Rec.Files, Util.FormatSize(r.Rec.Bytes), m.Media.Count(x => x.Root == r.Rec.Id)));
            }

            // ---- registry
            XElement reg = null;
            if (o.IncludeRegistry)
            {
                int k, v;
                reg = RegistryIO.Export(env, out k, out v);
                m.HasRegistry = true;
                m.RegistryKeys = k;
                m.RegistryValues = v;
                L("Registry HKCU\\" + env.RegistryKey + ": " + k + " keys, " + v + " values");
            }

            // ---- external files referenced by absolute path
            var external = new List<ExternalRec>();
            if (o.IncludeExternal)
            {
                progress(new ProgressInfo("Looking for referenced external files", 0, 0));
                FindExternal(env, data, dataPaths, mediaPaths, reg, m, external, L);
            }
            m.External = external;

            // ---- write the ZIP
            long total = data.Sum(d => d.Rec.Size) + external.Sum(e => e.Size);
            long done = 0;
            string tmp = outFull + ".partial";
            Directory.CreateDirectory(Path.GetDirectoryName(outFull));
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
            {
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, true, Encoding.UTF8))
                {
                    if (o.IncludeProgram)
                    {
                        string self = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        var pe = zip.CreateEntry(ProgramEntryName, CompressionLevel.Optimal);
                        pe.LastWriteTime = Util.ClampZipTime(File.GetLastWriteTime(self));
                        using (var src = Util.OpenShared(self))
                        using (var es = pe.Open()) src.CopyTo(es);
                        using (var guide = GuideStream())
                        {
                            if (guide == null) L("WARNING: the user guide is not embedded in this build: not added to the zip.");
                            else
                            {
                                var ge = zip.CreateEntry(GuideEntryName, CompressionLevel.Optimal);
                                ge.LastWriteTime = pe.LastWriteTime;
                                using (var es = ge.Open()) guide.CopyTo(es);
                                L("The user guide \"" + GuideEntryName + "\" is included in the zip.");
                            }
                        }
                    }
                    foreach (var d in data)
                    {
                        FileStream src;
                        try { src = Util.OpenShared(d.Full); }
                        catch (Exception ex)
                        {
                            m.Errors.Add(d.Full + ": " + ex.Message);
                            L("ERROR, file not saved: " + d.Full + " (" + ex.Message + ")");
                            continue;
                        }
                        using (src)
                        {
                            string ext = Path.GetExtension(d.Full);
                            var entry = zip.CreateEntry(d.Rec.Entry,
                                Util.IsMedia(ext) ? CompressionLevel.NoCompression :
                                Util.PrecompressedExtensions.Contains(ext) ? CompressionLevel.Fastest : CompressionLevel.Optimal);
                            entry.LastWriteTime = Util.ClampZipTime(new DateTime(d.Rec.MtimeUtc, DateTimeKind.Utc).ToLocalTime());
                            try
                            {
                                long count = 0;
                                using (var es = entry.Open())
                                    d.Rec.Sha256 = Util.CopyWithHash(src, es, n => { count += n; done += n; progress(new ProgressInfo("Copying files", done, total)); });
                                d.Rec.Size = count;
                                m.Files.Add(d.Rec);
                            }
                            catch (Exception ex)
                            {
                                m.Errors.Add(d.Full + ": " + ex.Message);
                                L("ERROR while reading " + d.Full + " (" + ex.Message + ")");
                            }
                        }
                    }

                    foreach (var e in external)
                    {
                        try
                        {
                            using (var src = Util.OpenShared(e.Original))
                            {
                                var entry = zip.CreateEntry(e.Entry, CompressionLevel.Optimal);
                                entry.LastWriteTime = Util.ClampZipTime(new DateTime(e.MtimeUtc, DateTimeKind.Utc).ToLocalTime());
                                using (var es = entry.Open())
                                    e.Sha256 = Util.CopyWithHash(src, es, n => { done += n; progress(new ProgressInfo("Copying external files", done, total)); });
                            }
                        }
                        catch (Exception ex)
                        {
                            e.Sha256 = "";
                            m.Errors.Add(e.Original + ": " + ex.Message);
                            L("ERROR, external file not saved: " + e.Original + " (" + ex.Message + ")");
                        }
                    }
                    m.External = external.Where(e => !string.IsNullOrEmpty(e.Sha256)).ToList();

                    if (reg != null) WriteText(zip, "registry.xml", new XDocument(reg).ToString());

                    foreach (var r in roots)
                    {
                        r.Rec.Files = m.Files.Count(f => f.Root == r.Rec.Id);
                        r.Rec.Bytes = m.Files.Where(f => f.Root == r.Rec.Id).Sum(f => f.Size);
                    }

                    var thumbs = m.Files.Where(f => Util.IsCacheMedia(f.Rel)).ToList();
                    L(string.Format("Saved {0} files ({1}) and {2} external files, including {3} cached thumbnails ({4}). Media files left out: {5} ({6}).",
                        m.Files.Count, Util.FormatSize(m.Files.Sum(f => f.Size)), m.External.Count,
                        thumbs.Count, Util.FormatSize(thumbs.Sum(f => f.Size)),
                        m.Media.Count, Util.FormatSize(m.Media.Sum(x => x.Size))));
                    if (m.Errors.Count > 0) L("WARNING: " + m.Errors.Count + " files NOT saved.");

                    WriteText(zip, "README.txt", Readme(m, o.IncludeProgram));
                    WriteText(zip, "backup_log.txt", string.Join("\r\n", logLines));
                    WriteText(zip, "manifest.xml", m.ToXml().ToString());
                }
            }

            if (File.Exists(outFull)) File.Delete(outFull);
            File.Move(tmp, outFull);
            var result = new BackupResult { Manifest = m, OutputFile = outFull, ZipBytes = new FileInfo(outFull).Length };
            L("Backup file: " + outFull + " (" + Util.FormatSize(result.ZipBytes) + ")");

            if (o.Verify)
            {
                result.VerifyErrors = Verify(outFull, L, progress);
                result.Verified = result.VerifyErrors == 0;
                L(result.Verified ? "Verification completed: every file in the backup is intact." : "VERIFICATION FAILED: " + result.VerifyErrors + " files do not match.");
            }
            return result;
        }

        static void Walk(RootDef r, string dir, bool top, string outFull, List<DataFile> data, HashSet<string> dataPaths,
                         Manifest m, HashSet<string> mediaPaths, Action<string> L)
        {
            foreach (var ex in r.Excluded) if (Util.IsUnder(dir, ex)) return;

            string[] files = new string[0], dirs = new string[0];
            try
            {
                if (!(top && r.TopPrefix != null)) files = Directory.GetFiles(dir);
                dirs = Directory.GetDirectories(dir);
            }
            catch (Exception ex)
            {
                m.Errors.Add(dir + ": " + ex.Message);
                L("ERROR, folder not readable: " + dir + " (" + ex.Message + ")");
                return;
            }

            foreach (var f in files)
            {
                FileInfo fi;
                try { fi = new FileInfo(f); }
                catch (Exception ex) { m.Errors.Add(f + ": " + ex.Message); continue; }
                if (string.Equals(fi.FullName, outFull, StringComparison.OrdinalIgnoreCase) || IsOwnBackupFile(fi.Name)) continue;
                string rel = Util.Relative(r.Rec.Path, fi.FullName);
                // cached thumbnails are always saved: MediaMaster does NOT regenerate them
                // (tested 13/12/2026: without them every channel preview stays empty)
                if (!m.MediaIncluded && !Util.IsCacheMedia(rel) && Util.IsMedia(fi.Name))
                {
                    m.Media.Add(new MediaRec { Root = r.Rec.Id, Rel = rel, Size = fi.Length, MtimeUtc = fi.LastWriteTimeUtc.Ticks });
                    mediaPaths.Add(fi.FullName);
                    continue;
                }
                data.Add(new DataFile
                {
                    Full = fi.FullName,
                    Rec = new FileRec { Root = r.Rec.Id, Rel = rel, Size = fi.Length, MtimeUtc = fi.LastWriteTimeUtc.Ticks }
                });
                dataPaths.Add(fi.FullName);
            }

            foreach (var d in dirs)
            {
                if (top && r.TopPrefix != null && !Path.GetFileName(d).StartsWith(r.TopPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var di = new DirectoryInfo(d);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0 && !IsCloudFolder(di))
                    {
                        m.Errors.Add(d + ": link (junction/symlink) not followed");
                        L("WARNING: link not followed: " + d);
                        continue;
                    }
                }
                catch { }
                Walk(r, d, false, outFull, data, dataPaths, m, mediaPaths, L);
            }
        }

        /// <summary>OneDrive folders may carry the ReparsePoint attribute: they must be followed.</summary>
        static bool IsCloudFolder(DirectoryInfo di)
        {
            // Real junctions/symlinks have a target; cloud folders do not. Without dedicated APIs
            // in .NET Framework, folders with the typical cloud attributes are treated as "cloud".
            const FileAttributes recallOnOpen = (FileAttributes)0x00040000;
            const FileAttributes pinned = (FileAttributes)0x00080000;
            const FileAttributes unpinned = (FileAttributes)0x00100000;
            const FileAttributes recallOnData = (FileAttributes)0x00400000;
            var a = di.Attributes;
            return (a & (recallOnOpen | pinned | unpinned | recallOnData)) != 0;
        }

        static void FindExternal(EnvInfo env, List<DataFile> data, HashSet<string> dataPaths, HashSet<string> mediaPaths,
                                 XElement reg, Manifest m, List<ExternalRec> external, Action<string> L)
        {
            var refs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // path -> who references it
            foreach (var d in data)
            {
                string ext = Path.GetExtension(d.Full);
                bool text = Util.TextExtensions.Contains(ext), prefs = Util.PrefsExtensions.Contains(ext);
                if ((!text && !prefs) || d.Rec.Size > 20 * 1024 * 1024) continue;
                byte[] bytes;
                try { using (var fs = Util.OpenShared(d.Full)) bytes = Util.ReadAll(fs); }
                catch { continue; }
                IEnumerable<string> found;
                if (prefs) found = PrefsFile.FindStrings(bytes).Select(s => s.Value).Where(PrefsFile.LooksLikePath);
                else found = TextPathRegex.Matches(DecodeLoose(bytes)).Cast<Match>().Select(x => x.Value);
                foreach (var f in found)
                    if (!refs.ContainsKey(Clean(f))) refs[Clean(f)] = d.Rec.Entry;
            }
            if (reg != null)
                foreach (var s in RegistryIO.Strings(reg))
                    if (PrefsFile.LooksLikePath(s) && !refs.ContainsKey(Clean(s))) refs[Clean(s)] = "registry.xml";

            var skipDirs = new[]
            {
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            }.Where(x => !string.IsNullOrEmpty(x)).ToArray();

            int id = 0;
            foreach (var kv in refs)
            {
                string p = kv.Key;
                if (p.Length < 4) continue;
                string full;
                try { full = Path.GetFullPath(p); } catch { continue; }
                if (dataPaths.Contains(full) || mediaPaths.Contains(full)) continue;
                if (skipDirs.Any(s => Util.IsUnder(full, s))) continue;
                bool isFile, isDir;
                try { isFile = File.Exists(full); isDir = Directory.Exists(full); } catch { continue; }
                if (isDir) continue;
                if (!isFile)
                {
                    if (Path.HasExtension(full) && !m.MissingReferences.Contains(full, StringComparer.OrdinalIgnoreCase))
                    {
                        m.MissingReferences.Add(full);
                        L("Reference to a file that already does not exist: " + full + " (in " + kv.Value + ")");
                    }
                    continue;
                }
                if (Util.IsMedia(full) && !m.MediaIncluded)
                {
                    m.MissingReferences.Add(full);
                    L("WARNING: media file outside the library, not included: " + full + " (in " + kv.Value + ")");
                    continue;
                }
                var fi = new FileInfo(full);
                id++;
                external.Add(new ExternalRec
                {
                    Id = id,
                    Original = full,
                    Entry = "external/" + id.ToString("0000") + "/" + fi.Name,
                    Size = fi.Length,
                    MtimeUtc = fi.LastWriteTimeUtc.Ticks,
                    ReferencedBy = kv.Value
                });
                L("External file included: " + full + " (referenced in " + kv.Value + ")");
            }
        }

        static string Clean(string p)
        {
            p = p.Trim().TrimEnd('.', ',', ';', ')', ']', '}');
            p = p.Replace("\\\\", "\\");
            return p.Replace('/', '\\');
        }

        static string DecodeLoose(byte[] b)
        {
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            return Encoding.UTF8.GetString(b);
        }

        static void WriteText(ZipArchive zip, string name, string text)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = e.Open())
            {
                byte[] b = new UTF8Encoding(true).GetBytes(text);
                byte[] pre = new UTF8Encoding(true).GetPreamble();
                s.Write(pre, 0, pre.Length);
                s.Write(b, 0, b.Length);
            }
        }

        /// <summary>Re-reads the backup and compares the SHA-256 of every file with the manifest.</summary>
        public static int Verify(string backupFile, Action<string> L, Action<ProgressInfo> progress)
        {
            int errors = 0;
            using (var zip = ZipFile.OpenRead(backupFile))
            {
                Manifest m = ReadManifest(zip);
                long total = m.Files.Sum(f => f.Size) + m.External.Sum(e => e.Size), done = 0;
                foreach (var f in m.Files)
                {
                    var e = zip.GetEntry(f.Entry);
                    if (e == null) { errors++; L("Verification: missing " + f.Entry); continue; }
                    string h;
                    using (var s = e.Open()) h = Util.CopyWithHash(s, null, n => { done += n; progress(new ProgressInfo("Verifying the backup", done, total)); });
                    if (h != f.Sha256) { errors++; L("Verification: different content for " + f.Entry); }
                }
                foreach (var x in m.External)
                {
                    var e = zip.GetEntry(x.Entry);
                    if (e == null) { errors++; L("Verification: missing " + x.Entry); continue; }
                    string h;
                    using (var s = e.Open()) h = Util.CopyWithHash(s, null, n => { done += n; progress(new ProgressInfo("Verifying the backup", done, total)); });
                    if (h != x.Sha256) { errors++; L("Verification: different content for " + x.Entry); }
                }
            }
            return errors;
        }

        public static Manifest ReadManifest(ZipArchive zip)
        {
            var e = zip.GetEntry("manifest.xml");
            if (e == null) throw new InvalidDataException("The file is not an ArKaosBackup backup (manifest.xml is missing).");
            using (var s = e.Open()) return Manifest.FromXml(XDocument.Load(s));
        }

        public static XElement ReadRegistry(ZipArchive zip)
        {
            var e = zip.GetEntry("registry.xml");
            if (e == null) return null;
            using (var s = e.Open()) return XDocument.Load(s).Root;
        }

        /// <summary>
        /// Backups in the given folder (e.g. next to the program extracted from a big .zip backup), newest first.
        /// </summary>
        public static List<string> BackupsInFolder(string dir)
        {
            var list = new List<string>();
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*.zip").OrderByDescending(File.GetLastWriteTimeUtc).Take(20))
                    if (!Path.GetFileName(f).StartsWith("PreRestore_", StringComparison.OrdinalIgnoreCase) && ContainsBackup(f)) list.Add(f);
            }
            catch { }
            return list;
        }

        /// <summary>True if the file is a ZIP that contains a backup.</summary>
        public static bool ContainsBackup(string file)
        {
            try
            {
                using (var zip = ZipFile.OpenRead(file)) return zip.GetEntry("manifest.xml") != null;
            }
            catch { return false; }
        }

        static string Readme(Manifest m, bool programInZip)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ArKaos MediaMaster / VideoMapper backup created with " + m.Tool);
            sb.AppendLine("Created " + m.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " on " + m.Machine + " (user " + m.User + ")");
            if (m.MediaMasterInstalls.Count > 0) sb.AppendLine("MediaMaster: " + string.Join("; ", m.MediaMasterInstalls));
            sb.AppendLine();
            sb.AppendLine("Content:");
            sb.AppendLine("  library/     " + m.LibraryDir);
            sb.AppendLine("  documents/   " + m.ArKaosDocuments + " (without the library, if it lies inside)");
            sb.AppendLine("  roaming/     " + m.Roaming + @"\ArKaos*");
            sb.AppendLine("  local/       " + m.Local + @"\ArKaos*");
            sb.AppendLine("  external/    external files referenced by absolute path (see manifest.xml)");
            sb.AppendLine("  registry.xml HKEY_CURRENT_USER\\Software\\ArKaos");
            sb.AppendLine("  manifest.xml file list with SHA-256" + (m.MediaIncluded ? "" : " and list of the media files NOT included"));
            sb.AppendLine();
            if (m.MediaIncluded)
                sb.AppendLine("FULL backup: media files (video, audio, images...) are included.");
            else
            {
                sb.AppendLine("Media files (video, audio, images, Flash, graphics sources) are NOT included:");
                sb.AppendLine("after the restore they must be copied back into the library (the program lists the");
                sb.AppendLine("missing ones and can copy them from another folder). Cached thumbnails are included.");
            }
            sb.AppendLine();
            if (programInZip)
            {
                sb.AppendLine("This zip also contains " + ProgramEntryName + ". Extract the WHOLE zip into a folder and run it from there:");
                sb.AppendLine("  - Launch tab: starts the matching MediaMaster version directly on the extracted library folder,");
                sb.AppendLine("    without copying the show anywhere else;");
                sb.AppendLine("  - Restore tab: installs the show on this PC (choose this zip as the backup file).");
                sb.AppendLine();
                sb.AppendLine("\"" + GuideEntryName + "\" (open it with any browser) explains how to use the program and how to");
                sb.AppendLine("move a show by hand without it.");
            }
            else
                sb.AppendLine("To restore, use ArKaosBackup.exe: it adapts paths to the new machine.");
            return sb.ToString();
        }
    }
}
