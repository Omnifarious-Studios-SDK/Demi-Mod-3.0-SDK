#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Bakes one NavMeshSurface per ground enemy size and saves each as an asset next to the scene.
    /// Humanoid covers every walking enemy except the Mecha, which has its own wider agent. Flyers don't use a NavMesh.
    /// </summary>
    public static class DemiModMapNavMesh
    {
        public struct AgentKind
        {
            public string name;
            public int agentTypeId;
            public bool required;
            public string usedBy;
        }

        public static readonly AgentKind[] AgentKinds =
        {
            new AgentKind { name = "Humanoid", agentTypeId = 0, required = true, usedBy = "every ground enemy except the Mecha" },
            new AgentKind { name = "Mech", agentTypeId = -902729914, required = false, usedBy = "the Mecha" },
        };

        const string RootName = "NavMesh Surfaces";

        // Layers that are never ground: Ignore Raycast, UI, Player, Enemy, Hand, Grabbable, Ragdoll.
        static readonly int[] NonGroundLayers = { 2, 5, 8, 9, 23, 26, 31 };

        static int GroundMask()
        {
            int mask = ~0;
            foreach (int layer in NonGroundLayers)
            {
                mask &= ~(1 << layer);
            }
            return mask;
        }

        /// <summary>True when this project has the given agent type.</summary>
        public static bool AgentTypeExists(int agentTypeId)
        {
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                if (NavMesh.GetSettingsByIndex(i).agentTypeID == agentTypeId)
                {
                    return true;
                }
            }
            return false;
        }

        static NavMeshSurface FindSurface(int agentTypeId)
        {
            return Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .FirstOrDefault(s => s.agentTypeID == agentTypeId && s.gameObject.scene == EditorSceneManager.GetActiveScene());
        }

        /// <summary>Returns a surface for every agent kind, reusing any already in the scene.</summary>
        public static List<NavMeshSurface> EnsureSurfaces()
        {
            var result = new List<NavMeshSurface>();
            GameObject root = null;

            foreach (AgentKind kind in AgentKinds)
            {
                if (!AgentTypeExists(kind.agentTypeId))
                {
                    Debug.LogWarning($"[DemiMod] NavMesh: this project has no '{kind.name}' agent type, so {kind.usedBy} cannot be baked for.");
                    continue;
                }

                NavMeshSurface surface = FindSurface(kind.agentTypeId);
                if (surface == null)
                {
                    if (root == null)
                    {
                        root = GameObject.Find(RootName);
                        if (root == null)
                        {
                            root = new GameObject(RootName);
                            Undo.RegisterCreatedObjectUndo(root, "Add NavMesh Surfaces");
                        }
                    }

                    var go = new GameObject("NavMesh Surface - " + kind.name);
                    Undo.RegisterCreatedObjectUndo(go, "Add NavMesh Surface");
                    go.transform.SetParent(root.transform, false);
                    surface = go.AddComponent<NavMeshSurface>();
                    surface.agentTypeID = kind.agentTypeId;
                    surface.collectObjects = CollectObjects.All;
                    surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                    surface.layerMask = GroundMask();
                }
                result.Add(surface);
            }
            return result;
        }

        /// <summary>
        /// Bakes every surface, saves each NavMesh next to the scene, clears the old scene-wide NavMesh and returns a summary.
        /// </summary>
        public static string BakeAll()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path))
            {
                return "Save the scene first: the NavMesh is stored next to it.";
            }

            Physics.SyncTransforms();
            var parts = new List<string>();
            foreach (NavMeshSurface surface in EnsureSurfaces())
            {
                string kindName = NavMesh.GetSettingsNameFromID(surface.agentTypeID);
                Undo.RecordObject(surface, "Bake NavMesh");

                NavMeshData old = surface.navMeshData;
                surface.BuildNavMesh();
                SaveSurfaceAsset(surface, old, scene.path, kindName);

                parts.Add(kindName + (TrianglesFor(surface) > 0 ? " baked" : " has nothing walkable (map too tight for it)"));
                EditorUtility.SetDirty(surface);
            }

            // Surface bakes replace the old scene-wide NavMesh.
            UnityEditor.AI.NavMeshBuilder.ClearAllNavMeshes();

            EditorSceneManager.MarkSceneDirty(scene);
            NavMeshTriangulation all = NavMesh.CalculateTriangulation();
            string summary = "NavMesh: " + string.Join(", ", parts) + $" ({(all.indices != null ? all.indices.Length / 3 : 0)} triangles in all)";
            Debug.Log("[DemiMod] " + summary);
            return summary;
        }

        static void SaveSurfaceAsset(NavMeshSurface surface, NavMeshData old, string scenePath, string kindName)
        {
            if (surface.navMeshData == null)
            {
                return;
            }

            string folder = Path.Combine(Path.GetDirectoryName(scenePath), Path.GetFileNameWithoutExtension(scenePath)).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            }

            string path = folder + "/NavMesh-" + kindName.Replace(' ', '_') + ".asset";

            // Replace the previous bake instead of piling up copies.
            if (old != null && EditorUtility.IsPersistent(old) && old != surface.navMeshData)
            {
                string oldPath = AssetDatabase.GetAssetPath(old);
                if (!string.IsNullOrEmpty(oldPath) && oldPath != path)
                {
                    AssetDatabase.DeleteAsset(oldPath);
                }
            }
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            NavMeshData data = surface.navMeshData;
            AssetDatabase.CreateAsset(data, path);
            surface.navMeshData = data;
            surface.RemoveData();
            surface.AddData();
        }

        /// <summary>Triangle count for this surface, or 0 when nothing is walkable for that agent size.</summary>
        public static int TrianglesFor(NavMeshSurface surface)
        {
            if (surface == null || surface.navMeshData == null)
            {
                return 0;
            }
            Bounds b = surface.navMeshData.sourceBounds;
            Vector3 centre = surface.navMeshData.position + surface.navMeshData.rotation * b.center;
            var filter = new NavMeshQueryFilter { agentTypeID = surface.agentTypeID, areaMask = NavMesh.AllAreas };
            // Triangulation is scene-wide, so sample first to make sure this agent has a mesh.
            if (!NavMesh.SamplePosition(centre, out NavMeshHit _, Mathf.Max(b.extents.magnitude, 10f), filter))
            {
                return 0;
            }
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            return tri.indices != null ? tri.indices.Length / 3 : 0;
        }

        /// <summary>True when the open scene has a saved, non-empty NavMesh for this agent kind.</summary>
        public static bool HasBaked(int agentTypeId)
        {
            NavMeshSurface s = FindSurface(agentTypeId);
            return s != null && s.navMeshData != null && EditorUtility.IsPersistent(s.navMeshData) && TrianglesFor(s) > 0;
        }
    }
}
#endif
