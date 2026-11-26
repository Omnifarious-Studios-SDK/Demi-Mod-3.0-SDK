using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>
    /// The list of every file that belongs to one SDK release: project path, asset GUID and a content hash for the
    /// file and its .meta. The updater uses it to tell SDK files from the creator's own work, and to know whether an
    /// SDK file is still as shipped (safe to replace) or was edited (kept).
    /// </summary>
    [Serializable]
    public class DemiModSdkManifest
    {
        public const string ManifestPath = "Assets/Editor/DemiMod/Update/sdk-manifest.json";
        public const string LegacyListPath = "Assets/Editor/DemiMod/Update/sdk-previous-files.txt";

        [Serializable]
        public class Entry
        {
            public string path;
            public string guid;
            public string hash;
            public string metaHash;
            public bool folder;
        }

        [Serializable]
        public class PackageVersion
        {
            public string name;
            public string version;
        }

        public string version;
        public string created;
        public List<Entry> files = new List<Entry>();
        public List<PackageVersion> packages = new List<PackageVersion>();

        Dictionary<string, Entry> _byGuid;
        Dictionary<string, Entry> _byPath;

        public Entry FindByGuid(string guid)
        {
            if (_byGuid == null) Index();
            return guid != null && _byGuid.TryGetValue(guid, out var e) ? e : null;
        }

        public Entry FindByPath(string path)
        {
            if (_byPath == null) Index();
            return path != null && _byPath.TryGetValue(path, out var e) ? e : null;
        }

        void Index()
        {
            _byGuid = new Dictionary<string, Entry>();
            _byPath = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in files)
            {
                if (!string.IsNullOrEmpty(e.guid)) _byGuid[e.guid] = e;
                _byPath[e.path] = e;
            }
        }

        public static DemiModSdkManifest Load(string projectRoot)
        {
            string file = Path.Combine(projectRoot, ManifestPath);
            if (!File.Exists(file)) return null;
            return JsonUtility.FromJson<DemiModSdkManifest>(File.ReadAllText(file));
        }

        // Builds the manifest for an SDK folder (the release repo) and writes it into that folder. Covers everything
        // under Assets and the embedded packages under Packages. Run before every release.
        public static DemiModSdkManifest Generate(string sdkRoot, string version)
        {
            var m = new DemiModSdkManifest { version = version, created = DateTime.UtcNow.ToString("yyyy-MM-dd") };
            AddTree(m, sdkRoot, "Assets");
            foreach (string dir in Directory.GetDirectories(Path.Combine(sdkRoot, "Packages")))
            {
                AddTree(m, sdkRoot, "Packages/" + Path.GetFileName(dir));
            }
            m.files.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            m.packages = ReadPackageVersions(Path.Combine(sdkRoot, "Packages/manifest.json"));
            string target = Path.Combine(sdkRoot, ManifestPath);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllText(target, JsonUtility.ToJson(m, true));
            return m;
        }

        static void AddTree(DemiModSdkManifest m, string root, string relDir)
        {
            string abs = Path.Combine(root, relDir);
            if (!Directory.Exists(abs)) return;
            foreach (string dir in Directory.GetDirectories(abs, "*", SearchOption.AllDirectories))
            {
                string rel = Rel(root, dir);
                if (IsIgnored(rel)) continue;
                m.files.Add(new Entry { path = rel, guid = ReadGuid(dir + ".meta"), folder = true, metaHash = Hash(dir + ".meta") });
            }
            foreach (string file in Directory.GetFiles(abs, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string rel = Rel(root, file);
                if (IsIgnored(rel) || rel == ManifestPath) continue;
                m.files.Add(new Entry { path = rel, guid = ReadGuid(file + ".meta"), hash = Hash(file), metaHash = Hash(file + ".meta") });
            }
        }

        static bool IsIgnored(string rel)
        {
            string name = Path.GetFileName(rel);
            return name.StartsWith(".") || name.EndsWith("~") || name == "Thumbs.db";
        }

        public static string Rel(string root, string abs)
        {
            string r = Path.GetFullPath(abs).Substring(Path.GetFullPath(root).TrimEnd('\\', '/').Length + 1);
            return r.Replace('\\', '/');
        }

        // Windows refuses paths over 260 characters unless they carry the long-path prefix; some asset packs have file
        // names long enough to hit it.
        const string LongPathPrefix = @"\\?\";

        public static string IO(string path)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor || path.Length < 240 || path.StartsWith(LongPathPrefix)) return path;
            return LongPathPrefix + Path.GetFullPath(path).Replace('/', Path.DirectorySeparatorChar);
        }

        public static string ReadGuid(string metaFile)
        {
            metaFile = IO(metaFile);
            if (!File.Exists(metaFile)) return null;
            using (var reader = new StreamReader(metaFile))
            {
                for (int i = 0; i < 4; i++)
                {
                    string line = reader.ReadLine();
                    if (line == null) break;
                    if (line.StartsWith("guid: ")) return line.Substring(6).Trim();
                }
            }
            return null;
        }

        // MD5 of the file. Text files are hashed with carriage returns removed, so a checkout with different line
        // endings (Git on Windows) still matches the release.
        public static string Hash(string file)
        {
            file = IO(file);
            if (!File.Exists(file)) return null;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(file); }
            catch (IOException) { return null; }
            if (LooksLikeText(bytes))
            {
                var clean = new List<byte>(bytes.Length);
                foreach (byte b in bytes) if (b != (byte)'\r') clean.Add(b);
                bytes = clean.ToArray();
            }
            using (var md5 = MD5.Create())
            {
                var sb = new StringBuilder(32);
                foreach (byte b in md5.ComputeHash(bytes)) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        static bool LooksLikeText(byte[] bytes)
        {
            int n = Math.Min(bytes.Length, 8000);
            for (int i = 0; i < n; i++) if (bytes[i] == 0) return false;
            return true;
        }

        public static List<PackageVersion> ReadPackageVersions(string manifestJson)
        {
            var list = new List<PackageVersion>();
            if (!File.Exists(manifestJson)) return list;
            var root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(manifestJson));
            if (root["dependencies"] is Newtonsoft.Json.Linq.JObject deps)
            {
                foreach (var p in deps.Properties()) list.Add(new PackageVersion { name = p.Name, version = (string)p.Value });
            }
            return list;
        }

        // Known files of earlier SDK releases, one "guid<TAB>hash<TAB>path" per line. Lets the importer recognise SDK
        // files in projects made with an older SDK, including copies that were edited.
        public static Dictionary<string, HashSet<string>> LoadKnownFiles(string projectRoot)
        {
            var known = new Dictionary<string, HashSet<string>>();
            string legacy = Path.Combine(projectRoot, LegacyListPath);
            if (File.Exists(legacy))
            {
                foreach (string line in File.ReadAllLines(legacy))
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length < 2 || parts[0].Length == 0) continue;
                    AddKnown(known, parts[0], parts[1]);
                }
            }
            var current = Load(projectRoot);
            if (current != null)
            {
                foreach (var e in current.files) if (!string.IsNullOrEmpty(e.guid)) AddKnown(known, e.guid, e.hash);
            }
            return known;
        }

        static void AddKnown(Dictionary<string, HashSet<string>> known, string guid, string hash)
        {
            if (!known.TryGetValue(guid, out var set)) known[guid] = set = new HashSet<string>();
            if (!string.IsNullOrEmpty(hash)) set.Add(hash);
        }

        // Adds every file of an older SDK copy (a folder, or a checkout of an earlier release) to the list of known
        // files. Run once per older release when preparing a new one.
        public static int AppendToKnownFiles(string sdkRoot, string olderSdkRoot)
        {
            string legacy = Path.Combine(sdkRoot, LegacyListPath);
            var lines = new HashSet<string>(File.Exists(legacy) ? File.ReadAllLines(legacy) : new string[0]);
            int before = lines.Count;
            var older = new DemiModSdkManifest();
            AddTree(older, olderSdkRoot, "Assets");
            foreach (var e in older.files)
            {
                if (e.folder || string.IsNullOrEmpty(e.guid)) continue;
                lines.Add(e.guid + "\t" + e.hash + "\t" + e.path);
            }
            var sorted = new List<string>(lines);
            sorted.Sort(StringComparer.Ordinal);
            File.WriteAllLines(legacy, sorted);
            return sorted.Count - before;
        }
    }
}
