using System;
using System.Collections.Generic;
using UnityEngine;

namespace DemiMod.Audio
{
    /// <summary>
    /// Root component for an audio mod (music and sound effects). Goes on the mod's root prefab.
    /// Uses plain Unity types only; the game registers the groups and playlists with its audio system when the mod loads.
    /// The namespace, class and field names must match the game's copy.
    /// </summary>
    [DisallowMultipleComponent]
    public class AudioMod : MonoBehaviour
    {
        [Header("Identity")]
        public string modName;
        public string author;
        public string version = "1.0";

        [Header("Sound Effects (become sound groups in the game)")]
        public List<SoundGroupDefinition> soundGroups = new List<SoundGroupDefinition>();

        [Header("Music (become playlists in the game)")]
        public List<PlaylistDefinition> playlists = new List<PlaylistDefinition>();

        [Header("Optional: append SFX variations to existing game groups")]
        public bool appendToExistingGroups = false;
        public List<string> groupsToAppendTo = new List<string>();
    }

    /// <summary>One playable clip plus its default playback settings.</summary>
    [Serializable]
    public class AudioClipEntry
    {
        public string clipName;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
        [Range(-3f, 3f)] public float pitch = 1f;
        public bool loop = false;
    }

    /// <summary>A named sound effect with one or more clip variations, played by name in the game.</summary>
    [Serializable]
    public class SoundGroupDefinition
    {
        public string groupName;
        public List<AudioClipEntry> variations = new List<AudioClipEntry>();

        [Header("Optional: replace one of the game's own sounds")]
        [Tooltip("Leave blank to add a new sound. Set it to the name of a game sound and the game plays " +
                 "your clips in its place, for example web shots, footsteps or punch impacts.\n\n" +
                 "Several variations are spread across the game's own variations, so random picks still work. " +
                 "Unsubscribing from your pack brings the original sounds back.")]
        public string replacesGameSound = "";

        [Header("Spatialization")]
        public bool is3D = true;
        [Range(0f, 1f)] public float spatialBlend = 1f;
        public float minDistance = 1f;
        public float maxDistance = 500f;
    }

    /// <summary>One song in a playlist.</summary>
    [Serializable]
    public class MusicEntry
    {
        public string songName;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
        [Range(-3f, 3f)] public float pitch = 1f;
        public bool loop = false;
        public float customStartTime = 0f;
    }

    /// <summary>A music playlist. Use a new name to add a playlist, or a game playlist name such as "Mod Playlist" to add songs to it.</summary>
    [Serializable]
    public class PlaylistDefinition
    {
        public string playlistName;
        public List<MusicEntry> songs = new List<MusicEntry>();
        public float crossFadeTime = 1f;
        public bool fadeInFirstSong = false;
        public bool fadeOutLastSong = false;
    }
}
