using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace ArKaosBackup
{
    /// <summary>A physical video output of this PC (monitor or projector connected to a graphics card).</summary>
    public class DisplayOutput
    {
        /// <summary>Monitor key as VideoMapper writes it in ADAPTER_OUTPUT_ID.</summary>
        public string Key;
        public string ShortKey;      // e.g. "0039"
        public string MonitorName;   // from the EDID, e.g. "MSI MP252"
        public string AdapterName;   // e.g. "NVIDIA GeForce RTX 3050"
        public string WindowsName;   // e.g. \\.\DISPLAY1
        public int Number;           // 1 for \\.\DISPLAY1
        public int Width, Height, Hz, X, Y;
        public bool Primary, Desktop;

        public string Label()
        {
            string s = "Display " + Number + ": " + MonitorName;
            if (Desktop) s += string.Format("  {0}x{1} @{2}Hz  at {3},{4}", Width, Height, Hz, X, Y);
            else s += "  (not active on the Windows desktop)";
            if (Primary) s += "  [primary]";
            return s + "  - " + AdapterName + "  [" + ShortKey + "]";
        }
    }

    /// <summary>An output listed in a VideoMapper Mapping.xml.</summary>
    public class MappedOutput
    {
        public string File;          // entry name in the backup, e.g. library/VideoMapper/Mapping.xml
        public string GroupId, GroupName;
        public string OutputId, OutputName, GpuName, Key;
        public int Width, Height;
        public bool Active;
        public List<string> Surfaces = new List<string>();

        public string ShortKey { get { return VideoOutputs.ShortKey(Key); } }

        public string Label()
        {
            return string.Format("{0}  {1}x{2}{3}  [{4}, ID {5}]", OutputName, Width, Height, Active ? "" : "  (disabled)", ShortKey, OutputId);
        }

        public string SurfacesText()
        {
            return Surfaces.Count == 0 ? "no surfaces" : string.Join(", ", Surfaces);
        }
    }

    /// <summary>
    /// VideoMapper video outputs.
    ///
    /// In Library\VideoMapper\Mapping.xml every OUTPUT_GROUP (one screen/projector) holds one or more OUTPUTs
    /// with ADAPTER_OUTPUT_ID = "\Registry\Machine\System\CurrentControlSet\Control\Class\{4d36e96e-...}\00NN":
    /// the registry key of the connected MONITOR, which Windows assigns to every new monitor.
    /// On another PC (or with another projector/port) the key changes and VideoMapper no longer recognises the output:
    /// it keeps surfaces and geometry but puts them on a "disconnected" output. Here the key is replaced with that of
    /// the monitor chosen by the user; unassigned outputs get a dummy key (9000+) that matches no monitor, so they do
    /// not latch onto a screen connected in the future by mistake.
    /// </summary>
    public static class VideoOutputs
    {
        public const string MonitorClassKey = @"\Registry\Machine\System\CurrentControlSet\Control\Class\{4d36e96e-e325-11ce-bfc1-08002be10318}\";
        const string MonitorClassRegPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e96e-e325-11ce-bfc1-08002be10318}";

        /// <summary>Assignment value: no output (dummy key).</summary>
        public const string None = "<none>";
        /// <summary>Assignment value: keep the key as it is in the backup.</summary>
        public const string Keep = "<keep>";

        public static bool IsMappingFile(string rel)
        {
            string r = rel.Replace('/', '\\');
            return r.EndsWith(@"VideoMapper\Mapping.xml", StringComparison.OrdinalIgnoreCase);
        }

        public static string ShortKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "?";
            int i = key.LastIndexOf('\\');
            return i >= 0 ? key.Substring(i + 1) : key;
        }

        // ------------------------------------------------------------------ outputs of this PC

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY;
            public int dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        const int DD_ATTACHED_TO_DESKTOP = 0x1, DD_PRIMARY = 0x4, DD_MIRRORING = 0x8;
        const int MON_ACTIVE = 0x1, MON_ATTACHED = 0x2;
        const uint EDD_GET_DEVICE_INTERFACE_NAME = 1;
        const int ENUM_CURRENT_SETTINGS = -1;

        /// <summary>Monitors and projectors connected to this PC, as VideoMapper sees them.</summary>
        public static List<DisplayOutput> Enumerate()
        {
            var list = new List<DisplayOutput>();
            for (uint i = 0; i < 64; i++)
            {
                var a = new DISPLAY_DEVICE();
                a.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                if (!EnumDisplayDevices(null, i, ref a, 0)) break;
                if ((a.StateFlags & DD_MIRRORING) != 0) continue;

                var dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                bool desktop = (a.StateFlags & DD_ATTACHED_TO_DESKTOP) != 0 && EnumDisplaySettings(a.DeviceName, ENUM_CURRENT_SETTINGS, ref dm);

                for (uint j = 0; j < 16; j++)
                {
                    var mon = new DISPLAY_DEVICE();
                    mon.cb = a.cb;
                    if (!EnumDisplayDevices(a.DeviceName, j, ref mon, 0)) break;
                    if ((mon.StateFlags & (MON_ACTIVE | MON_ATTACHED)) == 0) continue;
                    if (string.IsNullOrEmpty(mon.DeviceKey)) continue;

                    var monIf = new DISPLAY_DEVICE();
                    monIf.cb = a.cb;
                    string iface = EnumDisplayDevices(a.DeviceName, j, ref monIf, EDD_GET_DEVICE_INTERFACE_NAME) ? monIf.DeviceID : null;

                    var d = new DisplayOutput
                    {
                        Key = NormalizeKey(mon.DeviceKey),
                        WindowsName = a.DeviceName,
                        AdapterName = a.DeviceString,
                        MonitorName = EdidName(iface) ?? mon.DeviceString,
                        Desktop = desktop,
                        Primary = (a.StateFlags & DD_PRIMARY) != 0,
                        Number = DisplayNumber(a.DeviceName)
                    };
                    d.ShortKey = ShortKey(d.Key);
                    if (desktop)
                    {
                        d.Width = dm.dmPelsWidth; d.Height = dm.dmPelsHeight; d.Hz = dm.dmDisplayFrequency;
                        d.X = dm.dmPositionX; d.Y = dm.dmPositionY;
                    }
                    list.Add(d);
                }
            }
            return list.OrderBy(d => d.Number).ThenBy(d => d.ShortKey).ToList();
        }

        static int DisplayNumber(string deviceName)
        {
            var m = Regex.Match(deviceName ?? "", @"(\d+)$");
            int n;
            return m.Success && int.TryParse(m.Groups[1].Value, out n) ? n : 0;
        }

        /// <summary>Same form VideoMapper uses: \Registry\Machine\System\CurrentControlSet\Control\Class\{...}\00NN.</summary>
        static string NormalizeKey(string deviceKey)
        {
            string s = deviceKey.Trim();
            const string prefix = @"\Registry\Machine\";
            if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) s = prefix + s.Substring(prefix.Length);
            int i = s.IndexOf(@"{4d36e96e-e325-11ce-bfc1-08002be10318}\", StringComparison.OrdinalIgnoreCase);
            return i >= 0 ? MonitorClassKey + s.Substring(i + 39) : s;
        }

        /// <summary>Monitor name read from the EDID (descriptor 0xFC), e.g. "MSI MP252".</summary>
        static string EdidName(string iface)
        {
            if (string.IsNullOrEmpty(iface)) return null;
            try
            {
                // \\?\DISPLAY#MSI30C4#5&3a79cf7c&0&UID12545#{e6f07b5f-...}
                string s = iface.StartsWith(@"\\?\") ? iface.Substring(4) : iface;
                var parts = s.Split('#');
                if (parts.Length < 3) return null;
                string path = @"SYSTEM\CurrentControlSet\Enum\" + parts[0] + "\\" + parts[1] + "\\" + parts[2] + @"\Device Parameters";
                using (var k = Registry.LocalMachine.OpenSubKey(path))
                {
                    var edid = k == null ? null : k.GetValue("EDID") as byte[];
                    if (edid == null || edid.Length < 128) return null;
                    for (int off = 54; off <= 108; off += 18)
                    {
                        if (edid[off] == 0 && edid[off + 1] == 0 && edid[off + 2] == 0 && edid[off + 3] == 0xFC)
                        {
                            string name = Encoding.ASCII.GetString(edid, off + 5, 13);
                            int nl = name.IndexOf('\n');
                            if (nl >= 0) name = name.Substring(0, nl);
                            name = name.Trim();
                            if (name.Length > 0) return name;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>All monitor keys registered on this PC (disconnected monitors included).</summary>
        public static HashSet<string> KnownMonitorKeys()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(MonitorClassRegPath))
                    if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            if (Regex.IsMatch(n, @"^\d{4}$")) set.Add(MonitorClassKey + n);
            }
            catch { }
            return set;
        }

        // ------------------------------------------------------------------ Mapping.xml

        static string DecodeXml(byte[] bytes, out Encoding enc, out byte[] bom)
        {
            bom = new byte[0];
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                bom = new byte[] { 0xEF, 0xBB, 0xBF };
                enc = new UTF8Encoding(false);
                return enc.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                bom = new byte[] { 0xFF, 0xFE };
                enc = new UnicodeEncoding(false, false);
                return enc.GetString(bytes, 2, bytes.Length - 2);
            }
            enc = new UTF8Encoding(false);
            return enc.GetString(bytes);
        }

        public static List<MappedOutput> ReadMapping(byte[] bytes, string file)
        {
            Encoding enc; byte[] bom;
            string text = DecodeXml(bytes, out enc, out bom);
            var doc = XDocument.Parse(text);
            var list = new List<MappedOutput>();
            foreach (var g in doc.Descendants("OUTPUT_GROUP"))
            {
                var res = g.Element("GROUP_RESOLUTION");
                var surfaces = g.Descendants("VIRTUAL_SCREEN")
                    .Where(v => (string)v.Attribute("TYPE") == "Output")
                    .Select(v => (string)v.Attribute("NAME") ?? "?").ToList();
                foreach (var o in g.Elements("OUTPUT"))
                {
                    list.Add(new MappedOutput
                    {
                        File = file,
                        GroupId = (string)g.Attribute("ID"),
                        GroupName = (string)g.Attribute("NAME"),
                        OutputId = (string)o.Attribute("ID"),
                        OutputName = (string)o.Attribute("Name") ?? "",
                        GpuName = (string)o.Attribute("GPUName") ?? "",
                        Key = (string)o.Attribute("ADAPTER_OUTPUT_ID") ?? "",
                        Width = res == null ? 0 : IntAttr(res, "res_h"),
                        Height = res == null ? 0 : IntAttr(res, "res_v"),
                        Active = res == null || (string)res.Attribute("active") != "false",
                        Surfaces = surfaces
                    });
                }
            }
            return list;
        }

        static int IntAttr(XElement e, string name)
        {
            int v;
            return int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        /// <summary>
        /// Initial proposal: the same output if it exists here (same machine), otherwise the monitor with the
        /// same name if there is exactly one and it is not used yet, otherwise "unmatched".
        /// </summary>
        public static Dictionary<string, string> Propose(List<MappedOutput> outs, List<DisplayOutput> here, string unmatched)
        {
            var result = new Dictionary<string, string>();
            foreach (var file in outs.GroupBy(o => o.File))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var o in file)
                {
                    var same = here.FirstOrDefault(d => string.Equals(d.Key, o.Key, StringComparison.OrdinalIgnoreCase));
                    if (same != null) { result[o.File + "|" + o.OutputId] = same.Key; used.Add(same.Key); }
                }
                foreach (var o in file)
                {
                    string id = o.File + "|" + o.OutputId;
                    if (result.ContainsKey(id)) continue;
                    var byName = here.Where(d => !used.Contains(d.Key) && o.OutputName.Length > 0 &&
                                                 d.MonitorName.StartsWith(o.OutputName, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (byName.Count == 1 && file.Count(x => x.OutputName == o.OutputName) == 1)
                    {
                        result[id] = byName[0].Key;
                        used.Add(byName[0].Key);
                    }
                    else result[id] = unmatched;
                }
            }
            return result;
        }

        static readonly Regex KeyAttr = new Regex("(ADAPTER_OUTPUT_ID|uid)=\"([^\"]*)\"", RegexOptions.Compiled);
        static readonly Regex GroupRx = new Regex("<OUTPUT_GROUP\\b.*?</OUTPUT_GROUP>", RegexOptions.Compiled | RegexOptions.Singleline);
        static readonly Regex OutputTag = new Regex("<OUTPUT\\s[^>]*>", RegexOptions.Compiled);

        /// <summary>
        /// Rewrites the output keys. assign: OutputId -> monitor key | None | Keep (missing = Keep).
        /// Only the ADAPTER_OUTPUT_ID and ARRANGEMENT uid values change: the rest of the file stays identical byte for byte.
        /// </summary>
        public static byte[] Apply(byte[] bytes, IDictionary<string, string> assign, List<string> changes)
        {
            Encoding enc; byte[] bom;
            string text = DecodeXml(bytes, out enc, out bom);
            var outs = ReadMapping(bytes, "");
            var known = KnownMonitorKeys();

            // final key of every output
            var finalKey = new Dictionary<string, string>();
            var assignedHere = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in outs)
            {
                string v;
                if (assign.TryGetValue(o.OutputId, out v) && v != Keep && v != None) assignedHere.Add(v);
            }
            var usedKeys = new HashSet<string>(outs.Select(o => o.Key), StringComparer.OrdinalIgnoreCase);
            usedKeys.UnionWith(assignedHere);
            int placeholder = 9000;
            foreach (var o in outs)
            {
                string v;
                if (!assign.TryGetValue(o.OutputId, out v)) v = Keep;
                string k;
                if (v == Keep)
                {
                    // unchanged, unless the same key was given to another output
                    k = assignedHere.Contains(o.Key) && !(assign.TryGetValue(o.OutputId, out v) && v == o.Key) ? null : o.Key;
                }
                else if (v == None)
                {
                    // already without output (dummy key of an earlier run): leave it as it is
                    bool dummy = o.Key != null && o.Key.StartsWith(MonitorClassKey + "9") && !known.Contains(o.Key) && !assignedHere.Contains(o.Key);
                    k = dummy ? o.Key : null;
                }
                else k = v;
                if (k == null)
                {
                    do { k = MonitorClassKey + (placeholder++).ToString("0000"); } while (known.Contains(k) || usedKeys.Contains(k));
                    usedKeys.Add(k);
                }
                finalKey[o.OutputId] = k;
                if (!string.Equals(k, o.Key, StringComparison.Ordinal))
                    changes.Add(string.Format("output \"{0}\" (ID {1}, surfaces: {2}): {3} -> {4}{5}",
                        o.OutputName, o.OutputId, o.SurfacesText(), ShortKey(o.Key), ShortKey(k),
                        k.StartsWith(MonitorClassKey + "9") && !known.Contains(k) ? " (no output)" : ""));
            }
            if (changes.Count == 0) return bytes;

            // replacement inside every OUTPUT_GROUP: ADAPTER_OUTPUT_ID per output, uid per key (single pass: handles swaps)
            string result = GroupRx.Replace(text, gm =>
            {
                string g = gm.Value;
                var keyMap = new Dictionary<string, string>(StringComparer.Ordinal);
                g = OutputTag.Replace(g, om =>
                {
                    string tag = om.Value;
                    var idm = Regex.Match(tag, "\\bID=\"([^\"]*)\"");
                    var km = Regex.Match(tag, "ADAPTER_OUTPUT_ID=\"([^\"]*)\"");
                    string nk;
                    if (!idm.Success || !km.Success || !finalKey.TryGetValue(idm.Groups[1].Value, out nk)) return tag;
                    keyMap[km.Groups[1].Value] = nk;
                    return tag.Substring(0, km.Groups[1].Index) + nk + tag.Substring(km.Groups[1].Index + km.Groups[1].Length);
                });
                return Regex.Replace(g, "(<ARRANGEMENT\\s[^>]*\\buid=\")([^\"]*)(\")", am =>
                {
                    string nk;
                    return keyMap.TryGetValue(am.Groups[2].Value, out nk) ? am.Groups[1].Value + nk + am.Groups[3].Value : am.Value;
                });
            });

            byte[] body = enc.GetBytes(result);
            byte[] outBytes = new byte[bom.Length + body.Length];
            Buffer.BlockCopy(bom, 0, outBytes, 0, bom.Length);
            Buffer.BlockCopy(body, 0, outBytes, bom.Length, body.Length);

            // check: valid XML and keys as expected, otherwise the original file is kept
            var check = ReadMapping(outBytes, "");
            if (check.Count != outs.Count || check.Any(c => !string.Equals(c.Key, finalKey[c.OutputId], StringComparison.Ordinal)))
                throw new InvalidDataException("output rewrite failed (check failed): Mapping.xml left as it is in the backup");
            return outBytes;
        }

        /// <summary>
        /// Parses a command line specification "ID=value,ID=value" where value is the display number
        /// (1 = \\.\DISPLAY1), the short key (e.g. 0039), "none" or "keep".
        /// </summary>
        public static Dictionary<string, string> ParseSpec(string spec, List<DisplayOutput> here)
        {
            var d = new Dictionary<string, string>();
            foreach (var part in spec.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) throw new ArgumentException("Invalid assignment: " + part);
                string id = kv[0].Trim(), v = kv[1].Trim();
                if (v.Equals("none", StringComparison.OrdinalIgnoreCase)) d[id] = None;
                else if (v.Equals("keep", StringComparison.OrdinalIgnoreCase)) d[id] = Keep;
                else
                {
                    var t = here.FirstOrDefault(x => x.ShortKey == v) ?? here.FirstOrDefault(x => x.Number.ToString(CultureInfo.InvariantCulture) == v);
                    if (t == null) throw new ArgumentException("Output " + v + " not found on this PC (use /videomapper to list them).");
                    d[id] = t.Key;
                }
            }
            return d;
        }
    }
}
