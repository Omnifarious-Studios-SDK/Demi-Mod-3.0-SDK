#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Reads the body outline at the belt line and wrists so holsters and the watch sit on the body, not inside it.
    /// </summary>
    public static class DemiModBodyRings
    {
        /// <summary>Half the slice height at the belt line, in meters. Must match the game.</summary>
        public const float WaistHalfHeight = 0.035f;

        /// <summary>Half the slice height at the wrist, in meters. Must match the game.</summary>
        public const float WristHalfHeight = 0.02f;

        const string TightestPref = "DemiMod.BodyRings.Tightest";

        /// <summary>
        /// Use the body under loose clothing instead of the clothes. Off by default since belts and watches sit on clothes.
        /// </summary>
        public static bool TightestLayer
        {
            get => EditorPrefs.GetBool(TightestPref, false);
            set => EditorPrefs.SetBool(TightestPref, value);
        }

        /// <summary>Torso and leg bones only, so arms and the head never count toward the waist.</summary>
        public static HashSet<Transform> TorsoSet(Animator anim)
        {
            var set = new HashSet<Transform>();
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) return set;
            set = DemiModAvatarMarkers.BoneAndDescendants(hips);
            foreach (HumanBodyBones b in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
                         HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.Head })
            {
                Transform t = anim.GetBoneTransform(b);
                if (t == null) continue;
                foreach (Transform d in t.GetComponentsInChildren<Transform>(true)) set.Remove(d);
            }
            return set;
        }

        /// <summary>
        /// Center of the belt line: the Hips bone, or a point above the thighs when Hips sits far below them. Matches the game.
        /// </summary>
        public static Vector3 PelvisPoint(Animator anim)
        {
            Transform hips = anim != null ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform l = anim != null ? anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg) : null;
            Transform r = anim != null ? anim.GetBoneTransform(HumanBodyBones.RightUpperLeg) : null;
            if (hips == null) return anim != null ? anim.transform.position : Vector3.zero;
            if (l == null || r == null) return hips.position;
            Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
            Vector3 up = chest != null ? (chest.position - hips.position).normalized : Vector3.up;
            if (up.sqrMagnitude < 0.5f || Vector3.Dot(up, anim.transform.up) < 0.5f) up = anim.transform.up;
            Vector3 thighs = (l.position + r.position) * 0.5f;
            float legSpan = Vector3.Distance(l.position, r.position);
            if (Vector3.Dot(thighs - hips.position, up) <= Mathf.Max(0.12f, legSpan)) return hips.position;
            return thighs + up * (legSpan * 0.4f);
        }

        static bool[] Mask(DemiModAvatarMarkers.SkinSample skin, HashSet<Transform> set)
        {
            var m = new bool[skin.Verts.Count];
            for (int i = 0; i < m.Length; i++) m[i] = skin.Bone[i] != null && set.Contains(skin.Bone[i]);
            return m;
        }

        static float ShoulderSpan(Animator anim)
        {
            Transform l = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform r = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            return l != null && r != null ? Mathf.Max(0.2f, Vector3.Distance(l.position, r.position)) : 0.4f;
        }

        /// <summary>
        /// Reads the waist outline at the belt anchor's height, centers the anchor on it, and updates width and depth.
        /// </summary>
        public static BodyRingSlicer.Result MeasureWaist(ModBeltData belt, Animator anim, DemiModAvatarMarkers.SkinSample skin = null)
        {
            if (belt == null || belt.beltCenter == null || anim == null) return null;
            if (skin == null) skin = DemiModAvatarMarkers.SkinSample.Build(anim.transform);
            if (skin.IsEmpty) return null;

            Transform c = belt.beltCenter;
            var settings = new BodyRingSlicer.Settings
            {
                bins = 32, halfHeight = WaistHalfHeight, maxRadius = ShoulderSpan(anim) * 0.9f, layerGap = 0.035f,
                tightestLayer = TightestLayer, convex = false
            };
            BodyRingSlicer.Result res = BodyRingSlicer.Slice(skin.Verts, Mask(skin, TorsoSet(anim)), skin.Tris,
                c.position, c.up, c.forward, settings);
            if (res == null || !res.ok)
            {
                Debug.LogWarning("[DemiModBelt] Could not measure the waist ring: " + (res != null ? res.error : "no result") +
                                 ". The game falls back to the belt width and depth.");
                belt.waistRing = null;
                EditorUtility.SetDirty(belt);
                return res;
            }

            Undo.RecordObject(c, "Measure Waist Ring");
            Undo.RecordObject(belt, "Measure Waist Ring");
            c.position = res.centre;
            belt.waistRing = ToLocal(res.radii, c);
            belt.beltWidth = res.width;
            belt.beltDepth = res.depth;
            EditorUtility.SetDirty(belt);
            return res;
        }

        /// <summary>Reads the arm outline at one anchor and stores it on that point.</summary>
        public static BodyRingSlicer.Result MeasureArmPoint(ModWristData.ArmPoint point, Animator anim, bool left,
            DemiModAvatarMarkers.SkinSample skin)
        {
            if (point == null || point.anchor == null || anim == null || skin == null || skin.IsEmpty) return null;
            Transform lower = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (lower == null || hand == null) return null;

            float len = Vector3.Distance(lower.position, hand.position);
            Transform a = point.anchor;
            Vector3 axis = a.forward;
            bool[] mask = Mask(skin, DemiModAvatarMarkers.ArmSet(lower, hand));
            // Skip anything past the wrist, since the palm is wider.
            for (int i = 0; i < mask.Length; i++)
            {
                if (mask[i] && Vector3.Dot(skin.Verts[i] - hand.position, axis) > 0f) mask[i] = false;
            }
            var settings = new BodyRingSlicer.Settings
            {
                bins = 24, halfHeight = Mathf.Min(WristHalfHeight, len * 0.1f), maxRadius = len * 0.45f, layerGap = 0f,
                tightestLayer = TightestLayer
            };
            if (TightestLayer) settings.layerGap = 0.012f;
            BodyRingSlicer.Result res = BodyRingSlicer.Slice(skin.Verts, mask, skin.Tris, a.position, axis, a.up, settings);
            if (res == null || !res.ok) return res;

            a.position = res.centre;
            point.ring = ToLocal(res.radii, a);
            return res;
        }

        static float[] ToLocal(float[] radii, Transform frame)
        {
            float s = Mathf.Max(1e-6f, Mathf.Abs(frame.lossyScale.x));
            var local = new float[radii.Length];
            for (int i = 0; i < radii.Length; i++) local[i] = radii[i] / s;
            return local;
        }

        /// <summary>Meters per local unit of a ring's frame.</summary>
        public static float Scale(Transform frame) => frame != null ? Mathf.Abs(frame.lossyScale.x) : 1f;

        /// <summary>One line describing a ring's width, depth and circumference.</summary>
        public static string Describe(float[] localRing, Transform frame)
        {
            if (localRing == null || localRing.Length < 8 || frame == null) return "not measured";
            float s = Scale(frame);
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, circ = 0f;
            Vector2 prev = BodyRingSlicer.Point(localRing, localRing.Length - 1) * s;
            for (int k = 0; k < localRing.Length; k++)
            {
                Vector2 p = BodyRingSlicer.Point(localRing, k) * s;
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                circ += Vector2.Distance(prev, p);
                prev = p;
            }
            return $"{localRing.Length} samples, across {(maxY - minY) * 100f:F1} cm, front-back {(maxX - minX) * 100f:F1} cm, " +
                   $"around {circ * 100f:F1} cm";
        }
    }
}
#endif
