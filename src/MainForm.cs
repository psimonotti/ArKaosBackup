using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArKaosBackup
{
    /// <summary>Main window: Backup tab and Restore tab, log and progress at the bottom.</summary>
    public class MainForm : Form
    {
        readonly EnvInfo env;

        // backup
        ComboBox cbLibrary;
        Label lblLibInfo;
        CheckedListBox clbParts;
        TextBox txtOut;
        CheckBox chkVerify, chkMedia, chkProgram;
        Button btnBackup;

        // launch
        TextBox txtShow, txtShowInfo;
        ComboBox cbMediaMaster;
        Label lblLaunchVersion;
        CheckBox chkLaunchOutputs, chkSwitchBack;
        Button btnLaunch, btnShowMedia, btnSwitchBack;
        ShowFolderInfo show;
        System.Diagnostics.Process launched;

        // restore
        TextBox txtIn, txtInfo, txtTarget, txtSafety;
        CheckedListBox clbRestore;
        CheckBox chkLicence, chkMirror, chkOutputs;
        Button btnRestore, btnMedia;
        Manifest loaded;

        // shared
        TabControl tabs;
        ProgressBar progress;
        Label lblStatus;
        TextBox txtLog;
        readonly ConcurrentQueue<string> logQueue = new ConcurrentQueue<string>();
        ProgressInfo lastProgress;
        readonly Timer uiTimer = new Timer();
        bool busy;

        const int PartLibrary = 0, PartDocuments = 1, PartRoaming = 2, PartLocal = 3, PartRegistry = 4, PartExternal = 5, PartOlder = 6;
        const int RLibrary = 0, RDocuments = 1, RAppData = 2, RRegistry = 3, RExternal = 4;

        public MainForm(EnvInfo env)
        {
            this.env = env;
            Text = "ArKaos Backup " + Util.ToolVersion + "  -  MediaMaster / VideoMapper" + (env.IsSandbox ? "  [SANDBOX]" : "");
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(820, 640);
            Size = new Size(960, 900);

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 72));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
            Controls.Add(outer);

            tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildBackupTab());
            tabs.TabPages.Add(BuildRestoreTab());
            tabs.TabPages.Add(BuildLaunchTab());
            outer.Controls.Add(tabs, 0, 0);

            progress = new ProgressBar { Dock = DockStyle.Fill, Height = 18, Maximum = 1000 };
            outer.Controls.Add(progress, 0, 1);
            lblStatus = new Label { Dock = DockStyle.Fill, AutoSize = true, Text = "Ready.", Padding = new Padding(0, 4, 0, 4) };
            outer.Controls.Add(lblStatus, 0, 2);
            txtLog = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Font = new Font("Consolas", 9f), BackColor = SystemColors.Window
            };
            outer.Controls.Add(txtLog, 0, 3);

            uiTimer.Interval = 150;
            uiTimer.Tick += (s, e) => FlushUi();
            uiTimer.Start();

            Load += (s, e) =>
            {
                // after DPI scaling: the lists show every item
                FitList(clbParts);
                FitList(clbRestore);
                RefreshLibraries();
            };
            FormClosing += (s, e) =>
            {
                if (busy && MessageBox.Show(this, "An operation is in progress. Close anyway?", Text,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { e.Cancel = true; return; }
                if (launched != null && !launched.HasExited && chkSwitchBack.Checked && MessageBox.Show(this,
                        "MediaMaster is still running on the show. If you close this window, MediaMaster will keep opening the show " +
                        "also next time: run this program again and use \"Switch back now\" to return to the previous library.\n\nClose anyway?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
            };
        }

        // ------------------------------------------------------------------ layout

        static TableLayoutPanel Grid(int rows)
        {
            // Dock Top + AutoSize inside a tab with AutoScroll: on small screens a scroll bar appears
            var g = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = rows, Padding = new Padding(6) };
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return g;
        }

        static void FitList(CheckedListBox l)
        {
            l.Height = l.ItemHeight * l.Items.Count + l.Height - l.ClientSize.Height + 2;
        }

        /// <summary>Opens the Launch tab with an extracted backup folder.</summary>
        public void OpenShowFolder(string folder)
        {
            SelectTab(2);
            txtShow.Text = folder;
            LoadShow();
        }

        /// <summary>Opens the given tab directly (0 = Backup, 1 = Restore, 2 = Launch show).</summary>
        public void SelectTab(int index)
        {
            if (index >= 0 && index < tabs.TabPages.Count) tabs.SelectedIndex = index;
        }

        /// <summary>Opens the Restore tab with a backup file already loaded.</summary>
        public void OpenBackup(string file)
        {
            SelectTab(1);
            txtIn.Text = file;
            LoadBackupInfo();
        }

        static Label Lbl(string text)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 6, 0) };
        }

        static Button Btn(string text, EventHandler click)
        {
            var b = new Button { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
            b.Click += click;
            return b;
        }

        static CheckBox Chk(TableLayoutPanel g, int row, string text, bool value)
        {
            var c = new CheckBox { Text = text, AutoSize = true, Checked = value };
            g.Controls.Add(c, 1, row);
            g.SetColumnSpan(c, 2);
            return c;
        }

        TabPage BuildBackupTab()
        {
            var page = new TabPage("Backup") { AutoScroll = true };
            var g = Grid(8);
            page.Controls.Add(g);

            g.Controls.Add(Lbl("MediaMaster library:"), 0, 0);
            cbLibrary = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
            cbLibrary.TextChanged += (s, e) => UpdateLibInfo();
            g.Controls.Add(cbLibrary, 1, 0);
            g.Controls.Add(Btn("Browse...", (s, e) => BrowseFolder(cbLibrary, "Choose the MediaMaster library folder (the one containing SimpleModeShow)")), 2, 0);

            lblLibInfo = new Label { AutoSize = true, ForeColor = Color.DimGray, Padding = new Padding(0, 0, 0, 6) };
            g.Controls.Add(lblLibInfo, 1, 1);
            g.SetColumnSpan(lblLibInfo, 2);

            g.Controls.Add(Lbl("Include:"), 0, 2);
            clbParts = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, Height = 140, IntegralHeight = false };
            clbParts.Items.Add("Library (all data files)", true);
            clbParts.Items.Add(@"Documents\ArKaos (other libraries, VideoMapper .vmp projects, templates)", true);
            clbParts.Items.Add(@"AppData\Roaming\ArKaos* (preferences: library path, audio, Art-Net; settings)", true);
            clbParts.Items.Add(@"AppData\Local\ArKaos* (MediaHub cache)", true);
            clbParts.Items.Add(@"Registry HKCU\Software\ArKaos (VideoMapper and MediaMaster settings)", true);
            clbParts.Items.Add("External files referenced by absolute path (e.g. test images)", true);
            clbParts.Items.Add("Data of older MediaMaster versions, not used by the show (e.g. MediaMaster 4 library and settings)", false);
            clbParts.ItemCheck += (s, e) => { if (e.Index == PartLibrary) e.NewValue = CheckState.Checked; };
            g.Controls.Add(clbParts, 1, 2);
            g.SetColumnSpan(clbParts, 2);

            g.Controls.Add(Lbl("Backup file:"), 0, 3);
            txtOut = new TextBox { Dock = DockStyle.Fill, Text = Path.Combine(env.Desktop, DefaultBackupName()) };
            g.Controls.Add(txtOut, 1, 3);
            g.Controls.Add(Btn("Browse...", (s, e) => BrowseSave()), 2, 3);

            chkMedia = Chk(g, 4, "Include media files too (video, audio, images...): the whole show in one file", false);
            chkProgram = Chk(g, 5, "Put this program inside the zip: extract the zip on any PC and run it to launch the show from there", true);
            chkVerify = Chk(g, 6, "Verify the backup after creating it (re-reads every file)", true);

            btnBackup = new Button { Text = "Create backup", AutoSize = true, Padding = new Padding(16, 4, 16, 4), Font = new Font(Font, FontStyle.Bold) };
            btnBackup.Click += async (s, e) => await DoBackup();
            g.Controls.Add(btnBackup, 1, 7);
            return page;
        }

        TabPage BuildRestoreTab()
        {
            var page = new TabPage("Restore") { AutoScroll = true };
            var g = Grid(9);
            page.Controls.Add(g);

            g.Controls.Add(Lbl("Backup file:"), 0, 0);
            txtIn = new TextBox { Dock = DockStyle.Fill };
            g.Controls.Add(txtIn, 1, 0);
            g.Controls.Add(Btn("Browse...", (s, e) => BrowseOpen()), 2, 0);

            g.Controls.Add(Lbl("Content:"), 0, 1);
            txtInfo = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Height = 110, Font = new Font("Consolas", 8.5f) };
            g.Controls.Add(txtInfo, 1, 1);
            g.SetColumnSpan(txtInfo, 2);

            g.Controls.Add(Lbl("Restore the library to:"), 0, 2);
            txtTarget = new TextBox { Dock = DockStyle.Fill };
            g.Controls.Add(txtTarget, 1, 2);
            g.Controls.Add(Btn("Browse...", (s, e) => BrowseFolder(txtTarget, "Choose where to restore the library (empty or new folder, or the library to replace)")), 2, 2);

            g.Controls.Add(Lbl("Restore:"), 0, 3);
            clbRestore = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, Height = 92, IntegralHeight = false };
            clbRestore.Items.Add("Library", true);
            clbRestore.Items.Add(@"Documents\ArKaos", true);
            clbRestore.Items.Add("AppData (preferences and settings)", true);
            clbRestore.Items.Add("Registry", true);
            clbRestore.Items.Add("External files", true);
            g.Controls.Add(clbRestore, 1, 3);
            g.SetColumnSpan(clbRestore, 2);

            chkOutputs = Chk(g, 4, "Choose which video output of this PC each VideoMapper output goes to", true);
            chkLicence = Chk(g, 5, "Also restore the activation/licence data of the registry (same machine only)", false);
            chkMirror = Chk(g, 6, "Remove from the library the data files that are not in the backup (they go to the safety backup)", true);

            g.Controls.Add(Lbl("Safety backup in:"), 0, 7);
            txtSafety = new TextBox { Dock = DockStyle.Fill, Text = Path.Combine(env.Documents, RestoreEngine.SafetyFolderName) };
            g.Controls.Add(txtSafety, 1, 7);
            g.Controls.Add(Btn("Browse...", (s, e) => BrowseFolder(txtSafety, "Folder for the safety backup of the current state and for the log")), 2, 7);

            var flow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            btnRestore = new Button { Text = "Restore", AutoSize = true, Padding = new Padding(16, 4, 16, 4), Font = new Font(Font, FontStyle.Bold), Enabled = false };
            btnRestore.Click += async (s, e) => await DoRestore();
            btnMedia = new Button { Text = "Copy missing media...", AutoSize = true, Padding = new Padding(8, 4, 8, 4), Enabled = false };
            btnMedia.Click += async (s, e) => await DoCopyMedia();
            flow.Controls.Add(btnRestore);
            flow.Controls.Add(btnMedia);
            g.Controls.Add(flow, 1, 8);
            g.SetColumnSpan(flow, 2);
            return page;
        }

        TabPage BuildLaunchTab()
        {
            var page = new TabPage("Launch show") { AutoScroll = true };
            var g = Grid(8);
            page.Controls.Add(g);

            var intro = new Label
            {
                AutoSize = true, MaximumSize = new Size(820, 0), Padding = new Padding(0, 0, 0, 8),
                Text = "Runs the show straight from the folder where a backup zip was extracted: MediaMaster uses that folder as its " +
                       "library, nothing is copied. Only the MediaMaster preferences of this user are switched to it (a copy of them " +
                       "is kept in the folder), and they can be switched back."
            };
            g.Controls.Add(intro, 0, 0);
            g.SetColumnSpan(intro, 3);

            g.Controls.Add(Lbl("Show folder:"), 0, 1);
            txtShow = new TextBox { Dock = DockStyle.Fill };
            g.Controls.Add(txtShow, 1, 1);
            g.Controls.Add(Btn("Browse...", (s, e) => { BrowseFolder(txtShow, "Choose the folder where the backup zip was extracted (it contains manifest.xml and library)"); LoadShow(); }), 2, 1);

            g.Controls.Add(Lbl("Show:"), 0, 2);
            txtShowInfo = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Height = 130, Font = new Font("Consolas", 8.5f) };
            g.Controls.Add(txtShowInfo, 1, 2);
            g.SetColumnSpan(txtShowInfo, 2);

            g.Controls.Add(Lbl("MediaMaster:"), 0, 3);
            cbMediaMaster = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            cbMediaMaster.SelectedIndexChanged += (s, e) => UpdateLaunchVersion();
            g.Controls.Add(cbMediaMaster, 1, 3);
            g.SetColumnSpan(cbMediaMaster, 2);
            lblLaunchVersion = new Label { AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
            g.Controls.Add(lblLaunchVersion, 1, 4);
            g.SetColumnSpan(lblLaunchVersion, 2);

            chkLaunchOutputs = Chk(g, 5, "Choose which video output of this PC each VideoMapper output goes to", true);
            chkSwitchBack = Chk(g, 6, "When MediaMaster closes, switch it back to the library it used before", true);

            var flow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            btnLaunch = new Button { Text = "Launch MediaMaster", AutoSize = true, Padding = new Padding(16, 4, 16, 4), Font = new Font(Font, FontStyle.Bold), Enabled = false };
            btnLaunch.Click += (s, e) => DoLaunch();
            btnShowMedia = new Button { Text = "Copy missing media...", AutoSize = true, Padding = new Padding(8, 4, 8, 4), Enabled = false };
            btnShowMedia.Click += async (s, e) => await DoShowMedia();
            btnSwitchBack = new Button { Text = "Switch back now", AutoSize = true, Padding = new Padding(8, 4, 8, 4), Enabled = false };
            btnSwitchBack.Click += (s, e) => DoSwitchBack();
            flow.Controls.Add(btnLaunch);
            flow.Controls.Add(btnShowMedia);
            flow.Controls.Add(btnSwitchBack);
            g.Controls.Add(flow, 1, 7);
            g.SetColumnSpan(flow, 2);
            return page;
        }

        string DefaultBackupName()
        {
            return "ArKaosBackup_" + Util.SafeFileName(env.MachineName) + "_" + Util.Stamp() + ".zip";
        }

        // ------------------------------------------------------------------ dialogs

        void BrowseFolder(Control target, string description)
        {
            using (var d = new FolderBrowserDialog { Description = description, ShowNewFolderButton = true })
            {
                if (Directory.Exists(target.Text)) d.SelectedPath = target.Text;
                if (d.ShowDialog(this) == DialogResult.OK) target.Text = d.SelectedPath;
            }
        }

        void BrowseSave()
        {
            using (var d = new SaveFileDialog
            {
                Filter = "ArKaos backup (*.zip)|*.zip",
                FileName = Path.GetFileName(txtOut.Text), OverwritePrompt = true
            })
            {
                try { d.InitialDirectory = Path.GetDirectoryName(txtOut.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) txtOut.Text = d.FileName;
            }
        }

        void BrowseOpen()
        {
            using (var d = new OpenFileDialog { Filter = "ArKaos backup (*.zip)|*.zip|All files|*.*" })
            {
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    txtIn.Text = d.FileName;
                    LoadBackupInfo();
                }
            }
        }

        // ------------------------------------------------------------------ backup

        void RefreshLibraries()
        {
            cbLibrary.Items.Clear();
            foreach (var c in Locator.LibraryCandidates(env)) cbLibrary.Items.Add(c);
            if (cbLibrary.Items.Count > 0) cbLibrary.SelectedIndex = 0;
            else lblLibInfo.Text = "No library found: choose the folder with \"Browse...\".";
            Log("User " + env.UserName + " on " + env.MachineName);
            foreach (var p in Locator.LibraryPathsFromPrefs(env)) Log("MediaMaster preferences: library " + p);
            foreach (var i in Locator.MediaMasterInstalls()) Log("Installed: " + i);
        }

        void UpdateLibInfo()
        {
            string p = cbLibrary.Text.Trim();
            if (p.Length == 0) { lblLibInfo.Text = ""; return; }
            var prefs = Locator.LibraryPathsFromPrefs(env);
            bool inPrefs = prefs.Any(x => string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            if (!Directory.Exists(p)) { lblLibInfo.ForeColor = Color.Firebrick; lblLibInfo.Text = "The folder does not exist."; return; }
            if (!Locator.LooksLikeLibrary(p)) { lblLibInfo.ForeColor = Color.Firebrick; lblLibInfo.Text = "Warning: this does not look like a MediaMaster library (no SimpleModeShow)."; return; }
            lblLibInfo.ForeColor = Color.DarkGreen;
            lblLibInfo.Text = inPrefs ? "This is the library MediaMaster opens on this PC (from the preferences)." : "Valid library (not the one named in the MediaMaster preferences).";
        }

        async Task DoBackup()
        {
            string lib = cbLibrary.Text.Trim();
            if (!Directory.Exists(lib)) { Error("The library folder does not exist."); return; }
            if (!Locator.LooksLikeLibrary(lib) &&
                MessageBox.Show(this, "The folder does not look like a MediaMaster library. Continue?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string outFile = txtOut.Text.Trim();
            if (outFile.Length == 0) { Error("Choose the backup file."); return; }
            if (!outFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) outFile = Path.ChangeExtension(outFile, ".zip");
            if (Util.IsUnder(outFile, lib)) { Error("The backup file cannot be inside the library."); return; }
            var running = Util.RunningArKaosProcesses();
            if (running.Count > 0 && MessageBox.Show(this,
                    "These ArKaos programs are open:\n" + string.Join("\n", running) +
                    "\n\nMediaMaster saves some settings only on exit and keeps some files open: better close them first.\n\nContinue anyway?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            var o = new BackupOptions
            {
                LibraryDir = lib,
                IncludeDocuments = clbParts.GetItemChecked(PartDocuments),
                IncludeRoaming = clbParts.GetItemChecked(PartRoaming),
                IncludeLocal = clbParts.GetItemChecked(PartLocal),
                IncludeRegistry = clbParts.GetItemChecked(PartRegistry),
                IncludeExternal = clbParts.GetItemChecked(PartExternal),
                IncludeOlderVersions = clbParts.GetItemChecked(PartOlder),
                Verify = chkVerify.Checked,
                OutputFile = outFile,
                IncludeMedia = chkMedia.Checked,
                IncludeProgram = chkProgram.Checked
            };
            BackupResult r = null;
            await RunBusy("Backup", () => { r = BackupEngine.Run(env, o, Log, Progress); });
            if (r == null) return;
            var m = r.Manifest;
            string msg = "Backup created:\n" + r.OutputFile + "\n(" + Util.FormatSize(r.ZipBytes) + ")\n\n" +
                         m.Files.Count + " files, " + m.External.Count + " external files" + (m.HasRegistry ? ", registry" : "") + ".\n" +
                         (m.MediaIncluded ? "FULL backup: media files included." :
                          "Media files NOT included: " + m.Media.Count + " (" + Util.FormatSize(m.Media.Sum(x => x.Size)) + ").");
            if (o.IncludeProgram)
                msg += "\n\nThe zip contains " + BackupEngine.ProgramEntryName + ": on the other PC extract the whole zip into a folder and run it " +
                       "to launch the show from that folder (Launch show tab) or to restore it.";
            if (o.Verify) msg += r.Verified ? "\n\nVerification: OK." : "\n\nVERIFICATION FAILED: " + r.VerifyErrors + " files do not match.";
            if (m.Errors.Count > 0) msg += "\n\nWARNING: " + m.Errors.Count + " files NOT saved (see the log).";
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, (m.Errors.Count > 0 || (o.Verify && !r.Verified)) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            txtOut.Text = Path.Combine(Path.GetDirectoryName(r.OutputFile), DefaultBackupName());
        }

        // ------------------------------------------------------------------ restore

        void LoadBackupInfo()
        {
            loaded = null;
            btnRestore.Enabled = btnMedia.Enabled = false;
            try
            {
                loaded = RestoreEngine.Inspect(txtIn.Text);
            }
            catch (Exception ex)
            {
                txtInfo.Text = "Cannot read the backup: " + ex.Message;
                return;
            }
            string info = loaded.Summary();
            string vw = env.IsSandbox ? null : RestoreEngine.VersionWarning(loaded);
            if (vw != null) info = "WARNING: " + vw + Environment.NewLine + Environment.NewLine + info;
            txtInfo.Text = info;
            txtTarget.Text = RestoreEngine.SuggestTargetLibrary(env, loaded);
            bool sameMachine = string.Equals(loaded.Machine, env.MachineName, StringComparison.OrdinalIgnoreCase);
            chkLicence.Checked = sameMachine;
            Func<string, bool> has = id => loaded.Files.Any(f => f.Root == id);
            SetRestoreItem(RLibrary, has("library"));
            SetRestoreItem(RDocuments, has("documents"));
            SetRestoreItem(RAppData, has("roaming") || has("local"));
            SetRestoreItem(RRegistry, loaded.HasRegistry);
            SetRestoreItem(RExternal, loaded.External.Count > 0);
            chkOutputs.Enabled = loaded.Files.Any(f => VideoOutputs.IsMappingFile(f.Rel));
            chkOutputs.Checked = chkOutputs.Enabled;
            btnRestore.Enabled = true;
            btnMedia.Enabled = loaded.Media.Count > 0;
            Log("Backup loaded: " + txtIn.Text);
            if (!sameMachine) Log("The backup comes from another machine (" + loaded.Machine + "): paths will be adapted to this one.");
            if (vw != null) Log("WARNING: " + vw);
        }

        void SetRestoreItem(int i, bool available)
        {
            clbRestore.SetItemChecked(i, available);
        }

        async Task DoRestore()
        {
            if (loaded == null) { LoadBackupInfo(); if (loaded == null) return; }
            string target = txtTarget.Text.Trim();
            if (target.Length == 0) { Error("Choose the folder where the library must be restored."); return; }
            var o = new RestoreOptions
            {
                BackupFile = txtIn.Text,
                TargetLibrary = target,
                RestoreLibrary = clbRestore.GetItemChecked(RLibrary),
                RestoreDocuments = clbRestore.GetItemChecked(RDocuments),
                RestoreAppData = clbRestore.GetItemChecked(RAppData),
                RestoreRegistry = clbRestore.GetItemChecked(RRegistry),
                RestoreExternal = clbRestore.GetItemChecked(RExternal),
                RestoreLicence = chkLicence.Checked,
                MirrorLibrary = chkMirror.Checked,
                SafetyDir = txtSafety.Text.Trim(),
                SkipProcessCheck = env.IsSandbox
            };
            var running = Util.RunningArKaosProcesses();
            if (running.Count > 0 && !env.IsSandbox)
            {
                Error("Close these ArKaos programs first:\n" + string.Join("\n", running));
                return;
            }
            if (Directory.Exists(target) && !Locator.LooksLikeLibrary(target) && Directory.EnumerateFileSystemEntries(target).Any())
            {
                if (MessageBox.Show(this, "The folder " + target + " is not empty and does not look like a MediaMaster library.\nRestore into it anyway?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                o.AllowNonLibraryTarget = true;
            }

            // different MediaMaster version: explicit warning before doing anything
            string vw = env.IsSandbox ? null : RestoreEngine.VersionWarning(loaded);
            if (vw != null && MessageBox.Show(this, vw + "\n\nRestore anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            // VideoMapper outputs: which output of this PC each output of the backup goes to
            if (chkOutputs.Enabled && chkOutputs.Checked && (o.RestoreLibrary || o.RestoreDocuments))
            {
                var roots = new List<string>();
                if (o.RestoreLibrary) roots.Add("library");
                if (o.RestoreDocuments) roots.Add("documents");
                List<MappedOutput> outs;
                try { outs = RestoreEngine.MappedOutputs(o.BackupFile, loaded, roots, Log); }
                catch (Exception ex) { Error("Cannot read the VideoMapper outputs of the backup: " + ex.Message); return; }
                if (outs.Count > 0)
                {
                    var titles = new Dictionary<string, string>();
                    foreach (var file in outs.Select(x => x.File).Distinct())
                        titles[file] = file.StartsWith("library/", StringComparison.OrdinalIgnoreCase)
                            ? "Restored library (" + target + ")"
                            : "Other library: " + file;
                    string primary = outs.Select(x => x.File).FirstOrDefault(f => f.StartsWith("library/", StringComparison.OrdinalIgnoreCase)) ?? outs[0].File;
                    using (var dlg = new OutputMapDialog(outs, titles, primary))
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        o.VideoAssignments = dlg.Result;
                    }
                }
            }

            var parts = new List<string>();
            if (o.RestoreLibrary) parts.Add("library in " + target);
            if (o.RestoreDocuments) parts.Add(env.ArKaosDocuments);
            if (o.RestoreAppData) parts.Add(@"AppData\Roaming and Local\ArKaos*");
            if (o.RestoreRegistry) parts.Add(@"registry HKCU\Software\ArKaos");
            if (o.RestoreExternal && loaded.External.Count > 0) parts.Add(loaded.External.Count + " external files");
            if (MessageBox.Show(this,
                    "The ArKaos data of user " + env.UserName + " will be overwritten:\n  - " + string.Join("\n  - ", parts) +
                    "\n\nA safety backup of the current state is created first in:\n" + o.SafetyDir + "\n\nProceed?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            RestoreResult r = null;
            await RunBusy("Restore", () => { r = RestoreEngine.Run(env, o, Log, Progress); });
            if (r == null) return;
            string msg = "Restore completed" + (r.Errors > 0 ? " with " + r.Errors + " ERRORS" : "") + ".\n\n" +
                         "Files written: " + r.Written + " (paths adapted in " + r.Remapped + ")\n" +
                         (r.Deleted > 0 ? "Files removed from the library: " + r.Deleted + "\n" : "") +
                         (o.VideoAssignments != null ? "VideoMapper output changes: " + r.VideoOutputsChanged + "\n" : "") +
                         "Safety backup: " + r.SafetyBackup + "\nLog: " + r.LogFile;
            if (r.Warnings.Count > 0) msg += "\n\nTo check:\n- " + string.Join("\n- ", r.Warnings);
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, r.Errors > 0 || r.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            btnMedia.Enabled = r.MissingMedia.Count > 0;
        }

        async Task DoCopyMedia()
        {
            if (loaded == null) return;
            string lib = txtTarget.Text.Trim();
            var missing = RestoreEngine.MissingMedia(env, loaded, lib);
            if (missing.Count == 0) { MessageBox.Show(this, "All media files are already in " + lib + ".", Text); return; }
            string src;
            using (var d = new FolderBrowserDialog
            {
                Description = missing.Count + " media files are missing (" + Util.FormatSize(missing.Sum(x => x.Size)) +
                              "). Choose the folder to copy them from (e.g. the old library or an external disk).",
                ShowNewFolderButton = false
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                src = d.SelectedPath;
            }
            if (Util.IsUnder(src, lib)) { Error("The source folder cannot be the target library."); return; }
            List<MediaRec> still = null;
            await RunBusy("Media copy", () => { still = RestoreEngine.CopyMissingMedia(env, loaded, lib, missing, src, Log, Progress); });
            if (still == null) return;
            MessageBox.Show(this, still.Count == 0 ? "All media files are now present." : "Still missing: " + still.Count + " files (list in the log).",
                Text, MessageBoxButtons.OK, still.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        // ------------------------------------------------------------------ launch show

        void LoadShow()
        {
            show = null;
            btnLaunch.Enabled = btnShowMedia.Enabled = btnSwitchBack.Enabled = false;
            cbMediaMaster.Items.Clear();
            string folder = txtShow.Text.Trim();
            if (folder.Length == 0) return;
            try { show = Launcher.Inspect(env, folder); }
            catch (Exception ex) { txtShowInfo.Text = ex.Message; lblLaunchVersion.Text = ""; return; }
            txtShowInfo.Text = Launcher.Summary(show);
            foreach (var x in show.Installed) cbMediaMaster.Items.Add(x);
            if (show.Match != null) cbMediaMaster.SelectedItem = show.Match;
            else if (cbMediaMaster.Items.Count > 0) cbMediaMaster.SelectedIndex = 0;
            UpdateLaunchVersion();
            chkLaunchOutputs.Enabled = File.Exists(Path.Combine(show.Library, "VideoMapper", "Mapping.xml"));
            bool running = launched != null && !launched.HasExited;
            btnLaunch.Enabled = cbMediaMaster.Items.Count > 0 && show.MissingData.Count == 0 && !running;
            btnShowMedia.Enabled = show.MissingMedia.Count > 0 && !running;
            btnSwitchBack.Enabled = show.PrefsPointHere && show.State != null && show.State.PreviousLibrary != null && !running;
            Log("Show folder loaded: " + show.Folder);
        }

        void UpdateLaunchVersion()
        {
            if (show == null) { lblLaunchVersion.Text = ""; return; }
            var sel = cbMediaMaster.SelectedItem as MediaMasterExe;
            if (sel == null)
            {
                lblLaunchVersion.ForeColor = Color.Firebrick;
                lblLaunchVersion.Text = "MediaMaster is not installed on this PC" + (show.RequiredVersion != null ? ": install version " + show.RequiredVersion + "." : ".");
            }
            else if (show.RequiredVersion == null)
            {
                lblLaunchVersion.ForeColor = Color.DarkOrange;
                lblLaunchVersion.Text = "The backup does not say which MediaMaster version made the show: check it before using the show.";
            }
            else if (sel.Version == show.RequiredVersion)
            {
                lblLaunchVersion.ForeColor = Color.DarkGreen;
                lblLaunchVersion.Text = "Same version as the show (" + show.RequiredVersion + ").";
            }
            else
            {
                lblLaunchVersion.ForeColor = Color.Firebrick;
                lblLaunchVersion.Text = "WARNING: the show was made with MediaMaster " + show.RequiredVersion + ", this is " + sel.Version +
                                        (show.Match == null ? " (version " + show.RequiredVersion + " is not installed)." : ".");
            }
        }

        void DoLaunch()
        {
            if (show == null) return;
            var exe = cbMediaMaster.SelectedItem as MediaMasterExe;
            if (exe == null) { Error("No MediaMaster installed."); return; }
            var running = Util.RunningArKaosProcesses();
            if (running.Count > 0) { Error("Close these ArKaos programs first:\n" + string.Join("\n", running)); return; }
            if (show.RequiredVersion != null && exe.Version != show.RequiredVersion &&
                MessageBox.Show(this, "The show was made with MediaMaster " + show.RequiredVersion + " but you chose " + exe.Version +
                                      ".\nDifferent versions may not read shows, presets and effects correctly, and may convert the show.\n\nLaunch anyway?",
                                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (show.MissingMedia.Count > 0 &&
                MessageBox.Show(this, show.MissingMedia.Count + " media files are not in the show folder: those channels will be empty.\n" +
                                      "Use \"Copy missing media...\" first, or launch anyway?",
                                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            var o = new LaunchOptions { MediaMaster = exe };
            if (chkLaunchOutputs.Enabled && chkLaunchOutputs.Checked)
            {
                var outs = Launcher.MappedOutputs(show);
                if (outs.Count > 0)
                {
                    var titles = new Dictionary<string, string> { { Launcher.MappingFile, "Show library (" + show.Library + ")" } };
                    using (var dlg = new OutputMapDialog(outs, titles, Launcher.MappingFile, true))
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        Dictionary<string, string> a;
                        if (dlg.Result != null && dlg.Result.TryGetValue(Launcher.MappingFile, out a)) o.VideoAssignments = a;
                    }
                }
            }

            Log("==== Launch show ====");
            try
            {
                launched = Launcher.Launch(env, show, o, Log);
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
                FlushUi();
                Error("Launch failed:\n\n" + ex.Message);
                LoadShow();
                return;
            }
            lastProgress = new ProgressInfo("MediaMaster " + exe.Version + " is running on the show" +
                                            (chkSwitchBack.Checked ? ": keep this window open, it switches back when MediaMaster closes." : "."), 0, 0);
            LoadShow();
            if (chkSwitchBack.Checked) WatchLaunched(launched);
        }

        async void WatchLaunched(System.Diagnostics.Process p)
        {
            try { await Task.Run(() => p.WaitForExit()); }
            catch { return; }
            if (!ReferenceEquals(p, launched) || !chkSwitchBack.Checked) { LoadShow(); return; }
            // MediaMaster writes its preferences while closing: give it a moment
            await Task.Delay(2000);
            Log("MediaMaster closed.");
            try { Launcher.SwitchBack(env, show, Log); }
            catch (Exception ex) { Log("ERROR switching back: " + ex.Message); }
            lastProgress = new ProgressInfo("MediaMaster closed.", 0, 0);
            LoadShow();
        }

        void DoSwitchBack()
        {
            if (show == null) return;
            try { Launcher.SwitchBack(env, show, Log); }
            catch (Exception ex) { Error(ex.Message); }
            LoadShow();
        }

        async Task DoShowMedia()
        {
            if (show == null || show.MissingMedia.Count == 0) return;
            string src;
            using (var d = new FolderBrowserDialog
            {
                Description = show.MissingMedia.Count + " media files are missing (" + Util.FormatSize(show.MissingMedia.Sum(x => x.Size)) +
                              "). Choose the folder to copy them from (e.g. the original library or an external disk).",
                ShowNewFolderButton = false
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                src = d.SelectedPath;
            }
            if (Util.IsUnder(src, show.Library)) { Error("The source folder cannot be the show folder."); return; }
            var info = show;
            List<MediaRec> still = null;
            await RunBusy("Media copy", () => { still = RestoreEngine.CopyMissingMedia(env, info.Manifest, info.Library, info.MissingMedia, src, Log, Progress); });
            LoadShow();
            if (still != null)
                MessageBox.Show(this, still.Count == 0 ? "All media files are now in the show folder." : "Still missing: " + still.Count + " files (list in the log).",
                    Text, MessageBoxButtons.OK, still.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        // ------------------------------------------------------------------ execution and log

        async Task RunBusy(string what, Action work)
        {
            busy = true;
            tabs.Enabled = false;
            Log("==== " + what + " ====");
            try
            {
                await Task.Run(work);
                lastProgress = new ProgressInfo(what + " finished.", 1, 1);
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
                lastProgress = new ProgressInfo(what + " failed.", 0, 1);
                FlushUi();
                MessageBox.Show(this, what + " failed:\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false;
                tabs.Enabled = true;
                FlushUi();
            }
        }

        void Log(string s)
        {
            logQueue.Enqueue(s);
        }

        void Progress(ProgressInfo p)
        {
            lastProgress = p;
        }

        void FlushUi()
        {
            var sb = new System.Text.StringBuilder();
            string line;
            int n = 0;
            while (n < 2000 && logQueue.TryDequeue(out line)) { sb.Append(line).Append("\r\n"); n++; }
            if (sb.Length > 0)
            {
                if (txtLog.TextLength > 2000000) txtLog.Text = txtLog.Text.Substring(txtLog.TextLength - 1000000);
                txtLog.AppendText(sb.ToString());
            }
            var p = lastProgress;
            if (p != null)
            {
                if (p.Total > 0)
                {
                    progress.Style = ProgressBarStyle.Continuous;
                    progress.Value = (int)Math.Max(0, Math.Min(1000, p.Done * 1000 / p.Total));
                    lblStatus.Text = p.Phase + (p.Total > 1 ? "  " + Util.FormatSize(p.Done) + " / " + Util.FormatSize(p.Total) : "");
                }
                else
                {
                    progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
                    lblStatus.Text = p.Phase;
                }
            }
        }

        void Error(string s)
        {
            MessageBox.Show(this, s, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
