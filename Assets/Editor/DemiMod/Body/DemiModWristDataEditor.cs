#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Inspector for <see cref="ModWristData"/> with a button that re-reads the forearm and wrist size from the mesh.
    /// </summary>
    [CustomEditor(typeof(ModWristData))]
    public class DemiModWristDataEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var data = (ModWristData)target;
            Animator anim = data.GetComponent<Animator>();
            if (anim == null) anim = data.GetComponentInParent<Animator>();

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Reads the forearm and wrist size from the mesh. Select the avatar to see the outlines " +
                "in the Scene view. Yellow is the arm, green is where the watch sits. " +
                "Raise Watch Clearance if it clips.\n" +
                "Left wrist: " + DemiModBodyRings.Describe(data.leftWrist.ring, data.leftWrist.anchor) + "\n" +
                "Right wrist: " + DemiModBodyRings.Describe(data.rightWrist.ring, data.rightWrist.anchor), MessageType.None);

            bool tight = EditorGUILayout.ToggleLeft("Measure the innermost layer (arm under a loose sleeve)", DemiModBodyRings.TightestLayer);
            if (tight != DemiModBodyRings.TightestLayer) DemiModBodyRings.TightestLayer = tight;

            bool ok = anim != null && anim.avatar != null && anim.avatar.isHuman;
            using (new EditorGUI.DisabledScope(!ok))
            {
                if (GUILayout.Button("Re-measure from Mesh", GUILayout.Height(24)))
                {
                    Undo.RecordObject(data, "Re-measure Wrist");
                    DemiModWristDetector.DetectWrists(anim);
                    EditorUtility.SetDirty(data);
                }
            }

            if (!ok)
                EditorGUILayout.HelpBox("No humanoid Animator on this object, so it can't be re-measured.", MessageType.Info);
        }
    }
}
#endif
