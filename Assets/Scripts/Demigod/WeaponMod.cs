using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

public class WeaponMod : MonoBehaviour
{
    public WeaponType weaponType = WeaponType.None;
    
    public WeaponAbility weaponAbility = WeaponAbility.None;

    public Rigidbody Rigidbody;
    public DamageCollider damageCollider;

    public List<Collider> colliders;
    
    public WeaponModel weaponModel;
    
    public bool isStabbingWeapon;
    public List<Collider> stabColliders;
    public Transform stabTip;
    public Transform stabBase;

    public bool isArcWaveWeapon = false;
    public Transform arcWaveTracker;

    public Transform flyingForwardTransform;
    
    public bool dynamicGrabbable = false;
    
    public List<ModPosableGrabPoint> modPosableGrabPoints;

    // Grab point used for Force Grabs and grabbing from the Utility Belt.
    public List<ModPosableGrabPoint> mainGrabPoints = new List<ModPosableGrabPoint>();
    
    public GameObject infusionMesh;
    
    [Tooltip("Unpinning means weakening the enemy ragdoll.")]
    public bool UnpinOnHit = true;
    public float UnpinPuppetAmount = 100.0f;
    
    [Tooltip("Force to apply to the ragdoll puppet when this object hits an enemy.")]
    public float ForceToApplyToPuppet = 10.0f;
    public float MaximumForceToApplyToPuppet = 1000.0f;
    
    [Tooltip("Multiplies the overall forces applied when hitting enemies. Keep this low to avoid physics issues.")]
    public bool AddForceMultiplier = false;
    public float ForceMultiplier = 1.0f;
    
    [Tooltip("Adds extra damage for every collision.")]
    public bool doesAdditionalDamage = false;
    public float additionalDamage = 1.0f;

    [Tooltip("Multiplies the damage dealt to destructible objects.")]
    public float DestructibleDamageMultiplier = 1.0f;
    
    [Tooltip("Forces the enemy to react to the collision. Value can be 0, 1, or 2.")]
    public bool ForceEnemyDamageReaction = false;
    public int ForceEnemyDamageReactionInt = 0;

    // Field names match the game's WeaponMod so mods load by name.
    [Tooltip("How hard a swing of this weapon hits, 1-6 (a bare fist is 3). Super strength adds on top. " +
             "-1 uses the default for the Weapon Type.")]
    public int hitStrength = -1;

    /// <summary>Hit Strength the game uses: this weapon's own value (1-6), else the Weapon Type default.</summary>
    public int ResolvedHitStrength => hitStrength >= 1 ? Mathf.Clamp(hitStrength, 1, 6) : DefaultHitStrength(weaponType);

    /// <summary>Default Hit Strength per Weapon Type. Must match the game's WeaponMod.DefaultHitStrength.</summary>
    public static int DefaultHitStrength(WeaponType type)
    {
        switch (type)
        {
            case WeaponType.Kunai:
            case WeaponType.CombatKnife:
            case WeaponType.Shield:
                return 3;
            case WeaponType.Sword:
            case WeaponType.ClassicKatana:
            case WeaponType.TechKatana:
            case WeaponType.HeroBaton:
            case WeaponType.Staff:
            case WeaponType.Spear:
                return 4;
            case WeaponType.LightHammer:
                return 5;
            case WeaponType.WarHammer:
                return 6;
            case WeaponType.Grenade:
                return 2;
            default:
                return 3;
        }
    }

    /// <summary>Default weight in kg per Weapon Type, written to the Rigidbody when the weapon is made.</summary>
    public static float DefaultWeight(WeaponType type)
    {
        switch (type)
        {
            case WeaponType.Kunai:
            case WeaponType.CombatKnife:
            case WeaponType.Grenade:
                return 0.5f;
            case WeaponType.Spear:
            case WeaponType.Staff:
                return 2.5f;
            case WeaponType.LightHammer:
                return 3f;
            case WeaponType.Shield:
                return 4f;
            case WeaponType.WarHammer:
                return 6f;
            default:
                return 1.5f;
        }
    }

    /// <summary>Default damage multiplier against breakable objects per Weapon Type.</summary>
    public static float DefaultDamageToObjects(WeaponType type)
    {
        switch (type)
        {
            case WeaponType.Kunai:
            case WeaponType.CombatKnife:
                return 3f;
            case WeaponType.HeroBaton:
            case WeaponType.Staff:
                return 4f;
            case WeaponType.Spear:
                return 5f;
            case WeaponType.LightHammer:
                return 10f;
            case WeaponType.Sword:
            case WeaponType.ClassicKatana:
            case WeaponType.TechKatana:
            case WeaponType.WarHammer:
            case WeaponType.Shield:
                return 7f;
            default:
                return 1f;
        }
    }

