using System;
using System.Collections.Generic;
using RootMotion;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class PlayerAvatar : MonoBehaviour
{
    public Animator animator;

    [Header("Placement for Health and Energy UI")]
    public GameObject healthAndEnergyBar;

    public GameObject healthParentObject;
    public TextMeshProUGUI healthText;
    public Slider healthSlider;
    
    public GameObject energyParentObject;
    public TextMeshProUGUI energyText;
    public Slider energySlider;
    
    [Header("Body Part References")]
    public Transform avatarHead;
    public Transform avatarEyes;
    public Transform leftHand;
    public Transform rightHand;

    public Transform leftPalm;
    public Transform rightPalm;
    
    public Transform leftForearm;
    public Transform rightForearm;

    public Transform leftForearmTwist;
    public Transform rightForearmTwist;

    public TwistSolver leftHandTwistSolver;
    public TwistSolver rightHandTwistSolver;

    // Private so they never end up in a mod. The game sets hand offsets itself.
    private Vector3 leftHandPositionOffset = Vector3.zero;
    private Vector3 leftHandRotationOffset = Vector3.zero;

    private Vector3 rightHandPositionOffset = Vector3.zero;
    private Vector3 rightHandRotationOffset = Vector3.zero;

    public Transform leftHandSpawnPointParent;
    public Transform rightHandSpawnPointParent;
    
    
    // Finger References
    public List<Transform> fingerBoneTransforms;
    public List<Transform> fingerTips;
    
    public Transform leftThumbRoot;
    public Transform leftThumbIntermediate;
    public Transform leftThumbEnd;
    public Transform leftThumbTip;

    public Transform leftIndexRoot;
    public Transform leftIndexIntermediate;
    public Transform leftIndexEnd;
    public Transform leftIndexTip;

    public Transform leftMiddleRoot;
    public Transform leftMiddleIntermediate;
    public Transform leftMiddleEnd;
    public Transform leftMiddleTip;

    public Transform leftRingRoot;
    public Transform leftRingIntermediate;
    public Transform leftRingEnd;
    public Transform leftRingTip;

    public Transform leftPinkyRoot;
    public Transform leftPinkyIntermediate;
    public Transform leftPinkyEnd;
    public Transform leftPinkyTip;
    
    public Transform rightThumbRoot;
    public Transform rightThumbIntermediate;
    public Transform rightThumbEnd;
    public Transform rightThumbTip;

    public Transform rightIndexRoot;
    public Transform rightIndexIntermediate;
    public Transform rightIndexEnd;
    public Transform rightIndexTip;

    public Transform rightMiddleRoot;
    public Transform rightMiddleIntermediate;
    public Transform rightMiddleEnd;
    public Transform rightMiddleTip;

    public Transform rightRingRoot;
    public Transform rightRingIntermediate;
    public Transform rightRingEnd;
    public Transform rightRingTip;

    public Transform rightPinkyRoot;
    public Transform rightPinkyIntermediate;
    public Transform rightPinkyEnd;
    public Transform rightPinkyTip;
    
    // Hand poses baked onto the avatar at export. Older mods without them use AvatarModHandPoses.json instead.
    [Header("Baked Hand Poses (new mods)")]
    public List<AvatarHandPoseEntry> bakedHandPoses = new List<AvatarHandPoseEntry>();
    public Quaternion leftHandIKRotation = Quaternion.identity;
    public Quaternion rightHandIKRotation = Quaternion.identity;

    [Header("Material References")]
    public List<CustomMaterialSetting> customMaterialSettings = new List<CustomMaterialSetting>();
    // Renderer groups where only one variant shows at a time, so players can swap parts in game.
    public List<CustomVariantGroup> customVariantGroups = new List<CustomVariantGroup>();

    public Transform rightWeblineOriginPoint;

    public Transform rightWebGrabHandPositionUpper;
    public Transform rightWebGrabHandPositionLower;
    
    public Transform leftWeblineOriginPoint;
    
    public Transform leftWebGrabHandPositionUpper;
    public Transform leftWebGrabHandPositionLower;
    
    [Space(10)]
    
    [LargeHeader("Player Avatar Events")]
    
    public List<UnityEvent> OnSlowMotionActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnSlowMotionDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnHoverActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnHoverDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnGlidingActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnGlidingDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnFreeFlowActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnFreeFlowDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnFlipActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnDiveActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnDiveDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnWallRunActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnWallRunDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnJumpActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnKickActivatedEvents = new List<UnityEvent>();
    
    
    [Space(10)]
    
    [LargeHeader("Power Activation Events")]
    
    public List<UnityEvent> OnLeftPowerSetDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightPowerSetDeactivatedEvents = new List<UnityEvent>();
    
    
    public List<UnityEvent> OnLeftWebPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightWebPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftFirePowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightFirePowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftEnergyPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEnergyPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftWeaponPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightWeaponPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftSuperStrengthPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightSuperStrengthPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftEarthControlPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEarthControlPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftSuperSpeedPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightSuperSpeedPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftStretchPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightStretchPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnGiantModeActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnGiantModeDeactivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftWaterControlPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightWaterControlPowerSetActivatedEvents = new List<UnityEvent>();
    
    public List<UnityEvent> OnLeftLightningPowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightLightningPowerSetActivatedEvents = new List<UnityEvent>();

    // Tentacle power set
    public List<UnityEvent> OnLeftTentaclePowerSetActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightTentaclePowerSetActivatedEvents = new List<UnityEvent>();

    [LargeHeader("Ability Events")]
    // Fired by the local player's powers when an ability is used.
    public List<UnityEvent> OnLeftTentacleGrabActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightTentacleGrabActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftTentacleStrikeActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightTentacleStrikeActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftLightningStreamActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightLightningStreamActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnLeftLightningStreamDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightLightningStreamDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftCallLightningActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightCallLightningActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftLightningBladeActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightLightningBladeActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnLeftLightningBladeDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightLightningBladeDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftEarthGunSummonActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEarthGunSummonActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftEarthGunFireActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEarthGunFireActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftEarthCannonSummonActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEarthCannonSummonActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftEarthCannonLaunchActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightEarthCannonLaunchActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftRockGauntletActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightRockGauntletActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnLeftRockGauntletDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightRockGauntletDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnEnergyArmorActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnEnergyArmorDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnEnergyMechActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnEnergyMechDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftSonicTrailActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightSonicTrailActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnLeftSonicTrailDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightSonicTrailDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftSonicLoopActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightSonicLoopActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftTimePunchActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightTimePunchActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftTimeMarkDetonateActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightTimeMarkDetonateActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftArmTornadoActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightArmTornadoActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftQuickDashActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightQuickDashActivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnLeftStretchBigFistActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightStretchBigFistActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnLeftStretchBigFistDeactivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnRightStretchBigFistDeactivatedEvents = new List<UnityEvent>();

    public List<UnityEvent> OnStretchBalloonActivatedEvents = new List<UnityEvent>();
    public List<UnityEvent> OnStretchBalloonDeactivatedEvents = new List<UnityEvent>();
}





