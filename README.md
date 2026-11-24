# Project Demi-Mod SDK 3.0

The official modding kit for Project Demigod. Build avatars, weapons (melee and guns), enemies, maps (with
missions) and audio packs, then publish them to mod.io for PC VR and Quest from inside Unity.

## Requirements

- **Unity 6000.3.29f1** (Unity 6.3 LTS). Open this project with exactly this version. Mods built with the old
  2022 SDK still load in the game, but new mods must be built with this one.
- Unity modules: **Windows Build Support** (PC VR) and **Android Build Support** (Quest, with OpenJDK and the Android SDK/NDK).
- A mod.io account (sign in from the SDK; the sign-in code is emailed to you).

Mods built with this SDK are tagged **"3.0+ Mod"** on mod.io automatically. Quest builds use Vulkan.

## Where things are

Everything lives under the **Project Demigod** menu:

| Menu | What it does |
|---|---|
| Avatar Mod Exporter | Turn a humanoid model into a player avatar: setup, materials, hand poses (baked, no play mode), Tune Poses, Mirror Hands, belt and wrist detection, build. "Edit Existing Avatar" reopens an avatar you already set up. |
| Weapon Mod Exporter | Melee weapons (handle, stabber, arc wave, auto-placed markers, auto colliders) and guns ("Setup Firearm (Auto)" places the muzzle, grip and grab point). |
| Enemy Mod Exporter | Turn a humanoid model into an enemy: ragdoll, setup, finger tips, belt and wrist detection. |
| Map Mod Exporter | Scene setup, spawn points, missions (Combat and Reach-Point events), Preflight & Optimize (texture and collider audit, Quest downsizing), Bake All (lighting, occlusion, NavMesh). |
| Audio Mod Exporter | Music packs or sound-effect packs. Clips are optimized for PC and Quest automatically. |
| Mod.io Login / Mod.io Upload | Sign in, create or update a mod, build both platforms and upload in one go. |
| Bulk Add Quest Builds | Add a Quest version to mods you already published for PC VR. |
| Mod Sync (Scan + Bulk Convert) | Match your published mods to the sources in this project and rebuild them in bulk. |
| Weapon Grip Preview / Hand Pose Authoring | Preview how any avatar holds any weapon; fine-tune the hand pose library. |

Starter scenes are in `Assets/Scenes/` (Avatar, Enemy, Map and Weapon Modding). Example mods are in
`Assets/DemiMod Examples/`. Your exported mods go in `Assets/MODS/`.

## Before every export

Each exporter runs an **export check** before it builds. Problems that would make the mod misbehave in game (no
collider on a weapon, avatar eyes in the wrong place, a mission the player cannot reach, no NavMesh on a map) are
listed with what goes wrong in game, most with a one-click fix. You can still continue past any of them.

Building needs the open scene saved (Unity cannot build with unsaved scenes); you are asked once, before the build starts.

## Guides

- Player Avatar Modding: https://docs.google.com/document/d/1DK02poQvn8eUXAHQmBMH3apVnIQatF2PFi-61ocrK7s/edit
- Map Modding: https://docs.google.com/document/d/18GK06eFi3x7t5BdG-HPT9BuH4IQcVJIb4H5QhdoLhs4/edit#heading=h.ezwxnkqzlkm1
- Enemy Avatar Modding: https://docs.google.com/document/d/12H4rMOs_G7M5rMh-kj8g5qmKnYApyivT9plb7-XlFiU/edit#heading=h.ezwxnkqzlkm1
- Weapon Modding: https://docs.google.com/document/d/1jtZvHDfOyDuNFfxPO5Pm-ggEdxADwkNDuUcambgPpaY/edit?tab=t.0

## Updating the SDK

Keep your own mods in `Assets/MODS/` (or a folder of your own). Pulling an SDK update never moves or deletes them.
