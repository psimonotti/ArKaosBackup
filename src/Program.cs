using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ArKaosBackup
{
    /// <summary>
    /// Startup. Without a command it opens the window. With a command it works from the command line
    /// (useful for automation and tests):
    ///
    ///   ArKaosBackup.exe /backup  &lt;file.zip&gt; [/library &lt;dir&gt;] [/media] [/program] [/oldversions] [/noverify] [/force]
    ///   ArKaosBackup.exe /restore [&lt;file&gt;] [/library &lt;dir&gt;] [/safetydir &lt;dir&gt;] [/licence] [/nomirror] [/force]
    ///                    [/outputs auto|ID=n,ID=none,ID=keep,...]   (VideoMapper outputs; without it: unchanged)
    ///   ArKaosBackup.exe /copymedia [&lt;file&gt;] /library &lt;dir&gt; /from &lt;dir&gt;
    ///   ArKaosBackup.exe /inspect [&lt;file&gt;]
    ///   ArKaosBackup.exe /videomapper [&lt;file&gt;]   (outputs in the backup and video outputs of this PC)
    ///   ArKaosBackup.exe /launch [&lt;folder&gt;] [/mediamaster &lt;version|exe&gt;] [/outputs ...] [/wait]
    ///                    (runs MediaMaster on an extracted backup folder; /wait: switch back when it closes)
    ///   ArKaosBackup.exe /switchback [&lt;folder&gt;]   (MediaMaster opens again the library it used before /launch)
    ///
    /// &lt;file&gt; may be omitted when exactly one backup .zip lies in the program's folder;
    /// &lt;folder&gt; when the program is in an extracted backup folder.
    /// Common options: /log &lt;file&gt; (writes the log), /sandbox &lt;dir&gt; [/user &lt;name&gt;]
    /// (fakes a user in &lt;dir&gt; and uses HKCU\Software\ArKaosBackupSandbox: to test a restore without
    /// touching real data). Exit code: 0 ok, 1 error, 2 completed with warnings.
    /// Window options: a backup file or an extracted backup folder as the only argument (e.g. dropped on the exe),
    /// /restoretab, /launchtab, /sandbox &lt;dir&gt; [/user &lt;name&gt;]. Started from an extracted backup folder, the window
    /// opens the Launch show tab on that folder.
    /// </summary>
    static class Program
    {
        [DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);

        static readonly string[] Commands = { "/backup", "/restore", "/copymedia", "/inspect", "/videomapper", "/launch", "/switchback" };

        [STAThread]
        static int Main(string[] args)
        {
            if (!args.Any(IsCommand))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var form = new MainForm(MakeEnv(args));
                string fileArg = args.FirstOrDefault(a => a.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && File.Exists(a));
                string folderArg = args.FirstOrDefault(a => !a.StartsWith("/") && Launcher.IsShowFolder(a));
                string showHere = Launcher.IsShowFolder(ProgramDir()) ? ProgramDir() : null;
                if (fileArg != null) form.Shown += (s, e) => form.OpenBackup(fileArg);
                else if (folderArg != null) form.Shown += (s, e) => form.OpenShowFolder(folderArg);
                else if (showHere != null) form.Shown += (s, e) => form.OpenShowFolder(showHere);
                else if (Flag(args, "/launchtab")) form.Shown += (s, e) => form.SelectTab(2);
                else
                {
                    string next = SingleBackupNextToProgram();
                    if (next != null) form.Shown += (s, e) => form.OpenBackup(next);
                    else if (Flag(args, "/restoretab")) form.Shown += (s, e) => form.SelectTab(1);
                }
                Application.Run(form);
                return 0;
            }
            AttachConsole(-1);
            string logFile = Arg(args, "/log");
            var lines = new List<string>();
            Action<string> log = s =>
            {
                string l = DateTime.Now.ToString("HH:mm:ss") + "  " + s;
                lines.Add(l);
                try { Console.WriteLine(l); } catch { }
            };
            Action<ProgressInfo> progress = p => { };
            int code = 0;
            try
            {
                code = RunCommand(args, log, progress);
            }
            catch (Exception ex)
            {
                log("ERROR: " + ex.Message);
                code = 1;
            }
            if (logFile != null) File.WriteAllLines(logFile, lines);
            return code;
        }

        static string ProgramDir()
        {
            return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        }

        /// <summary>The only backup .zip in the program's folder, or null if there are none or more than one.</summary>
        static string SingleBackupNextToProgram()
        {
            try
            {
                var found = BackupEngine.BackupsInFolder(ProgramDir());
                return found.Count == 1 ? found[0] : null;
            }
            catch { return null; }
        }

        static bool IsCommand(string a)
        {
            return Commands.Contains(a, StringComparer.OrdinalIgnoreCase);
        }

        static EnvInfo MakeEnv(string[] args)
        {
            string sb = Arg(args, "/sandbox");
            return sb == null ? EnvInfo.Current() : EnvInfo.Sandbox(sb, Arg(args, "/user") ?? "user");
        }

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        /// <summary>Backup file given after a command, or the only backup next to the program. null if the command is absent.</summary>
        static string BackupArg(string[] args, string command)
        {
            int i = Array.FindIndex(args, a => string.Equals(a, command, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return null;
            if (i + 1 < args.Length && !args[i + 1].StartsWith("/")) return args[i + 1];
            string next = SingleBackupNextToProgram();
            if (next == null) throw new ArgumentException("Missing backup file after " + command + ".");
            return next;
        }

        static bool Flag(string[] args, string name)
        {
            return args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        }

        static int RunCommand(string[] args, Action<string> log, Action<ProgressInfo> progress)
        {
            var env = MakeEnv(args);
            bool force = Flag(args, "/force") || env.IsSandbox;

            string file = Arg(args, "/backup");
            if (file != null)
            {
                string lib = Arg(args, "/library") ?? Locator.LibraryCandidates(env).FirstOrDefault();
                if (lib == null) throw new ArgumentException("No library found: give it with /library <folder>.");
                var running = Util.RunningArKaosProcesses();
                if (running.Count > 0 && !force) throw new InvalidOperationException("ArKaos programs open: " + string.Join(", ", running) + " (use /force to proceed anyway).");
                var r = BackupEngine.Run(env, new BackupOptions
                {
                    LibraryDir = lib, OutputFile = file, Verify = !Flag(args, "/noverify"),
                    IncludeMedia = Flag(args, "/media"),
                    IncludeProgram = Flag(args, "/program"),
                    IncludeOlderVersions = Flag(args, "/oldversions")
                }, log, progress);
                return r.Manifest.Errors.Count > 0 || (r.VerifyErrors > 0) ? 2 : 0;
            }

            file = BackupArg(args, "/restore");
            if (file != null)
            {
                var m = RestoreEngine.Inspect(file);
                string lib = Arg(args, "/library") ?? RestoreEngine.SuggestTargetLibrary(env, m);
                var o = new RestoreOptions
                {
                    BackupFile = file,
                    TargetLibrary = lib,
                    RestoreLicence = Flag(args, "/licence"),
                    MirrorLibrary = !Flag(args, "/nomirror"),
                    SafetyDir = Arg(args, "/safetydir") ?? Path.Combine(env.Documents, RestoreEngine.SafetyFolderName),
                    SkipProcessCheck = force,
                    AllowNonLibraryTarget = Flag(args, "/force")
                };
                string vw = env.IsSandbox ? null : RestoreEngine.VersionWarning(m);
                if (vw != null) log("WARNING: " + vw);
                string spec = Arg(args, "/outputs");
                if (spec != null) o.VideoAssignments = OutputAssignments(file, m, spec, log);
                var r = RestoreEngine.Run(env, o, log, progress);
                return r.Errors > 0 ? 1 : (r.Warnings.Count > 0 ? 2 : 0);
            }

            file = BackupArg(args, "/copymedia");
            if (file != null)
            {
                var m = RestoreEngine.Inspect(file);
                string lib = Arg(args, "/library") ?? RestoreEngine.SuggestTargetLibrary(env, m);
                string from = Arg(args, "/from");
                if (from == null) throw new ArgumentException("Give the source folder with /from <folder>.");
                var missing = RestoreEngine.MissingMedia(env, m, lib);
                log("Media files missing in " + lib + ": " + missing.Count);
                var still = RestoreEngine.CopyMissingMedia(env, m, lib, missing, from, log, progress);
                return still.Count > 0 ? 2 : 0;
            }

            file = BackupArg(args, "/videomapper");
            if (file != null)
            {
                var m = RestoreEngine.Inspect(file);
                log("Video outputs of this PC:");
                foreach (var d in VideoOutputs.Enumerate()) log("  " + d.Label());
                foreach (var g in RestoreEngine.MappedOutputs(file, m, new[] { "library", "documents" }, log).GroupBy(x => x.File))
                {
                    log("Outputs listed in " + g.Key + ":");
                    foreach (var x in g) log("  " + x.Label() + "  surfaces: " + x.SurfacesText());
                }
                string vw = RestoreEngine.VersionWarning(m);
                if (vw != null) log("WARNING: " + vw);
                return 0;
            }

            file = BackupArg(args, "/inspect");
            if (file != null)
            {
                var m = RestoreEngine.Inspect(file);
                foreach (var l in m.Summary().Split('\n')) log(l.TrimEnd('\r'));
                string vw = RestoreEngine.VersionWarning(m);
                if (vw != null) log("WARNING: " + vw);
                return 0;
            }

            string folder = FolderArg(args, "/launch");
            if (folder != null)
            {
                var info = Launcher.Inspect(env, folder);
                foreach (var l in Launcher.Summary(info).Split('\n')) log(l.TrimEnd('\r'));
                string want = Arg(args, "/mediamaster");
                MediaMasterExe exe;
                if (want == null) exe = info.Match;
                else if (File.Exists(want))
                    exe = info.Installed.FirstOrDefault(x => string.Equals(x.Exe, Path.GetFullPath(want), StringComparison.OrdinalIgnoreCase))
                          ?? new MediaMasterExe { Exe = Path.GetFullPath(want), Version = Locator.ShortVersion(System.Diagnostics.FileVersionInfo.GetVersionInfo(want).ProductVersion) };
                else exe = info.Installed.FirstOrDefault(x => x.Version == want);
                if (exe == null)
                    throw new InvalidOperationException(want == null
                        ? "MediaMaster " + (info.RequiredVersion ?? "?") + " is not installed. Installed: " + string.Join(", ", info.Installed.Select(x => x.Version)) + " (choose one with /mediamaster <version>)."
                        : "MediaMaster " + want + " not found.");
                var o = new LaunchOptions { MediaMaster = exe };
                string spec = Arg(args, "/outputs");
                if (spec != null)
                {
                    var outs = Launcher.MappedOutputs(info);
                    var here = VideoOutputs.Enumerate();
                    if (spec.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    {
                        var prop = VideoOutputs.Propose(outs, here, VideoOutputs.Keep);
                        o.VideoAssignments = outs.ToDictionary(x => x.OutputId, x => prop[x.File + "|" + x.OutputId]);
                    }
                    else
                    {
                        o.VideoAssignments = VideoOutputs.ParseSpec(spec, here);
                        foreach (var id in o.VideoAssignments.Keys.Where(id => !outs.Any(x => x.OutputId == id)))
                            throw new ArgumentException("Output with ID " + id + " is not in the show.");
                    }
                }
                var p = Launcher.Launch(env, info, o, log);
                if (!Flag(args, "/wait")) return 0;
                log("Waiting for MediaMaster to close...");
                p.WaitForExit();
                System.Threading.Thread.Sleep(2000);
                Launcher.SwitchBack(env, info, log);
                return 0;
            }

            folder = FolderArg(args, "/switchback");
            if (folder != null)
            {
                var info = Launcher.Inspect(env, folder);
                Launcher.SwitchBack(env, info, log);
                return 0;
            }

            throw new ArgumentException("Unknown command. Use /backup, /restore, /copymedia, /inspect, /videomapper, /launch or /switchback.");
        }

        /// <summary>Extracted backup folder given after a command, or the program's folder if it is one. null if the command is absent.</summary>
        static string FolderArg(string[] args, string command)
        {
            int i = Array.FindIndex(args, a => string.Equals(a, command, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return null;
            if (i + 1 < args.Length && !args[i + 1].StartsWith("/")) return args[i + 1];
            if (Launcher.IsShowFolder(ProgramDir())) return ProgramDir();
            throw new ArgumentException("Missing show folder after " + command + " (the folder where the backup zip was extracted).");
        }

        /// <summary>/outputs: "auto" (same output if present, else same monitor name, else unchanged) or "ID=value,...".</summary>
        static Dictionary<string, Dictionary<string, string>> OutputAssignments(string file, Manifest m, string spec, Action<string> log)
        {
            var here = VideoOutputs.Enumerate();
            var outs = RestoreEngine.MappedOutputs(file, m, new[] { "library", "documents" }, log);
            var result = new Dictionary<string, Dictionary<string, string>>();
            Action<MappedOutput, string> set = (x, v) =>
            {
                if (!result.ContainsKey(x.File)) result[x.File] = new Dictionary<string, string>();
                result[x.File][x.OutputId] = v;
            };
            if (spec.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                var prop = VideoOutputs.Propose(outs, here, VideoOutputs.Keep);
                foreach (var x in outs) set(x, prop[x.File + "|" + x.OutputId]);
                return result;
            }
            var parsed = VideoOutputs.ParseSpec(spec, here);
            foreach (var id in parsed.Keys.Where(id => !outs.Any(x => x.OutputId == id)))
                throw new ArgumentException("Output with ID " + id + " is not in the backup (use /videomapper to list them).");
            foreach (var x in outs)
            {
                string v;
                if (parsed.TryGetValue(x.OutputId, out v)) set(x, v);
            }
            return result;
        }
    }
}
