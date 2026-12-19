using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// The zoo's edges. The plateau used to be a concrete box with sheer sides. Now:
    ///  - its concrete is hidden: the top is lawn, the seaward face is coursed stone, the other faces sit under earth;
    ///  - earth slopes run down from the sides and the back to the real terrain (sampled through PQS), irregular in
    ///    width, planted with shrubs, boulders and palms, with a bushy hedge along the top. They have colliders, so a
    ///    kerbal can walk up them anywhere;
    ///  - an entrance ramp leads from the Guardian Gate down to the ground, between stone retaining walls with lantern
    ///    piers, under a welcome arch (the ramp is a bridge of style "ramp", so visitors and WalkY use it);
    ///  - boulders line the seawall's waterline.
    /// </summary>
    public partial class ZooGrounds
    {
        Bridge entrance;
        public Vector2? EntranceBottom { get { return entrance != null ? (Vector2?)entrance.b : null; } }
        const float BermSlopeDeg = 22f, RampSlopeDeg = 7f;

        /// <summary>Adds the entrance ramp as a bridge (before the walk graph and the rest are built).</summary>
        void PlanEntrance()
        {
            if (!f.entranceRamp || site == null || site.body == null) return;
            // the gate path: the straight path with an end on the back edge
            Seg gatePath = segs.Where(s => Mathf.Min(s.a.y, s.b.y) < -f.back + 3f).OrderBy(s => Mathf.Min(s.a.y, s.b.y)).FirstOrDefault();
            float x = gatePath != null ? (gatePath.a.y < gatePath.b.y ? gatePath.a.x : gatePath.b.x) : 0f;
            float w = gatePath != null ? gatePath.w : 7f;
            // how far down is the ground beyond the back edge? iterate the length to a gentle slope
            float L = 10f, drop = 0f;
            for (int i = 0; i < 4; i++)
            {
                drop = (float)site.TerrainY(x, -f.back - L);
                L = Mathf.Clamp(Mathf.Abs(drop) * 1.5f / Mathf.Tan(RampSlopeDeg * Mathf.Deg2Rad) + 4f, 8f, 120f);
            }
            drop = (float)site.TerrainY(x, -f.back - L);
            var def = new ZooBridgeDef { id = "entrance", displayName = "Entrance", style = "ramp", x0 = x, z0 = -f.back, x1 = x, z1 = -f.back - L, width = w, rise = drop };
            entrance = new Bridge { def = def, a = new Vector2(x, -f.back), b = new Vector2(x, -f.back - L) };
            entrance.len = L; entrance.dir = (entrance.b - entrance.a) / L; entrance.side = new Vector2(entrance.dir.y, -entrance.dir.x);
            bridges.Add(entrance);
            XenoLog.Info(string.Format("Xenozoo entrance ramp: {0:F0} m long, ground {1:F1} m below the plateau", L, -drop));
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        // ------------------------------------------------------------------ the plateau's own faces

        void Dress(Transform t)
        {
            // hide the concrete box (its collider stays: it is still the ground everyone stands on)
            foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
                if (c.name == "plateau") { var mr = c.GetComponent<MeshRenderer>(); if (mr != null) mr.enabled = false; }
            var g = B.Group("plateauDress", t).transform;
            float hw = f.halfWidth, depth = (float)Math.Max(40.0, site != null ? site.alt + 30.0 : 40.0);
            // lawn: the whole top, exactly on the collider's plane (everything else sits a few cm above it)
            Solid(g, "lawn", Strip(new Vector2(0f, -f.back), new Vector2(0f, f.front), hw * 2f, 0f, ZooTex.Tile("grass")), ZooTex.Mat("grass"));
            // the seawall: coursed stone, with the tunnel portal left open
            var stone = ZooTex.Mat("stone", new Color(0.86f, 0.84f, 0.8f));
            var spans = new List<Vector2>();
            float gap0 = f.portalX - 6f, gap1 = f.portalX + 6f;
            if (gap0 > -hw) spans.Add(new Vector2(-hw, gap0));
            if (gap1 < hw) spans.Add(new Vector2(gap1, hw));
            foreach (var sp in spans)
            {
                var top = new List<Vector3>(); var bot = new List<Vector3>();
                int n = Mathf.Max(2, Mathf.CeilToInt((sp.y - sp.x) / 10f));
                for (int i = 0; i <= n; i++) { float x = Mathf.Lerp(sp.x, sp.y, i / (float)n); top.Add(new Vector3(x, 0f, f.front + 0.02f)); bot.Add(new Vector3(x, -depth, f.front + 0.02f)); }
                Solid(g, "seawallFace", Wall(top, bot, ZooTex.Tile("stone")), stone);
            }
            Bar(g, "seawallCoping", new Vector3(-hw, 0.12f, f.front - 0.2f), new Vector3(hw, 0.12f, f.front - 0.2f), 0.55f, 0.24f, ZooMat.Solid(new Color(0.82f, 0.8f, 0.75f)));
            // the other three faces: stone too, in case a slope leaves a gap
            foreach (var face in new[] { new Vector4(-hw, -f.back, hw, -f.back), new Vector4(-hw, -f.back, -hw, f.front), new Vector4(hw, -f.back, hw, f.front) })
            {
                Vector2 a = new Vector2(face.x, face.y), b = new Vector2(face.z, face.w), o = (a.y == b.y) ? new Vector2(0f, -0.02f) : new Vector2(Mathf.Sign(a.x) * 0.02f, 0f);
                var top = new List<Vector3> { new Vector3(a.x + o.x, 0f, a.y + o.y), new Vector3(b.x + o.x, 0f, b.y + o.y) };
                var bot = new List<Vector3> { new Vector3(a.x + o.x, -depth, a.y + o.y), new Vector3(b.x + o.x, -depth, b.y + o.y) };
                Solid(g, "plateauFace", Wall(top, bot, ZooTex.Tile("stone")), stone);
            }
            Riprap(g);
        }

        /// <summary>Boulders along the foot of the seawall at the waterline.</summary>
        void Riprap(Transform g)
        {
            if (site == null) return;
            float sea = (float)site.SeaY;
            var seaPen = pens.FirstOrDefault(p => p.def.kind == ZooKind.SeaPen);
            var stoneMats = new[] { ZooMat.Solid(new Color(0.46f, 0.44f, 0.4f)), ZooMat.Solid(new Color(0.38f, 0.37f, 0.35f)), ZooMat.Solid(new Color(0.54f, 0.51f, 0.46f)) };
            for (float x = -f.halfWidth + 1f; x < f.halfWidth; x += 2.2f + (float)rng.NextDouble() * 1.5f)
            {
                if (Mathf.Abs(x - f.portalX) < 8f) continue;
                if (seaPen != null && Mathf.Abs(x - (float)seaPen.cx) < 10f) continue;
                if (streams.Any(s => s.def.falls && Mathf.Abs(s.pts[s.pts.Count - 1].x - x) < s.w)) continue;
                float sz = 1.4f + (float)rng.NextDouble() * 1.6f;
                var b = B.Sphere(g, "riprap", new Vector3(x, sea + ((float)rng.NextDouble() - 0.3f) * 0.8f, f.front + 0.8f + (float)rng.NextDouble() * 1.6f), sz, stoneMats[rng.Next(3)]);
                b.transform.localScale = new Vector3(sz * 1.3f, sz * 0.8f, sz);
                b.transform.localRotation = Quaternion.Euler((float)rng.NextDouble() * 30f, (float)rng.NextDouble() * 360f, 0f);
            }
        }

        // ------------------------------------------------------------------ slopes

        struct Edge { public Vector2 o, n; public bool skip; }

        List<Edge> Perimeter()
        {
            var l = new List<Edge>();
            float hw = f.halfWidth, step = 3f;
            Action<Vector2, Vector2> add = (o, n) => l.Add(new Edge { o = o, n = n });
            for (float z = f.front; z > -f.back + 0.01f; z -= step) add(new Vector2(-hw, z), new Vector2(-1f, 0f));
            for (int i = 0; i <= 6; i++) { float a = Mathf.Lerp(270f, 180f, i / 6f) * Mathf.Deg2Rad; add(new Vector2(-hw, -f.back), new Vector2(Mathf.Sin(a), Mathf.Cos(a))); }
            for (float x = -hw + step; x < hw - 0.01f; x += step) add(new Vector2(x, -f.back), new Vector2(0f, -1f));
            for (int i = 0; i <= 6; i++) { float a = Mathf.Lerp(180f, 90f, i / 6f) * Mathf.Deg2Rad; add(new Vector2(hw, -f.back), new Vector2(Mathf.Sin(a), Mathf.Cos(a))); }
            for (float z = -f.back + step; z <= f.front + 0.01f; z += step) add(new Vector2(hw, z), new Vector2(1f, 0f));
            // leave the ramp's corridor open (its retaining walls take over there)
            if (entrance != null)
            {
                float half = entrance.def.width * 0.5f + 0.36f;
                for (int i = 0; i < l.Count; i++)
                {
                    var e = l[i];
                    if (Mathf.Abs(e.o.y + f.back) < 0.1f && e.n.y < -0.99f && Mathf.Abs(e.o.x - entrance.a.x) < half) { e.skip = true; l[i] = e; }
                }
            }
            return l;
        }

        void Slopes(Transform t)
        {
            if (site == null || site.body == null || !f.slopes) return;
            var g = B.Group("slopes", t).transform;
            var edges = Perimeter();
            float tan = Mathf.Tan(BermSlopeDeg * Mathf.Deg2Rad), sea = (float)site.SeaY;
            // how wide each slope must be to reach the ground at about 22 degrees, then wobble and smooth it
            var width = new float[edges.Count]; var outer = new float[edges.Count];
            for (int i = 0; i < edges.Count; i++)
            {
                float w = 6f;
                for (int k = 0; k < 3; k++)
                {
                    Vector2 p = edges[i].o + edges[i].n * w;
                    float ty = Mathf.Max((float)site.TerrainY(p.x, p.y), sea - 1.5f);
                    w = Mathf.Clamp(Mathf.Abs(ty) / tan + 1.5f, 3f, 45f);
                }
                width[i] = w * (0.85f + 0.35f * Mathf.PerlinNoise(i * 0.17f, 3.1f));
            }
            var smooth = new float[edges.Count];
            for (int i = 0; i < edges.Count; i++)
            {
                float s = 0f; int n = 0;
                for (int k = -3; k <= 3; k++) { int j = i + k; if (j < 0 || j >= edges.Count) continue; s += width[j]; n++; }
                smooth[i] = s / n;
            }
            for (int i = 0; i < edges.Count; i++)
            {
                Vector2 p = edges[i].o + edges[i].n * smooth[i];
                outer[i] = Mathf.Max((float)site.TerrainY(p.x, p.y), sea - 1.5f) - 0.4f;   // sink into the ground a little
            }
            const int R = 7;
            Func<int, int, Vector3> V = (i, r) =>
            {
                float u = r / (float)(R - 1);
                Vector2 p = edges[i].o + edges[i].n * (smooth[i] * u);
                // shoulder: flat at the top, steepest in the middle, easing into the ground
                return new Vector3(p.x, outer[i] * Ease(u), p.y);
            };
            // one mesh per unbroken run of the perimeter
            var grass = ZooTex.Mat("grass");
            int start = 0;
            while (start < edges.Count)
            {
                while (start < edges.Count && edges[start].skip) start++;
                int end = start;
                while (end < edges.Count && !edges[end].skip) end++;
                if (end - start >= 2)
                {
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
                    for (int i = start; i < end; i++)
                        for (int r = 0; r < R; r++)
                        {
                            Vector3 q = V(i, r);
                            v.Add(B.P(q)); uv.Add(new Vector2(q.x, q.z) / ZooTex.Tile("grass") + new Vector2(0f, q.y * 0.2f));
                            if (i > start && r > 0)
                            {
                                int a = v.Count - 1, b = a - 1, c = a - R, d = c - 1;
                                tri.AddRange(new[] { d, b, c, c, b, a });
                            }
                        }
                    var mesh = ZooBuilder.UpFacing("zooSlope", v, tri, uv);
                    B.MeshObject(g, "slope", mesh, grass, true, false);
                    // end caps where a run stops at the seawall line or at the ramp
                    foreach (int i in new[] { start, end - 1 }) Cap(g, i, edges, smooth, outer, R, V);
                }
                start = end;
            }
            // planting on the slopes: shrubs, boulders, palms; and a hedge along the top
            var boulder = new[] { ZooMat.Solid(new Color(0.5f, 0.48f, 0.43f)), ZooMat.Solid(new Color(0.43f, 0.41f, 0.37f)) };
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].skip || rng.NextDouble() < 0.45) continue;
                float u = 0.2f + (float)rng.NextDouble() * 0.65f;
                Vector2 p = edges[i].o + edges[i].n * (smooth[i] * u);
                if (entrance != null && OnBridge(p, 2f)) continue;
                float y = outer[i] * Ease(u) + 0.1f;
                if (y < sea + 0.4f) continue;                                    // not in the sea
                double roll = rng.NextDouble();
                if (roll < 0.35) Tree(g, p.x, p.y, 2, y - 0.1f);
                else if (roll < 0.6)
                {
                    float sz = 0.9f + (float)rng.NextDouble() * 1.4f;
                    var b = B.Sphere(g, "slopeBoulder", new Vector3(p.x, y, p.y), sz, boulder[rng.Next(2)]);
                    b.transform.localScale = new Vector3(sz * 1.3f, sz * 0.6f, sz);
                }
                else if (roll < 0.8 && u > 0.45f) Tree(g, p.x, p.y, 0, y - 0.1f);
                else Tree(g, p.x, p.y, 1, y - 0.1f);
            }
            Hedge(g, edges);
        }

        void Cap(Transform g, int i, List<Edge> edges, float[] smooth, float[] outer, int R, Func<int, int, Vector3> V)
        {
            // a vertical face closing the slope's cross-section down to its lowest point
            var top = new List<Vector3>(); var bot = new List<Vector3>();
            float low = Mathf.Min(outer[i], 0f) - 1f;
            for (int r = 0; r < R; r++) { Vector3 q = V(i, r); top.Add(q); bot.Add(new Vector3(q.x, low, q.z)); }
            Solid(g, "slopeCap", Wall(top, bot, 3f), ZooTex.Mat("grass", new Color(0.75f, 0.7f, 0.6f)));
        }

        /// <summary>A loose, bushy hedge 1.3 m in from the edge, broken for paths, pens, buildings and the ramp.</summary>
        void Hedge(Transform g, List<Edge> edges)
        {
            Material[] leaf = { ZooMat.Solid(new Color(0.17f, 0.33f, 0.14f)), ZooMat.Solid(new Color(0.22f, 0.4f, 0.17f)), ZooMat.Solid(new Color(0.2f, 0.36f, 0.2f)) };
            Vector2 prev = new Vector2(1e6f, 1e6f);
            foreach (var e in edges)
            {
                if (e.skip) continue;
                for (float k = 0f; k < 3f; k += 1.5f)
                {
                    Vector2 along = new Vector2(-e.n.y, e.n.x);
                    Vector2 p = e.o - e.n * 1.3f + along * k;
                    if ((p - prev).sqrMagnitude < 1.2f) continue;
                    if (p.y > f.front - 2f || Blocked(p, 0.8f) || Mathf.Abs(p.x) > f.halfWidth - 0.6f || p.y < -f.back + 0.6f) continue;
                    if (entrance != null && OnBridge(p, 2.5f)) continue;
                    prev = p;
                    float s = 0.9f + (float)rng.NextDouble() * 0.5f;
                    B.Sphere(g, "hedge", new Vector3(p.x, 0.45f * s, p.y), 1.2f * s, leaf[rng.Next(3)]).transform.localScale = new Vector3(1.3f * s, 1.0f * s, 1.2f * s);
                }
            }
        }

        // ------------------------------------------------------------------ the entrance ramp

        void RampBridge(Transform g, Bridge br)
        {
            int n = Mathf.Max(8, Mathf.CeilToInt(br.len / 1.2f));
            float w = br.def.width;
            Deck(g, br, n, "flagstone", false);
            var stone = ZooTex.Mat("stone");
            Material parapet = ZooMat.Solid(new Color(0.64f, 0.61f, 0.55f)), coping = ZooMat.Solid(new Color(0.82f, 0.8f, 0.75f));
            foreach (float sg in new[] { -1f, 1f })
            {
                float o = sg * (w * 0.5f + 0.18f);
                // retaining wall from the deck down into the ground
                var top = Line(br, o, 0f, n);
                var bot = new List<Vector3>();
                foreach (var q in top) bot.Add(new Vector3(q.x, Mathf.Min(q.y, (float)site.TerrainY(q.x, q.z)) - 1.5f, q.z));
                Solid(g, "retainingWall", Wall(top, bot, ZooTex.Tile("stone")), stone);
                Solid(g, "retainingWallIn", Wall(Line(br, sg * w * 0.5f, 0f, n), Line(br, sg * w * 0.5f, -1.2f, n), ZooTex.Tile("stone")), stone);
                // parapet with coping, and lantern piers every ~10 m
                var pt = Line(br, o, 0.95f, n); var pb = Line(br, o, -0.1f, n);
                for (int i = 0; i < n; i++)
                {
                    Bar(g, "parapet", (pt[i] + pb[i]) * 0.5f, (pt[i + 1] + pb[i + 1]) * 0.5f, 0.36f, 1.05f, parapet, true);
                    Bar(g, "coping", pt[i] + Vector3.up * 0.05f, pt[i + 1] + Vector3.up * 0.05f, 0.48f, 0.1f, coping);
                }
                int piers = Mathf.Max(1, Mathf.RoundToInt(br.len / 10f));
                for (int k = 1; k < piers; k++)
                {
                    float tt = k / (float)piers; Vector2 p = br.a + br.dir * br.len * tt + br.side * o; float y = DeckY(br, tt);
                    B.Box(g, "pier", p.x, y + 0.75f, p.y, 0.6f, 1.5f, 0.6f, parapet, true);
                    B.Box(g, "pierCap", p.x, y + 1.55f, p.y, 0.75f, 0.1f, 0.75f, coping);
                    B.Box(g, "lantern", p.x, y + 1.85f, p.y, 0.28f, 0.42f, 0.28f, ZooMat.Glow(ZooMat.Lamp));
                    B.Box(g, "lanternCap", p.x, y + 2.1f, p.y, 0.38f, 0.08f, 0.38f, ZooMat.Solid(ZooMat.Dark));
                }
            }
            // a paved apron at the foot, and the welcome arch
            float yEnd = DeckY(br, 1f);
            Vector2 foot = br.b + br.dir * (w * 0.6f);
            Solid(g, "apron", Annulus(foot, 0f, w * 0.9f, 0f, 360f, yEnd + 0.03f, ZooTex.Tile("flagstone")), ZooTex.Mat("flagstone"));
            Solid(g, "apronBase", Annulus(foot, 0f, w * 0.9f + 0.6f, 0f, 360f, yEnd - 0.05f, ZooTex.Tile("gravel")), ZooTex.Mat("gravel"));
            WelcomeArch(g, br, yEnd);
        }

        void WelcomeArch(Transform g, Bridge br, float y)
        {
            float w = br.def.width;
            Material pier = ZooMat.Solid(new Color(0.66f, 0.63f, 0.57f)), cap = ZooMat.Solid(new Color(0.84f, 0.82f, 0.77f)), green = ZooMat.Solid(new Color(0.12f, 0.26f, 0.2f));
            Vector2 c = br.b - br.dir * 0.8f;
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector2 p = c + br.side * sg * (w * 0.5f + 0.7f);
                B.Box(g, "archPier", p.x, y + 2.0f, p.y, 1.0f, 4.0f, 1.0f, pier, true);
                B.Box(g, "archPierCap", p.x, y + 4.1f, p.y, 1.2f, 0.2f, 1.2f, cap);
                B.Box(g, "archLantern", p.x, y + 4.5f, p.y, 0.4f, 0.6f, 0.4f, ZooMat.Glow(ZooMat.Lamp));
                B.Box(g, "archLanternCap", p.x, y + 4.86f, p.y, 0.55f, 0.1f, 0.55f, ZooMat.Solid(ZooMat.Dark));
            }
            // the sign board across the top, painted on both faces
            Vector2 l = c - br.side * (w * 0.5f + 0.7f), r = c + br.side * (w * 0.5f + 0.7f);
            Bar(g, "archBeam", new Vector3(l.x, y + 3.55f, l.y), new Vector3(r.x, y + 3.55f, r.y), 0.3f, 1.15f, green);
            var front = ZooPanelPainter.Render(1024, 160, new Color(0.12f, 0.26f, 0.2f), cv =>
            {
                ZooPanelPainter.Rect(cv, 0.06f, 0.07f, 6.28f, 0.86f, new Color(0.16f, 0.32f, 0.25f), 0.9f);
                ZooPanelPainter.Text(cv, "<b>XENOZOO</b>", 0.3f, 0.86f, 0.62f, new Color(0.98f, 0.86f, 0.45f), 2.6f, false, FontStyle.Normal, 1);
                ZooPanelPainter.Text(cv, f.title, 6.1f, 0.78f, 0.24f, new Color(0.95f, 0.93f, 0.85f), 3.3f, true, FontStyle.Normal, 1);
                ZooPanelPainter.Text(cv, "Open daily  -  living worlds, up close", 6.1f, 0.44f, 0.2f, new Color(0.8f, 0.88f, 0.8f), 3.3f, true, FontStyle.Normal, 1);
            });
            var back = ZooPanelPainter.Render(1024, 160, new Color(0.12f, 0.26f, 0.2f), cv =>
            {
                ZooPanelPainter.Rect(cv, 0.06f, 0.07f, 6.28f, 0.86f, new Color(0.16f, 0.32f, 0.25f), 0.9f);
                ZooPanelPainter.Text(cv, "<b>Thank you for visiting!</b>", 0.4f, 0.74f, 0.42f, new Color(0.98f, 0.86f, 0.45f), 5.6f, false, FontStyle.Normal, 1);
            });
            if (front != null) postBatchTextures.Add(front);
            if (back != null) postBatchTextures.Add(back);
            Vector3 dirL = B.P(br.dir.x, 0f, br.dir.y).normalized;
            float bw = w + 0.3f;      // the board fits between its piers (w + 1.4 hid both ends of the text behind them)
            foreach (var face in new[] { new KeyValuePair<Texture2D, float>(front, 1f), new KeyValuePair<Texture2D, float>(back, -1f) })
            {
                if (face.Key == null) continue;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                UnityEngine.Object.Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(g, false);
                Vector2 at = c + br.dir * (face.Value * 0.17f);
                q.transform.localPosition = B.P(at.x, y + 3.55f, at.y);
                q.transform.localRotation = Quaternion.LookRotation(-dirL * face.Value, Vector3.up);   // the visible side faces along +/-dir
                q.transform.localScale = new Vector3(bw, bw / 6.4f, 1f);
                var m = new Material(Shader.Find("KSP/Unlit") ?? Shader.Find("Unlit/Texture")) { mainTexture = face.Key };
                m.color = new Color(0.92f, 0.92f, 0.92f);
                q.GetComponent<Renderer>().sharedMaterial = m;
            }
        }

        /// <summary>Textures made for the grounds (the arch sign); the facility destroys them on teardown.</summary>
        public readonly List<Texture2D> postBatchTextures = new List<Texture2D>();
    }
}
