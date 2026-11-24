#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// Bakes a universal hand pose onto any Humanoid avatar and reads it back as per-bone hand pose data.
    /// </summary>
    // Finger poses are set through Unity's muscle values, which work the same on any rig, so one
    // authored pose fits every avatar. Bones come out in Thumb, Index, Middle, Ring, Pinky order,
    // each as proximal, intermediate, distal.
    public static class DemiModHandPoseBaker
    {
        static Dictionary<string, int> _muscleIndex;

        static Dictionary<string, int> MuscleIndex
        {
            get
            {
                if (_muscleIndex == null)
                {
                    _muscleIndex = new Dictionary<string, int>();
                    string[] names = HumanTrait.MuscleName;
                    for (int i = 0; i < names.Length; i++)
                        _muscleIndex[names[i]] = i;
                }
                return _muscleIndex;
            }
        }

        /// <summary>
        /// Bakes the universal pose onto one hand and returns its bone data, or null if the animator is not humanoid.
        /// </summary>
        // The game builds every weapon grip from the mod's open hand and fist, so those two poses must bend
        // each joint as far as the game's base avatar does. These are the base avatar's bend angles.
        // Degrees, negative curls toward the palm. Rows: Index, Middle, Ring, Little. Columns: knuckle, middle joint.
        public static readonly float[,] GameOpenHandFlex = { { -14f, -1f }, { -7f, -1f }, { -2f, 6f }, { -6f, 2f } };
        public static readonly float[,] GameFistFlex = { { -92f, -114f }, { -93f, -101f }, { -95f, -99f }, { -95f, -71f } };

        public static HVRHandPoseData GenerateHandPoseData(Animator animator, DemiModUniversalHandPose pose, bool leftHand)
        {
            return GenerateHandPoseData(animator, pose, leftHand, null);
        }

        /// <param name="flexTargets">When set, the four fingers' knuckle and middle joints are solved to these bend
        /// angles (see <see cref="GameFistFlex"/>), the tip joint following the middle joint's muscle value.</param>
        public static HVRHandPoseData GenerateHandPoseData(Animator animator, DemiModUniversalHandPose pose, bool leftHand, float[,] flexTargets)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogError("[DemiModPose] Avatar must be a Humanoid Animator to bake hand poses.");
                return null;
            }

            // Snapshot every transform so the skeleton can be restored exactly. Writing the old HumanPose
            // back is not enough, because SetHumanPose re-seats the hips and ignores where the root stands.
            TransformSnapshot restore = TransformSnapshot.Take(animator.transform);

            var handler = new HumanPoseHandler(animator.avatar, animator.transform);
            var human = new HumanPose();
            handler.GetHumanPose(ref human);

            string side = leftHand ? "Left" : "Right";
            SetFingerMuscles(human.muscles, side, "Thumb", pose.thumb);
            SetFingerMuscles(human.muscles, side, "Index", pose.index);
            SetFingerMuscles(human.muscles, side, "Middle", pose.middle);
            SetFingerMuscles(human.muscles, side, "Ring", pose.ring);
            SetFingerMuscles(human.muscles, side, "Little", pose.pinky); // Unity calls the pinky "Little"

            if (flexTargets != null)
            {
                SolveFlexTargets(animator, handler, ref human, leftHand, flexTargets);
            }

            handler.SetHumanPose(ref human);

            var data = new HVRHandPoseData { handPoseName = pose.name };

            // Write the hand root's local pose too. An unassigned Rotation serializes as (0,0,0,0) instead of
            // identity, which breaks hand blending in game.
            Transform handBone = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (handBone != null)
            {
                data.Position = handBone.localPosition;
                data.Rotation = handBone.localRotation;
            }
            else
            {
                // Never leave the default all-zero quaternion behind, even on a malformed rig.
                data.Position = Vector3.zero;
                data.Rotation = Quaternion.identity;
                Debug.LogWarning($"[DemiModPose] No {side} hand bone found; hand root written as identity.");
            }

            data.Thumb  = ReadFinger(animator, leftHand, FingerKind.Thumb);
            data.Index  = ReadFinger(animator, leftHand, FingerKind.Index);
            data.Middle = ReadFinger(animator, leftHand, FingerKind.Middle);
            data.Ring   = ReadFinger(animator, leftHand, FingerKind.Ring);
            data.Pinky  = ReadFinger(animator, leftHand, FingerKind.Pinky);

            handler.Dispose();
            restore.Apply();

            return data;
        }

        /// <summary>
        /// Applies a universal pose to both hands and leaves it applied, for previewing in the scene.
        /// </summary>
        public static void ApplyForPreview(Animator animator, DemiModUniversalHandPose pose)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman || pose == null)
                return;

            // SetHumanPose ignores the root transform and can move or turn the avatar. Remember the hips
            // and put the root back afterward so only the fingers change.
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 posBefore = hips != null ? hips.position : Vector3.zero;
            Quaternion rotBefore = hips != null ? hips.rotation : Quaternion.identity;

            var handler = new HumanPoseHandler(animator.avatar, animator.transform);
            var human = new HumanPose();
            handler.GetHumanPose(ref human);

            foreach (string side in new[] { "Left", "Right" })
            {
                SetFingerMuscles(human.muscles, side, "Thumb", pose.thumb);
                SetFingerMuscles(human.muscles, side, "Index", pose.index);
                SetFingerMuscles(human.muscles, side, "Middle", pose.middle);
                SetFingerMuscles(human.muscles, side, "Ring", pose.ring);
                SetFingerMuscles(human.muscles, side, "Little", pose.pinky);
            }

            handler.SetHumanPose(ref human);
            handler.Dispose();

            if (hips != null)
            {
                // Restore facing first, since rotating the root moves the hips.
                Quaternion rotDelta = rotBefore * Quaternion.Inverse(hips.rotation);
                animator.transform.rotation = rotDelta * animator.transform.rotation;
                animator.transform.position += posBefore - hips.position;
            }
        }

        /// <summary>
        /// Finds the center and direction of the hole a closed fist makes, where a handle passes through.
        /// </summary>
        // Curls the hand into a fist, reads the bones, then restores the pose. Returns false if the rig
        // is not humanoid or bones are missing.
        public static bool ComputeGripLine(Animator animator, bool leftHand,
            out Vector3 gripCenter, out Vector3 gripAxis, out Vector3 palmNormal)
        {
            gripCenter = gripAxis = palmNormal = Vector3.zero;
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman) return false;

            TransformSnapshot restore = TransformSnapshot.Take(animator.transform);

            var handler = new HumanPoseHandler(animator.avatar, animator.transform);
            var human = new HumanPose();
            handler.GetHumanPose(ref human);

            string side = leftHand ? "Left" : "Right";

            DemiModUniversalHandPose fist = DemiModUniversalPoseLibrary.Get("ClosedFist")
                                            ?? DemiModUniversalPoseLibrary.Get("Cylindrical");
            if (fist != null)
            {
                SetFingerMuscles(human.muscles, side, "Thumb", fist.thumb);
                SetFingerMuscles(human.muscles, side, "Index", fist.index);
                SetFingerMuscles(human.muscles, side, "Middle", fist.middle);
                SetFingerMuscles(human.muscles, side, "Ring", fist.ring);
                SetFingerMuscles(human.muscles, side, "Little", fist.pinky);
                handler.SetHumanPose(ref human);
            }

            Transform Bone(string finger) =>
                animator.GetBoneTransform((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + finger));

            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (string f in new[] { "Index", "Middle", "Ring", "Little" })
            {
                Transform p = Bone(f + "Proximal"), i = Bone(f + "Intermediate"), d = Bone(f + "Distal");
                if (p && i && d) { sum += CircumCentre(p.position, i.position, d.position); count++; }
            }

            Transform hand = Bone("Hand"), idxP = Bone("IndexProximal"), litP = Bone("LittleProximal"), midD = Bone("MiddleDistal");
            bool ok = count > 0 && hand && idxP && litP && midD;
            if (ok)
            {
                gripCenter = sum / count;
                gripAxis = (idxP.position - litP.position).normalized;          // handle runs across the knuckles
                Vector3 fingerDir = (midD.position - hand.position).normalized;
                palmNormal = Vector3.Cross(fingerDir, gripAxis).normalized;       // out of the palm
            }

            handler.Dispose();
            restore.Apply();
            return ok;
        }

        /// <summary>Exact local pose of every transform under a root, so a temporary muscle pose can be undone.</summary>
        sealed class TransformSnapshot
        {
            Transform[] _t;
            Vector3[] _p;
            Quaternion[] _r;
            Vector3[] _s;

            public static TransformSnapshot Take(Transform root)
            {
                var snap = new TransformSnapshot { _t = root.GetComponentsInChildren<Transform>(true) };
                int n = snap._t.Length;
                snap._p = new Vector3[n];
                snap._r = new Quaternion[n];
                snap._s = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    snap._p[i] = snap._t[i].localPosition;
                    snap._r[i] = snap._t[i].localRotation;
                    snap._s[i] = snap._t[i].localScale;
                }
                return snap;
            }

            public void Apply()
            {
                for (int i = 0; i < _t.Length; i++)
                {
                    if (_t[i] == null) continue;
                    _t[i].localPosition = _p[i];
                    _t[i].localRotation = _r[i];
                    _t[i].localScale = _s[i];
                }
            }
        }

        /// <summary>Center of the circle through three points, used as the center of a curled finger's arc.</summary>
        static Vector3 CircumCentre(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a;
            Vector3 abXac = Vector3.Cross(ab, ac);
            float denom = 2f * abXac.sqrMagnitude;
            if (denom < 1e-10f) return (a + b + c) / 3f; // straight finger, use the average
            Vector3 toCircum = (Vector3.Cross(abXac, ab) * ac.sqrMagnitude
                              + Vector3.Cross(ac, abXac) * ab.sqrMagnitude) / denom;
            return a + toCircum;
        }

        static void SetFingerMuscles(float[] muscles, string side, string finger, FingerPose fp)
        {
            // Unity's Stretched muscle is +1 open and -1 curled. Curl here is 0 open and 1 curled.
            SetMuscle(muscles, $"{side} {finger} 1 Stretched", 1f - fp.curl1 * 2f);
            SetMuscle(muscles, $"{side} {finger} 2 Stretched", 1f - fp.curl2 * 2f);
            SetMuscle(muscles, $"{side} {finger} 3 Stretched", 1f - fp.curl3 * 2f);
            SetMuscle(muscles, $"{side} {finger} Spread", Mathf.Clamp(fp.spread, -1f, 1f));
        }

        static readonly string[] FlexFingers = { "Index", "Middle", "Ring", "Little" };

        /// <summary>Bend of a finger joint in degrees (1 = knuckle, 2 = middle joint), negative toward the palm, or NaN if a bone is missing.</summary>
        public static float JointFlex(Animator animator, bool leftHand, string finger, int joint)
        {
            string side = leftHand ? "Left" : "Right";
            Transform B(string name) => animator.GetBoneTransform((HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), side + name));
            Transform hand = B("Hand"), idx = B("IndexProximal"), lit = B("LittleProximal");
            Transform p = B(finger + "Proximal"), i = B(finger + "Intermediate"), d = B(finger + "Distal");
            if (hand == null || idx == null || lit == null || p == null || i == null || (joint == 2 && d == null))
            {
                return float.NaN;
            }
            Vector3 axis = leftHand ? lit.position - idx.position : idx.position - lit.position;
            return joint == 1
                ? Vector3.SignedAngle(p.position - hand.position, i.position - p.position, axis)
                : Vector3.SignedAngle(i.position - p.position, d.position - i.position, axis);
        }

        // Searches each joint's muscle value until the bend matches the target. The tip joint copies the
        // middle joint. Muscles may go past -1 and +1, since Unity extends the limit range.
        static void SolveFlexTargets(Animator animator, HumanPoseHandler handler, ref HumanPose human, bool leftHand, float[,] targets)
        {
            string side = leftHand ? "Left" : "Right";
            for (int f = 0; f < FlexFingers.Length; f++)
            {
                for (int joint = 1; joint <= 2; joint++)
                {
                    if (!MuscleIndex.TryGetValue($"{side} {FlexFingers[f]} {joint} Stretched", out int m))
                    {
                        continue;
                    }
                    float target = targets[f, joint - 1];
                    float curled = -2.5f, open = 1.5f;
                    for (int it = 0; it < 24; it++)
                    {
                        float mid = (curled + open) * 0.5f;
                        human.muscles[m] = mid;
                        handler.SetHumanPose(ref human);
                        float bend = JointFlex(animator, leftHand, FlexFingers[f], joint);
                        if (float.IsNaN(bend))
                        {
                            break;
                        }
                        // A lower muscle value curls the joint more.
                        if (bend > target)
                        {
                            open = mid;
                        }
                        else
                        {
                            curled = mid;
                        }
                    }
                    human.muscles[m] = (curled + open) * 0.5f;
                }

                if (MuscleIndex.TryGetValue($"{side} {FlexFingers[f]} 2 Stretched", out int m2) && MuscleIndex.TryGetValue($"{side} {FlexFingers[f]} 3 Stretched", out int m3))
                {
                    human.muscles[m3] = human.muscles[m2];
                }
            }
        }

        static void SetMuscle(float[] muscles, string muscleName, float value)
        {
            if (MuscleIndex.TryGetValue(muscleName, out int idx) && idx >= 0 && idx < muscles.Length)
                muscles[idx] = value;
        }

        enum FingerKind { Thumb, Index, Middle, Ring, Pinky }

        static HVRPosableFingerData ReadFinger(Animator animator, bool leftHand, FingerKind finger)
        {
            var data = new HVRPosableFingerData();
            foreach (HumanBodyBones bone in BonesFor(leftHand, finger))
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t == null) continue; // some rigs omit distal joints
                data.Bones.Add(new HVRPosableBoneData
                {
                    Position = t.localPosition,
                    Rotation = t.localRotation,
                });
            }
            return data;
        }

        static HumanBodyBones[] BonesFor(bool left, FingerKind finger)
        {
            switch (finger)
            {
                case FingerKind.Thumb:
                    return left
                        ? new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal }
                        : new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal };
                case FingerKind.Index:
                    return left
                        ? new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal }
                        : new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal };
                case FingerKind.Middle:
                    return left
                        ? new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal }
                        : new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal };
                case FingerKind.Ring:
                    return left
                        ? new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal }
                        : new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal };
                default: // Pinky
                    return left
                        ? new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal }
                        : new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal };
            }
        }
    }
}
#endif
