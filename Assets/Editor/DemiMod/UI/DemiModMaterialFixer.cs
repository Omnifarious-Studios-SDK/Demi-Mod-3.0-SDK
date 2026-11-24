#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Finds materials that are not URP, the most common cause of pink mods, and converts them to URP Lit or Unlit.
    /// </summary>
    // Edits the shared material assets so the fix carries into the exported bundle.
    public static class DemiModMaterialFixer
    {
        const string UrpLit = "Universal Render Pipeline/Lit";
        const string UrpUnlit = "Universal Render Pipeline/Unlit";

        static readonly string[] LegacyPrefixes =
            { "Standard", "Legacy Shaders/", "Mobile/", "Diffuse", "Bumped", "Unlit/", "Sprites/" };

        public static bool IsUrp(Shader s) => s != null && s.name.StartsWith("Universal Render Pipeline/");

        /// <summary>True if the material will render wrong under URP and should be converted.</summary>
        public static bool NeedsFixing(Material m)
        {
            if (m == null) return false; // the validator reports empty slots
            if (m.shader == null || m.shader.name == "Hidden/InternalErrorShader") return true;
            if (IsUrp(m.shader)) return false;
            return m.shader.name == "Standard (Specular setup)" ||
                   LegacyPrefixes.Any(p => m.shader.name.StartsWith(p));
        }

        /// <summary>Every material used under a GameObject, without duplicates.</summary>
        public static List<Material> CollectMaterials(GameObject go)
        {
            var set = new HashSet<Material>();
            if (go != null)
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                        if (m != null) set.Add(m);
            return set.ToList();
        }

        public static int CountNeedingFix(GameObject go) => CollectMaterials(go).Count(NeedsFixing);

        /// <summary>Converts one material to URP, keeping its common maps and colors, and returns true if it changed.</summary>
        public static bool ConvertToUrp(Material m)
        {
            if (m == null || IsUrp(m.shader)) return false;

            // Read the old properties first, since they go away with the old shader.
            Texture mainTex   = m.HasProperty("_MainTex")       ? m.GetTexture("_MainTex")     : null;
            Color   color     = m.HasProperty("_Color")         ? m.GetColor("_Color")         : Color.white;
            Texture bump      = m.HasProperty("_BumpMap")       ? m.GetTexture("_BumpMap")     : null;
            float   metallic  = m.HasProperty("_Metallic")      ? m.GetFloat("_Metallic")      : 0f;
            float   gloss     = m.HasProperty("_Glossiness")    ? m.GetFloat("_Glossiness")    : 0.5f;
            Texture emisMap   = m.HasProperty("_EmissionMap")   ? m.GetTexture("_EmissionMap") : null;
            Color   emisColor = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;

            bool wasUnlit = m.shader != null && m.shader.name.StartsWith("Unlit/");
            Shader target = Shader.Find(wasUnlit ? UrpUnlit : UrpLit);
            if (target == null) return false; // URP not installed

            Undo.RecordObject(m, "Convert Material to URP");
            m.shader = target;

            if (mainTex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mainTex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);

            if (!wasUnlit)
            {
                if (bump != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", bump); m.EnableKeyword("_NORMALMAP"); }
                if (m.HasProperty("_Metallic"))   m.SetFloat("_Metallic", metallic);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", gloss);
                if (emisMap != null || emisColor.maxColorComponent > 0f)
                {
                    if (emisMap != null && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", emisMap);
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emisColor);
                    m.EnableKeyword("_EMISSION");
                }
            }

            EditorUtility.SetDirty(m);
            return true;
        }

        /// <summary>Converts every non-URP material under a GameObject and returns how many changed.</summary>
        public static int ConvertAll(GameObject go)
        {
            int n = CollectMaterials(go).Count(m => NeedsFixing(m) && ConvertToUrp(m));
            if (n > 0) AssetDatabase.SaveAssets();
            return n;
        }
    }
}
#endif
