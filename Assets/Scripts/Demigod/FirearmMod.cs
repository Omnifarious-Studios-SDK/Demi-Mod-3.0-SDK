using UnityEngine;

/// <summary>
/// Everything the game needs to turn a weapon mod into a working gun (Pistol / Demigod Pistol / Assault Rifle).
///
/// This component only holds settings. When the mod loads, the game's own FirearmMod reads them and builds the real gun:
/// bullets, sounds, recoil, haptics, magazines and the ammo pouch on the player's belt.
///
/// Only <see cref="muzzle"/> and <see cref="gripPoint"/> are needed, and Setup Firearm places both. Anything left empty (or
/// at 0) uses the game's default, so a gun with no sounds or effects of its own still works.
///
/// The muzzle's blue arrow (+Z) is the direction the gun fires; its green arrow (+Y) is the top of the gun.
///
/// Field names and enum order must match the game's copy. Add new fields at the end and give them a default that keeps
/// mods built before them working the same way.
/// </summary>
[DisallowMultipleComponent]
public class FirearmMod : MonoBehaviour
{
    public enum FireMode { Single, Automatic }

    /// <summary>How the player takes the magazine out. Add new values at the end only.</summary>
    public enum MagazineRelease { PullOut, Button, PullOutOrButton }

    [Header("Required transforms")]
    [Tooltip("Bullets leave from here, along the blue arrow (+Z). Setup Firearm places it at the end of the barrel.")]
    public Transform muzzle;

    [Tooltip("Where the trigger hand holds the gun. Setup Firearm places it in the middle of the handle.")]
    public Transform gripPoint;

    [Header("Optional transforms")]
    [Tooltip("Where the second hand holds a two-handed gun, such as the handguard of a rifle. While both hands hold it the gun " +
             "is steadier and kicks less. Leave empty for a one-handed gun.")]
    public Transform stabilizerGrip;

    [Tooltip("Your own muzzle flash, switched on for a moment with every shot. Leave empty for no flash, like the game's own guns.")]
    public GameObject muzzleFlash;

    [Tooltip("Where the muzzle flash appears. Leave empty to use the muzzle.")]
    public Transform muzzleFlashPoint;

    [Tooltip("Where empty casings fly out. They leave along the red arrow (+X). Leave empty for no casings.")]
    public Transform shellEjectPoint;

    [Header("Optional FX / sound")]
    [Tooltip("Played with every shot. Leave empty to use the game's gunshot.")]
    public AudioClip fireSound;

    [Tooltip("Reload sound: played when a magazine goes in (unless Magazine Insert Sound is set) and when the slide moves. " +
             "Leave empty to use the game's sound.")]
    public AudioClip reloadSound;

    [Header("Optional recoil")]
    [Tooltip("How hard the gun kicks, compared to the game's pistol. 2 is twice as hard. 0 uses the game's kick.")]
    public float recoilKick = 0f;

    [Header("Fire feel")]
    [Tooltip("Single fires once per trigger pull. Automatic keeps firing while the trigger is held.")]
    public FireMode fireMode = FireMode.Single;

    [Tooltip("The most shots the gun can fire in a minute.")]
    public float roundsPerMinute = 450f;

    [Tooltip("How fast bullets fly, in meters per second.")]
    public float bulletSpeed = 80f;

    [Tooltip("How far bullets travel, in meters.")]
    public float range = 100f;

    [Tooltip("Damage per shot. 25 hits as hard as the game's own pistol; 50 is twice as hard.")]
    public float damage = 25f;

    [Tooltip("Rounds in one magazine. Only used when Uses Magazine is on.")]
    public int clipSize = 12;

    // Not read by the game. Many published guns carry these with values that were never meant to do anything, so
    // usesMagazine decides instead. Kept so those mods still load.
    [HideInInspector] public bool requiresAmmo = false;
    [HideInInspector] public bool requiresChamberedBullet = false;

    [Header("Magazine")]
    [Tooltip("Off: the gun never runs out. On: it fires until the magazine is empty, and the player takes a new one from the " +
             "ammo pouch on the belt.")]
    public bool usesMagazine = false;

    [Tooltip("The magazine part of this gun, placed where it sits when it is loaded. The game copies it for every magazine the " +
             "player takes from the pouch.")]
    public GameObject magazineObject;

    [Tooltip("Marks how the magazine leaves the gun: the blue arrow (+Z) points the way it slides OUT, and the green arrow " +
             "(+Y) points to the front of the gun. Setup Firearm places it.")]
    public Transform magazineSeat;

    [Tooltip("How far the magazine slides inside the gun before it is in, in meters. A pistol is about 0.09; a rifle with a " +
             "short magazine well is about 0.05.")]
    public float magazineSlideDistance = 0.09f;

    [Tooltip("How the player takes the magazine out.\n\n" +
             "Pull Out: grab the bottom of the magazine and pull.\n\n" +
             "Button: tap B or Y on the hand that holds the gun and it drops out.\n\n" +
             "Pull Out Or Button: both work.\n\n" +
             "Bringing a new magazine to the gun always drops the old one.")]
    public MagazineRelease magazineRelease = MagazineRelease.PullOutOrButton;

    [Tooltip("Off: a magazine held to the opening slides in by itself. On: the player has to push it all the way in.")]
    public bool magazineMustBePushedIn = false;

    [Tooltip("The empty magazine falls out by itself after the last shot.")]
    public bool magazineDropsWhenEmpty = false;

