using System.Collections;
using System.Collections.Generic;
using RootMotion;
using UnityEngine;

/// <summary>
/// Damage settings for a weapon mod's damage collider. Field names must match the game's copy.
/// Leave <see cref="basePower"/> at 0 to use the older <see cref="ForceToApplyToPuppet"/> value.
/// </summary>
[CreateAssetMenu(menuName = "Damage Collider Stats")]
public class DamageColliderStats : ScriptableObject
{
    [LargeHeader("Hit Registration")]

    [Tooltip("Minimum collision impulse before this collider counts as a hit at all. Raise it to stop " +
             "light taps registering; lower it for a weapon that should hit easily.")]
    public float minimumImpulseToRegisterCollision = 4.0f;

    [Tooltip("Minimum relative velocity between the two colliders for a hit to register.")]
    public float minimumRelativeVelocityToRegisterCollision = 4.0f;

    [Tooltip("Minimum velocity of this object's own Rigidbody for a hit to register.")]
    public float minimumRigidbodyVelocityToRegisterCollision = 2.0f;

    [Tooltip("Impulse required before the enemy plays a visible damage reaction (as opposed to just " +
             "taking damage). Usually a little above the register threshold.")]
    public float minimumImpulseToCauseReaction = 8.0f;


    [LargeHeader("Force System")]

    [Tooltip("Impact power of this weapon before strength multipliers. Rough guide: knife 5, " +
             "baton or sword 10, fists 15, hammer 30. Leave at 0 to use ForceToApplyToPuppet below.")]
    public float basePower = 0f;

    [Tooltip("How strongly super strength amplifies this weapon's force. 1.0 is the default hero tier; " +
             "higher tiers scale up from there. Leave at 1 unless the weapon is meant to be unusual.")]
    public float strengthTierMultiplier = 1.0f;

    [Tooltip("Unpinning means weakening the enemy ragdoll on hit.")]
    public bool UnpinOnHit = true;
    public float UnpinPuppetAmount = 10.0f;

    [Tooltip("Multiplies the overall forces applied when hitting enemies. Keep this low to avoid physics issues.")]
    public bool AddForceMultiplier = false;
    public float ForceMultiplier = 1.0f;


    [LargeHeader("Damage")]

    [Tooltip("Adds extra damage for every collision.")]
    public bool doesAdditionalDamage = false;
    public float additionalDamage = 1.0f;

    [Tooltip("Multiplies the damage dealt to destructible objects.")]
    public float DestructibleDamageMultiplier = 1.0f;

    [Tooltip("Forces the enemy to react to the collision. Value can be 0, 1, or 2.")]
    public bool ForceEnemyDamageReaction = false;
    public int ForceEnemyDamageReactionInt = 0;


    [LargeHeader("Legacy Force System")]

    [Tooltip("Force to apply to the ragdoll puppet when this object hits an enemy. Still used as the " +
             "fallback when basePower is 0.")]
    public float ForceToApplyToPuppet = 10.0f;
    public float MaximumForceToApplyToPuppet = 1000.0f;

    [Tooltip("Force applied to non-enemy physics objects this collider hits.")]
    public float ForceToApplyToObject = 10.0f;
    public float MaximumForceToApplyToObject = 1000.0f;


    [LargeHeader("Explosion (optional)")]

    [Tooltip("Turn on to make this collider deal explosive area damage instead of a single contact hit. " +
             "Every field below is ignored unless this is on.")]
    public bool isExplosionForce;

    [Tooltip("Radius of the explosion in meters.")]
    public float explosionRadius = 3.0F;

    [Tooltip("Upward push on the explosion force. Higher values throw targets up instead of out.")]
    public float explosionUpwardsModifier = 1.0f;

    [Tooltip("Damage dealt to each target caught in the explosion.")]
    public int damagePerExplosionHit = 10;

    [Tooltip("Caps how many targets one explosion can affect, so a crowded scene cannot spike physics.")]
    public int maxTargetsFoundWithExplosion = 10;

    [Tooltip("Use Unity's AddExplosionForce instead of the game's directional force.")]
    public bool useAddExplosionForce = false;

    [Tooltip("Damage this explosion deals to the player if they are inside the radius.")]
    public float explosionDamageToPlayer = 5.0f;

    [Tooltip("Force this explosion applies to the player if they are inside the radius.")]
    public float explosionForceToPlayer = 100.0f;
}
