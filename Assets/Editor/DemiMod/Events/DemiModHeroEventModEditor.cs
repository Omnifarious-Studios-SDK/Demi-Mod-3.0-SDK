#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Inspector for <see cref="HeroEventMod"/> with a wave editor for combat events and waypoint tools for reach-point events.</summary>
[CustomEditor(typeof(HeroEventMod))]
public class DemiModHeroEventModEditor : Editor
{
    // Display name and EnemyType name for each enemy players can pick in the game's enemy menu.
    // Stored by name so the choice still works if the enum changes.
    static readonly (string label, string enumName)[] EnemyChoices =
    {
        ("Melee Agent", "AgentMelee"),            ("Rifle Agent", "AgentShooterRifle"),
        ("Stretch Agent", "StretchAgent"),        ("Stone Agent", "StoneAgent"),
        ("Steel Agent", "SteelAgent"),            ("Ninja", "Ninja"),
        ("Monk", "Monk1"),                        ("Zombie", "Zombie"),
        ("Biomutant", "Biomutant"),               ("Robot", "Robot"),
        ("Giant Robot", "GiantRobot"),            ("Titan", "TitanMonster"),
        ("Raptor", "Raptor"),                     ("Flying Melee", "FlyingMelee"),
        ("Flying Blaster", "FlyingBlaster"),      ("Nano Cyborg (flying)", "NanoCyborgHeavy"),
        ("Combat Drone", "BasicCombatDrone"),     ("Attack Helicopter", "AttackHelicopter"),
    };

    static string[] s_labels;

    static string[] Labels
    {
        get
        {
            if (s_labels == null)
            {
                s_labels = new string[EnemyChoices.Length];
                for (int i = 0; i < EnemyChoices.Length; i++)
                {
                    s_labels[i] = EnemyChoices[i].label;
                }
            }
            return s_labels;
        }
    }

    void OnEnable()
    {
        // Expand every wave when the event is selected.
        SerializedProperty waves = serializedObject.FindProperty("waves");
        if (waves == null)
        {
            return;
        }
        for (int w = 0; w < waves.arraySize; w++)
        {
            waves.GetArrayElementAtIndex(w).isExpanded = true;
        }
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedObject so = serializedObject;

        SerializedProperty kind = so.FindProperty("eventKind");
        EditorGUILayout.PropertyField(kind);

        EditorGUILayout.Space(4);
        SerializedProperty activation = so.FindProperty("activation");
        EditorGUILayout.PropertyField(activation);
        if (activation.enumValueIndex == 0) // OnPlayerEnter
            EditorGUILayout.PropertyField(so.FindProperty("triggerRadius"));

        EditorGUILayout.Space(6);
        if (kind.enumValueIndex == 0) DrawCombat(so);   // Combat
        else DrawReachPoint(so);                          // ReachPoint

        EditorGUILayout.Space(6);
        EditorGUILayout.PropertyField(so.FindProperty("onEventStarted"));
        EditorGUILayout.PropertyField(so.FindProperty("onWaveCleared"));
        EditorGUILayout.PropertyField(so.FindProperty("onEventCompleted"));

        serializedObject.ApplyModifiedProperties();
    }

    void DrawCombat(SerializedObject so)
    {
        EditorGUILayout.LabelField("Combat", EditorStyles.boldLabel);

        SerializedProperty waves = so.FindProperty("waves");
        if (waves.arraySize == 0)
        {
            DrawNoWaves(waves);
        }
        else
        {
            DrawWaves(waves);
        }

        EditorGUILayout.Space(4);
        SerializedProperty useChild = so.FindProperty("useChildSpawnPoints");
        EditorGUILayout.PropertyField(useChild);
        if (useChild.boolValue)
        {
            EditorGUILayout.LabelField($"   {CountChildren()} spawn point child(ren). Enemies spawn at these.", EditorStyles.miniLabel);
            if (GUILayout.Button("Add Spawn Point Child"))
            {
                AddChild("Spawn Point", new Vector3(0f, 0f, 2f));
            }
        }
    }

    /// <summary>No waves yet: offer the first one.</summary>
    static void DrawNoWaves(SerializedProperty waves)
    {
        EditorGUILayout.HelpBox("No waves yet. Add a wave, then choose which enemies it has.", MessageType.Info);
        if (GUILayout.Button("Add Wave"))
        {
            waves.arraySize = 1;
            waves.GetArrayElementAtIndex(0).isExpanded = true;
            SerializedProperty enemies = waves.GetArrayElementAtIndex(0).FindPropertyRelative("enemies");
            enemies.arraySize = 1;
            SetEntry(enemies.GetArrayElementAtIndex(0), "AgentMelee", 1);
        }
    }

