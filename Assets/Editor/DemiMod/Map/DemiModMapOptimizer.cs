#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Checks the open map for common Quest problems (big textures, heavy colliders, no NavMesh, an incomplete
    /// <see cref="SceneController"/>) and offers one-click fixes.
    /// </summary>
    public static partial class DemiModMapOptimizer
    {
        public const int AndroidMaxRecommended = 2048;   // Quest texture size limit for most textures
        public const int ConcaveTriWarn = 1500;          // concave mesh colliders above this are flagged
        public const long BigTextureBytes = 8L * 1024 * 1024; // textures above this are worth a look

        // Textures

        public struct TextureInfo
        {
            public Texture texture;
            public string path;
            public int width, height;
            public int androidMaxSize;
            public bool androidOverridden;
            public string androidFormat;
            public long runtimeBytes;
            public bool flagged;        // Android max above the recommended ceiling
        }

        /// <summary>Returns every texture used by renderers in the open scene, largest first.</summary>
        public static List<TextureInfo> AuditTextures(int flagThreshold = AndroidMaxRecommended)
        {
            var seen = new HashSet<Texture>();
            var result = new List<TextureInfo>();

            foreach (Renderer rend in SceneRenderers())
            {
                foreach (Material mat in rend.sharedMaterials)
                {
                    if (mat == null) continue;
                    foreach (Texture tex in TexturesOf(mat))
                    {
                        if (tex == null || !seen.Add(tex)) continue;

                        string path = AssetDatabase.GetAssetPath(tex);
                        var info = new TextureInfo
                        {
                            texture = tex,
                            path = path,
                            width = tex.width,
                            height = tex.height,
                            runtimeBytes = Profiler.GetRuntimeMemorySizeLong(tex),
                        };

                        if (AssetImporter.GetAtPath(path) is TextureImporter imp)
                        {
                            TextureImporterPlatformSettings ps = imp.GetPlatformTextureSettings("Android");
                            info.androidOverridden = ps.overridden;
                            info.androidMaxSize = ps.overridden ? ps.maxTextureSize : imp.maxTextureSize;
                            info.androidFormat = ps.overridden ? ps.format.ToString() : "(uses default)";
                        }
                        else
                        {
                            info.androidMaxSize = Mathf.Max(tex.width, tex.height);
                            info.androidFormat = "(not an imported texture)";
                        }

                        info.flagged = info.androidMaxSize > flagThreshold;
                        result.Add(info);
                    }
                }
            }

            return result.OrderByDescending(t => t.runtimeBytes).ToList();
        }

        /// <summary>Sets a texture's Android max size and ASTC format so it stays small on Quest.</summary>
        public static bool SetAndroidMaxSize(string assetPath, int maxSize,
            TextureImporterFormat format = TextureImporterFormat.ASTC_6x6)
        {
            if (!(AssetImporter.GetAtPath(assetPath) is TextureImporter imp)) return false;

            TextureImporterPlatformSettings ps = imp.GetPlatformTextureSettings("Android");
            ps.overridden = true;
            ps.maxTextureSize = maxSize;
            ps.format = format;
            imp.SetPlatformTextureSettings(ps);
            imp.SaveAndReimport();
            return true;
        }

        /// <summary>Shrinks every flagged texture for Android and returns how many changed.</summary>
        public static int CompressFlagged(IEnumerable<TextureInfo> infos, int maxSize = AndroidMaxRecommended)
        {
            int n = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (TextureInfo info in infos)
                {
                    if (!info.flagged || string.IsNullOrEmpty(info.path)) continue;
                    if (SetAndroidMaxSize(info.path, maxSize)) n++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh();
            }
            return n;
        }

        // Colliders

        public struct ColliderInfo
        {
            public MeshCollider collider;
            public string name;
            public int triangles;
            public bool convex;
            public bool flagged;
            public string issue;
        }

        /// <summary>Returns every mesh collider in the open scene, heaviest first, with any problem noted.</summary>
        public static List<ColliderInfo> AuditColliders(int concaveWarn = ConcaveTriWarn)
        {
            var result = new List<ColliderInfo>();

            foreach (MeshCollider mc in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mc.sharedMesh == null) continue;

                int tris = mc.sharedMesh.triangles.Length / 3;
                bool flag = false;
                string issue = null;

                if (!mc.convex && tris > concaveWarn)
                {
                    flag = true;
                    issue = $"concave and heavy ({tris} tris), slow on Quest";
                }
                else if (mc.convex && tris > 255)
                {
                    flag = true;
                    issue = "convex over 255 tris (Unity simplifies it, split it instead)";
                }

                result.Add(new ColliderInfo
                {
                    collider = mc,
                    name = mc.name,
                    triangles = tris,
                    convex = mc.convex,
                    flagged = flag,
                    issue = issue,
                });
            }

            return result.OrderByDescending(c => c.triangles).ToList();
        }

        /// <summary>Makes a mesh collider convex. Hollow shapes like rooms become solid.</summary>
        public static void SetConvex(MeshCollider mc, bool convex)
        {
            if (mc == null) return;
            Undo.RecordObject(mc, convex ? "Convexify Collider" : "Make Collider Concave");
            mc.convex = convex;
            EditorUtility.SetDirty(mc);
        }

        public static int TotalColliderTriangles(IEnumerable<ColliderInfo> infos) => infos.Sum(c => c.triangles);

        // NavMesh and scene

        /// <summary>True if the open scene has a baked NavMesh, which enemies need to move.</summary>
        public static bool HasBakedNavMesh(out int triangleCount)
        {
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            triangleCount = tri.indices != null ? tri.indices.Length / 3 : 0;
            return triangleCount > 0;
        }

        public struct SceneCheck
        {
            public string label;
            public bool ok;
            public string detail;
        }

        /// <summary>Checks the SceneController, NavMesh and post-processing, which can break a map at load.</summary>
        public static List<SceneCheck> CheckScene()
        {
            var checks = new List<SceneCheck>();

            var sc = Object.FindObjectsByType<SceneController>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            checks.Add(new SceneCheck { label = "SceneController present", ok = sc != null, detail = sc != null ? "" : "Run 'Setup Current Scene' on the Scene Setup step." });

            if (sc != null)
            {
                checks.Add(Ref("Player start point", sc.playerStartPoint));
                checks.Add(Ref("Enemy spawnpoints holder", sc.enemySpawnpointsHolder));
            }

            // Humanoid is required. The other types are optional since a small map may have no room for big enemies.
            bool humanoid = DemiModMapNavMesh.HasBaked(0);
            bool legacy = !humanoid && HasBakedNavMesh(out int _);
            var baked = new List<string>();
            var missing = new List<string>();
            foreach (DemiModMapNavMesh.AgentKind kind in DemiModMapNavMesh.AgentKinds)
            {
                if (kind.required)
                {
                    continue;
                }
                if (DemiModMapNavMesh.HasBaked(kind.agentTypeId))
                {
                    baked.Add(kind.name);
                }
                else
                {
                    missing.Add(kind.name + " (" + kind.usedBy + ")");
                }
            }
            string bigNote = (baked.Count > 0 ? string.Join(", ", baked) + " baked. " : "") +
                             (missing.Count > 0 ? "No NavMesh for " + string.Join(", ", missing) + ": they cannot walk here (fine if the map is too small for them)." : "");
            bigNote = bigNote.TrimEnd();
            checks.Add(new SceneCheck
            {
                label = "Baked NavMesh",
                ok = humanoid || legacy,
                detail = humanoid
                    ? "Humanoid baked. " + bigNote
                    : legacy
                        ? "Old-style NavMesh only (Humanoid only). Bake again to switch to NavMesh surfaces. " + bigNote
                        : "No NavMesh baked, so enemies can't move around the map. Bake it below.",
            });

            List<string> unsupported = DemiModPostProcessingSupport.FindUnsupported();
            checks.Add(new SceneCheck
            {
                label = "Post-processing",
                ok = unsupported.Count == 0,
                detail = unsupported.Count == 0
                    ? "All Volume overrides are supported."
                    : "The game will switch these off when the map loads: " + string.Join(", ", unsupported) + ". " +
                      DemiModPostProcessingSupport.SupportedText,
            });

            // Occlusion culling only matters when the map has static geometry.
            bool hasStatic = DemiModOcclusionTagger.HasStaticGeometry();
            bool hasOcclusion = DemiModOcclusionTagger.HasOcclusionData();
            checks.Add(new SceneCheck
            {
                label = "Occlusion culling",
                ok = !hasStatic || hasOcclusion,
                detail = hasOcclusion
                    ? "Baked."
                    : hasStatic
                        ? "Not baked. The game will draw everything behind walls too, which costs frame rate on Quest. Press Bake All (or Bake Occlusion Culling) on the Scene Setup step."
                        : "Nothing in the map is Static, so there is nothing to bake.",
            });

            return checks;
        }

        /// <summary>Bakes a NavMesh surface for every ground enemy size.</summary>
        public static void BakeNavMesh() => DemiModMapNavMesh.BakeAll();

        // Helpers

        static SceneCheck Ref(string label, Object value) =>
            new SceneCheck { label = label, ok = value != null, detail = value != null ? value.name : "not assigned" };

        static IEnumerable<Renderer> SceneRenderers() =>
            Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                  .Where(r => r is MeshRenderer || r is SkinnedMeshRenderer);

        static IEnumerable<Texture> TexturesOf(Material mat)
        {
            Shader shader = mat.shader;
            if (shader == null) yield break;

            int count = ShaderUtil.GetPropertyCount(shader);
            for (int i = 0; i < count; i++)
            {
                if (ShaderUtil.GetPropertyType(shader, i) != ShaderUtil.ShaderPropertyType.TexEnv) continue;
                string prop = ShaderUtil.GetPropertyName(shader, i);
                Texture tex = mat.GetTexture(prop);
                if (tex != null) yield return tex;
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024 * 1024) return $"{bytes / (1024f * 1024f):F1} MB";
            if (bytes >= 1024) return $"{bytes / 1024f:F0} KB";
            return $"{bytes} B";
        }
    }
}
#endif
