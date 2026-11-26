using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>
    /// Project Demigod > SDK Updates: update the SDK in place to the latest release.
    /// </summary>
    public class DemiModSdkUpdateWindow : EditorWindow
    {
        const string Repo = "Omnifarious-Studios-SDK/Demi-Mod-3.0-SDK";
        const string TokenPref = "DemiMod.SdkUpdate.GitHubToken";

        DemiModSdkUpdater.Plan _update;
        string _status = "";
        string _latestTag, _latestNotes, _latestZip;
        bool _busy;
        Vector2 _scroll;

        [MenuItem("Project Demigod/SDK Updates")]
        public static void Open()
        {
            var w = GetWindow<DemiModSdkUpdateWindow>("SDK Updates");
            w.minSize = new Vector2(520, 420);
        }

        void OnGUI()
        {
            var installed = DemiModSdkManifest.Load(DemiModSdkUpdater.ProjectRoot);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField("Installed SDK", installed != null ? installed.version : "unknown (installed before the updater existed)");
            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Update the SDK", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Replaces only SDK files. Your own work is never touched. An SDK file you changed is kept, "
                + "and every replaced file is backed up in the DemiModUpdateBackups folder next to Assets.", MessageType.Info);
            using (new EditorGUI.DisabledScope(_busy))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Check GitHub for updates")) CheckGitHub();
                    if (GUILayout.Button("Use a downloaded zip...")) PlanFromZip(EditorUtility.OpenFilePanel("Downloaded SDK zip", "", "zip"));
                    if (GUILayout.Button("Use a downloaded folder...")) PlanFromFolder(EditorUtility.OpenFolderPanel("Downloaded SDK folder (contains Assets)", "", ""));
                }
                if (_latestTag != null)
                {
                    bool newer = installed == null || installed.version != _latestTag.TrimStart('v');
                    EditorGUILayout.LabelField("Latest release", _latestTag + (newer ? "" : " (you have it)"));
                    if (!string.IsNullOrEmpty(_latestNotes)) EditorGUILayout.HelpBox(_latestNotes, MessageType.None);
                    if (newer && GUILayout.Button("Download and preview this update")) DownloadAndPlan();
                }
            }
            if (_update != null)
            {
                EditorGUILayout.HelpBox(string.Join("\n", DemiModSdkUpdater.Describe(_update)), MessageType.None);
                using (new EditorGUI.DisabledScope(_busy))
                {
                    if (GUILayout.Button("Apply update") && EditorUtility.DisplayDialog("Update the SDK",
                        "Update the SDK to " + _update.incoming.version + "? Save your scenes first. Replaced files are backed up.", "Update", "Cancel"))
                    {
                        string result = DemiModSdkUpdater.Apply(_update);
                        _status = "Updated. Backups and report: " + result;
                        _update = null;
                        DemiModSdkUpdater.RefreshAfterApply();
                    }
                }
            }

            EditorGUILayout.Space(12);
            var token = EditorPrefs.GetString(TokenPref, "");
            string newToken = EditorGUILayout.PasswordField(new GUIContent("GitHub token (optional)",
                "Only needed while the SDK repository is private. A token with read access to the repository."), token);
            if (newToken != token) EditorPrefs.SetString(TokenPref, newToken);
            if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        static IEnumerable<string> Truncate(List<string> lines, int max)
        {
            for (int i = 0; i < lines.Count && i < max; i++) yield return lines[i];
            if (lines.Count > max) yield return "... and " + (lines.Count - max) + " more (the full list is written to the report)";
        }

        void Run(Action work)
        {
            try { work(); _status = ""; }
            catch (Exception e) { _status = e.Message; }
        }

        void PlanFromFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            Run(() => _update = DemiModSdkUpdater.MakePlan(folder));
        }

        void PlanFromZip(string zip)
        {
            if (string.IsNullOrEmpty(zip)) return;
            Run(() => _update = DemiModSdkUpdater.MakePlan(DemiModSdkUpdater.ExtractZip(zip)));
        }

        static HttpClient Client()
        {
            var c = new HttpClient();
            c.DefaultRequestHeaders.UserAgent.ParseAdd("DemiMod-SDK-Updater");
            string token = EditorPrefs.GetString(TokenPref, "");
            if (!string.IsNullOrEmpty(token)) c.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            return c;
        }

        async void CheckGitHub()
        {
            _busy = true;
            _status = "Checking GitHub...";
            try
            {
                using (var c = Client())
                {
                    var response = await c.GetAsync("https://api.github.com/repos/" + Repo + "/releases/latest");
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    {
                        _status = "No release found. While the SDK repository is private, enter a GitHub token below, or download the zip from GitHub and use \"Use a downloaded zip\".";
                        return;
                    }
                    response.EnsureSuccessStatusCode();
                    var json = Newtonsoft.Json.Linq.JObject.Parse(await response.Content.ReadAsStringAsync());
                    _latestTag = (string)json["tag_name"];
                    _latestNotes = (string)json["body"];
                    _latestZip = (string)json["zipball_url"];
                    _status = "";
                }
            }
            catch (Exception e) { _status = "Could not reach GitHub: " + e.Message; }
            finally { _busy = false; Repaint(); }
        }

        async void DownloadAndPlan()
        {
            _busy = true;
            _status = "Downloading " + _latestTag + "...";
            try
            {
                string zip = Path.Combine(DemiModSdkUpdater.ProjectRoot, "Temp", "DemiModSdk-" + _latestTag + ".zip");
                using (var c = Client())
                {
                    var bytes = await c.GetByteArrayAsync(_latestZip);
                    await Task.Run(() => File.WriteAllBytes(zip, bytes));
                }
                PlanFromZip(zip);
            }
            catch (Exception e) { _status = "Download failed: " + e.Message; }
            finally { _busy = false; Repaint(); }
        }
    }
}
