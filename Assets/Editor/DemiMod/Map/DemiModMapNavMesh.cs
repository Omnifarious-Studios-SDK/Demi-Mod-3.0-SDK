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
    /// Bakes one NavMeshSurface per NavMesh agent type the game has and saves each as an asset next to the scene.
    /// Flyers don't use a NavMesh.
    ///
    /// Humanoid covers every person-sized and large walker and is the only one a map must have. Mech (the Mecha),
    /// Ingenalvus (the Insect Queen) and Large Robot are baked too, since players can spawn any enemy on any map.
    /// A map too tight for a big agent just gets an empty mesh for it, which is reported, not an error.
    ///
    /// Voxel size stays on Unity's automatic setting (agent radius / 3), like the game's own levels, so the big
    /// types bake quickly. The agent type ids must match the game's (ProjectSettings/NavMeshAreas.asset).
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
            new AgentKind { name = "Humanoid", agentTypeId = 0, required = true, usedBy = "every ground enemy except the Mecha and the Insect Queen" },
            new AgentKind { name = "Mech", agentTypeId = -902729914, required = false, usedBy = "the Mecha" },
            new AgentKind { name = "Ingenalvus", agentTypeId = -1923039037, required = false, usedBy = "the Insect Queen" },
            new AgentKind { name = "Large Robot", agentTypeId = -1372625422, required = false, usedBy = "large walkers (the game's own levels bake it too)" },
        };

        /// <summary>The agent kind for this id; false when it is not one of <see cref="AgentKinds"/>.</summary>
        public static bool TryGetKind(int agentTypeId, out AgentKind kind)
        {
            foreach (AgentKind candidate in AgentKinds)
            {
                if (candidate.agentTypeId == agentTypeId)
                {
                    kind = candidate;
                    return true;
                }
            }
            kind = default;
            return false;
        }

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
                    surface.overrideVoxelSize = false;
                    surface.overrideTileSize = false;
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

            // Surface bakes replace the old scene-wide NavMesh. Cleared first so it doesn't add to the counts below.
            UnityEditor.AI.NavMeshBuilder.ClearAllNavMeshes();

            Physics.SyncTransforms();
            var parts = new List<string>();
            var total = System.Diagnostics.Stopwatch.StartNew();
            foreach (NavMeshSurface surface in EnsureSurfaces())
            {
                string kindName = NavMesh.GetSettingsNameFromID(surface.agentTypeID);
                bool known = TryGetKind(surface.agentTypeID, out AgentKind kind);
                Undo.RecordObject(surface, "Bake NavMesh");

                var watch = System.Diagnostics.Stopwatch.StartNew();
                NavMeshData old = surface.navMeshData;
                surface.BuildNavMesh();
                long bakeMs = watch.ElapsedMilliseconds;
                SaveSurfaceAsset(surface, old, scene.path, kindName);

                int tris = TrianglesFor(surface);
                string line;
                if (tris > 0)
                {
                    line = $"{kindName} {tris} triangles ({bakeMs} ms)";
                }
                else if (!known || kind.required)
                {
                    line = $"{kindName} has nothing walkable ({bakeMs} ms)";
                }
                else
                {
                    line = $"{kindName} 0 triangles ({bakeMs} ms, map too tight for {kind.usedBy}, which is fine)";
                }
                parts.Add(line);
                EditorUtility.SetDirty(surface);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            string summary = "NavMesh: " + string.Join(", ", parts) + $". {total.ElapsedMilliseconds} ms in all";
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

            // Replace the previous bake instead of piling up copies, but only when that asset is in this scene's own
            // folder. A duplicated scene still points at the original scene's NavMesh, which must not be deleted.
            if (old != null && EditorUtility.IsPersistent(old) && old != surface.navMeshData)
            {
                string oldPath = AssetDatabase.GetAssetPath(old);
                if (!string.IsNullOrEmpty(oldPath) && oldPath != path && oldPath.StartsWith(folder + "/"))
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

            // Triangulation is scene-wide, so the other surfaces are taken out while this one is counted.
            List<NavMeshSurface> others = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None)
                                                .Where(s => s != surface && s.isActiveAndEnabled && s.navMeshData != null)
                                                .ToList();
            foreach (NavMeshSurface other in others)
            {
                other.RemoveData();
            }

            bool added = false;
            if (!surface.isActiveAndEnabled)
            {
                surface.AddData();
                added = true;
            }

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();

            if (added)
            {
                surface.RemoveData();
            }
            foreach (NavMeshSurface other in others)
            {
                other.AddData();
            }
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
