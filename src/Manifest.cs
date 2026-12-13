using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace ArKaosBackup
{
    /// <summary>A file saved in the backup.</summary>
    public class FileRec
    {
        public string Root;     // library | documents | roaming | local
        public string Rel;      // path relative to the root, '\' separators
        public long Size;
        public long MtimeUtc;   // ticks UTC
        public string Sha256;
        public string Entry { get { return Util.ToEntryName(Root, Rel); } }
    }

    /// <summary>A media file NOT saved, listed so it can be checked/copied back.</summary>
    public class MediaRec
    {
        public string Root;
        public string Rel;
        public long Size;
        public long MtimeUtc;
    }

    /// <summary>A file outside the ArKaos folders, referenced by absolute path.</summary>
    public class ExternalRec
    {
        public int Id;
        public string Original;
        public string Entry;
        public long Size;
        public long MtimeUtc;
        public string Sha256;
        public string ReferencedBy;
    }

    public class RootRec
    {
        public string Id;
        public string Path;
        public string Description;
        public bool Included;
        public int Files;
        public long Bytes;
    }

    /// <summary>manifest.xml: describes the source, the content and the checks of the backup.</summary>
    public class Manifest
    {
        public const int FormatVersion = 1;

        public DateTime Created;
        public string Tool;
        public string Machine, User, UserProfile, Documents, Roaming, Local, LibraryDir;
        public List<string> LibraryPathsInPrefs = new List<string>();
        public List<string> MediaMasterInstalls = new List<string>();
        /// <summary>MediaMaster version that last opened the show (e.g. "6.1.1", from its log), or null.</summary>
        public string MediaMasterUsed;
        public List<RootRec> Roots = new List<RootRec>();
        public List<FileRec> Files = new List<FileRec>();
        public List<MediaRec> Media = new List<MediaRec>();
        public List<ExternalRec> External = new List<ExternalRec>();
        public List<string> MissingReferences = new List<string>();
        /// <summary>Folders deliberately left out: data of older MediaMaster versions (e.g. the MediaMaster 4 library).</summary>
        public List<string> LeftOut = new List<string>();
        public List<string> Errors = new List<string>();
        public bool HasRegistry;
        public int RegistryKeys, RegistryValues;
        /// <summary>Thumbnails in cache folders left out by version 1.1 (later versions always save them).</summary>
        public int CacheSkipped;
        /// <summary>True if the backup also contains the media files (full backup).</summary>
        public bool MediaIncluded;
        public long CacheSkippedBytes;

        public string ArKaosDocuments { get { return Path.Combine(Documents, "ArKaos"); } }

        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        static long L(XAttribute a) { return a == null ? 0 : long.Parse(a.Value, CultureInfo.InvariantCulture); }

        public XDocument ToXml()
        {
            var x = new XElement("ArKaosBackup",
                new XAttribute("format", FormatVersion),
                new XAttribute("created", Created.ToString("o")),
                new XAttribute("tool", Tool ?? ""),
                new XAttribute("mediaIncluded", MediaIncluded));
            x.Add(new XElement("Source",
                new XAttribute("machine", Machine ?? ""),
                new XAttribute("user", User ?? ""),
                new XAttribute("userProfile", UserProfile ?? ""),
                new XAttribute("documents", Documents ?? ""),
                new XAttribute("roaming", Roaming ?? ""),
                new XAttribute("local", Local ?? ""),
                new XAttribute("library", LibraryDir ?? "")));
            x.Add(new XElement("PrefsLibraryPaths", LibraryPathsInPrefs.Select(p => new XElement("Path", p))));
            x.Add(new XElement("MediaMasterInstalls", new XAttribute("used", MediaMasterUsed ?? ""), MediaMasterInstalls.Select(p => new XElement("Install", p))));
            x.Add(new XElement("Roots", Roots.Select(r => new XElement("Root",
                new XAttribute("id", r.Id), new XAttribute("path", r.Path ?? ""),
                new XAttribute("description", r.Description ?? ""),
                new XAttribute("included", r.Included), new XAttribute("files", r.Files), new XAttribute("bytes", I(r.Bytes))))));
            x.Add(new XElement("Registry", new XAttribute("included", HasRegistry),
                new XAttribute("keys", RegistryKeys), new XAttribute("values", RegistryValues)));
            x.Add(new XElement("Files", Files.Select(f => new XElement("F",
                new XAttribute("r", f.Root), new XAttribute("p", f.Rel), new XAttribute("s", I(f.Size)),
                new XAttribute("t", I(f.MtimeUtc)), new XAttribute("h", f.Sha256)))));
            x.Add(new XElement("CacheSkipped", new XAttribute("files", CacheSkipped), new XAttribute("bytes", I(CacheSkippedBytes))));
            x.Add(new XElement("Media", Media.Select(m => new XElement("M",
                new XAttribute("r", m.Root), new XAttribute("p", m.Rel), new XAttribute("s", I(m.Size)),
                new XAttribute("t", I(m.MtimeUtc))))));
            x.Add(new XElement("External", External.Select(e => new XElement("X",
                new XAttribute("id", e.Id), new XAttribute("orig", e.Original), new XAttribute("entry", e.Entry),
                new XAttribute("s", I(e.Size)), new XAttribute("t", I(e.MtimeUtc)), new XAttribute("h", e.Sha256),
                new XAttribute("ref", e.ReferencedBy ?? "")))));
            x.Add(new XElement("MissingReferences", MissingReferences.Select(p => new XElement("Path", p))));
            x.Add(new XElement("LeftOut", LeftOut.Select(p => new XElement("Path", p))));
            x.Add(new XElement("Errors", Errors.Select(p => new XElement("E", p))));
            return new XDocument(x);
        }

        public static Manifest FromXml(XDocument doc)
        {
            var x = doc.Root;
            if (x == null || x.Name != "ArKaosBackup") throw new InvalidDataException("invalid manifest.xml");
            int fmt = (int)x.Attribute("format");
            if (fmt > FormatVersion) throw new InvalidDataException("Backup created by a newer version of this program (format " + fmt + ")");
            var m = new Manifest();
            m.Created = DateTime.Parse((string)x.Attribute("created"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            m.Tool = (string)x.Attribute("tool");
            m.MediaIncluded = (bool?)x.Attribute("mediaIncluded") ?? false;
            var s = x.Element("Source");
            m.Machine = (string)s.Attribute("machine");
            m.User = (string)s.Attribute("user");
            m.UserProfile = (string)s.Attribute("userProfile");
            m.Documents = (string)s.Attribute("documents");
            m.Roaming = (string)s.Attribute("roaming");
            m.Local = (string)s.Attribute("local");
            m.LibraryDir = (string)s.Attribute("library");
            m.LibraryPathsInPrefs = x.Element("PrefsLibraryPaths").Elements("Path").Select(e => e.Value).ToList();
            m.MediaMasterInstalls = x.Element("MediaMasterInstalls").Elements("Install").Select(e => e.Value).ToList();
            m.MediaMasterUsed = (string)x.Element("MediaMasterInstalls").Attribute("used");
            if (string.IsNullOrEmpty(m.MediaMasterUsed)) m.MediaMasterUsed = null;
            m.Roots = x.Element("Roots").Elements("Root").Select(r => new RootRec
            {
                Id = (string)r.Attribute("id"),
                Path = (string)r.Attribute("path"),
                Description = (string)r.Attribute("description"),
                Included = (bool)r.Attribute("included"),
                Files = (int)r.Attribute("files"),
                Bytes = L(r.Attribute("bytes"))
            }).ToList();
            var reg = x.Element("Registry");
            m.HasRegistry = (bool)reg.Attribute("included");
            m.RegistryKeys = (int)reg.Attribute("keys");
            m.RegistryValues = (int)reg.Attribute("values");
            m.Files = x.Element("Files").Elements("F").Select(f => new FileRec
            {
                Root = (string)f.Attribute("r"),
                Rel = (string)f.Attribute("p"),
                Size = L(f.Attribute("s")),
                MtimeUtc = L(f.Attribute("t")),
                Sha256 = (string)f.Attribute("h")
            }).ToList();
            m.Media = x.Element("Media").Elements("M").Select(f => new MediaRec
            {
                Root = (string)f.Attribute("r"),
                Rel = (string)f.Attribute("p"),
                Size = L(f.Attribute("s")),
                MtimeUtc = L(f.Attribute("t"))
            }).ToList();
            m.External = x.Element("External").Elements("X").Select(e => new ExternalRec
            {
                Id = (int)e.Attribute("id"),
                Original = (string)e.Attribute("orig"),
                Entry = (string)e.Attribute("entry"),
                Size = L(e.Attribute("s")),
                MtimeUtc = L(e.Attribute("t")),
                Sha256 = (string)e.Attribute("h"),
                ReferencedBy = (string)e.Attribute("ref")
            }).ToList();
            var cs = x.Element("CacheSkipped");
            if (cs != null) { m.CacheSkipped = (int)cs.Attribute("files"); m.CacheSkippedBytes = L(cs.Attribute("bytes")); }
            m.MissingReferences = x.Element("MissingReferences").Elements("Path").Select(e => e.Value).ToList();
            var lo = x.Element("LeftOut");
            if (lo != null) m.LeftOut = lo.Elements("Path").Select(e => e.Value).ToList();
            m.Errors = x.Element("Errors").Elements("E").Select(e => e.Value).ToList();
            return m;
        }

        public RootRec Root(string id)
        {
            return Roots.FirstOrDefault(r => r.Id == id);
        }

        public string Summary()
        {
            var lines = new List<string>();
            lines.Add("Created:          " + Created.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss"));
            lines.Add("Machine/user:     " + Machine + " / " + User);
            lines.Add("Library:          " + LibraryDir);
            if (MediaMasterInstalls.Count > 0) lines.Add("MediaMaster:      " + string.Join("; ", MediaMasterInstalls));
            if (MediaMasterUsed != null) lines.Add("Show last opened with MediaMaster " + MediaMasterUsed);
            foreach (var r in Roots.Where(r => r.Included))
                lines.Add(string.Format("  {0,-10} {1,6} files {2,10}   {3}", r.Id, r.Files, Util.FormatSize(r.Bytes), r.Path));
            if (HasRegistry) lines.Add(string.Format("  {0,-10} {1,6} keys, {2} values", "registry", RegistryKeys, RegistryValues));
            if (External.Count > 0) lines.Add(string.Format("  {0,-10} {1,6} files", "external", External.Count));
            foreach (var p in LeftOut) lines.Add("Left out (older MediaMaster version, not used by the show): " + p);
            if (MediaIncluded)
                lines.Add(string.Format("FULL BACKUP: media files included ({0} files, {1})",
                    Files.Count(f => Util.IsMedia(f.Rel) && !Util.IsCacheMedia(f.Rel)),
                    Util.FormatSize(Files.Where(f => Util.IsMedia(f.Rel) && !Util.IsCacheMedia(f.Rel)).Sum(f => f.Size))));
            else
                lines.Add(string.Format("Media files NOT included: {0} files, {1}", Media.Count, Util.FormatSize(Media.Sum(m => m.Size))));
            foreach (var g in Media.GroupBy(m => Util.MediaKind(m.Rel)).OrderByDescending(g => g.Sum(m => m.Size)))
                lines.Add(string.Format("  {0,-17} {1,6} files {2,10}", g.Key, g.Count(), Util.FormatSize(g.Sum(m => m.Size))));
            int thumbs = Files.Count(f => Util.IsCacheMedia(f.Rel));
            if (thumbs > 0) lines.Add(string.Format("Cached thumbnails (channel previews) included: {0} files", thumbs));
            if (CacheSkipped > 0)
                lines.Add(string.Format("WARNING: cached thumbnails NOT included: {0} files, {1}. This backup was made by an older version: " +
                                        "MediaMaster does not regenerate them, so the channel previews stay empty. Copy the library's \"cache\" folder by hand.",
                                        CacheSkipped, Util.FormatSize(CacheSkippedBytes)));
            if (MissingReferences.Count > 0) lines.Add("References to files already missing on the source: " + MissingReferences.Count);
            if (Errors.Count > 0) lines.Add("WARNING: " + Errors.Count + " files not saved (see the backup log)");
            return string.Join(Environment.NewLine, lines);
        }
    }
}
