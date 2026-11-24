using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Audio
{
    /// <summary>What an audio pack holds. A pack is one type only. Only add new values at the end, since published mods store the number.</summary>
    public enum AudioPackType
    {
        Music = 0,
        SoundEffects = 1,
    }

    /// <summary>One clip in a pack. The clip itself is its own Addressable; this only describes it.</summary>
    [Serializable]
    public class AudioPackEntry
    {
        [Tooltip("Stable id for this clip. Players' playlists and sound choices remember clips by it, so it never " +
                 "changes once published, even if you rename the clip or reorder the pack.")]
        public string clipId;

        [Tooltip("Addressable address the game loads this clip by. Written by the exporter; equal to clipId.")]
        public string address;

        [Tooltip("Name shown to players.")]
        public string title;

        [Tooltip("Music only: artist shown in the player's library.")]
        public string artist;

        [Tooltip("Length in seconds, filled in by the exporter.")]
        public float durationSeconds;

        [Range(0f, 1f)]
        [Tooltip("Playback volume for this clip.")]
        public float volume = 1f;

        [Tooltip("Sound effects only: repeat while playing (engine hums, ambience).")]
        public bool loop;

        [Tooltip("Exporter bookkeeping: the source clip's asset id in the SDK project. Not used by the game.")]
        public string editorClipGuid;
    }

    /// <summary>
    /// The audio pack manifest. Stores clip addresses instead of clip references so the game can load each clip only when it plays.
    /// The namespace, class and field names must match the game's copy.
    /// </summary>
    [DisallowMultipleComponent]
    public class AudioPackManifest : MonoBehaviour
    {
        public const int CurrentFormatVersion = 1;

        [Tooltip("Pack format version, so the game can read older packs after the format grows.")]
        public int formatVersion = CurrentFormatVersion;

        [Tooltip("Music or Sound Effects. One type per pack; this also decides the pack's mod.io tag.")]
        public AudioPackType packType = AudioPackType.Music;

        public string packName;
        public string author;

        public List<AudioPackEntry> entries = new List<AudioPackEntry>();
    }
}
