// Same as the game's copy, keep them in sync. Call ApplyNow() to preview in edit mode.
using System.Collections.Generic;
using UnityEngine;

namespace Demigod.Weapons
{
    /// <summary>Curls a humanoid hand's fingers so they rest on a held weapon's grip colliders.</summary>
    // The finger solve runs once per equip and is cached. LateUpdate re-applies it on top of the animated pose.
    [DefaultExecutionOrder(15000)] // runs after the Animator and most IK
    public class DemigodHandGripPoser : MonoBehaviour
    {
        [Header("Rig")]
        public Animator animator;
        public bool rightHand = true;

        [Header("Grip target")]
        [Tooltip("The held weapon's grip colliders. The fingers rest on these.")]
        public Collider[] gripColliders;
        [Tooltip("Grip center used when there are no colliders. Fingers wrap a cylinder of Grip Radius here.")]
        public Transform gripCenter;
        [Tooltip("Rough finger radius. Fingers settle this far off the grip surface, in meters.")]
        public float fingerRadius = 0.009f;
        [Tooltip("Cylinder radius used when there are no colliders, in meters.")]
        public float gripRadius = 0.026f;

        [Header("Trigger finger")]
        [Tooltip("Point on the trigger. If set, the index finger hooks to it instead of wrapping the grip.")]
        public Transform triggerPoint;
        public bool indexToTrigger = true;
        [Tooltip("How close the fingertip settles to the trigger point, in meters.")]
        public float triggerReach = 0.012f;

        [Header("Curl")]
        [Range(0f, 1f)] public float weight = 1f;
        public float maxAnglePerJoint = 70f;
        [Tooltip("Curl the index finger onto the grip like the others (only used when there's no trigger point).")]
        public bool curlIndex = false;
        public bool curlMiddle = true;
        public bool curlRing = true;
        public bool curlLittle = true;
        public bool curlThumb = true;

        [Header("Debug")]
        public bool debugPoser = false;

        // Per-joint rotation offsets from the finger solve.
        readonly Dictionary<Transform, Quaternion> _delta = new Dictionary<Transform, Quaternion>();
        bool _solved;
        SphereCollider _probe;

        void Reset() { animator = GetComponentInChildren<Animator>(); }

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            debugPoser = false;
#endif
        }

        /// <summary>Sets up the poser for a newly equipped weapon.</summary>
        public void Bind(Animator anim, bool right, Collider[] colliders, Transform center)
        {
            animator = anim;
            rightHand = right;
            gripColliders = colliders;
            gripCenter = center;
            _solved = false;
            enabled = true;
        }

        /// <summary>Runs the finger solve again on the next update.</summary>
        public void Resolve() { _solved = false; }

