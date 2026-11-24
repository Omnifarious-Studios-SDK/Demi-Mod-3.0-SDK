#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using DemiMod.EditorUI;
using Modio;
using Modio.Mods;
using UnityEditor;
using UnityEngine;

namespace DemiMod.ModioIntegration
{
    /// <summary>
    /// Matches your published mods to their sources in this project and builds the platforms they are missing.
    /// </summary>
    public class DemiModModSyncWindow : EditorWindow
    {
        // Fields are serialized so the window keeps its state through the reload a build target switch causes.
        [SerializeField] List<DemiModSourceScanner.ModConversionRow> _rows = new List<DemiModSourceScanner.ModConversionRow>();
        [SerializeField] List<DemiModSourceScanner.ModSourceCandidate> _candidates = new List<DemiModSourceScanner.ModSourceCandidate>();

        bool _loading;
        [SerializeField] string _status = "";
        [SerializeField] Vector2 _scroll;
        [SerializeField] string _search = "";

        [SerializeField] bool _wantWindows = true;
        [SerializeField] bool _wantAndroid = true;
        [SerializeField] bool _dryRun;

        /// <summary>True when rows came back after a reload without their mod.io objects.</summary>
        [SerializeField] bool _restoredAfterReload;

        /// <summary>Same grouping as the mod.io website.</summary>
        enum Tab { All, Live, Pending, Hidden, Archived }
        [SerializeField] Tab _tab = Tab.All;

        /// <summary>Filters the list by source and platform state.</summary>
        enum SourceFilter { Any, Found, Missing, NeedsPlatform }
        [SerializeField] SourceFilter _sourceFilter = SourceFilter.Any;

        // Cached styles so they aren't rebuilt every repaint.
        static GUIStyle _good, _bad, _warn, _dim, _rowTitle;

        static void EnsureStyles()
        {
            if (_good != null) return;

            _good = new GUIStyle(EditorStyles.miniLabel);
            _good.normal.textColor = new Color(0.35f, 0.82f, 0.45f);

            _bad = new GUIStyle(EditorStyles.miniLabel);
            _bad.normal.textColor = new Color(0.90f, 0.40f, 0.38f);

            _warn = new GUIStyle(EditorStyles.miniLabel);
            _warn.normal.textColor = new Color(0.95f, 0.72f, 0.25f);

            _dim = new GUIStyle(EditorStyles.miniLabel);
            _dim.normal.textColor = new Color(0.62f, 0.64f, 0.66f);

            _rowTitle = new GUIStyle(EditorStyles.boldLabel);
        }

        [SerializeField] string _version = "1.0.0";
        [SerializeField] string _changelog = "Added missing platform build.";

        [MenuItem("Project Demigod/Mod Sync (Scan + Bulk Convert)")]
        public static void ShowWindow() => GetWindow<DemiModModSyncWindow>("Mod Sync");

        void OnEnable()
        {
            minSize = new Vector2(720, 460);

            // After a reload the rows are back but the mod.io objects are not, so flag it.
            if (_rows != null && _rows.Count > 0 && _cachedMods == null)
            {
                // Run this first, a null source comes back from a reload as an empty object.
                DemiModSourceScanner.NormalizeAfterDeserialize(_rows);
                DemiModSourceScanner.RecomputeGaps(_rows, _wantWindows, _wantAndroid);
                _restoredAfterReload = true;
            }

            if (_candidates != null)
                _candidates.RemoveAll(c => !DemiModSourceScanner.IsUsable(c));
        }

        void OnGUI()
        {
            DemiModEditorUI.Header("Mod Sync",
                "Scan the project, match your published mods, convert the ones missing a platform",
                DemiModEditorUI.QuestIcon);

            if (!DemiModioService.IsAuthenticated)
            {
                DemiModEditorUI.StatusBar(false, "Not signed in to mod.io. Sign in to see your published mods.");
                if (DemiModEditorUI.Button("Open mod.io Window", DemiModEditorUI.AvatarIcon, 24))
                    DemiModioUploadWindow.ShowWindow();

                EditorGUILayout.Space(6);
                EditorGUILayout.HelpBox(
                    "You can still scan the project without signing in. It just can't match anything to " +
                    "mod.io yet.", MessageType.Info);
                if (DemiModEditorUI.Button("Scan Project Only", DemiModEditorUI.BrowseIcon, 22)) ScanOnly();
                DrawCandidateSummary();
                return;
            }

            DrawToolbar();
            DemiModBase.AddLineAndSpace();

            if (_rows.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Press Scan to list your published mods and match each one to a prefab or scene in this project.",
                    MessageType.Info);
                DrawCandidateSummary();
                DrawStatus();
                return;
            }

