#if UNITY_EDITOR
using UnityEngine;
using Demigod.Weapons;

namespace DemiMod.EditorUI
{
    /// <summary>Puts any weapon in any humanoid avatar's hand with no per-avatar setup.</summary>
    // Uses the weapon's grip markers if it has them, otherwise works the grip out from the mesh.
    // Then it closes the hand, seats and tilts the weapon, and can curl the fingers onto the handle.
    public static class DemiModWeaponGripSolver
    {
        public struct Result
        {
            public bool success;
            public string message;
            public Vector3 gripCenterWorld;
            public Vector3 handForward;
            public Vector3 handUp;
            public float gripRadius;
            public float confidence;
        }

        // A negative gripCurl means it is picked from the handle thickness.
        public static Result Solve(Animator anim, Transform weaponRoot, bool rightHand, bool applyRoughPose = true,
            float forwardTiltDegrees = 20f, float seatDepth = 0.3f, bool conformFingers = false,
            float gripRoll = 0f, float palmClearance = 0f, float gripCurl = -1f, float thumbCurl = 0.7f,
            float thumbSpread = -0.3f)
        {
            var r = new Result();
            if (anim == null || !anim.isHuman) { r.message = "Avatar Animator is missing or not a mapped Humanoid."; return r; }
            if (weaponRoot == null) { r.message = "No weapon assigned."; return r; }

            // Pick the grip source: markers first, then the mesh.
            Transform grabPoint = FindChild(weaponRoot, "Grab Point", "GrabPoint");
            Transform handle = FindChild(weaponRoot, "Handle");
            Transform handleFwd = FindChild(weaponRoot, "Handle Forward", "HandleForward");
            Collider handleCol = handle != null ? handle.GetComponent<Collider>() : null;

            Transform gripT;            // the point that sits in the hand
            Vector3 gripFwd, gripUp;    // grip frame in world space, before rotating
            Collider[] cols = null;     // colliders the fingers wrap, else a cylinder
            float gripRadius;
            string how;
            bool createdTemp = false;

            // Guns made with Setup Firearm keep their grip in WeaponMod.gripPoint or a "Grip Point" child.
            Transform gripMarker = null;
            if (grabPoint == null)
            {
                var wm = weaponRoot.GetComponentInChildren<WeaponMod>(true);
                gripMarker = wm != null && wm.gripPoint != null ? wm.gripPoint : FindChild(weaponRoot, "Grip Point");
            }

            if (grabPoint == null && gripMarker != null)
            {
                gripT = gripMarker;
                gripUp = gripMarker.up;          // +Y up the handle, +Z along the barrel
                gripFwd = gripMarker.forward;
                gripRadius = 0.015f;
                how = "authored grip point";
            }
            else if (grabPoint != null)
            {
                gripT = grabPoint;

                // The handle axis comes from the Handle collider's long axis.
                if (handleCol is CapsuleCollider cap)
                {
                    Vector3 la = cap.direction == 0 ? Vector3.right : cap.direction == 1 ? Vector3.up : Vector3.forward;
                    gripUp = handle.TransformDirection(la).normalized;
                }
                else gripUp = grabPoint.up;

                // Forward points at the Handle Forward marker.
                gripFwd = handleFwd != null ? (handleFwd.position - grabPoint.position).normalized : grabPoint.forward;
                gripFwd = (gripFwd - Vector3.Dot(gripFwd, gripUp) * gripUp).normalized;
                if (gripFwd.sqrMagnitude < 1e-6f) gripFwd = grabPoint.forward;

                cols = handleCol != null ? new[] { handleCol } : null;
                gripRadius = handleCol is CapsuleCollider cc ? cc.radius * Mathf.Abs(handle.lossyScale.x)
                           : handleCol is SphereCollider sc ? sc.radius * Mathf.Abs(handle.lossyScale.x)
                           : 0.015f;
                how = "authored markers";
            }
            else
            {
                Mesh mesh = LargestMesh(weaponRoot, out Transform meshT);
                if (mesh == null) { r.message = "Weapon has no markers and no mesh to analyze."; return r; }

                WeaponGeometry geo = DemigodWeaponGeometry.Analyze(mesh);
                Vector3 gripLocal, fwdLocal, upLocal;
                if (geo.valid && geo.confidence >= 0.5f)
                {
                    Vector3 s = meshT.lossyScale; float scl = (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
                    gripLocal = geo.gripCenter; fwdLocal = geo.forward; upLocal = geo.up; gripRadius = geo.gripRadius * scl; how = "geometry (firearm)";
                }
                else
                {
                    MeleeGrip mg = DemiModMeleeGripAnalyzer.Analyze(mesh, meshT);
                    gripLocal = mg.gripCenter; fwdLocal = mg.forward; upLocal = mg.up; gripRadius = mg.gripRadius; how = "geometry (melee)";
                }

                gripFwd = meshT.TransformDirection(fwdLocal).normalized;
                gripUp = meshT.TransformDirection(upLocal).normalized;

                var tmp = new GameObject("~DemiModGripPoint") { hideFlags = HideFlags.HideAndDontSave };
                tmp.transform.SetParent(weaponRoot, true);
                tmp.transform.position = meshT.TransformPoint(gripLocal);
                gripT = tmp.transform;
                createdTemp = true;
            }
            gripRadius = Mathf.Clamp(gripRadius, 0.008f, 0.06f);

            // Close the hand. Thinner handles get a tighter curl.
            float curl = gripCurl >= 0f ? gripCurl : AutoCurl(gripRadius);
            if (applyRoughPose)
                DemiMod.Pose.DemiModHandPoseBaker.ApplyForPreview(anim, BuildGripPose(curl, thumbCurl, thumbSpread));

            // Get the hand's grip frame from the finger bones.
            if (!DemigodWeaponHandAligner.TryGetGunHoldFrame(anim, rightHand, out Vector3 handPos,
                    out Vector3 handFwd, out Vector3 handUp, out Vector3 palmFwd, out Vector3 curlCenter))
            { if (createdTemp) Object.DestroyImmediate(gripT.gameObject); r.message = "Couldn't find the hand grip. Are the finger bones mapped?"; return r; }

            // Turn the weapon so its grip lines up with the hand.
            if (gripFwd.sqrMagnitude > 1e-6f && gripUp.sqrMagnitude > 1e-6f && handFwd.sqrMagnitude > 1e-6f)
            {
                Quaternion cur = Quaternion.LookRotation(gripFwd, gripUp);
                Quaternion tgt = Quaternion.LookRotation(handFwd, handUp);
                weaponRoot.rotation = (tgt * Quaternion.Inverse(cur)) * weaponRoot.rotation;
            }

            // Seat the grip in the fingers and lift it off the palm so it doesn't clip into the hand.
            Vector3 palmNormal = Vector3.Cross(handFwd, handUp).normalized;
            // palmClearance is an extra manual nudge.
            float clearance = gripRadius + palmClearance;
            Vector3 seatTarget = Vector3.Lerp(curlCenter, handPos, Mathf.Clamp01(seatDepth)) + palmNormal * clearance;
            weaponRoot.position += (seatTarget - gripT.position);

            // Tilt forward, then roll around the handle to match the slant of the fingers.
            if (Mathf.Abs(forwardTiltDegrees) > 0.01f)
            {
                Vector3 rightAxis = Vector3.Cross(handFwd, handUp).normalized;
                weaponRoot.RotateAround(seatTarget, rightAxis, forwardTiltDegrees);
            }
            if (Mathf.Abs(gripRoll) > 0.01f)
                weaponRoot.RotateAround(seatTarget, handUp, gripRoll);

            // Optionally curl the fingers onto the grip surface. Off by default since it can over-curl thin handles.
            if (conformFingers)
            {
                bool restoreCol = false; bool prevColEnabled = false;
                if (cols != null && cols[0] != null) { prevColEnabled = cols[0].enabled; cols[0].enabled = true; restoreCol = true; }

                var poser = anim.gameObject.GetComponent<DemigodHandGripPoser>();
                if (poser == null) poser = anim.gameObject.AddComponent<DemigodHandGripPoser>();
                poser.fingerRadius = 0.009f;
                poser.gripRadius = gripRadius;
                poser.indexToTrigger = false;
                poser.curlIndex = true;
                poser.curlThumb = false;        // the thumb bends on its own axis
                poser.maxAnglePerJoint = 30f;   // keeps fingers from balling up
                poser.weight = 0.6f;
                poser.Bind(anim, rightHand, cols, gripT);
                poser.ApplyNow();
                if (restoreCol) cols[0].enabled = prevColEnabled;
                Object.DestroyImmediate(poser);
            }

            r.gripCenterWorld = gripT.position;
            if (createdTemp) Object.DestroyImmediate(gripT.gameObject);

            r.success = true;
            r.handForward = handFwd;
            r.handUp = handUp;
            r.gripRadius = gripRadius;
            r.confidence = grabPoint != null || gripMarker != null ? 1f : 0f;   // markers vs a mesh guess
            r.message = $"Grip solved ({how}), handle radius {gripRadius:F3} m.";
            return r;
        }

        /// <summary>Finger curl from handle thickness. Thinner handles curl tighter.</summary>
        static float AutoCurl(float gripRadius) =>
            Mathf.Lerp(0.85f, 0.58f, Mathf.InverseLerp(0.012f, 0.045f, gripRadius));

        /// <summary>Builds a grip pose where the ring and pinky curl a bit more and the thumb wraps over the top.</summary>
        static DemiMod.Pose.DemiModUniversalHandPose BuildGripPose(float curl, float thumb, float thumbSpread)
        {
            curl = Mathf.Clamp01(curl);
            thumb = Mathf.Clamp01(thumb);
            float ring = Mathf.Clamp01(curl + 0.06f);
            float pinky = Mathf.Clamp01(curl + 0.12f);
            return new DemiMod.Pose.DemiModUniversalHandPose("DemiModGrip")
            {
                thumb  = new DemiMod.Pose.FingerPose(thumb, thumb * 0.95f, thumb * 0.85f, Mathf.Clamp(thumbSpread, -1f, 1f)),
                index  = new DemiMod.Pose.FingerPose(curl, curl, curl, 0f),
                middle = new DemiMod.Pose.FingerPose(curl, curl, curl, 0f),
                ring   = new DemiMod.Pose.FingerPose(ring, ring, ring, 0f),
                pinky  = new DemiMod.Pose.FingerPose(pinky, pinky, pinky, 0f),
            };
        }

        static Transform FindChild(Transform root, params string[] names)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                foreach (string nm in names)
                    if (string.Equals(t.name, nm, System.StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        static Mesh LargestMesh(Transform root, out Transform meshT)
        {
            meshT = null; Mesh best = null; int bestV = -1;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.sharedMesh.vertexCount > bestV)
                { best = mf.sharedMesh; bestV = mf.sharedMesh.vertexCount; meshT = mf.transform; }
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null && smr.sharedMesh.vertexCount > bestV)
                { best = smr.sharedMesh; bestV = smr.sharedMesh.vertexCount; meshT = smr.transform; }
            return best;
        }
    }
}
#endif
