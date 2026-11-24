#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Modio;
using Modio.API;
using Modio.Mods;
using UnityEditor;
using UnityEngine;

namespace DemiMod.ModioIntegration
{
    /// <summary>
    /// Finds the source prefab or scene for each of the creator's published mods.
    /// </summary>
    // A mod with an unknown type is blocked, never guessed, and a source only matches a mod of the same type.
    public static class DemiModSourceScanner
    {
        /// <summary>How reliable a source match is. Only Linked and Exact are selected automatically.</summary>
        public enum MatchConfidence
        {
            None = 0,   // no match, assign a source by hand
            Fuzzy = 1,  // names overlap, same type, not auto-selected
            Exact = 2,  // same normalized name, same type
            Linked = 3  // pairing the creator confirmed before (saved in DataHolder)
        }

        /// <summary>A project asset that could be the source of a mod.</summary>
        [Serializable]
        public class ModSourceCandidate
        {
            public string assetPath;
            public string guid;
            public string displayName;
            public string normalizedName;
            public DemiModBase.ModType modType;
            public bool isScene;
            public bool isAddressable;

            /// <summary>True for one of the SDK's starter scenes.</summary>
            public bool isTemplateScene;

            /// <summary>False when the asset has no Demigod mod component, so its modType means nothing.</summary>
            public bool typeRecognized = true;

            public override string ToString() => $"{modType}: {displayName} ({assetPath})";
        }

        /// <summary>A published mod and its matched source, serializable so it survives build target switches.</summary>
        [Serializable]
        public class ModConversionRow
        {
            /// <summary>The mod.io object. Not serialized, the fields below hold what the UI needs.</summary>
            [NonSerialized] public Mod mod;

            public long modId;
            public string modName;

            public DemiModBase.ModType modType;
            public bool typeKnown;          // false when there is no type tag or known name prefix

            /// <summary>True when the type came from the name prefix because no tag was set.</summary>
            public bool typeInferredFromName;

            /// <summary>Set when another mod in the same run resolved to this same source asset.</summary>
            public bool sourceSharedWithAnotherMod;

            public ModSourceCandidate source;
            public MatchConfidence confidence;

            public bool hasWindows;
            public bool hasAndroid;

            /// <summary>mod.io moderation state, for the All / Pending / Archived tabs.</summary>
            public ModLifecycle lifecycle = ModLifecycle.Unknown;

            /// <summary>False when the mod is hidden on mod.io (visible = 0).</summary>
            public bool isPublic = true;

            /// <summary>Platforms this row would build, in order. Empty = nothing to do.</summary>
            public List<string> missingPlatforms = new List<string>();

            /// <summary>Why this row can't be queued, or null if it can.</summary>
            public string blockReason;

            // Per-row UI state, kept on the row so it survives a reload.

            /// <summary>Ticked for conversion.</summary>
            public bool selected;

            /// <summary>Details foldout is open.</summary>
            public bool expanded;

            /// <summary>Creator explicitly accepted a non-fatal validation warning.</summary>
            public bool overridden;

            /// <summary>Validation result. Not serialized; null means not checked yet and it is re-checked before queuing.</summary>
            [NonSerialized] public List<DemiMod.EditorUI.DemiModIssue> issues;

            public bool Queueable => blockReason == null && source != null && missingPlatforms.Count > 0;

            /// <summary>True when the match is safe to tick by default.</summary>
            public bool AutoSelectable =>
                Queueable && (confidence == MatchConfidence.Linked || confidence == MatchConfidence.Exact);
        }

        /// <summary>Folders that never hold a creator's own mod source.</summary>
        static readonly string[] ExcludedPathFragments =
        {
            "/Plugins/", "/UMA/", "/TextMesh Pro/", "/XR/", "/XRI/", "/Samples/",
            "/RootMotion/", "/NuGet/", "/Editor/", "/BodyGuards/"
        };

        /// <summary>The SDK's starter scenes. Maps are often built inside them, so they are flagged, not skipped.</summary>
        static readonly string[] TemplateScenes =
        {
            "Assets/Scenes/Avatar Modding.unity",
            "Assets/Scenes/Enemy Modding.unity",
            "Assets/Scenes/Map Modding.unity",
            "Assets/Scenes/Weapon Modding.unity"
        };

        public static bool IsTemplateScene(string scenePath) => TemplateScenes.Contains(scenePath);

