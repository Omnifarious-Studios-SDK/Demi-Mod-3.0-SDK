#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

public class ProjectDemiModWeaponExporter : EditorWindow
{
    //public WeaponModType weaponModType = WeaponModType.MeshReplacement;
    
    // GameObject/mesh that the modder places into the export window.
    public GameObject originalWeaponModel;
    [FormerlySerializedAs("lastWeaponModel")] public GameObject lastOriginalWeaponModel;
    
    
    [Space(30)]
    [FormerlySerializedAs("weaponToMod")]  public GameObject weaponModel;
    
    public GameObject infusionMesh;
    public GameObject scaler;
    
    // Root to be created and parented to the weaponToMod. Grabbable and Damage scripts go here.
    public GameObject weaponToModRoot;
    public GameObject lastWeaponToModRoot;

    public WeaponMod weaponModScript;
    public WeaponType weaponType;
    private WeaponType lastWeaponType;
    
    private WeaponAbility weaponAbility;
    private WeaponAbility lastWeaponAbility;
    
    // Meshes from originalWeaponModel used by Auto-Add Colliders.
    private List<Collider> collidersToAutoAdd = new List<Collider>();
    
    // The final prefab asset that will be exported.
    private GameObject finalPrefab;
    
    private string weaponModName;

    // Swaps the tip and handle ends when placing markers.
    private bool flipWeaponTip;

    // Wizard
    public int weaponStep;
    static readonly string[] WeaponSteps = { "Make Weapon", "Tune", "Build & Publish" };
    public void SetWizardStep(int step) => weaponStep = Mathf.Clamp(step, 0, WeaponSteps.Length - 1);
    private GameObject lastWeaponModelGuard;   // last model seen by the drop check

    // Foldouts and the stat panel's SerializedObject.
    private bool showSourceAdvanced;
    private bool showToolsAdvanced;
    private bool showBuildAdvanced;
    private SerializedObject statsObject;
    private SerializedObject firearmObject;


    private void Awake()
    {
        if (buildTarget == BuildTarget.NoTarget)
            buildTarget = BuildTarget.StandaloneWindows64;
        
        GetDataHolder();
    }
    
    
    private void OnGUI()
    {
        #region Opening GUI
        
        EditorGUIUtility.labelWidth = 160;
        DemiMod.EditorUI.DemiModEditorUI.Header("Weapon Mod Exporter", "Build & publish a weapon to mod.io", DemiMod.EditorUI.DemiModEditorUI.Builtin("d_PreMatCube"));


        GUILayoutOption[] options = { GUILayout.MaxWidth(1000), GUILayout.MinWidth(250) };
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, options);

        #endregion
        
        #region Mod Storage Locations
        
        if (!dataHolder)
            GetDataHolder();

        DemiMod.EditorUI.DemiModExporterShared.DrawModLocationSection();

        #endregion

        weaponStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardToolbar(weaponStep, WeaponSteps, DemiMod.EditorUI.DemiModEditorUI.Builtin("d_PreMatCube"));

        // Step 0: Make Weapon. One model, a Weapon Type, an Ability and one button.
        if (weaponStep == 0)
        {
        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(weaponModel != null))
        {
            originalWeaponModel = EditorGUILayout.ObjectField(new GUIContent("Weapon Model",
                "Drop the weapon model from the scene. A copy becomes the weapon; the original is hidden."),
                originalWeaponModel, typeof(GameObject), true, options) as GameObject;
        }

        // A weapon that is already set up gets loaded into the exporter instead of being set up again.
        GameObject droppedWeapon = originalWeaponModel != null ? originalWeaponModel : weaponModel;
        if (droppedWeapon != null && droppedWeapon != lastWeaponModelGuard
            && droppedWeapon.GetComponentInChildren<WeaponMod>() != null)
        {
            Debug.LogWarning($"[Weapon] '{droppedWeapon.name}' is already a set-up weapon (has WeaponMod), so the " +
                "exporter loaded it instead of setting it up again.");
            FindExistingComponents();
            if (weaponModScript != null)
            {
                weaponType = weaponModScript.weaponType;
                weaponAbility = weaponModScript.weaponAbility;
            }
        }
        lastWeaponModelGuard = originalWeaponModel != null ? originalWeaponModel : weaponModel;

