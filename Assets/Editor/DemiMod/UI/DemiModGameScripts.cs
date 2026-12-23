#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Which scripts on a mod keep working in the game. A mod carries settings, never code: the game attaches its own script of
    /// the same name, and a script it does not have is dropped without any message. So a creator's own script, or one of the
    /// SDK's stand-in HVR scripts, looks fine in the editor and does nothing in the game.
    /// </summary>
    public static class DemiModGameScripts
    {
        /// <summary>SDK scripts the game has under the same name.</summary>
        static readonly HashSet<string> InGame = new HashSet<string>
        {
            "DamageCollider", "DemigodEvent", "DemigodProp", "DestructibleMod", "EnemyAttackController", "EnemyComponentReference",
            "EnergyHealthBar", "FirearmMod", "GrabbableMod", "GrabbableModChild", "GrabbableObjectCustomFunction", "GrabberHelper",
            "HeroEventMod", "HVRGrabbableChildPlaceHolder", "HVRGrabbablePlaceHolder", "ModBeltData", "ModGrabPoints",
            "ModPosableGrabPoint", "ModWristData", "MovementLoopMod", "OutOfBoundsHandler", "PlayerAvatar", "SceneController",
            "StabberMod", "VRPuppet", "WallShieldGenerator", "WeaponMod", "WeaponModel", "DebugShape",
            "DemiMod.Audio.AudioMod", "DemiMod.Audio.AudioPackManifest",
            "Demigod.Weapons.DemigodHandGripPoser", "Demigod.Weapons.DemigodWeaponHandAligner",
        };

        /// <summary>Setup helpers the SDK's own tools leave on a mod. The game does not need them.</summary>
        static readonly HashSet<string> SetupOnly = new HashSet<string>
        {
            "HandPoseCopier", "WeblineRenderer", "BodyRingSlicer", "TwistSolver", "RootMotion.Comments",
            "RootMotion.Dynamics.PuppetMaster", "RootMotion.Dynamics.BipedRagdollCreator",
        };

        /// <summary>Stand-ins for the game's grab system, with the script to use instead.</summary>
        static readonly Dictionary<string, string> UseInstead = new Dictionary<string, string>
        {
            { "HVRGrabbable", "Grabbable Mod (or HVR Grabbable Place Holder in a map)" },
            { "HVRGrabPoints", "Mod Grab Points" },
            { "HVRPosableGrabPoint", "Mod Posable Grab Point" },
            { "HVRStabbable", "nothing; enemies and soft surfaces can already be stabbed" },
            { "HVRGrabbableBag", "nothing; the game adds its own" },
        };

        /// <summary>One warning per script that will not work in the game, with how many objects carry it.</summary>
        public static List<DemiModIssue> Check(IEnumerable<GameObject> roots)
        {
            var counts = new Dictionary<string, int>();
            var first = new Dictionary<string, string>();
            foreach (GameObject root in roots)
            {
                if (root == null) continue;
                foreach (MonoBehaviour script in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (script == null) continue;   // reported by the missing script check
                    string name = script.GetType().FullName;
                    if (InGame.Contains(name) || SetupOnly.Contains(name)) continue;
                    // Unity's own packages work in both; only scripts that live in this project's Assets are the creator's or ours.
                    string path = AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(script));
                    if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                    counts.TryGetValue(name, out int n);
                    counts[name] = n + 1;
                    if (n == 0) first[name] = script.gameObject.name;
                }
            }

            var issues = new List<DemiModIssue>();
            foreach (KeyValuePair<string, int> entry in counts.OrderBy(e => e.Key))
            {
                string where = entry.Value == 1 ? $"on '{first[entry.Key]}'" : $"on {entry.Value} objects, first '{first[entry.Key]}'";
                string message = UseInstead.TryGetValue(entry.Key, out string instead)
                    ? $"The script '{entry.Key}' ({where}) is a stand-in and does nothing in the game. Use {instead}."
                    : $"The script '{entry.Key}' ({where}) does not exist in the game, so it will be dropped and do nothing there. " +
                      "Mods cannot bring their own code; use the SDK's scripts and their events instead.";
                issues.Add(new DemiModIssue { Severity = DemiModSeverity.Warning, Message = message });
            }
            return issues;
        }

        /// <summary>
        /// Map objects on a layer number this project has no name for. The game uses those numbers for its menus, projectiles and
        /// cameras, so an object on one can be invisible, or be passed through, for no reason a creator can see. Weapons and
        /// characters are not checked: the game puts those on its own layers.
        /// </summary>
        public static List<DemiModIssue> CheckLayers(IEnumerable<GameObject> roots)
        {
            var issues = new List<DemiModIssue>();
            var odd = new List<GameObject>();
            foreach (GameObject root in roots)
            {
                if (root == null) continue;
                odd.AddRange(root.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject)
                    .Where(g => string.IsNullOrEmpty(LayerMask.LayerToName(g.layer)))
                    .Where(g => g.GetComponent<Renderer>() != null || g.GetComponent<Collider>() != null));
            }
            if (odd.Count > 0)
                issues.Add(new DemiModIssue
                {
                    Severity = DemiModSeverity.Warning,
                    Message = $"{odd.Count} object(s) are on a layer with no name here (layer {odd[0].layer}, first '{odd[0].name}'). The game " +
                              "uses those layer numbers for its own menus and projectiles, so these can be invisible or have no collision " +
                              "in game. Put them on Default, or on one of the named layers.",
                });
            return issues;
        }
    }
}
#endif