            if (_restoredAfterReload)
                EditorGUILayout.HelpBox(
                    "Restored after a script recompile or a build-target switch. Your list, ticks and " +
                    "assigned sources are intact; the platform/status info is as of the last Scan. " +
                    "Press Scan to refresh it from mod.io.", MessageType.Info);

            DrawPlatformRow();
            DrawList();
            DrawFooter();
        }

        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button(_loading ? "Scanning…" : "Scan", DemiModEditorUI.BrowseIcon, 24))
                    Rescan();

                GUILayout.FlexibleSpace();

                if (_rows.Count > 0)
                {
                    if (GUILayout.Button("Select safe matches", GUILayout.Width(140))) SelectAutoSelectable();
                    if (GUILayout.Button("All", GUILayout.Width(46))) SetAll(true);
                    if (GUILayout.Button("None", GUILayout.Width(52))) SetAll(false);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Search", GUILayout.Width(46));
                _search = EditorGUILayout.TextField(_search);
                if (GUILayout.Button("x", GUILayout.Width(22))) _search = "";
            }

            DrawTabs();
        }

        void DrawTabs()
        {
            EnsureStyles();

            // Status tabs with counts.
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (Tab tab in (Tab[])Enum.GetValues(typeof(Tab)))
                {
                    int n = _rows.Count(r => InTab(r, tab));
                    bool on = _tab == tab;
                    if (GUILayout.Toggle(on, $"{TabName(tab)} ({n})",
                            tab == Tab.All ? EditorStyles.miniButtonLeft
                            : tab == Tab.Archived ? EditorStyles.miniButtonRight
                            : EditorStyles.miniButtonMid) != on)
                        _tab = tab;
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Source", _dim, GUILayout.Width(46));
                foreach (SourceFilter f in (SourceFilter[])Enum.GetValues(typeof(SourceFilter)))
                {
                    bool on = _sourceFilter == f;
                    if (GUILayout.Toggle(on, SourceFilterName(f),
                            f == SourceFilter.Any ? EditorStyles.miniButtonLeft
                            : f == SourceFilter.NeedsPlatform ? EditorStyles.miniButtonRight
                            : EditorStyles.miniButtonMid) != on)
                        _sourceFilter = f;
                }
            }
        }

        static string TabName(Tab t)
        {
            switch (t)
            {
                case Tab.Live:     return "Live";
                case Tab.Pending:  return "Pending";
                case Tab.Hidden:   return "Hidden";
                case Tab.Archived: return "Archived";
                default:           return "All mods";
            }
        }

        static string SourceFilterName(SourceFilter f)
        {
            switch (f)
            {
                case SourceFilter.Found:         return "Source found";
                case SourceFilter.Missing:       return "No source";
                case SourceFilter.NeedsPlatform: return "Needs a platform";
                default:                         return "Any";
            }
        }

        static bool InTab(DemiModSourceScanner.ModConversionRow r, Tab tab)
        {
            switch (tab)
            {
                case Tab.Live:
                    return r.isPublic && r.lifecycle == DemiModSourceScanner.ModLifecycle.Accepted;
                case Tab.Pending:
                    return r.lifecycle == DemiModSourceScanner.ModLifecycle.Pending;
                case Tab.Hidden:
                    return !r.isPublic;
                case Tab.Archived:
                    return r.lifecycle == DemiModSourceScanner.ModLifecycle.Archived;
                default:
                    return true;
            }
        }

        bool InSourceFilter(DemiModSourceScanner.ModConversionRow r)
        {
            switch (_sourceFilter)
            {
                case SourceFilter.Found:         return r.source != null;
                case SourceFilter.Missing:       return r.source == null;
                case SourceFilter.NeedsPlatform: return r.missingPlatforms.Count > 0;
                default:                         return true;
            }
        }

        void DrawPlatformRow()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Build platforms:", GUILayout.Width(100));
                bool w = GUILayout.Toggle(_wantWindows, "PCVR (Windows)", EditorStyles.miniButtonLeft, GUILayout.Width(120));
                bool a = GUILayout.Toggle(_wantAndroid, "Quest (Android)", EditorStyles.miniButtonRight, GUILayout.Width(120));
                if (w != _wantWindows || a != _wantAndroid) { _wantWindows = w; _wantAndroid = a; Rebuild(); }

                GUILayout.FlexibleSpace();
                GUILayout.Label(DemiModSourceScanner.Summarize(_rows), EditorStyles.miniLabel);
            }
        }

        void DrawList()
        {
            EnsureStyles();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            int shown = 0;
            foreach (var row in _rows)
            {
                if (!MatchesSearch(row)) continue;
                if (!InTab(row, _tab)) continue;
                if (!InSourceFilter(row)) continue;
                DrawRow(row);
                shown++;
            }

            if (shown == 0)
                EditorGUILayout.HelpBox(
                    $"No mods in \"{TabName(_tab)}\"" +
                    (_sourceFilter != SourceFilter.Any ? $" with \"{SourceFilterName(_sourceFilter)}\"" : "") +
                    ".", MessageType.None);

            EditorGUILayout.EndScrollView();
        }

        void DrawRow(DemiModSourceScanner.ModConversionRow row)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool queueable = row.Queueable && !HasBlockingValidation(row);
                    using (new EditorGUI.DisabledScope(!queueable))
                    {
                        bool now = EditorGUILayout.Toggle(row.selected && queueable, GUILayout.Width(18));

                        // Only take the toggle while the row is enabled, so drawing it never clears a tick.
                        if (queueable && now != row.selected) row.selected = now;
                    }

                    EditorGUILayout.LabelField(row.modName, _rowTitle, GUILayout.MinWidth(130));

                    GUILayout.Label(
                        !row.typeKnown ? "Unknown"
                        : row.typeInferredFromName ? row.modType + "*"
                        : row.modType.ToString(),
                        row.typeKnown ? _dim : _bad, GUILayout.Width(58));

                    // Green when mod.io already has this platform's build, red when it's missing.
                    GUILayout.Label(_wantWindows ? (row.hasWindows ? "PCVR" : "PCVR") : "",
                        row.hasWindows ? _good : _bad, GUILayout.Width(38));
                    GUILayout.Label(_wantAndroid ? (row.hasAndroid ? "Quest" : "Quest") : "",
                        row.hasAndroid ? _good : _bad, GUILayout.Width(42));

                    GUILayout.Label(StatusBadge(row), StatusStyle(row), GUILayout.Width(66));
                    GUILayout.Label(ConfidenceBadge(row), ConfidenceStyle(row), GUILayout.Width(96));

                    if (GUILayout.Button(row.expanded ? "Hide" : "Details", GUILayout.Width(58)))
                    {
                        row.expanded = !row.expanded;
                    }
                }

                // Takes any Object so a scene can be dropped for map mods.
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(20);
                    GUILayout.Label(row.modType == DemiModBase.ModType.Map ? "Scene" : "Prefab", GUILayout.Width(46));

                    UnityEngine.Object current = row.source != null
                        ? AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(row.source.assetPath)
                        : null;

                    UnityEngine.Object picked = EditorGUILayout.ObjectField(
                        current, typeof(UnityEngine.Object), false);

                    if (picked != current) AssignSource(row, picked);

                    if (row.source != null && GUILayout.Button("Clear", GUILayout.Width(50)))
                        AssignSource(row, null);
                }

                if (row.typeInferredFromName)
                    EditorGUILayout.HelpBox(
                        $"Type guessed from the mod's name. It has no '{DemiModBase.GetModLabel(row.modType)}' " +
                        "tag on mod.io.\n\nThe build will be correct, but the game won't load this mod until you " +
                        "add that tag " +
                        "on the mod.io website.",
                        MessageType.Warning);

                if (row.sourceSharedWithAnotherMod)
                    EditorGUILayout.HelpBox(
                        "Another mod in this list uses the same source asset. That is fine for duplicate " +
                        "listings, but if these are different mods one of them is matched wrong.",
                        MessageType.Warning);

                if (row.blockReason != null)
                    EditorGUILayout.HelpBox(row.blockReason, MessageType.Warning);

                if (row.expanded) DrawDetails(row);
            }
        }

        void DrawDetails(DemiModSourceScanner.ModConversionRow row)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"mod.io id {row.modId}", EditorStyles.miniLabel);
                if (row.source != null)
                    EditorGUILayout.LabelField(row.source.assetPath, EditorStyles.miniLabel);

                if (row.issues == null)
                {
                    if (GUILayout.Button("Check this source", GUILayout.Height(20))) Revalidate(row);
                    return;
                }

                foreach (DemiModIssue i in row.issues)
                {
                    MessageType t = i.Severity == DemiModSeverity.Error ? MessageType.Error
                                  : i.Severity == DemiModSeverity.Warning ? MessageType.Warning
                                  : MessageType.Info;
                    EditorGUILayout.HelpBox(i.Message, t);

                    if (i.Fix != null && !string.IsNullOrEmpty(i.FixLabel) &&
                        GUILayout.Button(i.FixLabel, GUILayout.Width(140)))
                    {
                        i.Fix();
                        Revalidate(row);
                    }
                }

                // Warnings can be overridden, a wrong-type source can't.
                bool fatal = DemiModSourceScanner.HasBlockingIssue(row.issues);
                bool typeFatal = row.source != null &&
                                 (!row.source.typeRecognized || row.source.modType != row.modType);

                if (fatal && !typeFatal)
                {
                    bool ov = row.overridden;
                    bool now = EditorGUILayout.ToggleLeft(
                        "Build it anyway", ov);
                    if (now != ov) row.overridden = now;
                }
                else if (typeFatal)
                {
                    EditorGUILayout.HelpBox(
                        "This can't be overridden. The source is the wrong kind of asset for this mod, " +
                        "so the build would attach a broken file to a live mod.",
                        MessageType.Error);
                }
            }
        }

        void DrawFooter()
        {
            DemiModBase.AddLineAndSpace();

            using (new EditorGUILayout.HorizontalScope())
            {
                _version = EditorGUILayout.TextField("Version", _version, GUILayout.Width(240));
                GUILayout.Space(10);
                _dryRun = EditorGUILayout.ToggleLeft("Dry run (build only, no upload)", _dryRun);
            }
            EditorGUILayout.LabelField("Changelog");
            _changelog = EditorGUILayout.TextArea(_changelog, GUILayout.Height(30));

            int ready = CountSelected();
            using (new EditorGUI.DisabledScope(ready == 0))
                if (DemiModEditorUI.AccentButton(
                        _dryRun ? $"Build {ready} mod(s) (dry run)" : $"Convert & Upload {ready} mod(s)",
                        DemiModEditorUI.UploadIcon, 32))
                    QueueSelected();

            int pending = Pipeline.DemiModBuildPipeline.PendingJobCount;
            int problems = Pipeline.DemiModBuildPipeline.ProblemJobCount;

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"Queue: {pending} pending", pending > 0 ? _warn : _dim);

                if (problems > 0)
                {
                    GUILayout.Label($"{problems} need attention", _bad);
                    if (GUILayout.Button("Show", GUILayout.Width(52)))
                        Pipeline.DemiModBuildPipeline.LogFailures();
                    if (GUILayout.Button("Retry failed", GUILayout.Width(90)))
                        Pipeline.DemiModBuildPipeline.RetryFailed();
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label("Console tag: [DemiModPipeline]", _dim);
            }

            DrawStatus();
        }

        void DrawCandidateSummary()
        {
            if (_candidates == null || _candidates.Count == 0) return;

            EditorGUILayout.LabelField("Sources found in this project", EditorStyles.boldLabel);
            foreach (var g in _candidates.GroupBy(c => c.modType).OrderBy(g => g.Key.ToString()))
                EditorGUILayout.LabelField($"   {g.Key}: {g.Count()}", EditorStyles.miniLabel);
        }

        void DrawStatus()
        {
            if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.Info);
        }

        static string StatusBadge(DemiModSourceScanner.ModConversionRow r)
        {
            if (!r.isPublic) return "Hidden";
            switch (r.lifecycle)
            {
                case DemiModSourceScanner.ModLifecycle.Pending:  return "Pending";
                case DemiModSourceScanner.ModLifecycle.Archived: return "Archived";
                case DemiModSourceScanner.ModLifecycle.Accepted: return "Live";
                default: return "";
            }
        }

        static GUIStyle StatusStyle(DemiModSourceScanner.ModConversionRow r)
        {
            if (!r.isPublic) return _warn;
            switch (r.lifecycle)
            {
                case DemiModSourceScanner.ModLifecycle.Accepted: return _good;
                case DemiModSourceScanner.ModLifecycle.Pending:  return _warn;
                case DemiModSourceScanner.ModLifecycle.Archived: return _bad;
                default: return _dim;
            }
        }

        static string ConfidenceBadge(DemiModSourceScanner.ModConversionRow r)
        {
            if (r.source == null) return "no source";
            switch (r.confidence)
            {
                case DemiModSourceScanner.MatchConfidence.Linked: return "confirmed";
                case DemiModSourceScanner.MatchConfidence.Exact:  return "exact name";
                case DemiModSourceScanner.MatchConfidence.Fuzzy:  return "guess, check";
                default: return "no source";
            }
        }

        static GUIStyle ConfidenceStyle(DemiModSourceScanner.ModConversionRow r)
        {
            if (r.source == null) return _bad;
            switch (r.confidence)
            {
                case DemiModSourceScanner.MatchConfidence.Linked:
                case DemiModSourceScanner.MatchConfidence.Exact:  return _good;
                case DemiModSourceScanner.MatchConfidence.Fuzzy:  return _warn;
                default: return _bad;
            }
        }

        bool MatchesSearch(DemiModSourceScanner.ModConversionRow r) =>
            string.IsNullOrWhiteSpace(_search) ||
            (r.modName ?? "").IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;

        bool HasBlockingValidation(DemiModSourceScanner.ModConversionRow row)
        {
            if (row.issues == null) return false;
            if (!DemiModSourceScanner.HasBlockingIssue(row.issues)) return false;

            // A wrong-type source can never be overridden.
            if (row.source != null && (!row.source.typeRecognized || row.source.modType != row.modType))
                return true;

            return !row.overridden;
        }

        void ScanOnly()
        {
            _candidates = DemiModSourceScanner.ScanProject();
            _status = $"Found {_candidates.Count} mod source(s) in this project.";
        }

        async void Rescan()
        {
            _loading = true;
            _status = "Scanning project and loading your mods…";
            Repaint();

            _candidates = DemiModSourceScanner.ScanProject();

            (Error error, IReadOnlyList<Mod> mods) = await DemiModioService.GetMyModsAsync();
            _loading = false;

            if (error)
            {
                _status = $"Couldn't load your mods: {error}";
                Repaint();
                return;
            }

            _cachedMods = mods;
            Rebuild();
            _status = DemiModSourceScanner.Summarize(_rows);
            Repaint();
        }

        /// <summary>The fetched mod.io objects. Not serialized, so this is null after a reload.</summary>
        [NonSerialized] IReadOnlyList<Mod> _cachedMods;

        void Rebuild()
        {
            // Without the mod.io objects, recompute from the saved rows instead of fetching again.
            if (_cachedMods == null)
            {
                if (_rows.Count > 0)
                {
                    DemiModSourceScanner.RecomputeGaps(_rows, _wantWindows, _wantAndroid);
                    foreach (var row in _rows)
                        if (!row.Queueable) row.selected = false;
                }
                return;
            }

            _rows.Clear();
            _rows.AddRange(DemiModSourceScanner.BuildRows(
                _cachedMods, _candidates, DemiModBase.GetDataHolder(), _wantWindows, _wantAndroid));

            _restoredAfterReload = false;

            foreach (var row in _rows)
                row.selected = row.AutoSelectable;
        }

        void SetAll(bool on)
        {
            foreach (var row in _rows)
                row.selected = on && row.Queueable && !HasBlockingValidation(row);
        }

        void SelectAutoSelectable()
        {
            foreach (var row in _rows) row.selected = row.AutoSelectable;
            _status = "Selected only confirmed and exact-name matches. Guesses are left unticked.";
        }

        int CountSelected() =>
            _rows.Count(r => r.selected
                             && r.Queueable && !HasBlockingValidation(r));

        void AssignSource(DemiModSourceScanner.ModConversionRow row, UnityEngine.Object asset)
        {
            DataHolder dh = DemiModBase.GetDataHolder();

            if (asset == null)
            {
                row.source = null;
                row.confidence = DemiModSourceScanner.MatchConfidence.None;
                row.issues = null;
                row.overridden = false;
                if (dh != null) { dh.SetSourceGuidForMod(row.modId, null); EditorUtility.SetDirty(dh); }
                RefreshBlockReason(row);
                return;
            }

            var candidate = DemiModSourceScanner.CandidateFromAsset(asset);
            if (candidate == null)
            {
                _status = "That asset can't be used as a mod source. Drop a prefab, or a scene for a map mod.";
                return;
            }

            row.source = candidate;
            // A hand-assigned source wins and is saved by GUID, so renames and moves keep it.
            row.confidence = DemiModSourceScanner.MatchConfidence.Linked;
            row.overridden = false;

            if (dh != null)
            {
                dh.SetSourceGuidForMod(row.modId, candidate.guid);
                EditorUtility.SetDirty(dh);
                AssetDatabase.SaveAssets();
            }

            Revalidate(row);
            RefreshBlockReason(row);
            row.expanded = true;
        }

        void RefreshBlockReason(DemiModSourceScanner.ModConversionRow row)
        {
            if (!row.typeKnown) return; // untagged stays blocked regardless of source

            if (row.source == null)
                row.blockReason = $"No {row.modType} source found for \"{row.modName}\". Assign one on this row.";
            else if (row.missingPlatforms.Count == 0)
                row.blockReason = "Already has every selected platform. Nothing to build.";
            else
                row.blockReason = null;
        }

        void Revalidate(DemiModSourceScanner.ModConversionRow row)
        {
            row.issues = DemiModSourceScanner.ValidateSource(row.source, row.modType);

            if (HasBlockingValidation(row)) row.selected = false;
        }

        void QueueSelected()
        {
            var toQueue = _rows.Where(r => r.selected
                                           && r.Queueable && !HasBlockingValidation(r)).ToList();
            if (toQueue.Count == 0) return;

            // Check any source that hasn't been checked yet.
            foreach (var row in toQueue.Where(r => r.issues == null).ToList())
                Revalidate(row);

            toQueue = toQueue.Where(r => !HasBlockingValidation(r)).ToList();

            int guesses = toQueue.Count(r => r.confidence == DemiModSourceScanner.MatchConfidence.Fuzzy);
            string warn = guesses > 0
                ? $"\n\n{guesses} of these are guessed name matches, not confirmed. " +
                  "If a guess is wrong, the wrong file is attached to a live mod."
                : "";

            string verb = _dryRun ? "build (no upload)" : "build and upload to mod.io";
            if (!EditorUtility.DisplayDialog("Convert mods",
                    $"About to {verb} {toQueue.Count} mod(s).{warn}\n\nContinue?",
                    "Convert", "Cancel"))
                return;

            int queued = 0;
            foreach (var row in toQueue)
            {
                // Visible stays null so the mod's visibility doesn't change. A null request is a dry run.
                DemiModUploadRequest request = _dryRun ? null : new DemiModUploadRequest();

                Pipeline.DemiModBuildPipeline.EnqueueBuildAndUpload(
                    (DemiModBase.ModType)row.modType,
                    row.source.assetPath,
                    row.modName,
                    row.missingPlatforms,
                    request,
                    existingModId: row.modId,
                    version: _version,
                    changelog: _changelog);

                queued++;
            }

            _status = $"Queued {queued} mod(s). The editor switches build target as needed and works through " +
                      "them; watch [DemiModPipeline] in the Console.";
        }
    }
}
#endif
