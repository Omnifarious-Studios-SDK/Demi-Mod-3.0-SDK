using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Slices the body's skin across a bone and stores the outline as one radius per angle, so belts and watches fit the real shape.
/// </summary>
// The slice is a short band, so whatever sits there clears the widest skin inside it.
// A loose outer layer on only part of the ring (a cape) is skipped. A layer all the way around (a suit) is kept.
// The result is wrapped in its convex hull, since a strap spans hollows it can't follow.
// Sample k sits k * 360 / N degrees from the reference direction toward Cross(axis, reference).
// The game uses this same file, so keep both copies in sync.
public static class BodyRingSlicer
{
    public sealed class Settings
    {
        /// <summary>Samples around the ring.</summary>
        public int bins = 32;

        /// <summary>Half the band height along the axis, in meters.</summary>
        public float halfHeight = 0.03f;

        /// <summary>Skin farther than this from the axis is ignored, in meters.</summary>
        public float maxRadius = 0.6f;

        /// <summary>A gap larger than this between surfaces in one direction counts as two layers, in meters.</summary>
        public float layerGap = 0.035f;

        /// <summary>An outer layer covering more than this fraction of the ring is a suit, not a loose layer.</summary>
        public float looseLayerMaxCoverage = 0.6f;

        /// <summary>Always use the innermost surface (the body under clothing).</summary>
        public bool tightestLayer;

        /// <summary>Move the ring center to the middle of the outline, since bones often run off center.</summary>
        public bool recentre = true;

        /// <summary>The slice fails if fewer than this fraction of directions have skin.</summary>
        public float minCoverage = 0.45f;

        /// <summary>Wrap the outline in its convex hull.</summary>
        public bool convex = true;
    }

    public sealed class Result
    {
        /// <summary>Radius per sample around <see cref="centre"/>, in meters.</summary>
        public float[] radii;
        public Vector3 centre;
        public Vector3 axis;
        public Vector3 reference;
        public Vector3 side;
        public int filledBins;
        public int points;
        public int looseBins;
        /// <summary>Size along <see cref="side"/>, in meters.</summary>
        public float width;
        /// <summary>Size along <see cref="reference"/>, in meters.</summary>
        public float depth;
        public float circumference;
        public bool ok;
        public string error;
    }

