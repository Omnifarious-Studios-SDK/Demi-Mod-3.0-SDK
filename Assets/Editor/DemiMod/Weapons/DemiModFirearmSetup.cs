#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorTools
{
    /// <summary>
    /// Finds, makes and places the parts of a gun mod that go beyond the barrel and the handle: the magazine, the seat that
    /// shows how it slides, and the slide. Used by Setup Firearm, the FirearmMod inspector and the export checks.
    /// </summary>
    public static class DemiModFirearmSetup
    {
        static readonly string[] MagazineWords = { "magazine", "mag", "clip", "ammo box", "drum" };
        static readonly string[] SlideWords = { "slide", "bolt", "charging", "cocking" };
        const string SeatName = "Magazine Seat";
        const string PlaceholderName = "Magazine";

        /// <summary>
        /// Turns the magazine on: uses the part already picked, else a part of the gun with "magazine" or "mag" in its name,
        /// else makes a plain box. Then places the seat and sets how far the magazine slides.
        /// </summary>
        public static bool AddMagazine(FirearmMod firearm)
        {
            if (firearm == null) return false;
            Undo.RecordObject(firearm, "Add Magazine");

            if (firearm.magazineObject != null && !firearm.magazineObject.transform.IsChildOf(firearm.transform))
                firearm.magazineObject = BringOntoGun(firearm, firearm.magazineObject);
            if (firearm.magazineObject == null) firearm.magazineObject = FindPart(firearm, MagazineWords);

            bool made = false;
            if (firearm.magazineObject == null)
            {
                firearm.magazineObject = MakePlaceholder(firearm);
                made = true;
            }

            firearm.usesMagazine = true;
            PlaceSeat(firearm);
            KeepPartOutOfWeapon(firearm, firearm.magazineObject);
            Dirty(firearm);
            Debug.Log($"[Firearm] Magazine: '{firearm.magazineObject.name}'" + (made ? " (a plain box; replace it with your own model)" : "") +
                      $", {firearm.clipSize} rounds, slides out {firearm.magazineSlideDistance * 100f:F0} cm. Select the gun to see the " +
                      "seat (green box) and the way out (blue arrow).");
            return true;
        }

        /// <summary>
        /// Puts the magazine seat at the inner end of the magazine, with its blue arrow along the magazine's long side, away
        /// from the barrel, and its green arrow to the front of the gun.
        /// </summary>
        public static bool PlaceSeat(FirearmMod firearm)
        {
            if (firearm == null || firearm.magazineObject == null) return false;
            GunFrame(firearm, out Vector3 forward, out Vector3 up, out Vector3 barrel);

            Transform part = firearm.magazineObject.transform;
            if (!LongestSide(part, out Vector3 center, out Vector3 along, out float length))
            {
                center = part.position;
                along = -up;
                length = 0.1f;
            }

            // Away from the barrel line. A magazine lying along the barrel leaves through the bottom.
            Vector3 fromBarrel = center - (barrel + forward * Vector3.Dot(center - barrel, forward));
            Vector3 outWay = Vector3.Dot(along, fromBarrel) >= 0f ? along : -along;
            if (Mathf.Abs(Vector3.Dot(outWay, forward)) > 0.8f) outWay = -up;

            Vector3 front = Vector3.ProjectOnPlane(forward, outWay);
            if (front.sqrMagnitude < 1e-4f) front = Vector3.ProjectOnPlane(up, outWay);

            Transform seat = firearm.magazineSeat;
            if (seat == null)
            {
                seat = Child(firearm, SeatName);
                Undo.RecordObject(firearm, "Place Magazine Seat");
                firearm.magazineSeat = seat;
            }
            Undo.RecordObject(seat, "Place Magazine Seat");
            seat.SetPositionAndRotation(center - outWay * (length * 0.5f), Quaternion.LookRotation(outWay, front));

            bool rifle = WeaponTypeOf(firearm) == WeaponType.AssaultRifle;
            firearm.magazineSlideDistance = rifle
                ? Mathf.Clamp(length * 0.35f, 0.03f, 0.08f)
                : Mathf.Clamp(length * 0.9f, 0.03f, 0.14f);
            Dirty(firearm);
            return true;
        }

        /// <summary>Picks a part of the gun called slide, bolt or charging handle, if there is one.</summary>
        public static bool FindSlide(FirearmMod firearm)
        {
            if (firearm == null) return false;
            GameObject part = FindPart(firearm, SlideWords);
            if (part == null) return false;
            Undo.RecordObject(firearm, "Find Slide");
            firearm.slide = part.transform;
            Dirty(firearm);
            Debug.Log($"[Firearm] Slide: '{part.name}', moves back {firearm.slideTravel * 100f:F1} cm with every shot.");
            return true;
        }

        /// <summary>A part of the gun with one of these words in its name, for telling the creator it was found.</summary>
        public static GameObject FindMagazinePart(FirearmMod firearm) => firearm == null ? null : FindPart(firearm, MagazineWords);

        /// <summary>The magazine in a raw gun model, or null: a part named magazine or mag that is less than half of the model.
        /// A magazine inside the handle pulls the measured grip down, so Setup Firearm measures the gun without it.</summary>
        public static Transform FindMagazineInModel(Transform model)
        {
            if (model == null) return null;
            int all = model.GetComponentsInChildren<MeshFilter>(true).Length;
            foreach (string word in MagazineWords)
            {
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t == model || !HasWord(t.name, word)) continue;
                    int inside = t.GetComponentsInChildren<MeshFilter>(true).Length;
                    if (inside > 0 && inside * 2 <= all) return t;
                }
            }
            return null;
        }

        /// <summary>True for a transform inside the magazine or casing part: the game moves those on their own, so their
        /// colliders and grab points are not the gun's.</summary>
        public static bool IsLoosePart(FirearmMod firearm, Transform t)
        {
            if (firearm == null || t == null) return false;
            return (firearm.magazineObject != null && t.IsChildOf(firearm.magazineObject.transform)) ||
                   (firearm.casingPrefab != null && t.IsChildOf(firearm.casingPrefab.transform));
        }

        /// <summary>
        /// True for an object that holds more than half of the gun's meshes, or its muzzle or grip. A model named "Pistol with
        /// magazine" is the gun, not the magazine.
        /// </summary>
        public static bool IsMostOfGun(FirearmMod firearm, Transform part)
        {
            if (firearm == null || part == null) return false;
            if (part == firearm.transform || part.GetComponent<WeaponModel>() != null) return true;
            if (firearm.muzzle != null && firearm.muzzle.IsChildOf(part)) return true;
            if (firearm.gripPoint != null && firearm.gripPoint.IsChildOf(part)) return true;

            var weapon = firearm.GetComponent<WeaponMod>();
            Transform infusion = weapon != null && weapon.infusionMesh != null ? weapon.infusionMesh.transform : null;
            int all = 0, inside = 0;
            foreach (Renderer r in firearm.GetComponentsInChildren<Renderer>(true))
            {
                if (infusion != null && r.transform.IsChildOf(infusion)) continue;
                if (r.GetComponentInParent<DebugShape>(true) != null || r.GetComponentInParent<ModPosableGrabPoint>(true) != null) continue;
                all++;
                if (r.transform.IsChildOf(part)) inside++;
            }
            return all > 1 && inside * 2 > all;
        }

        /// <summary>Applies a fix to the gun: straight to a scene object, or through the prefab file for a prefab asset.</summary>
        public static bool Fix(GameObject target, Func<FirearmMod, bool> fix)
        {
            string path = AssetDatabase.GetAssetPath(target);
            if (string.IsNullOrEmpty(path))
            {
                var firearm = target.GetComponentInChildren<FirearmMod>(true);
                return firearm != null && fix(firearm);
            }

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var firearm = root.GetComponentInChildren<FirearmMod>(true);
                if (firearm == null || !fix(firearm)) return false;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Parts

        static GameObject FindPart(FirearmMod firearm, string[] words)
        {
            var weapon = firearm.GetComponent<WeaponMod>();
            Transform infusion = weapon != null && weapon.infusionMesh != null ? weapon.infusionMesh.transform : null;
            Transform[] parts = firearm.GetComponentsInChildren<Transform>(true)
                .Where(t => t != firearm.transform && (infusion == null || !t.IsChildOf(infusion)))
                .Where(t => t != firearm.magazineSeat && t.GetComponentInChildren<Renderer>(true) != null)
                .Where(t => !IsMostOfGun(firearm, t))
                .ToArray();
            foreach (string word in words)
            {
                foreach (Transform t in parts)
                {
                    if (HasWord(t.name, word)) return t.gameObject;
                }
            }
            return null;
        }

        // Whole words, so "mag" finds "Pistol_Mag" and "Mag01" but not "Magnum".
        static bool HasWord(string name, string word)
        {
            int at = name.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            while (at >= 0)
            {
                int end = at + word.Length;
                bool startOk = at == 0 || !char.IsLetter(name[at - 1]) || (char.IsUpper(name[at]) && char.IsLower(name[at - 1]));
                bool endOk = end >= name.Length || !char.IsLetter(name[end]) || char.IsUpper(name[end]);
                if (startOk && endOk) return true;
                at = name.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        static GameObject BringOntoGun(FirearmMod firearm, GameObject picked)
        {
            Transform seat = firearm.magazineSeat != null ? firearm.magazineSeat : firearm.gripPoint != null ? firearm.gripPoint : firearm.transform;
            Transform parent = Scaler(firearm);
            GameObject copy = picked.scene.IsValid()
                ? picked
                : PrefabUtility.InstantiatePrefab(picked, parent) as GameObject ?? UnityEngine.Object.Instantiate(picked, parent);
            Undo.RegisterCreatedObjectUndo(copy, "Add Magazine");
            copy.transform.SetParent(parent, true);
            copy.transform.position = seat.position;
            Debug.Log($"[Firearm] '{picked.name}' is not part of the gun, so it was added to it. Move it to where the magazine sits when " +
                      "loaded, then press Place Seat.");
            return copy;
        }

        // A plain box where a magazine would be: in the handle of a pistol, in front of the handle of a rifle.
        static GameObject MakePlaceholder(FirearmMod firearm)
        {
            GunFrame(firearm, out Vector3 forward, out Vector3 up, out _);
            Vector3 grip = firearm.gripPoint != null ? firearm.gripPoint.position : firearm.transform.position;
            bool rifle = WeaponTypeOf(firearm) == WeaponType.AssaultRifle;

            Vector3 down = -up;
            Vector3 at = grip;
            Vector3 size;
            float length;
            if (rifle)
            {
                at = grip + forward * 0.11f;
                size = new Vector3(0.022f, 0.055f, 0f);
                length = 0.17f;
                at += down * (LowestAlong(firearm, at, down, forward, 0.03f, 0.02f) - 0.05f);
            }
            else
            {
                // A pistol handle leans back; the game's hand sits at the same angle.
                down = Quaternion.AngleAxis(17f, Vector3.Cross(up, forward)) * -up;
                float bottom = LowestAlong(firearm, grip, down, forward, 0.04f, 0.05f);
                size = new Vector3(0.018f, 0.032f, 0f);
                length = Mathf.Clamp(bottom + 0.045f, 0.06f, 0.13f);
                at = grip + down * (bottom + 0.01f - length);
            }

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            Undo.RegisterCreatedObjectUndo(box, "Add Magazine");
            box.name = PlaceholderName;
            box.transform.SetParent(Scaler(firearm), true);
            box.transform.SetPositionAndRotation(at + down * (length * 0.5f), Quaternion.LookRotation(down, Vector3.ProjectOnPlane(forward, down)));
            Vector3 parentScale = box.transform.parent != null ? box.transform.parent.lossyScale : Vector3.one;
            box.transform.localScale = new Vector3(size.x / Mathf.Max(1e-4f, parentScale.x), size.y / Mathf.Max(1e-4f, parentScale.y),
                length / Mathf.Max(1e-4f, parentScale.z));

            Renderer look = firearm.GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r => r.gameObject != box && r.sharedMaterial != null && r.GetComponentInParent<DebugShape>(true) == null);
            if (look != null) box.GetComponent<MeshRenderer>().sharedMaterial = look.sharedMaterial;
            return box;
        }

        // How far the gun's surface reaches along a direction near a point.
        static float LowestAlong(FirearmMod firearm, Vector3 from, Vector3 along, Vector3 forward, float window, float fallback)
        {
            float best = float.MinValue;
            var weapon = firearm.GetComponent<WeaponMod>();
            foreach (MeshFilter mf in firearm.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                if (weapon != null && weapon.infusionMesh != null && mf.transform.IsChildOf(weapon.infusionMesh.transform)) continue;
                if (mf.GetComponentInParent<DebugShape>(true) != null || mf.GetComponentInParent<ModPosableGrabPoint>(true) != null) continue;
                foreach (Vector3 v in mf.sharedMesh.vertices)
                {
                    Vector3 d = mf.transform.TransformPoint(v) - from;
                    float reach = Vector3.Dot(d, along);
                    if (Mathf.Abs(Vector3.Dot(d - along * reach, forward)) < window) best = Mathf.Max(best, reach);
                }
            }
            return best > 0.005f && best < 0.4f ? best : fallback;
        }

        // The magazine's longest side, measured on its biggest mesh along that mesh's own axes.
        static bool LongestSide(Transform part, out Vector3 center, out Vector3 along, out float length)
        {
            center = Vector3.zero;
            along = Vector3.down;
            length = 0f;

            Mesh mesh = null;
            Transform at = null;
            float biggest = 0f;
            foreach (MeshFilter mf in part.GetComponentsInChildren<MeshFilter>(true))
                Bigger(mf.sharedMesh, mf.transform, ref mesh, ref at, ref biggest);
            foreach (SkinnedMeshRenderer smr in part.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                Bigger(smr.sharedMesh, smr.transform, ref mesh, ref at, ref biggest);
            if (mesh == null) return false;

            Bounds b = mesh.bounds;
            center = at.TransformPoint(b.center);
            Vector3[] sides =
            {
                at.TransformVector(Vector3.right * b.size.x), at.TransformVector(Vector3.up * b.size.y),
                at.TransformVector(Vector3.forward * b.size.z)
            };
            Vector3 best = sides.OrderByDescending(s => s.magnitude).First();
            length = best.magnitude;
            if (length < 1e-4f) return false;
            along = best / length;
            return true;
        }

        static void Bigger(Mesh candidate, Transform t, ref Mesh mesh, ref Transform at, ref float biggest)
        {
            if (candidate == null) return;
            float size = Vector3.Scale(candidate.bounds.size, t.lossyScale).magnitude;
            if (size <= biggest) return;
            mesh = candidate;
            at = t;
            biggest = size;
        }

        // Colliders inside the magazine or casing are not the gun's: they would hold on to a part that leaves it.
        static void KeepPartOutOfWeapon(FirearmMod firearm, GameObject part)
        {
            var weapon = firearm.GetComponent<WeaponMod>();
            if (weapon == null || weapon.colliders == null || part == null) return;
            Undo.RecordObject(weapon, "Add Magazine");
            weapon.colliders.RemoveAll(c => c == null || c.transform.IsChildOf(part.transform));
            EditorUtility.SetDirty(weapon);
        }

        static void GunFrame(FirearmMod firearm, out Vector3 forward, out Vector3 up, out Vector3 barrel)
        {
            Transform aim = firearm.muzzle != null ? firearm.muzzle : firearm.transform;
            forward = aim.forward;
            up = aim.up;
            barrel = aim.position;
        }

        static WeaponType WeaponTypeOf(FirearmMod firearm)
        {
            var weapon = firearm.GetComponent<WeaponMod>();
            return weapon != null ? weapon.weaponType : WeaponType.Pistol;
        }

        static Transform Scaler(FirearmMod firearm)
        {
            Transform scaler = firearm.transform.Find("Scaler");
            return scaler != null ? scaler : firearm.transform;
        }

        static Transform Child(FirearmMod firearm, string name)
        {
            Transform parent = Scaler(firearm);
            Transform t = parent.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            Undo.RegisterCreatedObjectUndo(t.gameObject, name);
            t.SetParent(parent, false);
            return t;
        }

        static void Dirty(FirearmMod firearm)
        {
            EditorUtility.SetDirty(firearm);
            SceneView.RepaintAll();
        }
    }
}
#endif
