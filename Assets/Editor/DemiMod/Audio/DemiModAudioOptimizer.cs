#if UNITY_EDITOR
using System.Collections.Generic;
using DemiMod.Audio;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Sets each clip in an audio pack to import settings that suit how the game plays it.
    /// </summary>
    // Runs before every audio pack build. Music streams, short effects load uncompressed so they start
    // instantly, and effects are mono because the game plays them in 3D. Quest gets lighter settings.
    public static class DemiModAudioOptimizer
    {
        public const float ShortSfxSeconds = 3f;
        public const float StreamSfxSeconds = 20f;
        const string Android = "Android";

        public struct ClipReport
        {
            public string title;
            public string assetPath;
            public float seconds;
            public int channels;
            public int frequency;
            public string setting;
            public bool changed;
        }

        /// <summary>Applies the settings to every clip in the pack and returns one row per clip.</summary>
        public static List<ClipReport> Optimize(AudioPackManifest manifest)
        {
            var rows = new List<ClipReport>();
            if (manifest == null || manifest.entries == null) return rows;

            foreach (AudioPackEntry entry in manifest.entries)
            {
                string path = AssetDatabase.GUIDToAssetPath(entry.editorClipGuid);
                var importer = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (importer == null || clip == null) continue;

                bool changed = Apply(importer, manifest.packType, clip.length, out string setting);
                if (changed) importer.SaveAndReimport();

                clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                rows.Add(new ClipReport
                {
                    title = string.IsNullOrEmpty(entry.title) ? clip.name : entry.title,
                    assetPath = path,
                    seconds = clip.length,
                    channels = clip.channels,
                    frequency = clip.frequency,
                    setting = setting,
                    changed = changed,
                });
            }

            return rows;
        }

        /// <summary>Writes the settings to the importer without reimporting, and returns true if anything changed.</summary>
        static bool Apply(AudioImporter importer, AudioPackType type, float seconds, out string description)
        {
            AudioImporterSampleSettings pc = importer.defaultSampleSettings;
            AudioImporterSampleSettings quest = importer.ContainsSampleSettingsOverride(Android)
                ? importer.GetOverrideSampleSettings(Android)
                : pc;

            bool mono;
            if (type == AudioPackType.Music)
            {
                mono = false;
                pc = Settings(pc, AudioClipLoadType.Streaming, AudioCompressionFormat.Vorbis, 0.7f, false);
                quest = Settings(quest, AudioClipLoadType.Streaming, AudioCompressionFormat.Vorbis, 0.5f, false);
                description = "Music: streamed, compressed";
            }
            else if (seconds <= ShortSfxSeconds)
            {
                mono = true;
                pc = Settings(pc, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, 1f, true);
                quest = Settings(quest, AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, 1f, true);
                description = "Short effect: instant playback, mono";
            }
            else if (seconds <= StreamSfxSeconds)
            {
                mono = true;
                pc = Settings(pc, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.6f, true);
                quest = Settings(quest, AudioClipLoadType.CompressedInMemory, AudioCompressionFormat.Vorbis, 0.45f, true);
                description = "Effect: compressed in memory, mono";
            }
            else
            {
                mono = true;
                pc = Settings(pc, AudioClipLoadType.Streaming, AudioCompressionFormat.Vorbis, 0.6f, false);
                quest = Settings(quest, AudioClipLoadType.Streaming, AudioCompressionFormat.Vorbis, 0.45f, false);
                description = "Long effect: streamed, mono";
            }

            bool changed = importer.forceToMono != mono || !importer.loadInBackground ||
                           !Same(importer.defaultSampleSettings, pc) ||
                           !importer.ContainsSampleSettingsOverride(Android) ||
                           !Same(importer.GetOverrideSampleSettings(Android), quest);

            if (changed)
            {
                importer.forceToMono = mono;
                importer.loadInBackground = true;
                importer.defaultSampleSettings = pc;
                importer.SetOverrideSampleSettings(Android, quest);
            }

            return changed;
        }

        static AudioImporterSampleSettings Settings(AudioImporterSampleSettings s, AudioClipLoadType load,
            AudioCompressionFormat format, float quality, bool preload)
        {
            s.loadType = load;
            s.compressionFormat = format;
            s.quality = quality;
            // Lets Unity pick the lowest sample rate that keeps the clip's sound.
            s.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
            s.preloadAudioData = preload;
            return s;
        }

        static bool Same(AudioImporterSampleSettings a, AudioImporterSampleSettings b)
        {
            return a.loadType == b.loadType && a.compressionFormat == b.compressionFormat &&
                   Mathf.Approximately(a.quality, b.quality) && a.sampleRateSetting == b.sampleRateSetting &&
                   a.preloadAudioData == b.preloadAudioData;
        }

        /// <summary>Returns the pack's problems for the export check, or an empty list when it is fine.</summary>
        public static List<string> FindProblems(AudioPackManifest manifest, out List<string> warnings)
        {
            var errors = new List<string>();
            warnings = new List<string>();

            if (manifest.entries == null || manifest.entries.Count == 0)
            {
                errors.Add("The pack has no clips. Add at least one.");
                return errors;
            }

            var ids = new HashSet<string>();
            foreach (AudioPackEntry entry in manifest.entries)
            {
                string label = string.IsNullOrEmpty(entry.title) ? "(untitled clip)" : $"'{entry.title}'";
                string path = AssetDatabase.GUIDToAssetPath(entry.editorClipGuid);
                var clip = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AudioClip>(path);

                if (clip == null)
                    errors.Add($"{label}: its audio file is missing from the project, so it cannot be built.");
                if (string.IsNullOrEmpty(entry.clipId) || !ids.Add(entry.clipId))
                    errors.Add($"{label}: missing or duplicate clip id. Remove it and add the file again.");
                if (string.IsNullOrWhiteSpace(entry.title))
                    warnings.Add("A clip has no title, so players will see its file name.");
                if (clip == null) continue;

                if (manifest.packType == AudioPackType.SoundEffects && clip.length > 60f)
                    warnings.Add($"{label} is {clip.length / 60f:F1} minutes long. Is this pack meant to be Music?");
                if (manifest.packType == AudioPackType.Music && clip.length < 10f)
                    warnings.Add($"{label} is only {clip.length:F1} s long. Is this pack meant to be Sound Effects?");
                if (clip.length > 15f * 60f)
                    warnings.Add($"{label} is over 15 minutes. Long files are fine but make the download large.");
            }

            return errors;
        }
    }
}
#endif
