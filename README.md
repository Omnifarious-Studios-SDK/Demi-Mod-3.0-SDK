# Project Demi-Mod SDK 3.0

The official modding kit for Project Demigod 3.0. Build avatars, weapons, enemies, maps,and audio packs, then publish them to mod.io for both PCVR and Quest, all from inside Unity.

## Requirements

- **Unity 6000.3.29f1**. Open this project with exactly this version. Mods built with the old
  2022 SDK still load in the game, but new mods MUST be built with this one.
- Unity modules: **Windows Build Support** (PC VR) and **Android Build Support** (Quest, with OpenJDK and the Android SDK/NDK).
- A mod.io account (sign in from the SDK inside Unity; the sign-in code is emailed to you).

Mods built with this SDK are tagged **"3.0+ Mod"** on mod.io automatically to stop 2.0 users from getting the wrong mods that wont work.

## Where things are

Everything lives under the **Project Demigod** menu:

| Menu | What it does |
|---|---|
| Avatar Mod Exporter | Turn a humanoid model into a player avatar: setup, materials, hand poses (baked, no play mode), Tune Poses, Mirror Hands, add belt and wrist detection, build. "Edit Existing Avatar" reopens an avatar you already set up. |
| Weapon Mod Exporter | Melee weapons (handle, stabber, arc wave, auto-placed markers, auto colliders) and guns ("Setup Firearm (Auto)" places the muzzle, grip and grab point). |
| Enemy Mod Exporter | Turn a humanoid model into an enemy: ragdoll, setup, finger tips, belt and wrist detection. |
| Map Mod Exporter | Scene setup, spawn points, missions (Combat and Reach-Point events), Preflight & Optimize (texture and collider audit, Quest downsizing), Bake All (lighting, occlusion, NavMesh). |
| Audio Mod Exporter | Music packs or sound-effect packs. Clips are optimized for PC and Quest automatically. |
| Mod.io Login / Mod.io Upload | Sign in, create or update a mod, build both platforms and upload in one go. |
| Bulk Add Quest Builds | Add a Quest version to mods you already published for PC VR. |
| Mod Sync (Scan + Bulk Convert) | Match your published mods to the sources in this project and rebuild them in bulk. |
| Weapon Grip Preview / Hand Pose Authoring | Preview how any avatar holds any weapon; fine-tune the hand pose library. |

Starter scenes are in `Assets/Scenes/` (Avatar, Enemy, Map and Weapon Modding). There are some example mods in
`Assets/DemiMod Examples/`. Your exported mods go in `Assets/MODS/`.

## Before every export

Each exporter runs an **export check** before it builds. Problems that would make the mod misbehave in game (no
collider on a weapon, avatar eyes in the wrong place, a mission the player cannot reach, no NavMesh on a map) are
listed with what goes wrong in game, most with a one-click fix. You can still continue past any of them.

Building needs the open scene saved (Unity cannot build with unsaved scenes); you are asked once, before the build starts.

## Guides

- Getting Started (install, how modding works, uploading, FAQ): https://docs.google.com/document/d/14tsXCUvfJJbcCQ89-0L8KlWmvEozRGAooC3pi35_tJE/edit?usp=sharing
- Player Avatar Modding: https://docs.google.com/document/d/1CzMQQC9tiomK14LX9my95wV1vmnryffTxROPJCeTeF0/edit?usp=sharing
- Map Modding: https://docs.google.com/document/d/1rckq9qAu583oqHZ8oovsFjaNgclTrvzXkgRat1ecjIM/edit?usp=sharing
- Enemy Avatar Modding: https://docs.google.com/document/d/1n0BN1vnPqeN24SblUFEgttC89-utjz4St61ZGVGjOSw/edit?usp=sharing
- Weapon Modding: https://docs.google.com/document/d/1z2y85YZ5YjKnnQrDxPlYrvIZ2Eg6Fsjha-_16YGaaCU/edit?usp=sharing
- Audio Modding: https://docs.google.com/document/d/1csDFvF1ewMsMJkZUkRAB3xH5sHjFhSotOzX--B-sH2k/edit?usp=sharing
