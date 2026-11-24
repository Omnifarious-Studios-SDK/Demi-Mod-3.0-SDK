#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DemiMod.Audio;
using DemiMod.EditorUI;
using DemiMod.ModioIntegration;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Window for creating and building music and sound effect packs.
/// </summary>
// Each clip builds as its own bundle, so the game only loads what it plays and players can mix clips
// from different packs.
public class DemiModAudioPackExporter : EditorWindow
{
    const string PacksFolder = "Assets/MODS/Audio";

    GameObject _packPrefab;
    string _newPackName = "My Audio Pack";
    Vector2 _scroll;
    string _status = "";
    List<DemiModAudioOptimizer.ClipReport> _lastReport;

    [MenuItem("Project Demigod/Audio Mod Exporter")]
    public static void ShowWindow()
    {
        GetWindow<DemiModAudioPackExporter>("Audio Mod Exporter");
    }

    AudioPackManifest Manifest => _packPrefab != null ? _packPrefab.GetComponent<AudioPackManifest>() : null;

    void OnGUI()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        DrawPackPicker();

        AudioPackManifest manifest = Manifest;
        if (manifest != null)
        {
            EditorGUILayout.Space(8);
            DrawPackDetails(manifest);
            EditorGUILayout.Space(8);
            DrawClipList(manifest);
            EditorGUILayout.Space(8);
            DrawChecks(manifest);
            EditorGUILayout.Space(8);
            DrawBuild(manifest);
        }