    void DrawWaves(SerializedProperty waves)
    {
        int total = 0;
        for (int w = 0; w < waves.arraySize; w++)
        {
            total += WaveTotal(waves.GetArrayElementAtIndex(w));
        }
        EditorGUILayout.HelpBox(
            waves.arraySize + " wave(s), " + total + " enemies in all. Each wave spawns once the previous one is defeated; " +
            "the event completes after the last wave.",
            MessageType.None);

        int removeWave = -1;
        int duplicateWave = -1;
        for (int w = 0; w < waves.arraySize; w++)
        {
            SerializedProperty wave = waves.GetArrayElementAtIndex(w);
            SerializedProperty enemies = wave.FindPropertyRelative("enemies");

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    wave.isExpanded = EditorGUILayout.Foldout(wave.isExpanded,
                        "Wave " + (w + 1) + "   (" + WaveTotal(wave) + " enemies)", true, EditorStyles.foldoutHeader);
                    if (GUILayout.Button("Duplicate", EditorStyles.miniButtonLeft, GUILayout.Width(70)))
                    {
                        duplicateWave = w;
                    }
                    if (GUILayout.Button("Remove", EditorStyles.miniButtonRight, GUILayout.Width(60)))
                    {
                        removeWave = w;
                    }
                }

                if (!wave.isExpanded)
                {
                    continue;
                }

                if (enemies.arraySize == 0)
                {
                    EditorGUILayout.HelpBox("This wave is empty and will be skipped. Add an enemy.", MessageType.Warning);
                }

                int removeEntry = -1;
                for (int i = 0; i < enemies.arraySize; i++)
                {
                    SerializedProperty entry = enemies.GetArrayElementAtIndex(i);
                    SerializedProperty type = entry.FindPropertyRelative("enemyType");
                    SerializedProperty count = entry.FindPropertyRelative("count");

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        int current = IndexOfChoice(type.stringValue);
                        if (current < 0)
                        {
                            // Unknown name: keep it and show it as unknown.
                            var withUnknown = new string[Labels.Length + 1];
                            withUnknown[0] = "Unknown: " + type.stringValue;
                            System.Array.Copy(Labels, 0, withUnknown, 1, Labels.Length);
                            int picked = EditorGUILayout.Popup(0, withUnknown);
                            if (picked > 0)
                            {
                                type.stringValue = EnemyChoices[picked - 1].enumName;
                            }
                        }
                        else
                        {
                            int picked = EditorGUILayout.Popup(current, Labels);
                            if (picked != current)
                            {
                                type.stringValue = EnemyChoices[picked].enumName;
                            }
                        }

                        GUILayout.Label("x", GUILayout.Width(12));
                        count.intValue = Mathf.Clamp(EditorGUILayout.IntField(count.intValue, GUILayout.Width(40)), 1, 50);
                        if (GUILayout.Button("-", EditorStyles.miniButton, GUILayout.Width(22)))
                        {
                            removeEntry = i;
                        }
                    }
                }

                if (removeEntry >= 0)
                {
                    enemies.DeleteArrayElementAtIndex(removeEntry);
                }

                if (GUILayout.Button("Add Enemy to Wave " + (w + 1)))
                {
                    enemies.arraySize++;
                    SetEntry(enemies.GetArrayElementAtIndex(enemies.arraySize - 1), "AgentMelee", 1);
                }
            }
        }

        if (duplicateWave >= 0)
        {
            waves.InsertArrayElementAtIndex(duplicateWave); // inserts a copy of that wave right after it
        }
        else if (removeWave >= 0)
        {
            waves.DeleteArrayElementAtIndex(removeWave);
        }

        if (GUILayout.Button("Add Wave"))
        {
            waves.arraySize++;
            SerializedProperty enemies = waves.GetArrayElementAtIndex(waves.arraySize - 1).FindPropertyRelative("enemies");
            enemies.arraySize = 1;
            SetEntry(enemies.GetArrayElementAtIndex(0), "AgentMelee", 1);
            waves.GetArrayElementAtIndex(waves.arraySize - 1).isExpanded = true;
        }
    }

    static int WaveTotal(SerializedProperty wave)
    {
        SerializedProperty enemies = wave.FindPropertyRelative("enemies");
        int n = 0;
        for (int i = 0; i < enemies.arraySize; i++)
        {
            n += Mathf.Max(1, enemies.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue);
        }
        return n;
    }

    static void SetEntry(SerializedProperty entry, string type, int count)
    {
        entry.FindPropertyRelative("enemyType").stringValue = type;
        entry.FindPropertyRelative("count").intValue = count;
    }

    static int IndexOfChoice(string enumName)
    {
        for (int i = 0; i < EnemyChoices.Length; i++)
        {
            if (EnemyChoices[i].enumName == enumName)
            {
                return i;
            }
        }
        return -1;
    }

    void DrawReachPoint(SerializedObject so)
    {
        EditorGUILayout.LabelField("Reach Point", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(so.FindProperty("waypointRadius"));

        int wp = CountChildren();
        if (wp > 1)
            EditorGUILayout.PropertyField(so.FindProperty("requireInOrder"));

        EditorGUILayout.HelpBox(
            wp == 0
                ? "No waypoint children, so this object's own position is the point to reach."
                : wp == 1
                    ? "1 waypoint. Reach it to complete the event."
                    : $"{wp} waypoints, " + (so.FindProperty("requireInOrder").boolValue ? "reach them in order." : "reach them in any order."),
            MessageType.None);

        if (GUILayout.Button("Add Waypoint Child"))
            AddChild("Waypoint", new Vector3(0f, 0f, 5f));
    }

    int CountChildren()
    {
        var mod = (HeroEventMod)target;
        int n = 0;
        foreach (Transform t in mod.transform)
            if (t != mod.transform) n++;
        return n;
    }

    void AddChild(string childName, Vector3 localPos)
    {
        var mod = (HeroEventMod)target;
        var go = new GameObject(childName);
        Undo.RegisterCreatedObjectUndo(go, "Add " + childName);
        go.transform.SetParent(mod.transform, false);
        go.transform.localPosition = localPos;
        Selection.activeGameObject = go;
    }
}
#endif
