#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DemiMod.EditorUI;
using Modio;
using Modio.API;
using Modio.Mods;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace DemiMod.ModioIntegration
{
    /// <summary>
    /// Adds Quest (Android) builds to mods you already published, queuing one build and upload per mod.
    /// </summary>
    public class DemiModBulkQuestWindow : EditorWindow
    {
        readonly List<Mod> _mods = new List<Mod>();
        bool[] _include = Array.Empty<bool>();
        GameObject[] _sources = Array.Empty<GameObject>();

        string _version = "1.0.0";
        string _changelog = "Added Quest (Android) support.";
        bool _loading;
        string _status = "";
        Vector2 _scroll;

        // Reload the mod list when the queued builds finish so the Quest badges update.
        bool _autoRefresh = true;
        bool _watchingQueue;
        bool _sawPending;

        bool _dryRun;          // build only, skip the mod.io upload
        string _search = "";   // filters the visible mod rows

        [MenuItem("Project Demigod/Bulk Add Quest Builds")]
        public static void ShowWindow() => GetWindow<DemiModBulkQuestWindow>("Bulk Quest");

        void OnEnable() => EditorApplication.update += OnEditorUpdate;
        void OnDisable() => EditorApplication.update -= OnEditorUpdate;

        void OnEditorUpdate()
        {
            Repaint();

            if (!_watchingQueue) return;

            int pending = Pipeline.DemiModBuildPipeline.PendingJobCount;
            if (pending > 0) { _sawPending = true; return; }

            // The queue had work and is now empty, so the batch is done.
            if (!_sawPending) return;
            _watchingQueue = false;
            _sawPending = false;

            if (_autoRefresh && !_loading && DemiModioService.IsAuthenticated)
            {
                _status = "All queued Quest builds finished. Refreshing your mod list…";
                LoadMods();
            }
        }

        void OnGUI()
        {
            DemiModEditorUI.Header("Bulk Add Quest", "Add Android builds to your existing mods in one pass", DemiModEditorUI.QuestIcon);

            if (!DemiModioService.IsAuthenticated)
            {
                DemiModEditorUI.StatusBar(false, "Not signed in. Open the mod.io window to sign in first.");
                if (DemiModEditorUI.Button("Open mod.io Window", DemiModEditorUI.AvatarIcon, 22))
                    DemiModioUploadWindow.ShowWindow();
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button(_loading ? "Loading…" : "Load My Mods", DemiModEditorUI.BrowseIcon, 24))
                    LoadMods();
                GUILayout.FlexibleSpace();
                if (_mods.Count > 0)
                {
                    if (GUILayout.Button("Missing Quest", GUILayout.Width(110))) SelectMissingQuest();
                    if (GUILayout.Button("All", GUILayout.Width(50))) SetAll(true);
                    if (GUILayout.Button("None", GUILayout.Width(60))) SetAll(false);
                }
            }

            DemiModBase.AddLineAndSpace();

            if (_mods.Count == 0)
            {
                EditorGUILayout.HelpBox("Load your mods, assign each one's source prefab, then queue the Quest builds.", MessageType.Info);
                DrawStatus();
                return;
            }

            // Auto-match, search and bulk drop, so you don't have to assign every prefab by hand.
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Auto-match empty", GUILayout.Height(22))) AutoMatchSources(onlyEmpty: true);
                if (GUILayout.Button("Re-match all", GUILayout.Height(22))) AutoMatchSources(onlyEmpty: false);
                GUILayout.Space(8);
                GUILayout.Label("Search", GUILayout.Width(46));
                _search = EditorGUILayout.TextField(_search);
                if (GUILayout.Button("✕", GUILayout.Width(22))) _search = "";
            }

            DrawDropAllBox();
            GUILayout.Space(2);

            EditorGUIUtility.labelWidth = 60;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            int shown = 0;
            for (int i = 0; i < _mods.Count; i++)
            {
                if (!MatchesSearch(_mods[i])) continue;
                DrawModRow(i);
                shown++;
            }
            if (shown == 0)
                EditorGUILayout.HelpBox($"No mods match \"{_search}\".", MessageType.None);
            EditorGUILayout.EndScrollView();

            DemiModBase.AddLineAndSpace();
            _version = EditorGUILayout.TextField("Version", _version);
            EditorGUILayout.LabelField("Changelog");
            _changelog = EditorGUILayout.TextArea(_changelog, GUILayout.Height(34));

            GUILayout.Space(6);
            _autoRefresh = EditorGUILayout.ToggleLeft("Auto-refresh my mod list when the queue finishes", _autoRefresh);
            _dryRun = EditorGUILayout.ToggleLeft("Dry run: build only, skip the mod.io upload", _dryRun);

            int ready = CountQueueable();
            string verb = _dryRun ? "Build (dry run)" : "Queue Quest Builds";
            using (new EditorGUI.DisabledScope(ready == 0))
                if (DemiModEditorUI.AccentButton($"{verb} for {ready} mod(s)", DemiModEditorUI.QuestIcon, 32))
                    QueueSelected();

            int pendingNow = Pipeline.DemiModBuildPipeline.PendingJobCount;
            string queueLine = _watchingQueue
                ? $"Pipeline queue: {pendingNow} pending. The list will refresh when done."
                : $"Pipeline queue: {pendingNow} pending. Watch the Console for [DemiModPipeline].";
            EditorGUILayout.LabelField(" ", queueLine, EditorStyles.miniLabel);
            DrawStatus();
        }

        void DrawModRow(int i)
        {
            Mod m = _mods[i];
            bool isMap = ModTypeOf(m) == DemiModBase.ModType.Map;

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(isMap))
                    _include[i] = EditorGUILayout.Toggle(_include[i] && !isMap, GUILayout.Width(18));

                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField($"{m.Name}  (id {(long)m.Id})", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(PlatformSummary(m), EditorStyles.miniLabel);
                    if (isMap)
                        EditorGUILayout.LabelField("Map: build it from the Map exporter (needs a scene, not a prefab).", EditorStyles.miniLabel);
                    else
                        _sources[i] = (GameObject)EditorGUILayout.ObjectField("Source", _sources[i], typeof(GameObject), false);
                }
            }
        }

        void DrawStatus()
        {
            if (!string.IsNullOrEmpty(_status))
                EditorGUILayout.HelpBox(_status, MessageType.Info);
        }

        async void LoadMods()
        {
            _loading = true;
            _status = "Loading your mods…";

            (Error error, IReadOnlyList<Mod> mods) = await DemiModioService.GetMyModsAsync();

            _loading = false;
            if (error)
            {
                _status = $"Couldn't load your mods: {error}";
                return;
            }

            _mods.Clear();
            _mods.AddRange(mods);
            _include = new bool[_mods.Count];
            _sources = new GameObject[_mods.Count];

            // Guess each source prefab from the mod name and pre-select mods that still need a Quest build.
            int alreadyQuest = 0;
            for (int i = 0; i < _mods.Count; i++)
            {
                _sources[i] = FindPrefabByName(_mods[i].Name);
                bool isMap = ModTypeOf(_mods[i]) == DemiModBase.ModType.Map;
                bool hasQuest = HasQuestBuild(_mods[i]);
                if (hasQuest) alreadyQuest++;
                _include[i] = !isMap && !hasQuest;
            }

            int candidates = _mods.Count(m => ModTypeOf(m) != DemiModBase.ModType.Map && !HasQuestBuild(m));
            _status = $"Loaded {_mods.Count} mod(s). {alreadyQuest} already have Quest, {candidates} still need it (pre-selected). " +
                      "Assign any missing source prefabs, then queue.";
        }

        void SetAll(bool on)
        {
            for (int i = 0; i < _include.Length; i++)
                _include[i] = on && ModTypeOf(_mods[i]) != DemiModBase.ModType.Map;
        }

        void SelectMissingQuest()
        {
            for (int i = 0; i < _include.Length; i++)
                _include[i] = ModTypeOf(_mods[i]) != DemiModBase.ModType.Map && !HasQuestBuild(_mods[i]);
        }

        bool MatchesSearch(Mod m) =>
            string.IsNullOrWhiteSpace(_search) ||
            (m.Name ?? "").IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;

        void DrawDropAllBox()
        {
            Rect rect = GUILayoutUtility.GetRect(0, 40, GUILayout.ExpandWidth(true));
            GUI.Box(rect, "⬇  Drag your finished mod prefabs here to match them to mods by name", EditorStyles.helpBox);

            Event e = Event.current;
            if (!rect.Contains(e.mousePosition)) return;

            if (e.type == EventType.DragUpdated)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                e.Use();
            }
            else if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                AssignDropped(DragAndDrop.objectReferences.OfType<GameObject>().ToList());
                e.Use();
            }
        }

        void AssignDropped(List<GameObject> prefabs)
        {
            if (prefabs.Count == 0) return;

            int matched = 0;
            var unmatched = new List<string>();
            foreach (GameObject p in prefabs)
            {
                int idx = BestModIndexFor(Norm(p.name));
                if (idx >= 0) { _sources[idx] = p; matched++; }
                else unmatched.Add(p.name);
            }

            _status = $"Assigned {matched} prefab(s) by name." +
                      (unmatched.Count > 0
                          ? $" No mod matched: {string.Join(", ", unmatched.Take(6))}{(unmatched.Count > 6 ? "…" : "")}"
                          : "");
        }

        void AutoMatchSources(bool onlyEmpty)
        {
            List<(GameObject go, string norm, bool addr)> index = BuildSourceIndex();

            int matched = 0;
            for (int i = 0; i < _mods.Count; i++)
            {
                if (ModTypeOf(_mods[i]) == DemiModBase.ModType.Map) continue;
                if (onlyEmpty && _sources[i] != null) continue;

                GameObject go = BestSourceMatch(_mods[i].Name, index);
                if (go != null) { _sources[i] = go; matched++; }
            }

            _status = $"Auto-matched {matched} source prefab(s) from {index.Count} candidate prefab(s) in the project.";
        }

        /// <summary>Best mod row for a dropped prefab's normalized name (exact, then containment).</summary>
        int BestModIndexFor(string normName)
        {
            if (normName.Length < 3) return -1;

            int best = -1, bestScore = int.MaxValue;
            for (int i = 0; i < _mods.Count; i++)
            {
                if (ModTypeOf(_mods[i]) == DemiModBase.ModType.Map) continue;

                string mn = Norm(_mods[i].Name);
                if (mn == normName) return i;
                if (mn.Length >= 4 && (mn.Contains(normName) || normName.Contains(mn)))
                {
                    int score = Math.Abs(mn.Length - normName.Length);
                    if (score < bestScore) { bestScore = score; best = i; }
                }
            }
            return best;
        }

        /// <summary>Best project prefab for a mod name. Prefers prefabs already in Addressables groups.</summary>
        static GameObject BestSourceMatch(string modName, List<(GameObject go, string norm, bool addr)> index)
        {
            string target = Norm(modName);
            if (target.Length < 3) return null;

            var exact = index.Where(e => e.norm == target)
                             .OrderByDescending(e => e.addr).ToList();
            if (exact.Count > 0) return exact[0].go;

            var contains = index
                .Where(e => e.norm.Length >= 4 && (e.norm.Contains(target) || target.Contains(e.norm)))
                .OrderByDescending(e => e.addr)
                .ThenBy(e => Math.Abs(e.norm.Length - target.Length))
                .ToList();
            return contains.Count > 0 ? contains[0].go : null;
        }

        /// <summary>All project prefabs (name-normalized), flagged if they're in an Addressables group.</summary>
        static List<(GameObject go, string norm, bool addr)> BuildSourceIndex()
        {
            var addrPaths = new HashSet<string>();
            if (AddressableAssetSettingsDefaultObject.SettingsExists)
            {
                AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
                if (settings != null)
                    foreach (var group in settings.groups)
                        if (group != null)
                            foreach (var entry in group.entries)
                                if (entry != null && !string.IsNullOrEmpty(entry.AssetPath))
                                    addrPaths.Add(entry.AssetPath);
            }

            var list = new List<(GameObject, string, bool)>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Packages/") || path.Contains("/Plugins/")) continue;

                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                list.Add((go, Norm(go.name), addrPaths.Contains(path)));
            }
            return list;
        }

        /// <summary>Lowercases, keeps letters and digits, and drops a trailing "prefab" for fuzzy name matching.</summary>
        static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s.ToLowerInvariant())
                if (char.IsLetterOrDigit(c)) sb.Append(c);

            string n = sb.ToString();
            if (n.EndsWith("prefab") && n.Length > 6) n = n.Substring(0, n.Length - 6);
            return n;
        }

        int CountQueueable()
        {
            int n = 0;
            for (int i = 0; i < _mods.Count; i++)
                if (_include[i] && _sources[i] != null && ModTypeOf(_mods[i]) != DemiModBase.ModType.Map)
                    n++;
            return n;
        }

        void QueueSelected()
        {
            int queued = 0, skipped = 0;
            for (int i = 0; i < _mods.Count; i++)
            {
                if (!_include[i]) continue;

                Mod m = _mods[i];
                DemiModBase.ModType type = ModTypeOf(m);
                string assetPath = _sources[i] != null ? AssetDatabase.GetAssetPath(_sources[i]) : null;

                if (type == DemiModBase.ModType.Map || string.IsNullOrEmpty(assetPath))
                {
                    skipped++;
                    continue;
                }

                // An empty request only attaches the Android file and leaves metadata and visibility alone.
                // A null request builds without uploading (dry run).
                DemiModUploadRequest request = _dryRun ? null : new DemiModUploadRequest();

                Pipeline.DemiModBuildPipeline.EnqueueBuildAndUpload(
                    type, assetPath, m.Name, new[] { "Android" }, request,
                    existingModId: (long)m.Id, version: _version, changelog: _changelog);

                queued++;
            }

            // A dry run uploads nothing, so there is nothing to refresh.
            if (queued > 0) { _watchingQueue = _autoRefresh && !_dryRun; _sawPending = false; }

            string what = _dryRun ? "dry-run build(s)" : "Quest build(s)";
            _status = $"Queued {queued} {what}" + (skipped > 0 ? $", skipped {skipped} (map or no source)." : ".") +
                      " The editor switches to Android once, then builds them all. Watch [DemiModPipeline]." +
                      (_dryRun ? " Dry run: bundles are built but nothing is uploaded." : "") +
                      (_watchingQueue ? " Your mod list will refresh automatically when they finish." : "");
        }

        /// <summary>True if mod.io already lists a live Android (Quest) modfile for this mod.</summary>
        static bool HasQuestBuild(Mod m) =>
            m.SupportedPlatforms != null &&
            m.SupportedPlatforms.Any(p => p.Platform == ModioAPI.Platform.Android);

        /// <summary>Short platform status line shown under each mod.</summary>
        static string PlatformSummary(Mod m)
        {
            bool win = m.SupportedPlatforms?.Any(p => p.Platform == ModioAPI.Platform.Windows) ?? false;
            string w = win ? "Windows ✓" : "Windows ✗";
            string q = HasQuestBuild(m) ? "Quest ✓ (already)" : "Quest ✗ (will add)";
            return $"{w}    •    {q}";
        }

        static DemiModBase.ModType ModTypeOf(Mod m)
        {
            string tag = m.Tags?
                .Select(t => t.ApiName)
                .FirstOrDefault(t => t == "Player Avatar" || t == "Map" || t == "Enemy Avatar" || t == "Weapon");

            switch (tag)
            {
                case "Player Avatar": return DemiModBase.ModType.Avatar;
                case "Map":           return DemiModBase.ModType.Map;
                case "Enemy Avatar":  return DemiModBase.ModType.Enemy;
                default:              return DemiModBase.ModType.Weapon;
            }
        }

        static GameObject FindPrefabByName(string modName)
        {
            if (string.IsNullOrWhiteSpace(modName)) return null;

            string firstWord = modName.Split(' ').FirstOrDefault(w => w.Length >= 3) ?? modName;
            string[] guids = AssetDatabase.FindAssets($"t:Prefab {firstWord}");
            if (guids.Length == 0) return null;

            string path = AssetDatabase.GUIDToAssetPath(guids[0]);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
    }
}
#endif
