#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using Formatting = Newtonsoft.Json.Formatting;

namespace DemiMod.Pose
{
    /// <summary>
    /// Bakes an avatar's hand poses in the editor, without Play Mode.
    /// </summary>
    // The game reads poses by index. Only five are baked: relaxed, fist, open hand, sphere and pistol grip.
    // The other slots are weapon grips the game rebuilds from the fist and open hand, so they hold a copy
    // of the fist to keep every later pose in its slot.
    public static class DemiModAvatarPoseGenerator
    {
        // Slot name and library pose for each game index. Do not reorder. A null pose is a slot the game
        // fills itself.
        static readonly (string slot, string pose)[] Order =
        {
            ("relaxed",          "RelaxedHand"),     // 0  baked
            ("closedFist",       "ClosedFist"),      // 1  baked, required (grip synthesis, web poses)
            ("openHand",         "WideOpenHand"),    // 2  baked, required (grip synthesis, web poses)
            ("spherical",        "Sphere"),          // 3  baked
            ("cylindrical/sword", null),             // 4  built by the game
            ("shield",            null),             // 5
            ("kunai/knife",       null),             // 6
            ("spear",             null),             // 7
            ("techKatana",        null),             // 8
            ("warhammer",         null),             // 9
            ("baton",             null),             // 10
            ("pistol",           "PistolGrip"),      // 11 baked: the web-shoot hand shape
            ("pistolSecondary",   null),             // 12
            ("reserved",          null),             // 13 unused
            // 14 horns is left out so the game builds it from the fist and open hand.
        };

        /// <summary>The library poses that get baked, and so the only ones worth tuning per avatar.</summary>
        public static readonly string[] TunablePoseNames = { "RelaxedHand", "ClosedFist", "WideOpenHand", "Sphere", "PistolGrip" };

        /// <summary>How many pose slots a bake writes (indices 0 to 13).</summary>
        public static int SlotCount => Order.Length;

        /// <summary>Bakes one slot for one hand; slots the game builds get a copy of the fist.</summary>
        static HVRHandPoseData BakeSlot(Animator animator, string poseName, DemiModPoseLibrary libraryOverride,
            bool leftHand, ref HVRHandPoseData fistCache)
        {
            if (poseName != null)
            {
                DemiModUniversalHandPose uni = Lookup(libraryOverride, poseName) ?? Lookup(libraryOverride, "ClosedFist");
                return DemiModHandPoseBaker.GenerateHandPoseData(animator, uni, leftHand, FlexTargetsFor(poseName));
            }

            if (fistCache == null)
            {
                fistCache = DemiModHandPoseBaker.GenerateHandPoseData(animator, Lookup(libraryOverride, "ClosedFist"), leftHand,
                    DemiModHandPoseBaker.GameFistFlex);
            }
            return fistCache != null ? Copy(fistCache) : null;
        }

        static HVRHandPoseData Copy(HVRHandPoseData src) => JsonUtility.FromJson<HVRHandPoseData>(JsonUtility.ToJson(src));

        // The open hand and fist match the game's base avatar bends, since weapon grips are built from them.
        // Other poses use their library values.
        static float[,] FlexTargetsFor(string poseName)
        {
            if (poseName == "ClosedFist")
            {
                return DemiModHandPoseBaker.GameFistFlex;
            }
            if (poseName == "WideOpenHand")
            {
                return DemiModHandPoseBaker.GameOpenHandFlex;
            }
            return null;
        }

        /// <summary>Bakes the full pose list for the avatar, or returns null if the animator is not humanoid.</summary>
        public static AvatarModData Generate(Animator animator, string avatarName, DemiModPoseLibrary libraryOverride = null)
        {
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogError("[DemiModPose] Hand-pose bake needs a Humanoid Animator on the avatar.");
                return null;
            }

            var data = new AvatarModData
            {
                avatarName = avatarName,
                avatarHandPoses = new List<HVRHandPose>(Order.Length),
                // Identity keeps the game's default hand IK.
                leftHandIKRotation = Quaternion.identity,
                rightHandIKRotation = Quaternion.identity,
                leftHandIKRotationEuler = Vector3.zero,
                rightHandIKRotationEuler = Vector3.zero,
            };

