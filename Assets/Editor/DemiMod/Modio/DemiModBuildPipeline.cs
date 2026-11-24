#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DemiMod.ModioIntegration;
using Modio;
using Modio.Errors;
using Modio.Mods;
using Modio.Mods.Builder;
using UnityEditor;
using UnityEngine;

namespace DemiMod.Pipeline
{
    /// <summary>
    /// Builds mods for Windows and Android and uploads them to mod.io from a queue that survives domain reloads.
    /// </summary>
    // Switching build target reloads scripts, so the queue is saved to a file in Library and picked up again on load.
    [InitializeOnLoad]
    public static class DemiModBuildPipeline
    {
        const string Win = "Windows";
        const string Android = "Android";

        static readonly string QueuePath =
            Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", "DemiModBuildQueue.json");

        static Task<(Error error, Mod mod)> _uploadTask;
        static string _uploadingJobId;

        /// <summary>In-memory copy of the queue file so Tick does not read the disk every frame.</summary>
        static DemiModBuildQueueData _cache;

        /// <summary>Max automatic attempts per job before it is parked for the creator to look at.</summary>
        public const int MaxAttempts = 4;

        static DemiModBuildPipeline()
        {
            _cache = null;               // a reload invalidates any cached state
            _uploadTask = null;          // an in-flight Task cannot survive a reload
            _uploadingJobId = null;
            EditorApplication.update += Tick;
        }

        /// <summary>Queues a build of the given platforms for one mod, then an upload (existingModId 0 creates a new mod).</summary>
        public static void EnqueueBuildAndUpload(
            DemiModBase.ModType modType,
            string finalPath,
            string rawTargetName,
            IEnumerable<string> platformsInOrder,
            DemiModUploadRequest uploadRequest,
            long existingModId = 0,
            string version = "1.0.0",
            string changelog = "")
        {
            var job = new DemiModBuildJob
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 8),
                modType = (int)modType,
                finalPath = finalPath,
                rawTargetName = rawTargetName,
                platforms = platformsInOrder.ToList(),
                nextPlatformIndex = 0,
                builtFolders = new List<string>(),
                step = StepBuild,
                doUpload = uploadRequest != null,
                existingModId = existingModId,
                modName = uploadRequest?.Name,
                summary = uploadRequest?.Summary,
                description = uploadRequest?.Description,
                logoPath = uploadRequest?.LogoFilePath,
                tagsCsv = uploadRequest?.Tags != null ? string.Join(",", uploadRequest.Tags) : "",
                metadataBlob = uploadRequest?.MetadataBlob,
                // JsonUtility can't store a bool?, so whether visibility was set is saved separately.
                // Otherwise every job would make its mod public.
                visibleSpecified = uploadRequest?.Visible.HasValue ?? false,
                visible = uploadRequest?.Visible ?? false,
                version = version,
                changelog = changelog,
            };

            // The job saves open scenes when it builds later, so ask now. Cancel queues nothing.
            if (!Application.isBatchMode && !DemiMod.EditorUI.DemiModExportGate.SuppressPrompts &&
                !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.LogWarning($"[DemiModPipeline] Not queued: '{rawTargetName}' needs the open scenes saved before it can build.");
                return;
            }

            var data = Load();
            data.jobs.Add(job);
            Save(data);

