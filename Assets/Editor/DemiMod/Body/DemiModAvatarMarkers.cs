#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Places an avatar's markers (fingertips, palms, web origins, eyes) on its skinned mesh instead of from bone offsets.
    /// </summary>
    // Each vertex remembers the bone that carries most of its weight, so a query can pick one body part out of a combined mesh.
    public static class DemiModAvatarMarkers
    {
        /// <summary>A baked copy of an avatar's skin: world vertices, their main bone, and triangles.</summary>
        public sealed class SkinSample
        {
            public readonly List<Vector3> Verts = new List<Vector3>();
            public readonly List<Transform> Bone = new List<Transform>();
            public readonly List<int> Tris = new List<int>();

            public bool IsEmpty => Verts.Count == 0 || Tris.Count == 0;

            /// <summary>
            /// Bakes every enabled SkinnedMeshRenderer under <paramref name="root"/>. Disabled ones are usually alternate outfits.
            /// </summary>
            public static SkinSample Build(Transform root)
            {
                var s = new SkinSample();
                if (root == null) return s;

                foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                {
                    if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;

                    Mesh shared = smr.sharedMesh;
                    BoneWeight[] weights = shared.boneWeights;
                    Transform[] bones = smr.bones;

                    var baked = new Mesh();
                    try
                    {
                        // Bake with scale so rigs imported at 0.01 or 100 still land in world space.
                        smr.BakeMesh(baked, true);
                        Vector3[] v = baked.vertices;
                        if (v.Length == 0) continue;

                        Matrix4x4 l2w = smr.transform.localToWorldMatrix;
                        int baseIndex = s.Verts.Count;
                        for (int i = 0; i < v.Length; i++)
                        {
                            s.Verts.Add(l2w.MultiplyPoint3x4(v[i]));
                            s.Bone.Add(DominantBone(weights, bones, i, smr.rootBone != null ? smr.rootBone : smr.transform));
                        }

                        int[] tris = baked.triangles;
                        for (int i = 0; i < tris.Length; i++)
                        {
                            s.Tris.Add(baseIndex + tris[i]);
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(baked);
                    }
                }

                return s;
            }

            static Transform DominantBone(BoneWeight[] weights, Transform[] bones, int i, Transform fallback)
            {
                if (weights == null || i >= weights.Length || bones == null || bones.Length == 0)
                {
                    return fallback;
                }

                BoneWeight w = weights[i];
                int best = w.boneIndex0;
                float bestW = w.weight0;
                if (w.weight1 > bestW) { best = w.boneIndex1; bestW = w.weight1; }
                if (w.weight2 > bestW) { best = w.boneIndex2; bestW = w.weight2; }
                if (w.weight3 > bestW) { best = w.boneIndex3; }

                return best >= 0 && best < bones.Length && bones[best] != null ? bones[best] : fallback;
            }
        }

        // Finger tips

        /// <summary>
        /// The end of a finger's last segment, on the skin. Falls back to the farthest vertex or a bone guess when there is no skin.
        /// </summary>
        public static Vector3 FingerTip(SkinSample skin, Transform distal)
        {
            if (distal == null) return Vector3.zero;

            Vector3 dir = FingerDirection(distal);
            Vector3 extrapolated = distal.position + dir * (FingerSegmentLength(distal) * 0.75f);
            if (skin == null || skin.IsEmpty || dir.sqrMagnitude < 1e-12f) return extrapolated;
            dir.Normalize();

            HashSet<Transform> set = BoneAndDescendants(distal);
            List<int> verts = VertsOf(skin, set);

            // Some rigs give the fingertip skin to the middle segment, so include the parent too.
            if (verts.Count < 6 && distal.parent != null)
            {
                set.Add(distal.parent);
                verts = VertsOf(skin, set);
                verts.RemoveAll(i => Vector3.Dot(skin.Verts[i] - distal.position, dir) < 0f);
            }
            if (verts.Count < 4) return extrapolated;

            float maxP = float.MinValue;
            int extreme = -1;
            foreach (int i in verts)
            {
                float p = Vector3.Dot(skin.Verts[i] - distal.position, dir);
                if (p > maxP) { maxP = p; extreme = i; }
            }
            if (maxP <= 1e-5f) return extrapolated;

            Vector3 nearCentre = SlabCentroid(skin, verts, distal.position, dir, 0f, maxP * 0.35f, distal.position);
            Vector3 farCentre = SlabCentroid(skin, verts, distal.position, dir, maxP * 0.55f, maxP * 0.85f, nearCentre + dir * (maxP * 0.7f));
            Vector3 axis = farCentre - nearCentre;
            axis = axis.sqrMagnitude > 1e-10f && Vector3.Angle(axis, dir) < 40f ? axis.normalized : dir;

            Vector3 origin = farCentre + axis * (maxP * 2f + 0.02f);
            if (Raycast(skin, set, origin, -axis, out Vector3 hit, out _))
            {
                return hit;
            }

            return skin.Verts[extreme];
        }

        /// <summary>The direction a finger's last segment points.</summary>
        public static Vector3 FingerDirection(Transform distal)
        {
            if (distal == null) return Vector3.zero;

            Transform tipBone = TipBone(distal);
            if (tipBone != null && (tipBone.position - distal.position).sqrMagnitude > 1e-10f)
            {
                return (tipBone.position - distal.position).normalized;
            }

            if (distal.parent != null && (distal.position - distal.parent.position).sqrMagnitude > 1e-10f)
            {
                return (distal.position - distal.parent.position).normalized;
            }

            return Vector3.zero;
        }

        /// <summary>Length of the finger's last segment.</summary>
        static float FingerSegmentLength(Transform distal)
        {
            Transform tipBone = TipBone(distal);
            if (tipBone != null) return Vector3.Distance(tipBone.position, distal.position) / 0.75f;
            return distal.parent != null ? Vector3.Distance(distal.position, distal.parent.position) : 0.02f;
        }

        /// <summary>The rig's own fingertip bone under the last joint, ignoring SDK markers.</summary>
        public static Transform TipBone(Transform distal)
        {
            if (distal == null) return null;
            foreach (Transform child in distal)
            {
                if (IsMarker(child)) continue;
                return child;
            }
            return null;
        }

        /// <summary>Objects the SDK adds under bones, which are never rig bones.</summary>
        public static bool IsMarker(Transform t)
        {
            if (t == null) return false;
            if (t.GetComponent<Renderer>() != null && t.GetComponent<SkinnedMeshRenderer>() == null) return true;
            string n = t.name;
            return n == "FingerTip" || n.Contains("Spawnpoints Prefab") || n.Contains("Webline Origin")
                   || n.Contains("Web Position") || n.Contains("Eyes Debug") || n == "Avatar Eyes"
                   || n == "Belt Anchor";
        }

        // Palm

        /// <summary>
        /// The palm marker frame: forward out of the palm, up toward the thumb, placed on the middle of the palm.
        /// </summary>
        // Keep the rotation as is. The baked hand IK rotation depends on it.
        public static bool PalmFrame(SkinSample skin, Animator anim, bool left, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (anim == null) return false;

            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform index = anim.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform middle = anim.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Transform ring = anim.GetBoneTransform(left ? HumanBodyBones.LeftRingProximal : HumanBodyBones.RightRingProximal);
            Transform little = anim.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (hand == null || index == null || middle == null) return false;

            Vector3 toIndex = index.position - hand.position;
            Vector3 toMiddle = middle.position - hand.position;
            Vector3 forward = left ? Vector3.Cross(toIndex, toMiddle) : Vector3.Cross(toMiddle, toIndex);
            Vector3 up = left ? Vector3.Cross(toMiddle, forward) : Vector3.Cross(forward, toMiddle);
            if (forward.sqrMagnitude < 1e-12f || up.sqrMagnitude < 1e-12f) return false;
            rotation = Quaternion.LookRotation(forward, up);
            forward.Normalize();

            Vector3 knuckles = index.position + middle.position;
            int k = 2;
            if (ring != null) { knuckles += ring.position; k++; }
            if (little != null) { knuckles += little.position; k++; }
            knuckles /= k;

            Vector3 centre = Vector3.Lerp(hand.position, knuckles, 0.5f);
            float palmLength = Vector3.Distance(hand.position, knuckles);
            position = centre + forward * (palmLength * 0.33f);

            if (skin == null || skin.IsEmpty) return true;

            var set = new HashSet<Transform> { hand };
            Vector3 origin = centre + forward * (palmLength * 2f);
            if (Raycast(skin, set, origin, -forward, out Vector3 hit, out _))
            {
                position = hit;
            }
            return true;
        }

        // Wrist / forearm

        /// <summary>
        /// Center and average radius of the forearm at <paramref name="t"/>, from 0 at the elbow to 1 at the wrist.
        /// </summary>
        // Only forearm and hand skin before the wrist counts, so the palm or a hand by the hip can't widen it.
        public static bool ArmSection(SkinSample skin, Animator anim, bool left, float t, out Vector3 centre, out float radius, out Vector3 axis)
        {
            centre = Vector3.zero;
            radius = 0f;
            axis = Vector3.forward;
            if (anim == null) return false;

            Transform lower = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (lower == null || hand == null) return false;

            axis = hand.position - lower.position;
            float length = axis.magnitude;
            if (length < 1e-4f) return false;
            axis /= length;

            Vector3 point = lower.position + axis * (length * t);
            centre = point;
            if (skin == null || skin.IsEmpty) return false;

            HashSet<Transform> set = ArmSet(lower, hand);
            float maxPerp = length * 0.5f;
            float wristAlong = Vector3.Dot(hand.position - point, axis);

            // Low-poly arms have few vertices here, so widen the slice until there are enough.
            var near = new List<int>();
            Vector3 sum = Vector3.zero;
            for (float band = length * 0.06f; band <= length * 0.3f && near.Count < 8; band *= 1.5f)
            {
                near.Clear();
                sum = Vector3.zero;
                for (int i = 0; i < skin.Verts.Count; i++)
                {
                    if (!set.Contains(skin.Bone[i])) continue;
                    Vector3 d = skin.Verts[i] - point;
                    float along = Vector3.Dot(d, axis);
                    if (Mathf.Abs(along) > band || along > wristAlong) continue;
                    if ((d - axis * along).magnitude > maxPerp) continue;
                    near.Add(i);
                    sum += skin.Verts[i] - axis * along;
                }
            }
            if (near.Count < 4) return false;

            centre = sum / near.Count;
            float total = 0f;
            foreach (int i in near)
            {
                Vector3 d = skin.Verts[i] - centre;
                total += (d - axis * Vector3.Dot(d, axis)).magnitude;
            }
            radius = total / near.Count;
            return true;
        }

        /// <summary>
        /// The web shooter point on the palm side of the wrist. Returns false when the mesh doesn't cover the wrist.
        /// </summary>
        public static bool WristSurface(SkinSample skin, Animator anim, bool left, Vector3 palmNormal, float backFromWrist, out Vector3 point)
        {
            point = Vector3.zero;
            if (anim == null || skin == null || skin.IsEmpty) return false;

            Transform lower = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (lower == null || hand == null) return false;

            float length = Vector3.Distance(lower.position, hand.position);
            if (length < 1e-4f) return false;
            float t = Mathf.Clamp01(1f - backFromWrist / length);

            if (!ArmSection(skin, anim, left, t, out Vector3 centre, out float radius, out Vector3 axis)) return false;

            Vector3 n = Vector3.ProjectOnPlane(palmNormal, axis);
            if (n.sqrMagnitude < 1e-10f) return false;
            n.Normalize();

            HashSet<Transform> set = ArmSet(lower, hand);
            Vector3 origin = centre + n * (Mathf.Max(radius, 0.01f) * 4f);
            if (!Raycast(skin, set, origin, -n, out point, out _)) return false;
            return true;
        }

        /// <summary>The forearm, its twist bones, and the hand, without fingers.</summary>
        public static HashSet<Transform> ArmSet(Transform lower, Transform hand)
        {
            var set = new HashSet<Transform> { lower, hand };
            foreach (Transform t in lower.GetComponentsInChildren<Transform>(true))
            {
                if (t == hand || t.IsChildOf(hand)) continue;
                set.Add(t);
            }
            // Twist bones are sometimes siblings of the forearm instead of children.
            if (lower.parent != null)
            {
                foreach (Transform sib in lower.parent)
                {
                    if (sib != lower && sib.name.ToLowerInvariant().Contains("twist")) set.Add(sib);
                }
            }
            return set;
        }

        // Eyes

        /// <summary>
        /// The point between the eyes. Uses eye bones if mapped, otherwise the head's skin and the nose bridge.
        /// </summary>
        public static Vector3 EyePosition(SkinSample skin, Animator anim, Transform head, Transform root)
        {
            if (anim != null && anim.avatar != null && anim.avatar.isHuman)
            {
                Transform le = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                Transform re = anim.GetBoneTransform(HumanBodyBones.RightEye);
                if (le != null && re != null) return (le.position + re.position) * 0.5f;
                if (le != null) return le.position;
                if (re != null) return re.position;
            }

            if (head == null) return Vector3.zero;
            Transform basis = root != null ? root : head;
            Vector3 up = basis.up;
            Vector3 fwd = basis.forward;

            if (skin == null || skin.IsEmpty) return head.position;

            HashSet<Transform> set = BoneAndDescendants(head);
            float crown = float.MinValue;
            int count = 0;
            for (int i = 0; i < skin.Verts.Count; i++)
            {
                if (!set.Contains(skin.Bone[i])) continue;
                float h = Vector3.Dot(skin.Verts[i] - head.position, up);
                if (h > crown) crown = h;
                count++;
            }
            if (count < 10 || crown <= 0.01f) return head.position;

            Vector3 eyeLevel = head.position + up * (crown * EyeHeightFraction);
            Vector3 origin = eyeLevel + fwd * (crown * 4f);
            if (Raycast(skin, set, origin, -fwd, out Vector3 face, out _))
            {
                return face - fwd * (crown * EyeDepthFraction);
            }

            return eyeLevel + fwd * (crown * 0.25f);
        }

        /// <summary>Eye height as a fraction of the distance from the head joint to the crown.</summary>
        public const float EyeHeightFraction = 0.42f;

        /// <summary>How far the eyes sit behind the nose bridge, as a fraction of the head height.</summary>
        public const float EyeDepthFraction = 0.143f;

        // Belt

        /// <summary>
        /// Width, depth and center of the torso and upper legs at hip height. Arms are left out.
        /// </summary>
        public static bool BeltSection(SkinSample skin, Animator anim, Vector3 right, Vector3 fwd, float band,
            out Vector3 centre, out float width, out float depth, out int sampled)
        {
            centre = Vector3.zero;
            width = depth = 0f;
            sampled = 0;
            if (anim == null || skin == null || skin.IsEmpty) return false;

            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            if (hips == null) return false;

            HashSet<Transform> set = BoneAndDescendants(hips);
            foreach (HumanBodyBones arm in new[] { HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
                         HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.Head })
            {
                Transform t = anim.GetBoneTransform(arm);
                if (t == null) continue;
                foreach (Transform d in t.GetComponentsInChildren<Transform>(true)) set.Remove(d);
            }

            Vector3 hipsPos = DemiModBodyRings.PelvisPoint(anim);
            Vector3 up = Vector3.Cross(fwd, right).normalized;
            float minR = float.MaxValue, maxR = float.MinValue, minF = float.MaxValue, maxF = float.MinValue;
            for (int i = 0; i < skin.Verts.Count; i++)
            {
                if (!set.Contains(skin.Bone[i])) continue;
                Vector3 d = skin.Verts[i] - hipsPos;
                if (Mathf.Abs(Vector3.Dot(d, up)) > band) continue;
                float r = Vector3.Dot(d, right);
                float f = Vector3.Dot(d, fwd);
                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (f < minF) minF = f;
                if (f > maxF) maxF = f;
                sampled++;
            }
            if (sampled <= 8) return false;

            width = maxR - minR;
            depth = maxF - minF;
            centre = hipsPos + right * ((minR + maxR) * 0.5f) + fwd * ((minF + maxF) * 0.5f);
            return true;
        }

        // Placing the PlayerAvatar markers

        /// <summary>Places a palm marker on the palm surface.</summary>
        public static bool PlacePalm(Transform palm, SkinSample skin, Animator anim, bool left)
        {
            if (palm == null || !PalmFrame(skin, anim, left, out Vector3 position, out Quaternion rotation)) return false;
            palm.SetPositionAndRotation(position, rotation);
            return true;
        }

        /// <summary>
        /// Places a web origin on the palm side of the wrist, pointing toward the fingers with up out of the palm.
        /// </summary>
        public static bool PlaceWebOrigin(Transform origin, SkinSample skin, Animator anim, bool left, float fallbackRadius)
        {
            if (origin == null || anim == null) return false;

            Transform hand = anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform lower = anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            Transform mid = anim.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            if (hand == null || mid == null) return false;
            if (!PalmFrame(null, anim, left, out _, out Quaternion palmRotation)) return false;

            Vector3 palmNormal = palmRotation * Vector3.forward;
            Vector3 handToMiddle = (mid.position - hand.position).normalized;
            Vector3 forearmDir = lower != null ? (hand.position - lower.position).normalized : handToMiddle;

            float radius = fallbackRadius;
            if (ArmSection(skin, anim, left, 0.92f, out _, out float measured, out _) && measured > 0.005f)
            {
                radius = measured;
            }

            float back = radius * 0.6f;
            if (!WristSurface(skin, anim, left, palmNormal, back, out Vector3 surface))
            {
                surface = hand.position - forearmDir * back + palmNormal * radius;
            }

            origin.SetPositionAndRotation(surface, Quaternion.LookRotation(handToMiddle, palmNormal));
            return true;
        }

        /// <summary>
        /// Places the points where a held web line enters and leaves the fist, found by briefly curling the hand into a fist.
        /// </summary>
        public static bool PlaceWebGrabPoints(Transform upper, Transform lower, Animator anim, bool left)
        {
            if (anim == null || (upper == null && lower == null)) return false;
            if (!DemiMod.Pose.DemiModHandPoseBaker.ComputeGripLine(anim, left, out Vector3 centre, out Vector3 axis, out _))
            {
                return false;
            }

            Transform index = anim.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform little = anim.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (index == null || little == null) return false;

            float half = Mathf.Abs(Vector3.Dot(index.position - little.position, axis)) * 0.5f;
            float reach = half * 1.25f;
            if (upper != null) upper.position = centre + axis * reach;
            if (lower != null) lower.position = centre - axis * reach;
            return true;
        }

        /// <summary>Places a fingertip marker on the end of its finger.</summary>
        public static void PlaceFingerTip(Transform tip, SkinSample skin, Transform distal)
        {
            if (tip == null || distal == null) return;
            tip.position = FingerTip(skin, distal);
            Vector3 dir = FingerDirection(distal);
            if (dir.sqrMagnitude > 1e-10f) tip.rotation = Quaternion.LookRotation(dir, distal.up);
        }

        /// <summary>
        /// Re-places every existing marker from the mesh, overwriting manual edits. Returns how many were placed.
        /// </summary>
        public static int PlaceAll(PlayerAvatar avatar, Animator anim)
        {
            if (avatar == null || anim == null || anim.avatar == null || !anim.avatar.isHuman) return 0;

            SkinSample skin = SkinSample.Build(anim.transform);
            int placed = 0;

            if (PlacePalm(avatar.leftPalm, skin, anim, true)) placed++;
            if (PlacePalm(avatar.rightPalm, skin, anim, false)) placed++;

            float fallback = WristFallbackRadius(anim, true);
            if (PlaceWebOrigin(avatar.leftWeblineOriginPoint, skin, anim, true, fallback)) placed++;
            if (PlaceWebOrigin(avatar.rightWeblineOriginPoint, skin, anim, false, WristFallbackRadius(anim, false))) placed++;
            if (PlaceWebGrabPoints(avatar.leftWebGrabHandPositionUpper, avatar.leftWebGrabHandPositionLower, anim, true)) placed += 2;
            if (PlaceWebGrabPoints(avatar.rightWebGrabHandPositionUpper, avatar.rightWebGrabHandPositionLower, anim, false)) placed += 2;

            foreach ((Transform tip, Transform distal) in FingerTipPairs(avatar))
            {
                if (tip == null || distal == null) continue;
                PlaceFingerTip(tip, skin, distal);
                placed++;
            }

            if (DemiMod.EditorUI.DemiModExportGate.TryPlaceAvatarEyes(avatar)) placed++;
            if (DemiModBeltDetector.DetectBelt(anim) != null) placed++;
            if (DemiModWristDetector.DetectWrists(anim) != null) placed++;

            UnityEditor.EditorUtility.SetDirty(avatar);
            return placed;
        }

        /// <summary>The ten fingertip fields paired with their finger bones.</summary>
        public static IEnumerable<(Transform tip, Transform distal)> FingerTipPairs(PlayerAvatar a)
        {
            yield return (a.leftThumbTip, a.leftThumbEnd);
            yield return (a.leftIndexTip, a.leftIndexEnd);
            yield return (a.leftMiddleTip, a.leftMiddleEnd);
            yield return (a.leftRingTip, a.leftRingEnd);
            yield return (a.leftPinkyTip, a.leftPinkyEnd);
            yield return (a.rightThumbTip, a.rightThumbEnd);
            yield return (a.rightIndexTip, a.rightIndexEnd);
            yield return (a.rightMiddleTip, a.rightMiddleEnd);
            yield return (a.rightRingTip, a.rightRingEnd);
            yield return (a.rightPinkyTip, a.rightPinkyEnd);
        }

        /// <summary>A wrist radius guess from palm length, for when the skin can't be read.</summary>
        public static float WristFallbackRadius(Animator anim, bool left)
        {
            Transform hand = anim != null ? anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand) : null;
            Transform mid = anim != null ? anim.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) : null;
            if (hand == null || mid == null) return 0.03f;

            var wrist = anim.GetComponent<ModWristData>();
            if (wrist != null)
            {
                ModWristData.ArmPoint p = left ? wrist.leftWrist : wrist.rightWrist;
                if (p != null && p.radius > 0.005f) return p.radius;
            }
            return Mathf.Max(0.02f, Vector3.Distance(hand.position, mid.position) * 0.42f);
        }

        // Shared geometry

        /// <summary>A bone and everything under it, minus the SDK's own markers.</summary>
        public static HashSet<Transform> BoneAndDescendants(Transform bone)
        {
            var set = new HashSet<Transform>();
            if (bone == null) return set;
            foreach (Transform t in bone.GetComponentsInChildren<Transform>(true))
            {
                if (t != bone && IsMarker(t)) continue;
                set.Add(t);
            }
            return set;
        }

        static List<int> VertsOf(SkinSample skin, HashSet<Transform> set)
        {
            var list = new List<int>();
            for (int i = 0; i < skin.Verts.Count; i++)
            {
                if (set.Contains(skin.Bone[i])) list.Add(i);
            }
            return list;
        }

        static Vector3 SlabCentroid(SkinSample skin, List<int> verts, Vector3 from, Vector3 dir, float lo, float hi, Vector3 fallback)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (int i in verts)
            {
                float p = Vector3.Dot(skin.Verts[i] - from, dir);
                if (p < lo || p > hi) continue;
                sum += skin.Verts[i];
                n++;
            }
            return n >= 3 ? sum / n : fallback;
        }

        /// <summary>
        /// First hit of a ray against skin triangles carried by bones in <paramref name="set"/>, or all triangles if null.
        /// </summary>
        public static bool Raycast(SkinSample skin, HashSet<Transform> set, Vector3 origin, Vector3 dir, out Vector3 hit, out float distance)
        {
            hit = Vector3.zero;
            distance = float.MaxValue;
            if (skin == null || skin.IsEmpty) return false;

            dir.Normalize();
            List<Vector3> v = skin.Verts;
            List<int> tris = skin.Tris;
            bool found = false;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                if (set != null && !set.Contains(skin.Bone[a]) && !set.Contains(skin.Bone[b]) && !set.Contains(skin.Bone[c]))
                {
                    continue;
                }

                if (RayTriangle(origin, dir, v[a], v[b], v[c], out float t) && t < distance)
                {
                    distance = t;
                    found = true;
                }
            }

            if (found) hit = origin + dir * distance;
            return found;
        }

        /// <summary>Distance from a point to the nearest skin triangle.</summary>
        public static float DistanceToSurface(SkinSample skin, Vector3 p, HashSet<Transform> set = null)
        {
            if (skin == null || skin.IsEmpty) return float.NaN;

            float best = float.MaxValue;
            List<Vector3> v = skin.Verts;
            List<int> tris = skin.Tris;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                if (set != null && !set.Contains(skin.Bone[a]) && !set.Contains(skin.Bone[b]) && !set.Contains(skin.Bone[c]))
                {
                    continue;
                }

                float d = (ClosestPointOnTriangle(p, v[a], v[b], v[c]) - p).sqrMagnitude;
                if (d < best) best = d;
            }
            return best == float.MaxValue ? float.NaN : Mathf.Sqrt(best);
        }

        static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a;
            Vector3 p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(d, q) * inv;
            if (w < 0f || u + w > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 1e-6f;
        }

        /// <summary>Closest point on triangle abc to p.</summary>
        public static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;

            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));

            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
            {
                return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            }

            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        /// <summary>Distance from a point to the infinite line through <paramref name="a"/> along <paramref name="dir"/>.</summary>
        public static float DistanceToLine(Vector3 p, Vector3 a, Vector3 dir)
        {
            if (dir.sqrMagnitude < 1e-12f) return (p - a).magnitude;
            dir.Normalize();
            Vector3 d = p - a;
            return (d - dir * Vector3.Dot(d, dir)).magnitude;
        }
    }
}
#endif