            HVRHandPoseData leftFist = null, rightFist = null;
            foreach ((string slot, string poseName) in Order)
            {
                HVRHandPose handPose = ScriptableObject.CreateInstance<HVRHandPose>();
                handPose.handPoseName = slot;
                handPose.LeftHand  = BakeSlot(animator, poseName, libraryOverride, true, ref leftFist);
                handPose.RightHand = BakeSlot(animator, poseName, libraryOverride, false, ref rightFist);

                if (handPose.LeftHand != null)  handPose.LeftHand.handPoseName = slot;
                if (handPose.RightHand != null) handPose.RightHand.handPoseName = slot;

                data.avatarHandPoses.Add(handPose);
            }

            return data;
        }

        /// <summary>Looks up a pose in the avatar's own library first, then the default library.</summary>
        static DemiModUniversalHandPose Lookup(DemiModPoseLibrary lib, string name)
        {
            if (lib != null && lib.poses != null)
                foreach (DemiModUniversalHandPose p in lib.poses)
                    if (string.Equals(p.name, name, System.StringComparison.OrdinalIgnoreCase))
                        return p;
            return DemiModUniversalPoseLibrary.Get(name);
        }

        /// <summary>Bakes the poses and returns them as JSON.</summary>
        public static string GenerateJson(Animator animator, string avatarName, DemiModPoseLibrary libraryOverride = null)
        {
            AvatarModData data = Generate(animator, avatarName, libraryOverride);
            if (data == null) return null;

            return JsonConvert.SerializeObject(data, Formatting.Indented,
                new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
        }

        /// <summary>Writes <c>AvatarModHandPoses.json</c> to the avatar's mod folder and returns its path, or null on failure.</summary>
        public static string BakeAndWrite(Animator animator, string avatarName, DemiModPoseLibrary libraryOverride = null)
        {
            string json = GenerateJson(animator, avatarName, libraryOverride);
            if (string.IsNullOrEmpty(json)) return null;

            string folder = DemiModBase.EnsureModFolder(DemiModBase.ModType.Avatar, avatarName);
            string path = Path.Combine(folder, "AvatarModHandPoses.json");
            File.WriteAllText(path, json);

            DataHolder dh = DemiModBase.GetDataHolder();
            if (dh != null)
            {
                dh.handPoseBuildLocation = path;
                EditorUtility.SetDirty(dh);
            }

            AssetDatabase.Refresh();
            Debug.Log($"[DemiModPose] Baked {Order.Length} hand poses to {path}");
            return path;
        }

        /// <summary>
        /// Bakes the hand poses and IK rotations onto the avatar's <see cref="PlayerAvatar"/>, returning the slot count or -1 on failure.
        /// </summary>
        // The poses ship inside the avatar prefab. The JSON file is only for older mods.
        public static int BakeToAvatar(Animator animator, PlayerAvatar avatar, DemiModPoseLibrary libraryOverride = null)
        {
            if (avatar == null) { Debug.LogError("[DemiModPose] BakeToAvatar needs a PlayerAvatar."); return -1; }
            if (animator == null || animator.avatar == null || !animator.avatar.isHuman)
            {
                Debug.LogError("[DemiModPose] Hand-pose bake needs a Humanoid Animator on the avatar.");
                return -1;
            }

            var list = new List<AvatarHandPoseEntry>(Order.Length);
            HVRHandPoseData leftFist = null, rightFist = null;
            foreach ((string slot, string poseName) in Order)
            {
                var entry = new AvatarHandPoseEntry
                {
                    slot = slot,
                    leftHand = BakeSlot(animator, poseName, libraryOverride, true, ref leftFist),
                    rightHand = BakeSlot(animator, poseName, libraryOverride, false, ref rightFist),
                };
                if (entry.leftHand != null) entry.leftHand.handPoseName = slot;
                if (entry.rightHand != null) entry.rightHand.handPoseName = slot;
                list.Add(entry);
            }

            avatar.bakedHandPoses = list;

            // The hand IK rotation decides which way the hand faces in game, so it cannot stay at identity.
            // It turns the avatar's palm onto the game rig's palm:
            //     offset = rigPalmLocal * Inverse(palmRelativeToHandBone)
            Transform lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            avatar.leftHandIKRotation  = ComputeHandIKRotation(animator, avatar, leftHand: true);
            avatar.rightHandIKRotation = ComputeHandIKRotation(animator, avatar, leftHand: false);

            if (lHand == null || rHand == null)
                Debug.LogWarning("[DemiModPose] Missing hand bone(s); hand IK rotation left at identity. " +
                                 "The hands will be mis-oriented in game.");

            EditorUtility.SetDirty(avatar);
            Debug.Log($"[DemiModPose] Baked {list.Count} hand poses onto {avatar.name} (no JSON).");
            return list.Count;
        }

        // Local rotations of the game rig's palm transforms under its physics hands.
        static readonly Quaternion RigLeftPalmLocal  = Quaternion.Euler(0f, 90f, 0f);
        static readonly Quaternion RigRightPalmLocal = Quaternion.Euler(0f, 270f, 0f);

        /// <summary>
        /// Rotation that turns this avatar's hand so its palm faces like the game rig's palm.
        /// </summary>
        // Uses the avatar's palm marker if there is one, otherwise works the palm out from the finger bones.
        static Quaternion ComputeHandIKRotation(Animator animator, PlayerAvatar avatar, bool leftHand)
        {
            Transform hand = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (hand == null) return Quaternion.identity;

            Transform marker = avatar != null ? (leftHand ? avatar.leftPalm : avatar.rightPalm) : null;

            Quaternion palmWorld;
            if (marker != null)
            {
                palmWorld = marker.rotation;
            }
            else if (!TryDerivePalmRotation(animator, leftHand, out palmWorld))
            {
                Debug.LogWarning($"[DemiModPose] No palm marker and no finger bones on the " +
                                 $"{(leftHand ? "left" : "right")} hand, so its IK rotation cannot be derived. " +
                                 "Run Setup Avatar first, or the hand will be mis-oriented in game.");
                return Quaternion.identity;
            }

            Quaternion palmRelativeToHand = Quaternion.Inverse(hand.rotation) * palmWorld;
            return (leftHand ? RigLeftPalmLocal : RigRightPalmLocal) * Quaternion.Inverse(palmRelativeToHand);
        }

        /// <summary>
        /// Works out the palm rotation from the finger bones, the same way the avatar exporter places the palm marker.
        /// </summary>
        static bool TryDerivePalmRotation(Animator animator, bool leftHand, out Quaternion rotation)
        {
            rotation = Quaternion.identity;

            Transform hand   = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform index  = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform middle = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            if (hand == null || index == null || middle == null) return false;

            Vector3 toIndex  = index.position - hand.position;
            Vector3 toMiddle = middle.position - hand.position;

            Vector3 forward = leftHand ? Vector3.Cross(toIndex, toMiddle) : Vector3.Cross(toMiddle, toIndex);
            Vector3 up      = leftHand ? Vector3.Cross(toMiddle, forward) : Vector3.Cross(forward, toMiddle);
            if (forward.sqrMagnitude < 1e-10f || up.sqrMagnitude < 1e-10f) return false;

            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        const string PerAvatarLibFolder = "Assets/Editor/DemiMod/AvatarPoseLibraries";

        /// <summary>
        /// Gets the avatar's own pose library, creating one from the defaults when <paramref name="create"/> is true.
        /// </summary>
        public static DemiModPoseLibrary GetOrCreatePerAvatarLibrary(string avatarName, bool create)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in avatarName ?? "Avatar")
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            string path = $"{PerAvatarLibFolder}/{sb}.asset";

            var lib = AssetDatabase.LoadAssetAtPath<DemiModPoseLibrary>(path);
            if (lib != null || !create) return lib;

            if (!AssetDatabase.IsValidFolder(PerAvatarLibFolder))
                AssetDatabase.CreateFolder("Assets/Editor/DemiMod", "AvatarPoseLibraries");

            // Only the baked poses are copied. Anything else comes from the default library.
            lib = ScriptableObject.CreateInstance<DemiModPoseLibrary>();
            foreach (DemiModUniversalHandPose p in DemiModUniversalPoseLibrary.Defaults)
            {
                if (System.Array.IndexOf(TunablePoseNames, p.name) < 0) continue;
                lib.poses.Add(new DemiModUniversalHandPose(p.name)
                {
                    thumb = p.thumb, index = p.index, middle = p.middle, ring = p.ring, pinky = p.pinky,
                });
            }

            AssetDatabase.CreateAsset(lib, path);
            AssetDatabase.SaveAssets();
            return lib;
        }
    }
}
#endif