    /// <summary>
    /// Slices world-space skin vertices, using only those marked in <paramref name="include"/>. Triangles are optional.
    /// </summary>
    public static Result Slice(IList<Vector3> verts, IList<bool> include, IList<int> tris,
        Vector3 centre, Vector3 axis, Vector3 reference, Settings s)
    {
        var result = new Result { centre = centre };
        if (s == null)
        {
            s = new Settings();
        }

        int bins = Mathf.Max(8, s.bins);
        Vector3 n = axis.normalized;
        Vector3 u = Vector3.ProjectOnPlane(reference, n);
        if (n.sqrMagnitude < 0.5f || u.sqrMagnitude < 1e-10f || verts == null || include == null || include.Count < verts.Count)
        {
            result.error = "bad frame or input";
            return result;
        }
        u.Normalize();
        Vector3 w = Vector3.Cross(n, u);
        result.axis = n;
        result.reference = u;
        result.side = w;

        List<Vector2> pts = Collect(verts, include, tris, centre, n, u, w, s);
        result.points = pts.Count;
        if (pts.Count < 6)
        {
            result.error = "too few skin points in the band (" + pts.Count + ")";
            return result;
        }

        Vector2 offset = Vector2.zero;
        float[] radii = Bin(pts, offset, bins, s, out int filled, out int loose);
        if (s.recentre && filled >= bins / 2)
        {
            // Center on the middle of the outline, then slice again around it.
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int k = 0; k < bins; k++)
            {
                if (radii[k] < 0f)
                {
                    continue;
                }
                float a = k * Mathf.PI * 2f / bins;
                Vector2 p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radii[k];
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            offset = (min + max) * 0.5f;
            radii = Bin(pts, offset, bins, s, out filled, out loose);
        }

        result.filledBins = filled;
        result.looseBins = loose;
        if (filled < Mathf.CeilToInt(bins * s.minCoverage))
        {
            result.error = "contour covers only " + filled + " of " + bins + " directions";
            return result;
        }

        if (s.convex)
        {
            // A strap spans gaps it can't follow, so read the radii off the convex hull.
            List<Vector2> hull = Hull(Kept(pts, offset, radii));
            if (hull.Count >= 3)
            {
                Vector2 hc = Vector2.zero;
                foreach (Vector2 p in hull)
                {
                    hc += p;
                }
                offset = hc / hull.Count;
                for (int k = 0; k < bins; k++)
                {
                    float a = k * Mathf.PI * 2f / bins;
                    radii[k] = RayToHull(hull, offset, new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
                }
            }
        }

        FillGaps(radii);
        result.radii = radii;
        result.centre = centre + u * offset.x + w * offset.y;
        Measure(radii, out result.width, out result.depth, out result.circumference);
        result.ok = true;
        return result;
    }

    /// <summary>Points no farther out than the kept radius in their direction.</summary>
    static List<Vector2> Kept(List<Vector2> pts, Vector2 offset, float[] radii)
    {
        int bins = radii.Length;
        float twoPi = Mathf.PI * 2f;
        var kept = new List<Vector2>(pts.Count);
        foreach (Vector2 q in pts)
        {
            Vector2 p = q - offset;
            float a = Mathf.Atan2(p.y, p.x);
            if (a < 0f)
            {
                a += twoPi;
            }
            int k = Mathf.RoundToInt(a / twoPi * bins) % bins;
            if (radii[k] >= 0f && p.magnitude <= radii[k] + 1e-4f)
            {
                kept.Add(q);
            }
        }
        return kept;
    }

    /// <summary>Convex hull (monotone chain), counter-clockwise.</summary>
    static List<Vector2> Hull(List<Vector2> pts)
    {
        pts.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        var h = new List<Vector2>(pts.Count + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            int start = h.Count;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pass == 0 ? pts[i] : pts[pts.Count - 1 - i];
                while (h.Count >= start + 2 && CrossZ(h[h.Count - 2], h[h.Count - 1], p) <= 0f)
                {
                    h.RemoveAt(h.Count - 1);
                }
                h.Add(p);
            }
            h.RemoveAt(h.Count - 1);
        }
        return h;
    }

