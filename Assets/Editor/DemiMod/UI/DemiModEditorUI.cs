#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DemiMod.EditorUI
{
    /// <summary>
    /// Shared look for the DemiMod editor windows, styled after the mod.io browser.
    /// </summary>
    // Turn it off from Project Demigod > Use New UI Theme to get the plain Unity look.
    public static class DemiModEditorUI
    {
        // mod.io colors.
        public static readonly Color Charcoal = new Color(0.129f, 0.137f, 0.145f);
        public static readonly Color Slate    = new Color(0.224f, 0.243f, 0.267f);
        public static readonly Color Cyan     = new Color(0.027f, 0.757f, 0.847f);
        public static readonly Color Subtle   = new Color(0.70f, 0.72f, 0.74f);
        public static readonly Color Good      = new Color(0.16f, 0.62f, 0.38f);
        public static readonly Color Bad       = new Color(0.78f, 0.27f, 0.27f);

        const string ThemePref = "DemiMod.UseNewUITheme";

        public static bool ThemeEnabled
        {
            get => EditorPrefs.GetBool(ThemePref, true);
            private set => EditorPrefs.SetBool(ThemePref, value);
        }

        public static void SetTheme(bool on) => ThemeEnabled = on;

        [MenuItem("Project Demigod/Use New UI Theme")]
        static void Toggle() => ThemeEnabled = !ThemeEnabled;

        [MenuItem("Project Demigod/Use New UI Theme", true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked("Project Demigod/Use New UI Theme", ThemeEnabled);
            return true;
        }

        const string IconDir = "Assets/Plugins/mod.io/Unity/UI/Sprites/Icons/";
        static readonly Dictionary<string, Texture> _iconCache = new Dictionary<string, Texture>();

        /// <summary>Loads a mod.io UI icon by file name, such as "avatar_Icon_40x40.png".</summary>
        public static Texture Icon(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            if (_iconCache.TryGetValue(fileName, out var tex) && tex != null) return tex;
            tex = AssetDatabase.LoadAssetAtPath<Texture>(IconDir + fileName);
            _iconCache[fileName] = tex;
            return tex;
        }

        /// <summary>Loads a built-in Unity editor icon by name.</summary>
        public static Texture Builtin(string name)
        {
            // FindTexture returns null for a missing icon, where IconContent would log an error.
            if (string.IsNullOrEmpty(name)) return null;
            return EditorGUIUtility.FindTexture(name);
        }

        /// <summary>Draws the window header banner with an icon, title and subtitle.</summary>
        public static void Header(string title, string subtitle = null, Texture icon = null)
        {
            if (!ThemeEnabled)
            {
                GUILayout.Label(title, EditorStyles.largeLabel);
                if (!string.IsNullOrEmpty(subtitle)) GUILayout.Label(subtitle, EditorStyles.miniLabel);
                GUILayout.Space(6);
                return;
            }

            Rect r = GUILayoutUtility.GetRect(0, 56, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, Charcoal);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 3, r.width, 3), Cyan);

            float x = r.x + 12f;
            if (icon != null)
            {
                GUI.DrawTexture(new Rect(x, r.y + 12f, 32f, 32f), icon, ScaleMode.ScaleToFit);
                x += 44f;
            }

            var titleStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 16,
                normal = { textColor = Color.white },
                alignment = TextAnchor.LowerLeft,
            };
            GUI.Label(new Rect(x, r.y + 7f, r.width - x, 22f), title, titleStyle);

            if (!string.IsNullOrEmpty(subtitle))
            {
                var subStyle = new GUIStyle(EditorStyles.label)
                {
                    fontSize = 11,
                    normal = { textColor = Subtle },
                };
                GUI.Label(new Rect(x, r.y + 31f, r.width - x, 18f), subtitle, subStyle);
            }

            GUILayout.Space(8);
        }

        /// <summary>Draws a section header bar with an optional icon.</summary>
        public static void SectionHeader(string title, Texture icon = null)
        {
            if (!ThemeEnabled)
            {
                GUILayout.Space(6);
                GUILayout.Label(title, EditorStyles.boldLabel);
                return;
            }

            Rect r = GUILayoutUtility.GetRect(0, 24, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, Slate);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 3f, r.height), Cyan);

            float x = r.x + 10f;
            if (icon != null)
            {
                GUI.DrawTexture(new Rect(x, r.y + 4f, 16f, 16f), icon, ScaleMode.ScaleToFit);
                x += 22f;
            }

            var st = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } };
            GUI.Label(new Rect(x, r.y + 3f, r.width - x, 18f), title, st);
            GUILayout.Space(4);
        }

        /// <summary>Draws a highlighted main action button.</summary>
        public static bool AccentButton(string label, Texture icon = null, float height = 26f)
        {
            GUIContent content = icon != null ? new GUIContent(" " + label, icon) : new GUIContent(label);
            if (!ThemeEnabled)
                return GUILayout.Button(content, GUILayout.Height(height));

            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = Cyan;
            var st = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
                hover = { textColor = Color.white },
                focused = { textColor = Color.white },
                active = { textColor = Color.white },
            };
            bool clicked = GUILayout.Button(content, st, GUILayout.Height(height));
            GUI.backgroundColor = prev;
            return clicked;
        }

        /// <summary>Draws a plain button with an optional icon.</summary>
        public static bool Button(string label, Texture icon = null, float height = 22f)
        {
            GUIContent content = icon != null ? new GUIContent(" " + label, icon) : new GUIContent(label);
            return GUILayout.Button(content, GUILayout.Height(height));
        }

        /// <summary>
        /// Draws a large mode button that is highlighted when active and returns true when clicked.
        /// </summary>
        public static bool BigToggleButton(string label, Texture icon, bool active, float height = 42f)
        {
            GUIContent content = icon != null ? new GUIContent("  " + label, icon) : new GUIContent(label);

            if (!ThemeEnabled)
                return GUILayout.Toggle(active, content, "Button", GUILayout.Height(height)) && !active;

            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = active ? Cyan : Slate;
            var st = new GUIStyle(GUI.skin.button)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 12,
                normal   = { textColor = active ? Color.white : Subtle },
                hover    = { textColor = Color.white },
                focused  = { textColor = active ? Color.white : Subtle },
                active   = { textColor = Color.white },
            };
            bool clicked = GUILayout.Button(content, st, GUILayout.Height(height), GUILayout.ExpandWidth(true));
            GUI.backgroundColor = prev;
            return clicked;
        }

        /// <summary>
        /// Draws a slim stats line, such as a creator's download count.
        /// </summary>
        public static void Ticker(string text, Texture icon = null)
        {
            if (!ThemeEnabled)
            {
                GUILayout.Label(text, EditorStyles.miniLabel);
                return;
            }

            Rect r = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, Charcoal);

            float x = r.x + 10f;
            if (icon != null)
            {
                GUI.DrawTexture(new Rect(x, r.y + 3f, 14f, 14f), icon, ScaleMode.ScaleToFit);
                x += 18f;
            }

            var st = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = Cyan },
                alignment = TextAnchor.MiddleLeft,
            };
            GUI.Label(new Rect(x, r.y, r.width - x, r.height), text, st);
            GUILayout.Space(2);
        }

        /// <summary>Draws a green or red status strip, such as signed in or signed out.</summary>
        public static void StatusBar(bool ok, string text, Texture icon = null)
        {
            if (!ThemeEnabled)
            {
                EditorGUILayout.HelpBox(text, ok ? MessageType.Info : MessageType.Warning);
                return;
            }

            Rect r = GUILayoutUtility.GetRect(0, 26, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, ok ? Good : Bad);
            float x = r.x + 8f;
            if (icon != null)
            {
                GUI.DrawTexture(new Rect(x, r.y + 5f, 16f, 16f), icon, ScaleMode.ScaleToFit);
                x += 22f;
            }
            var st = new GUIStyle(EditorStyles.boldLabel)
            {
                normal = { textColor = Color.white },
                alignment = TextAnchor.MiddleLeft,
            };
            GUI.Label(new Rect(x, r.y, r.width - x, r.height), text, st);
            GUILayout.Space(4);
        }

        static GUIStyle _boxStyle;

        /// <summary>
        /// A titled box style that fits its contents, for grouping a row of buttons inside OnGUI.
        /// </summary>
        // GUI.skin.window stretches to fill the rest of the window, so this turns that off.
        public static GUIStyle BoxStyle
        {
            get
            {
                if (_boxStyle == null)
                {
                    _boxStyle = new GUIStyle(GUI.skin.window)
                    {
                        stretchHeight = false,
                        fixedHeight = 0f,
                        margin = new RectOffset(4, 4, 4, 4),
                    };
                }
                return _boxStyle;
            }
        }

        /// <summary>Draws a thin separator line.</summary>
        public static void Separator()
        {
            GUILayout.Space(6);
            Rect r = GUILayoutUtility.GetRect(0, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f));
            GUILayout.Space(6);
        }

        public static Texture AvatarIcon => Icon("avatar_Icon_40x40.png");
        public static Texture BrowseIcon => Icon("browse_Icon_40x40.png");
        public static Texture FolderIcon => Icon("Icon_folder_40x40.png");
        public static Texture TagIcon    => Icon("Icon_tag_40x40.png");
        public static Texture BinIcon    => Icon("bin_Icon_40x40.png");
        public static Texture MailIcon   => Icon("icon_mail.png");
        public static Texture CheckIcon  => Icon("icon_40x40_circle_check.png");
        public static Texture UploadIcon => Icon("icon_collection_64x64.png");
        public static Texture QuestIcon  => Icon("Meta.png");
        public static Texture CogIcon    => Icon("Cog.png");
        public static Texture CameraIcon => Builtin("Camera Icon"); // mod.io has no camera icon
        public static Texture XIcon      => Icon("X_icon.png");
    }
}
#endif
