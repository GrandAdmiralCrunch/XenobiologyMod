using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>What goes on one interpretive panel.</summary>
    public class ZooPanelContent
    {
        public string kicker = "", title = "", subtitle = "", notes = "", notesLabel = "", badge = "", footer = "";
        public Color accent = new Color(0.25f, 0.5f, 0.38f), badgeColor = new Color(0.75f, 0.15f, 0.1f);
        public Texture2D portrait;
        public bool bigQuestion;                   // no portrait: a large "?" (empty enclosure)
        public bool greyed;                        // not yet built
        public readonly List<KeyValuePair<string, string>> facts = new List<KeyValuePair<string, string>>();
        public int pips = -1, pipMax = 3;
        public string pipLabel = "";

        public string Key()
        {
            var sb = new StringBuilder();
            sb.Append(kicker).Append('|').Append(title).Append('|').Append(subtitle).Append('|').Append(notes).Append('|').Append(badge).Append('|').Append(pips).Append(pipLabel)
              .Append('|').Append(portrait != null ? portrait.GetInstanceID() : 0).Append(greyed).Append(accent).Append(footer);
            foreach (var kv in facts) sb.Append('|').Append(kv.Key).Append('=').Append(kv.Value);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Paints an interpretive panel into a texture: the panel is laid out with quads and TextMeshes on a private layer,
    /// rendered once by an off-screen orthographic camera, read back, compressed and thrown away. Baking the text this way
    /// keeps it sharp and correctly depth-sorted in the world (a TextMesh in the scene draws through walls and shows
    /// mirrored from behind).
    /// Panel space: x 0..1.6, y 0..1 (16:10).
    /// </summary>
    public static class ZooPanelPainter
    {
        const int W = 1024, H = 640, Layer = 3;
        const float PW = 1.6f;
        static Font font;
        static Shader flat;
        static float unitHeight = -1f;           // world height of one line at characterSize 1, fontSize 64
        static readonly Vector3 Stage = new Vector3(0f, -30000f, 0f);

        static Shader Flat()
        {
            if (flat != null) return flat;
            foreach (string n in new[] { "Sprites/Default", "KSP/Alpha/Unlit Transparent", "KSP/Unlit", "Unlit/Transparent", "Unlit/Color" })
            { flat = Shader.Find(n); if (flat != null) break; }
            return flat;
        }

        static Material FlatMat(Color c, Texture tex = null)
        {
            var m = new Material(Flat());
            if (tex != null) m.mainTexture = tex;
            m.color = c; if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        public class Ctx
        {
            public Transform root; public readonly List<UnityEngine.Object> junk = new List<UnityEngine.Object>();
            public readonly List<TextRun> texts = new List<TextRun>();
        }

        public static void Rect(Ctx c, float x, float y, float w, float h, Color col, float z, Texture tex = null)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.DestroyImmediate(q.GetComponent<Collider>());
            q.layer = Layer;
            q.transform.SetParent(c.root, false);
            q.transform.localPosition = new Vector3(x + w * 0.5f, y + h * 0.5f, z);
            q.transform.localScale = new Vector3(w, h, 1f);
            var m = FlatMat(col, tex);
            q.GetComponent<Renderer>().sharedMaterial = m;
            c.junk.Add(m); c.junk.Add(q);
        }

        static float UnitHeight()
        {
            if (unitHeight > 0f) return unitHeight;
            unitHeight = 0.1f * 64f * 0.115f;   // fallback guess
            try
            {
                var g = new GameObject("measure"); g.transform.position = Stage;
                var tm = g.AddComponent<TextMesh>();
                tm.font = font; g.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                tm.fontSize = 64; tm.characterSize = 1f; tm.anchor = TextAnchor.LowerLeft; tm.text = "Hg\nHg";
                float h2 = g.GetComponent<Renderer>().bounds.size.y;
                tm.text = "Hg";
                float h1 = g.GetComponent<Renderer>().bounds.size.y;
                if (h2 > h1 && h1 > 0.01f) unitHeight = h2 - h1;         // line pitch
                UnityEngine.Object.DestroyImmediate(g);
            }
            catch (Exception e) { XenoLog.Dbg("panel font measure: " + e.Message); }
            return unitHeight;
        }

        /// <summary>A text block: line height h (panel units), wrapped to maxW, anchored at (x, y) top-left (or top-right).</summary>
        // ---- text: glyph quads built straight from the font's metrics, so sizes and wrapping are exact.
        // Text() measures and wraps at once (advances do not change when the font atlas is rebuilt) and queues the run;
        // Flush() requests every character, waits for the atlas to settle, then builds the meshes with final UVs.

        public class TextRun { public List<string> lines; public float x, y, h, k; public Color col; public bool right; public FontStyle style; }

        const int GlyphPx = 64;
        const float LinePx = GlyphPx * 1.15f, AscentPx = GlyphPx * 0.92f;

        static FontStyle StripTags(ref string s, FontStyle style)
        {
            bool b = style == FontStyle.Bold || style == FontStyle.BoldAndItalic, i = style == FontStyle.Italic || style == FontStyle.BoldAndItalic;
            for (int guard = 0; guard < 4; guard++)
            {
                if (s.StartsWith("<b>") && s.EndsWith("</b>")) { s = s.Substring(3, s.Length - 7); b = true; }
                else if (s.StartsWith("<i>") && s.EndsWith("</i>")) { s = s.Substring(3, s.Length - 7); i = true; }
                else break;
            }
            s = s.Replace("<b>", "").Replace("</b>", "").Replace("<i>", "").Replace("</i>", "");
            return b && i ? FontStyle.BoldAndItalic : b ? FontStyle.Bold : i ? FontStyle.Italic : FontStyle.Normal;
        }

        static float Advance(string s, FontStyle st)
        {
            float w = 0f; CharacterInfo ci;
            foreach (char ch in s) if (font.GetCharacterInfo(ch, out ci, GlyphPx, st)) w += ci.advance; else w += GlyphPx * 0.5f;
            return w;
        }

        public static float Text(Ctx c, string s, float x, float y, float h, Color col, float maxW, bool right = false, FontStyle style = FontStyle.Normal, int maxLines = 99)
        {
            if (string.IsNullOrEmpty(s) || font == null) return 0f;
            style = StripTags(ref s, style);
            font.RequestCharactersInTexture(s + ".", GlyphPx, style);
            float k = h / LinePx, maxPx = maxW / k;
            var lines = new List<string>();
            foreach (string para in s.Split('\n'))
            {
                var line = "";
                foreach (string w in para.Split(' '))
                {
                    string tryLine = line.Length == 0 ? w : line + " " + w;
                    if (line.Length > 0 && Advance(tryLine, style) > maxPx) { lines.Add(line); line = w; }
                    else line = tryLine;
                }
                lines.Add(line);
            }
            if (lines.Count > maxLines)
            {
                lines = lines.Take(maxLines).ToList();
                string last = lines[maxLines - 1].TrimEnd(' ', ',', '.', ';');
                while (last.Length > 1 && Advance(last + "...", style) > maxPx) last = last.Substring(0, last.Length - 1).TrimEnd();
                lines[maxLines - 1] = last + "...";
            }
            float widest = lines.Max(l => Advance(l, style));
            if (widest > maxPx && widest > 0f) k *= maxPx / widest;    // one very long word: shrink to fit
            c.texts.Add(new TextRun { lines = lines, x = x, y = y, h = h, k = k, col = col, right = right, style = style });
            return lines.Count * h;
        }

        static bool rebuilt;
        static void OnRebuilt(Font f) { if (f == font) rebuilt = true; }

        /// <summary>Builds the queued text once the font atlas holds every glyph.</summary>
        static void Flush(Ctx c)
        {
            if (c.texts.Count == 0) return;
            Font.textureRebuilt += OnRebuilt;
            try
            {
                for (int pass = 0; pass < 4; pass++)
                {
                    rebuilt = false;
                    foreach (var t in c.texts) font.RequestCharactersInTexture(string.Join("", t.lines.ToArray()) + ".", GlyphPx, t.style);
                    if (!rebuilt) break;
                }
            }
            finally { Font.textureRebuilt -= OnRebuilt; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var cols = new List<Color32>(); var tri = new List<int>();
            foreach (var t in c.texts)
            {
                float lineH = LinePx * t.k;
                for (int li = 0; li < t.lines.Count; li++)
                {
                    string line = t.lines[li];
                    float pen = t.right ? t.x - Advance(line, t.style) * t.k : t.x;
                    float baseY = t.y - li * lineH - AscentPx * t.k;
                    foreach (char ch in line)
                    {
                        CharacterInfo ci;
                        if (!font.GetCharacterInfo(ch, out ci, GlyphPx, t.style)) { pen += GlyphPx * 0.5f * t.k; continue; }
                        if (ch != ' ')
                        {
                            int o = v.Count;
                            float x0 = pen + ci.minX * t.k, x1 = pen + ci.maxX * t.k, y0 = baseY + ci.minY * t.k, y1 = baseY + ci.maxY * t.k;
                            v.Add(new Vector3(x0, y0, 0.05f)); v.Add(new Vector3(x1, y0, 0.05f)); v.Add(new Vector3(x0, y1, 0.05f)); v.Add(new Vector3(x1, y1, 0.05f));
                            uv.Add(ci.uvBottomLeft); uv.Add(ci.uvBottomRight); uv.Add(ci.uvTopLeft); uv.Add(ci.uvTopRight);
                            Color32 cc = t.col; cols.Add(cc); cols.Add(cc); cols.Add(cc); cols.Add(cc);
                            tri.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3 });
                        }
                        pen += ci.advance * t.k;
                    }
                }
            }
            c.texts.Clear();
            if (v.Count == 0) return;
            var m = new Mesh(); if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(cols); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var g = new GameObject("text"); g.layer = Layer; g.transform.SetParent(c.root, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = font.material;
            c.junk.Add(m); c.junk.Add(g);
        }

        static List<string> Wrap(string s, float charsPerLine, int maxLines)
        {
            int cpl = Mathf.Max(6, Mathf.FloorToInt(charsPerLine));
            var o = new List<string>();
            foreach (string para in s.Split('\n'))
            {
                var line = new StringBuilder();
                foreach (string w in para.Split(' '))
                {
                    if (line.Length > 0 && VisibleLength(line.ToString()) + 1 + VisibleLength(w) > cpl) { o.Add(line.ToString()); line.Length = 0; }
                    if (line.Length > 0) line.Append(' ');
                    line.Append(w);
                }
                o.Add(line.ToString());
            }
            if (o.Count > maxLines)
            {
                o = o.Take(maxLines).ToList();
                string last = o[maxLines - 1];
                o[maxLines - 1] = (last.Length > cpl - 3 ? last.Substring(0, Math.Max(0, cpl - 3)) : last).TrimEnd(' ', ',', '.', ';') + "...";
            }
            return o;
        }

        static int VisibleLength(string s)
        {
            int n = 0; bool tag = false;
            foreach (char ch in s) { if (ch == '<') tag = true; else if (ch == '>') tag = false; else if (!tag) n++; }
            return n;
        }

        static Color Shade(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, c.a); }

        /// <summary>A convex polygon (panel units), as a fan.</summary>
        public static void Poly(Ctx c, IList<Vector2> pts, Color col, float z)
        {
            if (pts.Count < 3) return;
            var v = new List<Vector3>(); var tri = new List<int>();
            foreach (var p in pts) v.Add(new Vector3(p.x, p.y, z));
            for (int i = 1; i + 1 < pts.Count; i++) tri.AddRange(new[] { 0, i, i + 1, 0, i + 1, i });
            Mesh(c, v, tri, col);
        }

        /// <summary>A band between two polylines of equal length (rings, wedges, thick lines).</summary>
        public static void Band(Ctx c, IList<Vector2> a, IList<Vector2> b, Color col, float z)
        {
            var v = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i < a.Count; i++)
            {
                v.Add(new Vector3(a[i].x, a[i].y, z)); v.Add(new Vector3(b[i].x, b[i].y, z));
                if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3, k, k + 1, k + 2, k + 1, k + 3, k + 2 }); }
            }
            Mesh(c, v, tri, col);
        }

        /// <summary>A straight thick line.</summary>
        public static void Line(Ctx c, Vector2 a, Vector2 b, float w, Color col, float z)
        {
            Vector2 d = (b - a).normalized, n = new Vector2(-d.y, d.x) * (w * 0.5f);
            Poly(c, new[] { a - n, a + n, b + n, b - n }, col, z);
        }

        public static void Disc(Ctx c, Vector2 ctr, float r, Color col, float z, int seg = 24)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; pts.Add(ctr + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r); }
            Poly(c, pts, col, z);
        }

        static void Mesh(Ctx c, List<Vector3> v, List<int> tri, Color col)
        {
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var g = new GameObject("poly"); g.layer = Layer; g.transform.SetParent(c.root, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var mat = FlatMat(col);
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            c.junk.Add(m); c.junk.Add(mat); c.junk.Add(g);
        }

        /// <summary>Renders a custom layout: draw() places shapes in panel units (x 0..aspect, y 0..1).</summary>
        public static Texture2D Render(int w, int h, Color bg, Action<Ctx> draw)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font == null || Flat() == null) return null;
            float aspect = w / (float)h;
            var c = new Ctx();
            var rootGo = new GameObject("xenozooCanvasStage");
            rootGo.transform.position = Stage;
            c.root = rootGo.transform;
            RenderTexture rt = null;
            try
            {
                font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;-?()'/>", 64, FontStyle.Normal);
                font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 64, FontStyle.Bold);
                Rect(c, 0f, 0f, aspect, 1f, bg, 1f);
                draw(c);
                var camGo = new GameObject("xenozooCanvasCam");
                camGo.transform.position = Stage + new Vector3(aspect * 0.5f, 0.5f, -5f);
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true; cam.orthographicSize = 0.5f; cam.aspect = aspect;
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg; cam.cullingMask = 1 << Layer;
                cam.allowHDR = false; cam.allowMSAA = true;
                c.junk.Add(camGo);
                rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
                cam.targetTexture = rt;
                Flush(c);
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, true) { name = "xenozoo_canvas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                tex.ReadPixels(new UnityEngine.Rect(0, 0, w, h), 0, 0);
                tex.Apply(true);
                RenderTexture.active = prev;
                cam.targetTexture = null;
                try { tex.Compress(true); } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooSigns:332", swallowedEx); }
                tex.Apply(false, true);
                return tex;
            }
            catch (Exception e) { XenoLog.Warn("Xenozoo canvas paint failed: " + e.Message); return null; }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                foreach (var o in c.junk) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        public static Texture2D Paint(ZooPanelContent p)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font == null || Flat() == null) return null;
            var c = new Ctx();
            var rootGo = new GameObject("xenozooPanelStage");
            rootGo.transform.position = Stage;
            c.root = rootGo.transform;
            RenderTexture rt = null;
            try
            {
                font.RequestCharactersInTexture(p.title + p.kicker + p.subtitle + p.notes + p.badge + p.footer + p.pipLabel + "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;-?()'/", 64, FontStyle.Normal);
                font.RequestCharactersInTexture(p.title + p.subtitle + "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz", 64, FontStyle.Bold);
                font.RequestCharactersInTexture(p.subtitle + p.notes, 64, FontStyle.Italic);

                Color bg = p.greyed ? new Color(0.16f, 0.16f, 0.17f) : new Color(0.085f, 0.11f, 0.12f);
                Color acc = p.greyed ? new Color(0.35f, 0.35f, 0.36f) : p.accent;
                Color ink = p.greyed ? new Color(0.7f, 0.7f, 0.7f) : Color.white, soft = new Color(0.78f, 0.84f, 0.82f), label = Color.Lerp(acc, Color.white, 0.55f);

                Rect(c, 0f, 0f, PW, 1f, bg, 1f);
                // header band with a thin bright rule under it
                Rect(c, 0f, 0.835f, PW, 0.165f, acc, 0.9f);
                Rect(c, 0f, 0.828f, PW, 0.008f, Color.Lerp(acc, Color.white, 0.6f), 0.85f);
                Text(c, p.kicker.ToUpperInvariant(), PW - 0.05f, 0.982f, 0.028f, Shade(Color.white, 0.92f), 0.8f, true);
                Text(c, "<b>" + p.title + "</b>", 0.05f, 0.975f, 0.078f, ink, 1.0f, false, FontStyle.Normal, 1);
                Text(c, "<i>" + p.subtitle + "</i>", 0.05f, 0.885f, 0.04f, Shade(Color.white, 0.88f), 1.3f, false, FontStyle.Normal, 1);

                // portrait in a frame
                Rect(c, 0.04f, 0.3f, 0.52f, 0.5f, Shade(acc, 0.6f), 0.8f);
                Rect(c, 0.05f, 0.31f, 0.5f, 0.48f, new Color(0.18f, 0.22f, 0.22f), 0.7f);
                if (p.portrait != null)
                {
                    float ar = p.portrait.width / Mathf.Max(1f, (float)p.portrait.height);
                    float w = 0.48f, h = 0.46f;
                    if (ar > w / h) h = w / ar; else w = h * ar;
                    Rect(c, 0.3f - w * 0.5f, 0.55f - h * 0.5f, w, h, Color.white, 0.6f, p.portrait);
                }
                else if (p.bigQuestion) Text(c, "<b>?</b>", 0.22f, 0.74f, 0.36f, Shade(label, 0.7f), 0.3f);

                // facts
                float y = 0.79f;
                foreach (var kv in p.facts)
                {
                    Text(c, kv.Key.ToUpperInvariant(), 0.62f, y, 0.026f, label, 0.9f);
                    float used = Text(c, kv.Value, 0.62f, y - 0.03f, 0.036f, ink, 0.93f, false, FontStyle.Normal, 2);
                    y -= 0.034f + Mathf.Max(0.036f, used) + 0.012f;
                    if (y < 0.3f) break;
                }

                // research pips
                if (p.pips >= 0)
                {
                    Text(c, ("Zoo research  " + p.pipLabel).ToUpperInvariant(), 0.05f, 0.285f, 0.024f, label, 0.9f);
                    for (int i = 0; i < p.pipMax; i++)
                    {
                        Rect(c, 0.05f + i * 0.072f, 0.225f, 0.06f, 0.026f, Shade(acc, 0.45f), 0.6f);
                        if (i < p.pips) Rect(c, 0.055f + i * 0.072f, 0.23f, 0.05f, 0.016f, Color.Lerp(acc, Color.white, 0.35f), 0.55f);
                    }
                }
                // a badge (danger, night house...)
                if (!string.IsNullOrEmpty(p.badge))
                {
                    Rect(c, PW - 0.52f, 0.225f, 0.47f, 0.06f, p.badgeColor, 0.6f);
                    Text(c, "<b>" + p.badge.ToUpperInvariant() + "</b>", PW - 0.285f - 0.22f, 0.275f, 0.03f, Color.white, 0.44f);
                }
                // notes
                Rect(c, 0.04f, 0.035f, PW - 0.08f, 0.165f, new Color(1f, 1f, 1f, 0.06f), 0.7f);
                Rect(c, 0.04f, 0.035f, 0.008f, 0.165f, acc, 0.65f);
                if (!string.IsNullOrEmpty(p.notesLabel)) Text(c, p.notesLabel.ToUpperInvariant(), 0.07f, 0.19f, 0.022f, label, 1.4f);
                Text(c, p.notes, 0.07f, string.IsNullOrEmpty(p.notesLabel) ? 0.185f : 0.16f, 0.03f, soft, PW - 0.15f, false, FontStyle.Normal, string.IsNullOrEmpty(p.notesLabel) ? 4 : 3);
                if (!string.IsNullOrEmpty(p.footer)) Text(c, p.footer, PW - 0.05f, 0.026f, 0.018f, Shade(soft, 0.7f), 1.2f, true);

                // render
                var camGo = new GameObject("xenozooPanelCam");
                camGo.transform.position = Stage + new Vector3(PW * 0.5f, 0.5f, -5f);
                camGo.transform.rotation = Quaternion.identity;
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false; cam.orthographic = true; cam.orthographicSize = 0.5f; cam.aspect = PW;
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 20f;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = bg; cam.cullingMask = 1 << Layer;
                cam.allowHDR = false; cam.allowMSAA = true;
                c.junk.Add(camGo);
                rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
                cam.targetTexture = rt;
                Flush(c);
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, true) { name = "xenozoo_panel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                tex.ReadPixels(new UnityEngine.Rect(0, 0, W, H), 0, 0);
                tex.Apply(true);
                RenderTexture.active = prev;
                cam.targetTexture = null;
                try { tex.Compress(true); } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooSigns:438", swallowedEx); }
                tex.Apply(false, true);
                return tex;
            }
            catch (Exception e) { XenoLog.Warn("Xenozoo panel paint failed: " + e.Message); return null; }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                foreach (var o in c.junk) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }
    }

    /// <summary>
    /// The info displays at each enclosure: an outdoor kiosk (stone plinth, timber frame, a little copper roof and a
    /// back-lit panel) or, indoors, a slim lectern; and beside the outdoor ones a hologram pedestal where a miniature of the
    /// species turns slowly, playing its idle animation. Panels show what the Field Guide knows, plus keeper's notes that
    /// zoo research unlocks.
    /// </summary>
    public class ZooSigns
    {
        readonly ZooBuilder B;
        readonly ZooFacility fac;
        readonly Dictionary<string, KeyValuePair<string, Texture2D>> painted = new Dictionary<string, KeyValuePair<string, Texture2D>>();
        readonly Dictionary<Texture2D, Material> mats = new Dictionary<Texture2D, Material>();
        public Func<Vector2, float, bool> blocked;     // ZooGrounds.Blocked, to keep the hologram pedestals off paths and out of pens

        public ZooSigns(ZooBuilder b, ZooFacility fac) { B = b; this.fac = fac; }

        public void Forget()
        {
            foreach (var kv in painted.Values) if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            foreach (var m in mats.Values) if (m != null) UnityEngine.Object.Destroy(m);
            painted.Clear(); mats.Clear();
        }

        // ------------------------------------------------------------------ content

        public static Color Accent(ZooEnclosureDef e)
        {
            Color c;
            if (!string.IsNullOrEmpty(e.colour) && (ColorUtility.TryParseHtmlString(e.colour.StartsWith("#") ? e.colour : "#" + e.colour, out c) || TryRgb(e.colour, out c))) return c;
            if (e.Pool || e.Island) return new Color(0.16f, 0.45f, 0.62f);
            if (e.Petting) return new Color(0.72f, 0.42f, 0.12f);
            if (e.Kopje) return new Color(0.62f, 0.38f, 0.2f);
            switch (e.kind)
            {
                case ZooKind.Cage: return new Color(0.55f, 0.3f, 0.18f);
                case ZooKind.HighSecurity: return new Color(0.62f, 0.12f, 0.1f);
                case ZooKind.Aviary: return new Color(0.2f, 0.42f, 0.6f);
                case ZooKind.Tank: case ZooKind.SeaPen: return new Color(0.1f, 0.38f, 0.55f);
                case ZooKind.Vivarium: return new Color(0.5f, 0.45f, 0.12f);
                case ZooKind.Megafauna: return new Color(0.45f, 0.32f, 0.2f);
                case ZooKind.Dome: return new Color(0.58f, 0.46f, 0.2f);
                case ZooKind.Nocturnal: return new Color(0.25f, 0.24f, 0.5f);
                default: return new Color(0.22f, 0.45f, 0.26f);
            }
        }

        static bool TryRgb(string s, out Color c)
        {
            c = Color.white;
            var p = s.Split(','); if (p.Length < 3) return false;
            float r, g, b;
            if (!float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r)
                || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out g)
                || !float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out b)) return false;
            c = new Color(r, g, b); return true;
        }

        static string HabitatText(LifeformDef d)
        {
            switch (d.habitat)
            {
                case Habitat.Water: return "Surface waters";
                case Habitat.Underwater: return d.seafloor ? "Sea floor" : "Open water";
                case Habitat.Air: return "Drifts in the air";
                case Habitat.Flyer: return "Ground and air";
                default: return d.amphibious ? "Shore and shallows" : d.swims ? "Land and water" : "Ground";
            }
        }

        static string Body(LifeformDef d)
        {
            string b = d.celestialBody != null ? d.celestialBody.displayName.LocalizeRemoveGender() : d.body;
            if (d.biomes != null && d.biomes.Length > 0)
                b += " - " + string.Join(", ", d.biomes.Take(2).Select(x => x.Replace('_', ' ')).ToArray()) + (d.biomes.Length > 2 ? "..." : "");
            return b;
        }

        static string Diet(LifeformDef d)
        {
            if (d.diet == null || d.diet.Length == 0) return d.sessile ? "Filters or absorbs nutrients" : "Not recorded";
            var names = d.diet.Select(n => { LifeformDef x; return XenoDatabase.Lifeforms.TryGetValue(n, out x) ? x.displayName : n; }).Distinct().Take(4).ToArray();
            return string.Join(", ", names) + (d.diet.Length > 4 ? "..." : "");
        }

        static string Lineage(LifeformDef d)
        {
            var scen = XenoScenario.Instance; var c = d.parentClade;
            if (scen == null || c == null) return null;
            var parts = new List<string>();
            int guard = 0;
            while (c != null && guard++ < 8)
            {
                if (scen.CladeState(c) == RevealState.Revealed) parts.Insert(0, c.displayName);
                CladeDef up = null;
                if (!string.IsNullOrEmpty(c.parent)) XenoDatabase.Clades.TryGetValue(c.parent, out up);
                c = up;
            }
            if (parts.Count == 0) return "Unresolved - find more relatives";
            return string.Join(" > ", parts.Skip(Math.Max(0, parts.Count - 3)).ToArray());
        }

        static string Trim(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length <= n) return s;
            int cut = s.LastIndexOf(' ', n - 3);
            return s.Substring(0, cut > n / 2 ? cut : n - 3) + "...";
        }

        public ZooPanelContent Content(ZooEnclosureDef e)
        {
            var scen = ZooScenario.Instance; var f = ZooDefs.Facility;
            var p = new ZooPanelContent { accent = Accent(e) };
            p.kicker = (string.IsNullOrEmpty(e.wing) ? e.KindName : e.wing) + "  -  " + e.displayName;
            bool open = scen.Unlocked(e);
            var sp = open ? scen.SpeciesIn(e.id) : null;
            if (!open)
            {
                p.greyed = true; p.bigQuestion = true;
                p.title = e.displayName; p.subtitle = "Under construction";
                p.facts.Add(new KeyValuePair<string, string>("Opens", "Facility level " + Math.Max(e.level, e.kind == ZooKind.SeaPen ? f.tunnelLevel : 1)));
                p.facts.Add(new KeyValuePair<string, string>("Enclosure", e.KindName));
                p.notes = ZooUI.AcceptsText(e);
                return p;
            }
            if (sp == null)
            {
                p.bigQuestion = true;
                p.title = e.displayName; p.subtitle = e.KindName + " - awaiting a specimen";
                p.facts.Add(new KeyValuePair<string, string>("Takes", "Animals up to " + e.maxSize.ToString("F1") + " m"));
                p.facts.Add(new KeyValuePair<string, string>("Room for", e.capacity + (e.capacity == 1 ? " animal" : " animals")));
                if (e.kind == ZooKind.Nocturnal) p.facts.Add(new KeyValuePair<string, string>("Lighting", "Day and night reversed"));
                p.notesLabel = "Wanted";
                p.notes = ZooUI.AcceptsText(e) + " Bring a live specimen in a CO-Z container and transfer it to the Xenozoo.";
                return p;
            }
            var adult = sp.adultDef ?? sp;
            int tier = ZooScenario.Tier(sp), count = scen.In(e.id).Count();
            int born; scen.Born.TryGetValue(adult.name, out born);
            var info = ZooDefs.Info(adult);
            p.title = sp.displayName + (string.IsNullOrEmpty(sp.lifeStage) ? "" : " (" + sp.lifeStage + ")");
            p.subtitle = string.IsNullOrEmpty(sp.scientificName) ? (sp.celestialBody != null ? sp.celestialBody.displayName.LocalizeRemoveGender() : sp.body) : sp.scientificName;
            p.portrait = sp.portraitTex ?? sp.silhouetteTex;
            p.bigQuestion = p.portrait == null;
            p.facts.Add(new KeyValuePair<string, string>("Homeworld", Body(sp)));
            p.facts.Add(new KeyValuePair<string, string>("Habitat", HabitatText(sp) + " - " + sp.size.ToString("0.0#") + " m"));
            p.facts.Add(new KeyValuePair<string, string>("Diet", tier >= 1 ? Diet(sp) : "Study to reveal"));
            p.facts.Add(new KeyValuePair<string, string>("Social life", tier >= 1 ? (sp.maxGroup <= 1 ? "Solitary" : "Groups of " + sp.minGroup + "-" + sp.maxGroup) + (sp.activeTime == ActivityTime.Any ? "" : ", active by " + (sp.activeTime == ActivityTime.Night ? "night" : "day")) : "Study to reveal"));
            p.facts.Add(new KeyValuePair<string, string>("Temperament", tier >= 2 ? sp.temperament.ToString() + (ZooDefs.IsPredator(sp) ? ", a predator" : "") : "Study to reveal"));
            string lin = Lineage(sp); if (lin != null) p.facts.Add(new KeyValuePair<string, string>("Lineage", lin));
            p.facts.Add(new KeyValuePair<string, string>("In residence", count + (born > 0 ? "  (" + born + " born here)" : "")));
            p.pips = tier; p.pipMax = ZooScenario.MaxTier; p.pipLabel = ZooScenario.TierNames[tier];
            string note = tier >= 3 ? info.lifeHistory : tier >= 2 ? info.behaviour : tier >= 1 ? info.husbandry : null;
            if (!string.IsNullOrEmpty(note)) { p.notesLabel = "Keeper's notes"; p.notes = Trim(note, 330); }
            else { p.notesLabel = tier == 0 ? "From the Field Guide" : ""; p.notes = Trim(sp.description, 330); }
            if (ZooDefs.Dangerous(sp)) { p.badge = "Dangerous - keep back"; p.badgeColor = new Color(0.72f, 0.13f, 0.09f); }
            else if (e.kind == ZooKind.Nocturnal) { p.badge = "Night House: lights reversed"; p.badgeColor = new Color(0.22f, 0.2f, 0.48f); }
            else if (e.Petting) { p.badge = "Gentle: wash your hands"; p.badgeColor = new Color(0.25f, 0.5f, 0.25f); }
            p.footer = "Kerbin Xenobiological Park";
            return p;
        }

        Material PanelMat(Texture2D tex)
        {
            Material m;
            if (mats.TryGetValue(tex, out m) && m != null) return m;
            Shader sh = Shader.Find("KSP/Unlit") ?? Shader.Find("Unlit/Texture") ?? Shader.Find("KSP/Emissive/Diffuse");
            m = new Material(sh) { mainTexture = tex };
            m.color = new Color(0.92f, 0.92f, 0.92f);
            if (m.HasProperty("_Color")) m.SetColor("_Color", m.color);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.white);
            return mats[tex] = m;
        }

        Texture2D PanelFor(ZooEnclosureDef e)
        {
            var content = Content(e);
            string key = content.Key();
            KeyValuePair<string, Texture2D> old;
            if (painted.TryGetValue(e.id, out old) && old.Key == key && old.Value != null) return old.Value;
            var tex = ZooPanelPainter.Paint(content);
            if (old.Value != null) { Material m; if (mats.TryGetValue(old.Value, out m)) { UnityEngine.Object.Destroy(m); mats.Remove(old.Value); } UnityEngine.Object.Destroy(old.Value); }
            painted[e.id] = new KeyValuePair<string, Texture2D>(key, tex);
            return tex;
        }

        // ------------------------------------------------------------------ structures

        /// <summary>One enclosure's display at (x, z) facing yaw (0 = the panel looks toward -z).</summary>
        public void Build(Transform signs, Transform holos, ZooEnclosureDef e, float x, float z, float yaw, bool indoor)
        {
            var g = B.Group("sign_" + e.id, signs);
            g.transform.localPosition = B.P(x, 0f, z);
            g.transform.localRotation = Quaternion.Euler(0f, yaw * B.sx, 0f);
            Texture2D tex = PanelFor(e);
            Material face = tex != null ? PanelMat(tex) : ZooMat.Solid(new Color(0.2f, 0.25f, 0.25f));
            Color acc = Accent(e);
            if (indoor) Lectern(g.transform, face, acc);
            else
            {
                Kiosk(g.transform, face, acc);
                var sp = ZooScenario.Instance.Unlocked(e) ? ZooScenario.Instance.SpeciesIn(e.id) : null;
                if (sp != null && ZooDefs.Facility.holograms) Hologram(holos, e, sp, x, z, yaw, acc);
            }
        }

        static GameObject Prim(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Vector3? euler = null)
        {
            var g = GameObject.CreatePrimitive(t);
            UnityEngine.Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            if (euler.HasValue) g.transform.localRotation = Quaternion.Euler(euler.Value);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        const float Tilt = 12f;

        /// <summary>The back-lit panel: a quad (front = -z) on a dark board, tilted back.</summary>
        void Panel(Transform t, Vector3 centre, float w, float tilt, Material face, Material board)
        {
            float h = w / 1.6f;
            var holder = new GameObject("panel"); holder.transform.SetParent(t, false);
            holder.transform.localPosition = centre; holder.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            Prim(holder.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.035f), new Vector3(w + 0.1f, h + 0.1f, 0.06f), board);
            Prim(holder.transform, PrimitiveType.Quad, new Vector3(0f, 0f, -0.002f), new Vector3(w, h, 1f), face).name = "panelFace";
        }

        /// <summary>A kiosk with any face (the map boards), scaled.</summary>
        public void Board(Transform parent, float x, float z, float yaw, Material face, Color acc, float scale)
        {
            var g = B.Group("board", parent);
            g.transform.localPosition = B.P(x, 0f, z);
            g.transform.localRotation = Quaternion.Euler(0f, yaw * B.sx, 0f);
            g.transform.localScale = Vector3.one * scale;
            Kiosk(g.transform, face, acc);
        }

        public Material FaceFor(Texture2D tex) { return tex != null ? PanelMat(tex) : ZooMat.Solid(new Color(0.2f, 0.25f, 0.25f)); }

        void Kiosk(Transform t, Material face, Color acc)
        {
            var f = ZooDefs.Facility;
            GameObject model = !string.IsNullOrEmpty(f.propKiosk) && GameDatabase.Instance != null ? GameDatabase.Instance.GetModelPrefab(f.propKiosk) : null;
            if (model != null)
            {
                var go = UnityEngine.Object.Instantiate(model);
                go.SetActive(true);
                go.transform.SetParent(t, false);
                go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
                foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
                // the model marks where the panel goes with an empty named panelAnchor; the panel itself is made here so
                // its text can never come out mirrored
                Transform anchor = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "panelAnchor");
                Vector3 c0 = anchor != null ? t.InverseTransformPoint(anchor.position) : new Vector3(0f, 1.45f, 0f);
                Panel(t, c0, 1.6f, Tilt, face, ZooMat.Solid(new Color(0.12f, 0.1f, 0.08f)));
                return;
            }
            // procedural kiosk: stone plinth, two timber posts, the panel, a copper roof, an accent light strip
            Material stone = ZooMat.Solid(new Color(0.62f, 0.6f, 0.55f)), wood = ZooMat.Solid(new Color(0.36f, 0.25f, 0.16f)), copper = ZooMat.Solid(new Color(0.26f, 0.48f, 0.42f));
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.3f, 0.05f), new Vector3(2.0f, 0.6f, 0.55f), stone);
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.62f, 0.05f), new Vector3(2.1f, 0.06f, 0.62f), ZooMat.Solid(new Color(0.75f, 0.73f, 0.68f)));
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.42f, -0.23f), new Vector3(1.7f, 0.05f, 0.02f), ZooMat.Glow(acc));
            foreach (float x in new[] { -0.92f, 0.92f })
            {
                Prim(t, PrimitiveType.Cube, new Vector3(x, 1.5f, 0.12f), new Vector3(0.14f, 1.8f, 0.14f), wood);
                Prim(t, PrimitiveType.Cube, new Vector3(x, 2.42f, 0.12f), new Vector3(0.2f, 0.06f, 0.2f), wood);
            }
            Panel(t, new Vector3(0f, 1.5f, 0.06f), 1.6f, Tilt, face, ZooMat.Solid(new Color(0.12f, 0.1f, 0.08f)));
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 2.36f, 0.08f), new Vector3(1.98f, 0.12f, 0.12f), wood);     // lintel
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 2.3f, -0.07f), new Vector3(1.7f, 0.035f, 0.035f), ZooMat.Glow(ZooMat.Lamp));   // a lamp bar over the panel
            // a gabled roof
            foreach (float s in new[] { -1f, 1f })
                Prim(t, PrimitiveType.Cube, new Vector3(0f, 2.62f, 0.08f + s * 0.3f), new Vector3(2.3f, 0.06f, 0.72f), copper, new Vector3(s * 28f, 0f, 0f));
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 2.8f, 0.08f), new Vector3(2.34f, 0.07f, 0.07f), ZooMat.Solid(new Color(0.8f, 0.62f, 0.25f)));
        }

        void Lectern(Transform t, Material face, Color acc)
        {
            var steel = ZooMat.Solid(new Color(0.2f, 0.22f, 0.24f));
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0.1f), new Vector3(0.6f, 0.04f, 0.4f), steel);
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0.1f), new Vector3(0.08f, 1.0f, 0.08f), steel);
            Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.95f, 0.06f), new Vector3(0.94f, 0.02f, 0.02f), ZooMat.Glow(acc));
            Panel(t, new Vector3(0f, 1.1f, 0.1f), 0.9f, 35f, face, steel);
        }

        // ------------------------------------------------------------------ hologram pedestals

        void Hologram(Transform holos, ZooEnclosureDef e, LifeformDef sp, float x, float z, float yaw, Color acc)
        {
            ModelInfo info = sp.model ?? sp.variants.FirstOrDefault();
            if (info == null || string.IsNullOrEmpty(info.path) || GameDatabase.Instance == null) return;
            GameObject src = GameDatabase.Instance.GetModelPrefab(info.path);
            if (src == null) return;
            // beside the kiosk, on whichever side is free
            float r = yaw * Mathf.Deg2Rad;
            Vector2 right = new Vector2(Mathf.Cos(r), -Mathf.Sin(r));
            Vector2 spot = new Vector2(x, z) + right * 1.9f;
            if (blocked != null && blocked(spot, 0.3f)) { spot = new Vector2(x, z) - right * 1.9f; if (blocked(spot, 0.3f)) return; }
            var g = B.Group("holo_" + e.id, holos);
            g.transform.localPosition = B.P(spot.x, 0f, spot.y);
            g.transform.localRotation = Quaternion.Euler(0f, yaw * B.sx, 0f);
            var t = g.transform;
            // pedestal: dark column, lit ring, a faint light cone
            Prim(t, PrimitiveType.Cylinder, new Vector3(0f, 0.45f, 0f), new Vector3(0.75f, 0.45f, 0.75f), ZooMat.Solid(new Color(0.14f, 0.16f, 0.17f)));
            Prim(t, PrimitiveType.Cylinder, new Vector3(0f, 0.92f, 0f), new Vector3(0.82f, 0.025f, 0.82f), ZooMat.Glow(Color.Lerp(acc, Color.white, 0.4f)));
            Prim(t, PrimitiveType.Cylinder, new Vector3(0f, 0.95f, 0f), new Vector3(0.6f, 0.02f, 0.6f), ZooMat.Glow(new Color(0.55f, 0.95f, 1f)));
            Prim(t, PrimitiveType.Cylinder, new Vector3(0f, 1.6f, 0f), new Vector3(0.7f, 0.65f, 0.7f), ZooMat.Glass(new Color(0.5f, 0.9f, 1f, 0.08f)));
            // the miniature
            var spin = new GameObject("miniature"); spin.transform.SetParent(t, false); spin.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            var holder = new GameObject("fit"); holder.transform.SetParent(spin.transform, false);
            GameObject m = UnityEngine.Object.Instantiate(src);
            m.SetActive(true);
            m.transform.SetParent(holder.transform, false);
            m.transform.localPosition = info.positionOffset;
            m.transform.localRotation = Quaternion.Euler(info.rotationOffset);
            m.transform.localScale = Vector3.one * info.scale;
            foreach (Collider c in m.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
            foreach (Rigidbody rb in m.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.Destroy(rb);
            foreach (var mb in m.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.Destroy(mb);
            if (info.translucent > 0f) XenoTranslucency.Apply(m, Mathf.Clamp01(info.translucent));
            // fit inside a 1.1 m box standing on the pedestal
            var rends = m.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) { UnityEngine.Object.Destroy(g); return; }
            Bounds b = rends[0].bounds; foreach (var rr in rends) b.Encapsulate(rr.bounds);
            float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (big < 1e-3f) { UnityEngine.Object.Destroy(g); return; }
            float k = 1.1f / big;
            holder.transform.localScale = Vector3.one * k;
            Vector3 lc = spin.transform.InverseTransformPoint(b.center), lmin = spin.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y, b.center.z));
            holder.transform.localPosition = new Vector3(-lc.x * k, -lmin.y * k + 0.02f, -lc.z * k);
            var holo = spin.AddComponent<ZooHolo>();
            holo.anims = m.GetComponentsInChildren<Animation>(true);
            holo.clip = !string.IsNullOrEmpty(info.idleAnim) ? info.idleAnim : !string.IsNullOrEmpty(info.moveAnim) ? info.moveAnim : null;
            holo.renderers = rends;
            foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { smr.updateWhenOffscreen = false; var lb = smr.localBounds; lb.Expand(lb.size.magnitude * 0.5f); smr.localBounds = lb; }
        }
    }

    /// <summary>Turns a miniature slowly, bobs it, loops its idle animation, and hides it when no one is near.</summary>
    public class ZooHolo : MonoBehaviour
    {
        public Animation[] anims; public string clip; public Renderer[] renderers;
        float phase; bool shown = true; float check;
        void Start()
        {
            phase = UnityEngine.Random.value * 6f;
            if (anims != null)
                foreach (var a in anims)
                {
                    a.playAutomatically = false; a.cullingType = AnimationCullingType.BasedOnRenderers;
                    AnimationState st = !string.IsNullOrEmpty(clip) ? a[clip] : null;
                    if (st == null) foreach (AnimationState s in a) { st = s; break; }
                    if (st != null) { st.wrapMode = WrapMode.Loop; a.Play(st.name); }
                }
        }
        void Update()
        {
            transform.localRotation = Quaternion.Euler(0f, Time.time * 18f + phase * 57f, 0f);
            Vector3 p = transform.localPosition; p.y = 1.0f + Mathf.Sin(Time.time * 1.3f + phase) * 0.04f; transform.localPosition = p;
            check -= Time.deltaTime;
            if (check > 0f) return;
            check = 1f;
            Camera cam = HighLogic.LoadedSceneIsFlight && FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null ? FlightCamera.fetch.mainCamera : Camera.main;
            bool near = cam != null && (cam.transform.position - transform.position).sqrMagnitude < 220f * 220f;
            if (near == shown || renderers == null) return;
            shown = near;
            foreach (var r in renderers) if (r != null) r.enabled = near;
            if (anims != null) foreach (var a in anims) if (a != null) a.enabled = near;
        }
    }
}