    static float CrossZ(Vector2 o, Vector2 a, Vector2 b)
    {
        return (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
    }

    /// <summary>Distance from <paramref name="o"/> (inside the hull) along <paramref name="d"/> to the hull's edge.</summary>
    static float RayToHull(List<Vector2> hull, Vector2 o, Vector2 d)
    {
        float best = 0f;
        for (int i = 0; i < hull.Count; i++)
        {
            Vector2 a = hull[i] - o, b = hull[(i + 1) % hull.Count] - o;
            Vector2 e = b - a;
            float den = d.x * e.y - d.y * e.x;
            if (Mathf.Abs(den) < 1e-12f)
            {
                continue;
            }
            float t = (a.x * e.y - a.y * e.x) / den;
            float sEdge = (a.x * d.y - a.y * d.x) / den;
            if (t > 0f && sEdge >= -1e-5f && sEdge <= 1f + 1e-5f)
            {
                best = Mathf.Max(best, t);
            }
        }
        return best;
    }

    static List<Vector2> Collect(IList<Vector3> verts, IList<bool> include, IList<int> tris,
        Vector3 c, Vector3 n, Vector3 u, Vector3 w, Settings s)
    {
        var pts = new List<Vector2>(256);
        float hh = Mathf.Max(0.001f, s.halfHeight);
        float maxR2 = s.maxRadius * s.maxRadius;
        int count = verts.Count;
        var h = new float[count];
        var x = new float[count];
        var y = new float[count];
        for (int i = 0; i < count; i++)
        {
            if (!include[i])
            {
                continue;
            }
            Vector3 d = verts[i] - c;
            h[i] = Vector3.Dot(d, n);
            x[i] = Vector3.Dot(d, u);
            y[i] = Vector3.Dot(d, w);
            if (h[i] >= -hh && h[i] <= hh && x[i] * x[i] + y[i] * y[i] <= maxR2)
            {
                pts.Add(new Vector2(x[i], y[i]));
            }
        }

        if (tris == null)
        {
            return pts;
        }

        float step = 0.004f;
        int triCount = tris.Count - tris.Count % 3;
        var cut = new Vector2[3];
        for (int t = 0; t < triCount; t += 3)
        {
            int a = tris[t], b = tris[t + 1], cc = tris[t + 2];
            if (a >= count || b >= count || cc >= count || !include[a] || !include[b] || !include[cc])
            {
                continue;
            }
            float lo = Mathf.Min(h[a], Mathf.Min(h[b], h[cc]));
            float hi = Mathf.Max(h[a], Mathf.Max(h[b], h[cc]));
            if (lo > hh || hi < -hh)
            {
                continue;
            }

            for (int plane = -1; plane <= 1; plane++)
            {
                float hk = plane * hh;
                if (lo > hk || hi < hk)
                {
                    continue;
                }
                int m = 0;
                m = Cross(a, b, hk, h, x, y, cut, m);
                m = Cross(b, cc, hk, h, x, y, cut, m);
                m = Cross(cc, a, hk, h, x, y, cut, m);
                if (m < 2)
                {
                    continue;
                }
                Vector2 p0 = cut[0], p1 = cut[1];
                int samples = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(p0, p1) / step), 1, 24);
                for (int k = 0; k <= samples; k++)
                {
                    Vector2 p = Vector2.Lerp(p0, p1, k / (float)samples);
                    if (p.sqrMagnitude <= maxR2)
                    {
                        pts.Add(p);
                    }
                }
            }
        }
        return pts;
    }

    static int Cross(int a, int b, float hk, float[] h, float[] x, float[] y, Vector2[] cut, int m)
    {
        float da = h[a] - hk, db = h[b] - hk;
        if (m >= 2 || (da > 0f) == (db > 0f) || Mathf.Approximately(da, db))
        {
            return m;
        }
        float t = da / (da - db);
        cut[m] = new Vector2(Mathf.Lerp(x[a], x[b], t), Mathf.Lerp(y[a], y[b], t));
        return m + 1;
    }

    /// <summary>Per-direction radius around <paramref name="offset"/>; -1 where the band holds no skin.</summary>
    static float[] Bin(List<Vector2> pts, Vector2 offset, int bins, Settings s, out int filled, out int loose)
    {
        var lists = new List<float>[bins];
        float twoPi = Mathf.PI * 2f;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector2 p = pts[i] - offset;
            float r = p.magnitude;
            float a = Mathf.Atan2(p.y, p.x);
            if (a < 0f)
            {
                a += twoPi;
            }
            int k = Mathf.RoundToInt(a / twoPi * bins) % bins;
            if (lists[k] == null)
            {
                lists[k] = new List<float>(8);
            }
            lists[k].Add(r);
        }

        var outer = new float[bins];
        var inner = new float[bins];
        var split = new bool[bins];
        int splitCount = 0;
        filled = 0;
        for (int k = 0; k < bins; k++)
        {
            outer[k] = inner[k] = -1f;
            List<float> list = lists[k];
            if (list == null || list.Count == 0)
            {
                continue;
            }
            filled++;
            list.Sort();
            outer[k] = list[list.Count - 1];
            inner[k] = outer[k];
            if (s.layerGap > 0f)
            {
                for (int j = 1; j < list.Count; j++)
                {
                    if (list[j] - list[j - 1] > s.layerGap)
                    {
                        inner[k] = list[j - 1];
                        split[k] = true;
                        splitCount++;
                        break;
                    }
                }
            }
        }

        // An inner layer must sit about as far out as the single-surface directions. Points deep inside don't count.
        if (splitCount > 0)
        {
            var single = new List<float>(bins);
            for (int k = 0; k < bins; k++)
            {
                if (outer[k] >= 0f && !split[k])
                {
                    single.Add(outer[k]);
                }
            }
            if (single.Count == 0)
            {
                for (int k = 0; k < bins; k++)
                {
                    if (inner[k] >= 0f)
                    {
                        single.Add(inner[k]);
                    }
                }
            }
            single.Sort();
            float median = single.Count > 0 ? single[single.Count / 2] : 0f;
            for (int k = 0; k < bins; k++)
            {
                if (split[k] && inner[k] < median * 0.6f)
                {
                    split[k] = false;
                    splitCount--;
                }
            }
        }

        // Only a partial outer layer is loose. One all the way around is the surface itself.
        bool looseLayer = s.tightestLayer || (filled > 0 && splitCount <= filled * s.looseLayerMaxCoverage);
        loose = looseLayer ? splitCount : 0;
        var radii = new float[bins];
        for (int k = 0; k < bins; k++)
        {
            radii[k] = looseLayer && split[k] ? inner[k] : outer[k];
        }
        return radii;
    }

    /// <summary>Fills empty directions by blending between the nearest filled ones.</summary>
    static void FillGaps(float[] radii)
    {
        int n = radii.Length;
        for (int k = 0; k < n; k++)
        {
            if (radii[k] >= 0f)
            {
                continue;
            }
            int back = 1, fwd = 1;
            while (back < n && radii[(k - back + n) % n] < 0f)
            {
                back++;
            }
            while (fwd < n && radii[(k + fwd) % n] < 0f)
            {
                fwd++;
            }
            float rb = radii[(k - back + n) % n];
            float rf = radii[(k + fwd) % n];
            radii[k] = Mathf.Lerp(rb, rf, back / (float)(back + fwd));
        }
    }

    static void Measure(float[] radii, out float width, out float depth, out float circumference)
    {
        int n = radii.Length;
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        circumference = 0f;
        Vector2 prev = Point(radii, n - 1);
        for (int k = 0; k < n; k++)
        {
            Vector2 p = Point(radii, k);
            minX = Mathf.Min(minX, p.x);
            maxX = Mathf.Max(maxX, p.x);
            minY = Mathf.Min(minY, p.y);
            maxY = Mathf.Max(maxY, p.y);
            circumference += Vector2.Distance(prev, p);
            prev = p;
        }
        depth = maxX - minX;
        width = maxY - minY;
    }

    /// <summary>Sample k as a 2D point: x along the reference direction, y along Cross(axis, reference).</summary>
    public static Vector2 Point(float[] radii, int k)
    {
        float a = k * Mathf.PI * 2f / radii.Length;
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radii[k];
    }

    /// <summary>The ring radius at an angle in radians from the reference direction.</summary>
    public static float RadiusAt(float[] radii, float angle)
    {
        int n = radii.Length;
        float twoPi = Mathf.PI * 2f;
        float f = Mathf.Repeat(angle, twoPi) / twoPi * n;
        int k0 = Mathf.FloorToInt(f) % n;
        int k1 = (k0 + 1) % n;
        return Mathf.Lerp(radii[k0], radii[k1], f - Mathf.Floor(f));
    }

    /// <summary>
    /// How far out something flat of the given half width must sit in a direction to clear the ring.
    /// </summary>
    public static float ReachAlong(float[] radii, float angle, float halfWidth)
    {
        Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 perp = new Vector2(-dir.y, dir.x);
        float best = 0f;
        int n = radii.Length;
        for (int k = 0; k < n; k++)
        {
            Vector2 p = Point(radii, k);
            float along = Vector2.Dot(p, dir);
            if (along <= 0f || Mathf.Abs(Vector2.Dot(p, perp)) > halfWidth)
            {
                continue;
            }
            best = Mathf.Max(best, along);
        }
        return Mathf.Max(best, RadiusAt(radii, angle));
    }

    /// <summary>A world-space point on the ring at the given angle and radius.</summary>
    public static Vector3 WorldPoint(Vector3 centre, Vector3 reference, Vector3 side, float radius, float angle)
    {
        return centre + (reference * Mathf.Cos(angle) + side * Mathf.Sin(angle)) * radius;
    }
}
