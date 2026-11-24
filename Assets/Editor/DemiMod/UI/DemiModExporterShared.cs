#if UNITY_EDITOR
using System.Linq;
using DemiMod.ModioIntegration;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// UI sections shared by the Avatar, Enemy, Map and Weapon exporters.
    /// </summary>
    public static class DemiModExporterShared
    {
        /// <summary>Draws the Select Mod Location button and the current location.</summary>
        public static void DrawModLocationSection()
        {
            DataHolder dataHolder = DemiModBase.GetDataHolder();

            EditorGUILayout.HelpBox("Choose where you would like mods to be stored.", MessageType.Info);

            if (GUILayout.Button("Select Mod Location", GUILayout.Height(20)) && dataHolder)
            {
                dataHolder.userDefinedModsLocation = EditorUtility.OpenFolderPanel("Select Directory", "", "");
                EditorUtility.SetDirty(dataHolder);
            }

            if (dataHolder)
            {
                if (string.IsNullOrEmpty(dataHolder.userDefinedModsLocation))
                {
                    GUI.color = Color.red;
                    EditorGUILayout.HelpBox("No location chosen.", MessageType.Info);
                }
                else
                {
                    GUI.color = Color.green;
                    EditorGUILayout.HelpBox("Current Location: " + dataHolder.userDefinedModsLocation, MessageType.Info);
                }
            }

            GUI.color = Color.white;
        }

        /// <summary>Draws the current build target and the platform switch buttons.</summary>
        public static void DrawPlatformSwitchButtons()
        {
            EditorGUILayout.HelpBox("Current Target: " + EditorUserBuildSettings.selectedStandaloneTarget, MessageType.Info);

            GUILayout.BeginHorizontal("Switch Platforms", DemiModEditorUI.BoxStyle);

            using (new EditorGUI.DisabledScope(EditorUserBuildSettings.selectedStandaloneTarget == BuildTarget.StandaloneWindows64))
                if (GUILayout.Button("Switch to Windows"))
                    DemiModBase.SwitchToWindows();

            using (new EditorGUI.DisabledScope(EditorUserBuildSettings.selectedStandaloneTarget == BuildTarget.Android))
                if (GUILayout.Button("Switch to Android"))
                    DemiModBase.SwitchToAndroid();

            GUILayout.EndHorizontal();
        }

        /// <summary>Draws the Publish to mod.io button, which opens the upload window filled in.</summary>
        public static void DrawPublishButton(string modTypeTag)
        {
            if (DemiModEditorUI.AccentButton("Publish to mod.io", DemiModEditorUI.UploadIcon, 28))
                DemiModioUploadWindow.OpenForLastBuild(modTypeTag);
        }

        /// <summary>
        /// Holds the last preflight scan so it does not rerun on every repaint.
        /// </summary>
        public class PreflightState
        {
            public System.Collections.Generic.List<DemiModIssue> Issues;
            public GameObject ScannedTarget;
            public string ScannedPath;

            public void Invalidate() => Issues = null;
        }

        /// <summary>
        /// Shows what the export check will report before you build.
        /// </summary>
        // Uses the same check as the build. It never blocks the Build buttons; it just warns.
        public static void DrawPreflightPanel(DemiModBase.ModType modType, GameObject target,
            string finalPath, PreflightState state)
        {
            if (state == null) return;

            DemiModEditorUI.SectionHeader("Preflight Scan", DemiModEditorUI.CheckIcon);

            // Nothing picked yet is normal at this step, so skip the scan.
            if (target == null && modType != DemiModBase.ModType.Map)
            {
                state.Invalidate();
                EditorGUILayout.HelpBox("Nothing to scan yet. Set the mod's prefab above and it will " +
                                        "be checked here.", MessageType.None);
                DemiModBase.AddLineAndSpace();
                return;
            }

            // Rescan when the target changes.
            if (state.Issues == null || state.ScannedTarget != target || state.ScannedPath != finalPath)
            {
                state.Issues = DemiModExportGate.Check(modType, target, finalPath);
                state.ScannedTarget = target;
                state.ScannedPath = finalPath;
            }

            var issues = state.Issues;
            int fatal = issues.Count(i => i.Fatal);
            int problems = issues.Count(i => !i.Fatal && i.Severity == DemiModSeverity.Error);
            int warnings = issues.Count(i => !i.Fatal && i.Severity == DemiModSeverity.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (problems + fatal == 0 && warnings == 0)
                    EditorGUILayout.HelpBox("No problems found. Ready to build.", MessageType.Info);
                else if (fatal > 0)
                    EditorGUILayout.HelpBox("This can't be built yet. See below.", MessageType.Error);
                else if (problems > 0)
                    EditorGUILayout.HelpBox(
                        $"{problems} problem(s) found. You can still build, but you'll be asked to confirm " +
                        "first. It may not work right in game until these are fixed.", MessageType.Error);
                else
                    EditorGUILayout.HelpBox($"{warnings} thing(s) worth checking. None of them are serious.",
                        MessageType.Warning);

                if (GUILayout.Button("Re-scan", GUILayout.Width(80), GUILayout.Height(38)))
                    state.Invalidate();
            }

            for (int i = 0; i < issues.Count; i++)
            {
                DemiModIssue issue = issues[i];
                if (issue.Severity == DemiModSeverity.Info) continue;

                using (new EditorGUILayout.HorizontalScope())
                {
                    string prefix = issue.Fatal ? "Can't build: "
                                  : issue.Severity == DemiModSeverity.Error ? "Problem: "
                                  : "";

                    EditorGUILayout.HelpBox(prefix + issue.Message,
                        issue.Severity == DemiModSeverity.Error ? MessageType.Error : MessageType.Warning);

                    if (issue.Fix != null &&
                        GUILayout.Button(issue.FixLabel ?? "Fix", GUILayout.Width(90), GUILayout.Height(38)))
                    {
                        issue.Fix();
                        state.Invalidate();   // rescan on the next repaint
                        break;
                    }
                }
            }

            DemiModBase.AddLineAndSpace();
        }

        /// <summary>Draws the wizard step tabs and header, and returns the selected step.</summary>
        public static int DrawWizardToolbar(int step, string[] titles, Texture icon = null)
        {
            step = Mathf.Clamp(step, 0, titles.Length - 1);
            step = GUILayout.Toolbar(step, titles);
            DemiModEditorUI.SectionHeader($"Step {step + 1} of {titles.Length}: {titles[step]}", icon);
            DemiModBase.AddLineAndSpace();
            return step;
        }

        /// <summary>
        /// Draws the Back, Save Prefab and Next row and returns the new step.
        /// </summary>
        // When canAdvance is false, Next is disabled and blockedHint explains why.
        public static int DrawWizardNav(int step, int count, System.Action onSave = null, bool canSave = false,
            bool canAdvance = true, string blockedHint = null)
        {
            DemiModBase.AddLineAndSpace();

            if (step < count - 1 && !canAdvance && !string.IsNullOrEmpty(blockedHint))
                EditorGUILayout.HelpBox(blockedHint, MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(step == 0))
                    if (GUILayout.Button("← Back", GUILayout.Height(24))) step = Mathf.Max(0, step - 1);

                if (onSave != null)
                    using (new EditorGUI.DisabledScope(!canSave))
                        if (GUILayout.Button("Save Prefab", GUILayout.Height(24))) onSave();

                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(step >= count - 1 || !canAdvance))
                    if (GUILayout.Button("Next →", GUILayout.Height(24))) step = Mathf.Min(count - 1, step + 1);
            }
            return step;
        }
    }
}
#endif
