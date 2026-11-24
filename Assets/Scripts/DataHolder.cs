using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>Links a mod.io mod id to the source asset it was built from.</summary>
[System.Serializable]
public class ModSourceLink
{
    public long modId;

    [Tooltip("Asset GUID of the prefab (avatar/enemy/weapon) or scene (map) this mod is built from.")]
    public string sourceGuid;
}

[CreateAssetMenu (fileName = "DataHolder", menuName = "Data Holder")]
public class DataHolder : ScriptableObject
{
    public string userDefinedModsLocation;
    
    public string lastAddressableBuildPath;
    
    
    [Header("Avatar Mod Data")]

    public GameObject handPoseCopierGameObject;
    public string handPoseBuildLocation;

    public GameObject lastPlayerAvatarPrefab;
    public string lastPlayerAvatarName;

    
    
    [Header("Enemy Mod Data")]

    public GameObject lastEnemyModel;
    public string lastEnemyModelName;
    
    public GameObject lastRagdollRoot;
    public string lastRagdollRootName;
    
    [FormerlySerializedAs("lastEnemyAvatarPrefab")] public GameObject lastEnemyAvatarFinalPrefab;
    [FormerlySerializedAs("lastEnemyAvatarName")] public string lastEnemyAvatarRootName;
    
    
    
    [Header("Weapon Mod Data")]
    public GameObject lastWeaponModel;
    public string lastWeaponModelName;
    
    
    public WeaponMod lastWeaponModScript;
    public GameObject lastWeaponModRoot;
    public string lastWeaponModRootName;
    
    public GameObject lastWeaponFinalPrefab;
    public string lastWeaponPrefabName;
    
    
    
    
    [Header("Mod Sync (bulk convert)")]

    /// <summary>Confirmed mod-to-source links, stored by GUID so moving or renaming an asset keeps the link.</summary>
    public List<ModSourceLink> modSourceLinks = new List<ModSourceLink>();

    public string GetSourceGuidForMod(long modId)
    {
        for (int i = 0; i < modSourceLinks.Count; i++)
            if (modSourceLinks[i] != null && modSourceLinks[i].modId == modId)
                return modSourceLinks[i].sourceGuid;
        return null;
    }

    /// <summary>Saves the source for a mod, or clears it when sourceGuid is empty.</summary>
    public void SetSourceGuidForMod(long modId, string sourceGuid)
    {
        for (int i = 0; i < modSourceLinks.Count; i++)
        {
            if (modSourceLinks[i] == null || modSourceLinks[i].modId != modId) continue;

            if (string.IsNullOrEmpty(sourceGuid)) modSourceLinks.RemoveAt(i);
            else modSourceLinks[i].sourceGuid = sourceGuid;
            return;
        }

        if (!string.IsNullOrEmpty(sourceGuid))
            modSourceLinks.Add(new ModSourceLink { modId = modId, sourceGuid = sourceGuid });
    }

    public string GetUserDefinedModsLocation()
    {
        if (string.IsNullOrEmpty(userDefinedModsLocation))
        {
            Debug.Log("User Defined Mods Location is empty. Setting to default location: ");

            userDefinedModsLocation = Application.persistentDataPath;
        }

        return userDefinedModsLocation;
    }
}
