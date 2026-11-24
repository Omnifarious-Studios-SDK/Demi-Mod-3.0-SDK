using UnityEngine;

/// <summary>Marks a wall that flashes a shield where something hits it hard. The game spawns the flash.</summary>
public class WallShieldGenerator : MonoBehaviour
{
    [Tooltip("Fallback facing for the flash when the hit has no usable contact normal.")]
    public Quaternion correctedRotation = Quaternion.identity;

    // Game layers: Default 0, Player 8, Enemy 9, EnemyProjectile 12, Hand 23, Grabbable 26, Ragdoll 31.
    // Layer 12 has no name in this project but is the game's projectile layer.
    public const int DefaultShieldLayersMask = unchecked((int)2222985985u);

    [Tooltip("What makes the wall flash when it hits the wall: players, hands, enemies, ragdolls, enemy projectiles and " +
             "grabbed objects by default. Leave as is unless you want fewer things to trigger it.")]
    public LayerMask layersThatGenerateShields = DefaultShieldLayersMask;
}