        static bool IsExcluded(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("Packages/")) return true;
            foreach (string frag in ExcludedPathFragments)
                if (path.IndexOf(frag, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>Gets a prefab's mod type from its components. WeaponMod is checked first.</summary>
        public static bool TryClassifyPrefab(GameObject root, out DemiModBase.ModType modType)
        {
            modType = default;
            if (root == null) return false;

            var names = new HashSet<string>();
            foreach (Component c in root.GetComponentsInChildren<Component>(true))
                if (c != null) names.Add(c.GetType().Name);

            if (names.Contains("WeaponMod")) { modType = DemiModBase.ModType.Weapon; return true; }
            if (names.Contains("PlayerAvatar")) { modType = DemiModBase.ModType.Avatar; return true; }
            if (names.Contains("EnemyComponentReference")) { modType = DemiModBase.ModType.Enemy; return true; }

            return false;
        }

        /// <summary>True if the scene file references SceneController, read as text so scenes don't have to be opened.</summary>
        public static bool SceneLooksLikeMapMod(string scenePath, string sceneControllerGuid)
        {
            if (string.IsNullOrEmpty(sceneControllerGuid)) return false;

            try
            {
                string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, scenePath);
                if (!File.Exists(full)) return false;
                return File.ReadAllText(full).Contains(sceneControllerGuid);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DemiModScanner] Could not read scene '{scenePath}': {e.Message}");
                return false;
            }
        }

        /// <summary>MonoScript GUID of SceneController, used as the map-scene marker.</summary>
        public static string FindSceneControllerGuid()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:MonoScript SceneController"))
            {
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
                if (ms != null && ms.GetClass() != null && ms.GetClass().Name == "SceneController")
                    return guid;
            }
            return null;
        }

        /// <summary>Every prefab and scene in the project that is set up as a Demigod mod, with its type.</summary>
        public static List<ModSourceCandidate> ScanProject()
        {
            var results = new List<ModSourceCandidate>();
            HashSet<string> addressablePaths = GetAddressablePaths();
            HashSet<string> retiring = GetRetiringExamplePaths();

            // Prefabs: avatar, enemy, weapon.
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsExcluded(path)) continue;
                if (retiring.Contains(path)) continue;

                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                if (!TryClassifyPrefab(go, out DemiModBase.ModType type)) continue;

