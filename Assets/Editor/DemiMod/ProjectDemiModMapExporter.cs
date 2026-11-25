#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Linq;
using UnityEditor.AI;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

public class ProjectDemiModMapExporter : EditorWindow
{
    public DataHolder dataHolder;
    
    public bool FolderSetupComplete = false;

    public Scene currentScene;
    public string currentSceneName;

    public SceneController currentSceneController;
    public GameObject currentPlayerSpawnpoint;
    [FormerlySerializedAs("currentEnemySpawnpoint")] public GameObject currentEnemySpawnpointsHolder;

    public GameObject shieldWalls;
    bool shieldsAreVisible = false;

    public BuildTarget buildTarget = BuildTarget.StandaloneWindows64;

    float vSbarValue;
    public Vector2 scrollPosition = Vector2.zero;


    [MenuItem("Project Demigod/Map Mod Exporter")]
    public static void ShowMapWindow()
    {
        GetWindow<ProjectDemiModMapExporter>("Map Mod Exporter");
    }

    private void Awake()
    {
        if (buildTarget == BuildTarget.NoTarget)
            buildTarget = BuildTarget.StandaloneWindows64;
        
        GetDataHolder();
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
    
    
    // Wizard
    public int mapStep;
    static readonly string[] MapSteps = { "Scene Setup", "Preflight & Optimize", "Build & Publish" };
    public void SetWizardStep(int step) => mapStep = Mathf.Clamp(step, 0, MapSteps.Length - 1);

    readonly DemiMod.EditorUI.MapOptimizerState mapOptState = new DemiMod.EditorUI.MapOptimizerState();

    private void OnGUI()
    {
        EditorGUIUtility.labelWidth = 160;
        DemiMod.EditorUI.DemiModEditorUI.Header("Map Mod Exporter", "Build & publish a map to mod.io", DemiMod.EditorUI.DemiModEditorUI.Builtin("d_SceneAsset Icon"));


        GUILayoutOption[] options = { GUILayout.MaxWidth(1000), GUILayout.MinWidth(250) };
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, options);
        
        if(!dataHolder)
            GetDataHolder();
        
        DemiMod.EditorUI.DemiModExporterShared.DrawModLocationSection();

        mapStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardToolbar(mapStep, MapSteps);

        // Step 1: Preflight and optimize
        if (mapStep == 1)
        {
            DemiModBase.AddLineAndSpace();
            DemiMod.EditorUI.DemiModMapOptimizer.DrawPreflightGUI(mapOptState);
        }

        // Step 2: Platform switch
        if (mapStep == 2)
        {
        #region SwitchPlatforms

        DemiModBase.AddLineAndSpace();
        DemiMod.EditorUI.DemiModExporterShared.DrawPlatformSwitchButtons();

        #endregion
        }

        // Step 0: Scene setup
        if (mapStep == 0)
        {
        
        DemiModBase.AddLineAndSpace();

        #region Scene Setup


        if (GUILayout.Button("Setup Current Scene"))
        {
            GetCurrentScene();
            AddSceneController();
            AddPlayerSpawnPoint();
            AddEnemySpawnPointHolder();
            AddShieldWalls();
            DestroyCamera();
        }
        
        if (currentSceneName == "")
        {
            GUI.color = Color.red;
        }
        else
        {
            GUI.color = Color.green;
        }
        
        EditorGUILayout.HelpBox("Scene: " + currentSceneName, MessageType.Info);
        
        GUI.color = Color.white;

        
        DemiModBase.AddLineAndSpace();
        
        
        using (new EditorGUI.DisabledScope(currentSceneController == null))
        {
            if (GUILayout.Button("Add Enemy Spawnpoint"))
            {
                CreateEnemySpawnPoint();
            }

            if (DemiMod.EditorUI.DemiModEditorUI.AccentButton("Bake All (Lighting + Occlusion + NavMesh)", DemiMod.EditorUI.DemiModEditorUI.CogIcon, 26))
            {
                if (EditorUtility.DisplayDialog("Bake All",
                        "Bake lighting, occlusion culling, and the nav mesh for this scene?\n\nLighting can take a while and will block the editor until it finishes.",
                        "Bake", "Cancel"))
                    BakeAllSceneData();
            }

            if (GUILayout.Button("Bake Nav Mesh"))
            {
                DemiMod.EditorUI.DemiModMapNavMesh.BakeAll();
            }

            if (GUILayout.Button("Bake Lighting"))
            {
                Lightmapping.Bake();
                Debug.Log("Attempting to bake Lighting");
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Scan Occlusion",
                        "Finds the big solid things that block the view (walls, floors, buildings) and marks everything static so it can be hidden behind them. Glass, foliage and small props never block. Bake All does this for you.")))
                {
                    DemiMod.EditorUI.DemiModOcclusionTagger.Apply(out var scan);
                    Debug.Log("[DemiMod] Scan Occlusion: " + scan);
                }

                if (GUILayout.Button("Bake Occlusion Culling"))
                {
                    BakeOcclusion("Bake Occlusion Culling");
                }
            }
            DrawOcclusionScan();

