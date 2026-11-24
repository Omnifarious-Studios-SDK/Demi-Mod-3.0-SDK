#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using BzKovSoft.RagdollHelper.Editor;
using RootMotion.Dynamics;

public class ProjectDemiModCustomEnemyExporter : EditorWindow
{
    public DataHolder dataHolder;

    // The original avatar model that will be used to create the enemy mod.
    private GameObject originalAvatarModel;
    private GameObject lastEnemyModelField;   // last value of the model field, to spot changes
    
    private EnemyComponentReference enemyComponentReference;
    private GameObject characterRoot;
    private GameObject enemyModRoot;
    private Animator characterAnimator;
    private CapsuleCollider characterCapsuleCollider;
    private GameObject ragdoll;

    private List<Transform> aimIKBones;

    // The final prefab asset that will be exported.
    private GameObject finalPrefab;

    // Wizard
    public int enemyStep;
    static readonly string[] EnemySteps = { "Source", "Ragdoll & Setup", "Build & Publish" };
    public void SetWizardStep(int step) => enemyStep = Mathf.Clamp(step, 0, EnemySteps.Length - 1);

    float vSbarValue;
    public Vector2 scrollPosition = Vector2.zero;

    private string enemyModName;

    [MenuItem("Project Demigod/Enemy Mod Exporter")]
    public static void ShowEnemyModWindow()
    {
        GetWindow<ProjectDemiModCustomEnemyExporter>("Enemy Mod Exporter");
    }

    private void Awake()
    {
        if (DemiModBase.buildTarget == BuildTarget.NoTarget)
            DemiModBase.buildTarget = BuildTarget.StandaloneWindows64;
        
        GetDataHolder();
    }
    
    
    private void OnGUI()
    {
        #region Opening GUI
        
        EditorGUIUtility.labelWidth = 160;
        DemiMod.EditorUI.DemiModEditorUI.Header("Enemy Mod Exporter", "Build & publish an enemy avatar to mod.io", DemiMod.EditorUI.DemiModEditorUI.Icon("icon_otheruser_64.png"));

        GUILayoutOption[] options = { GUILayout.MaxWidth(1000), GUILayout.MinWidth(250) };
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, options);

        #endregion
        
        #region Mod Storage Locations
        
        if(!dataHolder)
            GetDataHolder();
        
        DemiMod.EditorUI.DemiModExporterShared.DrawModLocationSection();
        
        DemiModBase.AddLineAndSpace();
        
        if (originalAvatarModel == null) 
        {
            EditorGUILayout.HelpBox("Drag the avatar model here to continue.", MessageType.Info);
        } 
        else if (originalAvatarModel) 
        {
            EditorGUILayout.HelpBox(originalAvatarModel + " will be tested for correct settings.", MessageType.Info);
        } 
        else 
        {
            EditorGUILayout.HelpBox(originalAvatarModel + " is empty.", MessageType.Info);
        }
        
        #endregion

        enemyStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardToolbar(enemyStep, EnemySteps);

        // Step 0: Source
        if (enemyStep == 0)
        {
        originalAvatarModel = EditorGUILayout.ObjectField("Avatar Model", originalAvatarModel, typeof(GameObject), true) as GameObject;

        // If an enemy that is already set up is dropped here, load it instead of setting it up again.
        if (originalAvatarModel != null && originalAvatarModel != lastEnemyModelField
            && originalAvatarModel.GetComponentInChildren<EnemyComponentReference>() != null)
        {
            GameObject existing = originalAvatarModel;
            originalAvatarModel = null;
            lastEnemyModelField = null;
            Debug.LogWarning($"[Enemy] '{existing.name}' is already set up (it has an EnemyComponentReference), " +
                "so the exporter loaded it instead of setting it up again.");
            LoadExistingEnemy(existing);
        }
        lastEnemyModelField = originalAvatarModel;
        
        if(originalAvatarModel || enemyModRoot)
        {
            enemyModRoot = EditorGUILayout.ObjectField("Enemy Mod Root", enemyModRoot, typeof(GameObject), true) as GameObject;
            characterRoot = EditorGUILayout.ObjectField("Character Root", characterRoot, typeof(GameObject), true) as GameObject;
            ragdoll = EditorGUILayout.ObjectField("Ragdoll", ragdoll, typeof(GameObject), true) as GameObject;
        }
        
        
        DemiModBase.AddLineAndSpace();
        
        #region SwitchPlatforms

        DemiMod.EditorUI.DemiModExporterShared.DrawPlatformSwitchButtons();

        #endregion

        DemiModBase.AddLineAndSpace();

        
        #region Starting Mod Process

        using (new EditorGUI.DisabledScope(originalAvatarModel == null))
        {
            if (GUILayout.Button("Start Mod Process", GUILayout.Height(20)))
            {
                CreateCharacterRootFromModel();
            }
        }
        } // end step 0

