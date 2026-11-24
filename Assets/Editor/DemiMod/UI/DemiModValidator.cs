#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DemiMod.EditorUI
{
    public enum DemiModSeverity { Error, Warning, Info }

    /// <summary>One preflight finding, with an optional one-click fix.</summary>
    public struct DemiModIssue
    {
        public DemiModSeverity Severity;
        public string Message;
        public Action Fix;          // null when there is no automatic fix
        public string FixLabel;

        /// <summary>
        /// True when nothing can be built at all, such as no object or an unsaved scene.
        /// </summary>
        // A non-fatal Error still builds but may not work right in game, so you are asked whether to continue.
        public bool Fatal;
    }

    /// <summary>
    /// Checks a mod's object for common problems like pink materials, missing colliders, bad scale and large textures.
    /// </summary>
    public static class DemiModValidator
    {
        const int QuestTextureWarn = 2048;

        public static List<DemiModIssue> Validate(GameObject target, string modTypeTag)
        {
            var issues = new List<DemiModIssue>();

            if (target == null)
            {
                issues.Add(Err("No mod object to check. Set a Snapshot Subject or select your mod in the scene."));
                return issues;
            }

            // Audio packs have no model, so skip the model checks. The Audio exporter has its own.
            if (target.GetComponent<DemiMod.Audio.AudioPackManifest>() != null)
            {
                issues.Add(Info("Audio pack: no model checks needed."));
                return issues;
            }

            // Renderers and materials
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                issues.Add(Warn("No renderers found. The mod may be invisible in game."));
            }
            else
            {
                int emptySlots = renderers.Sum(r => r.sharedMaterials.Count(m => m == null));
                if (emptySlots > 0)
                    issues.Add(Warn($"{emptySlots} empty material slot(s). These show up pink in game."));

                int nonUrp = DemiModMaterialFixer.CountNeedingFix(target);
                if (nonUrp > 0)
                    issues.Add(new DemiModIssue
                    {
                        Severity = DemiModSeverity.Warning,
                        Message = $"{nonUrp} material(s) aren't URP and will likely show up pink. ",
                        FixLabel = "Fix to URP",
                        Fix = () => DemiModMaterialFixer.ConvertAll(target),
                    });

                int bigTextures = CountLargeTextures(target);
                if (bigTextures > 0)
                    issues.Add(Info($"{bigTextures} texture(s) exceed {QuestTextureWarn}px. That is heavy for Quest, so consider a lower max size."));
            }

            // Scale
            Vector3 s = target.transform.lossyScale;
            if (s.x == 0f || s.y == 0f || s.z == 0f)
                issues.Add(Err("Object scale is zero on one axis. It will be invisible or broken."));
            else if (Mathf.Max(s.x, s.y, s.z) > 1000f || Mathf.Min(s.x, s.y, s.z) < 0.001f)
                issues.Add(Warn($"Extreme scale {s}. Check the mod's real-world size."));

            // Colliders
            if (target.GetComponentsInChildren<Collider>(true).Length == 0)
                issues.Add(Warn("No colliders found. Grabbing and hits may not work."));

            // Required component for the mod type
            CheckTypeComponent(target, modTypeTag, issues);

            if (issues.Count == 0)
                issues.Add(Info("No problems found. Ready to export."));

            return issues;
        }

        static void CheckTypeComponent(GameObject target, string modTypeTag, List<DemiModIssue> issues)
        {
            switch (modTypeTag)
            {
                case "Player Avatar":
                    if (target.GetComponentInChildren<PlayerAvatar>(true) == null)
                        issues.Add(Warn("No PlayerAvatar component found. Avatar mods need one."));
                    break;
                case "Weapon":
                    if (target.GetComponentInChildren<WeaponMod>(true) == null)
                        issues.Add(Warn("No WeaponMod component found. Weapon mods need one."));
                    if (target.GetComponentInChildren<DamageCollider>(true) == null)
                        issues.Add(Info("No DamageCollider found. The weapon won't deal damage without one."));
                    break;
                case "Enemy Avatar":
                    if (target.GetComponentInChildren<EnemyAttackController>(true) == null)
                        issues.Add(Info("No EnemyAttackController found. Enemies usually need attack setup."));
                    break;
            }
        }

        static int CountLargeTextures(GameObject target)
        {
            var seen = new HashSet<Texture>();
            foreach (Material m in DemiModMaterialFixer.CollectMaterials(target))
            {
                if (m == null || m.shader == null) continue;
                int count = ShaderUtilTextureCount(m);
                for (int i = 0; i < count; i++)
                {
                    Texture t = GetTextureAt(m, i);
                    if (t != null && Mathf.Max(t.width, t.height) > QuestTextureWarn) seen.Add(t);
                }
            }
            return seen.Count;
        }

        static int ShaderUtilTextureCount(Material m) =>
            UnityEditor.ShaderUtil.GetPropertyCount(m.shader);

        static Texture GetTextureAt(Material m, int propertyIndex)
        {
            if (UnityEditor.ShaderUtil.GetPropertyType(m.shader, propertyIndex)
                != UnityEditor.ShaderUtil.ShaderPropertyType.TexEnv) return null;
            string name = UnityEditor.ShaderUtil.GetPropertyName(m.shader, propertyIndex);
            return m.HasProperty(name) ? m.GetTexture(name) : null;
        }

        static DemiModIssue Err(string m)  => new DemiModIssue { Severity = DemiModSeverity.Error,   Message = m };
        static DemiModIssue Warn(string m) => new DemiModIssue { Severity = DemiModSeverity.Warning, Message = m };
        static DemiModIssue Info(string m) => new DemiModIssue { Severity = DemiModSeverity.Info,    Message = m };
    }
}
#endif