            Debug.Log($"[DemiModPipeline] Queued job {job.id}: {modType} '{rawTargetName}' " +
                      $"[{string.Join(", ", job.platforms)}] " +
                      (existingModId == 0 ? "(create)" : $"(update {existingModId})"));
        }

        /// <summary>Queues both platforms for one mod, starting with the active one.</summary>
        public static void EnqueueDualPlatform(
            DemiModBase.ModType modType, string finalPath, string rawTargetName,
            DemiModUploadRequest uploadRequest, long existingModId = 0,
            string version = "1.0.0", string changelog = "")
        {
            string current = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android ? Android : Win;
            string other = current == Android ? Win : Android;
            EnqueueBuildAndUpload(modType, finalPath, rawTargetName,
                new[] { current, other }, uploadRequest, existingModId, version, changelog);
        }

        public static int PendingJobCount =>
            Load().jobs.Count(j => j.step != StepDone && j.step != StepFailed && j.step != StepNeedsReview);

        public static int ProblemJobCount =>
            Load().jobs.Count(j => j.step == StepFailed || j.step == StepNeedsReview);

        public static string StatusSummary()
        {
            var data = Load();
            if (data.jobs.Count == 0) return "No build jobs queued.";
            return string.Join("\n", data.jobs.Select(j =>
                $"• {j.id} {(DemiModBase.ModType)j.modType} '{j.rawTargetName}': {j.step} " +
                $"({j.nextPlatformIndex}/{j.platforms.Count} platforms)"));
        }

        [MenuItem("Project Demigod/Build Pipeline/Show Queue Status")]
        public static void LogStatus() => Debug.Log("[DemiModPipeline]\n" + StatusSummary());

        /// <summary>Jobs that failed or need a decision from you.</summary>
        public static List<DemiModBuildJob> GetProblemJobs() =>
            Load().jobs.Where(j => j.step == StepFailed || j.step == StepNeedsReview).ToList();

        [MenuItem("Project Demigod/Build Pipeline/Show Failures")]
        public static void LogFailures()
        {
            List<DemiModBuildJob> bad = GetProblemJobs();
            if (bad.Count == 0) { Debug.Log("[DemiModPipeline] No failed or parked jobs."); return; }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"[DemiModPipeline] {bad.Count} job(s) need attention:");
            foreach (DemiModBuildJob j in bad)
                sb.AppendLine($"  • {(DemiModBase.ModType)j.modType} '{j.rawTargetName}': {j.step} " +
                              $"after {j.attempts} attempt(s): {j.lastError}");
            Debug.LogError(sb.ToString());
        }

        [MenuItem("Project Demigod/Build Pipeline/Retry Failed Jobs")]
        public static void RetryFailed()
        {
            DemiModBuildQueueData data = Load();
            int n = 0;

            // Only retry failures. A job parked for review may have already created its mod, so a retry could duplicate it.
            foreach (DemiModBuildJob j in data.jobs.Where(j => j.step == StepFailed))
            {
                j.step = StepUpload;
                j.attempts = 0;
                j.retryNotBeforeEditorTime = 0;
                j.uploadInFlight = false;
                n++;
            }

            Save(data);
            Debug.Log($"[DemiModPipeline] Re-armed {n} failed job(s). Jobs parked for review are untouched, " +
                      "check those on mod.io first.");
        }

        [MenuItem("Project Demigod/Build Pipeline/Clear Queue")]
        public static void ClearQueue()
        {
            DemiModBuildQueueData data = Load();
            int pending = data.jobs.Count(j => j.step != StepDone && j.step != StepFailed);

            if (pending > 0 && !EditorUtility.DisplayDialog(
                    "Clear build queue",
                    $"{pending} job(s) have not finished. Clearing forgets them completely, and " +
                    "anything mid-upload will not be resumed or reported.\n\nClear anyway?",
                    "Clear", "Cancel"))
                return;

            if (File.Exists(QueuePath)) File.Delete(QueuePath);
            _cache = null;
            _uploadTask = null;
            _uploadingJobId = null;
            Debug.Log("[DemiModPipeline] Queue cleared.");
        }

        static void Tick()
        {
            // Wait while Unity is compiling, importing or building.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer)
                return;

            DemiModBuildQueueData data = Load();
            DemiModBuildJob job = data.jobs.FirstOrDefault(
                j => j.step != StepDone && j.step != StepFailed && j.step != StepNeedsReview);
            if (job == null) return;

            switch (job.step)
            {
                case StepBuild:
                    AdvanceBuild(job, data);
                    break;
                case StepUpload:
                    AdvanceUpload(job, data);
                    break;
            }
        }

        static void AdvanceBuild(DemiModBuildJob job, DemiModBuildQueueData data)
        {
            // All platforms are built. Check the output before uploading.
            if (job.nextPlatformIndex >= job.platforms.Count)
            {
                string bad = VerifyBuiltContent(job);
                if (bad != null)
                {
                    job.step = StepNeedsReview;
                    job.lastError = bad;
                    Save(data);
                    Debug.LogError($"[DemiModPipeline] Job {job.id} blocked before upload: {bad}");
                    return;
                }

                job.step = StepUpload;
                Save(data);
                return;
            }

            string platform = job.platforms[job.nextPlatformIndex];
            BuildTarget desired = ToBuildTarget(platform);

            if (EditorUserBuildSettings.activeBuildTarget != desired)
            {
                if (!job.switchRequested)
                {
                    job.switchRequested = true;
                    Save(data); // save before switching, the reload reads this file back
                    Debug.Log($"[DemiModPipeline] Job {job.id}: switching to {platform} (domain reload expected)...");
                    EditorUserBuildSettings.SwitchActiveBuildTarget(ToBuildTargetGroup(platform), desired);
                }
                // Switch already requested, wait for the reload to finish.
                return;
            }

            job.switchRequested = false;
            string folder;
            DemiModBase.UnattendedBuild = true;   // queued jobs never stop on a dialog
            try
            {
                folder = DemiModBase.BuildAddressableForPlatform(
                    (DemiModBase.ModType)job.modType, job.finalPath, job.rawTargetName, desired);
            }
            finally
            {
                DemiModBase.UnattendedBuild = false;
            }

            if (string.IsNullOrEmpty(folder))
            {
                job.step = StepFailed;
                Save(data);
                Debug.LogError($"[DemiModPipeline] Job {job.id}: build failed for {platform}.");
                return;
            }

            job.builtFolders.Add(folder);
            job.nextPlatformIndex++;
            Save(data);
        }

        static void AdvanceUpload(DemiModBuildJob job, DemiModBuildQueueData data)
        {
            if (!job.doUpload)
            {
                job.step = StepDone;
                Save(data);
                LogDone(job);
                return;
            }

            // A reload interrupted an upload. Retrying an update is safe, but retrying a create could publish
            // a duplicate mod, so that case is parked for review.
            if (job.uploadInFlight && _uploadingJobId != job.id)
            {
                job.uploadInFlight = false;

                if (job.existingModId == 0)
                {
                    job.step = StepNeedsReview;
                    job.lastError = "The editor reloaded while this new mod was uploading. It may already " +
                                    "exist on mod.io. Check your profile before retrying, or this would " +
                                    "publish a duplicate.";
                    Save(data);
                    Debug.LogWarning($"[DemiModPipeline] Job {job.id} parked for review: {job.lastError}");
                    return;
                }

                Debug.Log($"[DemiModPipeline] Job {job.id}: reload interrupted the upload; retrying " +
                          "(updates an existing mod, so a repeat is safe).");
            }

            if (EditorApplication.timeSinceStartup < job.retryNotBeforeEditorTime) return;

            if (_uploadingJobId != job.id)
            {
                _uploadingJobId = job.id;
                job.uploadInFlight = true;
                job.attempts++;
                Save(data);

                _uploadTask = RunUploadSafe(job);
                Debug.Log($"[DemiModPipeline] Job {job.id}: uploading {job.builtFolders.Count} platform " +
                          $"build(s) to mod.io (attempt {job.attempts}/{MaxAttempts})...");
                return;
            }

            if (_uploadTask == null || !_uploadTask.IsCompleted) return;

            (Error error, Mod mod) = _uploadTask.Result;
            _uploadTask = null;
            _uploadingJobId = null;
            job.uploadInFlight = false;

            if (!error)
            {
                job.step = StepDone;
                Save(data);
                LogDone(job, mod);
                return;
            }

            job.lastError = error.ToString();

            if (job.attempts < MaxAttempts)
            {
                double wait = RetryDelaySeconds(error, job.attempts);
                job.retryNotBeforeEditorTime = EditorApplication.timeSinceStartup + wait;
                Save(data);
                Debug.LogWarning($"[DemiModPipeline] Job {job.id}: upload failed ({error}). " +
                                 $"Retrying in {wait:F0}s (attempt {job.attempts}/{MaxAttempts}).");
                return;
            }

            job.step = StepFailed;
            Save(data);
            Debug.LogError($"[DemiModPipeline] Job {job.id} '{job.rawTargetName}' failed after " +
                           $"{job.attempts} attempts: {error}");
        }

        /// <summary>
        /// Checks that each build's catalog contains the job's asset before upload. Returns null if fine, else the reason.
        /// </summary>
        // Guards against the Addressables group changing between queueing and building.
        static string VerifyBuiltContent(DemiModBuildJob job)
        {
            if (string.IsNullOrEmpty(job.finalPath)) return "Job has no source path to verify against.";
            if (job.builtFolders == null || job.builtFolders.Count == 0) return "No build output was produced.";

            for (int i = 0; i < job.builtFolders.Count; i++)
            {
                string folder = job.builtFolders[i];
                string platform = i < job.platforms.Count ? job.platforms[i] : "?";

                if (!Directory.Exists(folder))
                    return $"The {platform} build folder is missing ({folder}).";

                string[] catalogs = Directory.GetFiles(folder, "catalog_*.json");
                if (catalogs.Length == 0)
                    return $"The {platform} build produced no catalog, so the bundle would not load in game.";

                string keys;
                try { keys = DecodeCatalogKeys(File.ReadAllText(catalogs[0])); }
                catch (Exception e) { return $"Could not read the {platform} catalog: {e.Message}"; }

                if (keys == null)
                    return $"The {platform} catalog has no key table, so it is not a usable Addressables catalog.";

                if (keys.IndexOf(job.finalPath, StringComparison.OrdinalIgnoreCase) < 0)
                    return $"The {platform} build does not contain '{job.finalPath}'. Something changed the " +
                           "Addressables group between queueing and building, so this would upload the wrong " +
                           "content to the mod. Rebuild and check the group before retrying.";
            }

            return null;
        }

        /// <summary>Decodes the base64 key table in a catalog and returns its readable text.</summary>
        static string DecodeCatalogKeys(string catalogJson)
        {
            const string marker = "m_KeyDataString\":\"";
            int start = catalogJson.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return null;

            start += marker.Length;
            int end = catalogJson.IndexOf('"', start);
            if (end <= start) return null;

            byte[] raw = Convert.FromBase64String(catalogJson.Substring(start, end - start));
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (byte b in raw) sb.Append(b >= 32 && b < 127 ? (char)b : '\n');
            return sb.ToString();
        }

        // Uses mod.io's Retry-After when rate limited, otherwise backs off exponentially.
        static double RetryDelaySeconds(Error error, int attempts)
        {
            if (error is RateLimitError rl && rl.RetryAfterSeconds > 0)
                return rl.RetryAfterSeconds + 1;

            return Math.Min(300, 15 * Math.Pow(2, Math.Max(0, attempts - 1)));
        }

        /// <summary>Runs the upload and turns any exception into an error so Tick never throws.</summary>
        static async Task<(Error error, Mod mod)> RunUploadSafe(DemiModBuildJob job)
        {
            try
            {
                return await RunUpload(job);
            }
            catch (Exception e)
            {
                Debug.LogError($"[DemiModPipeline] Job {job.id}: upload threw: {e}");
                return (Error.Unknown, null);
            }
        }

        static async Task<(Error error, Mod mod)> RunUpload(DemiModBuildJob job)
        {
            var builds = new List<DemiModPlatformBuild>();
            for (int i = 0; i < job.platforms.Count && i < job.builtFolders.Count; i++)
            {
                builds.Add(new DemiModPlatformBuild
                {
                    Platform = ToModioPlatform(job.platforms[i]),
                    DirectoryPath = job.builtFolders[i],
                    Version = job.version,
                    Changelog = job.changelog,
                });
            }

            var request = new DemiModUploadRequest
            {
                Name = job.modName,
                Summary = job.summary,
                Description = job.description,
                LogoFilePath = job.logoPath,
                Tags = string.IsNullOrEmpty(job.tagsCsv)
                    ? Array.Empty<string>()
                    : job.tagsCsv.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToArray(),
                Visible = job.visibleSpecified ? job.visible : (bool?)null,
                // Carries the mod type marker the game reads.
                MetadataBlob = job.metadataBlob,
            };

            if (job.existingModId == 0)
                return await DemiModioService.CreateModAsync(request, builds);

            Mod existing = DemiModioService.GetModById(job.existingModId);
            return await DemiModioService.UpdateModAsync(existing, request, builds);
        }

        static void LogDone(DemiModBuildJob job, Mod mod = null)
        {
            string who = mod != null ? $"'{mod.Name}' (id {(long)mod.Id})" : $"'{job.rawTargetName}'";
            Debug.Log($"[DemiModPipeline] ✔ Job {job.id} complete: {who}, " +
                      $"{job.builtFolders.Count} platform build(s).");

            // Remove finished jobs from the queue.
            var data = Load();
            data.jobs.RemoveAll(j => j.id == job.id);
            Save(data);
        }

        const string StepBuild = "Build";
        const string StepUpload = "Upload";
        const string StepDone = "Done";
        const string StepFailed = "Failed";
        const string StepNeedsReview = "NeedsReview";

        static BuildTarget ToBuildTarget(string platform) =>
            platform == Android ? BuildTarget.Android : BuildTarget.StandaloneWindows64;

        static BuildTargetGroup ToBuildTargetGroup(string platform) =>
            platform == Android ? BuildTargetGroup.Android : BuildTargetGroup.Standalone;

        static ModfileBuilder.Platform ToModioPlatform(string platform) =>
            platform == Android ? ModfileBuilder.Platform.Android : ModfileBuilder.Platform.Windows;

        static DemiModBuildQueueData Load()
        {
            if (_cache != null) return _cache;

            try
            {
                if (File.Exists(QueuePath))
                    _cache = JsonUtility.FromJson<DemiModBuildQueueData>(File.ReadAllText(QueuePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DemiModPipeline] Could not read queue: {e.Message}");
            }

            return _cache ??= new DemiModBuildQueueData();
        }

        static void Save(DemiModBuildQueueData data)
        {
            _cache = data;
            try
            {
                File.WriteAllText(QueuePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"[DemiModPipeline] Could not write queue: {e.Message}");
            }
        }
    }

    [Serializable]
    public class DemiModBuildJob
    {
        public string id;
        public int modType;
        public string finalPath;
        public string rawTargetName;
        public List<string> platforms = new List<string>();
        public int nextPlatformIndex;
        public List<string> builtFolders = new List<string>();
        public string step;
        public bool switchRequested;

        public bool doUpload;
        public long existingModId;
        public string modName;
        public string summary;
        public string description;
        public string logoPath;
        public string tagsCsv;
        /// <summary>mod.io metadata blob with demigodModType, used by the game when tags don't give the type.</summary>
        public string metadataBlob;
        public bool visible;

        /// <summary>When false, the mod's current visibility is left alone.</summary>
        public bool visibleSpecified;

        public string version = "1.0.0";
        public string changelog;

        /// <summary>Saved before an upload starts so an interrupted upload can be detected.</summary>
        public bool uploadInFlight;

        public int attempts;

        /// <summary>Editor time before which this job is not retried.</summary>
        public double retryNotBeforeEditorTime;

        public string lastError;
    }

    [Serializable]
    public class DemiModBuildQueueData
    {
        public List<DemiModBuildJob> jobs = new List<DemiModBuildJob>();
    }
}
#endif