        // Step 1: Ragdoll and setup
        if (enemyStep == 1)
        {
        using (new EditorGUI.DisabledScope(characterRoot == null))
        {
            if(GUILayout.Button("Start Ragdoll Creation", GUILayout.Height(20)))
            {
                StartRagdoll();
            }

            // Runs the two steps below in one click.
            if (DemiMod.EditorUI.DemiModEditorUI.AccentButton("Finish Ragdoll & Set Up Enemy", DemiMod.EditorUI.DemiModEditorUI.CogIcon, 26))
            {
                RagdollFinished();
                EnemyModSetup();
            }

            if(GUILayout.Button("Finish Ragdoll Creation", GUILayout.Height(20)))
            {
                RagdollFinished();
            }

            if (GUILayout.Button("Enemy Mod Setup", GUILayout.Height(20)))
            {
                EnemyModSetup();
            }

            if (characterRoot && !characterAnimator)
                characterAnimator = characterRoot.GetComponent<Animator>();

            using (new EditorGUI.DisabledScope(characterAnimator == null || characterAnimator.avatar == null || !characterAnimator.avatar.isHuman))
            {
                if (GUILayout.Button("Auto-Find Finger Tips", GUILayout.Height(20)))
                {
                    int n = DemiMod.Pose.DemiModHandUtility.CreateFingerTips(characterAnimator).Count;
                    Debug.Log($"[DemiMod] Created/updated {n} fingertip markers on the enemy's hands.");
                }

                if (GUILayout.Button("Auto-Detect Belt Area", GUILayout.Height(20)))
                {
                    DemiMod.Body.DemiModBeltDetector.DetectBelt(characterAnimator);
                }
                EditorGUILayout.HelpBox("Finds the waist line and hip width and records holster slots. Select the enemy to see the belt gizmo.", MessageType.None);

                if (GUILayout.Button("Auto-Detect Wrist/Forearm Size", GUILayout.Height(20)))
                {
                    DemiMod.Body.DemiModWristDetector.DetectWrists(characterAnimator);
                }
                EditorGUILayout.HelpBox("Finds forearm and wrist thickness on both arms so the DemiGauntlet and other wrist items don't clip the arm.", MessageType.None);
            }
        }

        #endregion
        } // end step 1

        // Step 2: Build and publish
        if (enemyStep == 2)
        {
        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(finalPrefab == null))
        {
            finalPrefab = EditorGUILayout.ObjectField("Final Prefab", finalPrefab, typeof(GameObject), true) as GameObject;
        }
        
        

        #region Build Addressables

        bool canBuild = characterRoot != null;

