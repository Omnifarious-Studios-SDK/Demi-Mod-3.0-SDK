#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>WeaponMod inspector that shows the main stats and puts everything else under Advanced.</summary>
    // The Weapon Mod Exporter draws the same panel through DrawStats.
    [CustomEditor(typeof(WeaponMod))]
    public class DemiModWeaponModEditor : Editor
    {
        static bool s_explosiveOpen = true;
        static bool s_eventsOpen;
        static bool s_advancedOpen;

        // Fields drawn by the main panel and foldouts. Everything else goes under Advanced.
        static readonly string[] MainFields =
        {
            "weaponType", "weaponAbility", "hitStrength", "doesAdditionalDamage", "additionalDamage",
            "DestructibleDamageMultiplier", "isStabbingWeapon"
        };

        static readonly string[] ExplosiveFields =
        {
            "isExplosive", "explosiveTrigger", "explosionRadius", "damagePerExplosionHit", "explosionDamageToPlayer",
            "explosionEffect", "consumedOnExplode", "fuseSeconds", "fuseStartsWhenHeld", "proximityRadius",
            "proximityTriggersOnEnemies", "proximityTriggersOnPlayer", "armDelay", "attachOnContact", "heldVisual",
            "armedVisual", "blinkArmedVisual", "blinkInterval", "blinkSpeedsUpWithFuse", "armedBeepClip",
            "explosionUpwardsModifier", "maxTargetsFoundWithExplosion", "useAddExplosionForce", "explosionForceToPlayer",
            "minTimeBetweenExplosions"
        };

        static readonly string[] EventFields =
        {
            "OnGrabbedEvent", "OnReleasedEvent", "OnSocketedEvent", "OnUnsocketedEvent", "OnCollisionEvent",
            "OnHitEnemyEvent", "collisionEventMinImpulse", "collisionEventCooldown"
        };

        public override void OnInspectorGUI()
        {
            DrawStats((WeaponMod)target, serializedObject, true);
        }

        /// <summary>Draws the weapon stat panel, with an optional Advanced foldout.</summary>
        public static void DrawStats(WeaponMod weapon, SerializedObject so, bool showAdvanced)
        {
            if (weapon == null || so == null)
            {
                return;
            }

            so.Update();

            EditorGUILayout.LabelField("Weapon", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(so.FindProperty("weaponType"), new GUIContent("Weapon Type",
                "Decides the grip, where the markers go, whether it stabs, and the default numbers below."));
            WeaponType type = (WeaponType)so.FindProperty("weaponType").enumValueIndex;

            DrawHitStrength(so, type);
            DrawBonusDamage(so);

            EditorGUILayout.Slider(so.FindProperty("DestructibleDamageMultiplier"), 0.5f, 10f, new GUIContent(
                "Damage to Objects", "Multiplies the damage this weapon does to breakable objects, cars and props. " +
                                     "Default for this type: " + WeaponMod.DefaultDamageToObjects(type) + "x."));

            so.ApplyModifiedProperties();
            DrawWeight(weapon, type);
            so.Update();

            EditorGUILayout.PropertyField(so.FindProperty("isStabbingWeapon"), new GUIContent("Can Stab",
                "Sticks into enemies and soft surfaces when thrust point first. Needs a Stab Tip and Stab Base " +
                "(Make Weapon places them)."));
            if (weapon.isStabbingWeapon && (weapon.stabTip == null || weapon.stabBase == null))
            {
                EditorGUILayout.HelpBox("Can Stab is on but the Stab Tip or Stab Base is missing. Use Make Weapon or " +
                                        "Advanced > Create Stabber in the Weapon Mod Exporter.", MessageType.Warning);
            }

            EditorGUILayout.PropertyField(so.FindProperty("weaponAbility"), new GUIContent("Ability",
                "The special move charged by the belt power button."));

            EditorGUILayout.Space(4);
            s_explosiveOpen = EditorGUILayout.Foldout(s_explosiveOpen, "Explosive", true);
            if (s_explosiveOpen)
            {
                EditorGUI.indentLevel++;
                DrawExplosive(so);
                EditorGUI.indentLevel--;
            }

            s_eventsOpen = EditorGUILayout.Foldout(s_eventsOpen, "Events", true);
            if (s_eventsOpen)
            {
                EditorGUI.indentLevel++;
                foreach (string f in EventFields)
                {
                    EditorGUILayout.PropertyField(so.FindProperty(f), true);
                }
                EditorGUI.indentLevel--;
            }

            if (showAdvanced)
            {
                s_advancedOpen = EditorGUILayout.Foldout(s_advancedOpen, "Advanced (set up for you, legacy, reserved)", true);
                if (s_advancedOpen)
                {
                    EditorGUILayout.HelpBox("These are filled in by the exporter, kept for weapons made with older " +
                                            "versions, or reserved for features that are not in the game yet. The old " +
                                            "force and unpin numbers only apply to thrown hits in old game versions.",
                        MessageType.None);
                    EditorGUI.indentLevel++;
                    var skip = new List<string>(MainFields);
                    skip.AddRange(ExplosiveFields);
                    skip.AddRange(EventFields);
                    skip.Add("m_Script");
                    DrawPropertiesExcluding(so, skip.ToArray());
                    EditorGUI.indentLevel--;
                }
            }

            so.ApplyModifiedProperties();
        }

        static void DrawHitStrength(SerializedObject so, WeaponType type)
        {
            SerializedProperty hs = so.FindProperty("hitStrength");
            int def = WeaponMod.DefaultHitStrength(type);
            bool useDefault = hs.intValue < 1;

            bool newUseDefault = EditorGUILayout.Toggle(new GUIContent("Hit Strength: type default",
                "On: this weapon hits like a standard " + type + " (" + def + "). Off: set your own 1-6."), useDefault);

            if (newUseDefault != useDefault)
            {
                hs.intValue = newUseDefault ? -1 : def;
            }

            if (!newUseDefault)
            {
                hs.intValue = EditorGUILayout.IntSlider(new GUIContent("Hit Strength",
                    "How hard a swing hits, 1-6. A bare fist is 3. Super strength adds on top, and a faster swing " +
                    "or stepping into it hits harder."), Mathf.Clamp(hs.intValue, 1, 6), 1, 6);
            }
            else
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.IntSlider(new GUIContent("Hit Strength"), def, 1, 6);
                }
            }
        }

        static void DrawBonusDamage(SerializedObject so)
        {
            SerializedProperty on = so.FindProperty("doesAdditionalDamage");
            SerializedProperty amount = so.FindProperty("additionalDamage");
            float shown = on.boolValue ? amount.floatValue : 0f;

            float value = EditorGUILayout.Slider(new GUIContent("Bonus Damage",
                "Extra health taken from an enemy on every hit, on top of the hit itself. 0 = none. An average " +
                "enemy has about 600 health."), shown, 0f, 50f);

            if (!Mathf.Approximately(value, shown))
            {
                on.boolValue = value > 0f;
                amount.floatValue = value;
            }
        }

        static void DrawWeight(WeaponMod weapon, WeaponType type)
        {
            Rigidbody rb = weapon.Rigidbody != null ? weapon.Rigidbody : weapon.GetComponent<Rigidbody>();
            if (rb == null)
            {
                EditorGUILayout.HelpBox("No Rigidbody yet: Make Weapon adds one.", MessageType.Info);
                return;
            }

            EditorGUI.BeginChangeCheck();
            float mass = EditorGUILayout.Slider(new GUIContent("Weight (kg)",
                "How heavy the weapon feels to swing and throw. Default for this type: " +
                WeaponMod.DefaultWeight(type) + " kg."), rb.mass, 0.3f, 20f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(rb, "Weapon Weight");
                rb.mass = mass;
                EditorUtility.SetDirty(rb);
            }
        }

        static void DrawExplosive(SerializedObject so)
        {
            SerializedProperty isExplosive = so.FindProperty("isExplosive");
            EditorGUILayout.PropertyField(isExplosive, new GUIContent("Explodes"));
            if (!isExplosive.boolValue)
            {
                return;
            }

            SerializedProperty trigger = so.FindProperty("explosiveTrigger");
            EditorGUILayout.PropertyField(trigger, new GUIContent("Goes Off On"));
            EditorGUILayout.PropertyField(so.FindProperty("explosionRadius"), new GUIContent("Blast Radius (m)"));
            EditorGUILayout.PropertyField(so.FindProperty("damagePerExplosionHit"), new GUIContent("Blast Damage"));
            EditorGUILayout.PropertyField(so.FindProperty("explosionDamageToPlayer"), new GUIContent("Damage To You"));
            EditorGUILayout.PropertyField(so.FindProperty("explosionEffect"), new GUIContent("Blast Effect (optional)"));
            EditorGUILayout.PropertyField(so.FindProperty("consumedOnExplode"), new GUIContent("Used Up When It Explodes"));

            var t = (WeaponModExplosiveTrigger)trigger.enumValueIndex;
            if (t == WeaponModExplosiveTrigger.Timer)
            {
                EditorGUILayout.PropertyField(so.FindProperty("fuseSeconds"), new GUIContent("Fuse (s)"));
                EditorGUILayout.PropertyField(so.FindProperty("fuseStartsWhenHeld"), new GUIContent("Fuse Starts When Picked Up"));
            }

            if (t == WeaponModExplosiveTrigger.Proximity)
            {
                EditorGUILayout.PropertyField(so.FindProperty("proximityRadius"), new GUIContent("Sensor Radius (m)"));
                EditorGUILayout.PropertyField(so.FindProperty("proximityTriggersOnEnemies"), new GUIContent("Enemies Set It Off"));
                EditorGUILayout.PropertyField(so.FindProperty("proximityTriggersOnPlayer"), new GUIContent("You Set It Off"));
            }

            if (t != WeaponModExplosiveTrigger.Impact)
            {
                EditorGUILayout.PropertyField(so.FindProperty("armDelay"), new GUIContent("Arm Delay (s)"));
                EditorGUILayout.PropertyField(so.FindProperty("armedVisual"), new GUIContent("Armed Light (optional)"));
                EditorGUILayout.PropertyField(so.FindProperty("blinkArmedVisual"), new GUIContent("Blink"));
                EditorGUILayout.PropertyField(so.FindProperty("blinkInterval"), new GUIContent("Blink Interval (s)"));
                EditorGUILayout.PropertyField(so.FindProperty("blinkSpeedsUpWithFuse"), new GUIContent("Blink Faster Near The End"));
                EditorGUILayout.PropertyField(so.FindProperty("armedBeepClip"), new GUIContent("Beep Sound (optional)"));
            }

            EditorGUILayout.PropertyField(so.FindProperty("attachOnContact"), new GUIContent("Sticks To"));
            EditorGUILayout.PropertyField(so.FindProperty("heldVisual"), new GUIContent("Held Look (optional)"));

            EditorGUILayout.LabelField("More blast settings", EditorStyles.miniBoldLabel);
            EditorGUILayout.PropertyField(so.FindProperty("explosionUpwardsModifier"), new GUIContent("Upward Throw"));
            EditorGUILayout.PropertyField(so.FindProperty("maxTargetsFoundWithExplosion"), new GUIContent("Max Targets"));
            EditorGUILayout.PropertyField(so.FindProperty("useAddExplosionForce"), new GUIContent("Scatter Loose Props"));
            EditorGUILayout.PropertyField(so.FindProperty("explosionForceToPlayer"), new GUIContent("Push On You"));
            EditorGUILayout.PropertyField(so.FindProperty("minTimeBetweenExplosions"), new GUIContent("Min Time Between Blasts (s)"));
        }
    }
}
#endif
