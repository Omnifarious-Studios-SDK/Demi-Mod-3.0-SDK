using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// A Hero Event (a simple mission) placed in a map mod. The game builds the real event from these values when the map loads.
/// Combat events spawn the waves in order and complete when the last one is cleared.
/// Hook the UnityEvents up to your own map objects, like opening a door when the event completes.
/// </summary>
[DisallowMultipleComponent]
public class HeroEventMod : MonoBehaviour
{
    public enum EventKind { Combat, ReachPoint }
    public enum Activation { OnPlayerEnter, Instant }

    [Header("Event")]
    [Tooltip("Combat: enemies spawn and you defeat them. ReachPoint: reach a point (or a path of points).")]
    public EventKind eventKind = EventKind.Combat;

    [Header("Activation")]
    [Tooltip("OnPlayerEnter: starts when the player enters the trigger radius below. Instant: starts as soon as the map loads.")]
    public Activation activation = Activation.OnPlayerEnter;

    [Tooltip("Trigger radius in meters for OnPlayerEnter. The game builds a sphere trigger here.")]
    [Min(0.5f)] public float triggerRadius = 8f;

    /// <summary>One line of a wave: which base-game enemy, and how many of it.</summary>
    [System.Serializable]
    public class WaveEnemy
    {
        [Tooltip("Base-game enemy type, by name (the inspector shows a dropdown). Unknown names are skipped at load.")]
        public string enemyType = "AgentMelee";

        [Tooltip("How many of this enemy spawn in the wave.")]
        [Min(1)] public int count = 1;
    }

    /// <summary>One wave: every listed enemy spawns together; the next wave starts once all of them are defeated.</summary>
    [System.Serializable]
    public class EnemyWave
    {
        public List<WaveEnemy> enemies = new List<WaveEnemy>();
    }

    [Header("Combat: waves of enemies to defeat")]
    [Tooltip("The waves, in order. Each wave lists enemy types and counts, e.g. Wave 1: 1 Melee Agent, 2 Ninjas. " +
             "The next wave spawns after the previous one is cleared; the event completes after the last.")]
    public List<EnemyWave> waves = new List<EnemyWave>();

    // Older settings, read by the game only when the wave list above is empty. Not shown in the inspector.
    [Min(1)] public int waveCount = 1;
    [Min(1)] public int enemiesPerWave = 3;
    public List<string> enemyTypes = new List<string> { "AgentMelee" };

    [Tooltip("Spawn enemies at the child Transforms of this object (add empty 'Spawn Point' children and " +
             "position them). If off or none exist, the game scatters enemies around the player.")]
    public bool useChildSpawnPoints = false;

    [Header("Reach Point: points to reach")]
    [Tooltip("Each waypoint is a child Transform of this object (use 'Add Waypoint'). With no children, " +
             "this object's own position is the single point to reach.")]
    [Min(0.5f)] public float waypointRadius = 3f;

    [Tooltip("If on, waypoints must be reached in order (a path). If off, any order counts.")]
    public bool requireInOrder = true;

    [Header("Reactions: hook these up to your own map objects")]
    [Tooltip("Invoked when the event activates (player entered / instant start).")]
    public UnityEvent onEventStarted;

    [Tooltip("Invoked each time a wave is cleared, including the last one (just before On Event Completed).")]
    public UnityEvent onWaveCleared;

    [Tooltip("Invoked when every wave is defeated and the event completes.")]
    public UnityEvent onEventCompleted;

/// <summary>A freshly added Combat event starts with one wave of three melee agents.</summary>
    void Reset()
    {
        waves = new List<EnemyWave>
        {
            new EnemyWave { enemies = new List<WaveEnemy> { new WaveEnemy { enemyType = "AgentMelee", count = 3 } } }
        };
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (eventKind == EventKind.ReachPoint)
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.6f);
            bool any = false;
            foreach (Transform t in transform) { Gizmos.DrawWireSphere(t.position, waypointRadius); any = true; }
            if (!any) Gizmos.DrawWireSphere(transform.position, waypointRadius);
        }
        else if (activation == Activation.OnPlayerEnter)
        {
            Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, triggerRadius);
        }
    }
#endif
}