        if (!string.IsNullOrEmpty(_status))
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox(_status, MessageType.Info);
        }

        EditorGUILayout.EndScrollView();
    }

    void DrawPackPicker()
    {
        EditorGUILayout.LabelField("1. Pack", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "A pack is either music or sound effects, with one or many clips. Players can mix clips from any packs " +
            "they download into their own playlists and sound choices, so small packs are fine.", MessageType.None);

        var picked = (GameObject)EditorGUILayout.ObjectField("Existing Pack", _packPrefab, typeof(GameObject), false);
        if (picked != _packPrefab)
        {
            if (picked == null || picked.GetComponent<AudioPackManifest>() != null) _packPrefab = picked;
            else _status = "That object is not an audio pack. Pick a pack made with this window, or create a new one.";
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            _newPackName = EditorGUILayout.TextField("New Pack Name", _newPackName);
            if (GUILayout.Button("Create New Pack", GUILayout.Width(130)))
                CreatePack(_newPackName);
        }
    }

    void CreatePack(string packName)
    {
        _packPrefab = CreateOrOpenPack(packName, out bool existed);
        if (_packPrefab == null)
            _status = "Give the pack a name first.";
        else if (existed)
            _status = $"A pack named '{_packPrefab.name}' already exists, so it was opened instead.";
        else
            _status = $"Created {AssetDatabase.GetAssetPath(_packPrefab)}. Choose Music or Sound Effects, then drag your audio files in.";
    }

    /// <summary>Creates the pack prefab under Assets/MODS/Audio, or opens it if it already exists.</summary>
    public static GameObject CreateOrOpenPack(string packName, out bool existed)
    {
        existed = false;
        packName = string.Join("_", (packName ?? "").Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrEmpty(packName)) return null;

        string folder = PacksFolder + "/" + packName;
        if (!AssetDatabase.IsValidFolder(PacksFolder)) AssetDatabase.CreateFolder("Assets/MODS", "Audio");
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(PacksFolder, packName);

        string path = folder + "/" + packName + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null)
        {
            existed = true;
            return existing;
        }

        var go = new GameObject(packName);
        var manifest = go.AddComponent<AudioPackManifest>();
        manifest.packName = packName;
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        DestroyImmediate(go);
        return prefab;
    }

    void DrawPackDetails(AudioPackManifest manifest)
    {
        EditorGUILayout.LabelField("2. Details", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();

        var type = (AudioPackType)EditorGUILayout.EnumPopup(
            new GUIContent("Pack Type", "Music or Sound Effects. Decides how the game uses it and its mod.io tag."),
            manifest.packType);
        string packName = EditorGUILayout.TextField("Pack Name", manifest.packName);
        string author = EditorGUILayout.TextField("Author", manifest.author);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(manifest, "Edit audio pack");
            manifest.packType = type;
            manifest.packName = packName;
            manifest.author = author;
            Save(manifest);
        }

        EditorGUILayout.HelpBox(manifest.packType == AudioPackType.Music
            ? "Music: players add these tracks to their own playlists for traveling, combat and the menu."
            : "Sound Effects: players assign these to game sounds (web shots, punches, powers, impacts, UI and more).",
            MessageType.None);
    }

    void DrawClipList(AudioPackManifest manifest)
    {
        EditorGUILayout.LabelField($"3. Clips ({manifest.entries.Count})", EditorStyles.boldLabel);

        Rect drop = GUILayoutUtility.GetRect(0, 44, GUILayout.ExpandWidth(true));
        GUI.Box(drop, "Drag audio files here (or select them in the Project window and press Add Selected)",
            EditorStyles.helpBox);
        HandleDrop(drop, manifest);

        if (GUILayout.Button("Add Selected"))
            AddClips(manifest, Selection.objects.OfType<AudioClip>());

        bool music = manifest.packType == AudioPackType.Music;
        int remove = -1, moveUp = -1;

        for (int i = 0; i < manifest.entries.Count; i++)
        {
            AudioPackEntry entry = manifest.entries[i];
            string path = AssetDatabase.GUIDToAssetPath(entry.editorClipGuid);
            var clip = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(path);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.ObjectField(clip, typeof(AudioClip), false);
                    EditorGUILayout.LabelField(clip != null ? $"{clip.length:F1} s" : "Missing", GUILayout.Width(60));
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button("Up", GUILayout.Width(36))) moveUp = i;
                    if (GUILayout.Button("Remove", GUILayout.Width(64))) remove = i;
                }

                EditorGUI.BeginChangeCheck();
                string title = EditorGUILayout.TextField("Title", entry.title);
                string artist = music ? EditorGUILayout.TextField("Artist", entry.artist) : entry.artist;
                float volume = EditorGUILayout.Slider("Volume", entry.volume, 0f, 1f);
                bool loop = !music ? EditorGUILayout.Toggle(new GUIContent("Loop",
                    "Repeat while playing, for sounds like engine hums or ambience."), entry.loop) : entry.loop;
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(manifest, "Edit audio clip");
                    entry.title = title;
                    entry.artist = artist;
                    entry.volume = volume;
                    entry.loop = loop;
                    Save(manifest);
                }
            }
        }

        if (remove >= 0)
        {
            Undo.RecordObject(manifest, "Remove audio clip");
            manifest.entries.RemoveAt(remove);
            Save(manifest);
        }
        else if (moveUp > 0)
        {
            Undo.RecordObject(manifest, "Reorder audio clip");
            (manifest.entries[moveUp - 1], manifest.entries[moveUp]) = (manifest.entries[moveUp], manifest.entries[moveUp - 1]);
            Save(manifest);
        }
    }

    void HandleDrop(Rect area, AudioPackManifest manifest)
    {
        Event e = Event.current;
        if (!area.Contains(e.mousePosition)) return;
        if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;

        var clips = DragAndDrop.objectReferences.OfType<AudioClip>().ToList();
        DragAndDrop.visualMode = clips.Count > 0 ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;

        if (e.type == EventType.DragPerform && clips.Count > 0)
        {
            DragAndDrop.AcceptDrag();
            AddClips(manifest, clips);
        }

        e.Use();
    }

    void AddClips(AudioPackManifest manifest, IEnumerable<AudioClip> clips)
    {
        int added = AddClipsToPack(manifest, clips);
        _status = added > 0 ? $"Added {added} clip(s)." : "No new audio files to add (already in the pack, or not audio).";
    }

    /// <summary>Adds clips that are not already in the pack and returns how many were added.</summary>
    public static int AddClipsToPack(AudioPackManifest manifest, IEnumerable<AudioClip> clips)
    {
        int added = 0;
        Undo.RecordObject(manifest, "Add audio clips");

        foreach (AudioClip clip in clips)
        {
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(clip));
            if (string.IsNullOrEmpty(guid) || manifest.entries.Any(x => x.editorClipGuid == guid)) continue;

            manifest.entries.Add(new AudioPackEntry
            {
                // Never change this id. Playlists and sound choices remember clips by it.
                clipId = Guid.NewGuid().ToString("N"),
                title = ObjectNames.NicifyVariableName(clip.name),
                artist = manifest.packType == AudioPackType.Music ? manifest.author : "",
                volume = 1f,
                durationSeconds = clip.length,
                editorClipGuid = guid,
            });
            added++;
        }

        Save(manifest);
        return added;
    }

    void DrawChecks(AudioPackManifest manifest)
    {
        EditorGUILayout.LabelField("4. Check", EditorStyles.boldLabel);

        List<string> errors = DemiModAudioOptimizer.FindProblems(manifest, out List<string> warnings);
        foreach (string error in errors) EditorGUILayout.HelpBox(error, MessageType.Error);
        foreach (string warning in warnings.Distinct()) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        if (errors.Count == 0 && warnings.Count == 0)
            EditorGUILayout.HelpBox("Ready to build.", MessageType.None);

        if (GUILayout.Button("Optimize Clips Now (also runs automatically on every build)"))
        {
            _lastReport = DemiModAudioOptimizer.Optimize(manifest);
            _status = $"Optimized {_lastReport.Count} clip(s); {_lastReport.Count(r => r.changed)} needed new settings.";
        }

        if (_lastReport != null)
        {
            foreach (var row in _lastReport)
                EditorGUILayout.LabelField(row.title,
                    $"{row.seconds:F1} s, {(row.channels == 1 ? "mono" : "stereo")}, {row.frequency / 1000f:F1} kHz: {row.setting}");
        }
    }

    void DrawBuild(AudioPackManifest manifest)
    {
        EditorGUILayout.LabelField("5. Build and Upload", EditorStyles.boldLabel);
        BuildTarget target = EditorUserBuildSettings.activeBuildTarget;

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button($"Build for {(target == BuildTarget.Android ? "Quest (Android)" : "PCVR")}", GUILayout.Height(28)))
                Build(manifest, target);

            if (GUILayout.Button("Upload to mod.io...", GUILayout.Height(28)))
                DemiModioUploadWindow.OpenForAudioPack(_packPrefab, manifest.packType);
        }

        EditorGUILayout.HelpBox("The mod.io window can build both PCVR and Quest and upload them in one go. Its mod " +
                                $"type tag is set from Pack Type ({DemiModioUploadWindow.AudioTagFor(manifest.packType)}).",
            MessageType.None);
    }

    void Build(AudioPackManifest manifest, BuildTarget target)
    {
        string path = AssetDatabase.GetAssetPath(_packPrefab);
        if (!DemiModExportGate.Approve(DemiModBase.ModType.Audio, _packPrefab, path))
        {
            _status = "Build cancelled. Fix the problems in the Check section and try again.";
            return;
        }

        string name = string.IsNullOrWhiteSpace(manifest.packName) ? _packPrefab.name : manifest.packName;
        string output = DemiModBase.BuildAddressableForPlatform(DemiModBase.ModType.Audio, path, name, target);
        _status = string.IsNullOrEmpty(output)
            ? "Build failed. See the Console for the reason."
            : $"Built {manifest.entries.Count} clip(s) to {output}";
    }

    static void Save(AudioPackManifest manifest)
    {
        EditorUtility.SetDirty(manifest);
        AssetDatabase.SaveAssetIfDirty(manifest.gameObject);
    }
}
#endif
