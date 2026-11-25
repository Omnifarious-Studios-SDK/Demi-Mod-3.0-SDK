#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Sets the Occluder Static and Occludee Static flags a map needs before occlusion culling is baked.
    /// Bake All runs it first.
    ///
    /// Blockers (Occluder Static) are static, fully opaque, and at least <see cref="MinOccluderFace"/> meters in their
    /// two largest dimensions, like walls, floors, buildings and big rocks. Glass, transparent and cutout materials,
    /// foliage, and small or thin things are never blockers. A see-through blocker would hide things the player can
    /// see through it, and small ones hide almost nothing while making the baked data bigger.
    ///
    /// Every static mesh renderer is Occludee Static, blockers included. Moving objects need no flag.
    ///
    /// Objects that already have flags:
    /// - Exactly one of the two occlusion flags on, different from what the scan would pick: set by hand, left as is.
    ///   Occluder only makes a small or see-through object block. Occludee only stops a big wall from blocking.
    /// - Neither flag, or both: set by the rules above. The plain "Static" tick turns both on for everything.
    /// - Occlusion flags but no other static flag: set by hand, left as is, still counted.
    /// - Not static at all: never touched.
    /// </summary>
    public static class DemiModOcclusionTagger
    {
        /// <summary>A blocker's two largest dimensions must both be at least this many meters.</summary>
        public const float MinOccluderFace = 2f;

        const StaticEditorFlags Occluder = StaticEditorFlags.OccluderStatic;
        const StaticEditorFlags Occludee = StaticEditorFlags.OccludeeStatic;
        const StaticEditorFlags StaticMarks = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic;

        // Matched against whole words of the shader and material names, so "Street" is not a tree.
        static readonly string[] FoliageWords = { "foliage", "leaf", "leaves", "grass", "tree", "trees", "bush", "bushes", "plant", "plants", "speedtree", "vegetation", "ivy", "hedge", "fern" };

        public class Result
        {
            public readonly List<GameObject> blockers = new List<GameObject>();
            public readonly List<GameObject> hidden = new List<GameObject>();
            public readonly List<GameObject> skipped = new List<GameObject>();
            public readonly List<GameObject> byHand = new List<GameObject>();
            public int changed;
            public int skippedSeeThrough;
            public int skippedFoliage;
            public int skippedSmall;

            /// <summary>One plain line for the Map exporter.</summary>
            public string Summary
            {
                get
                {
                    string s = $"Occlusion: {blockers.Count:N0} blockers, {hidden.Count:N0} hidden-when-blocked, " +
                               $"{skipped.Count:N0} skipped (glass/foliage/small)";
                    if (byHand.Count > 0) s += $", {byHand.Count:N0} kept as you set them";
                    return s + ".";
                }
            }

            public override string ToString()
            {
                return Summary + $" Changed {changed:N0}; skipped {skippedSeeThrough:N0} see-through, {skippedFoliage:N0} foliage, " +
                       $"{skippedSmall:N0} small or thin.";
            }
        }

        /// <summary>The last scan, for the exporter's summary and Select buttons. Null until a scan has run.</summary>
        public static Result Last { get; private set; }

        /// <summary>
        /// Scans the open scenes and sets the occlusion flags. Returns false when nothing in the scene can block
        /// anything (no blocker after the scan), in which case there is no point baking.
        /// </summary>
        public static bool Apply(out Result result)
        {
            result = new Result();
            var seen = new HashSet<GameObject>();

            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                // Only mesh renderers can be baked. Particles, lines, trails and skinned meshes always move.
                if (!(r is MeshRenderer) || !r.enabled) continue;
                GameObject go = r.gameObject;
                if (!seen.Add(go)) continue;
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(go);
                if ((flags & StaticMarks) == 0)
                {
                    CountByHand(go, flags, result);
                    continue;
                }
                string why = WhyNotBlocker(r);
                StaticEditorFlags want = flags | Occludee;
                if (why == null) want |= Occluder;
                else want &= ~Occluder;
                if (want != flags && IsSetByHand(flags))
                {
                    CountByHand(go, flags, result);
                    continue;
                }
                Set(go, flags, want, result);

                if (why == null) result.blockers.Add(go);
                else
                {
                    result.skipped.Add(go);
                    if (why == "see-through") result.skippedSeeThrough++;
                    else if (why == "foliage") result.skippedFoliage++;
                    else result.skippedSmall++;
                }
                result.hidden.Add(go);
            }

            // Terrain is not a Renderer, but it is usually the biggest blocker a map has (hills hide valleys).
            foreach (Terrain t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                GameObject go = t.gameObject;
                if (!seen.Add(go)) continue;
                StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(go);
                if ((flags & StaticMarks) == 0 || IsSetByHand(flags))
                {
                    CountByHand(go, flags, result);
                    continue;
                }
                Set(go, flags, flags | Occluder | Occludee, result);
                result.blockers.Add(go);
                result.hidden.Add(go);
            }

            Last = result;
            return result.blockers.Count > 0;
        }

        /// <summary>True when exactly one of the two occlusion flags is on (likely set by hand).</summary>
        public static bool IsSetByHand(StaticEditorFlags flags)
        {
            bool occluder = (flags & Occluder) != 0;
            bool occludee = (flags & Occludee) != 0;
            return occluder != occludee;
        }

        /// <summary>Null when the renderer should block; otherwise "see-through", "foliage" or "small".</summary>
        public static string WhyNotBlocker(Renderer r)
        {
            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) return "see-through";
            foreach (Material m in mats)
            {
                if (m == null || IsSeeThrough(m)) return "see-through";
                if (IsFoliage(m)) return "foliage";
            }
            return IsLargeEnough(r.bounds.size) ? null : "small";
        }

        /// <summary>Both of the two largest dimensions are at least <see cref="MinOccluderFace"/>.</summary>
        public static bool IsLargeEnough(Vector3 size)
        {
            float a = size.x, b = size.y, c = size.z;
            float smallest = Mathf.Min(a, Mathf.Min(b, c));
            float middle = a + b + c - smallest - Mathf.Max(a, Mathf.Max(b, c));
            return middle >= MinOccluderFace;
        }

        /// <summary>Transparent or cut out (alpha clip).</summary>
        public static bool IsSeeThrough(Material m)
        {
            // 2450 is AlphaTest (cutout); 3000 and up is Transparent.
            if (m.renderQueue >= 2450) return true;
            if (m.IsKeywordEnabled("_ALPHATEST_ON") || m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) return true;
            if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f) return true;
            if (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > 0.5f) return true;
            string tag = m.GetTag("RenderType", false, "");
            return tag == "Transparent" || tag == "TransparentCutout" || tag == "TreeLeaf" || tag == "Grass";
        }

        /// <summary>A foliage-type shader or material (leaves and grass are full of gaps even when drawn opaque).</summary>
        public static bool IsFoliage(Material m)
        {
            string text = (m.shader != null ? m.shader.name : "") + " " + m.name;
            // Split camelCase words apart, then split on anything that is not a letter.
            text = System.Text.RegularExpressions.Regex.Replace(text, "([a-z])([A-Z])", "$1 $2").ToLowerInvariant();
            return System.Text.RegularExpressions.Regex.Split(text, "[^a-z]+").Any(w => FoliageWords.Contains(w));
        }

        /// <summary>Static mesh geometry exists in the open scene (so occlusion data is worth having).</summary>
        public static bool HasStaticGeometry()
        {
            return Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Any(r => (GameObjectUtility.GetStaticEditorFlags(r.gameObject) & (StaticMarks | Occluder | Occludee)) != 0);
        }

        /// <summary>Occlusion culling has been baked for the open scene.</summary>
        public static bool HasOcclusionData()
        {
            return StaticOcclusionCulling.umbraDataSize > 0;
        }

        public static void Select(List<GameObject> list)
        {
            Selection.objects = list.Where(g => g != null).Cast<Object>().ToArray();
            if (Selection.objects.Length > 0 && SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.FrameSelected();
        }

        static void CountByHand(GameObject go, StaticEditorFlags flags, Result result)
        {
            if ((flags & (Occluder | Occludee)) == 0) return;
            result.byHand.Add(go);
            if ((flags & Occluder) != 0) result.blockers.Add(go);
            if ((flags & Occludee) != 0) result.hidden.Add(go);
        }

        static void Set(GameObject go, StaticEditorFlags flags, StaticEditorFlags want, Result result)
        {
            if (want == flags) return;
            Undo.RecordObject(go, "Scan Occlusion");
            GameObjectUtility.SetStaticEditorFlags(go, want);
            EditorSceneManager.MarkSceneDirty(go.scene);
            result.changed++;
        }
    }
}
#endif