    /// <summary>Weapon types that stab by default (blades and spears).</summary>
    public static bool StabsByDefault(WeaponType type)
    {
        return type == WeaponType.Sword || type == WeaponType.Kunai || type == WeaponType.CombatKnife
            || type == WeaponType.ClassicKatana || type == WeaponType.TechKatana || type == WeaponType.Spear;
    }

    /// <summary>Weapon types the SDK builds as guns.</summary>
    public static bool IsFirearm(WeaponType type)
    {
        return type == WeaponType.Pistol || type == WeaponType.DemigodPistol || type == WeaponType.AssaultRifle;
    }


    [Header("Held grip (reserved: enemies do not use mod weapons yet)")]

    [Tooltip("The center of the handle, where the middle of a closed fist " +
             "goes.\n\nAdd an empty child inside the grip where the palm " +
             "goes and drag it here.\n\nThe game lines the weapon up to " +
             "this point. If it is empty the game uses the weapon's root, " +
             "which is usually not where the handle is.")]
    public Transform gripPoint;

    [Tooltip("Optional: where the index finger sits on the " +
             "trigger. The enemy AI hooks the index finger " +
             "here instead of curling it with the others.")]
    public Transform triggerPoint;

    [Tooltip("Two-handed weapons only: where the off hand goes, like the foregrip.\n\nThe " +
             "game puts the off hand here and curls its fingers onto the weapon. " +
             "Leave empty for a one-handed weapon.")]
    public Transform leftHandGrip;

    [Tooltip("Turn on for a weapon that needs both hands, like a rifle or launcher. " +
             "Left Hand Grip must be set too, or the off hand has nowhere to go.")]
    public bool twoHanded = false;


    [Header("Explosive (optional)")]

    [Tooltip("Turn on to make this weapon explode. Every field below is ignored " +
             "unless this is on.\n\nWorks for a rocket hammer (Impact), a thrown " +
             "grenade (Timer), or a mine (Proximity). The blast hurts enemies, " +
             "destructible objects, and you if you are inside the radius.")]
    public bool isExplosive = false;

    [Tooltip("What sets it off.\n\nImpact: explodes where it hits, " +
             "on top of its normal damage. A rocket hammer.\n\nTimer: " +
             "explodes when the fuse runs out, wherever it is. A " +
             "grenade.\n\nProximity: explodes when something comes " +
             "within the Proximity Radius. A mine. It arms after " +
             "Arm Delay so it can't go off in your hand.")]
    public WeaponModExplosiveTrigger explosiveTrigger = WeaponModExplosiveTrigger.Impact;

    [Tooltip("Radius of the blast in meters. Damage falls off with distance from the hit point, so a " +
             "target at the edge takes very little.")]
    public float explosionRadius = 3.0f;

    [Tooltip("Damage dealt at the center of the blast, before distance falloff.")]
    public int damagePerExplosionHit = 10;

    [Tooltip("Upward push on the blast force. Higher values throw enemies up instead of out.")]
    public float explosionUpwardsModifier = 1.0f;

    [Tooltip("Most things one blast can affect, to keep physics cheap in crowded scenes. " +
             "10 is a good default.")]
    public int maxTargetsFoundWithExplosion = 10;

    [Tooltip("Use Unity's AddExplosionForce instead of the game's directional force. Off usually feels better. " +
             "Try it on if the blast should scatter loose props.")]
    public bool useAddExplosionForce = false;

    [Tooltip("Damage the blast does to the player inside the radius.")]
    public float explosionDamageToPlayer = 5.0f;

    [Tooltip("Force the blast applies to the player inside the radius.")]
    public float explosionForceToPlayer = 100.0f;

    [Tooltip("Minimum seconds between two blasts from this weapon, " +
             "so one swing can't go off several times.")]
    public float minTimeBetweenExplosions = 0.35f;

    [Tooltip("Optional: your own explosion VFX prefab, spawned at the hit point. Leave empty and the game " +
             "uses its own effect. The blast sound always comes from the game.")]
    public GameObject explosionEffect;

    [Tooltip("Destroy this object once it explodes. On for a grenade " +
             "or mine, off for a weapon you keep swinging.")]
    public bool consumedOnExplode = false;


    [Header("Explosive: Timer")]

    [Tooltip("Seconds on the countdown, for the Timer trigger.")]
    public float fuseSeconds = 3.0f;

    [Tooltip("When the countdown starts.\n\nOff (default): " +
             "when you throw it.\n\nOn: when you pick it " +
             "up, so you can cook it in your hand. It goes " +
             "off whether or not you throw it.")]
    public bool fuseStartsWhenHeld = false;


    [Header("Explosive: Proximity")]

    [Tooltip("How close something must get before a Proximity explosive " +
             "goes off, in meters.\n\nIt can't be larger than the " +
             "blast radius. In the Scene view the orange sphere is " +
             "the blast and the cyan sphere is the sensor.")]
    public float proximityRadius = 2.0f;

