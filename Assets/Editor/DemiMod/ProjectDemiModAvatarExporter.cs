#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using System.Linq;
using System.IO;


public class ProjectDemiModAvatarExporter : EditorWindow
{
    public DataHolder dataHolder;
    
    public HandPoseCopier handPoseCopierScript;
    public WeblineRenderer weblineRendererScript;
    
    // Mod fields
    private GameObject originalAvatarModel;
    public GameObject lastOriginalAvatarModel;
    public GameObject playerAvatar;
    // An avatar that was already set up, to edit without running Setup again.
    private GameObject existingAvatarToEdit;
    private GameObject lastExistingAvatarToEdit;
    public Animator animator;
    public PlayerAvatar playerAvatarScript;

    private bool showDebugShapesFoldout;
    public string avatarNameString = "";
    
    
    public bool FolderSetupComplete = false;
    public bool AvatarSetupComplete = false;
    public bool CustomMaterialSettingsComplete = false;
    public bool CustomHandPoseSettingsComplete = false;
    
    
    public BuildTarget buildTarget = BuildTarget.StandaloneWindows64;
    
    
    float vSbarValue;
    public Vector2 scrollPosition = Vector2.zero;
    
    private GameObject finalPrefab;
    
    private string playerAvatarName;

    // Cached preflight scan for the Build & Publish step.
    private readonly DemiMod.EditorUI.DemiModExporterShared.PreflightState preflight =
        new DemiMod.EditorUI.DemiModExporterShared.PreflightState();

    // Wizard
    public int wizardStep;
    static readonly string[] WizardTitles = { "Source", "Setup", "Materials", "Hand Poses & Body", "Build & Publish" };
    /// <summary>Jumps to a wizard step.</summary>
    public void SetWizardStep(int step) => wizardStep = Mathf.Clamp(step, 0, WizardTitles.Length - 1);
    
    [MenuItem("Project Demigod/Avatar Mod Exporter")]
    public static void ShowMapWindow() 
    {
        GetWindow<ProjectDemiModAvatarExporter>("Avatar Mod Exporter");
    }
    
    private void Awake() 
    {
        if(buildTarget == BuildTarget.NoTarget)
            buildTarget = BuildTarget.StandaloneWindows64;

        GetDataHolder();
    }
    
    
    private void OnGUI()
    {
        #region Opening GUI
        
        EditorGUIUtility.labelWidth = 160;
        DemiMod.EditorUI.DemiModEditorUI.Header("Avatar Mod Exporter", "Build & publish a player avatar to mod.io", DemiMod.EditorUI.DemiModEditorUI.AvatarIcon);
        
        GUILayoutOption[] options = { GUILayout.MaxWidth(1000), GUILayout.MinWidth(250) };
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, options);

        #endregion
        
        #region Mod Storage Locations
        
        if(!dataHolder)
            GetDataHolder();
        
        DemiMod.EditorUI.DemiModExporterShared.DrawModLocationSection();

        #endregion

        DrawWizardHeader();

        // Step 0: Source
        if (wizardStep == 0)
        {
        // Drop an avatar that is already set up to load its references.
        existingAvatarToEdit = EditorGUILayout.ObjectField(
            new GUIContent("Edit Existing Avatar",
                "Drop an avatar that already has a PlayerAvatar, like an exported mod, to edit it without running Setup Avatar again."),
            existingAvatarToEdit, typeof(GameObject), true) as GameObject;
        if (existingAvatarToEdit != lastExistingAvatarToEdit)
        {
            lastExistingAvatarToEdit = existingAvatarToEdit;
            if (existingAvatarToEdit) LoadExistingAvatar(existingAvatarToEdit);
        }

        DemiModBase.AddLineAndSpace();


        originalAvatarModel = EditorGUILayout.ObjectField("Original Avatar Model", originalAvatarModel, typeof(GameObject), true) as GameObject;

        // An avatar that is already set up belongs in "Edit Existing Avatar", so load it there instead of running Setup again.
        if (originalAvatarModel != null && originalAvatarModel != lastOriginalAvatarModel
            && originalAvatarModel.GetComponentInChildren<PlayerAvatar>() != null)
        {
            GameObject alreadySetUp = originalAvatarModel;
            originalAvatarModel = null;
            Debug.LogWarning($"[Avatar] '{alreadySetUp.name}' is already set up, so it was loaded for " +
                "editing. Put set-up avatars in 'Edit Existing Avatar'.");
            existingAvatarToEdit = alreadySetUp;
            lastExistingAvatarToEdit = alreadySetUp;
            LoadExistingAvatar(alreadySetUp);
        }

        if (originalAvatarModel == null)
        {
            EditorGUILayout.HelpBox("Drag the avatar model here to continue.", MessageType.Info);
        }
       
        if (originalAvatarModel || playerAvatar) 
        {
            if(originalAvatarModel)
                EditorGUILayout.HelpBox(originalAvatarModel.name + " will be tested for correct settings.", MessageType.Info);
    
            DemiModBase.AddLineAndSpace();
            
            playerAvatar = EditorGUILayout.ObjectField("Player Avatar", playerAvatar, typeof(GameObject), true) as GameObject;
        }

        if (originalAvatarModel != null && lastOriginalAvatarModel != null)
        {
            if(originalAvatarModel != lastOriginalAvatarModel)
            {
                ResetAllData();
            }
        }
        
        lastOriginalAvatarModel = originalAvatarModel;
        
        
        DemiModBase.AddLineAndSpace();
        
        
        #region SwitchPlatforms
        
        DemiMod.EditorUI.DemiModExporterShared.DrawPlatformSwitchButtons();

        #endregion
        
        
        DemiModBase.AddLineAndSpace();


        }

        // Step 1: Setup
        if (wizardStep == 1)
        {
            #region UI Colors
            
            GUI.color = Color.white;
            
            DemiModBase.AddLineAndSpace();
            
            
            EditorGUILayout.HelpBox("Use this button first to get all references and add necessary scripts.", MessageType.Info);
            
            AvatarSetupComplete = playerAvatarScript != null && animator != null && animator.avatar != null && animator.avatar.isHuman;
            
            
            if (AvatarSetupComplete)
            {
                GUI.color = Color.green;
            }
            else
            {
                GUI.color = Color.white;
            }
            
            #endregion
            
            if (GUILayout.Button("Setup Avatar", GUILayout.Height(20)))
            {
                SetupAvatar();
            }

            // Reset the tint so it only applies to this button.
            GUI.color = Color.white;
        }

        // Step 2: Materials
        if (wizardStep == 2)
        {
            #region UI Layout
            
            if (FolderSetupComplete)
            {
                GUI.color = Color.green;
            }
            else
            {
                GUI.color = Color.white;
            }
            
            
            DemiModBase.AddLineAndSpace();
            
            
            GUI.color = Color.white;
            EditorGUILayout.HelpBox("Collect all data about the Avatar's renderers and materials, so users can customize them in game. Warning. " +
                                    "These buttons will clear all material settings and any changes you made.", MessageType.Info);
            
            GUILayout.BeginHorizontal("Material Settings", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);

            if (CustomMaterialSettingsComplete)
            {
                GUI.color = Color.green;
            }
            else
            {
                GUI.color = Color.white;
            }
            
            #endregion
            
            
            if (GUILayout.Button("Create Custom Material Settings", GUILayout.Height(20)))
            {
                GenerateCustomMaterialSettings();
            }

            GUI.color = Color.red;
            if (GUILayout.Button("Clear Custom Material Settings", GUILayout.Height(20)))
            {
                ClearCustomMaterialSettings();
            }

            GUI.color = Color.white;
            if (GUILayout.Button("Generate Variant Groups", GUILayout.Height(20)))
            {
                GenerateVariantGroups();
            }
            EditorGUILayout.HelpBox("Groups renderers that share a 'groupName' on the PlayerAvatar into variants players can switch between in game.", MessageType.None);

            #region UI Layout

            GUILayout.EndHorizontal();
            
            GUI.color = Color.white;
            
            DemiModBase.AddLineAndSpace();
            
            
        }

