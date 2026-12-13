using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace ArKaosBackup
{
    /// <summary>
    /// Backup and restore of HKEY_CURRENT_USER\Software\ArKaos (MediaMaster, VideoMapper,
    /// KlingNet... settings). GUID-named values under MediaMaster4/MediaMaster6 are
    /// activation/licence data tied to the machine: they are saved but, by default,
    /// restored only on the same machine.
    /// </summary>
    public static class RegistryIO
    {
        static readonly Regex GuidName = new Regex(@"^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$");
        static readonly Regex LicenceKey = new Regex(@"(^|\\)MediaMaster\d*$", RegexOptions.IgnoreCase);

        public static bool IsLicenceValue(string keyPath, string valueName)
        {
            return LicenceKey.IsMatch(keyPath ?? "") && GuidName.IsMatch(valueName ?? "");
        }

        public static XElement Export(EnvInfo env, out int keys, out int values)
        {
            keys = 0; values = 0;
            var root = new XElement("Registry", new XAttribute("hive", "HKCU"), new XAttribute("key", env.RegistryKey));
            using (var k = Registry.CurrentUser.OpenSubKey(env.RegistryKey))
            {
                if (k == null) { root.Add(new XAttribute("present", "false")); return root; }
                root.Add(new XAttribute("present", "true"));
                ExportKey(k, "", root, ref keys, ref values);
            }
            return root;
        }

        static void ExportKey(RegistryKey k, string path, XElement parent, ref int keys, ref int values)
        {
            keys++;
            var ke = new XElement("Key", new XAttribute("path", path));
            parent.Add(ke);
            foreach (string name in k.GetValueNames())
            {
                RegistryValueKind kind;
                try { kind = k.GetValueKind(name); } catch { kind = RegistryValueKind.Unknown; }
                object v = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var ve = new XElement("Value", new XAttribute("name", name), new XAttribute("kind", kind.ToString()));
                if (IsLicenceValue(path, name)) ve.Add(new XAttribute("licence", "true"));
                switch (kind)
                {
                    case RegistryValueKind.String:
                    case RegistryValueKind.ExpandString:
                        ve.Add(new XAttribute("data", (string)v ?? ""));
                        break;
                    case RegistryValueKind.DWord:
                        ve.Add(new XAttribute("data", Convert.ToInt32(v).ToString()));
                        break;
                    case RegistryValueKind.QWord:
                        ve.Add(new XAttribute("data", Convert.ToInt64(v).ToString()));
                        break;
                    case RegistryValueKind.MultiString:
                        foreach (string s in (string[])v ?? new string[0]) ve.Add(new XElement("S", s));
                        break;
                    default:
                        byte[] b = v as byte[];
                        ve.Add(new XAttribute("base64", b == null ? "" : Convert.ToBase64String(b)));
                        break;
                }
                ke.Add(ve);
                values++;
            }
            foreach (string sub in k.GetSubKeyNames())
            {
                using (var sk = k.OpenSubKey(sub))
                {
                    if (sk == null) continue;
                    ExportKey(sk, path.Length == 0 ? sub : path + "\\" + sub, parent, ref keys, ref values);
                }
            }
        }

        /// <summary>Writes the saved values to HKCU\&lt;env.RegistryKey&gt;, adapting paths.</summary>
        public static void Import(XElement reg, EnvInfo env, PathMapper mapper, bool includeLicence,
                                  Action<string> log, out int written, out int skippedLicence)
        {
            written = 0; skippedLicence = 0;
            if (reg == null || (string)reg.Attribute("present") != "true") { log("Registry: no data in the backup."); return; }
            foreach (var ke in reg.Elements("Key"))
            {
                string path = (string)ke.Attribute("path");
                string full = path.Length == 0 ? env.RegistryKey : env.RegistryKey + "\\" + path;
                using (var k = Registry.CurrentUser.CreateSubKey(full))
                {
                    foreach (var ve in ke.Elements("Value"))
                    {
                        string name = (string)ve.Attribute("name");
                        if ((string)ve.Attribute("licence") == "true" && !includeLicence) { skippedLicence++; continue; }
                        var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), (string)ve.Attribute("kind"));
                        switch (kind)
                        {
                            case RegistryValueKind.String:
                            case RegistryValueKind.ExpandString:
                                {
                                    string s = (string)ve.Attribute("data") ?? "";
                                    string m = mapper.MapPath(s);
                                    if (m != s) log("  registry " + path + "\\" + name + ": " + s + "  ->  " + m);
                                    k.SetValue(name, m, kind);
                                    break;
                                }
                            case RegistryValueKind.DWord:
                                k.SetValue(name, int.Parse((string)ve.Attribute("data")), kind);
                                break;
                            case RegistryValueKind.QWord:
                                k.SetValue(name, long.Parse((string)ve.Attribute("data")), kind);
                                break;
                            case RegistryValueKind.MultiString:
                                k.SetValue(name, ve.Elements("S").Select(x => mapper.MapPath(x.Value)).ToArray(), kind);
                                break;
                            case RegistryValueKind.Binary:
                                k.SetValue(name, Convert.FromBase64String((string)ve.Attribute("base64") ?? ""), kind);
                                break;
                            default:
                                k.SetValue(name, Convert.FromBase64String((string)ve.Attribute("base64") ?? ""), RegistryValueKind.None);
                                break;
                        }
                        written++;
                    }
                }
            }
        }

        /// <summary>All strings of the saved registry (to look for referenced external files).</summary>
        public static IEnumerable<string> Strings(XElement reg)
        {
            foreach (var ve in reg.Descendants("Value"))
            {
                var d = ve.Attribute("data");
                string kind = (string)ve.Attribute("kind");
                if (d != null && (kind == "String" || kind == "ExpandString")) yield return d.Value;
                foreach (var s in ve.Elements("S")) yield return s.Value;
            }
        }
    }
}
