// Same as the game's copy, keep them in sync. Editor-only since only the exporter uses it.
#if UNITY_EDITOR
using UnityEngine;

namespace Demigod.Weapons
{
    /// <summary>Gun mesh analysis result: barrel direction, up, right and grip, in the mesh's local space.</summary>
    public struct WeaponGeometry
    {
        public bool valid;
        public Vector3 center;     // bounds center
        public Vector3 size;       // width, height, length
        public Vector3 forward;    // toward the muzzle
        public Vector3 up;         // away from the grip
        public Vector3 right;
        public Vector3 barrelTip;  // front of the barrel
        public Vector3 gripCenter; // center of the handle
        public Vector3 gripDir;    // direction the grip hangs, about -up
        public float gripRadius;   // rough grip radius
        public float confidence;   // 0 to 1, how gun-shaped the mesh is
        public string notes;
    }

    /// <summary>Finds a gun mesh's barrel axis, muzzle end, down side and grip, whatever way the mesh is rotated.</summary>
    public static class DemigodWeaponGeometry
    {
        /// <summary>Analyzes a mesh in its own local space.</summary>
        public static WeaponGeometry Analyze(Mesh mesh)
        {
            var g = new WeaponGeometry();
            if (mesh == null || mesh.vertexCount < 8)
            {
                g.notes = "mesh null or too few verts";
                return g;
            }

            var verts = mesh.vertices;
            int n = verts.Length;

            Vector3 centroid = Vector3.zero;
            Vector3 min = verts[0], max = verts[0];
            for (int i = 0; i < n; i++)
            {
                centroid += verts[i];
                min = Vector3.Min(min, verts[i]);
                max = Vector3.Max(max, verts[i]);
            }
            centroid /= n;
            g.center = (min + max) * 0.5f;

            // Principal axes of the vertex cloud, so mesh rotation doesn't matter.
            double cxx = 0, cyy = 0, czz = 0, cxy = 0, cxz = 0, cyz = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = verts[i] - centroid;
                cxx += d.x * d.x; cyy += d.y * d.y; czz += d.z * d.z;
                cxy += d.x * d.y; cxz += d.x * d.z; cyz += d.y * d.z;
            }
            var cov = new double[3, 3]
            {
                { cxx, cxy, cxz },
                { cxy, cyy, cyz },
                { cxz, cyz, czz },
            };
            JacobiEigen(cov, out var evec, out var eval);

            // Longest axis is the barrel, then up/down, then width.
            int a0 = 0, a1 = 1, a2 = 2;
            SortDesc(eval, ref a0, ref a1, ref a2);
            Vector3 fwd = EigVec(evec, a0).normalized;
            Vector3 upd = EigVec(evec, a1).normalized;
            Vector3 rgt = EigVec(evec, a2).normalized;

            upd = (upd - Vector3.Dot(upd, fwd) * fwd).normalized;
            rgt = Vector3.Cross(fwd, upd).normalized;

            float fMin = float.MaxValue, fMax = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                float f = Vector3.Dot(verts[i] - g.center, fwd);
                if (f < fMin) fMin = f; if (f > fMax) fMax = f;
            }
            float halfLen = (fMax - fMin) * 0.5f;

