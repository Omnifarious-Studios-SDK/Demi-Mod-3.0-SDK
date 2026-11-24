#if UNITY_EDITOR
using System.Linq;
using DemiMod.EditorUI;
using UnityEditor;
using UnityEngine;

namespace DemiMod.Pose
{
    /// <summary>
    /// Window for tuning hand poses with finger sliders and a live preview on every humanoid in the scene.
    /// </summary>
    public class DemiModPoseAuthoringWindow : EditorWindow
    {
        int _poseIndex;
        bool _livePreview = true;
        Vector2 _scroll;

        [MenuItem("Project Demigod/Hand Pose Authoring")]
        public static void Show() => GetWindow<DemiModPoseAuthoringWindow>("Hand Pose Authoring");

        DemiModPoseLibrary _lib;
        float _fullHandCurl = 0.5f;

        DemiModPoseLibrary Lib
        {
            get
            {
                if (_lib == null) _lib = DemiModUniversalPoseLibrary.CreateOrGetAsset();
                return _lib;
            }
        }

        /// <summary>Opens the window on a specific library, such as an avatar's own.</summary>
        public static void ShowFor(DemiModPoseLibrary lib)
        {
            var w = GetWindow<DemiModPoseAuthoringWindow>("Hand Pose Authoring");
            if (lib != null) w._lib = lib;
            w._poseIndex = 0;
            w.Focus();
        }

        void OnGUI()
        {
            DemiModEditorUI.Header("Hand Pose Authoring", "Tune poses with live preview across rigs", DemiModEditorUI.CogIcon);

            _lib = (DemiModPoseLibrary)EditorGUILayout.ObjectField("Library", Lib, typeof(DemiModPoseLibrary), false);
            DemiModPoseLibrary lib = Lib;
            if (lib == null || lib.poses.Count == 0)
            {
                EditorGUILayout.HelpBox("No pose library yet.", MessageType.Info);
                return;
            }

            // Only baked poses are shown. The game builds weapon grips from the fist and open hand.
            var tunable = lib.poses
                .Where(p => p != null && System.Array.IndexOf(DemiModAvatarPoseGenerator.TunablePoseNames, p.name) >= 0)
                .ToList();
            if (tunable.Count == 0)
            {
                EditorGUILayout.HelpBox("This library has none of the poses a bake uses (" +
                                        string.Join(", ", DemiModAvatarPoseGenerator.TunablePoseNames) + ").", MessageType.Info);
                return;
            }

            _poseIndex = Mathf.Clamp(_poseIndex, 0, tunable.Count - 1);

            using (new EditorGUILayout.HorizontalScope())
            {
                string[] names = tunable.Select(p => p.name).ToArray();
                int newIndex = EditorGUILayout.Popup("Pose", _poseIndex, names);
                if (newIndex != _poseIndex)
                {
                    _poseIndex = newIndex;
                    if (_livePreview) ApplyToScene(tunable[_poseIndex]);
                }
                _livePreview = GUILayout.Toggle(_livePreview, "Live", "Button", GUILayout.Width(50));
            }

            DemiModBase.AddLineAndSpace();

            DemiModUniversalHandPose pose = tunable[_poseIndex];

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // Curls every finger at once.
            EditorGUI.BeginChangeCheck();
            _fullHandCurl = EditorGUILayout.Slider("Full Hand Curl", _fullHandCurl, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                SetAllCurls(pose);
                EditorUtility.SetDirty(lib);
                if (_livePreview) ApplyToScene(pose);
            }
            GUILayout.Space(6);

            EditorGUI.BeginChangeCheck();

            DrawFinger("Thumb",  ref pose.thumb);
            DrawFinger("Index",  ref pose.index);
            DrawFinger("Middle", ref pose.middle);
            DrawFinger("Ring",   ref pose.ring);
            DrawFinger("Pinky",  ref pose.pinky);

            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(lib);
                if (_livePreview) ApplyToScene(pose);
            }

            EditorGUILayout.EndScrollView();

            DemiModBase.AddLineAndSpace();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (DemiModEditorUI.Button("Apply to Scene", DemiModEditorUI.AvatarIcon, 24))
                    ApplyToScene(pose);
                if (DemiModEditorUI.Button("Reset This Pose", DemiModEditorUI.BinIcon, 24))
                    ResetPose(pose);
            }

            if (DemiModEditorUI.AccentButton("Save Library", DemiModEditorUI.CheckIcon, 28))
            {
                EditorUtility.SetDirty(lib);
                AssetDatabase.SaveAssets();
                DemiModUniversalPoseLibrary.Invalidate();
                ShowNotification(new GUIContent("Pose library saved"));
            }

            EditorGUILayout.LabelField(" ", $"Editing {DemiModUniversalPoseLibrary.AssetPath}", EditorStyles.miniLabel);
        }

        static void DrawFinger(string label, ref FingerPose fp)
        {
            DemiModEditorUI.SectionHeader(label);
            fp.curl1  = EditorGUILayout.Slider("Curl (base)", fp.curl1, 0f, 1f);
            fp.curl2  = EditorGUILayout.Slider("Curl (middle)", fp.curl2, 0f, 1f);
            fp.curl3  = EditorGUILayout.Slider("Curl (tip)", fp.curl3, 0f, 1f);
            fp.spread = EditorGUILayout.Slider("Spread", fp.spread, -1f, 1f);
        }

        void SetAllCurls(DemiModUniversalHandPose pose)
        {
            SetCurl(ref pose.thumb); SetCurl(ref pose.index); SetCurl(ref pose.middle);
            SetCurl(ref pose.ring); SetCurl(ref pose.pinky);
        }

        void SetCurl(ref FingerPose fp) { fp.curl1 = fp.curl2 = fp.curl3 = _fullHandCurl; }

        void ResetPose(DemiModUniversalHandPose pose)
        {
            DemiModUniversalHandPose def = DemiModUniversalPoseLibrary.Defaults
                .FirstOrDefault(p => string.Equals(p.name, pose.name, System.StringComparison.OrdinalIgnoreCase));
            if (def == null) return;

            pose.thumb = def.thumb; pose.index = def.index; pose.middle = def.middle;
            pose.ring = def.ring; pose.pinky = def.pinky;

            EditorUtility.SetDirty(Lib);
            if (_livePreview) ApplyToScene(pose);
        }

        static void ApplyToScene(DemiModUniversalHandPose pose)
        {
            foreach (Animator a in Object.FindObjectsOfType<Animator>(true))
                if (a.avatar != null && a.avatar.isHuman)
                    DemiModHandPoseBaker.ApplyForPreview(a, pose);
            SceneView.RepaintAll();
        }
    }
}
#endif
