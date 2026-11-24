using UnityEngine;

/// <summary>
/// Gun settings for weapon mods (Pistol, Demigod Pistol, Assault Rifle). The game turns this into a full gun at runtime.
/// </summary>
// Only the muzzle and grip point are required, and the SDK places both automatically.
// Anything left empty or at 0 uses the game's default for that gun type.
// The muzzle's +Z is the fire direction and +Y is up.
[DisallowMultipleComponent]
public class FirearmMod : MonoBehaviour
{
    public enum FireMode { Single, Automatic }

    [Header("Required transforms")]
    [Tooltip("Bullets fire from here, along its +Z (forward). Auto-placed at the barrel muzzle.")]
    public Transform muzzle;

    [Tooltip("Where the primary (trigger) hand grips. Auto-placed at the handle the hand wraps.")]
    public Transform gripPoint;

    [Header("Optional transforms")]
    [Tooltip("Off-hand foregrip for two-handed guns. Leave empty for pistols.")]
    [HideInInspector] public Transform stabilizerGrip;

    [Tooltip("Optional muzzle flash object shown when firing. Leave empty for the game's default.")]
    public GameObject muzzleFlash;

    [Tooltip("Where the muzzle flash and smoke spawn. Auto-placed at the muzzle.")]
    public Transform muzzleFlashPoint;

    [Tooltip("Where spent casings eject. Auto-placed near the chamber. Leave empty to skip casing effects.")]
    public Transform shellEjectPoint;

    [Header("Optional FX / sound (leave blank to use the game's default)")]
    [Tooltip("Played on fire. Leave empty for the game's default gunshot.")]
    public AudioClip fireSound;

    [Tooltip("Played on reload. Leave empty for the game's default reload sound.")]
    public AudioClip reloadSound;

    [Header("Optional recoil (0 uses the game default)")]
    [Tooltip("Recoil kick strength on fire. 0 leaves the game's default recoil for this gun class.")]
    public float recoilKick = 0f;

    [Header("Fire feel")]
    public FireMode fireMode = FireMode.Single;

    [Tooltip("Rounds per minute. The game converts this to its fire cooldown (60 / rpm).")]
    public float roundsPerMinute = 450f;

    [Tooltip("Bullet speed in m/s, used for tracers.")]
    public float bulletSpeed = 80f;

    [Tooltip("Maximum effective range in meters.")]
    public float range = 100f;

    [Tooltip("Damage per shot. 25 hits as hard as the game's own pistol; 50 is twice as hard.")]
    public float damage = 25f;

    // Reserved for a future magazine system. Mod guns have unlimited ammo for now.
    [Tooltip("Rounds per magazine. Not used yet, " +
             "mod guns have unlimited ammo.")]
    [HideInInspector] public int clipSize = 12;

    [Tooltip("Not used yet, mod guns " +
             "have unlimited ammo.")]
    [HideInInspector] public bool requiresAmmo = false;

    [Tooltip("Not used yet.")]
    [HideInInspector] public bool requiresChamberedBullet = false;

    /// <summary>Fire cooldown in seconds derived from <see cref="roundsPerMinute"/>.</summary>
    public float Cooldown => roundsPerMinute > 1f ? 60f / roundsPerMinute : 0.1f;
}