            if (GUILayout.Button("Collect All Props"))
            {
                CollectAllProps();
            }

            DemiModBase.AddLineAndSpace();
            EditorGUILayout.LabelField("Hero Events (Missions)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Add a simple mission. Combat: enemies spawn and the event completes when defeated. " +
                "Reach Point: the player must reach a point (or a path of points). Position the created object, then " +
                "tune it and wire reactions on its HeroEventMod inspector.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Combat Event"))
                    AddHeroEvent(HeroEventMod.EventKind.Combat, "Combat Event");
                if (GUILayout.Button("Add Reach-Point Event"))
                    AddHeroEvent(HeroEventMod.EventKind.ReachPoint, "Reach Point Event");
            }
        }

        #endregion

        
        DemiModBase.AddLineAndSpace();
        
        
        
        #region Shield Wall Renderers

        if (shieldsAreVisible)
        {
            GUI.color = Color.red;
        }
        else
        {
            GUI.color = Color.green;
        }
        
        
        using (new EditorGUI.DisabledScope(shieldWalls == null))
        {
            if (GUILayout.Button("Enable Shield Wall Renderers"))
            {
                EnableShieldWallRenderers();
            }

            if (shieldsAreVisible)
            {
                GUI.color = Color.green;
            }
            else
            {
                GUI.color = Color.red;
            }

            if (GUILayout.Button("Disable Shield Wall Renderers"))
            {
                DisableShieldWallRenderers();
            }
        }

        GUI.color = Color.white;
        
        #endregion


        } // end step 0

        // Step 2: Build and publish
        if (mapStep == 2)
        {
        #region Build Addressables

        bool canBuild = currentSceneController != null;


        using (new EditorGUI.DisabledScope(!canBuild))
        {
            GUILayout.BeginHorizontal("Build the Mods", DemiMod.EditorUI.DemiModEditorUI.BoxStyle);
            if (GUILayout.Button("Build for Windows (PCVR)", GUILayout.Height(20)))
            {
                DisableShieldWallRenderers();
                DisableEnemySpawnpointShapes();
                CollectAllProps();
                
                // The game has its own EventSystem, so remove the scene's.
                var eventSystem = FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
                if (eventSystem)
                {
                    DestroyImmediate(eventSystem.gameObject);
                }
                

                DemiModBase.ExportWindows(DemiModBase.ModType.Map, null);

                PostBuildCleanup();

                EditorApplication.delayCall += () =>
                {
                    OpenFolderAfterModsBuild();
                };
            }

            if (GUILayout.Button("Build for Android (Quest)", GUILayout.Height(20)))
            {
                DisableShieldWallRenderers();
                DisableEnemySpawnpointShapes();
                CollectAllProps();
                
                // The game has its own EventSystem, so remove the scene's.
                var eventSystem = FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
                if (eventSystem)
                {
                    DestroyImmediate(eventSystem.gameObject);
                }
                

                DemiModBase.ExportAndroid(DemiModBase.ModType.Map, null);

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

        DemiMod.EditorUI.DemiModExporterShared.DrawPublishButton("Map");

        DemiModBase.AddLineAndSpace();

        } // end step 2

        mapStep = DemiMod.EditorUI.DemiModExporterShared.DrawWizardNav(mapStep, MapSteps.Length);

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


    public void GetCurrentScene()
    {
        currentScene = EditorSceneManager.GetActiveScene();
        currentSceneName = currentScene.name;

        Debug.Log("Current Scene: " + currentSceneName);
    }

    void AddSceneController()
    {
        SceneController foundController = FindObjectOfType<SceneController>();
        GameObject sceneController = foundController != null ? foundController.gameObject : null;

        if (sceneController == null)
        {
            GameObject newSceneController = new GameObject("Scene Controller");
            currentSceneController = newSceneController.AddComponent<SceneController>();
            currentSceneController.thisSceneUsesUmbraOcclusionCulling = true;
        }
        else
        {
            currentSceneController = sceneController.GetComponent<SceneController>();
        }
    }
    


    /// <summary>Bakes lighting, occlusion culling and the NavMesh in one go.</summary>
    void BakeAllSceneData()
    {
        Debug.Log("[DemiMod] Bake All: lighting, occlusion culling, then NavMesh...");

        Lightmapping.Bake();
        Debug.Log("[DemiMod] Bake All: lighting baked.");

        BakeOcclusion("Bake All");

        Debug.Log("[DemiMod] Bake All: " + DemiMod.EditorUI.DemiModMapNavMesh.BakeAll() + ". Done.");
    }

    /// <summary>
    /// Sets the occlusion flags with DemiModOcclusionTagger, then bakes occlusion culling. Logs a warning instead
    /// when nothing in the scene can block the view.
    /// </summary>
    public static void BakeOcclusion(string caller)
    {
        if (DemiMod.EditorUI.DemiModOcclusionTagger.Apply(out var tags))
        {
            Debug.Log($"[DemiMod] {caller}: {tags}");
            StaticOcclusionCulling.Compute();
            Debug.Log($"[DemiMod] {caller}: occlusion culling computed.");
        }
        else
        {
            Debug.LogWarning($"[DemiMod] {caller}: skipped occlusion culling - nothing in this scene is big, solid and Static. " +
                             "Mark the level geometry that never moves (walls, floors, buildings) as Static (Inspector, top right), then bake again. " +
                             "Without it the game draws everything behind walls too, which costs frame rate on Quest.");
        }
    }

    /// <summary>Shows the last occlusion scan, with buttons that select each group in the scene.</summary>
    static void DrawOcclusionScan()
    {
        var scan = DemiMod.EditorUI.DemiModOcclusionTagger.Last;
        if (scan == null) return;
        EditorGUILayout.HelpBox(scan.Summary + "\nBlockers hide what is behind them. Everything else static is hidden " +
                                "when a blocker is in the way. To make something block, tick only Occluder Static on it; " +
                                "to stop it blocking, tick only Occludee Static. The scan keeps your choice.", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Select Blockers")) DemiMod.EditorUI.DemiModOcclusionTagger.Select(scan.blockers);
            if (GUILayout.Button("Select Hidden-when-blocked")) DemiMod.EditorUI.DemiModOcclusionTagger.Select(scan.hidden);
            if (GUILayout.Button("Select Skipped")) DemiMod.EditorUI.DemiModOcclusionTagger.Select(scan.skipped);
        }
    }

    public void CollectAllProps()
    {
        if(!currentSceneController)
            AddSceneController();
        
        DemigodProp[] allProps = FindObjectsOfType<DemigodProp>();
        
        if (allProps.Length > 0)
        {
            Debug.Log("Found " + allProps.Length + " props in the scene!");
            
            for (int i = 0; i < allProps.Length; i++)
            {
                if (!currentSceneController.propsInScene.Contains(allProps[i]))
                {
                    currentSceneController.propsInScene.Add(allProps[i]);
                }
            }
        }
    }
    
    
    /// <summary>
    /// Like GameObject.Find, but also finds inactive scene objects so setup doesn't create duplicates.
    /// </summary>
    static GameObject FindInSceneByName(string name)
    {
        foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.name != name) continue;
            if (EditorUtility.IsPersistent(go)) continue;  // skip prefab assets on disk
            if (go.hideFlags != HideFlags.None) continue;  // skip editor-internal objects
            return go;
        }
        return null;
    }

    /// <summary>Uses the SceneController reference if set, otherwise finds the object by name.</summary>
    static GameObject ResolveSceneObject(Transform sceneControllerRef, string name)
    {
        if (sceneControllerRef != null) return sceneControllerRef.gameObject;
        return FindInSceneByName(name);
    }

    void AddPlayerSpawnPoint()
    {
        GameObject playerSpawnPoint = (currentSceneController != null && currentSceneController.playerStartPoint != null)
            ? currentSceneController.playerStartPoint
            : FindInSceneByName("Player Spawnpoint");

        if (playerSpawnPoint == null)
        {
            GameObject newPlayerSpawnPoint = new GameObject("Player Spawnpoint");
            newPlayerSpawnPoint.transform.position = Vector3.zero;
            newPlayerSpawnPoint.transform.rotation = Quaternion.identity;

            currentPlayerSpawnpoint = newPlayerSpawnPoint;

            if (currentSceneController)
            {
                currentSceneController.playerStartPoint = currentPlayerSpawnpoint;
            }
        }
        else
        {
            currentPlayerSpawnpoint = playerSpawnPoint;

            if (currentSceneController)
            {
                currentSceneController.playerStartPoint = currentPlayerSpawnpoint;
            }
        }
    }

    void AddEnemySpawnPointHolder()
    {
        GameObject newEnemySpawnPointsHolder = (currentSceneController != null && currentSceneController.enemySpawnpointsHolder != null)
            ? currentSceneController.enemySpawnpointsHolder
            : FindInSceneByName("Enemy Spawnpoints Holder");

        if (newEnemySpawnPointsHolder == null)
        {
            newEnemySpawnPointsHolder = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            
            newEnemySpawnPointsHolder.GetComponent<CapsuleCollider>().enabled = false;
            
            newEnemySpawnPointsHolder.name = "Enemy Spawnpoints Holder";
            
            newEnemySpawnPointsHolder.transform.position = Vector3.zero;
            newEnemySpawnPointsHolder.transform.rotation = Quaternion.identity;

            currentEnemySpawnpointsHolder = newEnemySpawnPointsHolder;

            if (currentSceneController)
            {
                currentSceneController.enemySpawnpointsHolder = currentEnemySpawnpointsHolder;
            }
            
            CreateEnemySpawnPoint();
        }
        else
        {
            currentEnemySpawnpointsHolder = newEnemySpawnPointsHolder;

            if (currentSceneController)
            {
                currentSceneController.enemySpawnpointsHolder = currentEnemySpawnpointsHolder;
            }
        }
    }

    void CreateEnemySpawnPoint()
    {
        if(currentSceneController == null || currentSceneController.enemySpawnpointsHolder == null)
        {
            GetCurrentScene();
            AddSceneController();
            AddPlayerSpawnPoint();
            AddEnemySpawnPointHolder();
        }
        
        GameObject newEnemySpawnPoint = GameObject.CreatePrimitive(PrimitiveType.Cube);
        
        newEnemySpawnPoint.GetComponent<BoxCollider>().enabled = false;
        newEnemySpawnPoint.name = "Enemy Spawnpoint";
        newEnemySpawnPoint.transform.parent = currentEnemySpawnpointsHolder.transform;
        newEnemySpawnPoint.transform.localPosition = Vector3.zero;
        newEnemySpawnPoint.transform.localRotation = Quaternion.identity;
    }


    /// <summary>Creates a Hero Event (mission) of the given kind at the scene view pivot.</summary>
    void AddHeroEvent(HeroEventMod.EventKind kind, string objName)
    {
        var go = new GameObject(objName);
        Undo.RegisterCreatedObjectUndo(go, "Add " + objName);
        var mod = go.AddComponent<HeroEventMod>();
        mod.eventKind = kind;
        if (kind == HeroEventMod.EventKind.Combat)
        {
            // Start with one wave of three melee agents.
            mod.waves = new System.Collections.Generic.List<HeroEventMod.EnemyWave>
            {
                new HeroEventMod.EnemyWave
                {
                    enemies = new System.Collections.Generic.List<HeroEventMod.WaveEnemy>
                    {
                        new HeroEventMod.WaveEnemy { enemyType = "AgentMelee", count = 3 }
                    }
                }
            };
        }
        if (kind == HeroEventMod.EventKind.ReachPoint)
            mod.activation = HeroEventMod.Activation.Instant; // reach-point objectives are active on load

        if (SceneView.lastActiveSceneView != null)
            go.transform.position = SceneView.lastActiveSceneView.pivot;

        // Drop it onto the floor under the pivot.
        if (Physics.Raycast(go.transform.position + Vector3.up * 50f, Vector3.down, out RaycastHit floor, 500f, ~0, QueryTriggerInteraction.Ignore))
            go.transform.position = floor.point + Vector3.up * 0.1f;

        Selection.activeGameObject = go;
        EditorGUIUtility.PingObject(go);
        Debug.Log($"[HeroEvent] Added a {kind} event. Position it, then set it up on its HeroEventMod.");
    }

    /// <summary>Finds the Shield Walls object, including inactive or Clone-named copies.</summary>
    void ResolveShieldWalls()
    {
        if (!shieldWalls) shieldWalls = FindInSceneByName("Shield Walls");
        if (!shieldWalls) shieldWalls = FindInSceneByName("Shield Walls(Clone)");
    }

    void AddShieldWalls()
    {
        ResolveShieldWalls();

        if (shieldWalls == null)
        {
            shieldWalls = Instantiate(Resources.Load("Shield Walls", typeof(GameObject))) as GameObject;
            shieldWalls.name = "Shield Walls";
            shieldWalls.transform.position = Vector3.zero;
            shieldWalls.transform.rotation = Quaternion.identity;
        }
        
        shieldsAreVisible = true;
    }

    void EnableShieldWallRenderers()
    {
        ResolveShieldWalls();

        if (shieldWalls)
        {
            foreach (var VARIABLE in shieldWalls.GetComponentsInChildren<Renderer>())
            {
                VARIABLE.enabled = true;
            }
        }
        
        shieldsAreVisible = true;
    }

    private void DisableShieldWallRenderers()
    {
        ResolveShieldWalls();

        if (shieldWalls)
        {
            foreach (var VARIABLE in shieldWalls.GetComponentsInChildren<Renderer>())
            {
                VARIABLE.enabled = false;
            }
        }
        
        shieldsAreVisible = false;
    }

    private void DisableEnemySpawnpointShapes()
    {
        if (currentSceneController == null || currentSceneController.enemySpawnpointsHolder == null)
        {
            return;
        }
        else
        {
            currentSceneController.enemySpawnpointsHolder.GetComponent<MeshRenderer>().enabled = false;

            foreach (var childMesh in currentSceneController.enemySpawnpointsHolder.GetComponentsInChildren<MeshRenderer>())
            {
                childMesh.enabled = false;
            }
        }
    }


    void DestroyCamera()
    {
        if (Camera.main)
        {
            DestroyImmediate(Camera.main.gameObject);
        }
        else
        {
            Camera camera = FindObjectOfType<Camera>();

            if(camera)
                DestroyImmediate(camera.gameObject);
        }
    }


    
    private void ResetButtonCompletionStatus()
    {
        FolderSetupComplete = false;
        
        currentSceneName = null;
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
        GetCurrentScene();
    }
}

#endif