    [Tooltip("Enemies set off the proximity sensor.")]
    public bool proximityTriggersOnEnemies = true;

    [Tooltip("The player sets off the proximity " +
             "sensor. Off by default.")]
    public bool proximityTriggersOnPlayer = false;

    [Tooltip("Seconds after arming before a Timer or Proximity explosive " +
             "can go off, so it doesn't blow up in your hand.")]
    public float armDelay = 0.5f;


    [Header("Explosive: Sticking")]

    [Tooltip("What this does when it touches something.\n\n" +
             "None: normal physics, it bounces and rolls.\n\n" +
             "Stick To Objects: sticks to walls, floors and props. A placed mine.\n\n" +
             "Stick To Enemies: sticks to enemies until it goes off. A sticky grenade.\n\n" +
             "Stick To Both: sticks to whatever it touches first.")]
    public WeaponModExplosiveAttach attachOnContact = WeaponModExplosiveAttach.None;


    [Header("Explosive: Held / Armed Look")]

    [Tooltip("Optional: an object shown only while the explosive is held, like a lit fuse. " +
             "Put it under this prefab and leave it disabled. The game turns it on and off.")]
    public GameObject heldVisual;

    [Tooltip("Optional: an object shown only while the explosive " +
             "is armed, like a blinking red light. Put it under " +
             "this prefab and leave it disabled.")]
    public GameObject armedVisual;

    [Tooltip("Blink the armed object on and off instead of leaving it lit.")]
    public bool blinkArmedVisual = true;

    [Tooltip("Seconds between blinks.")]
    public float blinkInterval = 0.5f;

    [Tooltip("Blink faster as the fuse runs " +
             "out. Timer trigger only.")]
    public bool blinkSpeedsUpWithFuse = true;

    [Tooltip("Optional: a beep played on each blink while armed. The game adds the AudioSource.")]
    public AudioClip armedBeepClip;


    public UnityEvent OnSocketedEvent;
    public UnityEvent OnUnsocketedEvent;

    public UnityEvent OnGrabbedEvent;
    public UnityEvent OnReleasedEvent;

    // Fired by the weapon's own hits. Only the player holding or throwing the weapon runs them.
    [Tooltip("Runs when the weapon hits anything at or above Collision Event Min Impulse (e.g. play a sound, spawn sparks).")]
    public UnityEvent OnCollisionEvent;
    [Tooltip("Runs when the weapon hits an enemy at or above Collision Event Min Impulse.")]
    public UnityEvent OnHitEnemyEvent;
    [Tooltip("How hard a hit must be before the collision events run.")]
    public float collisionEventMinImpulse = 4.0f;
    [Tooltip("Minimum seconds between two runs of the same collision event.")]
    public float collisionEventCooldown = 0.15f;

#if UNITY_EDITOR
    /// <summary>Keeps values in range, including the proximity radius inside the blast radius.</summary>
    void OnValidate()
    {
        if (explosionRadius < 0.1f) explosionRadius = 0.1f;
        if (proximityRadius < 0.1f) proximityRadius = 0.1f;
        if (proximityRadius > explosionRadius) proximityRadius = explosionRadius;
        if (fuseSeconds < 0.1f) fuseSeconds = 0.1f;
        if (armDelay < 0f) armDelay = 0f;
        if (blinkInterval < 0.02f) blinkInterval = 0.02f;
    }

    /// <summary>Draws the grip points, blast radius and proximity sensor.</summary>
    void OnDrawGizmosSelected()
    {
        if (gripPoint != null)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 1f);
            Gizmos.DrawWireSphere(gripPoint.position, 0.035f);
        }

        if (triggerPoint != null)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 1f);
            Gizmos.DrawWireSphere(triggerPoint.position, 0.012f);
        }

        if (leftHandGrip != null)
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);
            Gizmos.DrawWireSphere(leftHandGrip.position, 0.035f);
            if (gripPoint != null) Gizmos.DrawLine(gripPoint.position, leftHandGrip.position);
        }

        if (!isExplosive) return;

        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, explosionRadius);

        if (explosiveTrigger != WeaponModExplosiveTrigger.Proximity) return;

        Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, Mathf.Min(proximityRadius, explosionRadius));
    }
#endif
}

/// <summary>What sets a <see cref="WeaponMod"/> explosive off. Only add new values at the end, mods store them as numbers.</summary>
public enum WeaponModExplosiveTrigger
{
    Impact,
    Timer,
    Proximity
}

/// <summary>What an explosive does when it touches something. Only add new values at the end.</summary>
public enum WeaponModExplosiveAttach
{
    None,
    StickToObjects,
    StickToEnemies,
    StickToBoth
}

public enum WeaponAbility
{
    None,
    ArcWave, 
    StabAnything,
    Teleport,
    Recall,
    BounceAndRecall,
    Force
}
