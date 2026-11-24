#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// Result of analyzing a weapon's mesh, in the weapon root's local space.
    /// </summary>
    public struct WeaponGeometry
    {
        public bool valid;
        public Vector3 centroid;
        public Vector3 axis;       // long axis
        public Vector3 tip;        // pointy end
        public Vector3 basePoint;  // where the blade meets the handle
        public Vector3 gripCenter; // suggested grab point
        public Vector3 forward;    // points toward the tip
        public float length;
        public Bounds bounds;
    }

    /// <summary>
    /// Guesses a weapon's long axis, tip, base and grip point from its mesh so markers can be placed automatically.
    /// </summary>
    // Finds the long axis from the vertex spread, then picks the thinner end as the tip.
    public static class DemiModWeaponGeometryAnalyzer
    {
        public static WeaponGeometry Analyze(GameObject weaponRoot)
        {
            var result = new WeaponGeometry();
            if (weaponRoot == null) return result;

            List<Vector3> verts = GatherLocalVertices(weaponRoot);
            if (verts.Count < 8) return result;

            Vector3 centroid = Vector3.zero;
            var bounds = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) { centroid += v; bounds.Encapsulate(v); }
            centroid /= verts.Count;

            Vector3 axis = DominantAxis(verts, centroid);
            if (axis == Vector3.zero) return result;

            float tMin = float.MaxValue, tMax = float.MinValue;
            foreach (var v in verts)
            {
                float t = Vector3.Dot(v - centroid, axis);
                if (t < tMin) tMin = t;
                if (t > tMax) tMax = t;
            }

            float length = tMax - tMin;
            if (length < 1e-4f) return result;

            // The tip is the end with a vertex closest to the axis. Average width is only a tie breaker,
            // since a blade and its handle can be about the same width.
            float band = length * 0.05f;
            EndRadius(verts, centroid, axis, tMax, band, true,  out float avgMax, out float minMax);
            EndRadius(verts, centroid, axis, tMin, band, false, out float avgMin, out float minMin);

            bool tipAtMax;
            float minGap = Mathf.Abs(minMax - minMin);
            if (minGap > 0.1f * Mathf.Max(minMax, minMin, 1e-5f))
                tipAtMax = minMax < minMin;   // one end is clearly pointier
            else
                tipAtMax = avgMax < avgMin;    // both pointy, so the thinner end is the tip
            float tTip = tipAtMax ? tMax : tMin;
            float tHandle = tipAtMax ? tMin : tMax;

            Vector3 tip = centroid + axis * tTip;
            Vector3 handleEnd = centroid + axis * tHandle;

            result.valid = true;
            result.centroid = centroid;
            result.axis = axis;
            result.length = length;
            result.bounds = bounds;
            result.tip = tip;
            // Stab base is 30% of the way from the handle to the tip.
            result.basePoint = Vector3.Lerp(handleEnd, tip, 0.3f);
            // Grip sits 12% in from the handle end.
            result.gripCenter = Vector3.Lerp(handleEnd, tip, 0.12f);
            result.forward = (tip - handleEnd).normalized;

            return result;
        }

        static List<Vector3> GatherLocalVertices(GameObject root)
        {
            var verts = new List<Vector3>();
            Matrix4x4 worldToLocal = root.transform.worldToLocalMatrix;

            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                Matrix4x4 m = worldToLocal * mf.transform.localToWorldMatrix;
                AppendSampled(verts, mf.sharedMesh.vertices, m);
            }

            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr.sharedMesh == null) continue;
                Matrix4x4 m = worldToLocal * smr.transform.localToWorldMatrix;
                AppendSampled(verts, smr.sharedMesh.vertices, m);
            }

            return verts;
        }

        // Samples large meshes so they stay fast.
        static void AppendSampled(List<Vector3> dst, Vector3[] src, Matrix4x4 m)
        {
            const int maxPerMesh = 4000;
            int step = Mathf.Max(1, src.Length / maxPerMesh);
            for (int i = 0; i < src.Length; i += step)
                dst.Add(m.MultiplyPoint3x4(src[i]));
        }

        /// <summary>Direction the vertices spread out the most.</summary>
        static Vector3 DominantAxis(List<Vector3> verts, Vector3 centroid)
        {
            float xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var v in verts)
            {
                Vector3 d = v - centroid;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }

            Vector3 vec = new Vector3(1f, 1f, 1f).normalized;
            for (int i = 0; i < 32; i++)
            {
                Vector3 next = new Vector3(
                    xx * vec.x + xy * vec.y + xz * vec.z,
                    xy * vec.x + yy * vec.y + yz * vec.z,
                    xz * vec.x + yz * vec.y + zz * vec.z);

                if (next.sqrMagnitude < 1e-12f) return Vector3.zero;
                next.Normalize();
                if (Vector3.Dot(next, vec) > 0.9999999f) { vec = next; break; }
                vec = next;
            }
            return vec;
        }

        /// <summary>Average and smallest distance from the axis for the vertices near one end.</summary>
        static void EndRadius(List<Vector3> verts, Vector3 centroid, Vector3 axis, float tEnd, float band, bool max,
            out float avg, out float min)
        {
            float sum = 0f, mn = float.MaxValue; int n = 0;
            foreach (var v in verts)
            {
                float t = Vector3.Dot(v - centroid, axis);
                bool inBand = max ? (t >= tEnd - band) : (t <= tEnd + band);
                if (!inBand) continue;
                float r = Vector3.Distance(v, centroid + axis * t);
                sum += r;
                if (r < mn) mn = r;
                n++;
            }
            avg = n > 0 ? sum / n : 0f;
            min = n > 0 ? mn : 0f;
        }

        /// <summary>
        /// Swaps the tip and handle ends, for when the guess picked the wrong end.
        /// </summary>
        public static WeaponGeometry Flip(WeaponGeometry g)
        {
            if (!g.valid) return g;

            Vector3 oldHandleEnd = g.tip - g.forward * g.length;
            g.forward = -g.forward;
            // The old tip is now the handle end.
            g.basePoint  = Vector3.Lerp(g.tip, oldHandleEnd, 0.3f);
            g.gripCenter = Vector3.Lerp(g.tip, oldHandleEnd, 0.12f);
            g.tip = oldHandleEnd;
            return g;
        }

        /// <summary>
        /// Creates or updates the stab tip, stab base and flying forward markers on the weapon.
        /// </summary>
        public static void CreateMarkers(GameObject weaponRoot, WeaponGeometry geo,
            out Transform tip, out Transform basePoint, out Transform forward)
        {
            tip = basePoint = forward = null;
            if (!geo.valid || weaponRoot == null) return;

            tip = EnsureChild(weaponRoot.transform, "Stab Tip (auto)", geo.tip, Quaternion.LookRotation(geo.forward));
            basePoint = EnsureChild(weaponRoot.transform, "Stab Base (auto)", geo.basePoint, Quaternion.LookRotation(geo.forward));
            forward = EnsureChild(weaponRoot.transform, "Flying Forward (auto)", geo.gripCenter, Quaternion.LookRotation(geo.forward));
        }

        static Transform EnsureChild(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            Transform existing = parent.Find(name);
            if (existing == null)
            {
                existing = new GameObject(name).transform;
                existing.SetParent(parent, false);
            }
            existing.localPosition = localPos;
            existing.localRotation = localRot;
            return existing;
        }
    }
}
#endif