        using (new EditorGUI.DisabledScope(!canBuild))
        {
            GUILayout.BeginHorizontal("Build the Mods", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            
            if (GUILayout.Button("Build for Windows (PCVR)", GUILayout.Height(20)))
            {
                DisableDebugRenderers();
                
                SaveEnemyAvatarPrefab();
                
                GetDataHolder();
                
                if(originalAvatarModel)
                {
                    dataHolder.lastEnemyModel = originalAvatarModel;
                    dataHolder.lastEnemyModelName = originalAvatarModel.name;
                }
                
                dataHolder.lastRagdollRoot = ragdoll;
                dataHolder.lastRagdollRootName = ragdoll.name;
                
                dataHolder.lastEnemyAvatarFinalPrefab = finalPrefab;
                dataHolder.lastEnemyAvatarRootName = enemyModRoot.name;
                
                AssetDatabase.Refresh();
                EditorUtility.SetDirty(dataHolder);
                AssetDatabase.SaveAssets();
                
                DemiModBase.ExportWindows(DemiModBase.ModType.Enemy, enemyModRoot);

                PostBuildCleanup();
                
                EditorApplication.delayCall += () =>
                {
                    OpenFolderAfterModsBuild();
                };
            }

            if (GUILayout.Button("Build for Android (Quest)", GUILayout.Height(20)))
            {
                DisableDebugRenderers();
                
                SaveEnemyAvatarPrefab();
                
                GetDataHolder();
                if(originalAvatarModel)
                {
                    dataHolder.lastEnemyModel = originalAvatarModel;
                    dataHolder.lastEnemyModelName = originalAvatarModel.name;
                }
                
                dataHolder.lastRagdollRoot = ragdoll;
                dataHolder.lastRagdollRootName = ragdoll.name;
                
                dataHolder.lastEnemyAvatarFinalPrefab = finalPrefab;
                dataHolder.lastEnemyAvatarRootName = enemyModRoot.name;
                
                AssetDatabase.Refresh();
                EditorUtility.SetDirty(dataHolder);
                AssetDatabase.SaveAssets();
                
                DemiModBase.ExportAndroid(DemiModBase.ModType.Enemy, enemyModRoot);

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
        
        
        DemiModBase.AddLineAndSpace();
        
        
        DemiMod.EditorUI.DemiModExporterShared.DrawPublishButton("Enemy Avatar");

        DemiModBase.AddLineAndSpace();

        using (new EditorGUI.DisabledScope(enemyModRoot == null))
        {
            if (GUILayout.Button("Save Enemy Prefab", GUILayout.Height(20)))
            {
                SaveEnemyAvatarPrefab();
            }
        }

        
        } // end step 2

        bool eOk = CanAdvanceEnemy(out string eHint);
        enemyStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardNav(enemyStep, EnemySteps.Length, SaveEnemyAvatarPrefab, characterRoot != null, eOk, eHint);

        #region Clear Data

        EditorGUILayout.HelpBox("Reset all data for this Mod Exporter Tab.", MessageType.Info);
        GUI.color = Color.red;
        if (GUILayout.Button("Clear Mod Exporter", GUILayout.Height(20)))
        {
            ResetButtonCompletionStatus();
        }
        
        GUI.color = Color.white;
        
        #endregion
        
        DemiModBase.AddLineAndSpace();
        
        EditorGUILayout.EndScrollView();
        
    }

    
    /// <summary>True when the current step is complete, so Next can be enabled.</summary>
    private bool CanAdvanceEnemy(out string hint)
    {
        hint = null;
        if (enemyStep == 0 && characterRoot == null && enemyModRoot == null)
        { hint = "Run \"Start Mod Process\" (or drop an already-set-up enemy) before continuing."; return false; }
        if (enemyStep == 1 && enemyModRoot == null)
        { hint = "Complete \"Enemy Mod Setup\" before building."; return false; }
        return true;
    }

    /// <summary>Fills the exporter from an enemy that is already set up, so it can be edited and exported again.</summary>
    private void LoadExistingEnemy(GameObject enemy)
    {
        if (enemy == null) return;
        var ecr = enemy.GetComponentInChildren<EnemyComponentReference>();
        if (ecr == null)
        {
            Debug.LogWarning($"[Enemy] '{enemy.name}' has no EnemyComponentReference. Use 'Avatar Model' and Start Mod Process for a new model.");
            return;
        }

        enemyComponentReference = ecr;
        enemyModRoot = ecr.gameObject;
        characterAnimator = ecr.anim != null ? ecr.anim : enemy.GetComponentInChildren<Animator>();
        characterRoot = characterAnimator != null ? characterAnimator.gameObject : enemy;

        // The ragdoll is the "Ragdoll" child created during setup.
        Transform rag = enemyModRoot.transform.Find("Ragdoll");
        if (rag == null)
            foreach (Transform t in enemyModRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == "Ragdoll") { rag = t; break; }
        if (rag != null) ragdoll = rag.gameObject;

        if (!finalPrefab)
            finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(enemy) as GameObject ?? enemy;

        Debug.Log($"[Enemy] Loaded existing enemy '{enemy.name}': root, character, animator" +
                  $"{(ragdoll != null ? ", ragdoll" : " (no ragdoll found)")}. No setup needed, edit and export.");
    }

    /// <summary>Creates the character root from the avatar model. Called by Start Mod Process.</summary>
    void CreateCharacterRootFromModel()
    {
        if(!characterRoot)
        {
            Debug.Log("Creating Character Root");
            
            characterRoot = Instantiate(originalAvatarModel);
            
            if(characterRoot.name.Contains("(Clone)"))
            {
                characterRoot.name = characterRoot.name.Replace("(Clone)", "");
            }
            
            // Hide the original model so only the copy is used.
            if(originalAvatarModel)
                originalAvatarModel.SetActive(false);
        }

        enemyModName = originalAvatarModel.name;
        
        
        
        characterRoot.name = enemyModName + " Character Root";
        
        if(characterRoot && !characterAnimator)
            characterAnimator = characterRoot.GetComponent<Animator>();
    }
    
    
    /// <summary>Sets up the enemy mod root, ragdoll and references.</summary>
    void EnemyModSetup()
    {
        if (!enemyModRoot)
        {
            Debug.Log("Creating Enemy Mod Root");
            
            enemyModRoot = new GameObject();
        }
        
        
        
        enemyModRoot.name = enemyModName;
        
        if(enemyModRoot.name.Contains("(Clone)"))
        {
            enemyModRoot.name = enemyModRoot.name.Replace("(Clone)", "");
        }
        
        if(enemyModRoot.name.Contains("Enemy Avatar") == false)
        {
            enemyModRoot.name = "Enemy Avatar - " + enemyModRoot.name;
        }
        
        enemyComponentReference = enemyModRoot.GetComponent<EnemyComponentReference>();
         
        if (!enemyComponentReference)
            enemyComponentReference = enemyModRoot.AddComponent<EnemyComponentReference>();
        
        
        // The ragdoll starts as a copy of the character root.
        if(!ragdoll)
        {
            Debug.Log("Creating Ragdoll");
            
            ragdoll = Instantiate(characterRoot, characterRoot.transform.position, characterRoot.transform.rotation);
            ragdoll.name = "Ragdoll";
        }
        
        
        if(characterRoot.transform.parent != enemyModRoot.transform)
            characterRoot.transform.SetParent(enemyModRoot.transform);
        
        if(ragdoll.transform.parent != enemyModRoot.transform)
            ragdoll.transform.SetParent(enemyModRoot.transform);
        
        
        if (characterRoot.TryGetComponent(out characterCapsuleCollider) == false)
        {
            characterCapsuleCollider = characterRoot.AddComponent<CapsuleCollider>();
            
            if(characterRoot && !characterAnimator)
                characterAnimator = characterRoot.GetComponent<Animator>();
            
            // Size the collider to the character.

            Transform lowestPoint;
            if (characterAnimator.GetBoneTransform(HumanBodyBones.LeftToes))
            {
                lowestPoint = characterAnimator.GetBoneTransform(HumanBodyBones.LeftToes);
            }
            else if (characterAnimator.GetBoneTransform(HumanBodyBones.RightToes))
            {
                lowestPoint = characterAnimator.GetBoneTransform(HumanBodyBones.RightToes);
            }
            else if(characterAnimator.GetBoneTransform(HumanBodyBones.LeftFoot))
            {
                lowestPoint = characterAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
            }
            else
            {
                lowestPoint = characterRoot.transform;
            }
            
            
            float characterHeight = characterAnimator.GetBoneTransform(HumanBodyBones.Head).position.y - lowestPoint.position.y;
            characterCapsuleCollider.center = new Vector3(0, characterHeight / 2, 0);
            characterCapsuleCollider.height = characterHeight;
        }
        
        
        RemoveRagdollComponentsFromCharacterRoot();


        RemoveAvatarComponentsFromRagdoll();

        
        AddAllRagdollComponents();
        
        
        SetEnemyReferences();


        SaveEnemyAvatarPrefab();
    }
    

#region Ragdoll Functions

    private void AddAllRagdollComponents()
    {
        Debug.Log("Adding Ragdoll Components");
        
        Rigidbody[] rigidbodies = ragdoll.GetComponentsInChildren<Rigidbody>();
        
        foreach (Rigidbody rigidbody in rigidbodies)
        {
            GrabbableMod grabbable = rigidbody.GetComponent<GrabbableMod>();
            
            if (grabbable == null)
                grabbable = rigidbody.gameObject.AddComponent<GrabbableMod>();
            
            GrabberHelper grabberHelper = rigidbody.GetComponent<GrabberHelper>();
            
            if (grabberHelper == null)
                grabberHelper = rigidbody.gameObject.AddComponent<GrabberHelper>();
            
            Collider collider = rigidbody.GetComponent<Collider>();

            
            grabberHelper.thisCollider = collider;
            grabberHelper.rb = rigidbody;
            
            grabberHelper.enemyComponentReference = enemyComponentReference;
            
            if(enemyComponentReference.enemyRigidbodies == null)
                enemyComponentReference.enemyRigidbodies = new System.Collections.Generic.List<Rigidbody>();
            
            if(enemyComponentReference.enemyRigidbodies.Contains(rigidbody) == false)
                enemyComponentReference.enemyRigidbodies.Add(rigidbody);
            
            if(enemyComponentReference.puppetGrabbables == null)
                enemyComponentReference.puppetGrabbables = new System.Collections.Generic.List<HVRGrabbable>();
            
            if(enemyComponentReference.puppetStabbables == null)
                enemyComponentReference.puppetStabbables = new System.Collections.Generic.List<HVRStabbable>();
            
            if(enemyComponentReference.puppetGrabberHelpers == null)
                enemyComponentReference.puppetGrabberHelpers = new System.Collections.Generic.List<GrabberHelper>();
            
            if(enemyComponentReference.puppetGrabberHelpers.Contains(grabberHelper) == false)
                enemyComponentReference.puppetGrabberHelpers.Add(grabberHelper);
        }
    }
    
    private void RemoveAvatarComponentsFromRagdoll()
    {
        // The ragdoll only needs physics, so remove the animator and meshes.
        if (ragdoll.GetComponent<Animator>())
        {
            DestroyImmediate(ragdoll.GetComponent<Animator>());
        }
        
        SkinnedMeshRenderer[] skinnedMeshRenderers = ragdoll.GetComponentsInChildren<SkinnedMeshRenderer>();
        foreach (SkinnedMeshRenderer skinnedMeshRenderer in skinnedMeshRenderers)
        {
            Debug.Log("Removing SkinnedMeshRenderer: " + skinnedMeshRenderer);
            DestroyImmediate(skinnedMeshRenderer);
        }
        
        MeshRenderer[] meshRenderers = ragdoll.GetComponentsInChildren<MeshRenderer>();
        foreach (MeshRenderer meshRenderer in meshRenderers)
        {
            Debug.Log("Removing MeshRenderer: " + meshRenderer);
            DestroyImmediate(meshRenderer);
        }
        
        DeleteExtra(ragdoll.transform);
    }


    private void RemoveRagdollComponentsFromCharacterRoot()
    {
        // Strip physics from the visible character; the ragdoll copy has it.
        
        Joint[] joints = characterRoot.GetComponentsInChildren<Joint>();
        foreach (Joint joint in joints)
        {
            Debug.Log("Removing Joint: " + joint);
            DestroyImmediate(joint);
        }
        
        Rigidbody[] rigidbodies = characterRoot.GetComponentsInChildren<Rigidbody>();
        foreach (Rigidbody rigidbody in rigidbodies)
        {
            Debug.Log("Removing Rigidbody: " + rigidbody);
            DestroyImmediate(rigidbody);
        }
        
        Collider[] colliders = characterRoot.GetComponentsInChildren<Collider>();
        foreach (Collider collider in colliders)
        {
            Debug.Log("Removing Collider: " + collider);
            
            if(characterCapsuleCollider && collider == characterCapsuleCollider)
                continue;
            
            DestroyImmediate(collider);
        }
    }
    
    void StartRagdoll()
    {
        // Uses BZ Ragdoll Helper to create the ragdoll.

        if (characterRoot && !ragdoll)
        {
            if (characterRoot.TryGetComponent(out BipedRagdollCreator bipedRagdollCreator) == false)
            {
                characterRoot.AddComponent<BipedRagdollCreator>();
            }
            
        }
    }
    
    void RagdollFinished()
    {
        Debug.Log("Ragdoll Finished");
        
        CloseRagdollHelperWindow();
        
        if (characterRoot.TryGetComponent(out BipedRagdollCreator bipedRagdollCreator))
        {
            DestroyImmediate(bipedRagdollCreator);
        }
        
        if (characterRoot.TryGetComponent(out RagdollEditor ragdollEditor))
        {
            DestroyImmediate(ragdollEditor);
        }
    }
    
    static void ShowRagdollHelperWindow()
    {
        EditorWindow.GetWindow(typeof(BoneHelper), false, "Ragdoll helper");
    }
    
    static void CloseRagdollHelperWindow()
    {
        EditorWindow.GetWindow(typeof(BoneHelper), false, "Ragdoll helper").Close();
    }
    
#endregion
    

    public void SetEnemyReferences()
    {
        if(!characterAnimator)
            characterAnimator = characterRoot.GetComponent<Animator>();
        
        if(aimIKBones == null)
            aimIKBones = new List<Transform>();
        
        if (characterAnimator.GetBoneTransform(HumanBodyBones.Spine))
        {
            bool hasSpine = false;
            foreach (var bone in aimIKBones)
            {
                if(bone && bone.transform == characterAnimator.GetBoneTransform(HumanBodyBones.Spine))
                { 
                    hasSpine = true;
                    break;
                }
            }
            
            if(hasSpine == false)
                aimIKBones.Add(characterAnimator.GetBoneTransform(HumanBodyBones.Spine));
        }
        
        if (characterAnimator.GetBoneTransform(HumanBodyBones.Chest))
        {
            bool hasChest = false;
            foreach (var bone in aimIKBones)
            {
                if(bone && bone.transform == characterAnimator.GetBoneTransform(HumanBodyBones.Chest))
                { 
                    hasChest = true;
                    break;
                }
            }
            
            if(hasChest == false)
                aimIKBones.Add(characterAnimator.GetBoneTransform(HumanBodyBones.Chest));
        }
        
        if(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest))
        {
            bool hasUpperChest = false;
            foreach (var bone in aimIKBones)
            {
                if(bone && bone.transform == characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest))
                { 
                    hasUpperChest = true;
                    break;
                }
            }
            
            if(hasUpperChest == false)
                aimIKBones.Add(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest));
        }
        
        if (characterAnimator.GetBoneTransform(HumanBodyBones.Neck))
        {
            bool hasNeck = false;
            foreach (var bone in aimIKBones)
            {
                if(bone && bone.transform == characterAnimator.GetBoneTransform(HumanBodyBones.Neck))
                { 
                    hasNeck = true;
                    break;
                }
            }
            
            if(hasNeck == false)
                aimIKBones.Add(characterAnimator.GetBoneTransform(HumanBodyBones.Neck));
        }

        Transform head = null;
        if (characterAnimator.GetBoneTransform(HumanBodyBones.Head))
        {
            bool hasHead = false;
            foreach (var bone in aimIKBones)
            {
                if(bone && bone.transform == characterAnimator.GetBoneTransform(HumanBodyBones.Head))
                { 
                    hasHead = true;
                    head = bone.transform;
                    break;
                }
            }
        }
        
        
        // The eye point is used for head tracking, line of sight, body height and aiming,
        // so both its position and its forward direction matter.
        Transform eyeHost = characterAnimator.GetBoneTransform(HumanBodyBones.Head)
                            ?? characterAnimator.GetBoneTransform(HumanBodyBones.Neck);

        Transform eyes = characterRoot.transform.FindChildRecursive("Eyes Debug Capsule");
        if (eyes == null && eyeHost != null)
        {
            GameObject eyesObject = Instantiate(Resources.Load("Eyes Debug Capsule", typeof(GameObject))) as GameObject;
            eyes = eyesObject.transform;

            Vector3 markerSize = eyes.localScale;   // world size from the prefab

            // Parent without keeping the world position; it is placed below.
            eyes.SetParent(eyeHost, false);

            // Cancel out the bone's scale so the marker keeps its size on rigs imported at 0.01.
            Vector3 hostScale = eyeHost.lossyScale;
            eyes.localScale = new Vector3(
                Mathf.Approximately(hostScale.x, 0f) ? markerSize.x : markerSize.x / hostScale.x,
                Mathf.Approximately(hostScale.y, 0f) ? markerSize.y : markerSize.y / hostScale.y,
                Mathf.Approximately(hostScale.z, 0f) ? markerSize.z : markerSize.z / hostScale.z);
        }

        if (eyes != null && eyeHost != null)
        {
            if (eyes.parent != eyeHost)
                eyes.SetParent(eyeHost, true);

            // Use eye bones if the rig has them, otherwise estimate from the head.
            eyes.position = DemiMod.EditorUI.DemiModExportGate.EstimateEyePosition(
                characterAnimator, eyeHost, characterRoot);

            // Face the enemy's forward, since bone axes vary by rig and the game uses eyes.forward.
            eyes.rotation = Quaternion.LookRotation(characterRoot.transform.forward, characterRoot.transform.up);
        }

        if (eyes)
        {
            enemyComponentReference.eyes = eyes;
        }
        else
        {
            Debug.LogWarning("[DemiMod] No head or neck bone on this rig, so the enemy has no eye point. " +
                             "Head-tracking and line-of-sight will fall back to the head bone's pivot. " +
                             "Check the model's Rig tab is set to Humanoid with the head mapped.");
        }

        
        
        
        
        Transform pin = characterRoot.transform.FindChildRecursive("Forward Pin");
        if (pin == null)
        {
            Debug.Log("Creating Pin");
            
            pin = new GameObject("Forward Pin").transform;
            pin.SetParent(characterRoot.transform);
            
            if(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest))
            {
                pin.position = characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest).position + characterRoot.transform.forward;
            }
            else if(characterAnimator.GetBoneTransform(HumanBodyBones.Chest))
            {
                pin.position = characterAnimator.GetBoneTransform(HumanBodyBones.Chest).position + characterRoot.transform.forward;
            }
        }
        else
        {
            Debug.Log("Forward Pin already exists");
            
            pin.SetParent(characterRoot.transform);
            
            if(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest))
            {
                pin.position = characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest).position + characterRoot.transform.forward;
            }
            else if(characterAnimator.GetBoneTransform(HumanBodyBones.Chest))
            {
                pin.position = characterAnimator.GetBoneTransform(HumanBodyBones.Chest).position + characterRoot.transform.forward;
            }
        }
        
        Transform aimTransform = characterRoot.transform.FindChildRecursive("Aim Transform");
        if (aimTransform == null)
        {
            aimTransform = new GameObject("Aim Transform").transform;
        }
        
        if (eyes)
        {
            aimTransform.SetParent(eyes);
        }
        else if(characterAnimator.GetBoneTransform(HumanBodyBones.Head))
        {
            aimTransform.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.Head));
        }
        else if(characterAnimator.GetBoneTransform(HumanBodyBones.Neck))
        {
            aimTransform.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.Neck));
        }
        else if(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest))
        {
            aimTransform.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest));
        }
        else if(characterAnimator.GetBoneTransform(HumanBodyBones.Chest))
        {
            aimTransform.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.Chest));
        }
        else if(characterAnimator.GetBoneTransform(HumanBodyBones.Spine))
        {
            aimTransform.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.Spine));
        }
        
        aimTransform.localPosition = Vector3.zero;
        aimTransform.localRotation = Quaternion.identity;
        
        
        // Palm Forward Transforms
        Transform rightPalmForward = characterRoot.transform.FindChildRecursive("Right Palm Forward");
        if (rightPalmForward == null)
        {
            rightPalmForward = new GameObject("Right Palm Forward").transform;
            rightPalmForward.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.RightHand));
            
            // Palm direction from the cross product of hand-to-index and hand-to-middle.
            Vector3 handToPointer = characterAnimator.GetBoneTransform(HumanBodyBones.RightIndexProximal).position - characterAnimator.GetBoneTransform(HumanBodyBones.RightHand).position;
            Vector3 handToMiddle = characterAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position - characterAnimator.GetBoneTransform(HumanBodyBones.RightHand).position;
            
            rightPalmForward.forward = Vector3.Cross(handToMiddle, handToPointer);

            Vector3 middleOfPalm = (characterAnimator.GetBoneTransform(HumanBodyBones.RightHand).position + characterAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position) / 2;
            rightPalmForward.position = middleOfPalm + rightPalmForward.forward * 0.25f;
        }
        
        Transform leftPalmForward = characterRoot.transform.FindChildRecursive("Left Palm Forward");
        if (leftPalmForward == null)
        {
            leftPalmForward = new GameObject("Left Palm Forward").transform;
            leftPalmForward.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand));
            
            // Palm direction from the cross product of hand-to-index and hand-to-middle.
            Vector3 handToPointer = characterAnimator.GetBoneTransform(HumanBodyBones.LeftIndexProximal).position - characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand).position;
            Vector3 handToMiddle = characterAnimator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal).position - characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand).position;
            
            // Reversed order from the right hand so it points out of the palm.
            leftPalmForward.forward = Vector3.Cross(handToPointer, handToMiddle);

            Vector3 middleOfPalm = (characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand).position + characterAnimator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal).position) / 2;
            leftPalmForward.position = middleOfPalm + leftPalmForward.forward * 0.25f;
        }
        
       
        
        Transform leftHandGrip = characterRoot.transform.FindChildRecursive("Left Hand Grip");
        if (leftHandGrip == null)
        {
            leftHandGrip = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            DestroyImmediate(leftHandGrip.GetComponent<Collider>());
            leftHandGrip.name = "Left Hand Grip";
            leftHandGrip.localScale = new Vector3(0.05f, 0.05f, 0.05f);
            leftHandGrip.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand));
            
            // Place the grip along the first bones of the middle and ring fingers.
            Vector3 middleFinger = characterAnimator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal).position;
            Vector3 ringFinger = characterAnimator.GetBoneTransform(HumanBodyBones.LeftRingProximal).position;
            
            Vector3 adJustPosition = (middleFinger + ringFinger) / 2;
            
            adJustPosition = (adJustPosition + characterAnimator.GetBoneTransform(HumanBodyBones.LeftHand).position) / 2;
            
            leftHandGrip.position = adJustPosition + leftPalmForward.forward * 0.05f;
            
            // Rotate the grip to be along the middle and ring fingers.
            leftHandGrip.up = ringFinger - middleFinger;
            
            if(leftHandGrip.GetComponent<MeshRenderer>())
                leftHandGrip.GetComponent<MeshRenderer>().enabled = false;
        }
        
        Transform rightHandGrip = characterRoot.transform.FindChildRecursive("Right Hand Grip");    
        if (rightHandGrip == null)
        {
            rightHandGrip = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            DestroyImmediate(rightHandGrip.GetComponent<Collider>());
            rightHandGrip.name = "Right Hand Grip";
            rightHandGrip.localScale = new Vector3(0.05f, 0.05f, 0.05f);
            rightHandGrip.SetParent(characterAnimator.GetBoneTransform(HumanBodyBones.RightHand));
            
            // Place the grip along the first bones of the middle and ring fingers.
            Vector3 middleFinger = characterAnimator.GetBoneTransform(HumanBodyBones.RightMiddleProximal).position;
            Vector3 ringFinger = characterAnimator.GetBoneTransform(HumanBodyBones.RightRingProximal).position;
            
            Vector3 adJustPosition = (middleFinger + ringFinger) / 2;
            
            adJustPosition = (adJustPosition + characterAnimator.GetBoneTransform(HumanBodyBones.RightHand).position) / 2;
            
            rightHandGrip.position = adJustPosition + rightPalmForward.forward * 0.05f;
            
            // Rotate the grip to be along the middle and ring fingers.
            rightHandGrip.up = ringFinger - middleFinger;
            
            if(rightHandGrip.GetComponent<MeshRenderer>())
                rightHandGrip.GetComponent<MeshRenderer>().enabled = false;
        }
            
        
        if(!enemyComponentReference && enemyModRoot)
            enemyComponentReference = enemyModRoot.GetComponent<EnemyComponentReference>();

        
        if (enemyComponentReference)
        {
            enemyComponentReference.spineBones = aimIKBones.ToArray();

            foreach (var bone in enemyComponentReference.spineBones)
            {
                Debug.Log("Testing bone: " + bone);
                if (bone == null)
                {
                    aimIKBones.Remove(bone);
                    
                    Debug.Log("Removing null bone");
                }
            }
            
            if (characterAnimator)
            {
                enemyComponentReference.anim = characterAnimator;
            }
            
            if(characterAnimator.TryGetComponent(out Rigidbody rigidbody))
            {
                enemyComponentReference.mainEnemyRigidbody = rigidbody;
            }
            else
            {
                enemyComponentReference.mainEnemyRigidbody = characterAnimator.gameObject.AddComponent<Rigidbody>();
            }
            
            if(eyes)
                enemyComponentReference.eyes = eyes;
            
            if(head)
                enemyComponentReference.headBone = head;
            
            if(aimTransform)
                enemyComponentReference.AimTransform = aimTransform;
            
            if(pin)
                enemyComponentReference.forwardPin = pin;
            
            if(rightPalmForward)
                enemyComponentReference.rightPalmForward = rightPalmForward;
            
            if(leftPalmForward)
                enemyComponentReference.leftPalmForward = leftPalmForward;
        }
    }
    

    // Applies changes to the existing prefab, or saves the enemy as a new prefab.
    public void SaveEnemyAvatarPrefab()
    {
        // Only apply when this root is an instance of the remembered prefab. A leftover one from another
        // enemy is cleared and this enemy is saved as a new prefab.
        if (finalPrefab && enemyModRoot && PrefabUtility.IsPartOfPrefabInstance(enemyModRoot)
            && PrefabUtility.GetCorrespondingObjectFromSource(enemyModRoot) == finalPrefab)
        {
            Debug.Log("Saving Avatar Prefab: " + finalPrefab.name);
            PrefabUtility.ApplyPrefabInstance(enemyModRoot, InteractionMode.UserAction);
            DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Enemy, enemyModName);
            return;
        }
        if (finalPrefab)
        {
            finalPrefab = null;
        }
        if (enemyModRoot)
        {
            if(PrefabUtility.IsPartOfRegularPrefab(enemyModRoot))
            {
                Debug.Log("Saving Avatar Prefab: " + enemyModRoot.name);
                PrefabUtility.ApplyPrefabInstance(enemyModRoot, InteractionMode.UserAction);

                if (!finalPrefab)
                    finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(enemyModRoot);
            }
            else
            {
                if (enemyModName.Contains("(Clone)"))
                {
                    enemyModName = enemyModName.Replace("(Clone)", "");
                }
                
                if(enemyModName.Contains("Enemy Avatar - ") == false)
                {
                    enemyModName = "Enemy Avatar - " + enemyModName;
                }
                
                Debug.Log("Saving Enemy Avatar Prefab as Prefab Asset and Connect: " + enemyModName);
                finalPrefab = PrefabUtility.SaveAsPrefabAssetAndConnect(enemyModRoot, 
                    DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Enemy, enemyModName) + ".prefab", InteractionMode.UserAction);
            }
        }
        
        DemiModBase.GetOrCreateModPath(DemiModBase.ModType.Enemy, enemyModName);
    }
    
        
    public void PostBuildCleanup()
    {
        GetDataHolder();

        if (!finalPrefab && dataHolder.lastEnemyAvatarFinalPrefab)
        {
            finalPrefab = dataHolder.lastEnemyAvatarFinalPrefab;
        }
        
        if(!enemyModRoot && dataHolder)
        {
            enemyModRoot = GameObject.Find(dataHolder.lastEnemyAvatarRootName);
        }

        if (!finalPrefab)
        {
            if (enemyModRoot)
            {
                finalPrefab = PrefabUtility.GetCorrespondingObjectFromSource(enemyModRoot);
            }
        }

        if (!characterRoot)
        {
            if(enemyModRoot)
            {
                // Get child that has a name that contains "Character Root".
                characterRoot = enemyModRoot.transform.FindChildRecursive("Character Root").gameObject;
            }
        }
        
        if(!ragdoll)
        {
            if(enemyModRoot)
            {
                ragdoll = enemyModRoot.transform.FindChildRecursive("Ragdoll").gameObject;
            }
        }
        
        if (originalAvatarModel)
        {
            Debug.Log("Avatar Model Found");
        }
    }
    
    private void DisableDebugRenderers()
    {
        if (enemyComponentReference && enemyComponentReference.eyes)
        {
            enemyComponentReference.eyes.gameObject.SetActive(false);
        }
        else if (characterRoot.transform.FindChildRecursive("Eyes Debug Capsule"))
        {
            characterRoot.transform.FindChildRecursive("Eyes Debug Capsule").gameObject.SetActive(false);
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
    
    
    // Removes bones with no Rigidbody, Collider or Joint, since they aren't part of the simulation.
    private void DeleteExtra(Transform transform) 
    {
        Transform[] children = transform.GetComponentsInChildren<Transform>();
        
        for (int i = 1; i < children.Length; i++) 
        {
            bool keep = false;

            Rigidbody rb = children[i].GetComponent<Rigidbody>();
            Collider collider = children[i].GetComponent<Collider>();
            Joint joint = children[i].GetComponent<Joint>();
            
            if(rb != null || joint != null)
                keep = true;
            
            if(!keep && collider != null && rb == null)
                keep = true;
            

            if (!keep)
            {
                Transform[] save = new Transform[children[i].childCount];
                
                for (int c = 0; c < save.Length; c++) 
                {
                    save[c] = children[i].GetChild(c);
                }
					
                for (int c = 0; c < save.Length; c++) 
                {
                    save[c].parent = children[i].parent;
                }
					
                DestroyImmediate(children[i].gameObject);
            }
        }
    }
    
    
    private void ResetButtonCompletionStatus()
    {
        originalAvatarModel = null;
        characterRoot = null;
        enemyModRoot = null;
        characterAnimator = null;
        characterCapsuleCollider = null;
        ragdoll = null;
        aimIKBones = null;
        finalPrefab = null;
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