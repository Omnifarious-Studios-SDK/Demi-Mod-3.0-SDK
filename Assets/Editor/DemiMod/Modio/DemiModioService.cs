#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Modio;
using Modio.API;
using Modio.Authentication;
using Modio.Errors;
using Modio.Mods;
using Modio.Mods.Builder;
using Modio.Unity;
using Modio.Users;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DemiMod.ModioIntegration
{
    /// <summary>
    /// Editor wrapper around the mod.io SDK: sign-in, creating and updating mods, and uploading platform builds.
    /// </summary>
    public static class DemiModioService
    {
        /// <summary>Project Demigod's mod.io game id.</summary>
        public const long DemigodGameId = 4747;

        public static bool IsInitialized => ModioClient.IsInitialized;

        public static bool IsAuthenticated
            => ModioClient.IsInitialized && (User.Current?.IsAuthenticated ?? false);

        public static string CurrentUsername => User.Current?.Profile.Username;

        static bool _authServiceBound;

        // The email auth service waits on this for the emailed code. The login window
        // completes it with SubmitSecurityCode or CancelSecurityCode.
        static TaskCompletionSource<string> _securityCodeTcs;

        public static bool IsAwaitingSecurityCode
            => _securityCodeTcs != null && !_securityCodeTcs.Task.IsCompleted;

        static Task<string> ProvideSecurityCodeAsync()
        {
            _securityCodeTcs = new TaskCompletionSource<string>();
            return _securityCodeTcs.Task;
        }

        /// <summary>Passes the typed code to the pending sign-in.</summary>
        public static void SubmitSecurityCode(string code) => _securityCodeTcs?.TrySetResult(code);

        /// <summary>Cancels the pending sign-in.</summary>
        public static void CancelSecurityCode() => _securityCodeTcs?.TrySetResult(null);

        /// <summary>Initializes the mod.io client from the project's settings asset if needed.</summary>
        public static async Task<Error> EnsureInitializedAsync()
        {
            if (ModioClient.IsInitialized) return Error.None;

            var settingsAsset = Resources.Load<ModioUnitySettings>(ModioUnitySettings.DefaultResourceName);
            if (settingsAsset == null)
            {
                Debug.LogError(
                    $"[DemiModio] Missing mod.io settings at Resources/{ModioUnitySettings.DefaultResourceName}. " +
                    "Create it via Tools > mod.io > Edit Settings, then set Game Id and API Key.");
                return new Error(ErrorCode.MISSING_COMPONENTS);
            }

            ModioSettings settings = settingsAsset.Settings;
            if (settings == null || string.IsNullOrEmpty(settings.APIKey) || settings.GameId <= 0)
            {
                Debug.LogError(
                    "[DemiModio] mod.io settings are incomplete. Set a valid Game Id and API Key " +
                    "via Tools > mod.io > Edit Settings.");
                return new Error(ErrorCode.INVALID_APIKEY);
            }

            BindAuthService();

            // The SDK only uploads, so turn off mod installation management. Otherwise it can touch the game's
            // installed mods on the same PC. Done on a copy so the settings asset is not changed.
            settings = settings.ShallowClone();
            var platformSettings = new List<IModioServiceSettings>(settings.PlatformSettings ?? Array.Empty<IModioServiceSettings>());
            platformSettings.RemoveAll(s => s is Modio.Settings.ModInstallationManagementSettings);
            platformSettings.Add(new Modio.Settings.ModInstallationManagementSettings { AutoActivate = false });
            settings.PlatformSettings = platformSettings.ToArray();

            Error error = await ModioClient.Init(settings);
            if (error)
                Debug.LogError($"[DemiModio] mod.io init failed: {error}");

            return error;
        }

        static void BindAuthService()
        {
            if (_authServiceBound) return;

            // DeveloperOverride priority replaces the plugin's default email auth with this one.
            ModioServices.Bind<IModioAuthService>()
                         .FromInstance(
                             new ModioEmailAuthService(ProvideSecurityCodeAsync),
                             ModioServicePriority.DeveloperOverride);

            _authServiceBound = true;
        }

        /// <summary>Starts email sign-in and waits for <see cref="SubmitSecurityCode"/> or <see cref="CancelSecurityCode"/>.</summary>
        public static async Task<Error> StartEmailLoginAsync(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return new Error(ErrorCode.BAD_PARAMETER);

            Error error = await EnsureInitializedAsync();
            if (error) return error;

            error = await ModioClient.AuthService.Authenticate(displayedTerms: true, thirdPartyEmail: email);
            if (error) return error;

            // The profile syncs in the background after sign-in, so fetch it now to have the username ready.
            if (User.Current != null)
                await User.Current.SyncProfile();

            return Error.None;
        }

        public static async Task LogoutAsync()
        {
            if (!ModioClient.IsInitialized) return;
            await User.LogOut();
        }

        /// <summary>Fetches the signed-in user's mods for this game from the API.</summary>
        public static async Task<(Error error, IReadOnlyList<Mod> mods)> GetMyModsAsync()
        {
            Error error = await EnsureInitializedAsync();
            if (error) return (error, Array.Empty<Mod>());

            if (!IsAuthenticated)
            {
                Debug.LogWarning("[DemiModio] GetMyMods called while not authenticated.");
                return (Error.Unknown, Array.Empty<Mod>());
            }

            return await User.Current.GetUserCreations(filterForGame: true);
        }

        public static Mod GetModById(long modId) => Mod.Get(modId);

        /// <summary>Mod count, downloads, subscribers and best popularity rank for the signed-in creator.</summary>
        public static async Task<(Error error, DemiModCreatorStats stats)> GetCreatorStatsAsync()
        {
            Error error = await EnsureInitializedAsync();
            if (error) return (error, DemiModCreatorStats.Empty);

            if (!IsAuthenticated)
                return (Error.Unknown, DemiModCreatorStats.Empty);

            (Error modsError, IReadOnlyList<Mod> mods) = await GetMyModsAsync();
            if (modsError) return (modsError, DemiModCreatorStats.Empty);

            var stats = new DemiModCreatorStats { ModCount = mods.Count };
            var ids = new List<long>(mods.Count);

            foreach (Mod m in mods)
            {
                ids.Add((long)m.Id);
                if (m.Stats == null) continue;
                stats.TotalDownloads += m.Stats.Downloads;
                stats.TotalSubscribers += m.Stats.Subscribers;
            }

            (bool ok, long pos, long total) = await TryGetBestPopularityRankAsync(ids);
            stats.HasRank = ok;
            stats.BestRankPosition = pos;
            stats.BestRankTotalMods = total;

            return (Error.None, stats);
        }

        /// <summary>Best popularity rank across the given mods, or ok=false if it can't be read.</summary>
        // The rank endpoint is internal to the mod.io plugin, so it is called through reflection.
        static async Task<(bool ok, long pos, long total)> TryGetBestPopularityRankAsync(IReadOnlyList<long> modIds)
        {
            try
            {
                if (modIds == null || modIds.Count == 0) return (false, 0, 0);

                ModioAPI.Stats.GetModsStatsFilter filter = ModioAPI.Stats.FilterGetModsStats(0, 100);

                // Set the id list directly in the format mod.io expects. Results are still filtered below.
                SetFilterParam(filter, "mod_id-in", string.Join(",", modIds));

                Type statsType = typeof(ModioAPI).GetNestedType("Stats", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo method = statsType?.GetMethod("GetModsStatsAsJToken",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (method == null) return (false, 0, 0);

                if (method.Invoke(null, new object[] { filter }) is not Task task) return (false, 0, 0);
                await task;

                object tuple = task.GetType().GetProperty("Result")?.GetValue(task);
                if (tuple?.GetType().GetField("Item2")?.GetValue(tuple) is not JToken json) return (false, 0, 0);

                // Only count the creator's own mods.
                var idSet = new HashSet<long>(modIds);
                JToken data = json["data"] ?? json;
                long bestPos = long.MaxValue, bestTotal = 0;

                foreach (JToken entry in data)
                {
                    long modId = entry.Value<long?>("mod_id") ?? -1;
                    if (!idSet.Contains(modId)) continue;

                    long pos = entry.Value<long?>("popularity_rank_position") ?? 0;
                    long tot = entry.Value<long?>("popularity_rank_total_mods") ?? 0;
                    if (pos > 0 && pos < bestPos) { bestPos = pos; bestTotal = tot; }
                }

                if (bestPos == long.MaxValue) return (false, 0, 0);
                return (true, bestPos, bestTotal);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DemiModio] Popularity rank unavailable (reflection into internal stats API failed): {e.Message}");
                return (false, 0, 0);
            }
        }

        /// <summary>Sets a raw key/value on a mod.io <c>SearchFilter</c>'s internal parameter bag.</summary>
        static void SetFilterParam(object filter, string key, object value)
        {
            Type t = filter.GetType();
            FieldInfo field = null;
            while (t != null && field == null)
            {
                field = t.GetField("Parameters", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                t = t.BaseType;
            }

            if (field?.GetValue(filter) is System.Collections.IDictionary dict)
                dict[key] = value;
        }

        /// <summary>Creates a new mod and uploads every platform build to it.</summary>
        public static async Task<(Error error, Mod mod)> CreateModAsync(
            DemiModUploadRequest request,
            IList<DemiModPlatformBuild> builds)
        {
            Error error = await EnsureInitializedAsync();
            if (error) return (error, null);

            if (!IsAuthenticated)
            {
                Debug.LogError("[DemiModio] Must be signed in to mod.io before creating a mod.");
                return (Error.Unknown, null);
            }

            error = request.Validate(requireLogo: true);
            if (error) return (error, null);

            ModBuilder builder = Mod.Create()
                                    .SetName(request.Name)
                                    .SetSummary(request.Summary)
                                    .SetLogo(request.LogoFilePath)
                                    // New mods stay hidden unless asked to be public.
                                    .SetVisible(request.Visible ?? false);

            if (!string.IsNullOrEmpty(request.Description)) builder.SetDescription(request.Description);
            if (!string.IsNullOrEmpty(request.MetadataBlob)) builder.SetMetadataBlob(request.MetadataBlob);
            if (request.Tags is { Length: > 0 }) builder.SetTags(request.Tags);
            if (request.GalleryFilePaths is { Length: > 0 }) builder.SetGallery(request.GalleryFilePaths);

            DemiModPlatformBuild? firstBuild = builds is { Count: > 0 } ? builds[0] : (DemiModPlatformBuild?)null;
            if (firstBuild.HasValue)
                ApplyModfile(builder.EditModfile(), firstBuild.Value);

            Mod mod;
            (error, mod) = await builder.Publish();
            if (error || mod == null)
            {
                Debug.LogError($"[DemiModio] Failed to create mod '{request.Name}': {error}");
                return (error, mod);
            }

            Debug.Log($"[DemiModio] Created mod '{mod.Name}' (id {mod.Id}).");

            for (int i = 1; i < (builds?.Count ?? 0); i++)
            {
                Error platformError = await UploadPlatformModfileAsync(mod, builds[i]);
                if (platformError)
                    error = platformError; // report the last failure, keep going
            }

            return (error, mod);
        }

        /// <summary>Updates the fields set on the request and uploads any new platform builds.</summary>
        public static async Task<(Error error, Mod mod)> UpdateModAsync(
            Mod existing,
            DemiModUploadRequest request,
            IList<DemiModPlatformBuild> builds = null)
        {
            if (existing == null) return (new Error(ErrorCode.BAD_PARAMETER), null);

            Error error = await EnsureInitializedAsync();
            if (error) return (error, existing);

            if (!IsAuthenticated)
            {
                Debug.LogError("[DemiModio] Must be signed in to mod.io before updating a mod.");
                return (Error.Unknown, existing);
            }

            ModBuilder builder = existing.Edit();
            bool anyChange = false;

            if (request != null)
            {
                if (!string.IsNullOrEmpty(request.Name)) { builder.SetName(request.Name); anyChange = true; }
                if (!string.IsNullOrEmpty(request.Summary)) { builder.SetSummary(request.Summary); anyChange = true; }
                if (!string.IsNullOrEmpty(request.Description)) { builder.SetDescription(request.Description); anyChange = true; }
                if (!string.IsNullOrEmpty(request.LogoFilePath)) { builder.SetLogo(request.LogoFilePath); anyChange = true; }
                if (!string.IsNullOrEmpty(request.MetadataBlob)) { builder.SetMetadataBlob(request.MetadataBlob); anyChange = true; }
                if (request.Tags is { Length: > 0 }) { builder.SetTags(request.Tags); anyChange = true; }
                if (request.GalleryFilePaths is { Length: > 0 }) { builder.SetGallery(request.GalleryFilePaths); anyChange = true; }
            }

            DemiModPlatformBuild? firstBuild = builds is { Count: > 0 } ? builds[0] : (DemiModPlatformBuild?)null;
            if (firstBuild.HasValue)
            {
                ApplyModfile(builder.EditModfile(), firstBuild.Value);
                anyChange = true;
            }

            if (!anyChange)
            {
                Debug.LogWarning($"[DemiModio] UpdateMod for '{existing.Name}' had nothing to change.");
                return (Error.None, existing);
            }

            Mod mod;
            (error, mod) = await builder.Publish();
            if (error)
                Debug.LogError($"[DemiModio] Failed to update mod '{existing.Name}': {error}");

            for (int i = 1; i < (builds?.Count ?? 0); i++)
            {
                Error platformError = await UploadPlatformModfileAsync(existing, builds[i]);
                if (platformError) error = platformError;
            }

            return (error, mod ?? existing);
        }

        /// <summary>Uploads one platform build to an existing mod.</summary>
        public static async Task<Error> UploadPlatformModfileAsync(Mod mod, DemiModPlatformBuild build)
        {
            if (mod == null) return new Error(ErrorCode.BAD_PARAMETER);

            Error error = build.Validate();
            if (error) return error;

            error = await EnsureInitializedAsync();
            if (error) return error;

            ModBuilder builder = mod.Edit();
            ApplyModfile(builder.EditModfile(), build);

            (error, _) = await builder.Publish();
            if (error)
                Debug.LogError($"[DemiModio] Failed to upload {build.Platform} modfile for '{mod.Name}': {error}");
            else
                Debug.Log($"[DemiModio] Uploaded {build.Platform} modfile for '{mod.Name}'.");

            return error;
        }

        static void ApplyModfile(ModfileBuilder modfile, DemiModPlatformBuild build)
        {
            modfile.SetSourceDirectoryPath(build.DirectoryPath)
                   .SetPlatform(build.Platform);

            if (!string.IsNullOrEmpty(build.Version)) modfile.SetVersion(build.Version);
            if (!string.IsNullOrEmpty(build.Changelog)) modfile.SetChangelog(build.Changelog);

            modfile.FinishModfile();
        }

        /// <summary>Maps a build target to its mod.io platform: Windows for PCVR, Android for Quest.</summary>
        public static bool TryGetModioPlatform(UnityEditor.BuildTarget target, out ModfileBuilder.Platform platform)
        {
            switch (target)
            {
                case UnityEditor.BuildTarget.StandaloneWindows64:
                case UnityEditor.BuildTarget.StandaloneWindows:
                    platform = ModfileBuilder.Platform.Windows;
                    return true;
                case UnityEditor.BuildTarget.Android:
                    platform = ModfileBuilder.Platform.Android;
                    return true;
                default:
                    platform = ModfileBuilder.Platform.Windows;
                    return false;
            }
        }
    }

    /// <summary>Creator stats shown in the mod.io window.</summary>
    public struct DemiModCreatorStats
    {
        public int ModCount;
        public long TotalDownloads;
        public long TotalSubscribers;
        public bool HasRank;
        public long BestRankPosition;
        public long BestRankTotalMods;

        public static DemiModCreatorStats Empty => new DemiModCreatorStats();
    }

    /// <summary>Metadata for creating or updating a mod profile on mod.io.</summary>
    public class DemiModUploadRequest
    {
        public string Name;
        public string Summary;
        public string Description;
        /// <summary>Absolute path to a .png/.jpg logo (required for new mods).</summary>
        public string LogoFilePath;
        /// <summary>Absolute paths to gallery images (optional).</summary>
        public string[] GalleryFilePaths;
        public string[] Tags;
        public string MetadataBlob;

        /// <summary>Public visibility. Null leaves the mod's current setting alone, so hidden mods stay hidden.</summary>
        public bool? Visible;

        public Error Validate(bool requireLogo)
        {
            if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Summary))
            {
                Debug.LogError("[DemiModio] A mod needs both a Name and a Summary.");
                return new Error(ErrorCode.BAD_PARAMETER);
            }

            if (requireLogo && string.IsNullOrWhiteSpace(LogoFilePath))
            {
                Debug.LogError("[DemiModio] A new mod needs a logo image before it can be published.");
                return new Error(ErrorCode.BAD_PARAMETER);
            }

            return Error.None;
        }
    }

    /// <summary>A single platform's built Addressables folder, ready to upload.</summary>
    public struct DemiModPlatformBuild
    {
        public ModfileBuilder.Platform Platform;
        /// <summary>Absolute path to the built Addressables directory for this platform.</summary>
        public string DirectoryPath;
        public string Version;
        public string Changelog;

        public Error Validate()
        {
            if (string.IsNullOrWhiteSpace(DirectoryPath) || !System.IO.Directory.Exists(DirectoryPath))
            {
                Debug.LogError($"[DemiModio] Platform build directory does not exist: '{DirectoryPath}'.");
                return new Error(ErrorCode.BAD_PARAMETER);
            }

            return Error.None;
        }
    }
}
#endif
