#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DemiMod.EditorUI;
using Modio;
using Modio.Mods;
using Modio.Mods.Builder;
using UnityEditor;
using UnityEngine;

namespace DemiMod.ModioIntegration
{
    /// <summary>
    /// The mod.io window: sign in, then create or update a mod and upload its PCVR and Quest builds.
    /// </summary>
    public class DemiModioUploadWindow : EditorWindow
    {
        const string PcvrSuffix = " - PCVR";
        const string AndroidSuffix = " - Android";

        enum Mode { CreateNew, UpdateExisting }
        enum Stage { SignedOut, AwaitingCode, SignedIn }
        enum StatsState { NotLoaded, Loading, Loaded }
        enum Step { Mode = 0, Details = 1, Preflight = 2, BuildUpload = 3 }

        const int StepCount = 4;
        static readonly string[] StepTitles = { "Mod", "Details", "Preflight", "Build & Upload" };

        Mode _mode = Mode.CreateNew;
        int _step; // current wizard step

        // Logo of the selected existing mod (Update mode)
        Texture2D _selectedModLogo;
        long _loadedLogoModId = -1;

        // Sign-in
        string _email = "";
        string _securityCode = "";
        bool _authBusy;

        // Profile ticker
        StatsState _statsState = StatsState.NotLoaded;
        DemiModCreatorStats _stats;

        // Metadata
        string _name = "";
        string _summary = "";
        string _description = "";
        string _tagsCsv = "";
        Texture2D _logo;
        bool _visible = true;
        GameObject _captureSubject; // object the logo snapshot is taken from
        readonly List<string> _galleryPaths = new List<string>(); // captured gallery images
        List<DemiModIssue> _issues; // last preflight result, null until "Check My Mod" runs

        // Mod type tag the game uses to load this mod, always included on upload.
        string _modTypeTag = "";

        // Platform builds
        string _buildBaseName = "";
        string _pcvrPath = "";
        string _androidPath = "";
        bool _includePcvr = true;
        bool _includeAndroid = true;
        string _version = "1.0.0";
        string _changelog = "";

        // Existing-mod selection
        readonly List<Mod> _myMods = new List<Mod>();
        string[] _myModLabels = Array.Empty<string>();
        int _selectedModIndex;
        bool _loadingMyMods;
        // Mod index the version was last auto-filled for (-1 = none), so edits aren't overwritten.
        int _versionedForIndex = -1;

        bool _busy;
        string _status = "";
        Vector2 _scroll;

        [MenuItem("Project Demigod/Mod.io Upload")]
        public static void ShowWindow()
        {
            GetWindow<DemiModioUploadWindow>("mod.io");
        }

        /// <summary>Opens the window filled in for a built mod. The base name has no platform suffix.</summary>
        public static void OpenForBuild(string buildBaseName, string suggestedTag = null)
        {
            var window = GetWindow<DemiModioUploadWindow>("mod.io");
            window.PrefillFromBuild(buildBaseName, suggestedTag);
            window.Focus();
        }

        /// <summary>Opens the window filled in from the last Addressables build.</summary>
        public static void OpenForLastBuild(string modTypeTag = null)
        {
            var window = GetWindow<DemiModioUploadWindow>("mod.io");
            window.PrefillFromLastBuild();
            if (!string.IsNullOrEmpty(modTypeTag)) window._modTypeTag = modTypeTag;
            window.Focus();
        }

        /// <summary>Opens the window for an audio pack, tagged as Music or Sound Effects.</summary>
        public static void OpenForAudioPack(GameObject packPrefab, DemiMod.Audio.AudioPackType type)
        {
            var window = GetWindow<DemiModioUploadWindow>("mod.io");
            window.PrefillFromLastBuild();
            window._modTypeTag = AudioTagFor(type);
            window._captureSubject = packPrefab;
            if (packPrefab != null && string.IsNullOrEmpty(window._name)) window._name = packPrefab.name;
            window.Focus();
        }

        void OnEnable()
        {
            EditorApplication.update += Repaint;
            if (string.IsNullOrEmpty(_buildBaseName))
                PrefillFromLastBuild();

            // Re-init after a reload so a saved sign-in shows right away.
            _ = DemiModioService.EnsureInitializedAsync();
        }

        void OnDisable()
        {
            EditorApplication.update -= Repaint;
            if (_selectedModLogo != null) UnityEngine.Object.DestroyImmediate(_selectedModLogo);
        }

        Stage CurrentStage
        {
            get
            {
                if (DemiModioService.IsAuthenticated) return Stage.SignedIn;
                if (DemiModioService.IsAwaitingSecurityCode) return Stage.AwaitingCode;
                return Stage.SignedOut;
            }
        }

        Mod SelectedMod =>
            _selectedModIndex >= 0 && _selectedModIndex < _myMods.Count ? _myMods[_selectedModIndex] : null;

        void PrefillFromLastBuild()
        {
            DataHolder data = DemiModBase.GetDataHolder();
            if (data == null) return;

            string lastBuild = data.lastAddressableBuildPath;
            if (string.IsNullOrEmpty(lastBuild)) return;

            string folderName = Path.GetFileName(lastBuild.TrimEnd('/', '\\'));
            string baseName = StripPlatformSuffix(folderName);
            PrefillFromBuild(baseName, null);
        }

