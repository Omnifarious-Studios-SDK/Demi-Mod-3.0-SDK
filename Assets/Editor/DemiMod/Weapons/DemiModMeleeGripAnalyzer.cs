#if UNITY_EDITOR
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>Melee grip result: handle center, forward toward the blade or head, and handle radius.</summary>
    // A melee handle is the small, round end of the long axis. Blades are too flat and heads are too wide.
    public struct MeleeGrip
    {
        public bool valid;
        public Vector3 gripCenter; // mesh local
        public Vector3 forward;    // toward the blade or head, mesh local
        public Vector3 up;         // perpendicular to forward, mesh local
        public float gripRadius;   // handle radius in world meters
        public string notes;
    }

    public static class DemiModMeleeGripAnalyzer
    {
        const int Bins = 24;
        const float MaxGraspRadius = 0.045f; // thickest handle a fist can wrap, in meters
        const float MinRoundness = 0.5f;     // flat blades fall below this

        /// <summary>Finds the handle of a melee weapon mesh, working in world space so import scale doesn't matter.</summary>
        public static MeleeGrip Analyze(Mesh mesh, Transform meshTransform)
        {
            var g = new MeleeGrip();
            if (mesh == null || meshTransform == null || mesh.vertexCount < 8) { g.notes = "mesh null or too few verts"; return g; }

            Vector3[] verts = mesh.vertices;
            int n = verts.Length;
            for (int i = 0; i < n; i++) verts[i] = meshTransform.TransformPoint(verts[i]);

            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < n; i++) centroid += verts[i];
            centroid /= n;

            // Find the long axis and the two cross-section axes.
            double cxx = 0, cyy = 0, czz = 0, cxy = 0, cxz = 0, cyz = 0;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = verts[i] - centroid;
                cxx += d.x * d.x; cyy += d.y * d.y; czz += d.z * d.z;
                cxy += d.x * d.y; cxz += d.x * d.z; cyz += d.y * d.z;
            }
            JacobiEigen(new double[3, 3] { { cxx, cxy, cxz }, { cxy, cyy, cyz }, { cxz, cyz, czz } }, out var evec, out var eval);
            int a0 = 0, a1 = 1, a2 = 2; SortDesc(eval, ref a0, ref a1, ref a2);
            Vector3 axis0 = EigVec(evec, a0).normalized;
            Vector3 axis1 = EigVec(evec, a1).normalized;
            Vector3 axis2 = EigVec(evec, a2).normalized;
            axis1 = (axis1 - Vector3.Dot(axis1, axis0) * axis0).normalized;
            axis2 = Vector3.Cross(axis0, axis1).normalized;

            // Slice the long axis into bins and record each slice's thickness.
            float tMin = float.MaxValue, tMax = float.MinValue;
            for (int i = 0; i < n; i++) { float t = Vector3.Dot(verts[i] - centroid, axis0); if (t < tMin) tMin = t; if (t > tMax) tMax = t; }
            float span = Mathf.Max(1e-5f, tMax - tMin);

            // Thickness is taken within each slice so a curved blade doesn't read as thick.
            var min1 = new float[Bins]; var max1 = new float[Bins];
            var min2 = new float[Bins]; var max2 = new float[Bins];
            var cnt = new int[Bins];
            for (int b = 0; b < Bins; b++) { min1[b] = min2[b] = float.MaxValue; max1[b] = max2[b] = float.MinValue; }
            for (int i = 0; i < n; i++)
            {
                Vector3 d = verts[i] - centroid;
                int b = Mathf.Clamp((int)((Vector3.Dot(d, axis0) - tMin) / span * Bins), 0, Bins - 1);
                float p1 = Vector3.Dot(d, axis1), p2 = Vector3.Dot(d, axis2);
                if (p1 < min1[b]) min1[b] = p1; if (p1 > max1[b]) max1[b] = p1;
                if (p2 < min2[b]) min2[b] = p2; if (p2 > max2[b]) max2[b] = p2;
                cnt[b]++;
            }
            var e1 = new float[Bins];
            var e2 = new float[Bins];
            for (int b = 0; b < Bins; b++)
                if (cnt[b] > 0) { e1[b] = (max1[b] - min1[b]) * 0.5f; e2[b] = (max2[b] - min2[b]) * 0.5f; }

            // A handle slice is thin and roundish.
            var handle = new bool[Bins];
            int lowCount = 0, highCount = 0;
            for (int b = 0; b < Bins; b++)
            {
                if (cnt[b] == 0) continue;
                float grasp = (e1[b] + e2[b]) * 0.5f;
                float round = Mathf.Min(e1[b], e2[b]) / Mathf.Max(1e-5f, Mathf.Max(e1[b], e2[b]));
                handle[b] = grasp <= MaxGraspRadius && round >= MinRoundness;
                if (handle[b]) { if (b < Bins / 2) lowCount++; else highCount++; }
            }

            bool handleLow = lowCount >= highCount;
            // Average the handle slices to get the grip radius and center.
            Vector3 gripSum = Vector3.zero; int gripN = 0; float radSum = 0f; int radBins = 0;
            for (int b = 0; b < Bins; b++)
            {
                bool onHandleEnd = handleLow ? (b < Bins / 2) : (b >= Bins / 2);
                if (!handle[b] || !onHandleEnd) continue;
                radSum += (e1[b] + e2[b]) * 0.5f; radBins++;
            }

            float gripRadius;
            if (radBins > 0)
            {
                gripRadius = Mathf.Clamp(radSum / radBins, 0.01f, MaxGraspRadius);
                for (int i = 0; i < n; i++)
                {
                    int b = Mathf.Clamp((int)((Vector3.Dot(verts[i] - centroid, axis0) - tMin) / span * Bins), 0, Bins - 1);
                    bool onHandleEnd = handleLow ? (b < Bins / 2) : (b >= Bins / 2);
                    if (handle[b] && onHandleEnd) { gripSum += verts[i]; gripN++; }
                }
                g.gripCenter = gripSum / gripN;
                g.notes = $"handle {(handleLow ? "low" : "high")} end, {radBins} grip bins, r={gripRadius:F3}";
            }
            else
            {
                // No clear handle, so use a point near the thinner end.
                float meanA = AvgPerp(e1, e2, cnt, true);
                float meanB = AvgPerp(e1, e2, cnt, false);
                handleLow = meanA <= meanB;
                float tGrip = handleLow ? (tMin + span * 0.12f) : (tMax - span * 0.12f);
                g.gripCenter = centroid + axis0 * tGrip;
                gripRadius = Mathf.Clamp(Mathf.Min(meanA, meanB), 0.01f, MaxGraspRadius);
                g.notes = "no round handle, used the thinner end";
            }

            g.forward = (handleLow ? axis0 : -axis0).normalized;
            g.up = axis1;
            g.gripRadius = gripRadius;

            // Return positions in mesh local space. The radius stays in world meters.
            g.gripCenter = meshTransform.InverseTransformPoint(g.gripCenter);
            g.forward = meshTransform.InverseTransformDirection(g.forward).normalized;
            g.up = meshTransform.InverseTransformDirection(g.up).normalized;
            g.valid = true;
            return g;
        }

        static float AvgPerp(float[] e1, float[] e2, int[] cnt, bool lowHalf)
        {
            float sum = 0; int k = 0;
            int from = lowHalf ? 0 : Bins / 2, to = lowHalf ? Bins / 2 : Bins;
            for (int b = from; b < to; b++) if (cnt[b] > 0) { sum += (e1[b] + e2[b]) * 0.5f; k++; }
            return k > 0 ? sum / k : 0f;
        }

        static Vector3 EigVec(double[,] evec, int col) => new Vector3((float)evec[0, col], (float)evec[1, col], (float)evec[2, col]);

        static void SortDesc(double[] eval, ref int a0, ref int a1, ref int a2)
        {
            int[] idx = { 0, 1, 2 };
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                    if (eval[idx[j]] > eval[idx[i]]) { int t = idx[i]; idx[i] = idx[j]; idx[j] = t; }
            a0 = idx[0]; a1 = idx[1]; a2 = idx[2];
        }

        static void JacobiEigen(double[,] a, out double[,] evec, out double[] eval)
        {
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            var m = (double[,])a.Clone();
            for (int sweep = 0; sweep < 50; sweep++)
            {
                double off = System.Math.Abs(m[0, 1]) + System.Math.Abs(m[0, 2]) + System.Math.Abs(m[1, 2]);
                if (off < 1e-12) break;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (System.Math.Abs(m[p, q]) < 1e-18) continue;
                        double theta = (m[q, q] - m[p, p]) / (2 * m[p, q]);
                        double t = System.Math.Sign(theta) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1));
                        if (theta == 0) t = 1;
                        double c = 1 / System.Math.Sqrt(t * t + 1), s = t * c;
                        Rotate(m, p, q, c, s);
                        for (int i = 0; i < 3; i++)
                        {
                            double vip = v[i, p], viq = v[i, q];
                            v[i, p] = c * vip - s * viq; v[i, q] = s * vip + c * viq;
                        }
                    }
            }
            evec = v; eval = new double[] { m[0, 0], m[1, 1], m[2, 2] };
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
