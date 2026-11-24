#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

/// <summary>
/// Builds a mod's Addressables from an asset or scene path, so a build can continue after a platform switch.
/// Labels, load paths and folder names match the regular build so published mods stay compatible.
/// </summary>
public static partial class DemiModBase
{
    /// <summary>The Addressables label / mod.io type tag for a given mod type.</summary>
    public static string GetModLabel(ModType modType)
    {
        DemiModConfig cfg = DemiModConfig.Instance;
        switch (modType)
        {
            case ModType.Avatar: return cfg.avatarLabel;
            case ModType.Map:    return cfg.mapLabel;
            case ModType.Enemy:  return cfg.enemyLabel;
            case ModType.Weapon: return cfg.weaponLabel;
            case ModType.Audio:  return cfg.audioLabel;
            default:             return "";
        }
    }

    /// <summary>True while a queued pipeline job is building, so no dialogs should open.</summary>
    public static bool UnattendedBuild;

    /// <summary>
    /// Saves unsaved open scenes before a build, since Addressables won't build with them. Asks once when someone is at
    /// the editor and saves on its own for unattended builds.
    /// </summary>
    public static bool PrepareOpenScenesForBuild(out string problem)
    {
        problem = null;
        var dirty = new List<UnityEngine.SceneManagement.Scene>();
        for (int i = 0; i < UnityEditor.SceneManagement.EditorSceneManager.sceneCount; i++)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetSceneAt(i);
            if (scene.isLoaded && scene.isDirty) dirty.Add(scene);
        }
        if (dirty.Count == 0) return true;

        bool unattended = Application.isBatchMode || UnattendedBuild || DemiMod.EditorUI.DemiModExportGate.SuppressPrompts;
        if (!unattended)
        {
            if (UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return true;
            problem = "the open scene has unsaved changes and saving was cancelled (the build needs saved scenes).";
            return false;
        }

        var untitled = dirty.Where(s => string.IsNullOrEmpty(s.path)).ToList();
        if (untitled.Count > 0)
        {
            problem = "an untitled scene has unsaved changes. Save it once (File > Save As) or close it, then build again.";
            return false;
        }

        foreach (var scene in dirty)
        {
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[DemiModPipeline] Saved scene '{scene.path}' before building (Addressables cannot build with unsaved scenes).");
        }
        return true;
    }

