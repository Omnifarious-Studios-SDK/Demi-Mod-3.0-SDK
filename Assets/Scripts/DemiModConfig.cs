using UnityEngine;

/// <summary>
/// Export settings for DemiMod: mod.io game id, Addressables keys, load paths and mod type labels.
/// Uses the defaults below if the Resources/DemiModConfig asset is missing.
/// </summary>
[CreateAssetMenu(fileName = "DemiModConfig", menuName = "Data Holder/DemiMod Config")]
public class DemiModConfig : ScriptableObject
{
    [Header("mod.io")]
    public long gameId = 4747;

    [Header("Addressables")]
    public string defaultLocalGroupName = "Default Local Group";
    public string localBuildPathKey = "Local.BuildPath";
    public string localLoadPathKey = "Local.LoadPath";

    [Tooltip("Max characters of the mod name used in bundle and catalog names.")]
    public int modNameMaxLength = 5;

    [Header("Load paths per platform. The game fills in {LOCAL_FILE_NAME} at load time")]
    public string windowsLoadPath = "C:/Users/Public/mod.io/4747/mods/{LOCAL_FILE_NAME}/";
    public string androidLoadPath = "{UnityEngine.Application.persistentDataPath}/mod.io/4747/mods/{LOCAL_FILE_NAME}/";

    [Header("Addressables labels and mod.io type tags")]
    public string avatarLabel = "Player Avatar";
    public string mapLabel = "Map";
    public string enemyLabel = "Enemy Avatar";
    public string weaponLabel = "Weapon";

    // Must stay "AudioClip". The game finds older audio mods by this key.
    public string audioLabel = "AudioClip";

    // Audio packs: the manifest prefab uses this label and each clip uses audioPackClipLabel.
    public string audioPackLabel = "AudioPack";
    public string audioPackClipLabel = "AudioPackClip";

    static DemiModConfig _instance;

    /// <summary>The project's config asset (Resources/DemiModConfig), or a default in-memory instance if none exists.</summary>
    public static DemiModConfig Instance
    {
        get
        {
            if (_instance == null) _instance = Resources.Load<DemiModConfig>("DemiModConfig");
            if (_instance == null) _instance = CreateInstance<DemiModConfig>();
            return _instance;
        }
    }
}
