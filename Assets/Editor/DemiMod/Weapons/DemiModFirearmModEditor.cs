#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>
    /// The FirearmMod inspector. Magazine and slide settings stay out of the way until they are turned on, and the transforms
    /// Setup Firearm fills in sit under Placement. The Weapon Mod Exporter draws the same panel through <see cref="DrawPanel"/>.
    /// </summary>
    [CustomEditor(typeof(FirearmMod))]
    public class DemiModFirearmModEditor : Editor
    {
        static bool s_soundsOpen;
        static bool s_effectsOpen;
        static bool s_placementOpen;

        public override void OnInspectorGUI() => DrawPanel((FirearmMod)target, serializedObject);

        public static void DrawPanel(FirearmMod firearm, SerializedObject so)
        {
            if (firearm == null || so == null) return;
            so.Update();

            EditorGUILayout.LabelField("Firing", EditorStyles.boldLabel);
            Field(so, "fireMode", "Fire Mode");
            Field(so, "roundsPerMinute", "Rounds Per Minute");
            Field(so, "damage", "Damage");
            Field(so, "bulletSpeed", "Bullet Speed (m/s)");
            Field(so, "range", "Range (m)");
            Field(so, "recoilKick", "Recoil Kick (0 = game default)");

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Magazine", EditorStyles.boldLabel);
            bool turnedOn = DrawMagazine(firearm, so);

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Slide", EditorStyles.boldLabel);
            bool findSlide = DrawSlide(firearm, so);

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Second Hand", EditorStyles.boldLabel);
            Field(so, "stabilizerGrip", "Second Hand Grip");

            EditorGUILayout.Space(4);
            s_soundsOpen = EditorGUILayout.Foldout(s_soundsOpen, "Sounds (empty = game default)", true);
            if (s_soundsOpen)
            {
                EditorGUI.indentLevel++;
                Field(so, "fireSound", "Fire");
                Field(so, "reloadSound", "Reload");
                if (firearm.usesMagazine)
                {
                    Field(so, "magazineInsertSound", "Magazine In");
                    Field(so, "magazineEjectSound", "Magazine Out");
                    Field(so, "emptySound", "Empty Click");
                }
                EditorGUI.indentLevel--;
            }

            s_effectsOpen = EditorGUILayout.Foldout(s_effectsOpen, "Muzzle flash and casings (no casing picked = the game's casing)", true);
            if (s_effectsOpen)
            {
                EditorGUI.indentLevel++;
                Field(so, "noMuzzleFlash", "No Muzzle Flash");
                if (!firearm.noMuzzleFlash) Field(so, "muzzleFlash", "Muzzle Flash");
                Field(so, "noCasings", "No Casings");
                if (!firearm.noCasings) Field(so, "casingPrefab", "Casing");
                EditorGUI.indentLevel--;
            }

            s_placementOpen = EditorGUILayout.Foldout(s_placementOpen, "Placement (Setup Firearm fills these in)", true);
            if (s_placementOpen)
            {
                EditorGUI.indentLevel++;
                Field(so, "muzzle", "Muzzle");
                Field(so, "gripPoint", "Grip Point");
                Field(so, "muzzleFlashPoint", "Muzzle Flash Point");
                Field(so, "shellEjectPoint", "Shell Eject Point");
                EditorGUI.indentLevel--;
            }

            so.ApplyModifiedProperties();

            // These add objects to the gun, so they run after the fields above are written.
            if (turnedOn) DemiModFirearmSetup.AddMagazine(firearm);
            if (findSlide && !DemiModFirearmSetup.FindSlide(firearm))
                Debug.LogWarning("[Firearm] No part of this gun is called slide, bolt or charging handle. Drag the part into the Slide field.");
            if (turnedOn || findSlide) so.Update();
        }

        // True when the magazine was just turned on or its setup button was pressed.
        static bool DrawMagazine(FirearmMod firearm, SerializedObject so)
        {
            SerializedProperty uses = so.FindProperty("usesMagazine");
            bool before = uses.boolValue;
            Field(so, "usesMagazine", "Uses Magazine");

            if (!uses.boolValue)
            {
                EditorGUILayout.HelpBox("This gun never runs out of ammo. Turn on Uses Magazine for reloading from the ammo pouch.",
                    MessageType.None);
                return false;
            }

            EditorGUI.indentLevel++;
            Field(so, "clipSize", "Magazine Size (rounds)");
            Field(so, "magazineObject", "Magazine Part");
            Field(so, "magazineSeat", "Magazine Seat");
            Field(so, "magazineSlideDistance", "Slide Distance (m)");
            Field(so, "magazineRelease", "Comes Out By");
            Field(so, "magazineMustBePushedIn", "Must Be Pushed In");
            Field(so, "magazineDropsWhenEmpty", "Drops When Empty");
            Field(so, "startsLoaded", "Starts Loaded");
            EditorGUI.indentLevel--;

            bool pressed;
            using (new EditorGUILayout.HorizontalScope())
            {
                pressed = GUILayout.Button(new GUIContent(firearm.magazineObject == null ? "Add Magazine" : "Place Seat Again",
                    "Finds a part called magazine or makes a plain box, then works out where it sits and which way it slides."));
                if (GUILayout.Button("Select Seat") && firearm.magazineSeat != null)
                    Selection.activeTransform = firearm.magazineSeat;
            }
            EditorGUILayout.HelpBox("Select the gun to see it: the green box is the loaded magazine, and the blue box is where it is " +
                                    "free of the gun. Turn the seat to change the way it slides out (blue arrow).", MessageType.None);
            return pressed || !before;
        }

        // True when the Find Slide button was pressed.
        static bool DrawSlide(FirearmMod firearm, SerializedObject so)
        {
            Field(so, "slide", "Slide (optional)");
            if (firearm.slide == null)
                return GUILayout.Button(new GUIContent("Find Slide", "Picks a part called slide, bolt or charging handle."));

            EditorGUI.indentLevel++;
            Field(so, "slideTravel", "Travel (m)");
            if (firearm.usesMagazine) Field(so, "cockAfterEmptyReload", "Cock After Empty Reload");
            EditorGUI.indentLevel--;
            return false;
        }

        // The tooltip comes from the field itself.
        static void Field(SerializedObject so, string name, string label)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
        }
    }
}
#endif