    /// <summary>
    /// Builds one platform's Addressables for a prefab or scene path and returns the output folder.
    /// The editor must already be on <paramref name="buildTarget"/>.
    /// </summary>
    public static string BuildAddressableForPlatform(ModType modType, string finalPath, string rawTargetName, BuildTarget buildTarget)
    {
        if (!PrepareOpenScenesForBuild(out string sceneProblem))
        {
            Debug.LogError("[DemiModPipeline] Build cancelled: " + sceneProblem);
            return null;
        }

        DemiModConfig cfg = DemiModConfig.Instance;
        string label = GetModLabel(modType);

        // Strip the label prefix and clamp the length so bundle names match previously shipped mods.
        string targetNameWithoutLabel = rawTargetName.Replace(label + " - ", "");

        // Folder name is a readable prefix plus a short hash of the full name, so similar names don't share a folder
        // and long names stay under the Windows path limit.
        string folderName = label + " - " + ShortUniqueName(targetNameWithoutLabel);

        if (targetNameWithoutLabel.Length > cfg.modNameMaxLength)
            targetNameWithoutLabel = targetNameWithoutLabel.Substring(0, cfg.modNameMaxLength);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var group = settings.FindGroup(cfg.defaultLocalGroupName);
        var guid = AssetDatabase.AssetPathToGUID(finalPath);

        if (group == null || string.IsNullOrEmpty(guid))
        {
            Debug.LogError($"[DemiModPipeline] Could not resolve addressable group/guid for '{finalPath}'. Aborting build.");
            return null;
        }

        // Unique shader and script bundle names so mods don't conflict.
        string stamp = DateTime.Now.Day.ToString() + DateTime.Now.Minute + DateTime.Now.Second;
        settings.BuiltInBundleNaming = BuiltInBundleNaming.Custom;
        settings.BuiltInBundleCustomNaming = targetNameWithoutLabel + "_S_" + stamp;
        settings.MonoScriptBundleNaming = MonoScriptBundleNaming.Custom;
        settings.MonoScriptBundleCustomNaming = targetNameWithoutLabel + "_M_" + stamp;

        foreach (AddressableAssetEntry entry in group.entries.ToList())
            group.RemoveAssetEntry(entry);

        // Audio packs put each clip in its own bundle so the game can load one clip at a time.
        // Everything else is a single prefab entry.
        var schema = group.GetSchema<BundledAssetGroupSchema>();
        var originalBundleMode = schema != null ? schema.BundleMode : BundledAssetGroupSchema.BundlePackingMode.PackTogether;
        var originalBundleNaming = schema != null ? schema.BundleNaming : BundledAssetGroupSchema.BundleNamingStyle.AppendHash;

        // Name bundle files by hash only to keep paths short. The game finds bundles through the catalog.
        if (schema != null) schema.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.OnlyHash;
        var audioPack = modType == ModType.Audio
            ? AssetDatabase.LoadAssetAtPath<GameObject>(finalPath)?.GetComponent<DemiMod.Audio.AudioPackManifest>()
            : null;

        List<AddressableAssetEntry> entriesAdded;
        if (audioPack != null)
        {
            entriesAdded = AddAudioPackEntries(settings, group, audioPack, guid);
            if (entriesAdded == null) return null;
            if (schema != null) schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
        }
        else
        {
            var e = settings.CreateOrMoveEntry(guid, group, false, false);
            entriesAdded = new List<AddressableAssetEntry> { e };
            e.SetLabel(label, true, true, false);
        }

        group.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entriesAdded, false, true);
        settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, entriesAdded, true, false);

        string modsRoot = GetDataHolder().userDefinedModsLocation;
        string buildPath;

        if (buildTarget == BuildTarget.Android)
        {
            buildPath = modsRoot + "/" + folderName + " - Android";
            settings.profileSettings.SetValue(settings.activeProfileId, cfg.localLoadPathKey, cfg.androidLoadPath);
        }
        else
        {
            buildPath = modsRoot + "/" + folderName + " - PCVR";
            settings.profileSettings.SetValue(settings.activeProfileId, cfg.localLoadPathKey, cfg.windowsLoadPath);
        }

        GetDataHolder().lastAddressableBuildPath = buildPath;
        EditorUtility.SetDirty(GetDataHolder());

        if (Directory.Exists(buildPath))
        {
            foreach (FileInfo file in new DirectoryInfo(buildPath).GetFiles())
                file.Delete();
        }
        else
        {
            Directory.CreateDirectory(buildPath);
        }

        settings.profileSettings.SetValue(settings.activeProfileId, cfg.localBuildPathKey, buildPath);

        AddressablesPlayerBuildResult result;
        try
        {
            AddressableAssetSettings.CleanPlayerContent(settings.ActivePlayerDataBuilder);
            AddressableAssetSettings.BuildPlayerContent(out result);
        }
        finally
        {
            // Restore the shared group settings.
            if (schema != null)
            {
                schema.BundleMode = originalBundleMode;
                schema.BundleNaming = originalBundleNaming;
            }
        }

        if (result != null && !string.IsNullOrEmpty(result.Error))
        {
            Debug.LogError($"[DemiModPipeline] Addressables build error for {buildTarget}: {result.Error}");
            return null;
        }

        Debug.Log($"[DemiModPipeline] Built {modType} ({buildTarget}) to {buildPath}");
        return buildPath;
    }

    const int FolderNameReadableChars = 20;

    /// <summary>Returns the first 20 safe characters of the name plus a short hash of the full name.</summary>
    public static string ShortUniqueName(string name)
    {
        string full = (name ?? "").Trim();
        string safe = string.Join("_", full.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safe.Length > FolderNameReadableChars) safe = safe.Substring(0, FolderNameReadableChars).TrimEnd();

        using (var md5 = System.Security.Cryptography.MD5.Create())
        {
            byte[] hash = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(full));
            return safe + "_" + BitConverter.ToString(hash, 0, 3).Replace("-", "").ToLowerInvariant();
        }
    }


    /// <summary>
    /// Optimizes an audio pack's clips and adds the manifest and each clip as separate entries. Each clip's address and
    /// length go into the manifest so the game can list the pack without loading audio.
    /// </summary>
    static List<AddressableAssetEntry> AddAudioPackEntries(AddressableAssetSettings settings, AddressableAssetGroup group,
        DemiMod.Audio.AudioPackManifest manifest, string manifestGuid)
    {
        DemiModConfig cfg = DemiModConfig.Instance;

        var problems = DemiMod.EditorUI.DemiModAudioOptimizer.FindProblems(manifest, out _);
        if (problems.Count > 0)
        {
            Debug.LogError("[DemiModPipeline] Audio pack cannot be built:\n- " + string.Join("\n- ", problems));
            return null;
        }

        DemiMod.EditorUI.DemiModAudioOptimizer.Optimize(manifest);

        var added = new List<AddressableAssetEntry>();
        foreach (var entry in manifest.entries)
        {
            string clipPath = AssetDatabase.GUIDToAssetPath(entry.editorClipGuid);
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
            // The address is the clip id, a GUID, so it is unique and MasterAudio can load it on its own.
            entry.address = entry.clipId;
            entry.durationSeconds = clip.length;

            var clipEntry = settings.CreateOrMoveEntry(entry.editorClipGuid, group, false, false);
            clipEntry.address = entry.address;
            clipEntry.SetLabel(cfg.audioPackClipLabel, true, true, false);
            added.Add(clipEntry);
        }

        manifest.formatVersion = DemiMod.Audio.AudioPackManifest.CurrentFormatVersion;
        EditorUtility.SetDirty(manifest);
        EditorUtility.SetDirty(manifest.gameObject);
        AssetDatabase.SaveAssets();

        var manifestEntry = settings.CreateOrMoveEntry(manifestGuid, group, false, false);
        manifestEntry.SetLabel(cfg.audioPackLabel, true, true, false);
        added.Insert(0, manifestEntry);

        return added;
    }
}
#endif
