// Same as the game's copy, keep them in sync.
using UnityEngine;

namespace Demigod.Weapons
{
    /// <summary>Lines up a held weapon with a humanoid hand on any rig.</summary>
    // Hand bone axes differ between rigs, so the hand frame is built from finger bone positions instead.
    // Call AlignToHand when equipping. Weapons face +Z with +Y up.
    public class DemigodWeaponHandAligner : MonoBehaviour
    {
        // First two joints of the four grip fingers. Their average is roughly the center of the fist.
        static readonly HumanBodyBones[] RightGripBones =
        {
            HumanBodyBones.RightIndexProximal,  HumanBodyBones.RightIndexIntermediate,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate,
            HumanBodyBones.RightRingProximal,   HumanBodyBones.RightRingIntermediate,
            HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate,
        };
        static readonly HumanBodyBones[] LeftGripBones =
        {
            HumanBodyBones.LeftIndexProximal,  HumanBodyBones.LeftIndexIntermediate,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate,
            HumanBodyBones.LeftRingProximal,   HumanBodyBones.LeftRingIntermediate,
            HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate,
        };

        // The three joints of each finger, used to find the center the curled finger wraps around.
        static readonly HumanBodyBones[][] RightFingerJoints =
        {
            new[]{ HumanBodyBones.RightIndexProximal,  HumanBodyBones.RightIndexIntermediate,  HumanBodyBones.RightIndexDistal },
            new[]{ HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[]{ HumanBodyBones.RightRingProximal,   HumanBodyBones.RightRingIntermediate,   HumanBodyBones.RightRingDistal },
            new[]{ HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };
        static readonly HumanBodyBones[][] LeftFingerJoints =
        {
            new[]{ HumanBodyBones.LeftIndexProximal,  HumanBodyBones.LeftIndexIntermediate,  HumanBodyBones.LeftIndexDistal },
            new[]{ HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[]{ HumanBodyBones.LeftRingProximal,   HumanBodyBones.LeftRingIntermediate,   HumanBodyBones.LeftRingDistal },
            new[]{ HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
        };

        /// <summary>Finds the center the curled fingers wrap around, where a handle sits. Needs at least two mapped fingers.</summary>
        public static bool TryFingerCurlCentre(Animator anim, bool right, out Vector3 centre)
        {
            centre = Vector3.zero;
            if (anim == null) return false;
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var f in (right ? RightFingerJoints : LeftFingerJoints))
            {
                Transform p = anim.GetBoneTransform(f[0]);
                Transform i = anim.GetBoneTransform(f[1]);
                Transform d = anim.GetBoneTransform(f[2]);
                if (p == null || i == null || d == null) continue;
                Vector3 a = i.position - p.position;
                Vector3 b = d.position - p.position;
                Vector3 cross = Vector3.Cross(a, b);
                float c2 = cross.sqrMagnitude;
                if (c2 < 1e-12f) continue; // finger is straight, skip it
                Vector3 cc = p.position + Vector3.Cross(a.sqrMagnitude * b - b.sqrMagnitude * a, cross) / (2f * c2);
                sum += cc;
                n++;
            }
            if (n < 2) return false;
            centre = sum / n;
            return true;
        }

        /// <summary>Moves and rotates the weapon so its grip sits in the hand. Returns false if bones are missing.</summary>
        public static bool AlignToHand(Animator anim, Transform weapon, Transform grip, bool right,
            Vector3 gripOffsetHandFrame = default, Vector3 extraEuler = default)
        {
            if (anim == null || weapon == null) return false;

            if (!TryGetGunHoldFrame(anim, right, out Vector3 handPos, out Vector3 gunFwd, out Vector3 gunUp, out Vector3 palmForward, out Vector3 palmGrip))
                return false;

            Quaternion rot = Quaternion.LookRotation(gunFwd, gunUp);
            if (extraEuler != Vector3.zero)
                rot = rot * Quaternion.Euler(extraEuler);
            weapon.rotation = rot;

            // Put the grip point inside the curled fingers, plus an optional per-weapon offset.
            Vector3 targetGrip = palmGrip
                + palmForward * gripOffsetHandFrame.x
                + gunUp * gripOffsetHandFrame.y
                + gunFwd * gripOffsetHandFrame.z;

            Vector3 gripWorld = grip != null ? grip.position : weapon.position;
            weapon.position += (targetGrip - gripWorld);
            return true;
        }

        /// <summary>Gets the forward and up directions a held weapon should use, from the finger bones.</summary>
        public static bool TryGetGunHoldFrame(Animator anim, bool right, out Vector3 handPos,
            out Vector3 gunFwd, out Vector3 gunUp, out Vector3 palmForward, out Vector3 palmGrip)
        {
            handPos = Vector3.zero;
            gunFwd = Vector3.forward;
            gunUp = Vector3.up;
            palmForward = Vector3.forward;
            palmGrip = Vector3.zero;

            if (anim == null || !anim.isHuman) return false;
            Transform hand = anim.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            if (hand == null) return false;
            handPos = hand.position;
            palmGrip = hand.position;

            Transform index  = anim.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal  : HumanBodyBones.LeftIndexProximal);
            Transform little = anim.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            Transform middle = anim.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);

            if (index != null && little != null && middle != null)
            {
                Vector3 up = (index.position - little.position).normalized;       // pinky to index
                Vector3 w = (middle.position - hand.position);                    // wrist to middle knuckle
                Vector3 rightAxis = Vector3.Cross(up, w).normalized;
                if (!right) rightAxis = -rightAxis;                               // mirror for the left hand
                Vector3 barrel = Vector3.Cross(rightAxis, up).normalized;         // out the front of the fist
                gunUp = up;
                gunFwd = barrel;
                palmForward = barrel;
                // Use the center the fingers curl around. If that fails, fall back to the average of the knuckles.
                if (!TryFingerCurlCentre(anim, right, out palmGrip))
                {
                    Vector3 sum = Vector3.zero;
                    int cnt = 0;
                    foreach (var hb in (right ? RightGripBones : LeftGripBones))
                    {
                        Transform t = anim.GetBoneTransform(hb);
                        if (t != null) { sum += t.position; cnt++; }
                    }
                    palmGrip = cnt >= 4 ? sum / cnt : (index.position + middle.position + little.position) / 3f;
                }
                return true;
            }

            // No fingers mapped, so use the forearm direction and the hand bone's up axis.
            Transform lowerArm = anim.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            if (lowerArm == null) return false;
            gunFwd = (hand.position - lowerArm.position).normalized;
            Vector3 hu = hand.up;
            gunUp = (hu - Vector3.Dot(hu, gunFwd) * gunFwd).normalized;
            palmForward = gunFwd;
            palmGrip = hand.position + gunFwd * 0.05f;
            return true;
        }

        /// <summary>Builds a hand frame (forward, side, palm normal) from the finger bones, or from the forearm if fingers are missing.</summary>
        public static bool TryGetHandFrame(Animator anim, bool right, out Vector3 handPos,
            out Vector3 F, out Vector3 S, out Vector3 N)
        {
            handPos = Vector3.zero;
            F = Vector3.forward;
            S = Vector3.right;
            N = Vector3.up;

            if (anim == null || !anim.isHuman) return false;
            Transform hand = anim.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            if (hand == null) return false;
            handPos = hand.position;

            Transform index  = anim.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal  : HumanBodyBones.LeftIndexProximal);
            Transform little = anim.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            Transform middle = anim.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);

            if (index != null && little != null && middle != null)
            {
                Vector3 K = (little.position - index.position);              // across the knuckles
                Vector3 W = (middle.position - hand.position);               // wrist to middle knuckle
                if (!right) K = -K;                                          // mirror for the left hand
                N = Vector3.Cross(W, K).normalized;                          // palm normal
                F = W.normalized;                                            // pointing direction
                F = (F - Vector3.Dot(F, N) * N).normalized;                 // keep it perpendicular to N
                S = Vector3.Cross(N, F).normalized;
                handPos = hand.position;
                return true;
            }

            Transform lowerArm = anim.GetBoneTransform(right ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
            if (lowerArm == null) return false;
            F = (hand.position - lowerArm.position).normalized;
            Vector3 handUp = hand.up;
            N = (handUp - Vector3.Dot(handUp, F) * F).normalized;
            if (N.sqrMagnitude < 1e-4f) N = Vector3.Cross(F, Vector3.up).normalized;
            S = Vector3.Cross(N, F).normalized;
            return true;
        }
    }
}
