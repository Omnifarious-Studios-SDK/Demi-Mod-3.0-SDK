using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>
    /// Updates the SDK in a creator's project from a newer copy of the SDK (a downloaded release folder or zip).
    /// Only SDK files are touched:
    /// - an SDK file that is still as shipped is replaced with the new version,
    /// - a new SDK file is added, a file the new release no longer has is removed (if unchanged),
    /// - an SDK file the creator edited is kept, and the new version is saved next to the backup for comparison,
    /// - anything the creator made is never touched.
    /// Every replaced or removed file is backed up first, under DemiModUpdateBackups in the project folder.
    /// </summary>
    public static class DemiModSdkUpdater
    {

        static void SafeCopy(string from, string to, bool overwrite) => File.Copy(DemiModSdkManifest.IO(from), DemiModSdkManifest.IO(to), overwrite);
        static void SafeMove(string from, string to) => File.Move(DemiModSdkManifest.IO(from), DemiModSdkManifest.IO(to));
        static void SafeDelete(string path) => File.Delete(DemiModSdkManifest.IO(path));
        static bool SafeExists(string path) => File.Exists(DemiModSdkManifest.IO(path));
        static void SafeDir(string path) => Directory.CreateDirectory(DemiModSdkManifest.IO(path));

        public enum ActionKind { Add, Replace, Move, Remove, KeepEdited, KeepEditedRemoved, Conflict, UpToDate }

        public class Action
        {
            public ActionKind kind;
            public string path;      // project path in this project after the update
            public string fromPath;  // for Move: where the file is now
            public DemiModSdkManifest.Entry entry;
            public string note;
        }

        public class Plan
        {
            public string sourceRoot;
            public string projectRoot;
            public DemiModSdkManifest installed;
            public DemiModSdkManifest incoming;
            public List<Action> actions = new List<Action>();
            public List<string> packageChanges = new List<string>();
            public Dictionary<string, HashSet<string>> knownEarlier;

            public int Count(ActionKind k) => actions.Count(a => a.kind == k);
        }

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        public static Plan MakePlan(string sourceRoot, string projectRoot = null)
        {
            projectRoot = projectRoot ?? ProjectRoot;
            var incoming = DemiModSdkManifest.Load(sourceRoot);
            if (incoming == null) throw new Exception("No SDK file list found in " + sourceRoot + " (" + DemiModSdkManifest.ManifestPath + "). Is this an SDK folder?");
            var installed = DemiModSdkManifest.Load(projectRoot);
            var plan = new Plan { sourceRoot = sourceRoot, projectRoot = projectRoot, installed = installed, incoming = incoming };
            // Without an installed list (projects from before the updater existed) every earlier release counts as shipped.
            if (installed == null) plan.knownEarlier = DemiModSdkManifest.LoadKnownFiles(sourceRoot);

            // Where each GUID lives in this project right now (folders and files).
            var localByGuid = new Dictionary<string, string>();
            foreach (string meta in Directory.GetFiles(Path.Combine(projectRoot, "Assets"), "*.meta", SearchOption.AllDirectories))
            {
                string guid = DemiModSdkManifest.ReadGuid(meta);
                if (guid != null) localByGuid[guid] = DemiModSdkManifest.Rel(projectRoot, meta.Substring(0, meta.Length - 5));
            }

            foreach (var e in incoming.files)
            {
                string target = Path.Combine(projectRoot, e.path);
                string localPath = e.guid != null && localByGuid.TryGetValue(e.guid, out var lp) ? lp : null;
                if (e.folder)
                {
                    if (!Directory.Exists(target) && localPath == null) plan.actions.Add(new Action { kind = ActionKind.Add, path = e.path, entry = e });
                    continue;
                }

                // The SDK moved this file between releases, and the creator still has it at the old spot.
                if (localPath != null && !string.Equals(localPath, e.path, StringComparison.OrdinalIgnoreCase) && !SafeExists(target))
                {
                    plan.actions.Add(new Action { kind = ActionKind.Move, fromPath = localPath, path = e.path, entry = e });
                    AddContentAction(plan, e, Path.Combine(projectRoot, localPath));
                    continue;
                }

                if (!SafeExists(target))
                {
                    plan.actions.Add(new Action { kind = ActionKind.Add, path = e.path, entry = e });
                    continue;
                }

                string targetGuid = DemiModSdkManifest.ReadGuid(target + ".meta");
                if (targetGuid != null && e.guid != null && targetGuid != e.guid)
                {
                    plan.actions.Add(new Action { kind = ActionKind.Conflict, path = e.path, entry = e, note = "a different asset of yours uses this path; the SDK version was not installed" });
                    continue;
                }
                AddContentAction(plan, e, target);
            }

            if (installed != null)
            {
                foreach (var old in installed.files)
                {
                    if (old.folder || old.guid == null || incoming.FindByGuid(old.guid) != null) continue;
                    if (!localByGuid.TryGetValue(old.guid, out var lp)) continue;
                    string abs = Path.Combine(projectRoot, lp);
                    bool unchanged = DemiModSdkManifest.Hash(abs) == old.hash;
                    plan.actions.Add(new Action { kind = unchanged ? ActionKind.Remove : ActionKind.KeepEditedRemoved, path = lp, entry = old,
                        note = unchanged ? null : "no longer part of the SDK, kept because you changed it" });
                }
            }

            PlanPackages(plan);
            return plan;
        }

        static void AddContentAction(Plan plan, DemiModSdkManifest.Entry e, string currentAbs)
        {
            string h = DemiModSdkManifest.Hash(currentAbs);
            string mh = DemiModSdkManifest.Hash(currentAbs + ".meta");
            string path = e.path;
            if (h == e.hash && mh == e.metaHash)
            {
                plan.actions.Add(new Action { kind = ActionKind.UpToDate, path = path, entry = e });
                return;
            }
            var was = plan.installed?.FindByGuid(e.guid);
            // As shipped by the installed release (or identical content with only import settings different): replace.
            bool untouched = was != null
                ? h == was.hash && mh == was.metaHash
                : h == e.hash || (plan.knownEarlier != null && e.guid != null && plan.knownEarlier.TryGetValue(e.guid, out var hashes) && hashes.Contains(h));
            plan.actions.Add(untouched
                ? new Action { kind = ActionKind.Replace, path = path, entry = e }
                : new Action { kind = ActionKind.KeepEdited, path = path, entry = e, note = "you changed this SDK file; yours was kept" });
        }

        static void PlanPackages(Plan plan)
        {
            string mine = Path.Combine(plan.projectRoot, "Packages/manifest.json");
            var current = DemiModSdkManifest.ReadPackageVersions(mine).ToDictionary(p => p.name, p => p.version);
            var shippedBefore = plan.installed?.packages.ToDictionary(p => p.name, p => p.version) ?? new Dictionary<string, string>();
            foreach (var p in plan.incoming.packages)
            {
                current.TryGetValue(p.name, out var have);
                if (have == p.version) continue;
                bool userChose = have != null && shippedBefore.TryGetValue(p.name, out var was) && was != have;
                plan.packageChanges.Add(userChose
                    ? "kept your " + p.name + " " + have + " (SDK now uses " + p.version + ")"
                    : (have == null ? "add " : "update ") + p.name + " " + (have != null ? have + " -> " : "") + p.version);
            }
        }

        public static string Apply(Plan plan)
        {
            // Check the whole download first, so an incomplete one never leaves the project half updated.
            var missing = plan.actions
                .Where(a => (a.kind == ActionKind.Add || a.kind == ActionKind.Replace || a.kind == ActionKind.KeepEdited) && !a.entry.folder)
                .Where(a => !SafeExists(Path.Combine(plan.sourceRoot, a.entry.path)))
                .Select(a => a.entry.path).ToList();
            if (missing.Count > 0)
                throw new Exception("The downloaded SDK is incomplete (" + missing.Count + " files missing, for example " + missing[0]
                    + "). Nothing was changed. Download the release again.");

            string backup = Path.Combine(plan.projectRoot, "DemiModUpdateBackups", DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_" + plan.incoming.version);
            int done = 0;
            foreach (var a in plan.actions)
            {
                string dst = Path.Combine(plan.projectRoot, a.path);
                string src = Path.Combine(plan.sourceRoot, a.entry?.path ?? a.path);
                switch (a.kind)
                {
                    case ActionKind.Move:
                        SafeDir(Path.GetDirectoryName(dst));
                        SafeMove(Path.Combine(plan.projectRoot, a.fromPath), dst);
                        SafeMove(Path.Combine(plan.projectRoot, a.fromPath) + ".meta", dst + ".meta");
                        done++;
                        break;
                    case ActionKind.Add:
                        if (a.entry.folder)
                        {
                            Directory.CreateDirectory(dst);
                            CopyIfExists(src + ".meta", dst + ".meta");
                        }
                        else CopyWithMeta(src, dst);
                        done++;
                        break;
                    case ActionKind.Replace:
                        BackUp(plan.projectRoot, a.path, backup);
                        CopyWithMeta(src, dst);
                        done++;
                        break;
                    case ActionKind.Remove:
                        BackUp(plan.projectRoot, a.path, backup);
                        SafeDelete(dst);
                        if (SafeExists(dst + ".meta")) SafeDelete(dst + ".meta");
                        done++;
                        break;
                    case ActionKind.KeepEdited:
                        // The creator's version stays; the new SDK version is saved for comparison.
                        string side = Path.Combine(backup, "new SDK versions of files you changed", a.path);
                        SafeDir(Path.GetDirectoryName(side));
                        SafeCopy(src, side, true);
                        break;
                }
            }

            MergePackages(plan);
            CopyWithMeta(Path.Combine(plan.sourceRoot, DemiModSdkManifest.ManifestPath), Path.Combine(plan.projectRoot, DemiModSdkManifest.ManifestPath));
            string legacy = Path.Combine(plan.sourceRoot, DemiModSdkManifest.LegacyListPath);
            if (SafeExists(legacy)) CopyWithMeta(legacy, Path.Combine(plan.projectRoot, DemiModSdkManifest.LegacyListPath));
            File.WriteAllLines(Path.Combine(Directory.CreateDirectory(backup).FullName, "update-report.txt"), Describe(plan));
            return backup + " (" + done + " files changed)";
        }

        static void MergePackages(Plan plan)
        {
            string mine = Path.Combine(plan.projectRoot, "Packages/manifest.json");
            if (!SafeExists(mine)) return;
            var root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(mine));
            var deps = root["dependencies"] as Newtonsoft.Json.Linq.JObject;
            if (deps == null) return;
            var shippedBefore = plan.installed?.packages.ToDictionary(p => p.name, p => p.version) ?? new Dictionary<string, string>();
            bool changed = false;
            foreach (var p in plan.incoming.packages)
            {
                string have = (string)deps[p.name];
                if (have == p.version) continue;
                if (have != null && shippedBefore.TryGetValue(p.name, out var was) && was != have) continue; // the creator's choice
                deps[p.name] = p.version;
                changed = true;
            }
            if (changed) File.WriteAllText(mine, root.ToString(Newtonsoft.Json.Formatting.Indented));
        }

        static void CopyWithMeta(string src, string dst)
        {
            SafeDir(Path.GetDirectoryName(dst));
            SafeCopy(src, dst, true);
            CopyIfExists(src + ".meta", dst + ".meta");
        }

        static void CopyIfExists(string src, string dst)
        {
            if (SafeExists(src)) SafeCopy(src, dst, true);
        }

        static void BackUp(string projectRoot, string rel, string backupRoot)
        {
            string from = Path.Combine(projectRoot, rel);
            if (!SafeExists(from)) return;
            string to = Path.Combine(backupRoot, rel);
            SafeDir(Path.GetDirectoryName(to));
            SafeCopy(from, to, true);
            if (SafeExists(from + ".meta")) SafeCopy(from + ".meta", to + ".meta", true);
        }

        public static List<string> Describe(Plan plan)
        {
            var lines = new List<string>
            {
                "SDK update " + (plan.installed != null ? plan.installed.version : "(unknown version)") + " -> " + plan.incoming.version,
                "added " + plan.Count(ActionKind.Add) + ", updated " + plan.Count(ActionKind.Replace) + ", moved " + plan.Count(ActionKind.Move)
                    + ", removed " + plan.Count(ActionKind.Remove) + ", already current " + plan.Count(ActionKind.UpToDate)
                    + ", kept because you changed them " + (plan.Count(ActionKind.KeepEdited) + plan.Count(ActionKind.KeepEditedRemoved))
                    + ", skipped (path used by your asset) " + plan.Count(ActionKind.Conflict),
            };
            foreach (var a in plan.actions.Where(x => x.kind == ActionKind.KeepEdited || x.kind == ActionKind.KeepEditedRemoved || x.kind == ActionKind.Conflict))
                lines.Add("  " + a.path + ": " + a.note);
            foreach (string p in plan.packageChanges) lines.Add("  package: " + p);
            return lines;
        }

        // Unzips a downloaded release into Temp and returns the SDK root (the folder holding Assets). GitHub wraps a
        // release zip in one long top folder (repository name plus commit id); it is dropped while extracting, which
        // keeps deep SDK paths under the Windows path length limit.
        public static string ExtractZip(string zipFile)
        {
            string dest = Path.Combine(ProjectRoot, "Temp", "DemiModSdkUpdate");
            if (Directory.Exists(DemiModSdkManifest.IO(dest))) Directory.Delete(DemiModSdkManifest.IO(dest), true);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(zipFile))
            {
                string wrapper = null;
                var first = zip.Entries.FirstOrDefault(e => e.FullName.Length > 0);
                if (first != null && !first.FullName.StartsWith("Assets/"))
                {
                    int slash = first.FullName.IndexOf('/');
                    string candidate = slash > 0 ? first.FullName.Substring(0, slash + 1) : null;
                    if (candidate != null && zip.Entries.All(e => e.FullName.StartsWith(candidate))) wrapper = candidate;
                }
                foreach (var entry in zip.Entries)
                {
                    string rel = wrapper != null ? entry.FullName.Substring(wrapper.Length) : entry.FullName;
                    if (rel.Length == 0) continue;
                    string target = Path.Combine(dest, rel);
                    if (rel.EndsWith("/"))
                    {
                        SafeDir(target);
                        continue;
                    }
                    SafeDir(Path.GetDirectoryName(target));
                    using (var input = entry.Open())
                    using (var output = File.Create(DemiModSdkManifest.IO(target)))
                    {
                        input.CopyTo(output);
                    }
                }
            }
            if (Directory.Exists(Path.Combine(dest, "Assets"))) return dest;
            throw new Exception("The zip does not contain an SDK project (no Assets folder found).");
        }

        public static void RefreshAfterApply()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            UnityEditor.PackageManager.Client.Resolve();
        }
    }
}
