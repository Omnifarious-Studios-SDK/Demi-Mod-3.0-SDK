using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Belt area and holster slots on an avatar or enemy, used by the game to holster weapons and gadgets on the body.
/// </summary>
[DisallowMultipleComponent]
public class ModBeltData : MonoBehaviour
{
    /// <summary>A holster position on the belt, placed from normalized fractions of the belt size.</summary>
    [Serializable]
    public class BeltSlot
    {
        [Tooltip("Holster slot name, e.g. 'Front Center', 'Right Hip', 'Back Left'.")]
        public string slotName = "Slot";

        [Tooltip("Left/right on the belt: -1 is the left edge, 0 the center, +1 the right edge.")]
        [Range(-1.4f, 1.4f)] public float rightFrac;

        [Tooltip("Front/back on the belt: -1 is the back, 0 the sides, +1 the front.")]
        [Range(-1.4f, 1.4f)] public float forwardFrac;

        [Tooltip("The holster anchor. Placed from the fractions above and the belt size.")]
        public Transform anchor;
    }

    [Tooltip("Center of the belt line. Holstered props are placed relative to it. " +
             "Move or rotate it to shift the whole belt.")]
    public Transform beltCenter;

    [Tooltip("Width of the hips at the belt line, in meters.")]
    public float beltWidth = 0.30f;

    [Tooltip("Front to back thickness of the body at the belt line, in meters.")]
    public float beltDepth = 0.22f;

    [Tooltip("Height of the belt line above the avatar root.")]
    public float beltHeight;

    [Tooltip("Holster slots around the belt. Edit, add or remove them, then press 'Apply Layout' to " +
             "move the anchors. Each one faces away from the body.")]
    public List<BeltSlot> slots = new List<BeltSlot>();

    [Tooltip("The body outline at the belt line: one radius per direction around beltCenter's up axis, in " +
             "beltCenter's local units, starting at beltCenter.forward and turning toward " +
             "beltCenter.right. Filled in from the mesh by the belt detector.")]
    public float[] waistRing;

    [Tooltip("Gap between the body outline and the holsters, in meters.")]
    public float beltClearance = 0.01f;

    /// <summary>True when a waist ring is stored.</summary>
    public bool HasRing => beltCenter != null && waistRing != null && waistRing.Length >= 8;

    /// <summary>World point on the waist ring at an angle in radians, pushed out by <paramref name="extra"/> meters.</summary>
    public Vector3 RingPoint(float angle, float extra)
    {
        if (!HasRing) return beltCenter != null ? beltCenter.position : Vector3.zero;
        float s = Mathf.Abs(beltCenter.lossyScale.x);
        float r = BodyRingSlicer.RadiusAt(waistRing, angle) * s + extra;
        return BodyRingSlicer.WorldPoint(beltCenter.position, beltCenter.forward, beltCenter.right, r, angle);
    }

#if UNITY_EDITOR
    // Draws the belt and holster slots when selected.
    private void OnDrawGizmosSelected()
    {
        if (beltCenter == null) return;

        Vector3 c = beltCenter.position;
        Vector3 right = beltCenter.right;
        Vector3 fwd = beltCenter.forward;
        float hw = beltWidth * 0.5f, hd = beltDepth * 0.5f;
        const int seg = 48;

        if (HasRing)
        {
            // Yellow is the body outline, green is where the belt and holsters sit.
            for (int pass = 0; pass < 2; pass++)
            {
                Gizmos.color = pass == 0 ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.3f, 1f, 0.4f, 0.95f);
                float extra = pass == 0 ? 0f : beltClearance;
                Vector3 prevR = RingPoint(0f, extra);
                for (int i = 1; i <= seg; i++)
                {
                    Vector3 p = RingPoint(i / (float)seg * Mathf.PI * 2f, extra);
                    Gizmos.DrawLine(prevR, p);
                    prevR = p;
                }
            }
        }
        else
        {
            // No ring yet, so draw an ellipse from width and depth.
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Vector3 prev = c + right * hw;
            for (int i = 1; i <= seg; i++)
            {
                float a = (i / (float)seg) * Mathf.PI * 2f;
                Vector3 p = c + right * (Mathf.Cos(a) * hw) + fwd * (Mathf.Sin(a) * hd);
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }

        // Slot anchors and the way they face.
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 1f);
        if (slots != null)
            foreach (var s in slots)
            {
                if (s == null || s.anchor == null) continue;
                Gizmos.DrawSphere(s.anchor.position, beltWidth * 0.05f);
                Gizmos.DrawLine(s.anchor.position, s.anchor.position + s.anchor.forward * (beltDepth * 0.4f));
            }
    }
#endif
}