            // The muzzle is the thinner end, so compare the front and back of the mesh.
            float frontCut = fMax - (fMax - fMin) * 0.18f;
            float backCut = fMin + (fMax - fMin) * 0.18f;
            float frontSpread = 0f, backSpread = 0f; int frontN = 0, backN = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = verts[i] - g.center;
                float f = Vector3.Dot(d, fwd);
                float perp = Mathf.Abs(Vector3.Dot(d, upd)) + Mathf.Abs(Vector3.Dot(d, rgt));
                if (f >= frontCut) { frontSpread += perp; frontN++; }
                else if (f <= backCut) { backSpread += perp; backN++; }
            }
            if (frontN > 0) frontSpread /= frontN;
            if (backN > 0) backSpread /= backN;
            if (frontSpread > backSpread)
            {
                fwd = -fwd;
                rgt = Vector3.Cross(fwd, upd).normalized;
            }

            // Down is the side that reaches further from the barrel, since the grip and magazine hang there.
            float posExt = 0f, negExt = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = Vector3.Dot(verts[i] - g.center, upd);
                if (u > 0) posExt = Mathf.Max(posExt, u);
                else negExt = Mathf.Max(negExt, -u);
            }
            if (negExt > posExt) { upd = -upd; rgt = Vector3.Cross(fwd, upd).normalized; }

            // Snap to the nearest axis when close, since the grip can tilt the result a few degrees.
            fwd = SnapCardinal(fwd, 0.965f);
            upd = SnapCardinal(upd, 0.965f);
            upd = (upd - Vector3.Dot(upd, fwd) * fwd).normalized;
            rgt = Vector3.Cross(fwd, upd).normalized;

            // The grip is the lowest cluster of vertices below the body.
            float posExt2 = 0f, negExt2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float u = Vector3.Dot(verts[i] - g.center, upd);
                if (u > 0) posExt2 = Mathf.Max(posExt2, u);
                else negExt2 = Mathf.Max(negExt2, -u);
            }
            float downHalf = Mathf.Max(posExt2, negExt2);
            float gripThresh = downHalf * 0.45f;
            Vector3 gripSum = Vector3.zero; int gripN = 0;
            float gripPerpMax = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = verts[i] - g.center;
                float down = -Vector3.Dot(d, upd);
                if (down > gripThresh)
                {
                    gripSum += verts[i]; gripN++;
                    gripPerpMax = Mathf.Max(gripPerpMax, Mathf.Abs(Vector3.Dot(d, rgt)));
                }
            }

            g.forward = fwd;
            g.up = upd;
            g.right = rgt;
            g.size = new Vector3(
                ProjExtent(verts, g.center, rgt),
                ProjExtent(verts, g.center, upd),
                ProjExtent(verts, g.center, fwd));
            g.barrelTip = g.center + fwd * halfLen;
            g.gripDir = -upd;

            if (gripN > 0)
            {
                g.gripCenter = gripSum / gripN;
                g.gripRadius = Mathf.Max(0.01f, gripPerpMax);
            }
            else
            {
                // No clear grip, so use a point below and behind the center.
                g.gripCenter = g.center - upd * (g.size.y * 0.5f) - fwd * (g.size.z * 0.15f);
                g.gripRadius = g.size.x * 0.5f;
            }

            // Long and with a grip hanging down means it looks like a gun.
            float elong = g.size.z / Mathf.Max(1e-4f, g.size.x);
            float gripFrac = gripN / (float)n;
            g.confidence = Mathf.Clamp01((elong - 1.5f) / 4f) * 0.6f + Mathf.Clamp01(gripFrac / 0.15f) * 0.4f;
            g.valid = true;
            g.notes = $"len/width={elong:F1} gripVerts={gripFrac:P0}";
            return g;
        }

        /// <summary>Snaps a direction to the nearest X, Y or Z axis if it is close enough.</summary>
        static Vector3 SnapCardinal(Vector3 v, float threshold)
        {
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            foreach (var a in axes)
            {
                float d = Vector3.Dot(v, a);
                if (d > threshold) return a;
                if (-d > threshold) return -a;
            }
            return v;
        }

        static float ProjExtent(Vector3[] verts, Vector3 center, Vector3 axis)
        {
            float mn = float.MaxValue, mx = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                float v = Vector3.Dot(verts[i] - center, axis);
                if (v < mn) mn = v; if (v > mx) mx = v;
            }
            return mx - mn;
        }

        static Vector3 EigVec(double[,] evec, int col) =>
            new Vector3((float)evec[0, col], (float)evec[1, col], (float)evec[2, col]);

        static void SortDesc(double[] eval, ref int a0, ref int a1, ref int a2)
        {
            int[] idx = { 0, 1, 2 };
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                    if (eval[idx[j]] > eval[idx[i]]) { int t = idx[i]; idx[i] = idx[j]; idx[j] = t; }
            a0 = idx[0]; a1 = idx[1]; a2 = idx[2];
        }

        /// <summary>Eigen decomposition of a symmetric 3x3 matrix. Columns of evec are the eigenvectors.</summary>
        static void JacobiEigen(double[,] a, out double[,] evec, out double[] eval)
        {
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            var m = (double[,])a.Clone();
            for (int sweep = 0; sweep < 50; sweep++)
            {
                double off = System.Math.Abs(m[0, 1]) + System.Math.Abs(m[0, 2]) + System.Math.Abs(m[1, 2]);
                if (off < 1e-12) break;
                for (int p = 0; p < 2; p++)
                {
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (System.Math.Abs(m[p, q]) < 1e-18) continue;
                        double theta = (m[q, q] - m[p, p]) / (2 * m[p, q]);
                        double t = System.Math.Sign(theta) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1));
                        if (theta == 0) t = 1;
                        double c = 1 / System.Math.Sqrt(t * t + 1);
                        double s = t * c;
                        Rotate(m, p, q, c, s);
                        for (int i = 0; i < 3; i++)
                        {
                            double vip = v[i, p], viq = v[i, q];
                            v[i, p] = c * vip - s * viq;
                            v[i, q] = s * vip + c * viq;
                        }
                    }
                }
            }
            evec = v;
            eval = new double[] { m[0, 0], m[1, 1], m[2, 2] };
        }

        static void Rotate(double[,] m, int p, int q, double c, double s)
        {
            double app = m[p, p], aqq = m[q, q], apq = m[p, q];
            m[p, p] = c * c * app - 2 * s * c * apq + s * s * aqq;
            m[q, q] = s * s * app + 2 * s * c * apq + c * c * aqq;
            m[p, q] = m[q, p] = 0;
            for (int i = 0; i < 3; i++)
            {
                if (i == p || i == q) continue;
                double aip = m[i, p], aiq = m[i, q];
                m[i, p] = m[p, i] = c * aip - s * aiq;
                m[i, q] = m[q, i] = s * aip + c * aiq;
            }
        }
    }
}
#endif
