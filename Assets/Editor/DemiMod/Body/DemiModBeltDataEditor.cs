#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DemiMod.Body
{
    /// <summary>
    /// Inspector for <see cref="ModBeltData"/> that lays out the holster anchors from the numbers you enter.
    /// </summary>
    [CustomEditor(typeof(ModBeltData))]
    public class DemiModBeltDataEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var belt = (ModBeltData)target;

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "Set the belt width and depth and each slot's Right Frac (-1 left to +1 right) and Forward Frac " +
                "(-1 back to +1 front), then press Apply Layout to move the holster anchors. Add or remove slots " +
                "in the list and press Apply to update them.", MessageType.None);

            using (new EditorGUI.DisabledScope(belt.beltCenter == null))
            {
                if (GUILayout.Button("Apply Layout to Slots", GUILayout.Height(24)))
                {
                    Undo.RecordObject(belt, "Apply Belt Layout");
                    DemiModBeltDetector.LayoutSlots(belt);
                    EditorUtility.SetDirty(belt);
                    if (belt.beltCenter) EditorUtility.SetDirty(belt.beltCenter.gameObject);
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Waist ring", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "The body's outline at the belt line, read from the mesh. Select the avatar to see it in the Scene view. " +
                "Yellow is the body, green is where the belt and holsters sit. " +
                "Change Belt Height and re-measure to move the belt up or down.\n" +
                DemiModBodyRings.Describe(belt.waistRing, belt.beltCenter), MessageType.None);

            bool tight = EditorGUILayout.ToggleLeft("Measure the innermost layer (body under loose clothing)", DemiModBodyRings.TightestLayer);
            if (tight != DemiModBodyRings.TightestLayer) DemiModBodyRings.TightestLayer = tight;

            Animator anim = belt.GetComponent<Animator>();
            if (anim == null) anim = belt.GetComponentInParent<Animator>();
            bool canMeasure = belt.beltCenter != null && anim != null && anim.avatar != null && anim.avatar.isHuman;
            using (new EditorGUI.DisabledScope(!canMeasure))
            {
                if (GUILayout.Button("Re-measure Ring at Belt Height", GUILayout.Height(24)))
                {
                    Undo.RecordObject(belt.beltCenter, "Re-measure Waist Ring");
                    Transform c = belt.beltCenter;
                    Transform root = belt.transform;
                    c.position += Vector3.up * (belt.beltHeight - (c.position.y - root.position.y));
                    DemiModBodyRings.MeasureWaist(belt, anim);
                    DemiModBeltDetector.LayoutSlots(belt);
                    EditorUtility.SetDirty(belt);
                    SceneView.RepaintAll();
                }
            }

            if (belt.beltCenter == null)
                EditorGUILayout.HelpBox("No Belt Anchor yet. Run 'Auto-Detect Belt Area' in the avatar or enemy exporter first.", MessageType.Info);
        }
    }
}
#endif