        // Step 3: Hand poses and body
        if (wizardStep == 3)
        {
            // Bakes the hand poses from the humanoid rig without Play Mode. The game builds weapon grips from the fist and open hand.
            using (new EditorGUI.DisabledScope(animator == null || animator.avatar == null || !animator.avatar.isHuman))
            {
                string handPoseAvatarName = playerAvatarScript != null ? playerAvatarScript.gameObject.name
                    : playerAvatar != null ? playerAvatar.name : "Avatar";

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (DemiMod.EditorUI.DemiModEditorUI.AccentButton("Bake Hand Poses (No Play Mode)", DemiMod.EditorUI.DemiModEditorUI.CogIcon, 28))
                    {
                        // Use this avatar's own pose library if it has one.
                        var perAvatar = DemiMod.Pose.DemiModAvatarPoseGenerator.GetOrCreatePerAvatarLibrary(handPoseAvatarName, false);
                        // Bake onto the PlayerAvatar. The JSON file is only for older mods.
                        var avScript = playerAvatarScript != null ? playerAvatarScript
                            : (playerAvatar != null ? playerAvatar.GetComponent<PlayerAvatar>() : null);
                        int n = DemiMod.Pose.DemiModAvatarPoseGenerator.BakeToAvatar(animator, avScript, perAvatar);
                        CustomHandPoseSettingsComplete = n > 0;
                    }

                    if (DemiMod.EditorUI.DemiModEditorUI.Button("Tune Poses", DemiMod.EditorUI.DemiModEditorUI.CogIcon, 28))
                    {
                        var perAvatar = DemiMod.Pose.DemiModAvatarPoseGenerator.GetOrCreatePerAvatarLibrary(handPoseAvatarName, true);
                        DemiMod.Pose.DemiModPoseAuthoringWindow.ShowFor(perAvatar);
                    }
                }
            }
            EditorGUILayout.LabelField("Bakes the fist, open hand, sphere, pistol and relaxed poses. Setup already does this once. \"Tune Poses\" opens finger curl sliders with a live preview.", EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUI.DisabledScope(playerAvatarScript == null || playerAvatar == null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Mirror Hands: Left to Right", GUILayout.Height(20))) MirrorHands(true);
                if (GUILayout.Button("Right to Left", GUILayout.Height(20))) MirrorHands(false);
            }
            EditorGUILayout.LabelField("Copies the palm, web origin and grab points from one hand to the other, mirrored.", EditorStyles.wordWrappedMiniLabel);

            using (new EditorGUI.DisabledScope(playerAvatarScript == null || animator == null))
            {
                if (GUILayout.Button("Re-place All Markers From the Mesh", GUILayout.Height(20)))
                {
                    int placed = DemiMod.Body.DemiModAvatarMarkers.PlaceAll(playerAvatarScript, animator);
                    Debug.Log($"[Avatar] Re-placed {placed} marker(s) on '{playerAvatarScript.gameObject.name}' from its mesh.");
                }
            }
            EditorGUILayout.HelpBox("Setup places every marker from the avatar's mesh: fingertips on the end of each finger, palms on the palm, " +
                                    "web origins on the wrist, eyes between the eyes, the belt and the wrist sizes. Move any of them in the Scene view " +
                                    "afterward. This button puts them all back where Setup would, overwriting your changes.", MessageType.None);

            if (GUILayout.Button("Auto-Detect Belt Area", GUILayout.Height(20)))
            {
                DemiMod.Body.DemiModBeltDetector.DetectBelt(animator);
            }
            EditorGUILayout.HelpBox("Finds the belt line and hip width from the mesh and sets up the holster slots for the utility belt. Select the avatar to see it.", MessageType.None);

            if (GUILayout.Button("Auto-Detect Wrist/Forearm Size", GUILayout.Height(20)))
            {
                DemiMod.Body.DemiModWristDetector.DetectWrists(animator);
            }
            EditorGUILayout.HelpBox("Reads forearm and wrist thickness on both arms so the DemiGauntlet and other wrist attachments don't clip. Edit it on ModWristData.", MessageType.None);

            // Reset the tint so the rest of the window isn't green.
            GUI.color = Color.white;

            #endregion

        }

        // Step 4: Build and publish
        if (wizardStep == 4)
        {
        
        
        DemiModBase.AddLineAndSpace();
        
        if(!finalPrefab && dataHolder && dataHolder.lastPlayerAvatarPrefab)
        {
            finalPrefab = dataHolder.lastPlayerAvatarPrefab;
        }
        
            
        using (new EditorGUI.DisabledScope(finalPrefab == null))
        {
            finalPrefab = EditorGUILayout.ObjectField("Final Prefab", finalPrefab, typeof(GameObject), true) as GameObject;
        }


        DemiModBase.AddLineAndSpace();


        #region Preflight

        // Shows what the export check will look at. It doesn't block the build.
        {
            GameObject scanTarget = playerAvatar != null ? playerAvatar : finalPrefab;
            DemiMod.EditorUI.DemiModExporterShared.DrawPreflightPanel(
                DemiModBase.ModType.Avatar, scanTarget,
                scanTarget != null ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(scanTarget) : null,
                preflight);
        }

        #endregion


        #region Build Addressables
        
        bool canBuild = finalPrefab != null;
        
        using (new EditorGUI.DisabledScope(!canBuild)) 
        {
            GUILayout.BeginHorizontal("Build the Mods", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            if (GUILayout.Button("Build for Windows (PCVR)", GUILayout.Height(20)))
            {
                DisableDebugRenderers();
                CheckIfCustomMaterialSettingsExist();
                SaveEnemyAvatarPrefab();
                
                GetDataHolder();

                dataHolder.lastPlayerAvatarPrefab = finalPrefab;
                dataHolder.lastPlayerAvatarName = playerAvatarScript.gameObject.name;
                
                AssetDatabase.Refresh();
                EditorUtility.SetDirty(dataHolder);
                AssetDatabase.SaveAssets();
                
                DemiModBase.ExportWindows(DemiModBase.ModType.Avatar, playerAvatar);
                
                PostBuildCleanup();
                
                EditorApplication.delayCall += () =>
                {
                    OpenFolderAfterModsBuild();
                };
            }

            if (GUILayout.Button("Build for Android (Quest)", GUILayout.Height(20)))
            {
                DisableDebugRenderers();
                CheckIfCustomMaterialSettingsExist();
                SaveEnemyAvatarPrefab();
                
                GetDataHolder();

                dataHolder.lastPlayerAvatarPrefab = finalPrefab;
                dataHolder.lastPlayerAvatarName = playerAvatarScript.gameObject.name;
                
                AssetDatabase.Refresh();
                EditorUtility.SetDirty(dataHolder);
                AssetDatabase.SaveAssets();
                
                DemiModBase.ExportAndroid(DemiModBase.ModType.Avatar, playerAvatar);
                
                PostBuildCleanup();
                
                EditorApplication.delayCall += () =>
                {
                    OpenFolderAfterModsBuild();
                };
            }
            
            GUILayout.EndHorizontal();
        }
        
        
        DemiModBase.AddLineAndSpace();

        
        #endregion
        
        
        #region Finish Setup
        
        using(new EditorGUI.DisabledScope(finalPrefab == null))
        {
            EditorGUILayout.HelpBox(" Use this button after building to finish setup for this avatar. Adds the hand pose JSON to the build folder.", MessageType.Info);
            if (GUILayout.Button("Finish Setup", GUILayout.Height(20)))
            {
                GetDataHolder();
                
                if (!playerAvatarScript)
                {
                    if(playerAvatar)
                        playerAvatarScript = playerAvatar.GetComponentInChildren<PlayerAvatar>();
                }
                
                if(string.IsNullOrEmpty(dataHolder.handPoseBuildLocation) == false)
                {
                    if(File.Exists(dataHolder.handPoseBuildLocation) && Directory.Exists(dataHolder.lastAddressableBuildPath))
                    {
                        Debug.Log("Attempting to Copy file: " + dataHolder.handPoseBuildLocation + " to " 
                                  + dataHolder.lastAddressableBuildPath + "/AvatarModHandPoses.json");
                        
                        FileUtil.CopyFileOrDirectory(dataHolder.handPoseBuildLocation,
                            Path.Combine(dataHolder.lastAddressableBuildPath + "/AvatarModHandPoses.json"));
                    }
                    else
                    {
                        Debug.Log("Hand Pose JSON file not found. Please create Hand Poses first.");
                    }
                }
                else
                {
                    Debug.Log("Hand Pose JSON file not found. Please create Hand Poses first.");
                }
            }
        }
        
        #endregion
        
        
        DemiModBase.AddLineAndSpace();
        
        
        // Upload to mod.io. Run Finish Setup first so the hand pose file is in the build folder.
        EditorGUILayout.HelpBox("Upload after running Finish Setup so the hand poses are included.", MessageType.Info);
        DemiMod.EditorUI.DemiModExporterShared.DrawPublishButton("Player Avatar");

        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(playerAvatar == null))
        {
            if (GUILayout.Button("Save Avatar Prefab", GUILayout.Height(20)))
            {
                SaveEnemyAvatarPrefab();
            }
        }

        
        DemiModBase.AddLineAndSpace();

        
        }