                results.Add(new ModSourceCandidate
                {
                    assetPath = path,
                    guid = guid,
                    displayName = go.name,
                    normalizedName = Normalize(go.name),
                    modType = type,
                    isScene = false,
                    isAddressable = addressablePaths.Contains(path)
                });
            }

            // Scenes: maps.
            string scGuid = FindSceneControllerGuid();
            if (!string.IsNullOrEmpty(scGuid))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Scene"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.StartsWith("Packages/")) continue;
                    if (!SceneLooksLikeMapMod(path, scGuid)) continue;

                    string name = Path.GetFileNameWithoutExtension(path);
                    results.Add(new ModSourceCandidate
                    {
                        assetPath = path,
                        guid = guid,
                        displayName = name,
                        normalizedName = Normalize(name),
                        modType = DemiModBase.ModType.Map,
                        isScene = true,
                        isTemplateScene = IsTemplateScene(path),
                        isAddressable = addressablePaths.Contains(path)
                    });
                }
            }
            else
            {
                Debug.LogWarning("[DemiModScanner] SceneController script not found, so map mods can't be detected.");
            }

            return results;
        }

        /// <summary>
        /// Old copies of the example prefabs in Assets/MODS that also exist in Assets/DemiMod Examples, so they aren't listed twice.
        /// </summary>
        static HashSet<string> GetRetiringExamplePaths()
        {
            var set = new HashSet<string>();
            const string exampleRoot = "Assets/DemiMod Examples";
            if (!AssetDatabase.IsValidFolder(exampleRoot)) return set;

            foreach (string sub in new[] { "Avatars", "Enemies", "Weapons" })
            {
                string newFolder = exampleRoot + "/" + sub;
                string oldFolder = "Assets/MODS/" + sub;
                if (!AssetDatabase.IsValidFolder(newFolder) || !AssetDatabase.IsValidFolder(oldFolder)) continue;

                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { newFolder }))
                {
                    string name = Path.GetFileName(AssetDatabase.GUIDToAssetPath(guid));
                    string oldPath = oldFolder + "/" + name;
                    if (AssetDatabase.LoadAssetAtPath<GameObject>(oldPath) != null) set.Add(oldPath);
                }
            }
            return set;
        }

        static HashSet<string> GetAddressablePaths()
        {
            var set = new HashSet<string>();
            if (!UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.SettingsExists) return set;

            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) return set;

            foreach (var group in settings.groups)
            {
                if (group == null) continue;
                foreach (var entry in group.entries)
                    if (entry != null && !string.IsNullOrEmpty(entry.AssetPath)) set.Add(entry.AssetPath);
            }
            return set;
        }

        /// <summary>Gets a published mod's type. Returns false when it can't be told, and the caller should block it.</summary>
        public static bool TryGetModType(Mod mod, out DemiModBase.ModType modType) =>
            TryGetModType(mod, out modType, out _);

        /// <summary>Gets a mod's type from its mod.io tag, or from its name prefix like the game does.</summary>
        public static bool TryGetModType(Mod mod, out DemiModBase.ModType modType, out bool inferredFromName)
        {
            modType = default;
            inferredFromName = false;
            if (mod == null) return false;

            if (mod.Tags != null)
            {
                foreach (var tag in mod.Tags)
                {
                    switch (tag?.ApiName)
                    {
                        case "Player Avatar": modType = DemiModBase.ModType.Avatar; return true;
                        case "Map":           modType = DemiModBase.ModType.Map;    return true;
                        case "Enemy Avatar":  modType = DemiModBase.ModType.Enemy;  return true;
                        case "Weapon":        modType = DemiModBase.ModType.Weapon; return true;
                    }
                }
            }

            // No tag, so fall back to the name prefix the game uses.
            string name = mod.Name ?? "";
            if (name.StartsWith("Enemy Avatar", StringComparison.OrdinalIgnoreCase))
            { modType = DemiModBase.ModType.Enemy; inferredFromName = true; return true; }
            if (name.StartsWith("Player Avatar", StringComparison.OrdinalIgnoreCase))
            { modType = DemiModBase.ModType.Avatar; inferredFromName = true; return true; }
            if (name.StartsWith("Map", StringComparison.OrdinalIgnoreCase))
            { modType = DemiModBase.ModType.Map; inferredFromName = true; return true; }
            if (name.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase))
            { modType = DemiModBase.ModType.Weapon; inferredFromName = true; return true; }

            return false;
        }

        public static bool HasPlatform(Mod mod, ModioAPI.Platform platform) =>
            mod?.SupportedPlatforms != null && mod.SupportedPlatforms.Any(p => p.Platform == platform);

        /// <summary>mod.io moderation status, using the API's values.</summary>
        public enum ModLifecycle { Unknown = -1, Pending = 0, Accepted = 1, Archived = 3 }

        // Status and visibility aren't exposed by the Mod class, so they are read from the raw object by reflection.
        static readonly PropertyInfo LastModObjectProp =
            typeof(Mod).GetProperty("LastModObject", BindingFlags.Instance | BindingFlags.NonPublic);

        /// <summary>Reads a mod's moderation status and visibility, falling back to Unknown and public.</summary>
        public static void ReadLifecycle(Mod mod, out ModLifecycle status, out bool isPublic)
        {
            status = ModLifecycle.Unknown;
            isPublic = true;

            try
            {
                object raw = LastModObjectProp?.GetValue(mod);
                if (raw == null) return;

                // These fields are internal, so non-public bindings are needed.
                const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

                Type t = raw.GetType();
                object s = t.GetField("Status", Any)?.GetValue(raw) ?? t.GetProperty("Status", Any)?.GetValue(raw);
                object v = t.GetField("Visible", Any)?.GetValue(raw) ?? t.GetProperty("Visible", Any)?.GetValue(raw);

                if (s != null)
                {
                    long sv = Convert.ToInt64(s);
                    status = sv == 0 ? ModLifecycle.Pending
                           : sv == 1 ? ModLifecycle.Accepted
                           : sv == 3 ? ModLifecycle.Archived
                           : ModLifecycle.Unknown;
                }
                if (v != null) isPublic = Convert.ToInt64(v) != 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DemiModScanner] Could not read mod status/visibility: {e.Message}");
            }
        }

        /// <summary>Lowercases, keeps letters and digits, and drops a trailing "prefab" or "root" for name matching.</summary>
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";

            var sb = new StringBuilder(s.Length);
            foreach (char c in s.ToLowerInvariant())
                if (char.IsLetterOrDigit(c)) sb.Append(c);

            string n = sb.ToString();
            if (n.EndsWith("prefab") && n.Length > 6) n = n.Substring(0, n.Length - 6);
            if (n.EndsWith("root") && n.Length > 4) n = n.Substring(0, n.Length - 4);
            return n;
        }

        /// <summary>Builds one row per mod, including mods that can't be converted, so the reason is shown.</summary>
        public static List<ModConversionRow> BuildRows(
            IReadOnlyList<Mod> mods,
            List<ModSourceCandidate> candidates,
            DataHolder dataHolder,
            bool wantWindows = true,
            bool wantAndroid = true)
        {
            var rows = new List<ModConversionRow>();
            if (mods == null) return rows;

            // Index candidates by type so a source can never satisfy the wrong kind of mod.
            var byType = new Dictionary<DemiModBase.ModType, List<ModSourceCandidate>>();
            foreach (var c in candidates ?? new List<ModSourceCandidate>())
            {
                if (!byType.TryGetValue(c.modType, out var list))
                    byType[c.modType] = list = new List<ModSourceCandidate>();
                list.Add(c);
            }

            var byGuid = (candidates ?? new List<ModSourceCandidate>())
                .Where(c => !string.IsNullOrEmpty(c.guid))
                .GroupBy(c => c.guid)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (Mod mod in mods)
            {
                var row = new ModConversionRow
                {
                    mod = mod,
                    modId = (long)mod.Id,
                    modName = mod.Name ?? "(unnamed)",
                    hasWindows = HasPlatform(mod, ModioAPI.Platform.Windows),
                    hasAndroid = HasPlatform(mod, ModioAPI.Platform.Android)
                };

                ReadLifecycle(mod, out ModLifecycle lc, out bool pub);
                row.lifecycle = lc;
                row.isPublic = pub;

                if (wantWindows && !row.hasWindows) row.missingPlatforms.Add("Windows");
                if (wantAndroid && !row.hasAndroid) row.missingPlatforms.Add("Android");

                row.typeKnown = TryGetModType(mod, out DemiModBase.ModType t, out bool inferred);
                row.modType = t;
                row.typeInferredFromName = inferred;

                if (!row.typeKnown)
                {
                    // Never guess the type, a wrong build would land on a live mod.
                    row.blockReason = "Can't tell what kind of mod this is. It has no Demigod type tag on mod.io, and the " +
                                      "name doesn't start with Player Avatar / Map / Enemy Avatar / Weapon. " +
                                      "Set the tag on the mod.io website, then rescan.";
                    rows.Add(row);
                    continue;
                }

                ResolveSource(row, byType, byGuid, dataHolder);

                if (row.source == null)
                {
                    row.blockReason = $"No {row.modType} source found in this project for \"{row.modName}\". " +
                                      "Assign one on this row.";
                }
                else if (row.missingPlatforms.Count == 0)
                {
                    row.blockReason = "Already has every selected platform. Nothing to build.";
                }

                rows.Add(row);
            }

            // Flag mods that share one source. It can be fine, but it can also be a bad match.
            foreach (var g in rows.Where(r => r.source != null)
                                  .GroupBy(r => r.source.assetPath)
                                  .Where(g => g.Count() > 1))
            {
                foreach (var r in g) r.sourceSharedWithAnotherMod = true;
            }

            return rows;
        }

        /// <summary>True when this candidate is real and not an empty one left by deserialization.</summary>
        public static bool IsUsable(ModSourceCandidate c) =>
            c != null && !string.IsNullOrEmpty(c.assetPath) && !string.IsNullOrEmpty(c.guid);

        /// <summary>Fixes rows after a reload. Unity restores a null source as an empty object, so it is set back to null.</summary>
        public static void NormalizeAfterDeserialize(List<ModConversionRow> rows)
        {
            if (rows == null) return;

            foreach (ModConversionRow row in rows)
            {
                if (!IsUsable(row.source))
                {
                    row.source = null;
                    row.confidence = MatchConfidence.None;
                }

                if (row.missingPlatforms == null) row.missingPlatforms = new List<string>();
            }
        }

        /// <summary>Recomputes missing platforms and block reasons for existing rows without fetching from mod.io.</summary>
        public static void RecomputeGaps(List<ModConversionRow> rows, bool wantWindows, bool wantAndroid)
        {
            if (rows == null) return;

            foreach (ModConversionRow row in rows)
            {
                row.missingPlatforms.Clear();
                if (wantWindows && !row.hasWindows) row.missingPlatforms.Add("Windows");
                if (wantAndroid && !row.hasAndroid) row.missingPlatforms.Add("Android");

                if (!row.typeKnown) continue; // keeps its unknown-type reason

                if (row.source == null)
                    row.blockReason = $"No {row.modType} source found in this project for \"{row.modName}\". " +
                                      "Assign one on this row.";
                else if (row.missingPlatforms.Count == 0)
                    row.blockReason = "Already has every selected platform. Nothing to build.";
                else
                    row.blockReason = null;
            }
        }

        static void ResolveSource(
            ModConversionRow row,
            Dictionary<DemiModBase.ModType, List<ModSourceCandidate>> byType,
            Dictionary<string, ModSourceCandidate> byGuid,
            DataHolder dataHolder)
        {
            // 1. A pairing the creator confirmed before wins.
            string savedGuid = dataHolder != null ? dataHolder.GetSourceGuidForMod(row.modId) : null;
            if (!string.IsNullOrEmpty(savedGuid) && byGuid.TryGetValue(savedGuid, out var linked))
            {
                // Still check the type in case the asset changed.
                if (linked.modType == row.modType)
                {
                    row.source = linked;
                    row.confidence = MatchConfidence.Linked;
                    return;
                }
            }

            if (!byType.TryGetValue(row.modType, out var pool) || pool.Count == 0) return;

            string target = Normalize(row.modName);
            if (target.Length < 3) return;

            // 2. Exact normalized-name match, preferring an asset already in Addressables.
            var exact = pool.Where(c => c.normalizedName == target)
                            .OrderByDescending(c => c.isAddressable)
                            .ToList();
            if (exact.Count > 0)
            {
                row.source = exact[0];
                // Several exact matches is ambiguous, so don't auto-select.
                row.confidence = exact.Count == 1 ? MatchConfidence.Exact : MatchConfidence.Fuzzy;
                return;
            }

            // 3. Containment, closest length first. Never auto-selected.
            var fuzzy = pool
                .Where(c => c.normalizedName.Length >= 4 &&
                            (c.normalizedName.Contains(target) || target.Contains(c.normalizedName)))
                .OrderByDescending(c => c.isAddressable)
                .ThenBy(c => Math.Abs(c.normalizedName.Length - target.Length))
                .ToList();

            if (fuzzy.Count > 0)
            {
                row.source = fuzzy[0];
                row.confidence = MatchConfidence.Fuzzy;
            }
        }

        /// <summary>Checks a hand-assigned source before building. Only a wrong type is an error, the rest are warnings.</summary>
        public static List<DemiMod.EditorUI.DemiModIssue> ValidateSource(
            ModSourceCandidate source, DemiModBase.ModType expectedType)
        {
            var issues = new List<DemiMod.EditorUI.DemiModIssue>();

            if (source == null)
            {
                issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Error, "No source assigned."));
                return issues;
            }

            // Check this before the type compare, an unrecognized asset reports the default type.
            if (!source.typeRecognized)
            {
                issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Error,
                    $"'{source.displayName}' carries no Demigod mod component, so it cannot be built as " +
                    $"{Article(expectedType)} mod. Set it up in the {expectedType} exporter first " +
                    $"(it needs a {RequiredComponentName(expectedType)} component)."));
                return issues;
            }

            if (source.modType != expectedType)
            {
                issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Error,
                    $"This is {Article(source.modType)} source but the mod is {Article(expectedType)} mod. " +
                    (expectedType == DemiModBase.ModType.Map
                        ? "A Map mod needs a scene."
                        : $"It needs a prefab with the {RequiredComponentName(expectedType)} component.")));
                return issues; // nothing else matters if the type is wrong
            }

            if (source.isScene)
            {
                if (source.isTemplateScene)
                    issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Warning,
                        "This is the SDK's starter scene (Map Modding.unity). That is fine if you built " +
                        "your map inside it, but make sure it actually contains your map."));

                if (string.IsNullOrEmpty(FindSceneControllerGuid()) ||
                    !SceneLooksLikeMapMod(source.assetPath, FindSceneControllerGuid()))
                    issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Warning,
                        "No SceneController found in this scene. The game needs one to load the map. " +
                        "Run the Map exporter's Scene Setup step."));

                issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Info,
                    "Scenes are only checked shallowly here. Run the Map exporter's Preflight & Optimize " +
                    "step for the full texture / collider / NavMesh pass."));
            }
            else
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(source.assetPath);
                if (go == null)
                {
                    issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Error,
                        $"Could not load the prefab at '{source.assetPath}'."));
                    return issues;
                }

                issues.AddRange(DemiMod.EditorUI.DemiModValidator.Validate(go, GetModLabelSafe(expectedType)));
            }

            // Bundle names come from the asset name, so a very short one can collide.
            if (Normalize(source.displayName).Length < 3)
                issues.Add(Issue(DemiMod.EditorUI.DemiModSeverity.Warning,
                    "Very short asset name. Bundle names come from it and may collide with another mod."));

            return issues;
        }

        /// <summary>Returns "an Avatar", "a Weapon" and so on for messages.</summary>
        static string Article(DemiModBase.ModType type) =>
            (type == DemiModBase.ModType.Avatar || type == DemiModBase.ModType.Enemy ? "an " : "a ") + type;

        static string RequiredComponentName(DemiModBase.ModType type)
        {
            switch (type)
            {
                case DemiModBase.ModType.Avatar: return "PlayerAvatar";
                case DemiModBase.ModType.Weapon: return "WeaponMod";
                case DemiModBase.ModType.Enemy:  return "EnemyComponentReference";
                default: return "required";
            }
        }

        static string GetModLabelSafe(DemiModBase.ModType type)
        {
            try { return DemiModBase.GetModLabel(type); }
            catch { return ""; }
        }

        static DemiMod.EditorUI.DemiModIssue Issue(DemiMod.EditorUI.DemiModSeverity sev, string msg) =>
            new DemiMod.EditorUI.DemiModIssue { Severity = sev, Message = msg };

        /// <summary>True when nothing in the result blocks a build.</summary>
        public static bool HasBlockingIssue(List<DemiMod.EditorUI.DemiModIssue> issues) =>
            issues != null && issues.Any(i => i.Severity == DemiMod.EditorUI.DemiModSeverity.Error);

        /// <summary>Builds a candidate for an asset the creator dropped into a slot by hand.</summary>
        public static ModSourceCandidate CandidateFromAsset(UnityEngine.Object asset)
        {
            if (asset == null) return null;

            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) return null;

            string guid = AssetDatabase.AssetPathToGUID(path);

            // Map sources are scenes, which arrive as SceneAsset.
            if (asset is SceneAsset)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                return new ModSourceCandidate
                {
                    assetPath = path,
                    guid = guid,
                    displayName = name,
                    normalizedName = Normalize(name),
                    modType = DemiModBase.ModType.Map,
                    isScene = true,
                    isTemplateScene = IsTemplateScene(path)
                };
            }

            var go = asset as GameObject;
            if (go == null) return null;

            // Classify the dropped prefab. ValidateSource reports a type mismatch.
            bool recognized = TryClassifyPrefab(go, out DemiModBase.ModType type);

            return new ModSourceCandidate
            {
                assetPath = path,
                guid = guid,
                displayName = go.name,
                normalizedName = Normalize(go.name),
                modType = type,
                isScene = false,
                typeRecognized = recognized
            };
        }

        /// <summary>One-line summary of the rows for the log.</summary>
        public static string Summarize(List<ModConversionRow> rows)
        {
            if (rows == null || rows.Count == 0) return "No mods.";

            int queueable = rows.Count(r => r.Queueable);
            int auto = rows.Count(r => r.AutoSelectable);
            int untagged = rows.Count(r => !r.typeKnown);
            int noSource = rows.Count(r => r.typeKnown && r.source == null);
            int complete = rows.Count(r => r.typeKnown && r.source != null && r.missingPlatforms.Count == 0);

            return $"{rows.Count} mod(s): {queueable} convertible ({auto} auto-selected), " +
                   $"{complete} already complete, {noSource} missing a source, {untagged} untagged on mod.io.";
        }
    }
}
#endif
