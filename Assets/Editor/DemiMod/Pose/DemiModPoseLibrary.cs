#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// Saved hand pose library you can tune; it stays in the editor and never ships in a build.
    /// </summary>
    public class DemiModPoseLibrary : ScriptableObject
    {
        public List<DemiModUniversalHandPose> poses = new List<DemiModUniversalHandPose>();
    }
}
#endif