        // Step 3, continued: web and debug shapes
        if (wizardStep == 3)
        {
        #region Debug Shapes & Web

        GUI.color = Color.white;

        // Web preview and placement.
        EditorGUILayout.LabelField("Web", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(playerAvatar == null))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Enable Web", GUILayout.Height(20))) SetWebVisible(true);
            if (GUILayout.Button("Disable Web", GUILayout.Height(20))) SetWebVisible(false);
            if (GUILayout.Button("Recalculate Web Origins (Wrist)", GUILayout.Height(20))) RepositionWebOrigins();
        }
        EditorGUILayout.LabelField("Places the web origin on the wrist, aimed past the fingers so the web clears the hand.", EditorStyles.wordWrappedMiniLabel);

        GUILayout.Space(6);

        // Debug shapes, collapsed by default.
        showDebugShapesFoldout = EditorGUILayout.Foldout(showDebugShapesFoldout, "Debug Shapes", true);
        if (showDebugShapesFoldout)
        using (new EditorGUI.DisabledScope(playerAvatar == null))
        {
            GUILayout.BeginHorizontal("Debug Shapes", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            
            if (GUILayout.Button("Enable All Debug Shapes", GUILayout.Height(20)))
            {
                if (playerAvatarScript)
                {
                    EnableDebugRenderers();
                }
            }
            
            if (GUILayout.Button("Disable All Debug Shapes", GUILayout.Height(20)))
            {
                if (playerAvatarScript)
                {
                    DisableDebugRenderers();
                }
            }
            
            GUILayout.EndHorizontal();
            
            
            GUILayout.BeginHorizontal("Hand Shapes", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            

            if (GUILayout.Button("Enable All Hand Shapes", GUILayout.Height(20)))
            {
                if (playerAvatarScript)
                {
                    EnableHandShapes();
                }
            }


            if (GUILayout.Button("Disable All Hand Shapes", GUILayout.Height(20)))
            {
                if (playerAvatarScript)
                {
                    DisableHandShapes();
                }
            }
            
            GUILayout.EndHorizontal();
            
            
            GUILayout.BeginHorizontal("Marker Shapes", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            

            using (new EditorGUI.DisabledScope(playerAvatar == null))
            {
                if (GUILayout.Button("Enable Debug Shapes", GUILayout.Height(20)))
                {
                    EnableDebugShapes();
                }
            
                if (GUILayout.Button("Disable Debug Shapes", GUILayout.Height(20)))
                {
                    DisableDebugShapes();
                }
            }
            
            GUILayout.EndHorizontal();
        }
        
        
        
        #endregion


        }

        DrawWizardFooter();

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

        
        if (GUILayout.Button("Open Addressable Export Folder", GUILayout.Height(20)))
        {
            EditorApplication.delayCall += () =>
            {
                OpenFolderAfterModsBuild();
            };
        }
        
        EditorGUILayout.EndScrollView();
    }


    /// <summary>
    /// Loads an avatar that already has a PlayerAvatar so it can be edited and exported again without running Setup.
    /// </summary>
    private void LoadExistingAvatar(GameObject avatar)
    {
        if (avatar == null) return;
        var pa = avatar.GetComponentInChildren<PlayerAvatar>();
        if (pa == null)
        {
            Debug.LogWarning($"[Avatar] '{avatar.name}' has no PlayerAvatar. Use 'Original Avatar Model' and Setup Avatar for a new model.");
            existingAvatarToEdit = null;
            lastExistingAvatarToEdit = null;
            return;
        }

        playerAvatar = avatar;
        playerAvatarScript = pa;
        animator = pa.animator != null ? pa.animator : avatar.GetComponentInChildren<Animator>();
        avatarNameString = avatar.name;
        playerAvatarName = avatar.name;

        if (!weblineRendererScript) weblineRendererScript = avatar.GetComponentInChildren<WeblineRenderer>(true);
        if (!handPoseCopierScript) handPoseCopierScript = avatar.GetComponentInChildren<HandPoseCopier>(true);

        GetDataHolder();
        if (dataHolder) dataHolder.lastPlayerAvatarName = avatarNameString;

        bool humanoid = animator != null && animator.avatar != null && animator.avatar.isHuman;
        Debug.Log($"[Avatar] Loaded existing avatar '{avatar.name}'{(humanoid ? "" : " (note: the animator isn't humanoid)")}. No Setup needed, edit and export.");
    }

    private void SetupAvatar()
    {
        if (playerAvatar == null && originalAvatarModel)
        {
            playerAvatar = Instantiate(originalAvatarModel);
            
            // Hide the original model so nothing points at it.
            if(originalAvatarModel)
                originalAvatarModel.SetActive(false);
        }
        
        
        if (playerAvatar)
        {
            if (playerAvatar.name.Contains("(Clone)"))
            {
                playerAvatar.name = playerAvatar.name.Replace("(Clone)", "");
            }
                
            if(playerAvatar.name.Contains("Player Avatar") == false)
            {
                playerAvatar.name = "Player Avatar - " + playerAvatar.name;
            }
        }
        
        
        playerAvatarName = playerAvatar.name;
        
        GetDataHolder();
        dataHolder.lastPlayerAvatarName = playerAvatarName;
        
        if (!playerAvatar.GetComponentInChildren<PlayerAvatar>())
        {
            playerAvatarScript = playerAvatar.AddComponent<PlayerAvatar>();
        }
        
        playerAvatarScript = playerAvatar.GetComponentInChildren<PlayerAvatar>();
        
        avatarNameString = playerAvatar.name;

        if (avatarNameString.Contains("Player Avatar") == false)
        {
            avatarNameString = "Player Avatar - " + avatarNameString;
        }
        
        animator = playerAvatar.GetComponent<Animator>();

        if(animator == null)
        {
            Debug.LogError("Animator not found. Adding Animator component.");
            playerAvatar.AddComponent<Animator>();
            return;
        }
        else
        {
            Debug.Log("Animator found");
        }
        
        if(animator.avatar == null)
        {
            Debug.LogError("Avatar not found");
            return;
        }
        else
        {
            Debug.Log("Animator's Avatar found");
        }
        
        if (!animator.avatar.isHuman)
        {
            Debug.Log("Avatar Model is not humanoid! Please convert rig to humanoid in the inspector first.");
            EditorGUILayout.HelpBox("Avatar Model is not humanoid. Please convert rig to humanoid in the inspector first.", MessageType.Warning);
            return;
        }
        
        if (playerAvatar)
        {
            animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>("Avatar Hand Animator");
        }
        
        if (!handPoseCopierScript)
        {
            handPoseCopierScript = FindObjectOfType<HandPoseCopier>();
        }

        if(!weblineRendererScript)
        {
            weblineRendererScript = FindObjectOfType<WeblineRenderer>();
        }

        if(handPoseCopierScript)
        {
            GetDataHolder();
            dataHolder.handPoseCopierGameObject = handPoseCopierScript.gameObject;
            
            if (animator)
                handPoseCopierScript.avatarAnimator = animator;

            if (playerAvatarScript)
                handPoseCopierScript.playerAvatarScript = playerAvatarScript;
            
            handPoseCopierScript.avatarModFolderPath = 
                Path.Combine(Path.Combine(DemiModBase.unityAssetsAvatarModsFolderPath, playerAvatarScript.gameObject.name), "AvatarModHandPoses.json");
            
            dataHolder.handPoseBuildLocation = handPoseCopierScript.avatarModFolderPath;
            
            Debug.Log("Hand Pose Script location should now be: " + handPoseCopierScript.avatarModFolderPath);
        }

        if (weblineRendererScript)
        {
            weblineRendererScript.playerAvatar = playerAvatarScript;
        }
        
        playerAvatarScript.animator = animator;
        
        MapAvatarBody();

        // Belt and wrist sizes for the utility belt and the DemiGauntlet watch.
        DemiMod.Body.DemiModBeltDetector.DetectBelt(animator);
        DemiMod.Body.DemiModWristDetector.DetectWrists(animator);

        // Health and energy show on the DemiGauntlet watch, so healthAndEnergyBar is left empty.

        GenerateCustomMaterialSettings();

        // Bake the hand poses during Setup. "Bake Hand Poses" and "Tune Poses" can re-bake later.
        if (animator != null && animator.avatar != null && animator.avatar.isHuman && playerAvatarScript != null)
        {
            var poseLibrary = DemiMod.Pose.DemiModAvatarPoseGenerator.GetOrCreatePerAvatarLibrary(playerAvatarScript.gameObject.name, false);
            int baked = DemiMod.Pose.DemiModAvatarPoseGenerator.BakeToAvatar(animator, playerAvatarScript, poseLibrary);
            CustomHandPoseSettingsComplete = baked > 0;
            Debug.Log($"[Avatar] Setup baked {baked} hand pose(s) onto '{playerAvatarScript.gameObject.name}'.");
        }

        if(playerAvatarScript && playerAvatar)
        {
            SaveEnemyAvatarPrefab();
        }

        AvatarSetupComplete = true;
    }

    #region Map Avatar Body and Setup References
    
    private void MapAvatarBody()
    {
        GetAllHumanBoneReferences();

        // One skin sample shared by all the markers below.
        var skin = DemiMod.Body.DemiModAvatarMarkers.SkinSample.Build(animator.transform);

        SetupPalmsAndSpawnPoints(skin);
        
        SetFingerReferences(skin);
    }


    private void GetAllHumanBoneReferences()
    {
        if (playerAvatarScript.avatarHead == null)
        {
            playerAvatarScript.avatarHead = animator.GetBoneTransform(HumanBodyBones.Head);
        }
        
        if(playerAvatarScript.avatarEyes == null)
        {
            if (animator.GetBoneTransform(HumanBodyBones.Head).FindChildRecursive("Eyes Debug Capsule"))
            {
                playerAvatarScript.avatarEyes = animator.GetBoneTransform(HumanBodyBones.Head).FindChildRecursive("Eyes Debug Capsule");
            }
            else
            {
                GameObject eyes = Instantiate(Resources.Load("Eyes Debug Capsule", typeof(GameObject))) as GameObject;
                Vector3 markerSize = eyes.transform.localScale;   // world size before parenting

                // Parent without keeping world position, or the eye point ends up at the scene origin.
                eyes.transform.SetParent(playerAvatarScript.avatarHead, false);
                eyes.transform.localPosition = Vector3.zero;
                eyes.transform.localRotation = Quaternion.identity;

                // Undo the head bone's scale so the marker keeps its size on rigs imported at 0.01.
                Vector3 headScale = playerAvatarScript.avatarHead.lossyScale;
                eyes.transform.localScale = new Vector3(
                    Mathf.Approximately(headScale.x, 0f) ? markerSize.x : markerSize.x / headScale.x,
                    Mathf.Approximately(headScale.y, 0f) ? markerSize.y : markerSize.y / headScale.y,
                    Mathf.Approximately(headScale.z, 0f) ? markerSize.z : markerSize.z / headScale.z);

                playerAvatarScript.avatarEyes = eyes.transform;
            }

            // Snap to the eye bones if the rig has them, otherwise estimate from the face.
            DemiMod.EditorUI.DemiModExportGate.TryPlaceAvatarEyes(playerAvatarScript);

            Debug.Log("Eyes Debug Shape created and placed at the avatar's eye height. Nudge it in the " +
                      "Scene view if it isn't between the eyes. The game lines this point up " +
                      "with the player's headset.");
        }
                
        if(playerAvatarScript.leftHand == null)
        {
            playerAvatarScript.leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        }
                
        if(playerAvatarScript.rightHand == null)
        {
            playerAvatarScript.rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
                
        if(playerAvatarScript.leftForearm == null)
        {
            playerAvatarScript.leftForearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        }
                
        if(playerAvatarScript.rightForearm == null)
        {
            playerAvatarScript.rightForearm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        }
        
        if(playerAvatarScript.leftForearmTwist == null)
        {
            if (playerAvatarScript.leftForearm.parent)
            {
                foreach (Transform forearmChild in playerAvatarScript.leftForearm.parent)
                {
                    if(forearmChild.name.Contains("Twist") || forearmChild.name.Contains("twist"))
                        playerAvatarScript.leftForearmTwist = forearmChild;
                }

                if (playerAvatarScript.leftForearmTwist == null)
                {
                    foreach (Transform forearmChild in playerAvatarScript.leftForearm)
                    {
                        if(forearmChild.name.Contains("Twist") || forearmChild.name.Contains("twist"))
                            playerAvatarScript.leftForearmTwist = forearmChild;
                    }
                }
            }
        }
        
        if(playerAvatarScript.rightForearmTwist == null)
        {
            if (playerAvatarScript.rightForearm.parent)
            {
                foreach (Transform forearmChild in playerAvatarScript.rightForearm.parent)
                {
                    if(forearmChild.name.Contains("Twist") || forearmChild.name.Contains("twist"))
                        playerAvatarScript.rightForearmTwist = forearmChild;
                }
                
                if(playerAvatarScript.rightForearmTwist == null)
                {
                    foreach (Transform forearmChild in playerAvatarScript.rightForearm)
                    {
                        if(forearmChild.name.Contains("Twist") || forearmChild.name.Contains("twist"))
                            playerAvatarScript.rightForearmTwist = forearmChild;
                    }
                }
            }
        }
        
        
        // Fingers
        playerAvatarScript.leftIndexRoot = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
        playerAvatarScript.leftIndexIntermediate = animator.GetBoneTransform(HumanBodyBones.LeftIndexIntermediate);
        playerAvatarScript.leftIndexEnd = animator.GetBoneTransform(HumanBodyBones.LeftIndexDistal);
        
        playerAvatarScript.leftMiddleRoot = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        playerAvatarScript.leftMiddleIntermediate = animator.GetBoneTransform(HumanBodyBones.LeftMiddleIntermediate);
        playerAvatarScript.leftMiddleEnd = animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
        
        playerAvatarScript.leftRingRoot = animator.GetBoneTransform(HumanBodyBones.LeftRingProximal);
        playerAvatarScript.leftRingIntermediate = animator.GetBoneTransform(HumanBodyBones.LeftRingIntermediate);
        playerAvatarScript.leftRingEnd = animator.GetBoneTransform(HumanBodyBones.LeftRingDistal);
        
        playerAvatarScript.leftPinkyRoot = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
        playerAvatarScript.leftPinkyIntermediate = animator.GetBoneTransform(HumanBodyBones.LeftLittleIntermediate);
        playerAvatarScript.leftPinkyEnd = animator.GetBoneTransform(HumanBodyBones.LeftLittleDistal);
        
        playerAvatarScript.leftThumbRoot = animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal);
        playerAvatarScript.leftThumbIntermediate = animator.GetBoneTransform(HumanBodyBones.LeftThumbIntermediate);
        playerAvatarScript.leftThumbEnd = animator.GetBoneTransform(HumanBodyBones.LeftThumbDistal);
        
        
        playerAvatarScript.rightIndexRoot = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        playerAvatarScript.rightIndexIntermediate = animator.GetBoneTransform(HumanBodyBones.RightIndexIntermediate);
        playerAvatarScript.rightIndexEnd = animator.GetBoneTransform(HumanBodyBones.RightIndexDistal);
        
        playerAvatarScript.rightMiddleRoot = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        playerAvatarScript.rightMiddleIntermediate = animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate);
        playerAvatarScript.rightMiddleEnd = animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal);
        
        playerAvatarScript.rightRingRoot = animator.GetBoneTransform(HumanBodyBones.RightRingProximal);
        playerAvatarScript.rightRingIntermediate = animator.GetBoneTransform(HumanBodyBones.RightRingIntermediate);
        playerAvatarScript.rightRingEnd = animator.GetBoneTransform(HumanBodyBones.RightRingDistal);
        
        playerAvatarScript.rightPinkyRoot = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        playerAvatarScript.rightPinkyIntermediate = animator.GetBoneTransform(HumanBodyBones.RightLittleIntermediate);
        playerAvatarScript.rightPinkyEnd = animator.GetBoneTransform(HumanBodyBones.RightLittleDistal);
        
        playerAvatarScript.rightThumbRoot = animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
        playerAvatarScript.rightThumbIntermediate = animator.GetBoneTransform(HumanBodyBones.RightThumbIntermediate);
        playerAvatarScript.rightThumbEnd = animator.GetBoneTransform(HumanBodyBones.RightThumbDistal);
    }
    
    
    /// <summary>Draws the step tabs and a short status line.</summary>
    private void DrawWizardHeader()
    {
        AvatarSetupComplete = playerAvatarScript != null && animator != null && animator.avatar != null && animator.avatar.isHuman;

        wizardStep = GUILayout.Toolbar(Mathf.Clamp(wizardStep, 0, WizardTitles.Length - 1), WizardTitles);
        DemiMod.EditorUI.DemiModEditorUI.SectionHeader($"Step {wizardStep + 1} of {WizardTitles.Length}: {WizardTitles[wizardStep]}", DemiMod.EditorUI.DemiModEditorUI.AvatarIcon);

        string src = playerAvatar ? playerAvatar.name : (originalAvatarModel ? originalAvatarModel.name : "none");
        EditorGUILayout.HelpBox(
            $"Avatar: {src}\nSetup {(AvatarSetupComplete ? "✓" : "-")}    Materials {(CustomMaterialSettingsComplete ? "✓" : "-")}    Hand Poses {(CustomHandPoseSettingsComplete ? "✓" : "-")}",
            MessageType.None);
        DemiModBase.AddLineAndSpace();
    }

    /// <summary>Draws the Back, Save Prefab and Next buttons.</summary>
    private void DrawWizardFooter()
    {
        bool canAdvance = CanAdvanceAvatar(out string hint);

        // Always draw the navigation row untinted.
        GUI.color = Color.white;
        DemiModBase.AddLineAndSpace();
        if (wizardStep < WizardTitles.Length - 1 && !canAdvance && !string.IsNullOrEmpty(hint))
            EditorGUILayout.HelpBox(hint, MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(wizardStep == 0))
                if (GUILayout.Button("< Back", GUILayout.Height(24))) wizardStep = Mathf.Max(0, wizardStep - 1);

            using (new EditorGUI.DisabledScope(playerAvatar == null))
                if (GUILayout.Button("Save Prefab", GUILayout.Height(24))) SaveEnemyAvatarPrefab();

            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(wizardStep >= WizardTitles.Length - 1 || !canAdvance))
                if (GUILayout.Button("Next >", GUILayout.Height(24))) wizardStep = Mathf.Min(WizardTitles.Length - 1, wizardStep + 1);
        }
    }

    /// <summary>Whether the current step is done so Next can be pressed. Materials and hand poses are optional.</summary>
    private bool CanAdvanceAvatar(out string hint)
    {
        hint = null;
        switch (wizardStep)
        {
            case 0:
                if (originalAvatarModel == null && playerAvatar == null)
                { hint = "Add an avatar model, or drop an avatar that is already set up, to continue."; return false; }
                return true;
            case 1:
                if (!AvatarSetupComplete)
                { hint = "Run \"Setup Avatar\" first (needs a humanoid avatar with a PlayerAvatar)."; return false; }
                return true;
            default:
                return true;
        }
    }

    private void SetWebVisible(bool on)
    {
        if (playerAvatarScript == null) return;

        Transform[] webObjects =
        {
            playerAvatarScript.leftWeblineOriginPoint, playerAvatarScript.rightWeblineOriginPoint,
            playerAvatarScript.leftWebGrabHandPositionUpper, playerAvatarScript.leftWebGrabHandPositionLower,
            playerAvatarScript.rightWebGrabHandPositionUpper, playerAvatarScript.rightWebGrabHandPositionLower,
        };
        foreach (Transform t in webObjects)
            if (t) t.gameObject.SetActive(on);

        // The web line is drawn by a WeblineRenderer in the scene, not on the avatar.
        if (!weblineRendererScript) weblineRendererScript = playerAvatar.GetComponentInChildren<WeblineRenderer>(true);
        if (!weblineRendererScript) weblineRendererScript = FindObjectOfType<WeblineRenderer>();
        if (weblineRendererScript)
        {
            weblineRendererScript.enabled = on;
            if (on)
            {
                weblineRendererScript.playerAvatar = playerAvatarScript;
                weblineRendererScript.leftWeblineOrigin = playerAvatarScript.leftWeblineOriginPoint;
                weblineRendererScript.rightWeblineOrigin = playerAvatarScript.rightWeblineOriginPoint;
                weblineRendererScript.leftWebGrabHandPositionLower = playerAvatarScript.leftWebGrabHandPositionLower;
                weblineRendererScript.leftWebGrabHandPositionUpper = playerAvatarScript.leftWebGrabHandPositionUpper;
                weblineRendererScript.rightWebGrabHandPositionLower = playerAvatarScript.rightWebGrabHandPositionLower;
                weblineRendererScript.rightWebGrabHandPositionUpper = playerAvatarScript.rightWebGrabHandPositionUpper;
            }
            if (weblineRendererScript.leftLineRenderer) weblineRendererScript.leftLineRenderer.enabled = on;
            if (weblineRendererScript.rightLineRenderer) weblineRendererScript.rightLineRenderer.enabled = on;
            if (on) weblineRendererScript.SetPoints();
        }
        else if (on)
        {
            Debug.LogWarning("[Avatar] No WeblineRenderer in the scene. Open the Avatar Modding scene to preview web lines.");
        }
    }

    /// <summary>
    /// Places each web origin on the palm side of the wrist, aimed past the fingers.
    /// </summary>
    private void RepositionWebOrigins()
    {
        if (playerAvatarScript == null || animator == null) return;
        var skin = DemiMod.Body.DemiModAvatarMarkers.SkinSample.Build(animator.transform);
        PlaceWebOriginOnWrist(true, playerAvatarScript.leftWeblineOriginPoint, skin);
        PlaceWebOriginOnWrist(false, playerAvatarScript.rightWeblineOriginPoint, skin);
        Debug.Log("[DemiMod] Placed web origins on the wrists, aimed past the fingers.");
    }

    /// <summary>Places a web origin on the palm side of the wrist.</summary>
    private void PlaceWebOriginOnWrist(bool left, Transform weblineOrigin, DemiMod.Body.DemiModAvatarMarkers.SkinSample skin)
    {
        if (animator == null || weblineOrigin == null) return;
        DemiMod.Body.DemiModAvatarMarkers.PlaceWebOrigin(weblineOrigin, skin, animator, left,
            DemiMod.Body.DemiModAvatarMarkers.WristFallbackRadius(animator, left));
    }

    private void MirrorHands(bool leftToRight)
    {
        if (playerAvatarScript == null || playerAvatar == null) return;

        Transform root = playerAvatar.transform;
        var pairs = new[]
        {
            (playerAvatarScript.leftPalm, playerAvatarScript.rightPalm),
            (playerAvatarScript.leftHandSpawnPointParent, playerAvatarScript.rightHandSpawnPointParent),
            (playerAvatarScript.leftWeblineOriginPoint, playerAvatarScript.rightWeblineOriginPoint),
            (playerAvatarScript.leftWebGrabHandPositionUpper, playerAvatarScript.rightWebGrabHandPositionUpper),
            (playerAvatarScript.leftWebGrabHandPositionLower, playerAvatarScript.rightWebGrabHandPositionLower),
        };

        foreach ((Transform left, Transform right) in pairs)
        {
            if (leftToRight) DemiMod.Pose.DemiModHandUtility.MirrorTransform(root, left, right);
            else             DemiMod.Pose.DemiModHandUtility.MirrorTransform(root, right, left);
        }

        Debug.Log($"[DemiMod] Mirrored hand setup {(leftToRight ? "Left to Right" : "Right to Left")}.");
    }

    private void SetupPalmsAndSpawnPoints(DemiMod.Body.DemiModAvatarMarkers.SkinSample skin)
    {
        // Palm spawn point prefabs. Keep existing ones as they are, since the game reads their children by index and name.
        playerAvatarScript.leftPalm = FindOrCreatePalm(true, skin);
        playerAvatarScript.leftHandSpawnPointParent = playerAvatarScript.leftPalm;
        playerAvatarScript.rightPalm = FindOrCreatePalm(false, skin);
        playerAvatarScript.rightHandSpawnPointParent = playerAvatarScript.rightPalm;

        // Web grab points where a held web line enters and leaves the fist.
        bool leftNew = false, rightNew = false;
        if (!playerAvatarScript.leftWebGrabHandPositionLower)
        {
            playerAvatarScript.leftWebGrabHandPositionLower = CreateWebGrabMarker("Left Web Position Lower", playerAvatarScript.leftHand);
            leftNew = true;
        }
        if (!playerAvatarScript.leftWebGrabHandPositionUpper)
        {
            playerAvatarScript.leftWebGrabHandPositionUpper = CreateWebGrabMarker("Left Web Position Upper", playerAvatarScript.leftHand);
            leftNew = true;
        }
        if (!playerAvatarScript.rightWebGrabHandPositionLower)
        {
            playerAvatarScript.rightWebGrabHandPositionLower = CreateWebGrabMarker("Right Web Position Lower", playerAvatarScript.rightHand);
            rightNew = true;
        }
        if (!playerAvatarScript.rightWebGrabHandPositionUpper)
        {
            playerAvatarScript.rightWebGrabHandPositionUpper = CreateWebGrabMarker("Right Web Position Upper", playerAvatarScript.rightHand);
            rightNew = true;
        }
        if (leftNew)
        {
            DemiMod.Body.DemiModAvatarMarkers.PlaceWebGrabPoints(playerAvatarScript.leftWebGrabHandPositionUpper,
                playerAvatarScript.leftWebGrabHandPositionLower, animator, true);
        }
        if (rightNew)
        {
            DemiMod.Body.DemiModAvatarMarkers.PlaceWebGrabPoints(playerAvatarScript.rightWebGrabHandPositionUpper,
                playerAvatarScript.rightWebGrabHandPositionLower, animator, false);
        }

        if (playerAvatarScript.leftWeblineOriginPoint == null)
        {
            var weblineOrigin = Instantiate(Resources.Load<GameObject>("Webline Origin Point"));
            weblineOrigin.name = "Webline Origin Point";
            weblineOrigin.transform.SetParent(playerAvatarScript.leftHand);
            playerAvatarScript.leftWeblineOriginPoint = weblineOrigin.transform;

            // Place it on the wrist, aimed past the fingers.
            PlaceWebOriginOnWrist(true, weblineOrigin.transform, skin);
        }

        if (playerAvatarScript.rightWeblineOriginPoint == null)
        {
            var weblineOrigin = Instantiate(Resources.Load<GameObject>("Webline Origin Point"));
            weblineOrigin.name = "Webline Origin Point";
            weblineOrigin.transform.SetParent(playerAvatarScript.rightHand);
            playerAvatarScript.rightWeblineOriginPoint = weblineOrigin.transform;

            PlaceWebOriginOnWrist(false, weblineOrigin.transform, skin);
        }

        if (weblineRendererScript)
        {
            weblineRendererScript.leftWebGrabHandPositionLower = playerAvatarScript.leftWebGrabHandPositionLower;
            weblineRendererScript.leftWebGrabHandPositionUpper = playerAvatarScript.leftWebGrabHandPositionUpper;

            weblineRendererScript.rightWebGrabHandPositionLower = playerAvatarScript.rightWebGrabHandPositionLower;
            weblineRendererScript.rightWebGrabHandPositionUpper = playerAvatarScript.rightWebGrabHandPositionUpper;

            weblineRendererScript.leftLineRenderer.enabled = true;
            weblineRendererScript.rightLineRenderer.enabled = true;

            weblineRendererScript.leftWeblineOrigin = playerAvatarScript.leftWeblineOriginPoint;
            weblineRendererScript.rightWeblineOrigin = playerAvatarScript.rightWeblineOriginPoint;

            weblineRendererScript.SetPoints();
        }
    }

    /// <summary>Finds the hand's palm spawn point object, or creates one on the palm.</summary>
    private Transform FindOrCreatePalm(bool left, DemiMod.Body.DemiModAvatarMarkers.SkinSample skin)
    {
        Transform hand = left ? playerAvatarScript.leftHand : playerAvatarScript.rightHand;
        string prefabName = left ? "Avatar Left Palm Spawnpoints Prefab" : "Avatar Right Palm Spawnpoints Prefab";

        foreach (Transform handChild in hand)
        {
            if (handChild.name.Contains(prefabName)) return handChild;
        }

        GameObject palm = Instantiate(Resources.Load(prefabName, typeof(GameObject))) as GameObject;
        palm.name = prefabName;
        // Keep world scale so the spawn point offsets stay in meters on scaled rigs.
        palm.transform.SetParent(hand, true);
        palm.transform.localPosition = Vector3.zero;
        palm.transform.localRotation = Quaternion.identity;

        DemiMod.Body.DemiModAvatarMarkers.PlacePalm(palm.transform, skin, animator, left);
        return palm.transform;
    }

    /// <summary>Creates a small web grab marker sphere under the hand bone.</summary>
    private static Transform CreateWebGrabMarker(string markerName, Transform hand)
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = markerName;
        DestroyImmediate(marker.GetComponent<SphereCollider>());
        marker.transform.SetParent(hand, false);
        marker.transform.localPosition = Vector3.zero;
        Vector3 s = hand.lossyScale;
        marker.transform.localScale = new Vector3(
            Mathf.Approximately(s.x, 0f) ? 0.02f : 0.02f / s.x,
            Mathf.Approximately(s.y, 0f) ? 0.02f : 0.02f / s.y,
            Mathf.Approximately(s.z, 0f) ? 0.02f : 0.02f / s.z);
        return marker.transform;
    }
    
    
    private void SetFingerReferences(DemiMod.Body.DemiModAvatarMarkers.SkinSample skin)
    {
        // Add fingertip markers that don't exist yet.
        for (int i = 0; i < 10; i++)
        {
            var last = playerAvatarScript.leftIndexEnd;
            
            switch (i)
            {
                case 0:
                    if(!playerAvatarScript.leftIndexEnd)
                        continue;
                    
                    last = playerAvatarScript.leftIndexEnd;
                    break;
                
                case 1:
                    if(!playerAvatarScript.leftMiddleEnd)
                        continue;
                    
                    last = playerAvatarScript.leftMiddleEnd;
                    break;
                
                case 2:
                    if(!playerAvatarScript.leftPinkyEnd)
                        continue;
                    
                    last = playerAvatarScript.leftPinkyEnd;
                    break;
                
                case 3:
                    if(!playerAvatarScript.leftRingEnd)
                        continue;
                    
                    last = playerAvatarScript.leftRingEnd;
                    break;
                
                case 4:
                    if(!playerAvatarScript.leftThumbEnd)
                        continue;
                    
                    last = playerAvatarScript.leftThumbEnd;
                    break;
                
                case 5:
                    if(!playerAvatarScript.rightIndexEnd)
                        continue;
                    
                    last = playerAvatarScript.rightIndexEnd;
                    break;
                
                case 6:
                    if(!playerAvatarScript.rightMiddleEnd)
                        continue;
                    
                    last = playerAvatarScript.rightMiddleEnd;
                    break;
                
                case 7:
                    if(!playerAvatarScript.rightPinkyEnd)
                        continue;
                    
                    last = playerAvatarScript.rightPinkyEnd;
                    break;
                
                case 8:
                    if(!playerAvatarScript.rightRingEnd)
                        continue;
                    
                    last = playerAvatarScript.rightRingEnd;
                    break;
                
                case 9:
                    if(!playerAvatarScript.rightThumbEnd)
                        continue;
                    
                    last = playerAvatarScript.rightThumbEnd;
                    break;
            }
            
            var existing = last.Find("FingerTip");
            Transform tipTransform;
            if (!existing)
            {

                var tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                tip.name = "FingerTip";
                tip.GetComponent<SphereCollider>().enabled = false;
                tipTransform = tip.transform;
                
                tipTransform.localScale = Vector3.one * 0.02f;

                // Place it on the skin at the end of the finger.
                DemiMod.Body.DemiModAvatarMarkers.PlaceFingerTip(tipTransform, skin, last);

                tipTransform.SetParent(last);
            }
            else
            {
                tipTransform = existing;
            }


            if (playerAvatarScript.fingerTips == null)
                playerAvatarScript.fingerTips = new List<Transform>();
            
            if(playerAvatarScript.fingerTips.Contains(tipTransform) == false)
                playerAvatarScript.fingerTips.Add(tipTransform);

            switch (i)
            {
                case 0:
                    playerAvatarScript.leftIndexTip = tipTransform;
                    break;
                
                case 1:
                    playerAvatarScript.leftMiddleTip = tipTransform;
                    break;
                
                case 2:
                    playerAvatarScript.leftPinkyTip = tipTransform;
                    break;
                
                case 3:
                    playerAvatarScript.leftRingTip = tipTransform;
                    break;
                
                case 4:
                    playerAvatarScript.leftThumbTip = tipTransform;
                    break;
                
                case 5:
                    playerAvatarScript.rightIndexTip = tipTransform;
                    break;
                
                case 6:
                    playerAvatarScript.rightMiddleTip = tipTransform;
                    break;
                
                case 7:
                    playerAvatarScript.rightPinkyTip = tipTransform;
                    break;
                
                case 8:
                    playerAvatarScript.rightRingTip = tipTransform;
                    break;
                
                case 9:
                    playerAvatarScript.rightThumbTip = tipTransform;
                    break;
            }
        }


        if(playerAvatarScript.fingerBoneTransforms != null)
            playerAvatarScript.fingerBoneTransforms.Clear();
        else
        {
            playerAvatarScript.fingerBoneTransforms = new List<Transform>();
        }

        if(playerAvatarScript.leftIndexRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftIndexRoot);
        
        if(playerAvatarScript.leftIndexIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftIndexIntermediate);
        
        if(playerAvatarScript.leftIndexEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftIndexEnd);
        
        if(playerAvatarScript.leftMiddleRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftMiddleRoot);
        
        if(playerAvatarScript.leftMiddleIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftMiddleIntermediate);
        
        if(playerAvatarScript.leftMiddleEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftMiddleEnd);
        
        if(playerAvatarScript.leftPinkyRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftPinkyRoot);
        
        if(playerAvatarScript.leftPinkyIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftPinkyIntermediate);
        
        if(playerAvatarScript.leftPinkyEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftPinkyEnd);

        if(playerAvatarScript.leftRingRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftRingRoot);
        
        if(playerAvatarScript.leftRingIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftRingIntermediate);
        
        if(playerAvatarScript.leftRingEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftRingEnd);
        
        if(playerAvatarScript.leftThumbRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftThumbRoot);
        
        if(playerAvatarScript.leftThumbIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftThumbIntermediate);
        
        if(playerAvatarScript.leftThumbEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.leftThumbEnd);


        if(playerAvatarScript.rightIndexRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightIndexRoot);
        
        if(playerAvatarScript.rightIndexIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightIndexIntermediate);
        
        if(playerAvatarScript.rightIndexEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightIndexEnd);

        if(playerAvatarScript.rightMiddleRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightMiddleRoot);
        
        if(playerAvatarScript.rightMiddleIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightMiddleIntermediate);
        
        if(playerAvatarScript.rightMiddleEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightMiddleEnd);
        
        if(playerAvatarScript.rightPinkyRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightPinkyRoot);
        
        if(playerAvatarScript.rightPinkyIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightPinkyIntermediate);
        
        if(playerAvatarScript.rightPinkyEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightPinkyEnd);
        
        if(playerAvatarScript.rightRingRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightRingRoot);
        
        if(playerAvatarScript.rightRingIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightRingIntermediate);
        
        if(playerAvatarScript.rightRingEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightRingEnd);
        
        if(playerAvatarScript.rightThumbRoot)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightThumbRoot);
        
        if(playerAvatarScript.rightThumbIntermediate)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightThumbIntermediate);
        
        if(playerAvatarScript.rightThumbEnd)
            playerAvatarScript.fingerBoneTransforms.Add(playerAvatarScript.rightThumbEnd);

    }
    #endregion

    
    #region Custom Material Settings
    
    private void CheckIfCustomMaterialSettingsExist()
    {
        if (playerAvatarScript && playerAvatarScript.customMaterialSettings.Count == 0)
        {
            GenerateCustomMaterialSettings();
        }
    }
    
    /// <summary>
    /// Groups material settings that share a groupName into variant groups players can switch between in game.
    /// </summary>
    private void GenerateVariantGroups()
    {
        if (playerAvatarScript == null || playerAvatarScript.customMaterialSettings == null)
        {
            Debug.LogWarning("[Avatar] Create Custom Material Settings first, then generate variant groups.");
            return;
        }

        var groups = new System.Collections.Generic.List<CustomVariantGroup>();
        foreach (var setting in playerAvatarScript.customMaterialSettings)
        {
            if (setting == null || setting.renderer == null) continue;

            CustomVariantGroup group = null;
            if (!string.IsNullOrWhiteSpace(setting.groupName))
                group = groups.Find(g => g.groupName == setting.groupName);

            if (group == null)
            {
                group = new CustomVariantGroup
                {
                    groupName = string.IsNullOrWhiteSpace(setting.groupName) ? setting.renderer.name : setting.groupName,
                };
                setting.groupName = group.groupName;
                groups.Add(group);
            }
            group.customSettingsForThisGroup.Add(setting);
        }

        playerAvatarScript.customVariantGroups = groups;
        EditorUtility.SetDirty(playerAvatarScript);
        Debug.Log($"[Avatar] Built {groups.Count} variant group(s) from {playerAvatarScript.customMaterialSettings.Count} material settings. " +
                  "Give renderers a matching groupName to group them, then run this again.");
    }

    private void GenerateCustomMaterialSettings()
    {
        if(!playerAvatar || !playerAvatarScript)
            return;
                
        List<Renderer> avatarRenderers = playerAvatar.GetComponentsInChildren<Renderer>().ToList();

        for (int i = 0; i < avatarRenderers.Count; i++)
        {
            if(avatarRenderers[i].name.Contains("FingerTip") 
               || avatarRenderers[i].name.Contains("Palm") 
               || avatarRenderers[i].name.Contains("Don't move this")
               || avatarRenderers[i].name.Contains("Capsule")
               || avatarRenderers[i].transform.parent.name.Contains("Palm Shape") 
               || avatarRenderers[i].name.Contains("Don't Move") 
               || avatarRenderers[i].name.Contains("Eyes Debug Capsule") 
               || avatarRenderers[i].name.Contains("Webline Origin Point") 
               || avatarRenderers[i].name.Contains("Webline Origin") 
               || avatarRenderers[i].name.Contains("WeblineOrigin") 
               || avatarRenderers[i].name.Contains("Web Position"))
            {
                avatarRenderers.RemoveAt(i);
                i--;
            }
        }
        
        CustomMaterialSetting[] customSettingsArray = new CustomMaterialSetting[avatarRenderers.Count];
                
        for (int i = 0; i < avatarRenderers.Count; i++)
        {
            if (avatarRenderers[i])
            {
                CustomMaterialSetting newSetting = new CustomMaterialSetting();
                
                newSetting.renderer = avatarRenderers[i];
                
                if(newSetting.renderer.enabled)
                {
                    newSetting.rendererIsEnabled = true;
                }
                else
                {
                    newSetting.rendererIsEnabled = false;
                }

                newSetting.rendererNameForUserInterface = newSetting.renderer.name;
                        
                if(newSetting.renderer && newSetting.renderer.sharedMaterial)
                {
                    newSetting.originalMaterial = newSetting.renderer.sharedMaterial;
                
                    newSetting.originalMaterialMainTexture = newSetting.originalMaterial.mainTexture;
                    
                    newSetting.color = newSetting.originalMaterial.color;
                    
                    newSetting.originalShader = newSetting.originalMaterial.shader;
                    newSetting.originalShaderName = newSetting.originalMaterial.shader.name;
                }
                
                
                newSetting.originalMaterialUsingTexture = true;

                newSetting.activeMaterial = newSetting.originalMaterial;
                newSetting.activeMaterialMainTexture = newSetting.originalMaterialMainTexture;
                newSetting.activeMaterialUsingTexture = newSetting.originalMaterialUsingTexture;
                        
                
                customSettingsArray[i] = newSetting;
            }
        }


        
        for (int i = 0; i < customSettingsArray.Length; i++)
        {
            bool alreadyExists = false;
            
            for (int j = 0; j < playerAvatarScript.customMaterialSettings.Count; j++)
            {
                if (customSettingsArray[i].renderer == playerAvatarScript.customMaterialSettings[j].renderer)
                {
                    alreadyExists = true;
                }
            }
            
            if(alreadyExists == false)
                playerAvatarScript.customMaterialSettings.Add(customSettingsArray[i]);
        }
        
        CustomMaterialSettingsComplete = true;
    }


    private void ClearCustomMaterialSettings()
    {
        if(playerAvatarScript)
            playerAvatarScript.customMaterialSettings.Clear();
        
        CustomMaterialSettingsComplete = false;
    }
    
    #endregion

    
    #region Debug Shapes and Renderers
    
    private void EnableDebugRenderers()
    {
        
        if (playerAvatar)
            playerAvatarScript = playerAvatar.GetComponent<PlayerAvatar>();
        
        EnableHandShapes();

        EnableEyeShape();
        
        EnableWebShapes();
    }

    private void DisableDebugRenderers()
    {
        
        if (playerAvatar)
            playerAvatarScript = playerAvatar.GetComponent<PlayerAvatar>();
        
        DisableEyeShape();
        
        DisableHandShapes();

        DisableWebShapes();
    }

    private void EnableEyeShape()
    {
        if (playerAvatarScript.avatarEyes)
        {
            playerAvatarScript.avatarEyes.gameObject.SetActive(true);
            
            foreach (Transform childTransform in playerAvatarScript.avatarEyes)
            {
                childTransform.gameObject.SetActive(true);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = true;
                }
            }
        }
    }
    
    private void DisableEyeShape()
    {
        if (playerAvatarScript.avatarEyes)
        {
            playerAvatarScript.avatarEyes.gameObject.SetActive(true);
            
            foreach (Transform childTransform in playerAvatarScript.avatarEyes)
            {
                childTransform.gameObject.SetActive(false);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = false;
                }
            }
        }
    }
    

    private void EnableHandShapes()
    {
        if (playerAvatar)
            playerAvatarScript = playerAvatar.GetComponent<PlayerAvatar>();
        
        if(playerAvatarScript.fingerTips != null)
        {
            foreach (var tip in playerAvatarScript.fingerTips)
            {
                tip.gameObject.SetActive(true);
                if (tip.GetComponent<MeshRenderer>())
                {
                    tip.GetComponent<MeshRenderer>().enabled = true;
                }
            }
        }

        if (playerAvatarScript.leftPalm)
        {
            foreach (Transform childTransform in playerAvatarScript.leftPalm)
            {
                childTransform.gameObject.SetActive(true);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = true;
                }
            }

        }
        
        if (playerAvatarScript.rightPalm)
        {
            foreach (Transform childTransform in playerAvatarScript.rightPalm)
            {
                childTransform.gameObject.SetActive(true);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = true;
                }
            }
        }
    }

    private void DisableHandShapes()
    {
        if(playerAvatarScript.fingerTips != null)
        {
            foreach (var tip in playerAvatarScript.fingerTips)
            {
                tip.gameObject.SetActive(false);
                
                if (tip.GetComponent<MeshRenderer>())
                {
                    tip.GetComponent<MeshRenderer>().enabled = false;
                }
            }
        }

        if (playerAvatarScript.leftPalm)
        {
            foreach (Transform childTransform in playerAvatarScript.leftPalm)
            {
                childTransform.gameObject.SetActive(false);

                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = false;
                }
            }

        }
        
        if (playerAvatarScript.rightPalm)
        {
            foreach (Transform childTransform in playerAvatarScript.rightPalm)
            {
                childTransform.gameObject.SetActive(false);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = false;
                }
            }
        }
        
        if (playerAvatarScript.avatarEyes)
        {
            playerAvatarScript.avatarEyes.gameObject.SetActive(true);
            
            foreach (Transform childTransform in playerAvatarScript.avatarEyes)
            {
                childTransform.gameObject.SetActive(false);
                
                if (childTransform.GetComponent<MeshRenderer>())
                {
                    childTransform.GetComponent<MeshRenderer>().enabled = false;
                }
            }
        }

    }
    
    private void EnableWebShapes()
    {
        if (weblineRendererScript)
        {
            weblineRendererScript.leftLineRenderer.enabled = true;
            weblineRendererScript.rightLineRenderer.enabled = true;

            if (weblineRendererScript.leftWebGrabHandPositionLower)
            {
                weblineRendererScript.leftWebGrabHandPositionLower.GetComponent<MeshRenderer>().enabled = true;
            }
            
            if (weblineRendererScript.leftWebGrabHandPositionUpper)
            {
                weblineRendererScript.leftWebGrabHandPositionUpper.GetComponent<MeshRenderer>().enabled = true;
            }
            
            if (weblineRendererScript.rightWebGrabHandPositionLower)
            {
                weblineRendererScript.rightWebGrabHandPositionLower.GetComponent<MeshRenderer>().enabled = true;
            }
            
            if (weblineRendererScript.rightWebGrabHandPositionUpper)
            {
                weblineRendererScript.rightWebGrabHandPositionUpper.GetComponent<MeshRenderer>().enabled = true;
            }
            
            if (playerAvatarScript.leftWeblineOriginPoint)
            {
                foreach (var renderer in playerAvatarScript.leftWeblineOriginPoint.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.enabled = true;
                }
            }
            
            if (playerAvatarScript.rightWeblineOriginPoint)
            {
                foreach (var renderer in playerAvatarScript.rightWeblineOriginPoint.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.enabled = true;
                }
            }
            
            
            if (weblineRendererScript.leftLineRenderer)
            {
                weblineRendererScript.leftLineRenderer.enabled = true;
            }
            
            if (weblineRendererScript.rightLineRenderer)
            {
                weblineRendererScript.rightLineRenderer.enabled = true;
            }
            
            if (weblineRendererScript.leftWeblineOriginLineRenderer)
            {
                weblineRendererScript.leftWeblineOriginLineRenderer.enabled = true;
            }
            
            if (weblineRendererScript.rightWeblineOriginLineRenderer)
            {
                weblineRendererScript.rightWeblineOriginLineRenderer.enabled = true;
            }
            
            
            weblineRendererScript.SetPoints();
        }
    }

    private void DisableWebShapes()
    {
        if (weblineRendererScript)
        {
            weblineRendererScript.leftLineRenderer.enabled = false;
            weblineRendererScript.rightLineRenderer.enabled = false;

            if (weblineRendererScript.leftWebGrabHandPositionLower)
            {
                weblineRendererScript.leftWebGrabHandPositionLower.GetComponent<MeshRenderer>().enabled = false;
            }
            
            if (weblineRendererScript.leftWebGrabHandPositionUpper)
            {
                weblineRendererScript.leftWebGrabHandPositionUpper.GetComponent<MeshRenderer>().enabled = false;
            }
            
            if (weblineRendererScript.rightWebGrabHandPositionLower)
            {
                weblineRendererScript.rightWebGrabHandPositionLower.GetComponent<MeshRenderer>().enabled = false;
            }
            
            if (weblineRendererScript.rightWebGrabHandPositionUpper)
            {
                weblineRendererScript.rightWebGrabHandPositionUpper.GetComponent<MeshRenderer>().enabled = false;
            }
            
            if (playerAvatarScript.leftWeblineOriginPoint)
            {
                foreach (var renderer in playerAvatarScript.leftWeblineOriginPoint.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.enabled = false;
                }
            }
            
            if (playerAvatarScript.rightWeblineOriginPoint)
            {
                foreach (var renderer in playerAvatarScript.rightWeblineOriginPoint.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.enabled = false;
                }
            }

            if (weblineRendererScript.leftLineRenderer)
            {
                weblineRendererScript.leftLineRenderer.enabled = false;
            }
            
            if (weblineRendererScript.rightLineRenderer)
            {
                weblineRendererScript.rightLineRenderer.enabled = false;
            }
            
            if (weblineRendererScript.leftWeblineOriginLineRenderer)
            {
                weblineRendererScript.leftWeblineOriginLineRenderer.enabled = false;
            }
            
            if (weblineRendererScript.rightWeblineOriginLineRenderer)
            {
                weblineRendererScript.rightWeblineOriginLineRenderer.enabled = false;
            }
        }
    }
    
    public void EnableDebugShapes()
    {
        if(!playerAvatar)
            return;
        
        DebugShape[] debugShapes = playerAvatar.GetComponentsInChildren<DebugShape>();
        
        foreach (var shape in debugShapes)
        {
            if(shape)
                shape.EnableShapes();
        }
    }

    public void DisableDebugShapes()
    {
        if(!playerAvatar)
            return;
        
        DebugShape[] debugShapes = playerAvatar.GetComponentsInChildren<DebugShape>();
        
        foreach (var shape in debugShapes)
        {
            if(shape)
                shape.DisableShapes();
        }
    }
    
    #endregion
    
    
    // Saves the avatar to its prefab, creating the prefab if needed.
    public void SaveEnemyAvatarPrefab()
    {
        if (!playerAvatar)
            return;

        // Only apply when it is a connected prefab instance. Applying a plain scene object throws.
        if (PrefabUtility.IsPartOfPrefabInstance(playerAvatar))
        {
            Debug.Log("Saving Avatar Prefab: " + playerAvatar.name);
            PrefabUtility.ApplyPrefabInstance(playerAvatar, InteractionMode.UserAction);

            if (!finalPrefab)
                finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(playerAvatar) as GameObject;
        }
        else
        {
            // Save a plain scene object as a new prefab and connect it.
            if (playerAvatarName.Contains("(Clone)"))
                playerAvatarName = playerAvatarName.Replace("(Clone)", "");

            if (playerAvatarName.Contains("Player Avatar - ") == false)
                playerAvatarName = "Player Avatar - " + playerAvatarName;

            Debug.Log("Saving Avatar Prefab as an Asset and Connecting to instance.");
            finalPrefab = PrefabUtility.SaveAsPrefabAssetAndConnect(playerAvatar,
                DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Avatar, playerAvatarName) + ".prefab", InteractionMode.UserAction);
        }
        
        if (finalPrefab && dataHolder)
        {
            dataHolder.lastPlayerAvatarPrefab = finalPrefab;
        }
        
        DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Avatar, playerAvatarName);
    }
    
    
    private void ResetAllData()
    {
        AvatarSetupComplete = false;
        CustomMaterialSettingsComplete = false;
        FolderSetupComplete = false;
        CustomHandPoseSettingsComplete = false;
        
        originalAvatarModel = null;
        playerAvatar = null;
        animator = null;
        playerAvatarScript = null;
        avatarNameString = "";
        playerAvatarName = "";
        
        if(!dataHolder)
            GetDataHolder();
        
        dataHolder.lastPlayerAvatarPrefab = null;
        dataHolder.lastPlayerAvatarName = "";
        
        finalPrefab = null;
    }
    
    public void PostBuildCleanup()
    {
        GetDataHolder();
        
        if(!finalPrefab && dataHolder.lastPlayerAvatarPrefab)
        {
            finalPrefab = dataHolder.lastPlayerAvatarPrefab;
        }
        

        if (!playerAvatar && dataHolder)
        {
            playerAvatar = GameObject.Find(dataHolder.lastPlayerAvatarName);
        }

        if (!finalPrefab)
        {
            if (playerAvatar)
            {
                finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(playerAvatar);
            }
        }
        
        if (originalAvatarModel)
        {
            Debug.Log("Avatar Model Found: " + originalAvatarModel.name);
        }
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
    
}
#endif