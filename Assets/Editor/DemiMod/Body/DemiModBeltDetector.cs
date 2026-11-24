#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Finds the belt line on a humanoid, stores its size on a <see cref="ModBeltData"/>, and places holster anchors under the Hips.
    /// </summary>
    public static class DemiModBeltDetector
    {
        // Default holster slots: name, fraction of half width to the right, fraction of half depth forward.
        static readonly (string name, float rightFrac, float fwdFrac)[] SlotLayout =
        {
            ("Front Center", 0.0f,   1.0f),
            ("Front Right",  0.6f,   1.0f),
            ("Front Left",  -0.6f,   1.0f),
            ("Right Hip",    1.0f,   0.0f),
            ("Left Hip",    -1.0f,   0.0f),
            ("Back Right",   0.6f,  -1.0f),
            ("Back Center",  0.0f,  -1.0f),
            ("Back Left",   -0.6f,  -1.0f),
        };

        public static ModBeltData DetectBelt(Animator anim)
        {
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman)
            {
                Debug.LogError("[DemiModBelt] Belt detection needs a Humanoid Animator.");
                return null;
            }

            Transform root = anim.transform;
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) { Debug.LogError("[DemiModBelt] No Hips bone on the rig."); return null; }
            Transform lUpLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            Transform rUpLeg = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);

            // The belt sits level and faces the avatar's forward.
            Vector3 up = Vector3.up;
            Vector3 fwd = Vector3.ProjectOnPlane(root.forward, up);
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(up, fwd).normalized;

            // Belt line is the Hips bone, or the thigh joints when Hips sits at floor level.
            Vector3 hipsPos = DemiModBodyRings.PelvisPoint(anim);
            float height = EstimateHeight(root);
            float band = Mathf.Max(0.04f, height * 0.05f);

            // Hip width and depth from torso and leg skin only, so hands at the hips don't widen the belt.
            var skin = DemiModAvatarMarkers.SkinSample.Build(root);
            float width, depth;
            Vector3 beltCenter;
            if (DemiModAvatarMarkers.BeltSection(skin, anim, right, fwd, band, out beltCenter, out width, out depth, out int sampled))
            {
                beltCenter.y = hipsPos.y;
            }
            else
            {
                // No skinned mesh, so use the leg bone span.
                width = (lUpLeg && rUpLeg) ? Vector3.Distance(lUpLeg.position, rUpLeg.position) * 1.7f : height * 0.18f;
                depth = width * 0.7f;
                beltCenter = hipsPos;
                Debug.LogWarning("[DemiModBelt] No skinned mesh at hip height, so the leg bones were used. Adjust the belt if needed.");
            }

            Quaternion beltRot = Quaternion.LookRotation(fwd, up);

            // Parent to the Hips so the belt follows the pelvis.
            Transform belt = hips.Find("Belt Anchor");
            if (!belt)
            {
                belt = new GameObject("Belt Anchor").transform;
                belt.SetParent(hips, false);
            }
            belt.SetPositionAndRotation(beltCenter, beltRot);

            if (!root.TryGetComponent(out ModBeltData beltData))
                beltData = root.gameObject.AddComponent<ModBeltData>();
            beltData.beltCenter = belt;
            beltData.beltWidth = width;
            beltData.beltDepth = depth;
            beltData.beltHeight = beltCenter.y - root.position.y;

            // Read the outline at the belt line, which also refines width and depth.
            BodyRingSlicer.Result ring = DemiModBodyRings.MeasureWaist(beltData, anim, skin);
            if (ring != null && ring.ok)
            {
                width = beltData.beltWidth;
                depth = beltData.beltDepth;
            }

            // Reuse existing anchors so running detection again keeps your edits.
            beltData.slots = new List<ModBeltData.BeltSlot>(SlotLayout.Length);
            foreach (var (slotName, rf, ff) in SlotLayout)
                beltData.slots.Add(new ModBeltData.BeltSlot
                {
                    slotName = slotName, rightFrac = rf, forwardFrac = ff, anchor = belt.Find(slotName),
                });
            LayoutSlots(beltData);

            UnityEditor.EditorUtility.SetDirty(root.gameObject);
            Debug.Log($"[DemiModBelt] Belt detected: width {width:F3} m, depth {depth:F3} m, {beltData.slots.Count} slots " +
                      $"(sampled {sampled} hip verts), waist ring {(beltData.HasRing ? "measured" : "not measured")}. " +
                      "Change slot fractions on ModBeltData and press Apply Layout, or move them in the scene.");
            return beltData;
        }

        /// <summary>
        /// Places each slot anchor around the belt from its fractions and the belt size, creating any that are missing.
        /// </summary>
        public static void LayoutSlots(ModBeltData belt)
        {
            if (belt == null || belt.beltCenter == null || belt.slots == null) return;
            Transform c = belt.beltCenter;
            Vector3 right = c.right, fwd = c.forward, up = c.up;
            float hw = belt.beltWidth * 0.5f, hd = belt.beltDepth * 0.5f;

            foreach (var slot in belt.slots)
            {
                if (slot == null) continue;
                if (slot.anchor == null)
                {
                    slot.anchor = new GameObject(string.IsNullOrEmpty(slot.slotName) ? "Belt Slot" : slot.slotName).transform;
                    slot.anchor.SetParent(c, false);
                }
                else if (!string.IsNullOrEmpty(slot.slotName))
                {
                    slot.anchor.name = slot.slotName;
                }

                Vector3 pos = c.position + right * (slot.rightFrac * hw) + fwd * (slot.forwardFrac * hd);
                if (belt.HasRing)
                {
                    // Place it just outside the body outline, in the direction the fractions point.
                    float angle = Mathf.Atan2(slot.rightFrac * hw, slot.forwardFrac * hd);
                    if (Mathf.Abs(slot.rightFrac) < 1e-4f && Mathf.Abs(slot.forwardFrac) < 1e-4f) angle = 0f;
                    pos = belt.RingPoint(angle, belt.beltClearance);
                }
                Vector3 outward = Vector3.ProjectOnPlane(pos - c.position, up);
                if (outward.sqrMagnitude < 1e-5f) outward = fwd * (slot.forwardFrac >= 0f ? 1f : -1f);
                slot.anchor.SetPositionAndRotation(pos, Quaternion.LookRotation(outward.normalized, up));
            }
        }

        /// <summary>Rough body height from the renderer bounds, or 1.7 m if there are none.</summary>
        static float EstimateHeight(Transform root)
        {
            bool any = false;
            Bounds b = new Bounds();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!any) { b = smr.bounds; any = true; }
                else b.Encapsulate(smr.bounds);
            }
            if (!any)
                foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!any) { b = mr.bounds; any = true; }
                    else b.Encapsulate(mr.bounds);
                }
            return any ? Mathf.Max(0.5f, b.size.y) : 1.7f;
        }
    }
}
#endif
