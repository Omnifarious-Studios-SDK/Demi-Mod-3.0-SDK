using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A moving object in a map mod, like a train, blimp, lift or floating platform, that follows waypoints.
/// The game moves it along a fixed path, so players can ride it, stand on it and web to it but can't push it.
/// Use a normal Rigidbody prop instead for anything players should be able to knock around.
/// </summary>
[DisallowMultipleComponent]
public class MovementLoopMod : MonoBehaviour
{
    public enum LoopStyle { Loop, PingPong, Once }

    [Header("Path")]

    [Tooltip("The points to travel between, in order.\n\nLeave empty to use this object's children as the " +
             "waypoints, top to bottom in the Hierarchy.\n\nPositions are read once when the map loads, so " +
             "children won't drag the path along when the object moves.")]
    public List<Transform> waypoints = new List<Transform>();

    [Tooltip("Travel speed in meters per second. 1 is a slow lift, 5 is a brisk boat, 20 is a fast train.")]
    public float speed = 5f;

    [Tooltip("Loop: run the path, then start over (good for a closed circuit).\n\nPingPong: run to the end, " +
             "then back the same way (good for a lift or a patrol).\n\nOnce: run the path one time and stop " +
             "at the last waypoint.")]
    public LoopStyle loopStyle = LoopStyle.Loop;

    [Tooltip("Seconds to wait at each waypoint. 0 means it never stops.")]
    public float pauseAtEachWaypoint = 0f;

    [Tooltip("Seconds to wait after the map loads before it starts moving.")]
    public float startDelay = 0f;

    [Header("Facing")]

    [Tooltip("Turn to face the direction of travel. Turn off for things that should keep their rotation, like a lift.")]
    public bool faceTravelDirection = true;

    [Tooltip("Turn speed in degrees per second. Low values give wide turns, high values snap around corners.")]
    public float turnDegreesPerSecond = 90f;

    [Tooltip("Extra yaw in degrees, applied after the turn.\n\nUse this if it moves backwards or sideways. " +
             "Forward is the model's +Z axis. Try 180, then 90 or -90.")]
    public float modelYawOffset = 0f;

    [Tooltip("Tilt to match climbs and dives instead of staying level. Good for a helicopter or plane.")]
    public bool pitchWithSlope = false;

    [Header("Player interaction")]

    [Tooltip("Let players grab it and ride along. They still can't move it. Turn off for things like hazards.")]
    public bool grabbable = true;

    [Header("Performance")]

    [Tooltip("Stop moving when the player is farther than this, in meters (0 means always move). " +
             "Saves performance on Quest. It picks up from where it stopped.")]
    public float simulateDistance = 0f;

#if UNITY_EDITOR
    void OnValidate()
    {
        if (speed < 0f) speed = 0f;
        if (turnDegreesPerSecond < 1f) turnDegreesPerSecond = 1f;
        if (pauseAtEachWaypoint < 0f) pauseAtEachWaypoint = 0f;
        if (startDelay < 0f) startDelay = 0f;
        if (simulateDistance < 0f) simulateDistance = 0f;
    }

    /// <summary>Draws the path in the Scene view.</summary>
    void OnDrawGizmos()
    {
        List<Vector3> points = GizmoPoints();
        if (points.Count == 0) return;

        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
        for (int i = 0; i < points.Count; i++)
        {
            Gizmos.DrawWireSphere(points[i], 0.35f);
            if (i > 0) Gizmos.DrawLine(points[i - 1], points[i]);
        }

        // Only draw the closing line when it loops.
        if (loopStyle == LoopStyle.Loop && points.Count > 2)
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.35f);
            Gizmos.DrawLine(points[points.Count - 1], points[0]);
        }

        Gizmos.color = new Color(0.2f, 1f, 0.4f, 1f);
        Gizmos.DrawWireCube(points[0], Vector3.one * 0.5f);   // start
    }

    List<Vector3> GizmoPoints()
    {
        var points = new List<Vector3>();

        if (waypoints != null && waypoints.Count > 0)
        {
            foreach (Transform t in waypoints)
                if (t != null) points.Add(t.position);

            return points;
        }

        foreach (Transform child in transform)
            points.Add(child.position);

        return points;
    }
#endif
}