        /// <summary>Applies the grip once, for previewing in edit mode.</summary>
        public void ApplyNow()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return;
            if (!_solved) Solve();
            Apply();
        }

        void OnDisable()
        {
            if (_probe != null) { DestroyImmediate(_probe.gameObject); _probe = null; }
        }

        void LateUpdate()
        {
            if (weight <= 0f || animator == null || !animator.isHuman) return;
            if (gripColliders == null && gripCenter == null) return;
            if (!_solved) Solve();
            Apply();
        }

        // Curls each finger to the grip surface and caches the result.
        void Solve()
        {
            _delta.Clear();
            Vector3 palmN = PalmNormal();
            Vector3 gripAxis = KnuckleAxis(); // shared axis so the fingers curl in parallel
            if (palmN == Vector3.zero || gripAxis == Vector3.zero) { _solved = true; return; }

            if (gripColliders != null && gripColliders.Length > 0)
            {
                if (_probe == null)
                {
                    var go = new GameObject("~GripPoserProbe") { hideFlags = HideFlags.HideAndDontSave };
                    _probe = go.AddComponent<SphereCollider>();
                    _probe.radius = 0.001f;
                    _probe.enabled = false; // only used for ComputePenetration
                }
            }

            if (curlMiddle) CurlChain("Middle", palmN, gripAxis, false);
            if (curlRing)   CurlChain("Ring",   palmN, gripAxis, false);
            if (curlLittle) CurlChain("Little", palmN, gripAxis, false);
            if (curlThumb)  CurlChain("Thumb",  palmN, gripAxis, false);
            bool toTrigger = indexToTrigger && triggerPoint != null;
            if (toTrigger || curlIndex) CurlChain("Index", palmN, gripAxis, toTrigger);

            if (_probe != null) { DestroyImmediate(_probe.gameObject); _probe = null; }
            _solved = true;
            if (debugPoser) Debug.Log("[GripPoser] solved " + _delta.Count + " finger joints on " + name);
        }

        void Apply()
        {
            foreach (var kv in _delta)
            {
                var joint = kv.Key;
                if (joint == null) continue;
                Quaternion animated = joint.localRotation;
                Quaternion target = kv.Value * animated;
                joint.localRotation = weight >= 1f ? target : Quaternion.Slerp(animated, target, weight);
            }
        }

        void FlexToSurface(Transform joint, Transform child, Vector3 axis)
        {
            Quaternion start = joint.localRotation;
            float bestAng = 0f, bestErr = Mathf.Abs(SignedDist(child.position) - fingerRadius);
            for (float ang = -maxAnglePerJoint; ang <= maxAnglePerJoint; ang += 2.5f)
            {
                joint.localRotation = start;
                joint.Rotate(axis, ang, Space.World);
                float e = Mathf.Abs(SignedDist(child.position) - fingerRadius);
                if (e < bestErr) { bestErr = e; bestAng = ang; }
            }
            joint.localRotation = start;
            joint.Rotate(axis, bestAng, Space.World);
        }

        void CurlChain(string finger, Vector3 palmNormal, Vector3 gripAxis, bool toTrigger)
        {
            Transform p = Bone(Fb(finger + "Proximal"));
            Transform i = Bone(Fb(finger + "Intermediate"));
            Transform d = Bone(Fb(finger + "Distal"));
            if (p == null || i == null || d == null) return;

            Quaternion a0 = p.localRotation, a1 = i.localRotation;
            if (toTrigger)
            {
                Vector3 tp = triggerPoint.position;
                Vector3 cur = i.position - p.position;
                Vector3 des = tp - p.position;
                if (cur.sqrMagnitude > 1e-8f && des.sqrMagnitude > 1e-8f)
                    p.rotation = Quaternion.FromToRotation(cur, des) * p.rotation;
                FlexToPoint(i, d, palmNormal, tp);
            }
            else
            {
                FlexToSurface(p, i, gripAxis);
                FlexToSurface(i, d, gripAxis);
            }
            _delta[p] = p.localRotation * Quaternion.Inverse(a0);
            _delta[i] = i.localRotation * Quaternion.Inverse(a1);
            p.localRotation = a0; // Apply() puts the offset back each frame
            i.localRotation = a1;
        }

        void FlexToPoint(Transform joint, Transform child, Vector3 palmNormal, Vector3 point)
        {
            Vector3 axis = FlexAxis(joint, child, palmNormal);
            Quaternion start = joint.localRotation;
            float bestAng = 0f, bestErr = Mathf.Abs(Vector3.Distance(child.position, point) - triggerReach);
            for (float ang = -maxAnglePerJoint; ang <= maxAnglePerJoint; ang += 2.5f)
            {
                joint.localRotation = start;
                joint.Rotate(axis, ang, Space.World);
                float e = Mathf.Abs(Vector3.Distance(child.position, point) - triggerReach);
                if (e < bestErr) { bestErr = e; bestAng = ang; }
            }
            joint.localRotation = start;
            joint.Rotate(axis, bestAng, Space.World);
        }

        // Signed distance from a point to the grip surface: negative inside, positive outside.
        float SignedDist(Vector3 p)
        {
            if (gripColliders != null && gripColliders.Length > 0 && _probe != null)
            {
                _probe.transform.position = p;
                float maxPen = 0f; bool inside = false;
                for (int i = 0; i < gripColliders.Length; i++)
                {
                    var gc = gripColliders[i];
                    if (gc == null) continue;
                    if (Physics.ComputePenetration(_probe, p, Quaternion.identity, gc, gc.transform.position, gc.transform.rotation, out _, out float d))
                        if (d > maxPen) { maxPen = d; inside = true; }
                }
                if (inside) return -maxPen;
                float md = float.MaxValue;
                for (int i = 0; i < gripColliders.Length; i++)
                {
                    var gc = gripColliders[i];
                    if (gc == null) continue;
                    float d = Vector3.Distance(gc.ClosestPoint(p), p);
                    if (d < md) md = d;
                }
                return md == float.MaxValue ? 0f : md;
            }

            // No colliders, use a cylinder around the grip center.
            if (gripCenter == null) return fingerRadius;
            Vector3 axis = KnuckleAxis();
            Vector3 dd = p - gripCenter.position;
            Vector3 perp = dd - Vector3.Dot(dd, axis) * axis;
            return perp.magnitude - gripRadius;
        }

        Vector3 KnuckleAxis()
        {
            Transform idx = Bone(rightHand ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform lit = Bone(rightHand ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            if (idx == null || lit == null) return Vector3.zero;
            return (idx.position - lit.position).normalized;
        }

        Vector3 PalmNormal()
        {
            Transform hand = Bone(rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            Transform idx = Bone(rightHand ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform lit = Bone(rightHand ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            Transform mid = Bone(rightHand ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            if (hand == null || idx == null || lit == null || mid == null) return Vector3.zero;
            Vector3 knuckle = (idx.position - lit.position).normalized;
            Vector3 w = mid.position - hand.position;
            return Vector3.Cross(w, knuckle).normalized;
        }

        static Vector3 FlexAxis(Transform joint, Transform child, Vector3 palmNormal)
        {
            Vector3 boneDir = child.position - joint.position;
            Vector3 a = Vector3.Cross(boneDir, palmNormal);
            return a.sqrMagnitude > 1e-8f ? a.normalized : palmNormal;
        }

        HumanBodyBones Fb(string finger)
        {
            return (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), (rightHand ? "Right" : "Left") + finger);
        }

        Transform Bone(HumanBodyBones b) => animator != null ? animator.GetBoneTransform(b) : null;
    }
}
