#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// Hand setup helpers shared by the avatar and enemy exporters.
    /// </summary>
    // The last finger bone starts at the last knuckle, not the fingertip, so tips are placed on the
    // skinned mesh instead. You can move the markers afterward.
    public static class DemiModHandUtility
    {

        static readonly HumanBodyBones[] DistalBones =
        {
            HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftLittleDistal,
            HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftThumbDistal,
            HumanBodyBones.RightIndexDistal, HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightLittleDistal,
            HumanBodyBones.RightRingDistal, HumanBodyBones.RightThumbDistal,
        };

        /// <summary>
        /// World position of a finger's real tip on the skin. Pass <paramref name="skin"/> when placing several tips.
        /// </summary>
        public static Vector3 ComputeFingerTipPosition(Transform distal, DemiMod.Body.DemiModAvatarMarkers.SkinSample skin = null)
        {
            if (distal == null) return Vector3.zero;

            if (skin == null)
            {
                Animator anim = distal.GetComponentInParent<Animator>();
                skin = DemiMod.Body.DemiModAvatarMarkers.SkinSample.Build(anim != null ? anim.transform : distal.root);
            }

            return DemiMod.Body.DemiModAvatarMarkers.FingerTip(skin, distal);
        }

        /// <summary>
        /// Adds a fingertip marker to every finger, keeping any "FingerTip" marker that already exists.
        /// </summary>
        public static List<Transform> CreateFingerTips(Animator anim)
        {
            var tips = new List<Transform>();
            if (anim == null) return tips;

            var skin = DemiMod.Body.DemiModAvatarMarkers.SkinSample.Build(anim.transform);
            foreach (HumanBodyBones bone in DistalBones)
            {
                Transform distal = anim.GetBoneTransform(bone);
                if (distal == null) continue;
                tips.Add(FindOrCreateTipMarker(distal, skin));
            }
            return tips;
        }

        /// <summary>
        /// Mirrors <paramref name="source"/> onto <paramref name="target"/> across the root's left/right axis, so only one hand needs setup.
        /// </summary>
        // Works best on symmetric T-pose or A-pose rigs.
        public static void MirrorTransform(Transform root, Transform source, Transform target)
        {
            if (root == null || source == null || target == null) return;

            Vector3 localPos = root.InverseTransformPoint(source.position);
            localPos.x = -localPos.x;
            target.position = root.TransformPoint(localPos);

            Quaternion localRot = Quaternion.Inverse(root.rotation) * source.rotation;
            target.rotation = root.rotation * new Quaternion(localRot.x, -localRot.y, -localRot.z, localRot.w);
        }

        static Transform FindOrCreateTipMarker(Transform distal, DemiMod.Body.DemiModAvatarMarkers.SkinSample skin)
        {
            Transform existing = distal.Find("FingerTip");
            if (existing != null) return existing; // keep a modder's placement

            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tip.name = "FingerTip";
            Collider col = tip.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            tip.transform.position = ComputeFingerTipPosition(distal, skin);
            tip.transform.SetParent(distal);
            tip.transform.localScale = Vector3.one * 0.02f;
            return tip.transform;
        }
    }
}
#endif
