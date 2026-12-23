#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Checks a mod before it is built and explains any problems. Only a mod that can't be built at all is
    /// refused; for everything else the creator decides whether to continue.
    /// </summary>
    public static class DemiModExportGate
    {
        /// <summary>Set for unattended builds so no dialogs open.</summary>
        public static bool SuppressPrompts;

        /// <summary>Answer to "continue anyway?" when prompts are suppressed. Off by default so broken mods aren't built.</summary>
        public static bool ContinueWhenPromptsSuppressed;

        /// <summary>Returns the problems found for a mod about to be exported.</summary>
        public static List<DemiModIssue> Check(DemiModBase.ModType modType, GameObject target, string finalPath)
        {
            var issues = new List<DemiModIssue>();

            // The asset has to exist and be exportable. These are the only fatal problems.
            if (modType == DemiModBase.ModType.Map)
            {
                if (string.IsNullOrEmpty(finalPath))
                    issues.Add(Fat("The active scene has never been saved, so there is nothing to build. " +
                                   "Save the scene first."));
            }
            else
            {
                if (target == null)
                {
                    issues.Add(Fat("No mod object was supplied to export."));
                    return issues;
                }

                if (string.IsNullOrEmpty(finalPath))
                    issues.Add(Fat($"'{target.name}' is not a prefab asset. The exporter builds from a prefab, " +
                                   "so use the exporter's setup step to make one."));
            }

            // Missing scripts
            if (target != null)
            {
                int missing = target.GetComponentsInChildren<Transform>(true)
                    .Sum(t => t.GetComponents<Component>().Count(c => c == null));
                if (missing > 0)
                    issues.Add(Err($"{missing} missing script reference(s) on this object. " +
                                   "Those components won't work in the game. " +
                                   "This usually means a script was deleted or renamed."));
            }

            // The components the game expects
            CheckContract(modType, target, finalPath, issues);

            // Scripts the game does not have are dropped without a message
            if (modType != DemiModBase.ModType.Map)
                issues.AddRange(DemiModGameScripts.Check(new[] { target }));

            // Shared checks for materials, renderers, colliders and scale
            if (target != null)
                issues.AddRange(DemiModValidator.Validate(target, DemiModBase.GetModLabel(modType))
                    // Skip the "no problems" line.
                    .Where(i => i.Severity != DemiModSeverity.Info || !i.Message.StartsWith("No problems found"))
                    // Skip its missing-component warning, since CheckContract reports that as an error.
                    .Where(i => i.Message.IndexOf("component found.", StringComparison.Ordinal) < 0));

            // Bundle naming
            string name = modType == DemiModBase.ModType.Map
                ? System.IO.Path.GetFileNameWithoutExtension(finalPath ?? "")
                : target != null ? target.name : "";
            if (!string.IsNullOrEmpty(name) && name.Trim().Length < 3)
                issues.Add(Warn($"'{name}' is a very short name. Bundle names are derived from it and may " +
                                "collide with another mod's bundle at load time."));

            return issues;
        }

        static void CheckContract(DemiModBase.ModType modType, GameObject target, string finalPath,
            List<DemiModIssue> issues)
        {
            // Maps have no target object, so check the scene before the null check below.
            if (modType == DemiModBase.ModType.Map)
            {
                CheckMapScene(finalPath, issues);
                return;
            }

            if (target == null) return;

            switch (modType)
            {
                case DemiModBase.ModType.Avatar:
                {
                    var avatar = target.GetComponentInChildren<PlayerAvatar>(true);
                    if (avatar == null)
                    {
                        issues.Add(Err("No PlayerAvatar component. The game needs it to recognize an avatar mod, " +
                                       "so without it the mod does nothing."));
                        break;
                    }

                    CheckOnRoot(avatar, target, issues);

                    // The game needs these to set up the avatar.
                    var missing = new List<string>();
                    if (avatar.animator == null) missing.Add("animator");
                    if (avatar.avatarHead == null) missing.Add("avatarHead");
                    if (avatar.leftHand == null) missing.Add("leftHand");
                    if (avatar.rightHand == null) missing.Add("rightHand");
                    if (missing.Count > 0)
                        issues.Add(Err($"PlayerAvatar is missing required reference(s): {string.Join(", ", missing)}. " +
                                       "Re-run the Avatar exporter's Setup step."));

                    // The game lines avatarEyes up with the headset, so a wrong eye point moves the whole body.
                    if (avatar.avatarEyes == null)
                    {
                        issues.Add(Fixable(DemiModSeverity.Error,
                            "PlayerAvatar.avatarEyes is not set. This is the point the game lines up with the " +
                            "player's headset, so without it the avatar cannot be placed on the player at all.",
                            "Place Eyes", () => TryPlaceAvatarEyes(avatar)));
                    }
                    else
                    {
                        Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
                        if (rends.Length > 0)
                        {
                            Bounds b = rends[0].bounds;
                            foreach (Renderer r in rends) b.Encapsulate(r.bounds);

                            float height = b.size.y;
                            float eyeUp = avatar.avatarEyes.position.y - b.min.y;

                            // Eyes below two-thirds of the body height are almost certainly wrong.
                            if (height > 0.1f && eyeUp < height * 0.66f)
                                issues.Add(Fixable(DemiModSeverity.Error,
                                    $"PlayerAvatar.avatarEyes ('{avatar.avatarEyes.name}') sits {eyeUp:F2} m up a " +
                                    $"{height:F2} m avatar. Eyes belong near the top of the head, about " +
                                    $"{height * 0.9f:F2} m. The game raises the whole body until this point meets " +
                                    $"the player's headset, so in VR this avatar will float roughly " +
                                    $"{Mathf.Max(0f, height * 0.9f - eyeUp):F1} m above the player and their real " +
                                    "body will be somewhere down by its knees.",
                                    "Place Eyes", () => TryPlaceAvatarEyes(avatar)));
                        }
                    }

                    var animator = avatar.animator;
                    if (animator != null && animator.avatar != null && !animator.avatar.isHuman)
                        issues.Add(Err("The avatar's rig is not set to Humanoid. Demigod avatars must be " +
                                       "Humanoid. Set it on the model's Rig tab and run Setup again."));

                    CheckAvatarCompleteness(avatar, issues);
                    break;
                }

                case DemiModBase.ModType.Weapon:
                {
                    var weapon = target.GetComponentInChildren<WeaponMod>(true);
                    if (weapon == null)
                    {
                        issues.Add(Err("No WeaponMod component. The game builds the weapon from it, " +
                                       "so without it nothing is created."));
                        break;
                    }

                    CheckOnRoot(weapon, target, issues);
                    CheckWeaponBody(target, issues);

                    if (weapon.weaponType == WeaponType.None)
                        issues.Add(Warn("WeaponMod.weaponType is None, so the game has no weapon class to build " +
                                        "this as. Pick the type that matches your model."));

                    if (target.GetComponentInChildren<Collider>(true) == null)
                        issues.Add(Fixable(DemiModSeverity.Error, "A weapon with no collider cannot be grabbed or hit anything.",
                            "Add colliders", () => AddWeaponColliders(target)));

                    if (weapon.isStabbingWeapon && (weapon.stabTip == null || weapon.stabBase == null))
                        issues.Add(Err("Marked as a stabbing weapon but stabTip and stabBase are not both set. " +
                                       "Stabbing needs both to know the blade direction."));

                    if (weapon.isArcWaveWeapon && weapon.arcWaveTracker == null)
                        issues.Add(Warn("Marked as an arc-wave weapon but arcWaveTracker is not set; the arc will " +
                                        "spawn from the object's origin."));

                    CheckWeaponGrip(weapon, issues);
                    CheckFirearm(weapon, target, issues);
                    break;
                }

                case DemiModBase.ModType.Enemy:
                {
                    var reference = target.GetComponentInChildren<EnemyComponentReference>(true);
                    if (reference == null)
                        issues.Add(Err("No EnemyComponentReference component. The game needs it to spawn " +
                                       "an enemy mod."));

                    var anim = target.GetComponentInChildren<Animator>(true);
                    if (anim == null)
                        issues.Add(Err("No Animator. Enemies are animated humanoids; without one the ragdoll and " +
                                       "attack system have nothing to drive."));
                    else if (anim.avatar != null && !anim.avatar.isHuman)
                        issues.Add(Err("The enemy's rig is not set to Humanoid."));

                    if (reference != null) CheckOnRoot(reference, target, issues);
                    if (anim != null && anim.transform.parent != target.transform)
                        issues.Add(Err($"The Animator is on '{anim.name}', but the game looks for it on the objects directly under " +
                                       $"'{target.name}'. The enemy would spawn with no body to animate. Put the character model right " +
                                       "under the top object, the way the Enemy exporter sets it up."));

                    if (reference != null) CheckEnemyEyes(reference, target, issues);
                    break;
                }

                case DemiModBase.ModType.Map:
                    // Handled above.
                    break;

                case DemiModBase.ModType.Audio:
                {
                    var pack = target.GetComponent<DemiMod.Audio.AudioPackManifest>();
                    if (pack == null)
                    {
                        issues.Add(Err("This is not an audio pack. Create packs with Project Demigod > Audio Mod " +
                                       "Exporter, which builds the list of clips the game reads."));
                        break;
                    }

                    // Same check the build runs.
                    List<string> problems = DemiModAudioOptimizer.FindProblems(pack, out List<string> warnings);
                    foreach (string problem in problems)
                        issues.Add(Err(problem));
                    foreach (string warning in warnings.Distinct())
                        issues.Add(Warn(warning));
                    break;
                }
            }
        }

        /// <summary>The game reads the mod's main component from the top object only.</summary>
        static void CheckOnRoot(Component main, GameObject target, List<DemiModIssue> issues)
        {
            if (main.gameObject == target) return;
            issues.Add(Err($"{main.GetType().Name} is on '{main.name}', but the game only looks at the top object ('{target.name}'), so " +
                           "the mod would load and do nothing. Save the prefab from the object that carries it."));
        }

        /// <summary>
        /// Whether the weapon can be held and thrown: a Rigidbody on the top object that is free to move, and no mesh
        /// colliders that a moving object cannot use.
        /// </summary>
        static void CheckWeaponBody(GameObject target, List<DemiModIssue> issues)
        {
            var body = target.GetComponent<Rigidbody>();
            if (body == null)
                issues.Add(Err("No Rigidbody on the top object, so in game the weapon would hang in the air like part of the level. " +
                               "Run Make Weapon again."));
            else if (body.isKinematic)
                issues.Add(Fixable(DemiModSeverity.Error,
                    "The Rigidbody is set to Is Kinematic, so in game the weapon would hang in the air like part of the level.",
                    "Turn it off", () => EditTarget(target, root =>
                    {
                        root.GetComponent<Rigidbody>().isKinematic = false;
                        return true;
                    })));

            int concave = target.GetComponentsInChildren<MeshCollider>(true).Count(c => !c.convex && !c.isTrigger);
            if (concave > 0)
                issues.Add(Fixable(DemiModSeverity.Error,
                    $"{concave} Mesh Collider(s) are not Convex. A moving object cannot use those, so the weapon would fall through the " +
                    "world and could not be grabbed there.",
                    "Make convex", () => EditTarget(target, root =>
                    {
                        foreach (MeshCollider c in root.GetComponentsInChildren<MeshCollider>(true))
                            if (!c.convex) c.convex = true;
                        return true;
                    })));
        }

        /// <summary>Runs a fix on a scene object, or on the prefab file for a prefab asset.</summary>
        static bool EditTarget(GameObject target, Func<GameObject, bool> edit)
        {
            string path = AssetDatabase.GetAssetPath(target);
            if (string.IsNullOrEmpty(path))
            {
                bool done = edit(target);
                EditorUtility.SetDirty(target);
                return done;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!edit(root)) return false;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Runs the same map checks as the Map exporter's Preflight step, in case it was skipped.</summary>
        static void CheckMapScene(string scenePath, List<DemiModIssue> issues)
        {
            // These checks only work on the open scene, so say so when a different scene is being exported.
            string activePath = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
            if (string.IsNullOrEmpty(scenePath) || activePath != scenePath)
            {
                issues.Add(Warn($"The map checks (NavMesh, SceneController, spawn points) only run on the " +
                                $"open scene, and the scene being exported ('{scenePath}') is not the open one " +
                                $"('{activePath}'). Open it and export again to check it."));
                return;
            }

            foreach (DemiModMapOptimizer.SceneCheck check in DemiModMapOptimizer.CheckScene())
            {
                if (check.ok) continue;

                if (check.label == "Baked NavMesh")
                {
                    issues.Add(Fixable(DemiModSeverity.Error,
                        "No NavMesh is baked for this map, " +
                        "so enemies will spawn and then stand still. " +
                        "Bake it with the button here or on the Map exporter's Preflight step.\n\n" +
                        "If this map isn't meant for combat, " +
                        "you can continue without one.",
                        "Bake NavMesh", () => { DemiModMapOptimizer.BakeNavMesh(); return true; }));

                    continue;
                }

                if (check.label == "Post-processing")
                {
                    // Info only. The map still works, these effects just don't show in the game.
                    issues.Add(new DemiModIssue { Severity = DemiModSeverity.Info, Message = check.detail });
                    continue;
                }

                if (check.label == "Occlusion culling")
                {
                    issues.Add(Fixable(DemiModSeverity.Warning,
                        "This map has static geometry but no occlusion culling baked, so the game draws everything " +
                        "behind walls too. That costs frame rate, most of all on Quest. The button scans the map, " +
                        "picks the walls and buildings that block the view, and bakes it.",
                        "Bake Occlusion", () => { ProjectDemiModMapExporter.BakeOcclusion("Preflight"); return DemiModOcclusionTagger.HasOcclusionData(); }));
                    continue;
                }

                if (check.label == "SceneController present")
                {
                    issues.Add(Err("This scene has no SceneController, " +
                                   "which the game needs to load the map. Run 'Setup Current Scene' " +
                                   "on the Map exporter's Scene Setup step."));
                    continue;
                }

                // Missing spawn points don't stop the map from loading.
                issues.Add(Warn($"{check.label}: {check.detail}. The map will still load, but the game falls back " +
                                "to a default, so the player or the enemies may appear somewhere you did not choose."));
            }

            CheckHeroEventPlacement(issues);
            GameObject[] roots = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().GetRootGameObjects();
            issues.AddRange(DemiModGameScripts.Check(roots));
            issues.AddRange(DemiModGameScripts.CheckLayers(roots));
        }

        /// <summary>Warns when a mission's start zone or waypoints are out of the player's reach.</summary>
        static void CheckHeroEventPlacement(List<DemiModIssue> issues)
        {
            foreach (HeroEventMod he in UnityEngine.Object.FindObjectsByType<HeroEventMod>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (he.eventKind == HeroEventMod.EventKind.Combat && he.activation == HeroEventMod.Activation.OnPlayerEnter)
                    CheckReachable(issues, he, he.transform, he.triggerRadius, "start zone");
                if (he.eventKind == HeroEventMod.EventKind.ReachPoint)
                {
                    bool any = false;
                    foreach (Transform wp in he.transform)
                    {
                        any = true;
                        CheckReachable(issues, he, wp, he.waypointRadius, "waypoint '" + wp.name + "'");
                    }
                    if (!any) CheckReachable(issues, he, he.transform, he.waypointRadius, "waypoint");
                }
            }
        }

        static void CheckReachable(List<DemiModIssue> issues, HeroEventMod he, Transform t, float radius, string what)
        {
            Vector3 p = t.position;
            const float headHeight = 1.7f;
            // Reachable when a floor is inside the sphere or within head height below it.
            if (Physics.Raycast(p + Vector3.up * radius, Vector3.down, out _, radius * 2f + headHeight, ~0, QueryTriggerInteraction.Ignore))
                return;
            // Otherwise decide whether it is buried under a floor or floating above one.
            bool hasBelow = Physics.Raycast(p, Vector3.down, out RaycastHit under, 1000f, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit[] tops = Physics.RaycastAll(p + Vector3.up * 1000f, Vector3.down, 1000f, ~0, QueryTriggerInteraction.Ignore);
            bool hasAbove = tops.Length > 0;
            RaycastHit over = hasAbove ? tops.OrderBy(h => h.point.y).First() : default;
            float gapBelow = hasBelow ? p.y - radius - under.point.y : float.MaxValue;
            float gapAbove = hasAbove ? over.point.y - p.y : float.MaxValue;
            if (!hasBelow && !hasAbove)
            {
                issues.Add(Warn($"Mission '{he.name}': its {what} has no floor above or below it, so the player cannot get " +
                                "there. Move it over the playable area."));
                return;
            }
            if (gapAbove < gapBelow + radius)
                issues.Add(Fixable(DemiModSeverity.Warning,
                    $"Mission '{he.name}': its {what} sits {gapAbove:F1} m under the floor ('{over.collider.name}'), deeper than its " +
                    $"{radius:F1} m radius, so the player can never enter it and the mission never starts.",
                    "Move onto the floor", () => { Undo.RecordObject(t, "Move to floor"); t.position = over.point + Vector3.up * 0.1f; return true; }));
            else if (gapBelow > headHeight)
                issues.Add(Fixable(DemiModSeverity.Warning,
                    $"Mission '{he.name}': its {what} floats {gapBelow:F1} m above the floor ('{under.collider.name}'), out of reach " +
                    "unless the player flies there. If that isn't intended, move it down.",
                    "Move onto the floor", () => { Undo.RecordObject(t, "Move to floor"); t.position = under.point + Vector3.up * 0.1f; return true; }));
        }

        /// <summary>
        /// Checks the grip markers the player and enemies use to hold the weapon. These are warnings, since some
        /// weapons are never held.
        /// </summary>
        static void CheckWeaponGrip(WeaponMod weapon, List<DemiModIssue> issues)
        {
            if (weapon.gripPoint == null)
            {
                issues.Add(Warn("No Grip Point. The game will put the weapon's root in the palm, " +
                                "which is rarely where the handle is. " +
                                "Add an empty child inside the handle, where the palm " +
                                "closes, and assign it."));
            }
            else if (!weapon.gripPoint.IsChildOf(weapon.transform))
            {
                issues.Add(Err("Grip Point is not a child of this weapon, so it will not travel with the weapon " +
                               "when it is picked up or equipped."));
            }

            if (weapon.twoHanded && weapon.leftHandGrip == null)
            {
                issues.Add(Warn("Marked Two Handed but no Left Hand Grip is set, so the other hand has nowhere to " +
                                "go and the weapon is carried one-handed. Add an empty child at the foregrip " +
                                "and assign it."));
            }

            if (!weapon.twoHanded && weapon.leftHandGrip != null)
            {
                issues.Add(Warn("A Left Hand Grip is assigned but the weapon is not marked Two Handed, so the " +
                                "other hand never uses it. Tick Two Handed if that's what you want."));
            }

            // Fingers close onto colliders, so without them the weapon can't be gripped or hit anything.
            if (weapon.GetComponentInChildren<Collider>(true) == null)
            {
                issues.Add(Warn("No colliders anywhere on this weapon. Enemies curl their fingers onto the " +
                                "weapon's colliders, so without them the hand will hold the weapon in roughly " +
                                "the right place with the fingers left open around it."));
            }
        }

        /// <summary>Checks that a gun has what it needs to fire and be held in the game.</summary>
        static void CheckFirearm(WeaponMod weapon, GameObject target, List<DemiModIssue> issues)
        {
            var firearm = target.GetComponentInChildren<FirearmMod>(true);
            bool gunType = weapon.weaponType == WeaponType.Pistol ||
                           weapon.weaponType == WeaponType.DemigodPistol ||
                           weapon.weaponType == WeaponType.AssaultRifle;

            if (firearm == null)
            {
                if (gunType)
                    issues.Add(Warn($"This weapon's type is {weapon.weaponType} but it has no FirearmMod, so in " +
                                    "game it will be held like a gun and never fire. Run 'Setup Firearm' on the " +
                                    "Weapon exporter."));
                return;
            }

            if (firearm.muzzle == null)
                issues.Add(Err("FirearmMod has no muzzle, so the gun has nowhere to fire from and will never " +
                               "shoot. Run 'Setup Firearm', or assign an empty child at the barrel's end whose " +
                               "blue (Z) arrow points down the barrel."));
            else if (!firearm.muzzle.IsChildOf(target.transform))
                issues.Add(Err("FirearmMod's muzzle is not a child of this weapon, so it won't move with " +
                               "the gun."));

            if (firearm.gripPoint == null)
                issues.Add(Warn("FirearmMod has no grip point, so the game cannot place the hand on the handle. " +
                                "Run 'Setup Firearm'."));

            if (target.GetComponentInChildren<ModPosableGrabPoint>(true) == null)
                issues.Add(Warn("This gun has no grab point. The game adds one at the FirearmMod grip point, but " +
                                "adding a Weapon Handle on the grip yourself lets you check the hold in the editor."));

            if (weapon.weaponType == WeaponType.AssaultRifle && firearm.stabilizerGrip == null)
                issues.Add(Warn("This rifle has no Second Hand Grip, so players can only hold it with one hand. Add an empty " +
                                "child where the second hand goes and assign it on the FirearmMod."));
            if (firearm.stabilizerGrip != null && !firearm.stabilizerGrip.IsChildOf(target.transform))
                issues.Add(Err("The Second Hand Grip is not a child of this gun, so it will not move with it."));

            if (firearm.roundsPerMinute > 900f)
                issues.Add(Warn($"{firearm.roundsPerMinute:F0} rounds per minute is more than the game can keep in the air at " +
                                "long range, so some far bullets will vanish early. 900 is the most that works everywhere."));

            CheckMagazine(firearm, target, issues);
            CheckSlide(firearm, target, issues);

            if (!firearm.noCasings && firearm.casingPrefab != null &&
                firearm.casingPrefab.GetComponentInChildren<MeshFilter>(true) == null)
                issues.Add(Warn("The Casing has no mesh, so nothing will be seen flying out. Pick a casing model, or clear the " +
                                "field to use the game's casing."));
        }

        /// <summary>
        /// Whether a gun that uses a magazine can be reloaded in game: there is a magazine part with a mesh, it is part of the
        /// gun, and its seat points out of the gun.
        /// </summary>
        static void CheckMagazine(FirearmMod firearm, GameObject target, List<DemiModIssue> issues)
        {
            if (!firearm.usesMagazine) return;

            if (firearm.magazineObject == null)
            {
                issues.Add(Fixable(DemiModSeverity.Error,
                    "Uses Magazine is on but no Magazine Part is picked, so in game this gun will fire without ever running " +
                    "out. Pick the magazine part of your model, or let the button add one (a plain box if the model has none).",
                    "Add a magazine", () => DemiMod.EditorTools.DemiModFirearmSetup.Fix(target, DemiMod.EditorTools.DemiModFirearmSetup.AddMagazine)));
                return;
            }

            Transform part = firearm.magazineObject.transform;
            if (DemiMod.EditorTools.DemiModFirearmSetup.IsMostOfGun(firearm, part))
            {
                issues.Add(Err($"The Magazine Part ('{part.name}') holds most of the gun, so the whole gun would come out as the " +
                               "magazine. Pick only the magazine."));
                return;
            }

            if (!part.IsChildOf(firearm.transform))
            {
                issues.Add(Fixable(DemiModSeverity.Error,
                    $"The Magazine Part ('{part.name}') is not part of this gun, so the game cannot tell where it sits when loaded. " +
                    "Add it to the gun, placed as it looks when loaded, and pick that copy.",
                    "Add it to the gun", () => DemiMod.EditorTools.DemiModFirearmSetup.Fix(target, DemiMod.EditorTools.DemiModFirearmSetup.AddMagazine)));
                return;
            }

            if (firearm.magazineSeat == null)
            {
                issues.Add(Fixable(DemiModSeverity.Warning,
                    "The gun has no Magazine Seat, so the magazine will slide straight down out of the gun. That is wrong for a " +
                    "tilted handle or a magazine on the side or top.",
                    "Place the seat", () => DemiMod.EditorTools.DemiModFirearmSetup.Fix(target, DemiMod.EditorTools.DemiModFirearmSetup.PlaceSeat)));
            }
            else if (!firearm.magazineSeat.IsChildOf(firearm.transform))
            {
                issues.Add(Err("The Magazine Seat is not a child of this gun, so it will not move with it."));
            }
            else if (!FirearmMod.MeasureMagazine(firearm.magazineObject, firearm.magazineSeat, out Bounds box))
            {
                issues.Add(Err($"The Magazine Part ('{part.name}') has no mesh, so the player would hold an invisible magazine."));
            }
            else
            {
                float longest = Mathf.Max(box.size.x, box.size.y, box.size.z);
                if (longest > 0.6f || longest < 0.02f)
                    issues.Add(Warn($"The magazine is {longest * 100f:F0} cm long. Check the scale of the Magazine Part."));

                if (firearm.muzzle != null)
                {
                    Vector3 center = firearm.magazineSeat.position + firearm.magazineSeat.rotation * box.center;
                    Vector3 fromBarrel = Vector3.ProjectOnPlane(center - firearm.muzzle.position, firearm.muzzle.forward);
                    if (fromBarrel.magnitude > 0.01f && Vector3.Dot(firearm.magazineSeat.forward, fromBarrel.normalized) < -0.3f)
                        issues.Add(Fixable(DemiModSeverity.Error,
                            "The Magazine Seat points into the gun: its blue arrow has to point the way the magazine comes out.",
                            "Place the seat", () => DemiMod.EditorTools.DemiModFirearmSetup.Fix(target, DemiMod.EditorTools.DemiModFirearmSetup.PlaceSeat)));
                }

                if (firearm.magazineSlideDistance > box.size.z * 1.5f)
                    issues.Add(Warn($"The magazine slides {firearm.magazineSlideDistance * 100f:F0} cm but is only {box.size.z * 100f:F0} cm " +
                                    "long, so it is picked up well away from the gun. Lower Slide Distance to about how deep it goes in."));
            }

            if (firearm.clipSize < 1)
                issues.Add(Err("Magazine Size is 0, so the gun could never fire. Set how many rounds a magazine holds."));
        }

        static void CheckSlide(FirearmMod firearm, GameObject target, List<DemiModIssue> issues)
        {
            if (firearm.usesMagazine && firearm.cockAfterEmptyReload && firearm.slide == null)
                issues.Add(Warn("Cock After Empty Reload is on but the gun has no Slide, so there is nothing to pull and the game " +
                                "skips it. Pick the slide or charging handle."));
            if (firearm.slide == null) return;

            if (firearm.slide == firearm.transform || !firearm.slide.IsChildOf(target.transform))
                issues.Add(Err("The Slide must be a part inside this gun."));
            else if ((firearm.gripPoint != null && firearm.gripPoint.IsChildOf(firearm.slide)) ||
                     (firearm.magazineObject != null && firearm.magazineObject.transform.IsChildOf(firearm.slide)))
                issues.Add(Err($"The Slide ('{firearm.slide.name}') holds the grip or the magazine, so those would move back with every " +
                               "shot. Pick only the part that slides."));
        }

        /// <summary>
        /// Checks the enemy's eye point, which the game uses for head tracking, line of sight and aiming.
        /// A bad eye point only hurts aim, so this is a warning.
        /// </summary>
        static void CheckEnemyEyes(EnemyComponentReference reference, GameObject target, List<DemiModIssue> issues)
        {
            if (reference.eyes == null)
            {
                issues.Add(Fixable(DemiModSeverity.Warning,
                    "EnemyComponentReference.eyes is not set. The game uses this point as the enemy's " +
                    "head-tracking pivot and its line-of-sight origin, so without it the enemy will not " +
                    "look at or notice the player properly.",
                    "Place Eyes", () => TryPlaceEnemyEyes(reference)));
                return;
            }

            Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return;

            Bounds b = rends[0].bounds;
            foreach (Renderer r in rends) b.Encapsulate(r.bounds);

            float height = b.size.y;
            if (height <= 0.1f) return;

            float eyeUp = reference.eyes.position.y - b.min.y;
            if (eyeUp >= height * 0.5f) return;

            issues.Add(Fixable(DemiModSeverity.Warning,
                $"EnemyComponentReference.eyes ('{reference.eyes.name}') sits {eyeUp:F2} m up a {height:F2} m " +
                $"enemy. Eyes belong near the top of the head, about {height * 0.9f:F2} m. The game aims " +
                "head-tracking and line-of-sight from this point, so this enemy will look and aim from around " +
                "its chest or feet instead of its face.",
                "Place Eyes", () => TryPlaceEnemyEyes(reference)));
        }

        /// <summary>
        /// Checks everything the Avatar exporter's Setup step should have created, and says what a player
        /// would notice if it is missing. Running Setup again fixes all of it.
        /// </summary>
        static void CheckAvatarCompleteness(PlayerAvatar avatar, List<DemiModIssue> issues)
        {
            // Palms. The hand grabber uses these every frame, so a missing palm causes errors.
            var palms = Absent((avatar.leftPalm, "leftPalm"), (avatar.rightPalm, "rightPalm"));
            if (palms.Count > 0)
                issues.Add(Err($"Missing {Join(palms)}. This comes from the 'Avatar Left/Right Palm Spawnpoints' " +
                               "prefab that Setup adds to each hand. " +
                               "Without it the game logs errors as soon as the " +
                               "player reaches for anything, and the hand " +
                               "rotation is wrong. Run Setup Avatar again."));

            // Hand spawn points, where powers and weapons come out
            var spawns = Absent(
                (avatar.leftHandSpawnPointParent, "leftHandSpawnPointParent"),
                (avatar.rightHandSpawnPointParent, "rightHandSpawnPointParent"));
            if (spawns.Count > 0)
                issues.Add(Warn($"Missing {Join(spawns)}. Powers spawn their projectiles and effects from these; " +
                                "the game falls back to a default point, so powers will fire from slightly the " +
                                "wrong place. Run Setup Avatar again to fix it."));

            // The game reads the spawn points by index, so too few children breaks powers.
            CheckSpawnPointChildren(avatar.leftHandSpawnPointParent, "left", issues);
            CheckSpawnPointChildren(avatar.rightHandSpawnPointParent, "right", issues);

            // Fingertips. Check the named fields, since the game doesn't read the fingerTips list.
            var tips = Absent(
                (avatar.leftThumbTip, "leftThumbTip"), (avatar.leftIndexTip, "leftIndexTip"),
                (avatar.leftMiddleTip, "leftMiddleTip"), (avatar.leftRingTip, "leftRingTip"),
                (avatar.leftPinkyTip, "leftPinkyTip"),
                (avatar.rightThumbTip, "rightThumbTip"), (avatar.rightIndexTip, "rightIndexTip"),
                (avatar.rightMiddleTip, "rightMiddleTip"), (avatar.rightRingTip, "rightRingTip"),
                (avatar.rightPinkyTip, "rightPinkyTip"));
            if (tips.Count > 0)
                issues.Add(Warn($"{tips.Count} of 10 fingertip markers are unset ({Join(tips)}). Setup puts a " +
                                "small 'FingerTip' sphere on the end of each finger for touch and finger contact. " +
                                "A rig with no thumb or pinky bones will be missing some. " +
                                "Otherwise run Setup Avatar again."));

            // Hand poses. New mods use baked poses; older mods may still use a JSON file the game loads itself.
            if (avatar.bakedHandPoses == null || avatar.bakedHandPoses.Count == 0)
                issues.Add(Warn("No hand poses baked onto the avatar. The hands fall back to default poses, so " +
                                "fingers won't shape themselves around weapons and grabbed objects. Use the " +
                                "Hand Poses step to bake them."));
            else
            {
                // An all-zero root rotation isn't a valid rotation. It comes from old bakes and breaks the hand in game.
                int badRoots = 0;
                foreach (var entry in avatar.bakedHandPoses)
                {
                    if (entry == null) continue;

                    for (int h = 0; h < 2; h++)
                    {
                        var d = h == 0 ? entry.leftHand : entry.rightHand;
                        if (d == null) continue;

                        var q = d.Rotation;
                        float sqr = (q.x * q.x) + (q.y * q.y) + (q.z * q.z) + (q.w * q.w);
                        if (sqr < 0.000001f || float.IsNaN(sqr)) badRoots++;
                    }
                }

                if (badRoots > 0)
                    issues.Add(Warn($"{badRoots} baked hand-pose root rotation(s) are an all-zero quaternion, " +
                                    "which is not a valid rotation. This comes from an old bake. " +
                                    "In game the hand logs errors and points the wrong way. " +
                                    "Run the Hand Poses step again to fix it."));
            }

            // Web power markers
            var web = Absent(
                (avatar.leftWeblineOriginPoint, "leftWeblineOriginPoint"),
                (avatar.rightWeblineOriginPoint, "rightWeblineOriginPoint"),
                (avatar.leftWebGrabHandPositionUpper, "leftWebGrabHandPositionUpper"),
                (avatar.leftWebGrabHandPositionLower, "leftWebGrabHandPositionLower"),
                (avatar.rightWebGrabHandPositionUpper, "rightWebGrabHandPositionUpper"),
                (avatar.rightWebGrabHandPositionLower, "rightWebGrabHandPositionLower"));
            if (web.Count > 0)
                issues.Add(Warn($"Missing web marker(s): {Join(web)}. Weblines leave the hand from these points; " +
                                "the game falls back to a default muzzle point, so the web still fires but from " +
                                "the wrong spot on the hand. Only matters if players will use the Web power on " +
                                "this avatar. Run Setup Avatar again, then \"Recalculate Web Origins\"."));

            // In-game customization
            if (avatar.customMaterialSettings == null || avatar.customMaterialSettings.Count == 0)
                issues.Add(Warn("No custom material settings. Players won't be able to recolor or restyle any " +
                                "part of this avatar in the Player menu. Add them in the Materials step if you " +
                                "want that; skip this if the avatar is meant to be fixed."));

            // Not checked: forearms and twist fields (the game finds them itself), fingerBoneTransforms,
            // healthAndEnergyBar, hand IK rotations, and the animator controller (the game sets its own).
        }

        /// <summary>Errors when a hand's spawn-point parent has fewer than the eight children the game reads.</summary>
        static void CheckSpawnPointChildren(Transform parent, string side, List<DemiModIssue> issues)
        {
            const int Required = 8;
            if (parent == null || parent.childCount >= Required) return;

            issues.Add(Err($"The {side} hand's spawn-point parent ('{parent.name}') has only {parent.childCount} " +
                           $"child point(s); the game expects at least {Required} (one per power type) and reads " +
                           "them by index, so powers won't work on this avatar. " +
                           "Run Setup Avatar again to create the full set, " +
                           "and don't delete children of the palm spawn-point object."));
        }

        /// <summary>Returns the names of the references that are null.</summary>
        static List<string> Absent(params (UnityEngine.Object obj, string name)[] refs) =>
            refs.Where(r => r.obj == null).Select(r => r.name).ToList();

        static string Join(List<string> names) =>
            names.Count <= 2 ? string.Join(" and ", names)
                             : string.Join(", ", names.Take(names.Count - 1)) + " and " + names.Last();

        public static bool HasBlocker(IEnumerable<DemiModIssue> issues) =>
            issues != null && issues.Any(i => i.Severity == DemiModSeverity.Error);

        /// <summary>True when nothing can be built at all, no matter what the creator chooses.</summary>
        public static bool HasFatal(IEnumerable<DemiModIssue> issues) =>
            issues != null && issues.Any(i => i.Fatal);

        /// <summary>Runs the checks, shows what was found, and returns true when the build should continue.</summary>
        public static bool Approve(DemiModBase.ModType modType, GameObject target, string finalPath) =>
            Approve(modType, target, finalPath, Check(modType, target, finalPath));

        /// <summary>Same as <see cref="Approve(DemiModBase.ModType,GameObject,string)"/> but reuses existing findings.</summary>
        public static bool Approve(DemiModBase.ModType modType, GameObject target, string finalPath,
            List<DemiModIssue> issues)
        {
            issues = issues ?? Check(modType, target, finalPath);

            var fatal    = issues.Where(i => i.Fatal).ToList();
            var problems = issues.Where(i => !i.Fatal && i.Severity == DemiModSeverity.Error).ToList();
            var warnings = issues.Where(i => !i.Fatal && i.Severity == DemiModSeverity.Warning).ToList();

            string subject = target != null ? target.name : finalPath;
            string what = DescribeModType(modType);

            // Nothing to build
            if (fatal.Count > 0)
            {
                Debug.LogError($"[DemiMod] Cannot build '{subject}':\n{Numbered(fatal)}");
                if (!SuppressPrompts)
                    EditorUtility.DisplayDialog($"Cannot build this {what}",
                        $"There is nothing to build yet:\n\n{Numbered(fatal)}\n\n" +
                        "Fix this and try again. The details are also in the Console.", "OK");
                return false;
            }

            if (problems.Count == 0 && warnings.Count == 0) return true;

            // The mod can build, but there are problems to report
            string body;
            string continueLabel;

            if (problems.Count > 0)
            {
                body = $"The scan found {Count(problems.Count, "problem")} with this {what}:\n\n" +
                       Numbered(problems);

                if (warnings.Count > 0)
                    body += $"\n\nAlso worth a look:\n\n{Bulleted(warnings)}";

                body += $"\n\nIt may not work as intended if you continue without fixing " +
                        (problems.Count == 1 ? "this issue." : "these issues.") +
                        $"\n\nAre you sure you would like to continue with this {what} incomplete?";

                continueLabel = "Continue anyway";

                Debug.LogWarning($"[DemiMod] Scan of '{subject}' found {problems.Count} problem(s) " +
                                 $"and {warnings.Count} warning(s):\n{Numbered(problems)}" +
                                 (warnings.Count > 0 ? "\n" + Bulleted(warnings) : ""));
            }
            else
            {
                body = $"The scan found {Count(warnings.Count, "thing")} worth checking on this {what}, " +
                       $"but none of them are serious:\n\n{Bulleted(warnings)}\n\nExport anyway?";

                continueLabel = "Export anyway";

                Debug.LogWarning($"[DemiMod] Scan of '{subject}' found {warnings.Count} warning(s):\n" +
                                 Bulleted(warnings));
            }

            // No dialogs when prompts are suppressed. Warnings pass; errors need ContinueWhenPromptsSuppressed.
            if (SuppressPrompts) return problems.Count == 0 || ContinueWhenPromptsSuppressed;

            bool go = EditorUtility.DisplayDialog(
                problems.Count > 0 ? $"This {what} isn't finished" : "Export anyway?",
                body, continueLabel, "Go back and fix");

            if (!go) Debug.Log($"[DemiMod] Export of '{subject}' cancelled. Nothing was built.");
            return go;
        }

        /// <summary>Places <c>PlayerAvatar.avatarEyes</c> between the eyes, using eye bones if the rig has them.</summary>
        public static bool TryPlaceAvatarEyes(PlayerAvatar avatar)
        {
            if (avatar == null) return false;

            Animator anim = avatar.animator != null ? avatar.animator : avatar.GetComponentInParent<Animator>();
            Transform head = avatar.avatarHead != null
                ? avatar.avatarHead
                : (anim != null && anim.avatar != null && anim.avatar.isHuman
                    ? anim.GetBoneTransform(HumanBodyBones.Head)
                    : null);

            if (head == null)
            {
                Debug.LogWarning("[DemiMod] Can't place the avatar's eyes because there is no head bone. Run the Avatar " +
                                 "exporter's Setup step (it needs a Humanoid rig) and try again.");
                return false;
            }

            Vector3 eyePos = EstimateEyePosition(anim, head, avatar.gameObject);

            Transform eyes = avatar.avatarEyes;
            if (eyes == null)
            {
                var go = new GameObject("Avatar Eyes");
                Undo.RegisterCreatedObjectUndo(go, "Place Avatar Eyes");
                eyes = go.transform;
                eyes.SetParent(head, false);
                Undo.RecordObject(avatar, "Place Avatar Eyes");
                avatar.avatarEyes = eyes;
            }
            else
            {
                Undo.RecordObject(eyes, "Place Avatar Eyes");
                if (eyes.parent != head) eyes.SetParent(head, true);
            }

            // Face the avatar's forward, not the head bone's axes, which vary by rig.
            Transform facing = anim != null ? anim.transform : avatar.transform;
            eyes.position = eyePos;
            eyes.rotation = Quaternion.LookRotation(facing.forward, facing.up);

            EditorUtility.SetDirty(avatar);
            EditorUtility.SetDirty(eyes.gameObject);

            Debug.Log($"[DemiMod] Placed '{eyes.name}' at the avatar's eye height under '{head.name}'. " +
                      "Adjust it in the Scene view if it isn't between the eyes. The game lines " +
                      "this point up with the player's headset.");
            return true;
        }

        /// <summary>
        /// Places <c>EnemyComponentReference.eyes</c> between the eyes, facing the enemy's forward,
        /// since the game uses <c>eyes.forward</c> as the facing direction.
        /// </summary>
        public static bool TryPlaceEnemyEyes(EnemyComponentReference reference)
        {
            if (reference == null) return false;

            Animator anim = reference.anim != null ? reference.anim : reference.GetComponentInParent<Animator>();
            Transform head = reference.headBone;
            if (head == null && anim != null && anim.avatar != null && anim.avatar.isHuman)
                head = anim.GetBoneTransform(HumanBodyBones.Head) ?? anim.GetBoneTransform(HumanBodyBones.Neck);

            if (head == null)
            {
                Debug.LogWarning("[DemiMod] Can't place the enemy's eyes because there is no head or neck bone. Run the Enemy " +
                                 "exporter's Setup step (it needs a Humanoid rig) and try again.");
                return false;
            }

            GameObject root = anim != null ? anim.gameObject : reference.gameObject;
            Vector3 eyePos = EstimateEyePosition(anim, head, root);

            Transform eyes = reference.eyes;
            if (eyes == null)
            {
                var go = new GameObject("Eyes Debug Capsule");
                Undo.RegisterCreatedObjectUndo(go, "Place Enemy Eyes");
                eyes = go.transform;
                eyes.SetParent(head, false);
                Undo.RecordObject(reference, "Place Enemy Eyes");
                reference.eyes = eyes;
            }
            else
            {
                Undo.RecordObject(eyes, "Place Enemy Eyes");
                if (eyes.parent != head) eyes.SetParent(head, true);
            }

            eyes.position = eyePos;
            eyes.rotation = Quaternion.LookRotation(root.transform.forward, root.transform.up);

            EditorUtility.SetDirty(reference);
            EditorUtility.SetDirty(eyes.gameObject);

            Debug.Log($"[DemiMod] Placed '{eyes.name}' at the enemy's eye height under '{head.name}', facing the " +
                      "enemy's forward. This is what the game uses to aim head-tracking and line-of-sight checks.");
            return true;
        }

        /// <summary>Estimates where a humanoid's eyes are, from eye bones or the head mesh. Used by both exporters.</summary>
        public static Vector3 EstimateEyePosition(Animator anim, Transform head, GameObject root)
        {
            Transform basis = anim != null ? anim.transform : root.transform;
            var skin = DemiMod.Body.DemiModAvatarMarkers.SkinSample.Build(basis);
            return DemiMod.Body.DemiModAvatarMarkers.EyePosition(skin, anim, head, basis);
        }

        // Report formatting

        static string Numbered(List<DemiModIssue> issues) =>
            string.Join("\n\n", issues.Select((i, n) => $"  {n + 1}. {i.Message}"));

        static string Bulleted(List<DemiModIssue> issues) =>
            string.Join("\n", issues.Select(i => "  • " + i.Message));

        static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

        static string DescribeModType(DemiModBase.ModType modType)
        {
            switch (modType)
            {
                case DemiModBase.ModType.Avatar: return "avatar";
                case DemiModBase.ModType.Map:    return "map";
                case DemiModBase.ModType.Enemy:  return "enemy";
                case DemiModBase.ModType.Weapon: return "weapon";
                default:                         return "mod";
            }
        }

        /// <summary>Adds convex colliders to a weapon, on the prefab asset when there is one.</summary>
        static bool AddWeaponColliders(GameObject target)
        {
            string path = AssetDatabase.GetAssetPath(target);
            if (string.IsNullOrEmpty(path))
            {
                int n = ProjectDemiModWeaponExporter.AddConvexColliders(target);
                EditorUtility.SetDirty(target);
                return n > 0;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                int n = ProjectDemiModWeaponExporter.AddConvexColliders(root);
                if (n > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
                return n > 0;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static DemiModIssue Err(string m) => new DemiModIssue { Severity = DemiModSeverity.Error, Message = m };
        static DemiModIssue Warn(string m) => new DemiModIssue { Severity = DemiModSeverity.Warning, Message = m };
        static DemiModIssue Fat(string m) => new DemiModIssue { Severity = DemiModSeverity.Error, Message = m, Fatal = true };

        static DemiModIssue Fixable(DemiModSeverity severity, string message, string fixLabel, Func<bool> fix) =>
            new DemiModIssue
            {
                Severity = severity,
                Message = message,
                FixLabel = fixLabel,
                Fix = () => fix(),
            };
    }
}
#endif
