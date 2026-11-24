#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Makes a mod logo by rendering the mod's object or the current Scene View to a PNG.
    /// </summary>
    // Object shots render in a separate preview scene, so the open scene is never touched.
    public static class DemiModLogoCapture
    {
        public const int DefaultWidth = 1280;   // 16:9, above the mod.io logo minimum
        public const int DefaultHeight = 720;

        const string LogoFolder = "Assets/MODS/Logos";

        /// <summary>
        /// Renders a scene object or prefab from a three-quarter angle, or returns null on failure.
        /// </summary>
        public static Texture2D RenderObject(GameObject target, int width, int height, Color background)
            => RenderObjectAtYaw(target, width, height, background, 135f);

        /// <summary>
        /// Renders the object from several angles for a mod.io gallery, skipping any that fail.
        /// </summary>
        public static Texture2D[] RenderObjectAngles(GameObject target, int width, int height, Color background, float[] yaws = null)
        {
            yaws ??= new[] { 135f, 90f, 225f, 45f };
            var shots = new List<Texture2D>(yaws.Length);
            foreach (float yaw in yaws)
            {
                Texture2D t = RenderObjectAtYaw(target, width, height, background, yaw);
                if (t != null) shots.Add(t);
            }
            return shots.ToArray();
        }

        static Texture2D RenderObjectAtYaw(GameObject target, int width, int height, Color background, float yaw)
        {
            if (target == null) return null;

            var preview = new PreviewRenderUtility();
            GameObject clone = null;

            try
            {
                clone = Object.Instantiate(target);
                clone.hideFlags = HideFlags.HideAndDontSave;
                preview.AddSingleGO(clone);

                Camera cam = preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = background;
                cam.fieldOfView = 30f;
                cam.cameraType = CameraType.Preview;

                preview.ambientColor = new Color(0.28f, 0.28f, 0.30f, 1f);
                preview.lights[0].intensity = 1.4f;
                preview.lights[0].transform.rotation = Quaternion.Euler(30f, 30f, 0f);
                preview.lights[1].intensity = 0.7f;
                preview.lights[1].transform.rotation = Quaternion.Euler(-10f, -130f, 0f);

                Bounds b = CalculateBounds(clone);
                float radius = Mathf.Max(0.0001f, b.extents.magnitude);
                float dist = radius / Mathf.Sin(Mathf.Deg2Rad * cam.fieldOfView * 0.5f) * 1.15f;

                Vector3 dir = (Quaternion.Euler(18f, yaw, 0f) * Vector3.forward).normalized;
                cam.transform.position = b.center - dir * dist;
                cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                cam.nearClipPlane = Mathf.Max(0.01f, dist - radius * 3f);
                cam.farClipPlane = dist + radius * 5f;

                preview.BeginStaticPreview(new Rect(0, 0, width, height));
                preview.Render(true); // lets URP materials render
                return preview.EndStaticPreview();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[DemiModLogoCapture] Object capture failed: {e.Message}");
                return null;
            }
            finally
            {
                preview.Cleanup();
                if (clone != null) Object.DestroyImmediate(clone);
            }
        }

        /// <summary>Renders the active Scene View, which works well for maps, or returns null if there is none.</summary>
        public static Texture2D RenderSceneView(int width, int height)
        {
            SceneView sv = SceneView.lastActiveSceneView;
            return sv != null ? RenderCamera(sv.camera, width, height) : null;
        }

        /// <summary>Renders a camera to a texture without changing its normal target.</summary>
        public static Texture2D RenderCamera(Camera cam, int width, int height)
        {
            if (cam == null) return null;

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;
            float prevAspect = cam.aspect;

            try
            {
                cam.targetTexture = rt;
                cam.aspect = width / (float)height;
                cam.Render();

                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                return tex;
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[DemiModLogoCapture] Scene View capture failed: {e.Message}");
                return null;
            }
            finally
            {
                cam.targetTexture = prevTarget;
                cam.aspect = prevAspect;
                RenderTexture.active = prevActive;
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        /// <summary>
        /// Saves the texture as a PNG under <c>Assets/MODS/Logos</c> and returns its asset path, or null on failure.
        /// </summary>
        public static string SaveLogoPng(Texture2D tex, string baseName)
        {
            if (tex == null) return null;

            byte[] png = tex.EncodeToPNG();
            if (png == null || png.Length == 0) return null;

            EnsureFolder(LogoFolder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{LogoFolder}/{Sanitize(baseName)}_logo.png");
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return path;
        }

        static Bounds CalculateBounds(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.one);

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);
            return b;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "mod";
            var sb = new StringBuilder(name.Length);
            foreach (char c in name)
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.ToString();
        }
    }
}
#endif