        weaponType = (WeaponType)EditorGUILayout.EnumPopup(new GUIContent("Weapon Type",
            "Decides the grip, the markers, whether it stabs, and the default stats."), weaponType);
        weaponAbility = (WeaponAbility)EditorGUILayout.EnumPopup("Weapon Ability", weaponAbility);

        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(originalWeaponModel == null && weaponModel == null && weaponToModRoot == null))
        {
            GUI.color = new Color(0.82f, 1f, 0.85f);
            if (GUILayout.Button("Make Weapon", GUILayout.Height(30)))
            {
                MakeWeapon();
            }
            GUI.color = Color.white;
        }
        EditorGUILayout.HelpBox("Make Weapon builds everything the game needs: colliders, a grab handle on the grip, the " +
            "grip point, a stab tip and base for blades, the gun setup for pistols and rifles, and the default stats for " +
            "the Weapon Type. Run it again after changing the model; it keeps what is already there.", MessageType.Info);

        showSourceAdvanced = EditorGUILayout.Foldout(showSourceAdvanced, "Advanced", true);
        if (showSourceAdvanced)
        {
            EditorGUI.indentLevel++;
            using (new EditorGUI.DisabledScope(originalWeaponModel == null && weaponModel == null))
            {
                weaponModel = EditorGUILayout.ObjectField("Working Copy", weaponModel, typeof(GameObject), true, options) as GameObject;
            }
            weaponToModRoot = EditorGUILayout.ObjectField("Weapon Root", weaponToModRoot, typeof(GameObject), true) as GameObject;

            using (new EditorGUI.DisabledScope(originalWeaponModel == null && weaponModel == null && weaponToModRoot == null))
            {
                if (GUILayout.Button("Start Mod Process (root and components only)", GUILayout.Height(20)))
                {
                    SetupWeapon();
                }
            }
            EditorGUI.indentLevel--;
        }

        if (originalWeaponModel != null && lastOriginalWeaponModel != null)
        {
            if (originalWeaponModel != lastOriginalWeaponModel)
            {
                Debug.Log("Original Weapon Model has changed. Resetting all data.");
                ResetAllData(false);
            }
        }

        lastOriginalWeaponModel = originalWeaponModel;
        lastWeaponType = weaponType;
        lastWeaponAbility = weaponAbility;

        DemiModBase.AddLineAndSpace();
        } // end step 0

        // Step 1: Tune. The weapon stats, then the building blocks under Advanced.
        if (weaponStep == 1)
        {
        if (weaponModScript == null)
        {
            EditorGUILayout.HelpBox("Run Make Weapon first.", MessageType.Info);
        }
        else
        {
            if (statsObject == null || statsObject.targetObject != weaponModScript)
                statsObject = new SerializedObject(weaponModScript);

            WeaponType typeBefore = weaponModScript.weaponType;
            DemiMod.EditorTools.DemiModWeaponModEditor.DrawStats(weaponModScript, statsObject, false);
            weaponType = weaponModScript.weaponType;
            weaponAbility = weaponModScript.weaponAbility;
            if (weaponModScript.damageCollider)
                weaponModScript.damageCollider.weaponType = weaponType;

            if (typeBefore != weaponType)
            {
                Debug.Log($"[Weapon] Weapon Type changed to {weaponType}. Press 'Use Weapon Type Defaults' to reset weight, " +
                          "damage to objects and stabbing for it.");
            }

            if (weaponModScript.isStabbingWeapon && (weaponModScript.stabTip == null || weaponModScript.stabBase == null))
            {
                if (GUILayout.Button("Add Stab Tip and Base", GUILayout.Height(20)))
                {
                    CreateStabber();
                    AutoPlaceWeaponMarkers();
                }
            }

            if (weaponAbility == WeaponAbility.ArcWave && weaponModScript.arcWaveTracker == null)
            {
                if (GUILayout.Button("Add Arc Wave Tracker", GUILayout.Height(20)))
                {
                    CreateArcWaveTracker();
                    AutoPlaceWeaponMarkers();
                }
            }

            DemiModBase.AddLineAndSpace();

            FirearmMod firearmMod = weaponModScript.GetComponent<FirearmMod>();
            if (firearmMod != null)
            {
                if (firearmObject == null || firearmObject.targetObject != firearmMod)
                    firearmObject = new SerializedObject(firearmMod);
                DemiMod.EditorTools.DemiModFirearmModEditor.DrawPanel(firearmMod, firearmObject);
                DemiModBase.AddLineAndSpace();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Use Weapon Type Defaults", GUILayout.Height(20)))
                {
                    ApplyWeaponTypeDefaults(true);
                }

                using (new EditorGUI.DisabledScope(weaponModel == null || IsFirearmType(weaponType)))
                {
                    if (GUILayout.Button("Re-place Markers", GUILayout.Height(20)))
                    {
                        AutoPlaceWeaponMarkers();
                    }

                    if (GUILayout.Button("Flip Tip ⇄ Handle", GUILayout.Height(20)))
                    {
                        flipWeaponTip = !flipWeaponTip;
                        AutoPlaceWeaponMarkers();
                    }
                }
            }
            EditorGUILayout.HelpBox("Markers are placed from the mesh's long axis. If the tip ended up on the handle, use " +
                "Flip. Nudge them in the scene afterwards if needed.", MessageType.None);
        }

        showToolsAdvanced = EditorGUILayout.Foldout(showToolsAdvanced, "Advanced: building blocks", true);
        if (showToolsAdvanced)
        {
            using (new EditorGUI.DisabledScope(weaponToModRoot == null))
            {
                if (GUILayout.Button("Auto-Add Colliders", GUILayout.Height(20)))
                {
                    AutoAddColliders();
                }

                if (GUILayout.Button("Create Weapon Handle", GUILayout.Height(20)))
                {
                    AddWeaponHandle();
                }
            }

            using (new EditorGUI.DisabledScope(weaponModScript == null))
            {
                if (GUILayout.Button("Create Stabber", GUILayout.Height(20)))
                {
                    CreateStabber();
                }

                if (GUILayout.Button("Create Arc Wave Tracker", GUILayout.Height(20)))
                {
                    CreateArcWaveTracker();
                }
            }

            using (new EditorGUI.DisabledScope(weaponModel == null))
            {
                if (GUILayout.Button("Auto-Place Markers (Geometry)", GUILayout.Height(20)))
                {
                    AutoPlaceWeaponMarkers();
                }

                if (IsFirearmType(weaponType) && GUILayout.Button("Setup Firearm (Auto)", GUILayout.Height(20)))
                {
                    SetupFirearm();
                }
            }

            using (new EditorGUI.DisabledScope(weaponModScript == null || weaponType == WeaponType.None))
            {
                if (GUILayout.Button("Copy Legacy Premade Stats From Weapon Type", GUILayout.Height(20)))
                {
                    if (EditorUtility.DisplayDialog("Copy legacy stats for " + weaponType,
                           "This overwrites the old force, unpin and damage numbers (Advanced) with the premade ones for " +
                           "this type. They only matter for older game versions and thrown hits.", "OK", "Cancel"))
                    {
                        CopyWeaponStatsFromWeaponType();
                    }
                }
            }

            using (new EditorGUI.DisabledScope(weaponToModRoot == null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Show Debug Shapes", GUILayout.Height(20)))
                    {
                        EnableDebugShapes();
                    }

                    if (GUILayout.Button("Hide Debug Shapes", GUILayout.Height(20)))
                    {
                        DisableDebugShapes();
                    }
                }
            }

            using (new EditorGUI.DisabledScope(weaponModScript == null))
            {
                if (GUILayout.Button("Select WeaponMod (full inspector)", GUILayout.Height(20)))
                {
                    Selection.activeObject = weaponModScript;
                }
            }
        }

        DemiModBase.AddLineAndSpace();
        } // end step 1

        // Step 2: Build & Publish.
        if (weaponStep == 2)
        {
        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(finalPrefab == null))
        {
            finalPrefab = EditorGUILayout.ObjectField("Final Prefab", finalPrefab, typeof(GameObject), true) as GameObject;
        }

        using (new EditorGUI.DisabledScope(weaponToModRoot == null))
        {
            GUI.color = new Color(0.82f, 0.9f, 1f);
            if (GUILayout.Button("Build PC + Quest", GUILayout.Height(30)))
            {
                BuildPcAndQuest();
            }
            GUI.color = Color.white;
        }
        EditorGUILayout.HelpBox("Saves the prefab and builds it for PC (Windows) and Quest (Android) in one go. The build " +
            "switches platform between the two, so Unity reloads in the middle; leave it running until both are done.",
            MessageType.Info);

        DemiModBase.AddLineAndSpace();

        // Upload to mod.io, prefilled from the last build.
        DemiMod.EditorUI.DemiModExporterShared.DrawPublishButton("Weapon");

        DemiModBase.AddLineAndSpace();

        showBuildAdvanced = EditorGUILayout.Foldout(showBuildAdvanced, "Advanced: one platform at a time", true);
        if (showBuildAdvanced)
        {
            DemiMod.EditorUI.DemiModExporterShared.DrawPlatformSwitchButtons();

            using (new EditorGUI.DisabledScope(weaponToModRoot == null))
            {
                GUILayout.BeginHorizontal("Build the Mods", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);

                if (GUILayout.Button("Build for Windows (PCVR)", GUILayout.Height(20)))
                {
                    if (PrepareBuild())
                    {
                        DemiModBase.ExportWindows(DemiModBase.ModType.Weapon, weaponToModRoot);
                        AfterBuild();
                    }
                }

                if (GUILayout.Button("Build for Android (Quest)", GUILayout.Height(20)))
                {
                    if (PrepareBuild())
                    {
                        DemiModBase.ExportAndroid(DemiModBase.ModType.Weapon, weaponToModRoot);
                        AfterBuild();
                    }
                }

                GUILayout.EndHorizontal();
            }
        }
        } // end step 2

        bool wOk = CanAdvanceWeapon(out string wHint);
        weaponStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardNav(weaponStep, WeaponSteps.Length, SaveWeaponModPrefab, weaponToModRoot != null, wOk, wHint);

        #region Clear Data

        EditorGUILayout.HelpBox("Reset all data for this Mod Exporter Tab.", MessageType.Info);
        GUI.color = Color.red;
        if (GUILayout.Button("Clear Mod Exporter", GUILayout.Height(20)))
        {
            ResetAllData();
        }
        
        GUI.color = Color.white;
        
        #endregion
        
        DemiModBase.AddLineAndSpace();

        EditorGUILayout.EndScrollView();
    }


    #region Weapon Setup Process
    
    
    private void SetupWeapon()
    {
        FindExistingComponents();
        
        CreateCopiesFromOriginalModel();
        SetupWeaponModRoot();
        SetupScaler();
        SetupInfusionMesh();
        
        AddWeaponComponents(weaponToModRoot);
        
        UpdateWeaponAbility();

        // Add colliders if the model has none, otherwise the weapon can't be grabbed or hit anything.
        if (weaponToModRoot && weaponToModRoot.GetComponentInChildren<Collider>(true) == null)
            AutoAddColliders();
    }

    /// <summary>One-button setup that adds everything the weapon needs. Safe to run again, it keeps what is already there.</summary>
    public void MakeWeapon()
    {
        bool existing = (weaponToModRoot != null && weaponToModRoot.GetComponent<WeaponMod>() != null)
                        || (originalWeaponModel != null && originalWeaponModel.GetComponentInChildren<WeaponMod>() != null);

        SetupWeapon();
        if (!weaponToModRoot || !weaponModScript)
        {
            Debug.LogWarning("[Weapon] Make Weapon needs a weapon model. Drop one into the Weapon Model field.");
            return;
        }

        if (!existing)
            ApplyWeaponTypeDefaults(false);

        if (IsFirearmType(weaponType))
        {
            SetupFirearm();
        }
        else
        {
            GetAllGrabPoints();
            if (weaponModScript.modPosableGrabPoints == null || weaponModScript.modPosableGrabPoints.Count == 0)
                AddWeaponHandle();

            if (weaponModScript.isStabbingWeapon)
                CreateStabber();

            if (weaponAbility == WeaponAbility.ArcWave)
                CreateArcWaveTracker();

            AutoPlaceWeaponMarkers();
        }

        GetAllColliders();
        statsObject = null;
        EditorUtility.SetDirty(weaponToModRoot);
        weaponStep = 1;
        Debug.Log($"[Weapon] Made '{weaponToModRoot.name}' as a {weaponType}: hit strength {weaponModScript.ResolvedHitStrength}, " +
                  $"stab {weaponModScript.isStabbingWeapon}, colliders {weaponToModRoot.GetComponentsInChildren<Collider>(true).Length}, " +
                  $"grab points {weaponToModRoot.GetComponentsInChildren<ModPosableGrabPoint>(true).Length}.");
    }

    /// <summary>Resets Hit Strength, weight, damage to objects and stabbing to the Weapon Type defaults.</summary>
    public void ApplyWeaponTypeDefaults(bool fromButton)
    {
        if (!weaponModScript)
            return;

        Undo.RecordObject(weaponModScript, "Weapon Type Defaults");
        weaponModScript.weaponType = weaponType;
        weaponModScript.hitStrength = -1;
        weaponModScript.DestructibleDamageMultiplier = WeaponMod.DefaultDamageToObjects(weaponType);
        weaponModScript.isStabbingWeapon = WeaponMod.StabsByDefault(weaponType)
                                           || weaponModScript.weaponAbility == WeaponAbility.StabAnything
                                           || weaponModScript.weaponAbility == WeaponAbility.Teleport;
        EditorUtility.SetDirty(weaponModScript);

        Rigidbody rb = weaponModScript.Rigidbody ? weaponModScript.Rigidbody : weaponModScript.GetComponent<Rigidbody>();
        if (rb)
        {
            Undo.RecordObject(rb, "Weapon Type Defaults");
            rb.mass = WeaponMod.DefaultWeight(weaponType);
            EditorUtility.SetDirty(rb);
        }

        if (fromButton && weaponModScript.isStabbingWeapon && (weaponModScript.stabTip == null || weaponModScript.stabBase == null))
        {
            CreateStabber();
            AutoPlaceWeaponMarkers();
        }

        statsObject = null;
    }

    /// <summary>Saves the prefab and queues a Windows and an Android build of it (no upload).</summary>
    public void BuildPcAndQuest()
    {
        if (!PrepareBuild())
            return;

        string path = AssetDatabase.GetAssetPath(finalPrefab);
        if (!DemiMod.EditorUI.DemiModExportGate.Approve(DemiModBase.ModType.Weapon, weaponToModRoot, path))
            return;

        DemiMod.Pipeline.DemiModBuildPipeline.EnqueueDualPlatform(DemiModBase.ModType.Weapon, path, weaponToModRoot.name, null);
        Debug.Log($"[Weapon] Queued PC + Quest builds of '{weaponToModRoot.name}' ({path}). Progress: Project Demigod build queue.");
    }

    /// <summary>Saves the prefab and remembers it in the DataHolder before a build. False when there is nothing to build.</summary>
    private bool PrepareBuild()
    {
        SaveWeaponModPrefab();
        GetDataHolder();

        if (originalWeaponModel)
        {
            dataHolder.lastWeaponModel = originalWeaponModel;
            dataHolder.lastWeaponModelName = originalWeaponModel.name;
        }

        if (weaponToModRoot)
        {
            dataHolder.lastWeaponModRoot = weaponToModRoot;
            dataHolder.lastWeaponModScript = weaponModScript;
            dataHolder.lastWeaponModRootName = weaponToModRoot.name;
        }

        dataHolder.lastWeaponFinalPrefab = finalPrefab;

        AssetDatabase.Refresh();
        EditorUtility.SetDirty(dataHolder);
        AssetDatabase.SaveAssets();

        return weaponToModRoot != null && finalPrefab != null;
    }

    private void AfterBuild()
    {
        PostBuildCleanup();
        EditorApplication.delayCall += OpenFolderAfterModsBuild;
    }

    /// <summary>True when the current step is done and Next can be pressed.</summary>
    private bool CanAdvanceWeapon(out string hint)
    {
        hint = null;
        if (weaponStep == 0 && weaponToModRoot == null)
        { hint = "Run \"Make Weapon\" (or drop an already-set-up weapon) before continuing."; return false; }
        return true;
    }

    public void FindExistingComponents()
    {
        if(originalWeaponModel)
        {
            if (originalWeaponModel.TryGetComponent(out WeaponMod weaponMod))
            {
                // This is the root of the weapon but placed into the originalWeaponModel.
                weaponToModRoot = originalWeaponModel;

                if (weaponMod.weaponModel)
                {
                    weaponModel = weaponMod.weaponModel.gameObject;
                }

                originalWeaponModel = null;
            }
        }
        
        
        if (!weaponToModRoot && weaponModel)
        {
            weaponToModRoot = weaponModel.transform.root.gameObject;
        }
        
        if (weaponToModRoot)
        {
            if(!weaponModScript)
            {
                weaponModScript = weaponToModRoot.GetComponent<WeaponMod>();
            }
            
            if(!scaler)
            {
                if(weaponToModRoot.transform.Find("Scaler"))
                {
                    scaler = weaponToModRoot.transform.Find("Scaler").gameObject;
                }
            }
            
            if (!weaponModel)
            {
                if (weaponModScript)
                {
                    if (weaponModScript.weaponModel)
                    {
                        weaponModel = weaponModScript.weaponModel.gameObject;
                    }
                }
            }

            if (!weaponModel)
            {
                WeaponModel weaponModelScript = weaponToModRoot.GetComponentInChildren<WeaponModel>();
                if (weaponModelScript)
                {
                    weaponModel = weaponModelScript.gameObject;
                }
            }
            
            
            Debug.Log("Weapon Model Name: " + weaponModName);
            
            if (!weaponModel)
            {
                if(string.IsNullOrEmpty(weaponModName))
                    return;
                
                if(scaler)
                {
                    foreach (var child in scaler.transform.GetComponentsInChildren<Transform>())
                    {
                        if (child.name.Contains(weaponModName))
                        {
                            Debug.Log("Found WeaponMod: " + child.name);
                            weaponModel = child.gameObject;
                            break;
                        }
                    }
                }
            }
        }
    }

    private void CreateCopiesFromOriginalModel()
    {
        
        if(!weaponModel && originalWeaponModel)
        {
            weaponModel = Instantiate(originalWeaponModel);
            
            if(weaponModel.TryGetComponent(out WeaponModel weaponModelScript) == false)
            {
                weaponModelScript = weaponModel.AddComponent<WeaponModel>();
            }

            
            //meshesToAutoAddColliders = weaponToMod.GetComponentsInChildren<MeshFilter>().Select(mf => mf.gameObject).ToList();

            if (PrefabUtility.IsPartOfPrefabInstance(originalWeaponModel))
            {
                originalWeaponModel.SetActive(false);

                Debug.Log("Original Weapon Model is a prefab instance. Setting to inactive.");
            }
            else
            {
                originalWeaponModel.SetActive(false);
                Debug.Log("Original Weapon Model is not a prefab instance.");
            }
        }
        
        
        if(originalWeaponModel)
        {
            if(originalWeaponModel.name.Contains("(Clone)"))
            {
                originalWeaponModel.name = originalWeaponModel.name.Replace("(Clone)", "");
            }
            
            weaponModName = originalWeaponModel.name;
        }
        else if(weaponModel)
        {
            if(weaponModel.name.Contains("(Clone)"))
            {
                weaponModel.name = weaponModel.name.Replace("(Clone)", "");
            }
            
            weaponModName = weaponModel.name;
        }
        else if(weaponToModRoot)
        {
            weaponModName = weaponToModRoot.name;
        }
        
        if(weaponModName.Contains("(Clone)"))
        {
            weaponModName = weaponModName.Replace("(Clone)", "");
        }
    }

    private void SetupWeaponModRoot()
    {
        if (weaponModel)
        {
            if (weaponModel.TryGetComponent(out WeaponMod weaponMod))
            {
                // This is the root of the weapon.
                weaponToModRoot = weaponModel;
            }
        }

        if (!weaponToModRoot)
        {
            weaponToModRoot = GameObject.Find(weaponModName + " Root");
        }
        
        if(!weaponToModRoot)
        {
            // Create a root for the weapon to be parented to.
            weaponToModRoot = new GameObject(weaponModel.name + " Root");
            weaponToModRoot.transform.position = weaponModel.transform.position;
            weaponToModRoot.transform.rotation = weaponModel.transform.rotation;
        }
        
        weaponToModRoot.name = weaponModName + " Root";
    }
    
    private void SetupScaler()
    {
        if(!scaler)
        {
            if(weaponToModRoot.transform.Find("Scaler"))
            {
                scaler = weaponToModRoot.transform.Find("Scaler").gameObject;
            }
        }
        
        if(!scaler)
        {
            scaler = new GameObject("Scaler");
            scaler.transform.SetParent(weaponToModRoot.transform);
            scaler.transform.localPosition = Vector3.zero;
            scaler.transform.localRotation = Quaternion.identity;
            scaler.transform.localScale = Vector3.one;
        }
        
        if (weaponModel && weaponModel.transform.parent != scaler.transform)
        {
            weaponModel.transform.SetParent(scaler.transform);
        }
    }

    private void SetupInfusionMesh()
    {
        if(!infusionMesh)
        {
            // Try to find the infusion mesh in the weaponToModRoot by searching for the name on each object.
            foreach (var child in scaler.transform.GetComponentsInChildren<Transform>(true))
            {
                if(child.name.Contains("Infusion Mesh"))
                {
                    infusionMesh = child.gameObject;
                    Debug.Log("Found Infusion Mesh: " + infusionMesh.name);
                    break;
                }
            }
        }
        
        // The original model is cleared once a weapon is set up, so a re-run copies the working model instead.
        if(!infusionMesh)
        {
            GameObject source = originalWeaponModel ? originalWeaponModel : weaponModel;
            if (source)
            {
                infusionMesh = Instantiate(source);
                foreach (WeaponModel marker in infusionMesh.GetComponentsInChildren<WeaponModel>(true))
                    DestroyImmediate(marker);
            }
        }

        if(infusionMesh && scaler)
        {
            infusionMesh.name = weaponModName + " Infusion Mesh";
            
            infusionMesh.transform.SetParent(scaler.transform);
            
            // Remove all colliders or components that are not needed for the infusion mesh.
            Collider[] colliders = infusionMesh.GetComponentsInChildren<Collider>();
            foreach (var col in colliders)
            {
                DestroyImmediate(col);
            }
            
            Rigidbody[] rigidbodies = infusionMesh.GetComponentsInChildren<Rigidbody>();
            foreach (var rb in rigidbodies)
            {
                DestroyImmediate(rb);
            }
        }

        if (infusionMesh)
            infusionMesh.SetActive(false);
    }
    
    
    private void AddWeaponComponents(GameObject objectToAddComponentsTo)
    {
        if (objectToAddComponentsTo)
        {
            Rigidbody rb;
            DamageCollider dc;
            GrabbableMod grabbable;
            
            bool addedWeaponMod = false;
            if (objectToAddComponentsTo.TryGetComponent(out weaponModScript) == false)
            {
                weaponModScript = objectToAddComponentsTo.AddComponent<WeaponMod>();
                addedWeaponMod = true;
            }
            
            if(infusionMesh)
            {
                weaponModScript.infusionMesh = infusionMesh;
            }
            
            if(objectToAddComponentsTo.TryGetComponent(out rb) == false)
            {
                rb = objectToAddComponentsTo.AddComponent<Rigidbody>();

            }
            
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            
            
            if(objectToAddComponentsTo.TryGetComponent(out dc) == false)
            {
                dc = objectToAddComponentsTo.AddComponent<DamageCollider>();
            }
            
            if(rb)
                dc.thisRigidbody = rb;
            
            
            
            // The game builds the collider stats from the WeaponMod, so no stats asset is needed here.


            if(infusionMesh)
            {
                dc.weaponInfusion = infusionMesh;
            }
            
            if(objectToAddComponentsTo.TryGetComponent(out grabbable) == false)
            {
                grabbable = objectToAddComponentsTo.AddComponent<GrabbableMod>();
            }

            grabbable.Stationary = false;
            
            
            if(weaponModScript.colliders == null)
            {
                weaponModScript.colliders = new List<Collider>();
            }

            if (weaponModScript.colliders.Count <= 0)
            {
                Debug.Log("Finding colliders for " + objectToAddComponentsTo.name);
                weaponModScript.colliders = objectToAddComponentsTo.GetComponentsInChildren<Collider>().ToList();
            }

            if (weaponModScript.colliders.Count > 0)
            {
                weaponModScript.colliders.RemoveAll(item => item == null);
                
                foreach (var col in weaponModScript.colliders)
                {
                    if (col.gameObject != weaponToModRoot)
                    {
                        if (col.gameObject.TryGetComponent(out GrabbableModChild grabbableModChild) == false)
                        {
                            grabbableModChild = col.gameObject.AddComponent<GrabbableModChild>();
                        }
                        
                        grabbableModChild.ParentGrabbable = grabbable;
                    }
                }
            }

            // Blades and spears stab by default on a new weapon. Running again keeps the Can Stab setting.
            if (addedWeaponMod && WeaponMod.StabsByDefault(weaponType))
            {
                weaponModScript.isStabbingWeapon = true;
            }

            if(weaponModScript.isStabbingWeapon)
            {
                CreateStabber();
            }


            if (weaponModScript.arcWaveTracker == null)
            {
                
            }
            
            
            if(weaponModScript.flyingForwardTransform == null)
            {
                GameObject flyingForward = Instantiate(Resources.Load<GameObject>("Pointer Arrow"));
                flyingForward.name = "Flying Forward Transform";
                flyingForward.transform.SetParent(scaler.transform);
                flyingForward.transform.localPosition = Vector3.zero;
                flyingForward.transform.localRotation = Quaternion.identity;
                weaponModScript.flyingForwardTransform = flyingForward.transform;
            }
            
            if(weaponModScript)
            {
                weaponModScript.weaponType = weaponType;
                weaponModScript.Rigidbody = rb;
                weaponModScript.damageCollider = dc;
            }



            ModPosableGrabPoint[] posableGrabPoints = objectToAddComponentsTo.GetComponentsInChildren<ModPosableGrabPoint>();
            
            if (weaponModScript.modPosableGrabPoints == null)
            {
                weaponModScript.modPosableGrabPoints = new List<ModPosableGrabPoint>();
            }
            
            weaponModScript.modPosableGrabPoints = posableGrabPoints.ToList();
            
            /*
            if(weaponModScript.modGrabPoints == null)
            {
                GameObject grabPoints = new GameObject("GrabPoints");
                grabPoints.transform.SetParent(scaler.transform);
                grabPoints.transform.localPosition = Vector3.zero;
                grabPoints.transform.localRotation = Quaternion.identity;
                weaponModScript.modGrabPoints = grabPoints.AddComponent<ModGrabPoints>();
            }
            
            
            // Add the grab points to the weapon.
            if(weaponModScript.modPosableGrabPoints.Count == 0)
            {
                GameObject grabPoint = new GameObject("ModPosableGrabPoint");
                grabPoint.transform.SetParent(weaponModScript.modGrabPoints.transform);
                grabPoint.transform.localPosition = Vector3.zero;
                grabPoint.transform.localRotation = Quaternion.identity;
                weaponModScript.modPosableGrabPoints.Add(grabPoint.AddComponent<ModPosableGrabPoint>());
            }
            */
        }
    }
    

    #endregion


    const float FirearmGripPitch = 17f;

    private GameObject AddWeaponHandle()
    {
        GameObject weaponHandle = Instantiate(Resources.Load<GameObject>("Weapon Mod Handles/Weapon Handle"));
        weaponHandle.name = "Weapon Handle";

        if(!scaler)
        {
            SetupScaler();
        }

        weaponHandle.transform.SetParent(scaler.transform);
        weaponHandle.transform.localPosition = Vector3.zero;
        weaponHandle.transform.localRotation = Quaternion.identity;

        GetAllGrabPoints();
        return weaponHandle;
    }
    
    
    private void AutoAddColliders()
    {
        GameObject source = weaponModel ? weaponModel : weaponToModRoot;
        if (!source)
        {
            Debug.LogWarning("[Weapon] Run Make Weapon first. There is no weapon model to add colliders to.");
            return;
        }

        int added = AddConvexColliders(source);
        GetAllColliders();
        Debug.Log($"[Weapon] Auto-Add Colliders: added {added} collider(s) to '{source.name}'.");
    }

    /// <summary>Adds a collider to every mesh under root that has none, and returns how many were added.</summary>
    // Mesh colliders are convex because the weapon has a dynamic rigidbody. Flat and skinned meshes get a box.
    public static int AddConvexColliders(GameObject root)
    {
        int added = 0;
        FirearmMod gun = root.GetComponentInParent<FirearmMod>(true);
        if (gun == null) gun = root.GetComponentInChildren<FirearmMod>(true);
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
            if (DemiMod.EditorTools.DemiModFirearmSetup.IsLoosePart(gun, mf.transform)) continue;
            Vector3 size = mf.sharedMesh.bounds.size;
            if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) < 0.002f || mf.sharedMesh.vertexCount < 4)
            {
                var box = Undo.AddComponent<BoxCollider>(mf.gameObject);
                box.center = mf.sharedMesh.bounds.center;
                box.size = Vector3.Max(size, Vector3.one * 0.005f);
            }
            else
            {
                var mc = Undo.AddComponent<MeshCollider>(mf.gameObject);
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = true;
            }
            added++;
        }

        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr.sharedMesh == null || smr.GetComponent<Collider>() != null) continue;
            var box = Undo.AddComponent<BoxCollider>(smr.gameObject);
            box.center = smr.sharedMesh.bounds.center;
            box.size = Vector3.Max(smr.sharedMesh.bounds.size, Vector3.one * 0.005f);
            added++;
        }

        // Only colliders listed in WeaponMod.colliders can be used to pick the weapon up.
        WeaponMod wm = root.GetComponentInParent<WeaponMod>(true) ?? root.GetComponentInChildren<WeaponMod>(true);
        if (wm != null && added > 0)
        {
            wm.colliders ??= new List<Collider>();
            foreach (Collider c in wm.GetComponentsInChildren<Collider>(true))
                if (!DemiMod.EditorTools.DemiModFirearmSetup.IsLoosePart(gun, c.transform) &&
                    !wm.colliders.Contains(c) && (wm.stabColliders == null || !wm.stabColliders.Contains(c))) wm.colliders.Add(c);
            EditorUtility.SetDirty(wm);
        }

        return added;
    }

    private void GetAllColliders()
    {
        if(!weaponToModRoot || !weaponModScript)
            return;
        
        // Get all colliders and add them to the weaponMod list. A gun's magazine and casing leave it, so theirs stay out.
        FirearmMod gun = weaponToModRoot.GetComponent<FirearmMod>();
        Collider[] colliders = weaponToModRoot.GetComponentsInChildren<Collider>()
            .Where(c => !DemiMod.EditorTools.DemiModFirearmSetup.IsLoosePart(gun, c.transform)).ToArray();
        weaponModScript.colliders.RemoveAll(c => c != null && DemiMod.EditorTools.DemiModFirearmSetup.IsLoosePart(gun, c.transform));

        for (int i = 0; i < weaponModScript.colliders.Count; i++)
        {
            if (weaponModScript.colliders[i] == null)
            {
                weaponModScript.colliders.RemoveAt(i);
                i--;
            }
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            if (weaponModScript.colliders.Contains(colliders[i]) == false)
            {
                weaponModScript.colliders.Add(colliders[i]);
                Debug.Log("Adding Collider: " + colliders[i].name);
            }
        }
        
        
        // Every collider except the stab colliders gets a GrabbableModChild.
        if (weaponModScript.colliders != null)
        {
            for (int i = 0; i < weaponModScript.colliders.Count; i++)
            {
                if (weaponModScript.stabColliders != null)
                {
                    if (weaponModScript.stabColliders.Contains(weaponModScript.colliders[i]))
                    {
                        continue;
                    }
                }
                
                if (weaponModScript.colliders[i].TryGetComponent(out GrabbableModChild GrabbableModChild) == false)
                {
                    GrabbableModChild = weaponModScript.colliders[i].gameObject.AddComponent<GrabbableModChild>();
                }
                
                if(weaponModScript.GetComponent<GrabbableMod>())
                    GrabbableModChild.ParentGrabbable = weaponModScript.GetComponent<GrabbableMod>();
            }
        }
    }

    private void GetAllGrabPoints()
    {
        if(!weaponToModRoot || !weaponModScript)
            return;
        
        // Get all ModPosableGrabPoints and add them to the weaponMod list.
        FirearmMod gun = weaponToModRoot.GetComponent<FirearmMod>();
        ModPosableGrabPoint[] posableGrabPoints = weaponToModRoot.GetComponentsInChildren<ModPosableGrabPoint>()
            .Where(p => !DemiMod.EditorTools.DemiModFirearmSetup.IsLoosePart(gun, p.transform)).ToArray();

        // Add the grab points to the weapon if they don't already exist.
        for (int i = 0; i < weaponModScript.modPosableGrabPoints.Count; i++)
        {
            if (weaponModScript.modPosableGrabPoints[i] == null)
            {
                weaponModScript.modPosableGrabPoints.RemoveAt(i);
                i--;
            }
        }

        for (int i = 0; i < posableGrabPoints.Length; i++)
        {
            if (weaponModScript.modPosableGrabPoints.Contains(posableGrabPoints[i]) == false)
            {
                weaponModScript.modPosableGrabPoints.Add(posableGrabPoints[i]);
                Debug.Log("Adding Grab Point: " + posableGrabPoints[i].name);
            }
        }
        
        if(weaponModScript.mainGrabPoints == null)
        {
            weaponModScript.mainGrabPoints = new List<ModPosableGrabPoint>();
        }
        
        if(weaponModScript.mainGrabPoints.Count == 0)
        {
            if(weaponModScript.modPosableGrabPoints.Count > 0)
            {
                weaponModScript.mainGrabPoints.Add(weaponModScript.modPosableGrabPoints[0]);
            }
        }
    }
    

    private void CreateStabber()
    {
        if(!weaponModScript)
            return;
        
        weaponModScript.isStabbingWeapon = true;
        
        if(weaponModScript.stabBase == null)
        {
            GameObject stabBase = Instantiate(Resources.Load<GameObject>("Stab Base"));
            stabBase.transform.SetParent(scaler.transform);
            stabBase.transform.localPosition = Vector3.zero;
            stabBase.transform.localRotation = Quaternion.identity;
            weaponModScript.stabBase = stabBase.transform;
        }
                
        if(weaponModScript.stabTip == null)
        {
            GameObject stabTip = Instantiate(Resources.Load<GameObject>("Stab Tip"));
            stabTip.transform.SetParent(scaler.transform);
            stabTip.transform.localPosition = Vector3.zero;
            stabTip.transform.localRotation = Quaternion.identity;
            weaponModScript.stabTip = stabTip.transform;
        }
    }


    private void CreateArcWaveTracker()
    {
        if(!weaponModScript)
            return;
        
        weaponModScript.isArcWaveWeapon = true;
        
        if(weaponModScript.arcWaveTracker == null)
        {
            GameObject arcWaveTracker = Instantiate(Resources.Load<GameObject>("Stab Base"));
            
            arcWaveTracker.name = "Arc Wave Tracker";
            
            arcWaveTracker.transform.SetParent(scaler.transform);
            arcWaveTracker.transform.localPosition = Vector3.zero;
            arcWaveTracker.transform.localRotation = Quaternion.identity;
            weaponModScript.arcWaveTracker = arcWaveTracker.transform;
        }
    }
    
    
    // How each weapon type picks its grip and forward from the mesh's long axis.
    private enum WeaponGripStyle { BladeTip, HammerHead, Club, Pole, Shield, Firearm, Generic }

    /// <summary>Maps a WeaponType to how its grip and markers get placed.</summary>
    private WeaponGripStyle ClassifyGripStyle(WeaponType t)
    {
        switch (t)
        {
            case WeaponType.Sword:
            case WeaponType.Kunai:
            case WeaponType.CombatKnife:
            case WeaponType.ClassicKatana:
            case WeaponType.TechKatana:
            case WeaponType.Spear:
                return WeaponGripStyle.BladeTip;   // pointy end is the tip, grip the blunt end
            case WeaponType.WarHammer:
            case WeaponType.LightHammer:
                return WeaponGripStyle.HammerHead;  // grip the thin handle, strike with the head
            case WeaponType.HeroBaton:
                return WeaponGripStyle.Club;        // grip one end, swing the other
            case WeaponType.Staff:
                return WeaponGripStyle.Pole;        // two-handed, grip the center
            case WeaponType.Shield:
                return WeaponGripStyle.Shield;      // grip the center, may need a manual nudge
            case WeaponType.Pistol:
            case WeaponType.DemigodPistol:
            case WeaponType.AssaultRifle:
                return WeaponGripStyle.Firearm;     // handled by Setup Firearm
            default:
                return WeaponGripStyle.Generic;
        }
    }

    /// <summary>Places the weapon's markers from the mesh shape, based on the Weapon Type.</summary>
    // Blades get a stab tip, hammers and clubs grip the thin end, staffs and shields grip the center.
    // It's a first guess, nudge the markers in the scene if needed.
    private void AutoPlaceWeaponMarkers()
    {
        if (!weaponModel)
        {
            Debug.LogWarning("[Weapon] Assign a Weapon Model and run Make Weapon first.");
            return;
        }

        DemiMod.Pose.WeaponGeometry geo = DemiMod.Pose.DemiModWeaponGeometryAnalyzer.Analyze(weaponModel);
        if (!geo.valid)
        {
            Debug.LogWarning("[Weapon] Couldn't read the weapon mesh. It needs a MeshFilter or SkinnedMeshRenderer with enough vertices.");
            return;
        }

        WeaponGripStyle style = ClassifyGripStyle(weaponType);
        if (style == WeaponGripStyle.Firearm)
        {
            Debug.LogWarning("[Weapon] This is a firearm. Use the Setup Firearm (Auto) button instead.");
            return;
        }

        // Flip swaps the tip and handle if the guess was backwards.
        if (flipWeaponTip)
            geo = DemiMod.Pose.DemiModWeaponGeometryAnalyzer.Flip(geo);

        // End A is the thinner end (the tip), end B is the wider end. axisFwd points toward A.
        Vector3 endA = geo.tip;
        Vector3 endB = geo.tip - geo.forward * geo.length;
        Vector3 axisFwd = geo.forward;

        bool placeStab = false;
        Vector3 gripLocal, fwdLocal, strikeLocal;
        switch (style)
        {
            case WeaponGripStyle.BladeTip:
                placeStab = true;
                gripLocal = Vector3.Lerp(endB, endA, 0.12f);   // just up from the handle end
                fwdLocal = axisFwd;                            // tip first
                strikeLocal = geo.basePoint;                   // arc wave near the blade base
                break;
            case WeaponGripStyle.HammerHead:
            case WeaponGripStyle.Club:
                gripLocal = Vector3.Lerp(endA, endB, 0.18f);   // near the bottom of the handle
                fwdLocal = -axisFwd;                           // head first
                strikeLocal = endB;                            // the head
                break;
            case WeaponGripStyle.Pole:
                gripLocal = geo.centroid;                      // two-handed center grip
                fwdLocal = axisFwd;
                strikeLocal = endA;
                break;
            case WeaponGripStyle.Shield:
                gripLocal = geo.centroid;
                fwdLocal = axisFwd;                            // TODO: use the shield's face direction
                strikeLocal = geo.centroid;
                break;
            default: // Generic
                gripLocal = geo.gripCenter;
                fwdLocal = axisFwd;
                strikeLocal = geo.basePoint;
                break;
        }

        // Make sure a stabbing weapon has its stab markers.
        if (placeStab && weaponModScript && weaponModScript.isStabbingWeapon &&
            (weaponModScript.stabTip == null || weaponModScript.stabBase == null) && scaler)
        {
            CreateStabber();
        }

        // Convert from the model's local space to world space.
        Transform mesh = weaponModel.transform;
        Vector3 wTip   = mesh.TransformPoint(endA);
        Vector3 wBase  = mesh.TransformPoint(geo.basePoint);
        Vector3 wGrip  = mesh.TransformPoint(gripLocal);
        Vector3 wStrike= mesh.TransformPoint(strikeLocal);
        Vector3 wCtr   = mesh.TransformPoint(geo.centroid);
        Vector3 wFwd   = mesh.TransformDirection(fwdLocal);
        Quaternion fwdRot = wFwd.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(wFwd.normalized) : Quaternion.identity;

        int placed = 0;
        if (weaponModScript)
        {
            if (placeStab)
            {
                if (weaponModScript.stabTip)  { weaponModScript.stabTip.SetPositionAndRotation(wTip, fwdRot); placed++; }
                if (weaponModScript.stabBase) { weaponModScript.stabBase.SetPositionAndRotation(wBase, fwdRot); placed++; }
            }
            if (weaponModScript.arcWaveTracker)        { weaponModScript.arcWaveTracker.SetPositionAndRotation(wStrike, fwdRot); placed++; }
            if (weaponModScript.flyingForwardTransform){ weaponModScript.flyingForwardTransform.SetPositionAndRotation(wCtr, fwdRot); placed++; }

            if (weaponModScript.mainGrabPoints != null)
                foreach (var gp in weaponModScript.mainGrabPoints)
                    if (gp) { gp.transform.position = wGrip; placed++; }

            // The grip point is the center of the handle, where a closed fist sits.
            if (scaler)
            {
                Transform gripPoint = weaponModScript.gripPoint ? weaponModScript.gripPoint : EnsureFirearmChild("Grip Point");
                gripPoint.SetPositionAndRotation(wGrip, fwdRot);
                weaponModScript.gripPoint = gripPoint;
                placed++;
            }
        }

        if (placed == 0)
        {
            Debug.LogWarning("[Weapon] Nothing to place yet. Create the Stabber, Arc Wave Tracker or Handle first, then Auto-Place.");
            return;
        }

        if (weaponToModRoot) EditorUtility.SetDirty(weaponToModRoot);
        SceneView.RepaintAll();
        Debug.Log($"[Weapon] Auto-placed {placed} marker(s) for a {weaponType} ({style}). Nudge them in the scene if needed.");
    }

    /// <summary>True for the firearm weapon types the SDK can author as guns.</summary>
    private bool IsFirearmType(WeaponType t) =>
        t == WeaponType.Pistol || t == WeaponType.DemigodPistol || t == WeaponType.AssaultRifle;

    private Transform EnsureFirearmChild(string childName)
    {
        Transform t = scaler.transform.Find(childName);
        if (!t)
        {
            t = new GameObject(childName).transform;
            t.SetParent(scaler.transform, false);
        }
        return t;
    }

    /// <summary>Sets up a gun: adds a FirearmMod and places the muzzle, grip and foregrip from the mesh.</summary>
    // Fire settings are tuned on the FirearmMod. Nudge the markers in the scene if needed.
    private void SetupFirearm()
    {
        if (!weaponModel || !scaler)
        {
            Debug.LogWarning("[Firearm] Run Make Weapon first. It needs a weapon model and scaler.");
            return;
        }

        // Combine the whole model so a gun built from parts is read as one shape.
        Mesh mesh = null; Transform meshT = null;
        Transform magazine = DemiMod.EditorTools.DemiModFirearmSetup.FindMagazineInModel(weaponModel.transform);
        Mesh combined = CombineModelMesh(weaponModel.transform, magazine);
        if (combined != null)
        {
            mesh = combined;
            meshT = weaponModel.transform;
        }
        else
        {
            var mf = weaponModel.GetComponentsInChildren<MeshFilter>(true)
                .Where(m => m.sharedMesh != null)
                .OrderByDescending(m => m.sharedMesh.vertexCount).FirstOrDefault();
            if (mf != null) { mesh = mf.sharedMesh; meshT = mf.transform; }
            else
            {
                var smr = weaponModel.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Where(m => m.sharedMesh != null)
                    .OrderByDescending(m => m.sharedMesh.vertexCount).FirstOrDefault();
                if (smr != null) { mesh = smr.sharedMesh; meshT = smr.transform; }
            }
        }
        // Guns still need a WeaponMod for grabbing and damage.
        if (!weaponModScript) weaponModScript = weaponToModRoot.GetComponent<WeaponMod>();
        if (!weaponModScript) weaponModScript = weaponToModRoot.AddComponent<WeaponMod>();
        weaponModScript.weaponType = weaponType;

        bool newFirearm = !weaponToModRoot.TryGetComponent(out FirearmMod firearm);
        if (newFirearm)
            firearm = weaponToModRoot.AddComponent<FirearmMod>();

        // Work out the muzzle, grip and directions from the mesh, or from the model bounds if that fails.
        Vector3 wMuzzle, wGrip, wFwd, wUp, size;
        Demigod.Weapons.WeaponGeometry geo = default;
        bool haveGeo = mesh != null && (geo = Demigod.Weapons.DemigodWeaponGeometry.Analyze(mesh)).valid;

        if (haveGeo)
        {
            // Forward is the barrel, up is away from the grip.
            wMuzzle = meshT.TransformPoint(geo.barrelTip);
            wGrip = meshT.TransformPoint(geo.gripCenter);
            wFwd = meshT.TransformDirection(geo.forward).normalized;
            wUp = meshT.TransformDirection(geo.up).normalized;
            size = geo.size;
        }
        else
        {
            FirearmFrameFromBounds(weaponModel.transform, out wMuzzle, out wGrip, out wFwd, out wUp, out size);
            Debug.LogWarning("[Firearm] Couldn't read the mesh (" + (mesh == null ? "no mesh on the model" : geo.notes) +
                             "), so the muzzle and grip were placed from the model bounds. Nudge them in the scene.");
        }

        Quaternion gunRot = (wFwd.sqrMagnitude > 1e-6f && wUp.sqrMagnitude > 1e-6f)
            ? Quaternion.LookRotation(wFwd, wUp) : Quaternion.identity;

        // Snap the muzzle to the front of the barrel and the grip onto the handle.
        SnapFirearmMarkersToGeometry(weaponModel.transform, magazine, wFwd, wUp, ref wMuzzle, ref wGrip);

        Transform muzzle = EnsureFirearmChild("BulletOrigin");
        muzzle.SetPositionAndRotation(wMuzzle, gunRot);
        Transform grip = EnsureFirearmChild("Grip Point");
        grip.SetPositionAndRotation(wGrip, gunRot);
        firearm.muzzle = muzzle;
        firearm.gripPoint = grip;

        // Effect mount points. The game uses its own effects for anything left empty.
        Transform flashPt = EnsureFirearmChild("Muzzle Flash Point");
        flashPt.SetPositionAndRotation(wMuzzle, gunRot);
        firearm.muzzleFlashPoint = flashPt;

        // Use the world size since geo.size is in mesh local units.
        Vector3 worldSize = ModelWorldSize(weaponModel.transform, size, meshT);

        Transform eject = EnsureFirearmChild("Shell Eject Point");
        eject.SetPositionAndRotation(wGrip + wUp * (worldSize.y * 0.35f) + (gunRot * Vector3.right) * (worldSize.x * 0.4f), gunRot);
        firearm.shellEjectPoint = eject;

        // Rifles get a foregrip for the off hand. Pistols stay one-handed.
        if (weaponType == WeaponType.AssaultRifle)
        {
            Transform stab = EnsureFirearmChild("Stabilizer Grip");
            stab.SetPositionAndRotation(wGrip + wFwd * (worldSize.z * 0.22f), gunRot);
            firearm.stabilizerGrip = stab;
        }

        // Default fire settings per type, on a new gun only.
        if (newFirearm) switch (weaponType)
        {
            case WeaponType.AssaultRifle:
                firearm.fireMode = FirearmMod.FireMode.Automatic; firearm.roundsPerMinute = 600f; firearm.clipSize = 30; break;
            default: // Pistol / DemigodPistol
                firearm.fireMode = FirearmMod.FireMode.Single; firearm.roundsPerMinute = 300f; firearm.clipSize = 12; break;
        }

        // Not read by the game (Uses Magazine is what turns ammo on).
        firearm.requiresAmmo = false;
        firearm.requiresChamberedBullet = false;

        // A gun that already uses a magazine but has no seat for it gets one; everything else about it is the creator's.
        if (firearm.usesMagazine && (firearm.magazineObject == null || firearm.magazineSeat == null))
            DemiMod.EditorTools.DemiModFirearmSetup.AddMagazine(firearm);
        else if (newFirearm)
        {
            GameObject magazinePart = DemiMod.EditorTools.DemiModFirearmSetup.FindMagazinePart(firearm);
            if (magazinePart != null)
                Debug.Log($"[Firearm] This gun has a part called '{magazinePart.name}'. Turn on Uses Magazine to reload with it; " +
                          "without it the gun never runs out of ammo.");
        }

        // Copy the grip to the WeaponMod too.
        weaponModScript.gripPoint = grip;
        if (firearm.stabilizerGrip)
        {
            weaponModScript.leftHandGrip = firearm.stabilizerGrip;
            weaponModScript.twoHanded = true;
        }

        // Add a grab point on the handle, tilted to match the angle of a pistol grip.
        // FirearmGripPitch matches the value the game uses for guns without a handle.
        GetAllGrabPoints();
        if (weaponModScript.modPosableGrabPoints == null || weaponModScript.modPosableGrabPoints.Count == 0)
        {
            GameObject handle = AddWeaponHandle();
            handle.transform.SetPositionAndRotation(wGrip, gunRot * Quaternion.Euler(FirearmGripPitch, 0f, 0f));
        }
        else if (weaponModScript.mainGrabPoints != null)
        {
            foreach (var gp in weaponModScript.mainGrabPoints)
                if (gp) gp.transform.position = wGrip;
        }

        foreach (var gp in weaponModScript.modPosableGrabPoints)
        {
            if (gp && gp.handPoseGripToSet == HandPoseGrip.None)
                gp.handPoseGripToSet = HandPoseGrip.PistolGrip;
        }

        // Add colliders if the model has none so it can be picked up.
        if (weaponToModRoot.GetComponentInChildren<Collider>(true) == null)
            AutoAddColliders();

        EditorUtility.SetDirty(weaponToModRoot);
        SceneView.RepaintAll();
        string how = haveGeo ? $"mesh geometry, confidence {geo.confidence:P0}" : "model bounds";
        Debug.Log($"[Firearm] Set up {weaponType} ({how}). Muzzle, grip and effect points placed. Tune fire settings on the FirearmMod. Leave muzzle flash, casings, sounds and recoil blank to use the game defaults.");
    }

    /// <summary>Moves the muzzle to the front of the barrel and the grip onto the handle.</summary>
    // The muzzle is the average of the frontmost vertices. The grip is the average of the vertices
    // behind the middle and below the barrel. Values stay as passed in when there are too few vertices.
    private static void SnapFirearmMarkersToGeometry(Transform modelRoot, Transform magazine, Vector3 fwd, Vector3 up,
        ref Vector3 muzzle, ref Vector3 grip)
    {
        if (modelRoot == null || fwd.sqrMagnitude < 1e-6f || up.sqrMagnitude < 1e-6f) return;

        var points = new List<Vector3>();
        foreach (var mf in modelRoot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
            if (magazine != null && mf.transform.IsChildOf(magazine)) continue;
            var verts = mf.sharedMesh.vertices;
            var toWorld = mf.transform.localToWorldMatrix;
            for (int i = 0; i < verts.Length; i++) points.Add(toWorld.MultiplyPoint3x4(verts[i]));
        }
        if (points.Count < 24) return;

        fwd = fwd.normalized;
        up = up.normalized;

        Vector3 centre = Vector3.zero;
        foreach (var pt in points) centre += pt;
        centre /= points.Count;

        // Muzzle: the frontmost vertices.
        var along = points.OrderByDescending(pt => Vector3.Dot(pt, fwd)).ToList();
        int frontCount = Mathf.Max(6, Mathf.RoundToInt(along.Count * 0.03f));
        Vector3 front = Vector3.zero;
        for (int i = 0; i < frontCount; i++) front += along[i];
        muzzle = front / frontCount;

        // Grip: everything behind the center and below the barrel line.
        Vector3 handle = Vector3.zero;
        int handleCount = 0;
        foreach (var pt in points)
        {
            Vector3 d = pt - centre;
            if (Vector3.Dot(d, fwd) < 0f && Vector3.Dot(d, up) < 0f)
            {
                handle += pt;
                handleCount++;
            }
        }
        if (handleCount >= 8) grip = handle / handleCount;
    }

    /// <summary>Combines the whole model, without its magazine, into one mesh in the root's space, or returns null if there is nothing to combine.</summary>
    private static Mesh CombineModelMesh(Transform modelRoot, Transform magazine)
    {
        if (modelRoot == null) return null;

        var filters = modelRoot.GetComponentsInChildren<MeshFilter>(true)
            .Where(m => m.sharedMesh != null && m.sharedMesh.vertexCount > 0)
            .Where(m => magazine == null || !m.transform.IsChildOf(magazine))
            .ToList();
        if (filters.Count == 0) return null;

        Matrix4x4 toRoot = modelRoot.worldToLocalMatrix;
        var instances = new CombineInstance[filters.Count];
        for (int i = 0; i < filters.Count; i++)
        {
            instances[i].mesh = filters[i].sharedMesh;
            instances[i].transform = toRoot * filters[i].transform.localToWorldMatrix;
            instances[i].subMeshIndex = 0;
        }

        var combined = new Mesh { name = modelRoot.name + " (combined for analysis)" };
        combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        combined.CombineMeshes(instances, true, true);
        return combined.vertexCount >= 8 ? combined : null;
    }

    /// <summary>The model's size in world units, from its renderer bounds when it has any.</summary>
    private static Vector3 ModelWorldSize(Transform modelRoot, Vector3 analysisSize, Transform analysedIn)
    {
        var renderers = modelRoot != null ? modelRoot.GetComponentsInChildren<Renderer>(true) : null;
        if (renderers != null && renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b.size;
        }

        Vector3 scaled = analysedIn != null ? analysedIn.TransformVector(analysisSize) : analysisSize;
        return new Vector3(Mathf.Abs(scaled.x), Mathf.Abs(scaled.y), Mathf.Abs(scaled.z));
    }

    /// <summary>Rough gun setup from the model bounds, used when the mesh can't be read.</summary>
    // The barrel is the longest axis, the muzzle is at its end, and the grip is a bit back and below center.
    private static void FirearmFrameFromBounds(Transform root, out Vector3 muzzle, out Vector3 grip,
        out Vector3 fwd, out Vector3 up, out Vector3 size)
    {
        var rends = root.GetComponentsInChildren<Renderer>(true)
            .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer).ToArray();
        Bounds b = rends.Length > 0 ? rends[0].bounds : new Bounds(root.position, Vector3.one * 0.2f);
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

        size = b.size;
        float ax = Mathf.Abs(size.x), ay = Mathf.Abs(size.y), az = Mathf.Abs(size.z);
        float along;
        if (ax >= ay && ax >= az) { fwd = Vector3.right;   along = ax; }
        else if (az >= ay)        { fwd = Vector3.forward; along = az; }
        else                      { fwd = Vector3.up;      along = ay; }
        up = (fwd == Vector3.up) ? Vector3.forward : Vector3.up;

        Vector3 c = b.center;
        muzzle = c + fwd * (along * 0.5f);
        grip   = c - fwd * (along * 0.15f) - up * (along * 0.18f);
    }


    private void UpdateWeaponType()
    {
        if(weaponToModRoot)
        {
            if(weaponToModRoot.TryGetComponent(out WeaponMod weaponMod))
            {
                weaponMod.weaponType = weaponType;
                
                if (weaponMod.damageCollider)
                {
                    weaponMod.damageCollider.weaponType = weaponType;
                }
                
                AddWeaponComponents(weaponToModRoot);
            }
        }
    }


    /// <summary>Copies the older premade stats for the Weapon Type into the WeaponMod.</summary>
    private void CopyWeaponStatsFromWeaponType()
    {
        if (!weaponModScript)
            return;

        string premade = PremadeStatsName(weaponType);
        if (premade == null)
            return;

        DamageColliderStats stats = Resources.Load<DamageColliderStats>("Weapon Stats/Premade Weapon Stats/" + premade);
        if (!stats)
            return;

        Undo.RecordObject(weaponModScript, "Copy Premade Stats");

        weaponModScript.UnpinOnHit = stats.UnpinOnHit;
        weaponModScript.UnpinPuppetAmount = stats.UnpinPuppetAmount;

        weaponModScript.ForceToApplyToPuppet = stats.ForceToApplyToPuppet;
        weaponModScript.MaximumForceToApplyToPuppet = stats.MaximumForceToApplyToPuppet;

        weaponModScript.AddForceMultiplier = stats.AddForceMultiplier;
        weaponModScript.ForceMultiplier = stats.ForceMultiplier;

        weaponModScript.doesAdditionalDamage = stats.doesAdditionalDamage;
        weaponModScript.additionalDamage = stats.additionalDamage;

        weaponModScript.DestructibleDamageMultiplier = stats.DestructibleDamageMultiplier;

        weaponModScript.ForceEnemyDamageReaction = stats.ForceEnemyDamageReaction;
        weaponModScript.ForceEnemyDamageReactionInt = stats.ForceEnemyDamageReactionInt;

        EditorUtility.SetDirty(weaponModScript);
        statsObject = null;
    }

    /// <summary>The premade stats asset name for a Weapon Type, or null when that type has none (guns, bows, grenades).</summary>
    private static string PremadeStatsName(WeaponType type)
    {
        switch (type)
        {
            case WeaponType.Sword:
            case WeaponType.ClassicKatana:
            case WeaponType.TechKatana:
                return "Sword";
            case WeaponType.Shield:
                return "Shield";
            case WeaponType.Kunai:
            case WeaponType.CombatKnife:
                return "CombatKnife";
            case WeaponType.WarHammer:
                return "WarHammer";
            case WeaponType.LightHammer:
                return "LightHammer";
            case WeaponType.HeroBaton:
                return "HeroBaton";
            case WeaponType.Staff:
                return "Staff";
            case WeaponType.Spear:
                return "Spear";
            default:
                return null;
        }
    }


    private void UpdateWeaponAbility()
    {
        
        if(weaponModScript)
        {
            weaponModScript.weaponAbility = weaponAbility;
        }
        
        
        
        switch (weaponAbility)
        {
            case WeaponAbility.ArcWave:
                CreateArcWaveTracker();
                break;
            
            case WeaponAbility.StabAnything:
                CreateStabber();
                break;
            
            case WeaponAbility.Teleport:
                break;
            
            case WeaponAbility.Recall:
                break;
            
            case WeaponAbility.BounceAndRecall:
                break;
            
            case WeaponAbility.Force:
                break;
        }
    }
    

    // Saves into the existing prefab, or creates a new one.
    public void SaveWeaponModPrefab()
    {
        DisableDebugShapes();
        GetAllGrabPoints();
        GetAllColliders();
        
        if (finalPrefab)
        {
            Debug.Log("Saving Weapon Mod Prefab: " + finalPrefab.name);
            PrefabUtility.ApplyPrefabInstance(weaponToModRoot, InteractionMode.UserAction);
        }
        else if(weaponToModRoot)
        {
            if(PrefabUtility.IsPartOfRegularPrefab(weaponToModRoot))
            {
                Debug.Log("Saving Weapon Mod Prefab: " + weaponToModRoot.name);
                PrefabUtility.ApplyPrefabInstance(weaponToModRoot, InteractionMode.UserAction);
                
                if(!finalPrefab)
                    finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(weaponToModRoot);
            }
            else
            {
                // The name isn't saved across script reloads, so get it from the root.
                if (string.IsNullOrEmpty(weaponModName))
                {
                    weaponModName = weaponToModRoot.name.EndsWith(" Root")
                        ? weaponToModRoot.name.Substring(0, weaponToModRoot.name.Length - " Root".Length)
                        : weaponToModRoot.name;
                }

                weaponModName = weaponModName.Replace("(Clone)", "").Trim();

                Debug.Log("Saving Weapon Mod Prefab as a Prefab Asset and Connecting: " + weaponModName);
                finalPrefab = PrefabUtility.SaveAsPrefabAssetAndConnect(weaponToModRoot, 
                    DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Weapon, weaponModName) + ".prefab", InteractionMode.UserAction);
            }
        }
    }
    
    
    
    private void ResetAllData(bool includeOriginalModel = true)
    {
        FolderSetupComplete = false;
        
        weaponModel = null;
        statsObject = null;
        firearmObject = null;
        weaponToModRoot = null;
        finalPrefab = null;
        
        infusionMesh = null;
        scaler = null;
        weaponModScript = null;
        
        weaponModName = "";
        
        if (includeOriginalModel)
            originalWeaponModel = null;
        
        lastOriginalWeaponModel = null;
        lastWeaponType = WeaponType.None;
        lastWeaponToModRoot = null;

        weaponType = WeaponType.None;
        weaponAbility = WeaponAbility.None;
    }


    public void EnableDebugShapes()
    {
        if(!weaponToModRoot)
            return;
        
        DebugShape[] debugShapes = weaponToModRoot.GetComponentsInChildren<DebugShape>();
        
        foreach (var shape in debugShapes)
        {
            if(shape)
                shape.EnableShapes();
        }
    }

    public void DisableDebugShapes()
    {
        if(!weaponToModRoot)
            return;
        
        DebugShape[] debugShapes = weaponToModRoot.GetComponentsInChildren<DebugShape>();
        
        foreach (var shape in debugShapes)
        {
            if(shape)
                shape.DisableShapes();
        }
    }
    
    
    public void OpenFolderAfterModsBuild()
    {
        GetDataHolder();
        
        if(dataHolder.lastAddressableBuildPath != "")
        {
            EditorUtility.RevealInFinder(dataHolder.lastAddressableBuildPath);
        }
        else
        {
            EditorUtility.RevealInFinder(DemiModBase.exportPath);
        }
    }

    public void PostBuildCleanup()
    {
        GetDataHolder();
        
        GetCurrentWeapon();
    }
    
    public void GetCurrentWeapon()
    {
        if (!finalPrefab && dataHolder.lastWeaponFinalPrefab)
        {
            finalPrefab = dataHolder.lastWeaponFinalPrefab;
        }

        if (!finalPrefab)
        {
            if (weaponToModRoot)
            {
                finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(weaponToModRoot);
            }
        }
        
        if(dataHolder.lastWeaponModRoot)
        {
            weaponToModRoot = dataHolder.lastWeaponModRoot;
        }
        else
        {
            if(dataHolder.lastWeaponModRootName != "")
            {
                weaponToModRoot = GameObject.Find(dataHolder.lastWeaponModRootName);
            }
        }
        
        if(dataHolder.lastWeaponModScript)
        {
            weaponModScript = dataHolder.lastWeaponModScript;
        }
        else if(weaponToModRoot)
        {
            weaponModScript = weaponToModRoot.GetComponent<WeaponMod>();
        }
        
        if(dataHolder.lastWeaponModel)
        {
            originalWeaponModel = dataHolder.lastWeaponModel;
        }
        else
        {
            if(dataHolder.lastWeaponModelName != "")
            {
                originalWeaponModel = GameObject.Find(dataHolder.lastWeaponModelName);
            }
        }
    }

    public enum WeaponModType
    {
        MeshReplacement,
        CustomWeapon
    }


    #region Base Code Stuff
    
    public DataHolder dataHolder;
    public bool FolderSetupComplete = false;
    public BuildTarget buildTarget = BuildTarget.StandaloneWindows64;
    float vSbarValue;
    public Vector2 scrollPosition = Vector2.zero;
    
    [MenuItem("Project Demigod/Weapon Mod Exporter")]
    public static void ShowMapWindow()
    {
        GetWindow<ProjectDemiModWeaponExporter>("Weapon Mod Exporter");
    }
    
    public void GetDataHolder()
    {
        if(!dataHolder)
            dataHolder = Resources.Load<DataHolder>("DataHolder");
    }

    public void SetDefaultModLocation()
    {
        if (dataHolder)
        {
            dataHolder.userDefinedModsLocation = EditorUtility.OpenFolderPanel("Select Directory", "", "");
        }
    }
    
    #endregion
}

#endif