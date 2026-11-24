#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Modio;
using Modio.Users;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shared export functions used by every mod exporter.
/// </summary>
public static partial class DemiModBase
{
    public static DataHolder DataHolder;
    
    public static BuildTarget buildTarget = BuildTarget.StandaloneWindows64;
    
    /// <summary>
    /// Folder on this computer where built mods are stored.
    /// </summary>
    public static string modsFolderPath => GetDataHolder().GetUserDefinedModsLocation();
    
    // Where mod prefabs are saved in the project.
    public static string unityAssetsModsFolderPath => Application.dataPath + "/MODS";
    public static string unityAssetsAvatarModsFolderPath => unityAssetsModsFolderPath + "/Avatars";
    public static string unityAssetsMapModsFolderPath => unityAssetsModsFolderPath + "/Maps";
    public static string unityAssetsEnemyModsFolderPath => unityAssetsModsFolderPath + "/Enemies";
    
    public static string unityAssetsWeaponModsFolderPath => unityAssetsModsFolderPath + "/Weapons";
    
    
    
    // Comes from the DemiModConfig asset.
    public static string windowsbuildPath => DemiModConfig.Instance.windowsLoadPath;
    public static string editorBuildPath = "{UnityEngine.Application.persistentDataPath}/mod.io/04747/data/mods/{LOCAL_FILE_NAME}/";
    
    
    /// <summary>
    /// Folder where built mod files are stored.
    /// </summary>
    public static string exportPath => DemiModBase.FormatForFileExplorer(modsFolderPath);  
    
    
    // Scene
    public static Scene currentScene => SceneManager.GetActiveScene();
    
    
    
    private static UserProfile user;
    private static bool isAwaitingServerResponse = false;
     
    
    public static void ExportWindows(ModType modType, GameObject target) 
    {
        SwitchToWindows();
        BuildAddressable(BuildTarget.StandaloneWindows64, modType, target);
    }

    public static void ExportAndroid(ModType modType, GameObject target)
    {
        SwitchToAndroid();
        BuildAddressable(BuildTarget.Android, modType, target);
    }
    
    
    private static void BuildAddressable(BuildTarget buildTarget, ModType modType, GameObject target)
    {
        // Maps build from the active scene, everything else from its prefab.
        string finalPath;
        string rawTargetName;

        if (modType == ModType.Map)
        {
            finalPath = currentScene.path;
            rawTargetName = currentScene.name;
        }
        else
        {
            finalPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
            rawTargetName = target.name;
        }

        Debug.Log("Prefab/Scene relative to project path: " + finalPath);

        // Final check before building. It only blocks when there is nothing to build; other problems are explained.
        if (!DemiMod.EditorUI.DemiModExportGate.Approve(modType, target, finalPath))
            return;

        BuildAddressableForPlatform(modType, finalPath, rawTargetName, buildTarget);
    }
    
    
    
    public static void SwitchToWindows()
    {
        buildTarget = BuildTarget.StandaloneWindows64;
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.StandaloneWindows64;
    }
    
    public static void SwitchToAndroid()
    {
        buildTarget = BuildTarget.Android;
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.Android;
    }



    /// <summary>
    /// Returns Assets/MODS/&lt;type&gt;/&lt;modName&gt; and creates only the type folder.
    /// Use <see cref="EnsureModFolder"/> when you need the per-mod folder itself.
    /// </summary>
    public static string GetOrCreateModPath(ModType modType, string modName)
    {
        string typeFolder = ModTypeFolder(modType);
        if (string.IsNullOrEmpty(typeFolder))
            return "";

        if (!Directory.Exists(typeFolder))
        {
            Directory.CreateDirectory(typeFolder);
            AssetDatabase.Refresh();
        }

        return Path.Combine(typeFolder, modName ?? "");
    }

    /// <summary>Creates and returns the per-mod folder. Call it right before writing a file into it.</summary>
    public static string EnsureModFolder(ModType modType, string modName)
    {
        string path = GetOrCreateModPath(modType, modName);
        if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
        {
            Directory.CreateDirectory(path);
            AssetDatabase.Refresh();
        }

        return path;
    }

    static string ModTypeFolder(ModType modType)
    {
        switch (modType)
        {
            case ModType.Avatar:
                return unityAssetsAvatarModsFolderPath;
            case ModType.Enemy:
                return unityAssetsEnemyModsFolderPath;
            case ModType.Weapon:
                return unityAssetsWeaponModsFolderPath;
            default:
                // Maps are scenes and keep no per-mod prefab folder.
                return "";
        }
    }
    
    
        
    
    
