#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// A hand pose stored as finger curl and spread values, so it fits any Humanoid avatar.
    /// </summary>
    [System.Serializable]
    public class DemiModUniversalHandPose
    {
        /// <summary>Pose name, matching the game's grip names such as "ClosedFist" or "PistolGrip".</summary>
        public string name;

        public FingerPose thumb = FingerPose.Neutral;
        public FingerPose index = FingerPose.Neutral;
        public FingerPose middle = FingerPose.Neutral;
        public FingerPose ring = FingerPose.Neutral;
        public FingerPose pinky = FingerPose.Neutral;

        public DemiModUniversalHandPose() { }

        public DemiModUniversalHandPose(string name) { this.name = name; }
    }

    /// <summary>
    /// Curl for each of a finger's three joints (0 open, 1 fully curled) plus sideways spread (-1 to 1).
    /// </summary>
    [System.Serializable]
    public struct FingerPose
    {
        [Range(0f, 1f)] public float curl1; // proximal
        [Range(0f, 1f)] public float curl2; // intermediate
        [Range(0f, 1f)] public float curl3; // distal
        [Range(-1f, 1f)] public float spread;

        public FingerPose(float c1, float c2, float c3, float spread = 0f)
        {
            curl1 = c1; curl2 = c2; curl3 = c3; this.spread = spread;
        }

        public static FingerPose Neutral => new FingerPose(0.15f, 0.15f, 0.15f, 0f);
        public static FingerPose Curled => new FingerPose(0.95f, 0.95f, 0.9f, 0f);
        public static FingerPose Open => new FingerPose(0f, 0f, 0f, 0f);
    }

    /// <summary>
    /// The built-in hand pose library, with starting values you can tune in the Hand Pose Authoring window.
    /// </summary>
    public static class DemiModUniversalPoseLibrary
    {
        public const string AssetPath = "Assets/Editor/DemiMod/DemiModPoseLibrary.asset";

        static DemiModPoseLibrary _asset;
        static bool _triedLoad;

        /// <summary>The saved library asset, or null if there is none.</summary>
        public static DemiModPoseLibrary Asset
        {
            get
            {
                if (!_triedLoad) { _asset = AssetDatabase.LoadAssetAtPath<DemiModPoseLibrary>(AssetPath); _triedLoad = true; }
                return _asset;
            }
        }

        /// <summary>The saved asset's poses if present, otherwise the built-in defaults.</summary>
        static List<DemiModUniversalHandPose> Active =>
            Asset != null && Asset.poses != null && Asset.poses.Count > 0 ? Asset.poses : _all;

        public static IReadOnlyList<DemiModUniversalHandPose> All => Active;

        /// <summary>The built-in default poses.</summary>
        public static IReadOnlyList<DemiModUniversalHandPose> Defaults => _all;

        /// <summary>Returns the library asset, creating it from the defaults if needed.</summary>
        public static DemiModPoseLibrary CreateOrGetAsset()
        {
            if (Asset != null) return Asset;

            var lib = ScriptableObject.CreateInstance<DemiModPoseLibrary>();
            foreach (var p in _all)
                lib.poses.Add(new DemiModUniversalHandPose(p.name)
                {
                    thumb = p.thumb, index = p.index, middle = p.middle, ring = p.ring, pinky = p.pinky,
                });
            AssetDatabase.CreateAsset(lib, AssetPath);
            AssetDatabase.SaveAssets();
            _asset = lib; _triedLoad = true;
            return lib;
        }

        /// <summary>Reloads the asset on next access. Call after saving.</summary>
        public static void Invalidate() { _triedLoad = false; _asset = null; }

        static readonly List<DemiModUniversalHandPose> _all = new List<DemiModUniversalHandPose>
        {
            Make("RelaxedHand",  FingerPose.Neutral, F(0.25f), F(0.3f), F(0.35f), F(0.4f)),
            Make("ClosedFist",   new FingerPose(0.7f, 0.8f, 0.7f, 0f), F(1f), F(1f), F(1f), F(1f)),
            Make("WideOpenHand", FingerPose.Open, FingerPose.Open, FingerPose.Open, FingerPose.Open, FingerPose.Open,
                                 thumbSpread: -0.6f, indexSpread: 0.5f, middleSpread: 0.15f, ringSpread: -0.15f, pinkySpread: -0.5f),
            Make("Sphere",       new FingerPose(0.45f, 0.5f, 0.45f, -0.2f), F(0.5f), F(0.45f), F(0.45f), F(0.5f)),
            Make("Cylindrical",  new FingerPose(0.6f, 0.55f, 0.5f, 0f), F(0.65f), F(0.65f), F(0.65f), F(0.7f)),
            // Weapon grips: fingers wrap a handle, thumb over the top.
            Make("Sword",        new FingerPose(0.55f, 0.6f, 0.5f, 0f), F(0.8f), F(0.85f), F(0.85f), F(0.85f)),
            Make("ForwardSwordGrip", new FingerPose(0.6f, 0.65f, 0.55f, 0f), F(0.85f), F(0.85f), F(0.85f), F(0.85f)),
            Make("Knife",        new FingerPose(0.6f, 0.6f, 0.55f, 0f), F(0.85f), F(0.85f), F(0.85f), F(0.9f)),
            Make("Kunai",        new FingerPose(0.65f, 0.7f, 0.6f, 0f), F(0.8f), F(0.8f), F(0.85f), F(0.9f)),
            Make("Warhammer",    new FingerPose(0.6f, 0.7f, 0.6f, 0f), F(0.9f), F(0.9f), F(0.9f), F(0.9f)),
            Make("Baton",        new FingerPose(0.6f, 0.65f, 0.55f, 0f), F(0.85f), F(0.85f), F(0.85f), F(0.85f)),
            Make("Shield",       new FingerPose(0.5f, 0.55f, 0.5f, 0f), F(0.7f), F(0.7f), F(0.7f), F(0.75f)),
            // Pistol: index on the trigger, others curled.
            Make("PistolGrip",   new FingerPose(0.5f, 0.55f, 0.5f, 0f), new FingerPose(0.2f, 0.1f, 0.1f, 0f), F(0.9f), F(0.9f), F(0.9f)),
        };

        static FingerPose F(float curl) => new FingerPose(curl, curl, curl, 0f);

        static DemiModUniversalHandPose Make(
            string name, FingerPose thumb, FingerPose index, FingerPose middle, FingerPose ring, FingerPose pinky,
            float thumbSpread = 0f, float indexSpread = 0f, float middleSpread = 0f, float ringSpread = 0f, float pinkySpread = 0f)
        {
            thumb.spread += thumbSpread; index.spread += indexSpread; middle.spread += middleSpread;
            ring.spread += ringSpread; pinky.spread += pinkySpread;
            return new DemiModUniversalHandPose(name)
            {
                thumb = thumb, index = index, middle = middle, ring = ring, pinky = pinky,
            };
        }

        public static DemiModUniversalHandPose Get(string name)
        {
            foreach (var p in Active)
                if (string.Equals(p.name, name, System.StringComparison.OrdinalIgnoreCase))
                    return p;
            return null;
        }
    }
}
#endif