        void PrefillFromBuild(string buildBaseName, string suggestedTag)
        {
            if (string.IsNullOrEmpty(buildBaseName)) return;

            _buildBaseName = buildBaseName;
            if (string.IsNullOrEmpty(_name)) _name = buildBaseName;
            if (!string.IsNullOrEmpty(suggestedTag) && string.IsNullOrEmpty(_tagsCsv))
                _tagsCsv = suggestedTag;

            ResolvePlatformPaths();
        }

        static string StripPlatformSuffix(string folderName)
        {
            if (folderName.EndsWith(PcvrSuffix)) return folderName[..^PcvrSuffix.Length];
            if (folderName.EndsWith(AndroidSuffix)) return folderName[..^AndroidSuffix.Length];
            return folderName;
        }

        void ResolvePlatformPaths()
        {
            DataHolder data = DemiModBase.GetDataHolder();
            string root = data != null ? data.userDefinedModsLocation : null;
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(_buildBaseName)) return;

            _pcvrPath = Path.Combine(root, _buildBaseName + PcvrSuffix);
            _androidPath = Path.Combine(root, _buildBaseName + AndroidSuffix);

            _includePcvr = Directory.Exists(_pcvrPath);
            _includeAndroid = Directory.Exists(_androidPath);
        }

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUIUtility.labelWidth = 130;

            DemiModEditorUI.Header("mod.io", "Sign in, publish, and update your mods", DemiModEditorUI.UploadIcon);

            if (CurrentStage != Stage.SignedIn)
            {
                DrawAuth();
            }
            else
            {
                DrawSignedInHeader();
                DemiModBase.AddLineAndSpace();
                DrawStepIndicator();

                using (new EditorGUI.DisabledScope(_busy))
                {
                    switch ((Step)_step)
                    {
                        case Step.Mode:        DrawStepMode(); break;
                        case Step.Details:     DrawStepDetails(); break;
                        case Step.Preflight:   DrawPreflight(); break;
                        case Step.BuildUpload: DrawStepBuild(); break;
                    }

                    DemiModBase.AddLineAndSpace();
                    DrawWizardNav();
                }
            }

            if (!string.IsNullOrEmpty(_status))
            {
                GUILayout.Space(8);
                EditorGUILayout.HelpBox(_status, MessageType.Info);
            }

