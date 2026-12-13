using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ArKaosBackup
{
    /// <summary>
    /// On restore, asks for every video output listed in the VideoMapper Mapping.xml files of the backup
    /// which output of this PC it must be connected to (or none / keep it unchanged).
    /// </summary>
    public class OutputMapDialog : Form
    {
        class Choice
        {
            public string Value, Text;
            public override string ToString() { return Text; }
        }

        class Row
        {
            public MappedOutput Output;
            public ComboBox Combo;
        }

        readonly List<MappedOutput> outputs;
        readonly Dictionary<string, string> fileTitles;
        readonly string primaryFile;
        List<DisplayOutput> here;
        readonly List<Row> rows = new List<Row>();
        TableLayoutPanel table;
        Label lblHere;

        /// <summary>file -> (OutputId -> monitor key | VideoOutputs.None | VideoOutputs.Keep)</summary>
        public Dictionary<string, Dictionary<string, string>> Result;

        /// <param name="launch">true when used before launching a show (Launch show tab), false before a restore.</param>
        public OutputMapDialog(List<MappedOutput> outputs, Dictionary<string, string> fileTitles, string primaryFile, bool launch = false)
        {
            this.outputs = outputs;
            this.fileTitles = fileTitles;
            this.primaryFile = primaryFile;
            Text = "VideoMapper video outputs";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(760, 480);
            Size = new Size(980, 680);
            ShowInTaskbar = false;
            MinimizeBox = false;

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(outer);

            outer.Controls.Add(new Label
            {
                AutoSize = true, MaximumSize = new Size(940, 0), Padding = new Padding(0, 0, 0, 8),
                Text = "VideoMapper ties every output to the physical monitor/projector it was configured on. Choose which output " +
                       "of this PC each output of the " + (launch ? "show" : "backup") + " must be connected to.\n" +
                       "\"No output\": surfaces, geometry and masks stay intact, but the output stays disconnected until you assign " +
                       "it in VideoMapper. \"Keep unchanged\": no change (fine on the same machine with the same cabling)."
            }, 0, 0);

            var herePanel = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2 };
            herePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            herePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            lblHere = new Label { AutoSize = true, Font = new Font("Consolas", 9f), Padding = new Padding(0, 0, 0, 8) };
            herePanel.Controls.Add(lblHere, 0, 0);
            var btns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
            var btnIdentify = new Button { Text = "Identify displays", AutoSize = true };
            btnIdentify.Click += (s, e) => Identify();
            var btnRefresh = new Button { Text = "Refresh list", AutoSize = true };
            btnRefresh.Click += (s, e) => RefreshHere(true);
            btns.Controls.Add(btnIdentify);
            btns.Controls.Add(btnRefresh);
            herePanel.Controls.Add(btns, 1, 0);
            outer.Controls.Add(herePanel, 0, 1);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
            table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(6) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            scroll.Controls.Add(table);
            outer.Controls.Add(scroll, 0, 2);

            var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
            var ok = new Button { Text = "Apply and continue", AutoSize = true, Padding = new Padding(12, 2, 12, 2) };
            ok.Click += (s, e) => Accept();
            var cancel = new Button { Text = launch ? "Cancel the launch" : "Cancel the restore", AutoSize = true, DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(ok);
            bottom.Controls.Add(cancel);
            outer.Controls.Add(bottom, 0, 3);
            AcceptButton = ok;
            CancelButton = cancel;

            RefreshHere(false);
            BuildRows();
        }

        void RefreshHere(bool rebuild)
        {
            try { here = VideoOutputs.Enumerate(); }
            catch (Exception ex) { here = new List<DisplayOutput>(); lblHere.Text = "Cannot read the video outputs: " + ex.Message; return; }
            lblHere.Text = "Outputs of this PC:\n" + (here.Count == 0 ? "  (none found)" : string.Join("\n", here.Select(d => "  " + d.Label())));
            if (rebuild)
            {
                // keep the choices already made, if the output still exists
                var prev = rows.ToDictionary(r => r.Output.File + "|" + r.Output.OutputId, r => ((Choice)r.Combo.SelectedItem).Value);
                BuildRows();
                foreach (var r in rows)
                {
                    string v;
                    if (prev.TryGetValue(r.Output.File + "|" + r.Output.OutputId, out v)) Select(r.Combo, v);
                }
            }
        }

        void BuildRows()
        {
            table.SuspendLayout();
            table.Controls.Clear();
            table.RowStyles.Clear();
            rows.Clear();
            int row = 0;
            var proposal = VideoOutputs.Propose(outputs.Where(o => o.File == primaryFile).ToList(), here, VideoOutputs.None);
            var files = outputs.Select(o => o.File).Distinct().OrderBy(f => f == primaryFile ? 0 : 1).ToList();
            foreach (var file in files)
            {
                string title;
                if (!fileTitles.TryGetValue(file, out title)) title = file;
                var head = new Label { Text = title, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Padding = new Padding(0, row == 0 ? 0 : 12, 0, 4) };
                table.Controls.Add(head, 0, row);
                table.SetColumnSpan(head, 2);
                row++;
                foreach (var o in outputs.Where(x => x.File == file))
                {
                    var lbl = new Label
                    {
                        AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 4, 8, 4),
                        Text = o.Label() + "\n    surfaces: " + o.SurfacesText()
                    };
                    if (o.Surfaces.Count == 0) lbl.ForeColor = Color.DimGray;
                    table.Controls.Add(lbl, 0, row);
                    var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Anchor = AnchorStyles.Left | AnchorStyles.Right };
                    cb.Items.Add(new Choice { Value = VideoOutputs.None, Text = "(no output)" });
                    cb.Items.Add(new Choice { Value = VideoOutputs.Keep, Text = "(keep unchanged: " + o.ShortKey + ")" });
                    foreach (var d in here) cb.Items.Add(new Choice { Value = d.Key, Text = d.Label() });
                    cb.DropDownWidth = 640;
                    table.Controls.Add(cb, 1, row);
                    string v;
                    if (file != primaryFile) v = VideoOutputs.Keep;
                    else if (!proposal.TryGetValue(o.File + "|" + o.OutputId, out v)) v = VideoOutputs.None;
                    Select(cb, v);
                    rows.Add(new Row { Output = o, Combo = cb });
                    row++;
                }
            }
            table.RowCount = row;
            table.ResumeLayout();
        }

        static void Select(ComboBox cb, string value)
        {
            for (int i = 0; i < cb.Items.Count; i++)
                if (((Choice)cb.Items[i]).Value == value) { cb.SelectedIndex = i; return; }
            cb.SelectedIndex = 0;
        }

        void Accept()
        {
            var res = new Dictionary<string, Dictionary<string, string>>();
            foreach (var g in rows.GroupBy(r => r.Output.File))
            {
                var d = new Dictionary<string, string>();
                var seen = new Dictionary<string, MappedOutput>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in g)
                {
                    string v = ((Choice)r.Combo.SelectedItem).Value;
                    string effective = v == VideoOutputs.Keep ? r.Output.Key : v;
                    if (effective != VideoOutputs.None && here.Any(h => string.Equals(h.Key, effective, StringComparison.OrdinalIgnoreCase)))
                    {
                        MappedOutput other;
                        if (seen.TryGetValue(effective, out other))
                        {
                            MessageBox.Show(this, "The same output of this PC (" + VideoOutputs.ShortKey(effective) + ") is assigned both to \"" +
                                other.OutputName + "\" (ID " + other.OutputId + ") and to \"" + r.Output.OutputName + "\" (ID " + r.Output.OutputId +
                                ").\nEach physical output can be used only once.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            r.Combo.Focus();
                            return;
                        }
                        seen[effective] = r.Output;
                    }
                    d[r.Output.OutputId] = v;
                }
                res[g.Key] = d;
            }
            Result = res;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>Shows a big number on every display for 4 seconds, like Windows "Identify".</summary>
        void Identify()
        {
            foreach (var d in here.Where(x => x.Desktop))
            {
                var scr = Screen.AllScreens.FirstOrDefault(s => string.Equals(s.DeviceName, d.WindowsName, StringComparison.OrdinalIgnoreCase));
                if (scr == null) continue;
                var b = scr.Bounds;
                var f = new Form
                {
                    FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, TopMost = true, ShowInTaskbar = false,
                    BackColor = Color.Black, ForeColor = Color.White,
                    Bounds = new Rectangle(b.X + b.Width / 2 - 300, b.Y + b.Height / 2 - 200, 600, 400)
                };
                f.Controls.Add(new Label
                {
                    Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 28f, FontStyle.Bold),
                    Text = d.Number + "\n" + d.MonitorName + "\n[" + d.ShortKey + "]"
                });
                var t = new Timer { Interval = 4000 };
                t.Tick += (s, e) => { t.Stop(); t.Dispose(); f.Close(); f.Dispose(); };
                f.Show(this);
                t.Start();
            }
        }
    }
}