    [Tooltip("On: the gun has a full magazine in it when it is first drawn. Off: the player has to load it first.")]
    public bool startsLoaded = true;

    [Tooltip("Played when a magazine goes in. Leave empty to use the reload sound.")]
    public AudioClip magazineInsertSound;

    [Tooltip("Played when a magazine comes out. Leave empty to use the game's sound.")]
    public AudioClip magazineEjectSound;

    [Tooltip("Played when the trigger is pulled with no rounds left. Leave empty to use the game's click.")]
    public AudioClip emptySound;

    [Header("Slide")]
    [Tooltip("Optional: the part that moves back with every shot, such as a pistol slide or a charging handle.")]
    public Transform slide;

    [Tooltip("How far the slide moves back, in meters.")]
    public float slideTravel = 0.03f;

    [Tooltip("On: after the gun runs empty, the player also has to pull the slide back and let go before it fires again. " +
             "Needs a Slide.")]
    public bool cockAfterEmptyReload = false;

    [Header("Casings and flash")]
    [Tooltip("Your own empty casing. Leave empty to use the game's casing.")]
    public GameObject casingPrefab;

    [Tooltip("Turn off casings, for example on a laser gun.")]
    public bool noCasings = false;

    [Tooltip("Turn off the muzzle flash.")]
    public bool noMuzzleFlash = false;

    /// <summary>Seconds between shots, from <see cref="roundsPerMinute"/>.</summary>
    public float Cooldown => roundsPerMinute > 1f ? 60f / roundsPerMinute : 0.1f;

#if UNITY_EDITOR
    void OnValidate()
    {
        if (clipSize < 1) clipSize = 1;
        if (magazineSlideDistance < 0.01f) magazineSlideDistance = 0.01f;
        if (slideTravel < 0.001f) slideTravel = 0.001f;
    }

    /// <summary>
    /// The magazine's own box in the seat's space (Z runs along the way out). False when there is no magazine part or it has no
    /// mesh. The game measures the magazine the same way.
    /// </summary>
    public static bool MeasureMagazine(GameObject part, Transform seat, out Bounds box)
    {
        box = new Bounds();
        if (part == null || seat == null) return false;

        bool any = false;
        foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh != null) Grow(mf.sharedMesh.bounds, mf.transform, seat, ref box, ref any);
        foreach (SkinnedMeshRenderer smr in part.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (smr.sharedMesh != null) Grow(smr.sharedMesh.bounds, smr.transform, seat, ref box, ref any);
        return any;
    }

    static void Grow(Bounds local, Transform from, Transform seat, ref Bounds box, ref bool any)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = local.center + Vector3.Scale(local.extents,
                new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
            // Rotation and position only, so a scaled gun still measures in meters.
            Vector3 p = Quaternion.Inverse(seat.rotation) * (from.TransformPoint(corner) - seat.position);
            if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
            else box.Encapsulate(p);
        }
    }

    void OnDrawGizmosSelected()
    {
        if (muzzle != null)
        {
            Gizmos.color = new Color(1f, 0.35f, 0.2f, 1f);
            Gizmos.DrawLine(muzzle.position, muzzle.position + muzzle.forward * 0.3f);
            Gizmos.DrawWireSphere(muzzle.position, 0.008f);
        }

        if (stabilizerGrip != null)
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 1f);
            Gizmos.DrawWireSphere(stabilizerGrip.position, 0.035f);
        }

        if (shellEjectPoint != null && !noCasings)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 1f);
            Gizmos.DrawLine(shellEjectPoint.position, shellEjectPoint.position + shellEjectPoint.right * 0.08f);
        }

        if (slide != null && muzzle != null)
        {
            Gizmos.color = new Color(0.8f, 0.5f, 1f, 1f);
            Gizmos.DrawLine(slide.position, slide.position - muzzle.forward * slideTravel);
        }

        if (!usesMagazine || magazineSeat == null) return;

        // Green: where the magazine sits when loaded. Blue: the way it slides out, ending where it is free of the gun.
        Vector3 outWay = magazineSeat.forward;
        if (!MeasureMagazine(magazineObject, magazineSeat, out Bounds box))
            box = new Bounds(new Vector3(0f, 0f, magazineSlideDistance * 0.5f), new Vector3(0.02f, 0.035f, magazineSlideDistance));

        Matrix4x4 before = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(magazineSeat.position, magazineSeat.rotation, Vector3.one);
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 1f);
        Gizmos.DrawWireCube(box.center, box.size);
        Gizmos.matrix = Matrix4x4.TRS(magazineSeat.position + outWay * magazineSlideDistance, magazineSeat.rotation, Vector3.one);
        Gizmos.color = new Color(0.3f, 0.6f, 1f, 0.6f);
        Gizmos.DrawWireCube(box.center, box.size);
        Gizmos.matrix = before;

        Vector3 tail = magazineSeat.position + magazineSeat.rotation * new Vector3(box.center.x, box.center.y, box.max.z);
        Vector3 tip = tail + outWay * magazineSlideDistance;
        Gizmos.color = new Color(0.3f, 0.6f, 1f, 1f);
        Gizmos.DrawLine(tail, tip);
        Gizmos.DrawLine(tip, tip - outWay * 0.015f + magazineSeat.right * 0.008f);
        Gizmos.DrawLine(tip, tip - outWay * 0.015f - magazineSeat.right * 0.008f);
    }
#endif
}
