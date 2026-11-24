using System;
using UnityEngine;

/// <summary>
/// Forearm and wrist size on both arms, so wrist attachments like the DemiGauntlet sit on the arm instead of inside it.
/// </summary>
[DisallowMultipleComponent]
public class ModWristData : MonoBehaviour
{
    /// <summary>One point on an arm: an anchor on the bone and the arm's thickness there.</summary>
    [Serializable]
    public class ArmPoint
    {
        public string label;

        [Tooltip("Anchor on the arm bone. Forward points toward the hand, up points outward.")]
        public Transform anchor;

        [Tooltip("Arm thickness here as a radius in meters, so attachments clear the arm.")]
        public float radius = 0.04f;

        [Tooltip("The arm outline here: one radius per direction around the anchor's forward axis, in the " +
                 "anchor's local units, starting at anchor.up and turning toward " +
                 "Cross(anchor.forward, anchor.up). Filled in from the mesh by the wrist detector.")]
        public float[] ring;

        /// <summary>True when an outline is stored.</summary>
        public bool HasRing => anchor != null && ring != null && ring.Length >= 8;

        /// <summary>World point on the outline at an angle in radians from anchor.up, pushed out by <paramref name="extra"/> meters.</summary>
        public Vector3 RingPoint(float angle, float extra)
        {
            float s = Mathf.Abs(anchor.lossyScale.x);
            float r = BodyRingSlicer.RadiusAt(ring, angle) * s + extra;
            return BodyRingSlicer.WorldPoint(anchor.position, anchor.up, Vector3.Cross(anchor.forward, anchor.up), r, angle);
        }
    }

    [Header("Left arm")]
    public ArmPoint leftForearm = new ArmPoint { label = "Left Forearm" };
    public ArmPoint leftWrist = new ArmPoint { label = "Left Wrist" };
    [Tooltip("Left elbow to wrist length, in meters.")]
    public float leftForearmLength;

    [Header("Right arm")]
    public ArmPoint rightForearm = new ArmPoint { label = "Right Forearm" };
    public ArmPoint rightWrist = new ArmPoint { label = "Right Wrist" };
    [Tooltip("Right elbow to wrist length, in meters.")]
    public float rightForearmLength;

    [Tooltip("Gap between the wrist outline and a wrist attachment like the DemiGauntlet watch, in meters.")]
    public float watchClearance = 0.004f;

    /// <summary>All four arm points.</summary>
    public ArmPoint[] AllPoints() => new[] { leftForearm, leftWrist, rightForearm, rightWrist };

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        foreach (var p in AllPoints())
        {
            if (p == null || p.anchor == null) continue;
            if (p.HasRing)
            {
                // Yellow is the arm outline, green is where a wrist attachment sits.
                const int seg = 36;
                for (int pass = 0; pass < 2; pass++)
                {
                    Gizmos.color = pass == 0 ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.3f, 1f, 0.4f, 0.95f);
                    float extra = pass == 0 ? 0f : watchClearance;
                    Vector3 prev = p.RingPoint(0f, extra);
                    for (int i = 1; i <= seg; i++)
                    {
                        Vector3 q = p.RingPoint(i / (float)seg * Mathf.PI * 2f, extra);
                        Gizmos.DrawLine(prev, q);
                        prev = q;
                    }
                }
                Gizmos.color = new Color(0.4f, 1f, 0.7f, 0.9f);
                Gizmos.DrawLine(p.anchor.position, p.RingPoint(0f, watchClearance + 0.01f));
                continue;
            }
            if (p.radius <= 0f) continue;
            Gizmos.color = new Color(0.4f, 1f, 0.7f, 0.9f);
            DrawRing(p.anchor.position, p.anchor.forward, p.radius);
            // Short line showing which way the gauntlet faces.
            Gizmos.DrawLine(p.anchor.position, p.anchor.position + p.anchor.up * (p.radius * 1.6f));
        }
    }

    static void DrawRing(Vector3 center, Vector3 normal, float radius)
    {
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        normal.Normalize();
        Vector3 a = Vector3.Cross(normal, Vector3.up);
        if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(normal, Vector3.right);
        a.Normalize();
        Vector3 b = Vector3.Cross(normal, a).normalized;
        Vector3 prev = center + a * radius;
        const int seg = 20;
        for (int i = 1; i <= seg; i++)
        {
            float ang = i / (float)seg * Mathf.PI * 2f;
            Vector3 pnt = center + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * radius;
            Gizmos.DrawLine(prev, pnt);
            prev = pnt;
        }
    }
#endif
}
