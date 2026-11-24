#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Lists which URP Volume overrides a map may use. The game keeps your global Volume and turns off the rest at load.
    /// Depth of Field, Motion Blur, Lens Distortion, Panini, Chromatic Aberration, Film Grain, Lens Flare and custom
    /// effects are turned off because Quest can't run them or they feel bad in VR. Tonemapping is PC VR only.
    /// </summary>
    public static class DemiModPostProcessingSupport
    {
        public static readonly HashSet<string> Supported = new HashSet<string>
        {
            "Bloom", "ColorAdjustments", "ColorLookup", "ColorCurves", "ChannelMixer", "LiftGammaGain",
            "ShadowsMidtonesHighlights", "SplitToning", "WhiteBalance", "Tonemapping", "Vignette",
        };

        public const string SupportedText =
            "Supported: Color Adjustments, Color Lookup (your LUT), Color Curves, Channel Mixer, Lift Gamma Gain, " +
            "Shadows Midtones Highlights, Split Toning, White Balance, Bloom, Vignette, and Tonemapping (PC VR only).";

        /// <summary>Returns the active overrides in the open scene that the game will turn off.</summary>
        public static List<string> FindUnsupported()
        {
            var found = new List<string>();
            var scene = EditorSceneManager.GetActiveScene();
            foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (v == null || v.gameObject.scene != scene || v.sharedProfile == null)
                {
                    continue;
                }
                foreach (VolumeComponent c in v.sharedProfile.components)
                {
                    if (c != null && c.active && !Supported.Contains(c.GetType().Name))
                    {
                        found.Add(c.GetType().Name + " (" + v.name + ")");
                    }
                }
            }
            return found.Distinct().ToList();
        }
    }
}
#endif
