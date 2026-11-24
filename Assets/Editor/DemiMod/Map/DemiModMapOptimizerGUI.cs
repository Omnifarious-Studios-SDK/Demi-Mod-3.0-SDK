#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>Audit results and UI state for the map preflight panel.</summary>
    public class MapOptimizerState
    {
        public List<DemiModMapOptimizer.TextureInfo> textures;
        public List<DemiModMapOptimizer.ColliderInfo> colliders;
        public List<DemiModMapOptimizer.SceneCheck> sceneChecks;
        public bool audited;
        public bool texFold = true, colFold = true, sceneFold = true;
        public Vector2 texScroll, colScroll;
    }

    /// <summary>Draws the Preflight and Optimize step of the Map exporter.</summary>
    public static partial class DemiModMapOptimizer
    {
        public static void DrawPreflightGUI(MapOptimizerState s)
        {
            EditorGUILayout.HelpBox(
                "Checks the map for common Quest problems before you build: oversized " +
                "textures, heavy concave colliders, a missing NavMesh, and an incomplete SceneController.",
                MessageType.Info);

            if (GUILayout.Button(s.audited ? "Re-run Audit" : "Run Audit", GUILayout.Height(26)))
                RunAudit(s);

            if (!s.audited)
            {
                EditorGUILayout.HelpBox("Run the audit to scan the open map scene.", MessageType.None);
                return;
            }

            DrawSummary(s);
            DemiModBase.AddLineAndSpace();
            DrawSceneSection(s);
            DemiModBase.AddLineAndSpace();
            DrawTextureSection(s);
            DemiModBase.AddLineAndSpace();
            DrawColliderSection(s);
        }

        public static void RunAudit(MapOptimizerState s)
        {
            s.textures = AuditTextures();
            s.colliders = AuditColliders();
            s.sceneChecks = CheckScene();
            s.audited = true;
        }

        static void DrawSummary(MapOptimizerState s)
        {
            long texBytes = s.textures.Sum(t => t.runtimeBytes);
            int texFlag = s.textures.Count(t => t.flagged);
            int colTris = TotalColliderTriangles(s.colliders);
            int colFlag = s.colliders.Count(c => c.flagged);
            bool sceneOk = s.sceneChecks.All(c => c.ok);

            EditorGUILayout.LabelField(
                $"Textures: {s.textures.Count} ({FormatBytes(texBytes)}, {texFlag} oversized)   •   " +
                $"Mesh colliders: {s.colliders.Count} ({colTris:N0} tris, {colFlag} heavy)",
                EditorStyles.miniBoldLabel);

            if (!sceneOk || texFlag > 0 || colFlag > 0)
                EditorGUILayout.HelpBox(
                    $"{(sceneOk ? "" : "Scene/NavMesh issues. ")}{(texFlag > 0 ? texFlag + " oversized texture(s). " : "")}" +
                    $"{(colFlag > 0 ? colFlag + " heavy collider(s). " : "")}".Trim(),
                    MessageType.Warning);
            else
                EditorGUILayout.HelpBox("No issues found. This map is ready to build.", MessageType.Info);
        }

        // Scene and NavMesh
        static void DrawSceneSection(MapOptimizerState s)
        {
            s.sceneFold = EditorGUILayout.Foldout(s.sceneFold, "Scene & NavMesh", true);
            if (!s.sceneFold) return;

            bool navMissing = false;
            foreach (DemiModMapOptimizer.SceneCheck c in s.sceneChecks)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUI.color = c.ok ? Color.green : new Color(1f, 0.6f, 0.3f);
                    GUILayout.Label(c.ok ? "✓" : "✗", GUILayout.Width(16));
                    GUI.color = Color.white;
                    EditorGUILayout.LabelField(c.label, c.detail);
                }
                if (!c.ok && c.label == "Baked NavMesh") navMissing = true;
            }

            if (navMissing && GUILayout.Button("Bake NavMesh now"))
            {
                BakeNavMesh();
                s.sceneChecks = CheckScene();
            }
        }

        // Textures
        static void DrawTextureSection(MapOptimizerState s)
        {
            int flagged = s.textures.Count(t => t.flagged);
            s.texFold = EditorGUILayout.Foldout(s.texFold, $"Textures ({s.textures.Count}, {flagged} oversized for Quest)", true);
            if (!s.texFold) return;

            using (new EditorGUI.DisabledScope(flagged == 0))
                if (GUILayout.Button($"Compress all {flagged} oversized to Android max {AndroidMaxRecommended} (ASTC)"))
                {
                    int n = CompressFlagged(s.textures, AndroidMaxRecommended);
                    Debug.Log($"[MapOptimize] Set Android override on {n} texture(s) to max {AndroidMaxRecommended} (ASTC 6x6).");
                    s.textures = AuditTextures();
                }

            s.texScroll = EditorGUILayout.BeginScrollView(s.texScroll, GUILayout.MaxHeight(220));
            foreach (DemiModMapOptimizer.TextureInfo t in s.textures)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (t.flagged) { GUI.color = new Color(1f, 0.8f, 0.4f); GUILayout.Label("!", GUILayout.Width(12)); GUI.color = Color.white; }
                    else GUILayout.Space(16);

                    if (GUILayout.Button(t.texture ? t.texture.name : "(missing)", EditorStyles.linkLabel, GUILayout.Width(180)))
                        EditorGUIUtility.PingObject(t.texture);

                    EditorGUILayout.LabelField($"{t.width}×{t.height}", GUILayout.Width(80));
                    EditorGUILayout.LabelField($"And≤{t.androidMaxSize}", GUILayout.Width(70));
                    EditorGUILayout.LabelField(FormatBytes(t.runtimeBytes), GUILayout.Width(70));

                    using (new EditorGUI.DisabledScope(!t.flagged || string.IsNullOrEmpty(t.path)))
                        if (GUILayout.Button($"To {AndroidMaxRecommended}", GUILayout.Width(56)))
                        {
                            SetAndroidMaxSize(t.path, AndroidMaxRecommended);
                            s.textures = AuditTextures();
                        }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        // Colliders
        static void DrawColliderSection(MapOptimizerState s)
        {
            int flagged = s.colliders.Count(c => c.flagged);
            s.colFold = EditorGUILayout.Foldout(s.colFold, $"Mesh Colliders ({s.colliders.Count}, {flagged} heavy)", true);
            if (!s.colFold) return;

            EditorGUILayout.HelpBox(
                "Concave mesh colliders are the most common cause of slow Quest maps. Make Convex only suits roughly " +
                "solid shapes. It fills in hollow shapes like rooms, so check each one. Heavy shapes that must stay " +
                "hollow should be split into several convex pieces.",
                MessageType.Info);

            s.colScroll = EditorGUILayout.BeginScrollView(s.colScroll, GUILayout.MaxHeight(220));
            foreach (DemiModMapOptimizer.ColliderInfo c in s.colliders)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (c.flagged) { GUI.color = new Color(1f, 0.6f, 0.3f); GUILayout.Label("!", GUILayout.Width(12)); GUI.color = Color.white; }
                    else GUILayout.Space(16);

                    if (GUILayout.Button(c.name, EditorStyles.linkLabel, GUILayout.Width(180)))
                        EditorGUIUtility.PingObject(c.collider);

                    EditorGUILayout.LabelField($"{c.triangles:N0} tris", GUILayout.Width(80));
                    EditorGUILayout.LabelField(c.convex ? "convex" : "concave", GUILayout.Width(64));

                    if (!c.convex)
                        if (GUILayout.Button("Make Convex", GUILayout.Width(96)))
                        {
                            SetConvex(c.collider, true);
                            s.colliders = AuditColliders();
                        }

                    if (!string.IsNullOrEmpty(c.issue))
                        EditorGUILayout.LabelField(c.issue, EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