            EditorGUILayout.EndScrollView();
        }

        void DrawAuth()
        {
            if (CurrentStage == Stage.AwaitingCode)
            {
                DemiModEditorUI.SectionHeader("Enter Security Code", DemiModEditorUI.MailIcon);
                EditorGUILayout.HelpBox($"A security code was sent to {_email}. Enter it below.", MessageType.Info);

                _securityCode = EditorGUILayout.TextField("Security Code", _securityCode);
                GUILayout.Space(4);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (DemiModEditorUI.AccentButton("Submit Code", DemiModEditorUI.CheckIcon, 24))
                    {
                        _status = "Verifying security code...";
                        DemiModioService.SubmitSecurityCode(_securityCode.Trim());
                    }

                    if (DemiModEditorUI.Button("Cancel", null, 24))
                    {
                        DemiModioService.CancelSecurityCode();
                        _status = "Login cancelled.";
                    }
                }
                return;
            }

            DemiModEditorUI.SectionHeader("Sign In", DemiModEditorUI.MailIcon);
            EditorGUILayout.HelpBox(
                "Enter the email for your mod.io account. mod.io will email you a 5-character security code.",
                MessageType.Info);

            using (new EditorGUI.DisabledScope(_authBusy))
            {
                _email = EditorGUILayout.TextField("Email", _email);
                GUILayout.Space(4);
                if (DemiModEditorUI.AccentButton("Send Login Code", DemiModEditorUI.MailIcon, 24))
                    SendLoginCode();
            }
        }

        void DrawSignedInHeader()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                DemiModEditorUI.StatusBar(true, $"Signed in as {DemiModioService.CurrentUsername}", DemiModEditorUI.CheckIcon);
                if (GUILayout.Button("Log Out", GUILayout.Width(70), GUILayout.Height(26)))
                    LogOut();
            }

            if (_statsState == StatsState.NotLoaded)
                RefreshStats();

            DemiModEditorUI.Ticker(TickerText(), DemiModEditorUI.AvatarIcon);
        }

        string TickerText()
        {
            if (_statsState == StatsState.Loading) return "Loading your mod.io stats…";
            if (_statsState != StatsState.Loaded) return "";

            var parts = new List<string>
            {
                $"{_stats.ModCount} mod{(_stats.ModCount == 1 ? "" : "s")}",
                $"{_stats.TotalDownloads:N0} downloads",
                $"{_stats.TotalSubscribers:N0} subscriber{(_stats.TotalSubscribers == 1 ? "" : "s")}",
            };

            if (_stats.HasRank)
                parts.Add($"Top mod rank #{_stats.BestRankPosition:N0} of {_stats.BestRankTotalMods:N0}");

            return string.Join("    ·    ", parts);
        }

        void DrawStepIndicator()
        {
            DemiModEditorUI.SectionHeader($"Step {_step + 1} of {StepCount}: {StepTitles[_step]}", DemiModEditorUI.CogIcon);
        }

        void DrawWizardNav()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_step == 0))
                    if (DemiModEditorUI.Button("< Back", null, 26))
                        _step = Mathf.Max(0, _step - 1);

                GUILayout.FlexibleSpace();

                if (_step < StepCount - 1)
                {
                    if (DemiModEditorUI.AccentButton("Next >", null, 26))
                        TryAdvance();
                }
                else
                {
                    GUILayout.Label("Final step. Choose a build option below.", EditorStyles.miniLabel);
                }
            }
        }

        void TryAdvance()
        {
            if (!CanLeaveStep((Step)_step, out string why))
            {
                _status = why;
                return;
            }
            _status = "";
            _step = Mathf.Min(StepCount - 1, _step + 1);
        }

        bool CanLeaveStep(Step step, out string why)
        {
            why = "";
            switch (step)
            {
                case Step.Mode:
                    if (_mode == Mode.UpdateExisting && SelectedMod == null)
                    {
                        why = "Pick one of your mods to update (use Refresh), or switch to Create New.";
                        return false;
                    }
                    return true;
                case Step.Details:
                    if (string.IsNullOrWhiteSpace(_name) || string.IsNullOrWhiteSpace(_summary))
                    {
                        why = "A Name and a Summary are required before continuing.";
                        return false;
                    }
                    if (_mode == Mode.CreateNew && _logo == null)
                    {
                        why = "A new mod needs a logo. Use \"Snap Logo\" in Details.";
                        return false;
                    }
                    return true;
                default:
                    return true;
            }
        }

        void DrawStepMode()
        {
            DrawModeSelector();
            if (_mode == Mode.UpdateExisting)
            {
                GUILayout.Space(6);
                DrawSelectedModInfo();
            }
        }

        void DrawStepDetails()
        {
            if (_mode == Mode.UpdateExisting && _selectedModLogo != null)
            {
                DemiModEditorUI.SectionHeader("Current Logo", DemiModEditorUI.BrowseIcon);
                GUILayout.Label(_selectedModLogo, GUILayout.Height(110), GUILayout.Width(196));
                GUILayout.Space(4);
            }
            DrawMetadata();
        }

        void DrawStepBuild()
        {
            DemiModEditorUI.SectionHeader("Source", DemiModEditorUI.FolderIcon);
            _captureSubject = (GameObject)EditorGUILayout.ObjectField(
                "Source Object", _captureSubject != null ? _captureSubject : AutoSubject(), typeof(GameObject), true);

            DrawPlatformBuilds();
            DemiModBase.AddLineAndSpace();
            DrawBuildButtons();
        }

        void DrawSelectedModInfo()
        {
            Mod m = SelectedMod;
            if (m == null)
            {
                EditorGUILayout.HelpBox("Select a mod above to see its details.", MessageType.Info);
                return;
            }

            RefreshSelectedModLogo();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (_selectedModLogo != null)
                    GUILayout.Label(_selectedModLogo, GUILayout.Width(160), GUILayout.Height(90));

                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(m.Name, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"id {(long)m.Id}    ·    v{(m.File != null && !string.IsNullOrEmpty(m.File.Version) ? m.File.Version : "?")}");
                    if (m.Stats != null)
                        EditorGUILayout.LabelField($"{m.Stats.Downloads:N0} downloads    ·    {m.Stats.Subscribers:N0} subs");
                    EditorGUILayout.LabelField($"Updated {m.DateUpdated:yyyy-MM-dd}");
                }
            }

            string folder = FindLocalBuildFolder(m.Name);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("In project", string.IsNullOrEmpty(folder) ? "(no local build folder found)" : folder);
                if (!string.IsNullOrEmpty(folder) && GUILayout.Button("Open", GUILayout.Width(60)))
                    EditorUtility.RevealInFinder(folder);
            }
        }

        async void RefreshSelectedModLogo()
        {
            Mod m = SelectedMod;
            if (m == null) return;

            long id = (long)m.Id;
            if (_loadedLogoModId == id) return; // already loaded or loading
            _loadedLogoModId = id;

            if (_selectedModLogo != null) { UnityEngine.Object.DestroyImmediate(_selectedModLogo); _selectedModLogo = null; }

            string url = m.Logo != null ? m.Logo.GetUri(Mod.LogoResolution.X320_Y180).Url : null;
            if (string.IsNullOrEmpty(url)) return;

            Texture2D tex = await DownloadTextureAsync(url);
            if (SelectedMod != null && (long)SelectedMod.Id == id)
            {
                _selectedModLogo = tex;
                Repaint();
            }
            else if (tex != null)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        static Task<Texture2D> DownloadTextureAsync(string url)
        {
            var tcs = new TaskCompletionSource<Texture2D>();
            UnityEngine.Networking.UnityWebRequest req = UnityEngine.Networking.UnityWebRequestTexture.GetTexture(url);
            UnityEngine.Networking.UnityWebRequestAsyncOperation op = req.SendWebRequest();
            op.completed += _ =>
            {
                Texture2D result = req.result == UnityEngine.Networking.UnityWebRequest.Result.Success
                    ? UnityEngine.Networking.DownloadHandlerTexture.GetContent(req)
                    : null;
                req.Dispose();
                tcs.SetResult(result);
            };
            return tcs.Task;
        }

        static string FindLocalBuildFolder(string modName)
        {
            DataHolder d = DemiModBase.GetDataHolder();
            string root = d != null ? d.userDefinedModsLocation : null;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root) || string.IsNullOrEmpty(modName)) return null;

            // Match the first letters of the mod name against the build folder names.
            string needle = new string(modName.Where(char.IsLetterOrDigit).ToArray());
            if (needle.Length > 5) needle = needle.Substring(0, 5);
            if (needle.Length == 0) return null;

            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir).Replace(" ", "");
                if (name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                    return dir;
            }
            return null;
        }

        void DrawModeSelector()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.BigToggleButton("Create New Mod", DemiModEditorUI.UploadIcon, _mode == Mode.CreateNew))
                    SetMode(Mode.CreateNew);
                if (DemiModEditorUI.BigToggleButton("Update Existing", DemiModEditorUI.BrowseIcon, _mode == Mode.UpdateExisting))
                    SetMode(Mode.UpdateExisting);
            }

            if (_mode != Mode.UpdateExisting) return;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (_myModLabels.Length > 0)
                    _selectedModIndex = EditorGUILayout.Popup("Your Mod", _selectedModIndex, _myModLabels);
                else
                    EditorGUILayout.LabelField("Your Mod", _loadingMyMods ? "Loading..." : "None loaded");

                if (GUILayout.Button("Refresh", GUILayout.Width(70)))
                    RefreshMyMods();
            }

            // On a new selection, fill the form from the mod and bump the version.
            if (_myMods.Count > 0 && _selectedModIndex != _versionedForIndex)
            {
                _versionedForIndex = _selectedModIndex;
                _version = BumpPatch(SelectedMod?.File?.Version);
                PopulateFromSelectedMod();
            }
        }

        /// <summary>Fills the form from the selected mod.</summary>
        void PopulateFromSelectedMod()
        {
            Mod m = SelectedMod;
            if (m == null) return;

            _name = m.Name ?? "";
            _summary = m.Summary ?? "";
            _description = m.Description ?? "";

            // Split the tags into the type tag and the rest.
            List<string> tagNames = m.Tags != null
                ? m.Tags.Select(t => t.ApiName).Where(s => !string.IsNullOrEmpty(s)).ToList()
                : new List<string>();

            string foundType = tagNames.FirstOrDefault(t =>
                t == "Player Avatar" || t == "Map" || t == "Enemy Avatar" || t == "Weapon" || t == MusicTag || t == AudioSfxTag);
            if (!string.IsNullOrEmpty(foundType)) _modTypeTag = foundType;

            // Automatic tags are added at upload, so they aren't shown as extras.
            _tagsCsv = string.Join(", ", tagNames.Where(t => t != foundType && !AutoTags.Contains(t)));

            // Let the snapshot subject pick again for the new type.
            _captureSubject = null;
        }

        void SetMode(Mode mode)
        {
            _mode = mode;

            if (mode == Mode.UpdateExisting)
            {
                if (_myModLabels.Length == 0 && !_loadingMyMods)
                    RefreshMyMods();
            }
            else
            {
                // Reset the version if it was filled from an existing mod.
                if (_versionedForIndex != -1)
                {
                    _version = "1.0.0";
                    _versionedForIndex = -1;
                }
            }
        }

        void DrawMetadata()
        {
            DemiModEditorUI.SectionHeader("Mod Details", DemiModEditorUI.TagIcon);
            _name = EditorGUILayout.TextField("Name", _name);
            EditorGUILayout.LabelField("Summary");
            _summary = EditorGUILayout.TextArea(_summary, GUILayout.Height(40));
            EditorGUILayout.LabelField("Description (optional)");
            _description = EditorGUILayout.TextArea(_description, GUILayout.Height(50));
            if (!string.IsNullOrEmpty(_modTypeTag))
            {
                var auto = AutomaticTags();
                auto.Insert(0, _modTypeTag);
                EditorGUILayout.LabelField("Automatic Tags", string.Join(", ", auto));
            }
            _tagsCsv = EditorGUILayout.TextField("Extra Tags (comma sep.)", _tagsCsv);
            DemiModEditorUI.SectionHeader("Logo & Gallery", DemiModEditorUI.CameraIcon);

            _captureSubject = (GameObject)EditorGUILayout.ObjectField(
                "Snapshot Subject", _captureSubject != null ? _captureSubject : AutoSubject(), typeof(GameObject), true);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button("Snap Logo", DemiModEditorUI.CameraIcon, 22))
                    CaptureLogoFromObject();
                if (DemiModEditorUI.Button("Snap Logo (Scene View)", DemiModEditorUI.CameraIcon, 22))
                    CaptureLogoFromSceneView();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _logo = (Texture2D)EditorGUILayout.ObjectField("Logo", _logo, typeof(Texture2D), false);
                using (new EditorGUI.DisabledScope(_logo == null))
                    if (DemiModEditorUI.Button("Remove", DemiModEditorUI.BinIcon, 18))
                        RemoveLogo();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button("Snap Gallery", DemiModEditorUI.CameraIcon, 22))
                    SnapGallery();
                using (new EditorGUI.DisabledScope(_galleryPaths.Count == 0))
                    if (DemiModEditorUI.Button($"Clear All ({_galleryPaths.Count})", DemiModEditorUI.BinIcon, 18))
                        ClearGallery(true);
            }

            DrawGalleryThumbnails();
            EditorGUILayout.LabelField(" ", "Makes the mod.io logo and gallery. Frame your mod and snap.", EditorStyles.miniLabel);

            _visible = EditorGUILayout.Toggle("Publicly Visible", _visible);

            if (_mode == Mode.CreateNew && _logo == null)
                EditorGUILayout.HelpBox("A logo image is required to create a new mod. Use \"Snap Logo\" above to make one.", MessageType.Warning);
        }

        void DrawGalleryThumbnails()
        {
            if (_galleryPaths.Count == 0) return;

            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i = 0; i < _galleryPaths.Count; i++)
                {
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(84)))
                    {
                        Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(_galleryPaths[i]);
                        Rect r = GUILayoutUtility.GetRect(80, 45, GUILayout.Width(80), GUILayout.Height(45));
                        if (t != null) GUI.DrawTexture(r, t, ScaleMode.ScaleToFit);
                        if (GUILayout.Button("Remove", GUILayout.Width(80)))
                        {
                            RemoveGalleryAt(i);
                            break;
                        }
                    }
                }
            }
        }

        void RemoveLogo()
        {
            if (_logo != null)
            {
                string p = AssetDatabase.GetAssetPath(_logo);
                // Only delete generated images, never the user's own.
                if (!string.IsNullOrEmpty(p) && p.StartsWith("Assets/MODS/Logos/"))
                    AssetDatabase.DeleteAsset(p);
            }
            _logo = null;
            _status = "Logo removed.";
        }

        void RemoveGalleryAt(int index)
        {
            if (index < 0 || index >= _galleryPaths.Count) return;
            string p = _galleryPaths[index];
            if (!string.IsNullOrEmpty(p) && p.StartsWith("Assets/MODS/Logos/"))
                AssetDatabase.DeleteAsset(p);
            _galleryPaths.RemoveAt(index);
        }

        void ClearGallery(bool deleteFiles)
        {
            if (deleteFiles)
                foreach (string p in _galleryPaths)
                    if (!string.IsNullOrEmpty(p) && p.StartsWith("Assets/MODS/Logos/"))
                        AssetDatabase.DeleteAsset(p);
            _galleryPaths.Clear();
        }

        /// <summary>The most likely snapshot subject for the current mod type.</summary>
        GameObject AutoSubject()
        {
            DataHolder d = DemiModBase.GetDataHolder();
            if (d == null) return Selection.activeGameObject;

            switch (_modTypeTag)
            {
                case "Player Avatar": return d.lastPlayerAvatarPrefab;
                case "Enemy Avatar":  return d.lastEnemyAvatarFinalPrefab != null ? d.lastEnemyAvatarFinalPrefab : d.lastEnemyModel;
                case "Weapon":        return d.lastWeaponFinalPrefab != null ? d.lastWeaponFinalPrefab : d.lastWeaponModel;
                default:              return Selection.activeGameObject;
            }
        }

        void CaptureLogoFromObject()
        {
            GameObject subject = _captureSubject != null ? _captureSubject : AutoSubject();
            if (subject == null)
            {
                _status = "Pick a Snapshot Subject (or select your mod object in the scene) first.";
                return;
            }

            Texture2D tex = DemiModLogoCapture.RenderObject(
                subject, DemiModLogoCapture.DefaultWidth, DemiModLogoCapture.DefaultHeight, DemiModEditorUI.Charcoal);
            AssignCapturedLogo(tex, subject.name);
        }

        void CaptureLogoFromSceneView()
        {
            Texture2D tex = DemiModLogoCapture.RenderSceneView(
                DemiModLogoCapture.DefaultWidth, DemiModLogoCapture.DefaultHeight);
            if (tex == null)
            {
                _status = "No active Scene View to capture. Open one and frame your map.";
                return;
            }
            AssignCapturedLogo(tex, string.IsNullOrEmpty(_name) ? _buildBaseName : _name);
        }

        void AssignCapturedLogo(Texture2D tex, string baseName)
        {
            if (tex == null)
            {
                _status = "Logo capture failed. See the Console.";
                return;
            }

            string path = DemiModLogoCapture.SaveLogoPng(tex, baseName);
            UnityEngine.Object.DestroyImmediate(tex);

            if (string.IsNullOrEmpty(path))
            {
                _status = "Could not save the captured logo.";
                return;
            }

            _logo = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            _status = $"Logo captured: {path}";
            Repaint();
        }

        void SnapGallery()
        {
            GameObject subject = _captureSubject != null ? _captureSubject : AutoSubject();
            if (subject == null)
            {
                _status = "Pick a Snapshot Subject (or select your mod object) first.";
                return;
            }

            Texture2D[] shots = DemiModLogoCapture.RenderObjectAngles(
                subject, DemiModLogoCapture.DefaultWidth, DemiModLogoCapture.DefaultHeight, DemiModEditorUI.Charcoal);

            _galleryPaths.Clear();
            string baseName = string.IsNullOrEmpty(_name) ? subject.name : _name;
            for (int i = 0; i < shots.Length; i++)
            {
                string path = DemiModLogoCapture.SaveLogoPng(shots[i], $"{baseName}_gallery{i}");
                UnityEngine.Object.DestroyImmediate(shots[i]);
                if (!string.IsNullOrEmpty(path)) _galleryPaths.Add(path); // made absolute at upload
            }

            _status = $"Captured {_galleryPaths.Count} gallery image(s).";
            Repaint();
        }

        void CheckMyMod()
        {
            GameObject subject = _captureSubject != null ? _captureSubject : AutoSubject();

            // Same checks as the export gate, so this list matches what Build & Upload will ask about.
            _issues = TryTagToModType(_modTypeTag, out DemiModBase.ModType modType)
                ? DemiModExportGate.Check(modType, subject, ResolveSourceAssetPath(subject))
                : DemiModValidator.Validate(subject, _modTypeTag);
        }

        void FixMaterials()
        {
            GameObject subject = _captureSubject != null ? _captureSubject : AutoSubject();
            if (subject == null)
            {
                _status = "Select your mod object first.";
                return;
            }

            int n = DemiModMaterialFixer.ConvertAll(subject);
            _status = n > 0 ? $"Converted {n} material(s) to URP." : "No non-URP materials found.";
            if (_issues != null) CheckMyMod();
        }

        void BuildAndUpload(string[] platforms)
        {
            GameObject subject = _captureSubject != null ? _captureSubject : AutoSubject();
            string assetPath = ResolveSourceAssetPath(subject);
            if (string.IsNullOrEmpty(assetPath))
            {
                _status = "This needs a prefab source. For maps, use the Map exporter's build flow.";
                return;
            }

            if (!TryTagToModType(_modTypeTag, out DemiModBase.ModType modType))
            {
                _status = "Unknown mod type. Open this window from an exporter so the type tag is set.";
                return;
            }

            if (_mode == Mode.CreateNew && _logo == null)
            {
                _status = "A logo is required to create a new mod. Use \"Snap Logo\" in Details.";
                return;
            }

            // Run the export gate now. The queued job may run after a reload with no one there to answer a dialog.
            if (!DemiModExportGate.Approve(modType, subject, assetPath))
            {
                _status = "Upload cancelled, nothing was built. Fix the problems above (or press " +
                          "\"Check My Mod\" to see them again) and try again.";
                CheckMyMod();   // show the problems in the Preflight list
                return;
            }

            DemiModUploadRequest request = BuildRequest();
            long existingId = _mode == Mode.UpdateExisting && SelectedMod != null ? (long)SelectedMod.Id : 0;

            DemiMod.Pipeline.DemiModBuildPipeline.EnqueueBuildAndUpload(
                modType, assetPath, subject.name, platforms, request, existingId, _version, _changelog);

            _status = $"Queued {string.Join(" + ", platforms)} build + upload for '{subject.name}'. " +
                      "Watch the Console for [DemiModPipeline]; a target switch triggers an expected reload.";
        }

        static string ResolveSourceAssetPath(GameObject subject)
        {
            if (subject == null) return null;

            string path = AssetDatabase.GetAssetPath(subject);
            if (!string.IsNullOrEmpty(path)) return path; // already a prefab asset

            UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(subject);
            return src != null ? AssetDatabase.GetAssetPath(src) : null;
        }

        static bool TryTagToModType(string tag, out DemiModBase.ModType type)
        {
            switch (tag)
            {
                case "Player Avatar": type = DemiModBase.ModType.Avatar; return true;
                case "Map":           type = DemiModBase.ModType.Map;    return true;
                case "Enemy Avatar":  type = DemiModBase.ModType.Enemy;  return true;
                case "Weapon":        type = DemiModBase.ModType.Weapon; return true;
                case MusicTag:        type = DemiModBase.ModType.Audio;  return true;
                case AudioSfxTag:     type = DemiModBase.ModType.Audio;  return true;
                default:              type = DemiModBase.ModType.Weapon; return false;
            }
        }

        // Tag names must match the ones set up on mod.io, since the game matches tags by name.
        public const string VersionTag = "3.0+ Mod";
        public const string MusicTag = "Music";
        public const string AudioSfxTag = "Audio SFX";
        const string LegacyAudioTag = "AudioClip"; // not a valid mod.io tag, mod.io rejects the upload

        static readonly string[] AutoTags = { VersionTag, LegacyAudioTag };

        /// <summary>Tags added to every upload.</summary>
        static List<string> AutomaticTags() => new List<string> { VersionTag };

        /// <summary>The mod.io tag for an audio pack type.</summary>
        public static string AudioTagFor(DemiMod.Audio.AudioPackType type) =>
            type == DemiMod.Audio.AudioPackType.Music ? MusicTag : AudioSfxTag;

        void DrawPlatformBuilds()
        {
            DemiModEditorUI.SectionHeader("Platform Builds", DemiModEditorUI.FolderIcon);

            using (new EditorGUILayout.HorizontalScope())
            {
                _buildBaseName = EditorGUILayout.TextField("Build Base Name", _buildBaseName);
                if (GUILayout.Button("Find Folders", GUILayout.Width(90)))
                    ResolvePlatformPaths();
            }

            DrawPlatformRow("PCVR (Windows)", ref _includePcvr, ref _pcvrPath);
            DrawPlatformRow("Quest (Android)", ref _includeAndroid, ref _androidPath);

            _version = EditorGUILayout.TextField("Version", _version);
            if (_mode == Mode.UpdateExisting && _versionedForIndex == _selectedModIndex && SelectedMod?.File != null)
                EditorGUILayout.LabelField(" ", $"bumped from current v{SelectedMod.File.Version}, edit if needed", EditorStyles.miniLabel);

            EditorGUILayout.LabelField("Changelog (optional)");
            _changelog = EditorGUILayout.TextArea(_changelog, GUILayout.Height(40));
        }

        void DrawPlatformRow(string label, ref bool include, ref string path)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                include = EditorGUILayout.ToggleLeft(label, include, GUILayout.Width(140));
                using (new EditorGUI.DisabledScope(!include))
                {
                    path = EditorGUILayout.TextField(path);
                    if (GUILayout.Button("...", GUILayout.Width(28)))
                    {
                        string picked = EditorUtility.OpenFolderPanel($"Select {label} build folder", path, "");
                        if (!string.IsNullOrEmpty(picked)) path = picked;
                    }
                }
            }

            if (include && !string.IsNullOrEmpty(path) && !Directory.Exists(path))
                EditorGUILayout.HelpBox($"Folder not found: {path}", MessageType.Error);
        }

        void DrawPreflight()
        {
            DemiModEditorUI.SectionHeader("Preflight", DemiModEditorUI.CheckIcon);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button("Check My Mod", DemiModEditorUI.CheckIcon, 22))
                    CheckMyMod();
                if (DemiModEditorUI.Button("Fix Materials to URP", DemiModEditorUI.CogIcon, 22))
                    FixMaterials();
            }

            if (_issues == null) return;

            List<DemiModIssue> list = _issues; // stable ref; a Fix may reassign _issues
            for (int i = 0; i < list.Count; i++)
            {
                DemiModIssue issue = list[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    MessageType mt = issue.Severity switch
                    {
                        DemiModSeverity.Error => MessageType.Error,
                        DemiModSeverity.Warning => MessageType.Warning,
                        _ => MessageType.Info,
                    };

                    // Mark which problems block the build and which only ask for confirmation.
                    string prefix = issue.Fatal ? "Can't build: "
                                  : issue.Severity == DemiModSeverity.Error ? "Problem: "
                                  : "";
                    EditorGUILayout.HelpBox(prefix + issue.Message, mt);

                    if (issue.Fix != null &&
                        GUILayout.Button(issue.FixLabel ?? "Fix", GUILayout.Width(85), GUILayout.Height(38)))
                    {
                        issue.Fix();
                        CheckMyMod();
                        break;
                    }
                }
            }
        }

        void DrawBuildButtons()
        {
            bool onAndroid = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
            string active = onAndroid ? "Quest (Android)" : "PCVR (Windows)";
            DemiModEditorUI.Ticker($"Active build target: {active}. Building only the active target skips the switch and reload.");

            GUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button("Build PCVR Only & Upload", DemiModEditorUI.UploadIcon, 30))
                    BuildAndUpload(new[] { "Windows" });
                if (DemiModEditorUI.Button("Build Quest Only & Upload", DemiModEditorUI.QuestIcon, 30))
                    BuildAndUpload(new[] { "Android" });
            }

            GUILayout.Space(4);
            if (DemiModEditorUI.AccentButton("Build Both Platforms & Upload", DemiModEditorUI.QuestIcon, 34))
            {
                string current = onAndroid ? "Android" : "Windows";
                string other = onAndroid ? "Windows" : "Android";
                BuildAndUpload(new[] { current, other }); // active first, so only one switch
            }
            EditorGUILayout.LabelField(" ", "Single-platform avoids the build-target switch when it matches the active target.", EditorStyles.miniLabel);

            DemiModBase.AddLineAndSpace();
            string verb = _mode == Mode.CreateNew ? "Create & Upload (use pre-built folders)" : "Upload Update (use pre-built folders)";
            if (DemiModEditorUI.Button(verb, DemiModEditorUI.FolderIcon, 24))
                Upload();
        }

        async void SendLoginCode()
        {
            _authBusy = true;
            _status = "Requesting security code email...";

            Error error;
            try
            {
                error = await DemiModioService.StartEmailLoginAsync(_email.Trim());
            }
            catch (Exception e)
            {
                _status = $"Login failed: {e.Message}";
                _authBusy = false;
                return;
            }

            _authBusy = false;
            _securityCode = "";

            if (error)
            {
                _status = $"Login failed: {error}";
            }
            else
            {
                _status = $"Signed in as {DemiModioService.CurrentUsername}.";
                RefreshStats();
                RefreshMyMods();
            }

            Repaint();
        }

        async void LogOut()
        {
            _busy = true;
            await DemiModioService.LogoutAsync();
            _busy = false;
            _statsState = StatsState.NotLoaded;
            _stats = DemiModCreatorStats.Empty;
            _myMods.Clear();
            _myModLabels = Array.Empty<string>();
            _step = 0;
            _loadedLogoModId = -1;
            if (_selectedModLogo != null) { UnityEngine.Object.DestroyImmediate(_selectedModLogo); _selectedModLogo = null; }
            _status = "Logged out.";
            Repaint();
        }

        async void RefreshStats()
        {
            if (!DemiModioService.IsAuthenticated) return;
            _statsState = StatsState.Loading;

            (Error error, DemiModCreatorStats stats) = await DemiModioService.GetCreatorStatsAsync();

            if (!error) _stats = stats;
            _statsState = StatsState.Loaded;
            Repaint();
        }

        async void RefreshMyMods()
        {
            _loadingMyMods = true;
            _status = "Loading your mods...";

            (Error error, IReadOnlyList<Mod> mods) = await DemiModioService.GetMyModsAsync();

            _loadingMyMods = false;
            if (error)
            {
                _status = $"Couldn't load your mods: {error}";
                return;
            }

            _myMods.Clear();
            _myMods.AddRange(mods);
            _myModLabels = _myMods.Select(m => $"{m.Name} (id {(long)m.Id})").ToArray();
            _selectedModIndex = Mathf.Clamp(_selectedModIndex, 0, Math.Max(0, _myModLabels.Length - 1));
            _versionedForIndex = -1; // refill the version for the new selection
            _status = $"Loaded {_myMods.Count} mod(s).";
        }

        /// <summary>Adds one to the last number of a version, so 1.0.3 becomes 1.0.4.</summary>
        static string BumpPatch(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return "1.0.0";

            string[] parts = version.Trim().Split('.');
            if (parts.Length > 0 && int.TryParse(parts[^1], out int last))
            {
                parts[^1] = (last + 1).ToString();
                return string.Join(".", parts);
            }

            return version; // not a number, leave it for the user
        }

        List<DemiModPlatformBuild> BuildList()
        {
            var builds = new List<DemiModPlatformBuild>();

            if (_includePcvr && Directory.Exists(_pcvrPath))
                builds.Add(new DemiModPlatformBuild
                {
                    Platform = ModfileBuilder.Platform.Windows,
                    DirectoryPath = _pcvrPath,
                    Version = _version,
                    Changelog = _changelog,
                });

            if (_includeAndroid && Directory.Exists(_androidPath))
                builds.Add(new DemiModPlatformBuild
                {
                    Platform = ModfileBuilder.Platform.Android,
                    DirectoryPath = _androidPath,
                    Version = _version,
                    Changelog = _changelog,
                });

            return builds;
        }

        DemiModUploadRequest BuildRequest()
        {
            string logoPath = null;
            if (_logo != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(_logo);
                if (!string.IsNullOrEmpty(assetPath))
                    logoPath = Path.GetFullPath(assetPath);
            }

            var tagSet = new List<string>();
            if (!string.IsNullOrEmpty(_modTypeTag) && _modTypeTag != LegacyAudioTag) tagSet.Add(_modTypeTag);
            tagSet.AddRange(AutomaticTags());
            // Typed tags can't replace or repeat the automatic ones.
            tagSet.AddRange(_tagsCsv.Split(',').Select(t => t.Trim())
                                    .Where(t => !string.IsNullOrEmpty(t) && !AutoTags.Contains(t, StringComparer.OrdinalIgnoreCase)));
            string[] tags = tagSet
                            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
                            .Select(g => g.First())
                            .ToArray();

            return new DemiModUploadRequest
            {
                Name = _name,
                Summary = _summary,
                Description = _description,
                LogoFilePath = logoPath,
                GalleryFilePaths = _galleryPaths.Select(p => Path.GetFullPath(p)).ToArray(),
                Tags = tags,
                Visible = _visible,
                MetadataBlob = TypeMetadataBlob(_modTypeTag),
            };
        }

        /// <summary>Writes the mod type into the mod.io metadata, which the game reads when the tag doesn't give it.</summary>
        static string TypeMetadataBlob(string modTypeTag)
        {
            if (string.IsNullOrEmpty(modTypeTag)) return null;

            string type;
            switch (modTypeTag)
            {
                case "Player Avatar": type = "Avatar"; break;
                case "Map":           type = "Map"; break;
                case "Enemy Avatar":  type = "Enemy"; break;
                case "Weapon":        type = "Weapon"; break;
                case MusicTag:
                case AudioSfxTag:
                case LegacyAudioTag:  type = "AudioClip"; break;
                default: return null;
            }
            return "demigodModType=" + type;
        }

        async void Upload()
        {
            List<DemiModPlatformBuild> builds = BuildList();
            if (builds.Count == 0)
            {
                _status = "No valid platform build folders selected.";
                return;
            }

            DemiModUploadRequest request = BuildRequest();

            _busy = true;
            _status = _mode == Mode.CreateNew ? "Creating mod and uploading builds..." : "Uploading update...";

            try
            {
                Error error;
                Mod mod;

                if (_mode == Mode.CreateNew)
                {
                    (error, mod) = await DemiModioService.CreateModAsync(request, builds);
                }
                else
                {
                    if (SelectedMod == null)
                    {
                        _status = "Select one of your mods to update (use Refresh).";
                        _busy = false;
                        return;
                    }

                    (error, mod) = await DemiModioService.UpdateModAsync(SelectedMod, request, builds);
                }

                _status = error
                    ? $"Upload failed: {error}"
                    : $"Success: '{mod?.Name}' (id {(mod != null ? (long)mod.Id : 0)}) uploaded {builds.Count} platform build(s).";

                if (!error)
                    RefreshStats();
            }
            catch (Exception e)
            {
                _status = $"Upload threw: {e.Message}";
            }
            finally
            {
                _busy = false;
                Repaint();
            }
        }
    }
}
#endif