    private static string Screenshot(string modName) 
    {
        var timestamp = System.DateTime.Now;
        var stampString = string.Format("_{0}-{1:00}-{2:00}_{3:00}-{4:00}-{5:00}", timestamp.Year, timestamp.Month, timestamp.Day, timestamp.Hour, timestamp.Minute, timestamp.Second);
        
        string screenshotFolder = Application.dataPath + "/Thumbnails/" + modName + "/";
        if (Directory.Exists(screenshotFolder))
        {
            //Directory.Delete(screenshotFolder, true);
        }
        else
        {
            Directory.CreateDirectory(screenshotFolder);
        }
        
        string screenshotPath = screenshotFolder + "/Screenshot" + stampString + ".png";

        RenderTexture screenTexture = new RenderTexture(1920, 1080, 16);
        Camera.allCameras[0].targetTexture = screenTexture;
        RenderTexture.active = screenTexture;
        Camera.allCameras[0].Render();
        Texture2D renderedTexture = new Texture2D(1920, 1080);
        renderedTexture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
        RenderTexture.active = null;
        byte[] byteArray = renderedTexture.EncodeToPNG();
        System.IO.File.WriteAllBytes(screenshotPath, byteArray);

        AssetDatabase.Refresh();

        return screenshotPath;
    }
    

    public static Transform FindChildRecursive(this Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name.Contains(name))
                return child;

            var result = child.FindChildRecursive(name);
            if (result != null)
                return result;
        }
        return null;
    }


    
    
    /// <summary>
    /// Returns the project's DataHolder, creating it if missing. It holds per-creator settings, so it isn't shipped.
    /// </summary>
    public static DataHolder GetDataHolder()
    {
        if (DataHolder)
            return DataHolder;

        DataHolder = Resources.Load<DataHolder>("DataHolder");
        if (DataHolder)
            return DataHolder;

        const string resourcesFolder = "Assets/Resources";
        const string assetPath = resourcesFolder + "/DataHolder.asset";

        if (!AssetDatabase.IsValidFolder(resourcesFolder))
            AssetDatabase.CreateFolder("Assets", "Resources");

        DataHolder = ScriptableObject.CreateInstance<DataHolder>();
        AssetDatabase.CreateAsset(DataHolder, assetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"[DemiMod] Created a new DataHolder at '{assetPath}'. " +
                  "Set your mods output folder in any exporter window before building.");

        return DataHolder;
    }
    
    
    public static string FormatPath(string path)
    {
        return path.Replace(" ", "").Replace(@"\", "/");
    }
    public static string FormatPathKeepSpaces(string path)
    {
        return path.Replace(@"\", "/");
    }
    public static string FormatForFileExplorer(string path)
    {
        return path.Replace("/", @"\");
    }
    
    
    public static void AddLineAndSpace()
    {
        if (DemiMod.EditorUI.DemiModEditorUI.ThemeEnabled)
        {
            DemiMod.EditorUI.DemiModEditorUI.Separator();
            return;
        }

        GUILayout.Space(10);
        DrawUILine(Color.blue);
        GUILayout.Space(10);
    }
    
    public static void DrawUILine(Color color, int thickness = 2, int padding = 10) 
    {
        Rect r = EditorGUILayout.GetControlRect(GUILayout.Height(padding + thickness));
        r.height = thickness;
        r.y += padding / 2;
        r.x -= 2;
        r.width += 6;
        EditorGUI.DrawRect(r, color);
    }
    
    
    public static void DisplayError(string title, string error) 
    {
        EditorUtility.DisplayDialog(title, error, "Ok", "");
    }

    public static bool DisplayWarning(string title, string warning) 
    {
        return EditorUtility.DisplayDialog(title, warning, "Continue", "Cancel");
    }
    
    private static void DeleteFolder(string path) 
    {
        if (!Directory.Exists(path))
            return;
        FileUtil.DeleteFileOrDirectory(path);
    }

    private static void CreateFolder(string path) 
    {
        Directory.CreateDirectory(path);
    }
    
    
    public enum ModType
    {
        Avatar,
        Map,
        Enemy,
        Weapon,

        // Add new types at the end only. Audio packs become MasterAudio groups and playlists in the game.
        Audio
    }
}


#endif
