using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Xenobiology
{
    internal static class UiScale
    {
        private static float s = 1f;
        private static GUISkin skin;
        private static GUISkin skinSource;
        private static float skinScale;
        private static readonly Dictionary<string, string> richCache = new Dictionary<string, string>();

        /// <summary>Reads GameSettings.UI_SCALE; true when it differs from what the caller last applied.</summary>
        public static bool Sync(ref float applied)
        {
            float v = GameSettings.UI_SCALE;
            if (!(v > 0f) || float.IsInfinity(v))
            {
                v = 1f;
            }
            v = Mathf.Clamp(v, 0.5f, 4f);
            if (v != s)
            {
                s = v;
                richCache.Clear();
            }
            if (applied == s)
            {
                return false;
            }
            applied = s;
            return true;
        }

        /// <summary>As Sync, and carries two window rects from the old scale to the new one.</summary>
        public static bool Sync(ref float applied, ref Rect a, ref Rect b)
        {
            float old = (applied > 0f) ? applied : 1f;
            if (!Sync(ref applied))
            {
                return false;
            }
            a = Rescale(a, s / old);
            b = Rescale(b, s / old);
            return true;
        }

        /// <summary>As Sync, and carries one window rect from the old scale to the new one.</summary>
        public static bool Sync(ref float applied, ref Rect a)
        {
            float old = (applied > 0f) ? applied : 1f;
            if (!Sync(ref applied))
            {
                return false;
            }
            a = Rescale(a, s / old);
            return true;
        }

        private static Rect Rescale(Rect r, float k)
        {
            float w = Mathf.Min(Mathf.Round(r.width * k), Screen.width);
            float h = Mathf.Min(Mathf.Round(r.height * k), Screen.height);
            float x = Mathf.Clamp(Mathf.Round(r.x * k), 0f, Mathf.Max(0f, Screen.width - w));
            float y = Mathf.Clamp(Mathf.Round(r.y * k), 0f, Mathf.Max(0f, Screen.height - h));
            return new Rect(x, y, w, h);
        }

        /// <summary>A pixel dimension at the current scale, kept on whole pixels.</summary>
        public static float Px(float v)
        {
            if (s == 1f || v == 0f)
            {
                return v;
            }
            float r = Mathf.Round(v * s);
            return (r < 1f) ? 1f : r;
        }

        public static int Font(int size)
        {
            if (s == 1f)
            {
                return size;
            }
            int r = Mathf.RoundToInt(size * s);
            return (r < 1) ? 1 : r;
        }

        /// <summary>Scales the number in every &lt;size=N&gt; rich text tag.</summary>
        public static string Rich(string text)
        {
            if (s == 1f || text == null)
            {
                return text;
            }
            string cached;
            if (richCache.TryGetValue(text, out cached))
            {
                return cached;
            }
            StringBuilder sb = new StringBuilder(text.Length + 4);
            int pos = 0;
            while (true)
            {
                int tag = text.IndexOf("<size=", pos);
                if (tag < 0)
                {
                    break;
                }
                int start = tag + 6;
                int end = start;
                int n = 0;
                while (end < text.Length && text[end] >= '0' && text[end] <= '9' && end - start < 4)
                {
                    n = n * 10 + (text[end] - '0');
                    end++;
                }
                sb.Append(text, pos, start - pos);
                if (end > start && end < text.Length && text[end] == '>')
                {
                    sb.Append(Font(n));
                }
                else
                {
                    sb.Append(text, start, end - start);
                }
                pos = end;
            }
            sb.Append(text, pos, text.Length - pos);
            string result = sb.ToString();
            if (richCache.Count > 256)
            {
                richCache.Clear();
            }
            richCache[text] = result;
            return result;
        }

        /// <summary>HighLogic.Skin at scale 1, otherwise a copy of it with fonts and metrics scaled.</summary>
        public static GUISkin Skin
        {
            get
            {
                GUISkin src = HighLogic.Skin;
                if (src == null || s == 1f)
                {
                    return src;
                }
                if (skin == null || skinSource != src || skinScale != s)
                {
                    if (skin != null)
                    {
                        Object.Destroy(skin);
                    }
                    skin = Object.Instantiate(src);
                    skin.name = src.name + " (Xenobiology x" + s + ")";
                    skin.hideFlags = HideFlags.HideAndDontSave;
                    Font baseFont = src.font;
                    ScaleStyle(skin.box, baseFont);
                    ScaleStyle(skin.label, baseFont);
                    ScaleStyle(skin.textField, baseFont);
                    ScaleStyle(skin.textArea, baseFont);
                    ScaleStyle(skin.button, baseFont);
                    ScaleStyle(skin.toggle, baseFont);
                    ScaleStyle(skin.window, baseFont);
                    ScaleStyle(skin.horizontalSlider, baseFont);
                    ScaleStyle(skin.horizontalSliderThumb, baseFont);
                    ScaleStyle(skin.verticalSlider, baseFont);
                    ScaleStyle(skin.verticalSliderThumb, baseFont);
                    ScaleStyle(skin.horizontalScrollbar, baseFont);
                    ScaleStyle(skin.horizontalScrollbarThumb, baseFont);
                    ScaleStyle(skin.horizontalScrollbarLeftButton, baseFont);
                    ScaleStyle(skin.horizontalScrollbarRightButton, baseFont);
                    ScaleStyle(skin.verticalScrollbar, baseFont);
                    ScaleStyle(skin.verticalScrollbarThumb, baseFont);
                    ScaleStyle(skin.verticalScrollbarUpButton, baseFont);
                    ScaleStyle(skin.verticalScrollbarDownButton, baseFont);
                    ScaleStyle(skin.scrollView, baseFont);
                    GUIStyle[] custom = skin.customStyles;
                    if (custom != null)
                    {
                        for (int i = 0; i < custom.Length; i++)
                        {
                            ScaleStyle(custom[i], baseFont);
                        }
                    }
                    skinSource = src;
                    skinScale = s;
                }
                return skin;
            }
        }

        // ---- zoo window: sized to its content, never taller than 2/3 of the screen ------------------------------
        // Window: GUILayout gives a window Clamp(passed size, content min, content natural). The mod passed its
        // own fixed 760 x 600 (scaled), which acted as a minimum. FitWindow passes height 0 and a width cap on the
        // layout pass (the only pass where GUILayout.Window forces the passed rect), so the window is exactly as
        // tall as its content and as wide as its content's natural width, wrapped text capped at FitMaxWidth.
        // The mod sized the scroll view as "window height - 170". GUILayout.Window then makes the window as tall as
        // header + scroll view, so whenever the header is not exactly 170 px the window grows a little every frame.
        private static float fitTop;       // bottom of the header (tab row), in window coordinates
        private static float fitContent;   // laid-out height of the current tab's content

        private const float FitMaxWidth = 775f;   // unscaled; the mod's fixed width was 760 (620 until the 1.25x widening)

        /// <summary>Rect to pass to GUILayout.Window in place of the window's own rect.</summary>
        public static Rect FitWindow(Rect r)
        {
            if (Event.current != null && Event.current.type == EventType.Layout)
            {
                r.width = Mathf.Min(Px(FitMaxWidth), Mathf.Round(Screen.width * 0.9f));
                r.height = 0f;
            }
            return r;
        }

        /// <summary>Height for the scroll view; called in place of the mod's own value, right after the tab row.</summary>
        public static float FitHeight(float modValue)
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                fitTop = GUILayoutUtility.GetLastRect().yMax;
            }
            float max = Mathf.Round(Screen.height * 0.667f) - fitTop - Px(14f);
            float min = Px(40f);
            if (max < min)
            {
                max = min;
            }
            float h = (fitContent > 0f) ? fitContent + Px(6f) : max;
            if (h > max)
            {
                h = max;
            }
            if (h < min)
            {
                h = min;
            }
            return h;
        }

        /// <summary>Wraps the scroll view's content so its height can be measured.</summary>
        public static void FitBegin()
        {
            GUILayout.BeginVertical();
        }

        public static void FitEnd()
        {
            GUILayout.EndVertical();
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                fitContent = GUILayoutUtility.GetLastRect().height;
            }
        }

        private static GUIStyle button;
        private static GUIStyle buttonSource;
        private static float buttonScale;

        /// <summary>The current GUI.skin's button style, scaled. For buttons drawn without setting GUI.skin first.</summary>
        public static GUIStyle Button
        {
            get
            {
                GUIStyle src = GUI.skin.button;
                if (s == 1f)
                {
                    return src;
                }
                if (button == null || buttonSource != src || buttonScale != s)
                {
                    button = new GUIStyle(src);
                    ScaleStyle(button, GUI.skin.font);
                    buttonSource = src;
                    buttonScale = s;
                }
                return button;
            }
        }

        private static void ScaleStyle(GUIStyle st, Font baseFont)
        {
            if (st == null)
            {
                return;
            }
            int size = st.fontSize;
            if (size <= 0)
            {
                Font f = st.font;
                if (f == null)
                {
                    f = baseFont;
                }
                size = (f != null) ? f.fontSize : 0;
                if (size <= 0)
                {
                    size = 13;
                }
            }
            st.fontSize = Font(size);
            st.padding = Scaled(st.padding);
            st.margin = Scaled(st.margin);
            st.fixedWidth = Mathf.Round(st.fixedWidth * s);
            st.fixedHeight = Mathf.Round(st.fixedHeight * s);
            st.contentOffset = st.contentOffset * s;
        }

        private static RectOffset Scaled(RectOffset o)
        {
            return new RectOffset(Mathf.RoundToInt(o.left * s), Mathf.RoundToInt(o.right * s), Mathf.RoundToInt(o.top * s), Mathf.RoundToInt(o.bottom * s));
        }
    }
}
