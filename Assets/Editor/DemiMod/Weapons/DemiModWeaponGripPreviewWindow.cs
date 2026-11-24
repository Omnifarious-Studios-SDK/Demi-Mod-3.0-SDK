#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>Previews how a weapon sits in an avatar's hand, using copies placed away from your scene objects.</summary>
    public class DemiModWeaponGripPreviewWindow : EditorWindow
    {
        // Away from normal scene content so the copies don't overlap anything.
        static readonly Vector3 Stage = new Vector3(0f, 0f, 1000f);
        const string SuffixTag = " (Grip Preview)";

        GameObject _avatarSource, _weaponSource;
        bool _rightHand = true, _roughClose = true, _conform = false;
        float _forwardTilt = 20f, _seatDepth = 0.3f, _gripRoll = 0f, _palmClearance = 0f;
        float _gripCurl = 0.8f, _thumbCurl = 0.7f, _thumbSpread = -0.3f;
        bool _autoCurl = true, _showAdvanced = false;
        string _status = "";
        bool _ok;

        GameObject _avatarInst, _weaponInst;
        Animator _anim;
        Vector3 _wInitPos;
        Quaternion _wInitRot;

        [MenuItem("Project Demigod/Weapon Grip Preview")]
        public static void ShowWindow() => GetWindow<DemiModWeaponGripPreviewWindow>("Weapon Grip Preview");

        void OnGUI()
        {
            DemiModEditorUI.Header("Weapon Grip Preview", "Automatic grip for any avatar and weapon", DemiModEditorUI.Builtin("Avatar Icon"));
            EditorGUILayout.HelpBox("Drop in an avatar and a weapon and click Build. The grip is worked out automatically. " +
                "The Advanced settings below are optional.", MessageType.Info);

            EditorGUI.BeginChangeCheck();
            _avatarSource = (GameObject)EditorGUILayout.ObjectField("Avatar", _avatarSource, typeof(GameObject), true);
            _weaponSource = (GameObject)EditorGUILayout.ObjectField("Weapon", _weaponSource, typeof(GameObject), true);
            using (new EditorGUILayout.HorizontalScope())
                _rightHand = EditorGUILayout.ToggleLeft(_rightHand ? "Right hand" : "Left hand", _rightHand, GUILayout.Width(110));
            bool sourcesChanged = EditorGUI.EndChangeCheck();

            DemiModBase.AddLineAndSpace();

            // Advanced settings re-solve the grip as you change them.
            bool paramsChanged = false;
            _showAdvanced = EditorGUILayout.Foldout(_showAdvanced, "Advanced grip overrides", true);
            if (_showAdvanced)
            {
                EditorGUI.BeginChangeCheck();
                _roughClose = EditorGUILayout.ToggleLeft("Apply grip pose (close the hand)", _roughClose);
                _forwardTilt = EditorGUILayout.Slider(new GUIContent("Forward tilt (°)", "Pitch the weapon forward off the knuckle line."), _forwardTilt, -45f, 45f);
                _seatDepth = EditorGUILayout.Slider(new GUIContent("Seat depth", "0 = finger-curl hollow, 1 = wrist."), _seatDepth, 0f, 1f);
                _gripRoll = EditorGUILayout.Slider(new GUIContent("Grip roll (°)", "Roll around the handle axis to match the finger slant."), _gripRoll, -180f, 180f);
                _palmClearance = EditorGUILayout.Slider(new GUIContent("Palm clearance nudge (m)", "Extra lift on top of the automatic clearance."), _palmClearance, -0.03f, 0.03f);
                _autoCurl = EditorGUILayout.ToggleLeft("Auto finger curl (from handle thickness)", _autoCurl);
                using (new EditorGUI.DisabledScope(_autoCurl))
                    _gripCurl = EditorGUILayout.Slider(new GUIContent("Finger curl", "Override the auto curl. Lower fingers curl progressively more."), _gripCurl, 0f, 1f);
                _thumbCurl = EditorGUILayout.Slider(new GUIContent("Thumb curl", "How far the thumb curls over the grip."), _thumbCurl, 0f, 1f);
                _thumbSpread = EditorGUILayout.Slider(new GUIContent("Thumb sideways", "Spread the thumb sideways so its tip clears a weapon poking out of the fist."), _thumbSpread, -1f, 1f);
                _conform = EditorGUILayout.ToggleLeft("Wrap fingers to the handle (experimental, can over-curl)", _conform);
                paramsChanged = EditorGUI.EndChangeCheck();
            }

            if ((paramsChanged || sourcesChanged) && _avatarInst != null && _weaponInst != null)
                ReSolve();

            DemiModBase.AddLineAndSpace();

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_avatarSource == null || _weaponSource == null))
                    if (DemiModEditorUI.AccentButton(_avatarInst == null ? "Build Preview" : "Rebuild Preview", DemiModEditorUI.Builtin("d_ViewToolOrbit On"), 28))
                        BuildPreview();

                using (new EditorGUI.DisabledScope(_avatarInst == null && _weaponInst == null))
                    if (GUILayout.Button("Clear", GUILayout.Height(28), GUILayout.Width(90)))
                        ClearPreview();
            }

            if (!string.IsNullOrEmpty(_status))
                EditorGUILayout.HelpBox(_status, _ok ? MessageType.Info : MessageType.Warning);
        }

        void BuildPreview()
        {
            ClearPreview();
            DestroyOrphans(); // remove leftover preview copies

            _avatarInst = Spawn(_avatarSource);
            _weaponInst = Spawn(_weaponSource);
            if (_avatarInst == null || _weaponInst == null) { _status = "Couldn't spawn preview copies."; _ok = false; return; }

            _avatarInst.transform.SetPositionAndRotation(Stage, Quaternion.identity);
            _anim = _avatarInst.GetComponentInChildren<Animator>();

            _weaponInst.transform.SetPositionAndRotation(Stage + Vector3.up * 1.2f, Quaternion.identity);
            _wInitPos = _weaponInst.transform.position;
            _wInitRot = _weaponInst.transform.rotation;

            Solve();

            // Frame the hand in the Scene view.
            if (_anim != null && SceneView.lastActiveSceneView != null)
            {
                Transform hb = _anim.GetBoneTransform(_rightHand ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                if (hb != null) SceneView.lastActiveSceneView.Frame(new Bounds(hb.position, Vector3.one * 0.6f), false);
            }
            Selection.activeGameObject = _weaponInst;
        }

        // Reset the weapon and solve again from scratch so changes don't stack up.
        void ReSolve()
        {
            if (_anim == null || _weaponInst == null) return;
            _weaponInst.transform.SetPositionAndRotation(_wInitPos, _wInitRot);
            Solve();
            SceneView.RepaintAll();
        }

        void Solve()
        {
            DemiModWeaponGripSolver.Result res = DemiModWeaponGripSolver.Solve(
                _anim, _weaponInst.transform, _rightHand, _roughClose, _forwardTilt, _seatDepth, _conform, _gripRoll, _palmClearance,
                _autoCurl ? -1f : _gripCurl, _thumbCurl, _thumbSpread);
            _status = res.message;
            _ok = res.success;
        }

        void ClearPreview()
        {
            if (_weaponInst != null) DestroyImmediate(_weaponInst);
            if (_avatarInst != null) DestroyImmediate(_avatarInst);
            _weaponInst = _avatarInst = null;
            _anim = null;
        }

        static void DestroyOrphans()
        {
            foreach (GameObject g in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                if (g != null && g.transform.parent == null && g.name.EndsWith(SuffixTag))
                    DestroyImmediate(g);
        }

        static GameObject Spawn(GameObject src)
        {
            if (src == null) return null;
            GameObject go = EditorUtility.IsPersistent(src)
                ? (GameObject)PrefabUtility.InstantiatePrefab(src)
                : Instantiate(src);
            go.name = src.name + SuffixTag;
            return go;
        }
    }
}
#endif
