using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DamageCollider : MonoBehaviour
{
    // The game fills every field below from the WeaponMod when the weapon loads, so none of them are edited here.
    // They stay serialized so weapons built with older versions load unchanged.
    [HideInInspector] public DamageColliderStats defaultDamageColliderStats;
    
    [HideInInspector] public Rigidbody thisRigidbody;
    
    [HideInInspector] public bool isWeapon = false;
    [HideInInspector] public WeaponType weaponType = WeaponType.None;
    [HideInInspector] public GameObject weaponInfusion;
    [HideInInspector] public WeaponAbility weaponAbility;
}


// Must match the game's WeaponType exactly. Mods store the value as a number, so only add new entries at the end.
public enum WeaponType
{
    None = 0,
    Sword = 1,
    Shield = 2,
    Kunai = 3,
    CombatKnife,
    ClassicKatana,
    TechKatana,
    WarHammer,
    LightHammer,
    HeroBaton,
    Pistol,
    DemigodPistol,
    AssaultRifle,
    Bow,
    DemigodBow,
    Staff,
    Spear,
    Grenade,
    GrappleGun,
    Unused,
    LaserRifle,
    HeavyLaserCannon
}