// Class for storing material settings.
[Serializable]
public class CustomMaterialSetting
{
    public Renderer renderer;
    public string rendererNameForUserInterface;

    // Variant group for this renderer. Settings with the same groupName show one at a time. Leave empty for none.
    public string groupName;

    public bool rendererIsEnabled = true;
    
    public string originalShaderName;
    public Shader originalShader;
        
    // Original values, kept so the material can be reset.
    //public string originalMaterialNameForUserInterface;
    public Material originalMaterial;
    public Texture originalMaterialMainTexture;
    public bool originalMaterialUsingTexture = true;
     
        
    // Current values used by the game.
    public Material activeMaterial;
    public Texture activeMaterialMainTexture;
    public bool activeMaterialUsingTexture = true;
        
        
    public Color color;
    public MaterialPropertyBlockSetting materialPropertyBlockSetting;
}

/// <summary>
/// A set of renderer variants where the game shows one at a time, so players can swap avatar parts or outfits.
/// </summary>
[Serializable]
public class CustomVariantGroup
{
    public string groupName;
    public int selectedVariantIndex = 0;
    // Default selection, worked out from visibility at load.
    [System.NonSerialized] public int defaultVariantIndex = 0;
    public List<CustomMaterialSetting> customSettingsForThisGroup = new List<CustomMaterialSetting>();
}

public class MaterialPropertyBlockSetting
{

}