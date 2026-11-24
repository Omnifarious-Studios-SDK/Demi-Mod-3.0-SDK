#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Reads the forearm and wrist size on both arms and stores it on a <see cref="ModWristData"/> for wrist attachments.
    /// </summary>
    public static class DemiModWristDetector
    {
        public static ModWristData DetectWrists(Animator anim)
        {
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman)
            {
                Debug.LogError("[DemiModWrist] Wrist detection needs a Humanoid Animator.");
                return null;
            }

            Transform root = anim.transform;
            Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest)
                              ?? anim.GetBoneTransform(HumanBodyBones.Spine)
                              ?? anim.GetBoneTransform(HumanBodyBones.Hips);

            var skin = DemiModAvatarMarkers.SkinSample.Build(root);

            if (!root.TryGetComponent(out ModWristData data))
                data = root.gameObject.AddComponent<ModWristData>();

            MeasureArm(anim, true,  chest, skin, data.leftForearm,  data.leftWrist,  out float lLen);
            MeasureArm(anim, false, chest, skin, data.rightForearm, data.rightWrist, out float rLen);
            data.leftForearmLength = lLen;
            data.rightForearmLength = rLen;

            EditorUtility.SetDirty(root.gameObject);
            Debug.Log($"[DemiModWrist] L: forearm r={data.leftForearm.radius:F3} m, wrist r={data.leftWrist.radius:F3} m (len {lLen:F2}); " +
                      $"R: forearm r={data.rightForearm.radius:F3} m, wrist r={data.rightWrist.radius:F3} m (len {rLen:F2}). " +
                      $"Rings: L wrist {(data.leftWrist.HasRing ? "measured" : "not measured")}, R wrist {(data.rightWrist.HasRing ? "measured" : "not measured")}. " +
                      "Raise Watch Clearance on ModWristData if an attachment still clips.");
            return data;
        }

        static void MeasureArm(Animator anim, bool left, Transform chest, DemiModAvatarMarkers.SkinSample skin,
            ModWristData.ArmPoint forearm, ModWristData.ArmPoint wrist, out float length)
        {
            length = 0f;
            Transform lower = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (lower == null || hand == null) return;

            Vector3 axis = hand.position - lower.position;
            length = axis.magnitude;
            if (length < 1e-4f) return;
            axis /= length;

            // Use the center of the arm's skin at each point, since the bone often runs off center.
            Vector3 forearmPoint = lower.position + axis * (length * 0.5f);
            Vector3 wristPoint = lower.position + axis * (length * 0.92f);
            if (DemiModAvatarMarkers.ArmSection(skin, anim, left, 0.5f, out Vector3 fc, out float fr, out _) && fr > 0.005f)
            {
                forearmPoint = fc;
                forearm.radius = fr;
            }
            if (DemiModAvatarMarkers.ArmSection(skin, anim, left, 0.92f, out Vector3 wc, out float wr, out _) && wr > 0.005f)
            {
                wristPoint = wc;
                wrist.radius = wr;
            }

            // Outward points from the chest to the arm, the side a gauntlet sits on.
            Vector3 outward = chest != null ? Vector3.ProjectOnPlane(forearmPoint - chest.position, axis) : Vector3.up;
            if (outward.sqrMagnitude < 1e-5f) outward = Vector3.up;
            outward.Normalize();

            forearm.anchor = EnsureAnchor(lower, forearm.label, forearmPoint, axis, outward);
            wrist.anchor   = EnsureAnchor(hand,  wrist.label,   wristPoint,   axis, outward);

            // Store the outline at each point. If it can't be read, the game reads it at load.
            forearm.ring = null;
            wrist.ring = null;
            DemiModBodyRings.MeasureArmPoint(forearm, anim, left, skin);
            DemiModBodyRings.MeasureArmPoint(wrist, anim, left, skin);
        }

        static Transform EnsureAnchor(Transform parent, string name, Vector3 pos, Vector3 axis, Vector3 outward)
        {
            Transform t = parent.Find(name);
            if (!t)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            t.SetPositionAndRotation(pos, Quaternion.LookRotation(axis, outward));
            return t;
        }
    }
}
#endif
