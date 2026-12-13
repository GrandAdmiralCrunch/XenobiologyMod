using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// The zoo's grounds between the enclosures: textured paths with stone kerbs and grass verges, paved plazas
    /// at the junctions (with fountains), a lake and a stream that falls over the seawall, footbridges, and the
    /// furniture: lamp posts, benches, bins, palms and shade trees. Everything is in the site frame and is built before the
    /// facility's static batching, so it all costs a handful of draw calls.
    /// Props have no colliders (kerbals walk through benches and trees); bridges, rims and parapets do.
    /// </summary>
    public partial class ZooGrounds
    {
        readonly ZooBuilder B;
        readonly ZooFacilityDef f;
        readonly ZooSite site;
        readonly ICollection<ZooPen> pens;
        readonly Transform root;
        readonly System.Random rng = new System.Random(4242);   // fixed seed: the same zoo every load

        class Seg { public Vector2 a, b, dir, side; public float w, len, ext; public ZooPathDef def; }
        class Ring { public Vector2 hub; public float r, w; public ZooPathDef def; }
        class Plaza { public Vector2 c; public float r; public string feature = "", model = ""; }
        class Bridge { public ZooBridgeDef def; public Vector2 a, b, dir, side; public float len; }
        class Stream { public List<Vector2> pts = new List<Vector2>(); public float w; public ZooWaterDef def; }

        readonly List<Seg> segs = new List<Seg>();
        readonly List<Ring> rings = new List<Ring>();
        readonly List<Plaza> plazas = new List<Plaza>();
        readonly List<Bridge> bridges = new List<Bridge>();
        readonly List<ZooWaterDef> lakes = new List<ZooWaterDef>();
        readonly List<Stream> streams = new List<Stream>();
        readonly List<Vector3> placed = new List<Vector3>();     // props so far (x, z, radius) so they keep apart

        GameObject tplLamp, tplBench, tplBin;
        readonly List<GameObject> tplTrees = new List<GameObject>();
        Transform templates;

        public int lampCount, benchCount, treeCount;
        /// <summary>Benches (x, z, yaw) for visitors to sit on.</summary>
        public readonly List<Vector3> benchSpots = new List<Vector3>();
        /// <summary>Moving pieces (fountain jets, waterfalls): built after the static batch, which would freeze them.</summary>
        public readonly List<Action> postBatch = new List<Action>();

        public ZooGrounds(ZooBuilder b, ZooFacilityDef f, ZooSite site, ICollection<ZooPen> pens)
        {
            B = b; this.f = f; this.site = site; this.pens = pens; root = b.root;
        }

        // ================================================================== geometry queries (site frame, x/z)

        static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (a + ab * t - p).magnitude;
        }

        bool OnPath(Vector2 p, float grow, object except = null)
        {
            foreach (var s in segs)
            {
                if (s == except) continue;
                float t; Vector2 a = s.a - s.dir * s.ext, b = s.b + s.dir * s.ext;
                if (SegDist(p, a, b, out t) < s.w * 0.5f + grow) return true;
            }
            foreach (var r in rings)
                if (r != except && Mathf.Abs((p - r.hub).magnitude - r.r) < r.w * 0.5f + grow) return true;
            return false;
        }

        bool InPlaza(Vector2 p, float grow) { foreach (var z in plazas) if ((p - z.c).magnitude < z.r + grow) return true; return false; }

        bool OnBridge(Vector2 p, float grow)
        {
            foreach (var br in bridges) { float t; if (SegDist(p, br.a, br.b, out t) < br.def.width * 0.5f + 0.6f + grow) return true; }
            return false;
        }

        public bool InWater(Vector2 p, float grow)
        {
            foreach (var l in lakes) if ((p - new Vector2(l.x, l.z)).magnitude < l.radius + grow) return true;
            foreach (var s in streams)
                for (int i = 0; i + 1 < s.pts.Count; i++) { float t; if (SegDist(p, s.pts[i], s.pts[i + 1], out t) < s.w * 0.5f + grow) return true; }
            return false;
        }

        bool InPen(Vector2 p, float grow)
        {
            foreach (var pen in pens)
            {
                if (pen.def.kind == ZooKind.SeaPen) continue;
                if (pen.ContainsLocal(p.x, p.y, grow)) return true;
                var e = pen.def;
                if (e.Terrace && Mathf.Abs(p.x - e.x) < e.width * 0.5f + grow && p.y < e.z && p.y > e.z - e.length * 0.5f - e.moat - grow) return true;
            }
            return false;
        }

        bool InBuilding(Vector2 p, float grow)
        {
            foreach (var bd in f.buildings)
                if (Mathf.Abs(p.x - bd.x) < bd.width * 0.5f + grow && Mathf.Abs(p.y - bd.z) < bd.length * 0.5f + grow) return true;
            if (f.skyfari != null)
                foreach (var s in f.skyfari.stations.Concat(f.skyfari.towers)) if ((p - s).magnitude < 6f + grow) return true;
            return false;
        }

        bool OffSite(Vector2 p, float grow)
        {
            return Mathf.Abs(p.x) > f.halfWidth - grow || p.y < -f.back + grow || p.y > f.front - grow;
        }

        /// <summary>Is a spot taken by anything but grass? (props, trees, verges)</summary>
        public bool Blocked(Vector2 p, float grow, bool paths = true)
        {
            return OffSite(p, grow) || InPen(p, grow) || InBuilding(p, grow) || InWater(p, grow) || OnBridge(p, grow)
                || paths && (OnPath(p, grow) || InPlaza(p, grow));
        }

        bool Crowded(Vector2 p, float r)
        {
            foreach (var q in placed) if ((new Vector2(q.x, q.y) - p).magnitude < r + q.z) return true;
            return false;
        }

        void Claim(Vector2 p, float r) { placed.Add(new Vector3(p.x, p.y, r)); }

        /// <summary>Keeps furniture away from a spot (the info kiosks), before Build.</summary>
        public void Reserve(Vector2 p, float r) { Claim(p, r); }

        /// <summary>A tree for the enclosures (island palms and the like).</summary>
        public void PlantTree(Transform parent, float x, float z, int kind, float y0 = 0f) { Tree(parent, x, z, kind, y0); }

        // ================================================================== for visitors and signposts

        /// <summary>The footpath network as a graph: nodes at path ends and junctions (and round the rings), edges along
        /// paths and across bridges, each with the walk's width.</summary>
        public class WalkGraph
        {
            public readonly List<Vector2> nodes = new List<Vector2>();
            public readonly List<List<KeyValuePair<int, float>>> adj = new List<List<KeyValuePair<int, float>>>();
            public int Node(Vector2 p, float merge)
            {
                for (int i = 0; i < nodes.Count; i++) if ((nodes[i] - p).sqrMagnitude < merge * merge) return i;
                nodes.Add(p); adj.Add(new List<KeyValuePair<int, float>>()); return nodes.Count - 1;
            }
            public void Edge(int a, int b, float w)
            {
                if (a == b || adj[a].Any(e => e.Key == b)) return;
                adj[a].Add(new KeyValuePair<int, float>(b, w)); adj[b].Add(new KeyValuePair<int, float>(a, w));
            }
            public int Nearest(Vector2 p)
            {
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < nodes.Count; i++) { float d = (nodes[i] - p).sqrMagnitude; if (d < bd && adj[i].Count > 0) { bd = d; best = i; } }
                return best;
            }
        }

        public WalkGraph BuildWalkGraph()
        {
            var g = new WalkGraph();
            foreach (var s in segs)
            {
                var ts = new List<float> { 0f, 1f };
                foreach (var o in segs)
                {
                    if (o == s) continue;
                    Vector2 x; if (Cross(s, o, out x)) ts.Add(Vector2.Dot(x - s.a, s.dir) / s.len);
                    foreach (var end in new[] { o.a, o.b }) { float t; if (SegDist(end, s.a, s.b, out t) < s.w * 0.5f + 1.5f && t > 0.02f && t < 0.98f) ts.Add(t); }
                }
                foreach (var r in rings)
                {   // line-circle intersections
                    Vector2 m = s.a - r.hub; float bq = Vector2.Dot(m, s.dir), cq = m.sqrMagnitude - r.r * r.r, disc = bq * bq - cq;
                    if (disc < 0f) continue;
                    foreach (float u in new[] { -bq - Mathf.Sqrt(disc), -bq + Mathf.Sqrt(disc) }) if (u > -1.5f && u < s.len + 1.5f) ts.Add(Mathf.Clamp01(u / s.len));
                }
                foreach (var br in bridges)
                    foreach (var end in new[] { br.a, br.b }) { float t; if (SegDist(end, s.a, s.b, out t) < s.w * 0.5f + 2f) ts.Add(t); }
                ts.Sort();
                int prev = -1;
                foreach (float t in ts)
                {
                    int n = g.Node(s.a + (s.b - s.a) * t, 2.5f);
                    if (prev >= 0) g.Edge(prev, n, s.w);
                    prev = n;
                }
            }
            foreach (var r in rings)
            {
                var on = new List<int>();
                for (int i = 0; i < g.nodes.Count; i++) if (Mathf.Abs((g.nodes[i] - r.hub).magnitude - r.r) < r.w * 0.5f + 1.5f) on.Add(i);
                int n = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * r.r / 14f));
                for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2f / n; on.Add(g.Node(r.hub + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r.r, 2f)); }
                on = on.Distinct().OrderBy(i => Mathf.Atan2(g.nodes[i].x - r.hub.x, g.nodes[i].y - r.hub.y)).ToList();
                for (int i = 0; i < on.Count; i++) g.Edge(on[i], on[(i + 1) % on.Count], r.w);
            }
            foreach (var br in bridges) g.Edge(g.Node(br.a, 3.5f), g.Node(br.b, 3.5f), br.def.width);
            return g;
        }

        /// <summary>Height of the walking surface at a point (bridge decks; 0 elsewhere).</summary>
        public float WalkY(Vector2 p)
        {
            foreach (var br in bridges)
            {
                float t; if (SegDist(p, br.a, br.b, out t) < br.def.width * 0.5f + 0.3f && t > 0f && t < 1f) return DeckY(br, t);
            }
            return 0f;
        }

        /// <summary>Junction plazas without a centrepiece (for fingerposts), and every plaza's centre.</summary>
        /// <summary>Plazas, largest first (for the night lights).</summary>
        public IEnumerable<Vector3> PlazasBySize() { return plazas.OrderByDescending(z => z.r + (string.IsNullOrEmpty(z.feature) ? 0f : 10f)).Select(z => new Vector3(z.c.x, z.c.y, z.r)); }

        public IEnumerable<Vector2> PlainPlazas() { return plazas.Where(z => string.IsNullOrEmpty(z.feature)).Select(z => z.c); }

        /// <summary>For the site maps: straight paths (a, b, width), rings (hub, r, width), lakes, streams, bridges.</summary>
        public IEnumerable<Vector4> MapSegments() { return segs.Select(s => new Vector4(s.a.x, s.a.y, s.b.x, s.b.y)); }
        public IEnumerable<float> MapSegmentWidths() { return segs.Select(s => s.w); }
        public IEnumerable<Vector4> MapRings() { return rings.Select(r => new Vector4(r.hub.x, r.hub.y, r.r, r.w)); }
        public IEnumerable<ZooWaterDef> MapLakes() { return lakes; }
        public IEnumerable<List<Vector2>> MapStreams() { return streams.Select(s => s.pts); }
        public IEnumerable<Vector4> MapBridges() { return bridges.Select(b => new Vector4(b.a.x, b.a.y, b.b.x, b.b.y)); }

        // ================================================================== build

        public void Build()
        {
            var g = B.Group("grounds");
            Transform t = g.transform;
            templates = B.Group("templates", t).transform;
            templates.gameObject.SetActive(false);

            Collect();
            try { Dress(t); } catch (Exception e) { XenoLog.Warn("Xenozoo plateau dressing: " + e.Message); }
            foreach (var l in lakes) BuildLake(t, l);
            foreach (var s in streams) BuildStream(t, s);
            foreach (var s in segs) BuildSegment(t, s);
            foreach (var r in rings) BuildRing(t, r);
            foreach (var z in plazas) BuildPlaza(t, z);
            foreach (var br in bridges) BuildBridge(t, br);
            try { Slopes(t); } catch (Exception e) { XenoLog.Warn("Xenozoo slopes: " + e); }
            Furnish(t);
            UnityEngine.Object.DestroyImmediate(templates.gameObject);   // before the static batch sees them
            XenoLog.Info(string.Format("Xenozoo grounds: {0} paths, {1} rings, {2} plazas, {3} bridges, {4} lakes, {5} streams; {6} lamps, {7} benches, {8} trees",
                segs.Count, rings.Count, plazas.Count, bridges.Count, lakes.Count, streams.Count, lampCount, benchCount, treeCount));
        }

        void Collect()
        {
            foreach (var pd in f.paths)
            {
                if (pd.radius > 0f) { rings.Add(new Ring { hub = new Vector2(pd.hubX, pd.hubZ), r = pd.radius, w = pd.width, def = pd }); continue; }
                var s = new Seg { a = new Vector2(pd.x0, pd.z0), b = new Vector2(pd.x1, pd.z1), w = pd.width, def = pd };
                s.len = (s.b - s.a).magnitude; if (s.len < 0.5f) continue;
                s.dir = (s.b - s.a) / s.len; s.side = new Vector2(s.dir.y, -s.dir.x); s.ext = pd.width * 0.25f;
                segs.Add(s);
            }
            foreach (var w in f.waters)
            {
                if (w.type == "stream" && w.points.Count >= 2) streams.Add(new Stream { pts = Smooth(w.points, 1.5f), w = w.width, def = w });
                else if (w.type != "stream") lakes.Add(w);
            }
            foreach (var bd in f.bridges)
            {
                var br = new Bridge { def = bd, a = new Vector2(bd.x0, bd.z0), b = new Vector2(bd.x1, bd.z1) };
                br.len = (br.b - br.a).magnitude; if (br.len < 2f) continue;
                br.dir = (br.b - br.a) / br.len; br.side = new Vector2(br.dir.y, -br.dir.x);
                bridges.Add(br);
            }
            PlanEntrance();
            // plazas: the configured ones first, then one at every junction that has none
            foreach (var pz in f.plazas) plazas.Add(new Plaza { c = new Vector2(pz.x, pz.z), r = pz.radius, feature = pz.feature, model = pz.model });
            var auto = new List<Plaza>();
            for (int i = 0; i < segs.Count; i++)
            {
                var s = segs[i];
                foreach (var end in new[] { s.a, s.b })
                {
                    float wOther = 0f;
                    foreach (var o in segs) { float tt; if (o != s && SegDist(end, o.a, o.b, out tt) < o.w * 0.5f + 1.2f) wOther = Mathf.Max(wOther, o.w); }
                    foreach (var r in rings) if (Mathf.Abs((end - r.hub).magnitude - r.r) < r.w * 0.5f + 2.5f) wOther = Mathf.Max(wOther, r.w);
                    if (wOther > 0f) auto.Add(new Plaza { c = end, r = Mathf.Max(s.w, wOther) * 0.8f + 0.6f });
                }
                for (int j = i + 1; j < segs.Count; j++)
                {
                    Vector2 x; if (Cross(s, segs[j], out x)) auto.Add(new Plaza { c = x, r = Mathf.Max(s.w, segs[j].w) * 0.8f + 0.6f });
                }
            }
            foreach (var a in auto)
            {
                if (plazas.Any(p => (p.c - a.c).magnitude < p.r + 1.5f)) continue;
                if (InBuilding(a.c, 0f) || bridges.Any(br => { float tt; return SegDist(a.c, br.a, br.b, out tt) < br.def.width; })) continue;
                plazas.Add(a);
            }
        }

        static bool Cross(Seg p, Seg q, out Vector2 x)
        {
            x = Vector2.zero;
            Vector2 r = p.b - p.a, s = q.b - q.a;
            float d = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(d) < 1e-4f) return false;
            Vector2 qp = q.a - p.a;
            float t = (qp.x * s.y - qp.y * s.x) / d, u = (qp.x * r.y - qp.y * r.x) / d;
            if (t <= 0.02f || t >= 0.98f || u <= 0.02f || u >= 0.98f) return false;   // ends are handled as T-junctions
            x = p.a + r * t; return true;
        }

        static List<Vector2> Smooth(List<Vector2> pts, float step)
        {
            var o = new List<Vector2>();
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 p0 = pts[Mathf.Max(0, i - 1)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Mathf.Min(pts.Count - 1, i + 2)];
                int n = Mathf.Max(1, Mathf.CeilToInt((p2 - p1).magnitude / step));
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    o.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3));
                }
            }
            o.Add(pts[pts.Count - 1]);
            return o;
        }

        // ================================================================== meshes

        /// <summary>A flat strip from a to b (site frame), width w, at height y; UVs in tiles (u across, v along).</summary>
        Mesh Strip(Vector2 a, Vector2 b, float w, float y, float tile, bool planksAcross = false)
        {
            Vector2 d = (b - a); float len = d.magnitude; d /= Mathf.Max(1e-4f, len);
            Vector2 s = new Vector2(d.y, -d.x) * (w * 0.5f);
            var v = new List<Vector3> { B.P(a.x - s.x, y, a.y - s.y), B.P(a.x + s.x, y, a.y + s.y), B.P(b.x - s.x, y, b.y - s.y), B.P(b.x + s.x, y, b.y + s.y) };
            // world-anchored v so neighbouring strips line up
            float v0 = Vector2.Dot(a, d) / tile, v1 = v0 + len / tile;
            var uv = planksAcross
                ? new List<Vector2> { new Vector2(v0, 0f), new Vector2(v0, w / tile), new Vector2(v1, 0f), new Vector2(v1, w / tile) }
                : new List<Vector2> { new Vector2(0f, v0), new Vector2(w / tile, v0), new Vector2(0f, v1), new Vector2(w / tile, v1) };
            return ZooBuilder.UpFacing("zooStrip", v, new List<int> { 0, 2, 1, 1, 2, 3 }, uv);
        }

        /// <summary>A strip along a polyline (streams, verges on curves).</summary>
        Mesh PolyStrip(IList<Vector2> pts, float w, float y, float tile)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float acc = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 prev = pts[Mathf.Max(0, i - 1)], next = pts[Mathf.Min(pts.Count - 1, i + 1)];
                Vector2 d = (next - prev).normalized, s = new Vector2(d.y, -d.x) * (w * 0.5f);
                if (i > 0) acc += (pts[i] - pts[i - 1]).magnitude;
                v.Add(B.P(pts[i].x - s.x, y, pts[i].y - s.y)); v.Add(B.P(pts[i].x + s.x, y, pts[i].y + s.y));
                uv.Add(new Vector2(0f, acc / tile)); uv.Add(new Vector2(w / tile, acc / tile));
                if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            return ZooBuilder.UpFacing("zooPolyStrip", v, tri, uv);
        }

        /// <summary>An annulus (or disc when r0 = 0) between angles a0..a1 (degrees, bearing from +z), UVs in world tiles.</summary>
        Mesh Annulus(Vector2 c, float r0, float r1, float a0, float a1, float y, float tile, bool worldUV = true)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int seg = Mathf.Max(6, Mathf.CeilToInt(Mathf.Abs(a1 - a0) / 360f * Mathf.Max(24f, r1 * 2.2f)));
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)seg) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                Vector2 p0 = c + dir * r0, p1 = c + dir * r1;
                v.Add(B.P(p0.x, y, p0.y)); v.Add(B.P(p1.x, y, p1.y));
                if (worldUV) { uv.Add(p0 / tile); uv.Add(p1 / tile); }
                else { float arc = a * r1 / tile; uv.Add(new Vector2(0f, arc)); uv.Add(new Vector2((r1 - r0) / tile, arc)); }
                if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            return ZooBuilder.UpFacing("zooAnnulus", v, tri, uv);
        }

        /// <summary>A vertical two-sided wall between a top and bottom curve along a line of points (bridge spandrels, falls).</summary>
        Mesh Wall(IList<Vector3> top, IList<Vector3> bottom, float tile)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float acc = 0f;
            for (int i = 0; i < top.Count; i++)
            {
                if (i > 0) acc += new Vector2(top[i].x - top[i - 1].x, top[i].z - top[i - 1].z).magnitude;
                v.Add(B.P(bottom[i])); v.Add(B.P(top[i]));
                uv.Add(new Vector2(acc / tile, bottom[i].y / tile)); uv.Add(new Vector2(acc / tile, top[i].y / tile));
                if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 1, k + 2, k + 2, k + 1, k + 3 }); }
            }
            return ZooBuilder.TwoSided("zooWall", v, tri, uv);
        }

        GameObject Solid(Transform parent, string name, Mesh m, Material mat) { return B.MeshObject(parent, name, m, mat); }

        /// <summary>An invisible collider slab from a to b (site frame, y included), width w, thickness t (top at the line).</summary>
        void Slab(Transform parent, Vector3 a, Vector3 b, float w, float t)
        {
            Vector3 down = Vector3.up * (t * 0.5f);
            GameObject g = B.Beam(parent, "deckCollider", a - down, b - down, t, ZooMat.Solid(ZooMat.Dark), true);
            if (g == null) return;
            g.transform.localScale = new Vector3(w, t, g.transform.localScale.z + 0.08f);
            var mr = g.GetComponent<MeshRenderer>(); if (mr != null) UnityEngine.Object.Destroy(mr);
        }

        /// <summary>A beam with a rectangular section (w across, h tall), from a to b.</summary>
        GameObject Bar(Transform parent, string name, Vector3 a, Vector3 b, float w, float h, Material m, bool collide = false)
        {
            GameObject g = B.Beam(parent, name, a, b, w, m, collide);
            if (g != null) g.transform.localScale = new Vector3(w, h, g.transform.localScale.z);
            return g;
        }

        // ================================================================== paths

        /// <summary>Runs of an edge (t in 0..len) that are not covered by other paths, plazas or bridges.</summary>
        List<Vector2> Runs(Func<float, Vector2> at, float len, float step, Func<Vector2, bool> covered)
        {
            var runs = new List<Vector2>();
            float start = -1f;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
            for (int i = 0; i <= n; i++)
            {
                float t = len * i / n;
                bool c = covered(at(t));
                if (!c && start < 0f) start = t;
                if ((c || i == n) && start >= 0f) { float end = c ? len * (i - 1) / n : t; if (end - start > 0.6f) runs.Add(new Vector2(start, end)); start = -1f; }
            }
            return runs;
        }

        Material Surface(ZooPathDef d)
        {
            switch (d.style)
            {
                case "gravel": return ZooTex.Mat("gravel");
                case "flagstone": return ZooTex.Mat("flagstone");
                case "boardwalk": case "boards": return ZooTex.Mat("boards");
                default: return ZooTex.Mat("paving");
            }
        }

        float SurfaceTile(ZooPathDef d) { return ZooTex.Tile(d.style == "boardwalk" ? "boards" : d.style); }

        void BuildSegment(Transform t, Seg s)
        {
            var g = B.Group("path", t).transform;
            Vector2 a = s.a - s.dir * s.ext, b = s.b + s.dir * s.ext;
            float L = s.len + s.ext * 2f;
            bool boards = s.def.style == "boardwalk" || s.def.style == "boards";
            Solid(g, "walk", Strip(a, b, s.w, 0.045f, SurfaceTile(s.def), boards), Surface(s.def));
            if (boards) return;
            // kerbs and verges, broken where other paths, plazas and bridges meet this one
            var kerb = ZooMat.Solid(new Color(0.66f, 0.65f, 0.61f));
            var grass = ZooTex.Mat("grass");
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector2 off = s.side * (sg * (s.w * 0.5f + 0.09f));
                Func<float, Vector2> at = u => a + s.dir * u + off;
                foreach (var run in Runs(at, L, 0.5f, p => OnPath(p, 0.05f, s) || InPlaza(p, 0.1f) || OnBridge(p, 0f) || InWater(p, 0f) || InBuilding(p, 0f)))
                {
                    Vector2 p0 = at(run.x), p1 = at(run.y);
                    Bar(g, "kerb", new Vector3(p0.x, 0.07f, p0.y), new Vector3(p1.x, 0.07f, p1.y), 0.18f, 0.14f, kerb);
                }
                if (!s.def.verge) continue;
                Vector2 voff = s.side * (sg * (s.w * 0.5f + 0.18f + 0.6f));
                Func<float, Vector2> vat = u => a + s.dir * u + voff;
                foreach (var run in Runs(vat, L, 0.5f, p => OnPath(p, 0.65f) || InPlaza(p, 0.7f) || OnBridge(p, 0.5f) || InWater(p, 0.7f) || InBuilding(p, 0.6f) || InPen(p, 0.7f) || OffSite(p, 0.6f)))
                    Solid(g, "verge", Strip(vat(run.x), vat(run.y), 1.2f, 0.035f, ZooTex.Tile("grass")), grass);
            }
        }

        void BuildRing(Transform t, Ring r)
        {
            var g = B.Group("ringPath", t).transform;
            Solid(g, "ringWalk", Annulus(r.hub, r.r - r.w * 0.5f, r.r + r.w * 0.5f, 0f, 360f, 0.045f, SurfaceTile(r.def), false), Surface(r.def));
            var kerb = ZooMat.Solid(new Color(0.66f, 0.65f, 0.61f));
            foreach (float rr in new[] { r.r - r.w * 0.5f - 0.09f, r.r + r.w * 0.5f + 0.09f })
            {
                float circ = 2f * Mathf.PI * rr;
                Func<float, Vector2> at = u => r.hub + new Vector2(Mathf.Sin(u / rr), Mathf.Cos(u / rr)) * rr;
                foreach (var run in Runs(at, circ, 0.6f, p => OnPath(p, 0.05f, r) || InPlaza(p, 0.1f) || InBuilding(p, 0f) || InPen(p, -0.3f)))
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((run.y - run.x) / 1.5f));
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 p0 = at(Mathf.Lerp(run.x, run.y, i / (float)n)), p1 = at(Mathf.Lerp(run.x, run.y, (i + 1) / (float)n));
                        Bar(g, "kerb", new Vector3(p0.x, 0.07f, p0.y), new Vector3(p1.x, 0.07f, p1.y), 0.18f, 0.14f, kerb);
                    }
                }
            }
        }

        // ================================================================== plazas and fountains

        void BuildPlaza(Transform t, Plaza z)
        {
            var g = B.Group("plaza", t).transform;
            Solid(g, "plaza", Annulus(z.c, 0f, z.r, 0f, 360f, 0.05f, ZooTex.Tile("flagstone")), ZooTex.Mat("flagstone"));
            // a stone band round the edge
            Solid(g, "plazaBand", Annulus(z.c, z.r - 0.35f, z.r, 0f, 360f, 0.052f, ZooTex.Tile("stone"), false), ZooTex.Mat("stone", new Color(0.92f, 0.9f, 0.86f)));
            if (z.feature == "fountain") Fountain(g, z);
            else if (z.feature == "planter") Planter(g, z);
        }

        void Fountain(Transform g, Plaza z)
        {
            string model = !string.IsNullOrEmpty(z.model) ? z.model : f.propFountain;
            Claim(z.c, 3.5f);
            if (Prop(g, model, z.c.x, z.c.y, 0f, 1f, true) != null)
            {
                Solid(g, "basinWater", Annulus(z.c, 0f, 2.62f, 0f, 360f, 0.5f, ZooTex.Tile("water")), ZooTex.Mat("water"));
                Solid(g, "bowlWater", Annulus(z.c, 0.3f, 1.02f, 0f, 360f, 1.6f, ZooTex.Tile("water")), ZooTex.Mat("water"));
                AddSpray(g, z.c, 2.6f);
                FlowerRing(g, z.c, 4.0f, 14);
                return;
            }
            float R = Mathf.Min(3.2f, z.r * 0.45f);
            // basin: a ring of stone with a lip, water inside, a column and an upper bowl
            int n = 20;
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Vector3 p0 = new Vector3(z.c.x + Mathf.Sin(a0) * R, 0.35f, z.c.y + Mathf.Cos(a0) * R), p1 = new Vector3(z.c.x + Mathf.Sin(a1) * R, 0.35f, z.c.y + Mathf.Cos(a1) * R);
                Bar(g, "basinWall", p0, p1, 0.45f, 0.7f, ZooMat.Solid(new Color(0.78f, 0.76f, 0.72f)), true);
                Bar(g, "basinLip", p0 + Vector3.up * 0.38f, p1 + Vector3.up * 0.38f, 0.6f, 0.08f, ZooMat.Solid(new Color(0.9f, 0.88f, 0.84f)));
            }
            Solid(g, "basinWater", Annulus(z.c, 0f, R - 0.2f, 0f, 360f, 0.55f, ZooTex.Tile("water")), ZooTex.Mat("water"));
            B.Cylinder(g, "column", z.c.x, 0f, z.c.y, 0.5f, 1.6f, ZooMat.Solid(new Color(0.85f, 0.83f, 0.78f)));
            B.Cylinder(g, "bowl", z.c.x, 1.55f, z.c.y, 1.8f, 0.22f, ZooMat.Solid(new Color(0.88f, 0.86f, 0.82f)));
            B.Cylinder(g, "bowlWater", z.c.x, 1.72f, z.c.y, 1.6f, 0.04f, ZooTex.Mat("water"));
            B.Cylinder(g, "finial", z.c.x, 1.75f, z.c.y, 0.22f, 0.7f, ZooMat.Solid(new Color(0.8f, 0.62f, 0.25f)));
            AddSpray(g, z.c, 2.4f);
            // flower beds round the outside
            FlowerRing(g, z.c, R + 1.2f, 14);
        }

        /// <summary>Spray: translucent jets that pulse (built after the static batch would be ideal, but they are cheap).</summary>
        void AddSpray(Transform g, Vector2 c, float top) { postBatch.Add(() => Spray(c, top)); }

        void Spray(Vector2 c, float top)
        {
            var spray = B.Group("fountainSpray");
            var m = ZooMat.Glass(new Color(0.85f, 0.95f, 1f, 0.35f));
            B.Sphere(spray.transform, "jet", new Vector3(c.x, top, c.y), 0.35f, m).transform.localScale = new Vector3(0.25f, 1.1f, 0.25f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                var s = B.Sphere(spray.transform, "fall", new Vector3(c.x + Mathf.Sin(a) * 0.75f, top - 0.75f, c.y + Mathf.Cos(a) * 0.75f), 0.3f, m);
                s.transform.localScale = new Vector3(0.18f, 0.7f, 0.18f);
            }
            spray.AddComponent<ZooFountainAnim>();
        }

        void Planter(Transform g, Plaza z)
        {
            Claim(z.c, 2.5f);
            B.Cylinder(g, "planter", z.c.x, 0f, z.c.y, 3.6f, 0.55f, ZooTex.Mat("stone"), true);
            B.Cylinder(g, "soil", z.c.x, 0.5f, z.c.y, 3.2f, 0.08f, ZooMat.Solid(new Color(0.25f, 0.19f, 0.13f)));
            Tree(g, z.c.x, z.c.y, 2, 0.55f);
            FlowerRing(g, z.c, 1.3f, 10, 0.58f);
        }

        void FlowerRing(Transform g, Vector2 c, float r, int n, float y0 = 0.05f)
        {
            Color[] pet = { new Color(0.9f, 0.25f, 0.3f), new Color(0.95f, 0.8f, 0.2f), new Color(0.7f, 0.35f, 0.85f), new Color(0.95f, 0.95f, 0.9f), new Color(0.95f, 0.5f, 0.15f) };
            var leaf = ZooMat.Solid(new Color(0.18f, 0.36f, 0.14f));
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n + (float)rng.NextDouble() * 0.2f;
                Vector3 p = new Vector3(c.x + Mathf.Sin(a) * r, y0, c.y + Mathf.Cos(a) * r);
                B.Sphere(g, "bush", p + Vector3.up * 0.18f, 0.55f, leaf).transform.localScale = new Vector3(0.6f, 0.4f, 0.6f);
                B.Sphere(g, "bloom", p + Vector3.up * 0.38f, 0.32f, ZooMat.Solid(pet[i % pet.Length])).transform.localScale = new Vector3(0.38f, 0.18f, 0.38f);
            }
        }

        // ================================================================== water

        void BuildLake(Transform t, ZooWaterDef l)
        {
            var g = B.Group("lake", t).transform;
            Vector2 c = new Vector2(l.x, l.z);
            Solid(g, "water", Annulus(c, l.island > 0f ? l.island + 1.4f : 0f, l.radius, 0f, 360f, 0.07f, ZooTex.Tile("water")), ZooTex.Mat("water"));
            // a low stone rim (with colliders: kerbals step over it only on purpose)
            Material stone = ZooMat.Solid(new Color(0.6f, 0.58f, 0.53f)), cap = ZooMat.Solid(new Color(0.74f, 0.72f, 0.67f));
            int n = Mathf.Max(24, Mathf.RoundToInt(2f * Mathf.PI * l.radius / 2f));
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Vector2 q0 = c + new Vector2(Mathf.Sin(a0), Mathf.Cos(a0)) * (l.radius + 0.25f), q1 = c + new Vector2(Mathf.Sin(a1), Mathf.Cos(a1)) * (l.radius + 0.25f);
                Vector2 mid = (q0 + q1) * 0.5f;
                if (OnBridge(mid, -0.4f)) continue;
                Bar(g, "rim", new Vector3(q0.x, 0.18f, q0.y), new Vector3(q1.x, 0.18f, q1.y), 0.5f, 0.36f, stone, true);
                Bar(g, "rimCap", new Vector3(q0.x, 0.38f, q0.y), new Vector3(q1.x, 0.38f, q1.y), 0.6f, 0.06f, cap);
            }
            // the island: a mound with a flat top (a floor creatures stand on)
            if (l.island > 0f) Island(g, c, l.island);
            // reeds, lily pads and boulders round the shore
            Material reed = ZooMat.Solid(new Color(0.28f, 0.42f, 0.18f)), pad = ZooMat.Solid(new Color(0.2f, 0.45f, 0.18f));
            for (int i = 0; i < n; i += 2)
            {
                float a = (i + (float)rng.NextDouble()) * Mathf.PI * 2f / n;
                Vector2 q = c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (l.radius - 0.9f);
                if (OnBridge(q, 1f)) continue;
                if (rng.NextDouble() < 0.55) Reeds(g, q, reed);
                else B.Sphere(g, "boulder", new Vector3(q.x, 0.15f, q.y), 0.9f + (float)rng.NextDouble() * 0.7f, ZooMat.Solid(new Color(0.48f, 0.46f, 0.42f))).transform.localScale = new Vector3(1.2f, 0.6f, 1f);
            }
            for (int i = 0; i < 18; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, rr = Mathf.Lerp(l.island > 0f ? l.island + 2.2f : 1f, l.radius - 1.5f, (float)rng.NextDouble());
                Vector2 q = c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * rr;
                if (OnBridge(q, 0.5f)) continue;
                B.Cylinder(g, "lily", q.x, 0.075f, q.y, 0.6f + (float)rng.NextDouble() * 0.5f, 0.02f, pad);
                if (rng.NextDouble() < 0.3) B.Sphere(g, "lilyFlower", new Vector3(q.x, 0.14f, q.y), 0.16f, ZooMat.Solid(new Color(0.98f, 0.85f, 0.9f)));
            }
        }

        void Island(Transform g, Vector2 c, float r)
        {
            const float top = 0.6f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int seg = 32;
            v.Add(B.P(c.x, top, c.y)); uv.Add(c / 3f);
            float[] rr = { r, r + 0.7f, r + 1.5f }; float[] yy = { top, top * 0.55f, 0.06f };
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < seg; i++)
                {
                    float a = i * Mathf.PI * 2f / seg, wob = 1f + (Mathf.PerlinNoise(c.x + i * 0.4f, k) - 0.5f) * 0.12f;
                    Vector2 q = c + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * rr[k] * (k == 0 ? 1f : wob);
                    v.Add(B.P(q.x, yy[k], q.y)); uv.Add(q / 3f);
                }
            for (int i = 0; i < seg; i++) tri.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % seg });
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < seg; i++)
                {
                    int a = 1 + k * seg + i, b = 1 + k * seg + (i + 1) % seg, cc = a + seg, d = b + seg;
                    tri.AddRange(new[] { a, cc, b, b, cc, d });
                }
            Mesh m = ZooBuilder.UpFacing("zooIsland", v, tri, uv);
            B.MeshObject(g, "floor_island", m, ZooTex.Mat("grass"), true, true);
            // a sandy beach band
            Solid(g, "beach", Annulus(c, r + 0.9f, r + 1.55f, 0f, 360f, 0.08f, 2f), ZooTex.Mat("gravel", new Color(1.1f, 1.02f, 0.85f)));
        }

        void Reeds(Transform g, Vector2 q, Material m)
        {
            for (int k = 0; k < 5; k++)
            {
                float dx = ((float)rng.NextDouble() - 0.5f) * 0.8f, dz = ((float)rng.NextDouble() - 0.5f) * 0.8f, h = 0.9f + (float)rng.NextDouble() * 0.9f;
                B.Beam(g, "reed", new Vector3(q.x + dx, 0f, q.y + dz), new Vector3(q.x + dx * 1.3f, h, q.y + dz * 1.3f), 0.05f, m);
                if (k == 0) B.Sphere(g, "cattail", new Vector3(q.x + dx * 1.3f, h - 0.1f, q.y + dz * 1.3f), 0.1f, ZooMat.Solid(new Color(0.36f, 0.22f, 0.12f))).transform.localScale = new Vector3(0.08f, 0.25f, 0.08f);
            }
        }

        void BuildStream(Transform t, Stream s)
        {
            var g = B.Group("stream", t).transform;
            Solid(g, "water", PolyStrip(s.pts, s.w, 0.07f, ZooTex.Tile("water")), ZooTex.Mat("water"));
            Solid(g, "bed", PolyStrip(s.pts, s.w + 1.0f, 0.055f, ZooTex.Tile("gravel")), ZooTex.Mat("gravel", new Color(0.85f, 0.82f, 0.75f)));
            Material rock = ZooMat.Solid(new Color(0.5f, 0.48f, 0.44f)), rock2 = ZooMat.Solid(new Color(0.42f, 0.41f, 0.38f)), reed = ZooMat.Solid(new Color(0.28f, 0.42f, 0.18f));
            float acc = 0f;
            for (int i = 1; i < s.pts.Count; i++)
            {
                acc += (s.pts[i] - s.pts[i - 1]).magnitude;
                if (acc < 1.6f) continue;
                acc = 0f;
                Vector2 d = (s.pts[i] - s.pts[i - 1]).normalized, sd = new Vector2(d.y, -d.x);
                foreach (float sg in new[] { -1f, 1f })
                {
                    Vector2 q = s.pts[i] + sd * sg * (s.w * 0.5f + 0.35f + (float)rng.NextDouble() * 0.3f);
                    if (OnBridge(q, 0f) || OnPath(q, 0.2f) || InPlaza(q, 0.2f)) continue;
                    float sz = 0.5f + (float)rng.NextDouble() * 0.6f;
                    B.Sphere(g, "bankStone", new Vector3(q.x, 0.1f, q.y), sz, rng.NextDouble() < 0.5 ? rock : rock2).transform.localScale = new Vector3(sz * 1.3f, sz * 0.55f, sz);
                    if (rng.NextDouble() < 0.18) Reeds(g, q + sd * sg * 0.6f, reed);
                }
            }
            if (s.def.falls) Falls(g, s);
        }

        void Falls(Transform g, Stream s)
        {
            Vector2 end = s.pts[s.pts.Count - 1];
            if (end.y < f.front - 2f) return;
            float seaY = (float)site.SeaY, w = s.w;
            var top = new List<Vector3>(); var bot = new List<Vector3>();
            for (int i = 0; i <= 4; i++)
            {
                float x = end.x - w * 0.5f + w * i / 4f;
                top.Add(new Vector3(x, 0.07f, f.front + 0.06f)); bot.Add(new Vector3(x, seaY - 0.2f, f.front + 0.35f + i % 2 * 0.1f));
            }
            postBatch.Add(() =>
            {
                var falls = Solid(B.Group("waterfall").transform, "falls", Wall(top, bot, 3f), ZooTex.Falls());
                falls.AddComponent<ZooScrollUV>().speed = new Vector2(0f, 0.9f);
            });
            // a lip of stone at the top and foam at the bottom
            Bar(g, "fallsLip", new Vector3(end.x - w * 0.5f - 0.4f, 0.15f, f.front - 0.2f), new Vector3(end.x + w * 0.5f + 0.4f, 0.15f, f.front - 0.2f), 0.5f, 0.3f, ZooTex.Mat("stone"));
            var foam = ZooMat.Glass(new Color(0.95f, 0.98f, 1f, 0.45f));
            for (int i = 0; i < 7; i++)
                B.Sphere(g, "foam", new Vector3(end.x - w * 0.5f + w * i / 6f, seaY + 0.1f, f.front + 0.9f + (float)rng.NextDouble()), 1.0f + (float)rng.NextDouble() * 0.7f, foam).transform.localScale = new Vector3(1.4f, 0.4f, 1.2f);
        }

        // ================================================================== bridges

        void BuildBridge(Transform t, Bridge br)
        {
            var g = B.Group("bridge_" + (string.IsNullOrEmpty(br.def.id) ? bridges.IndexOf(br).ToString() : br.def.id), t).transform;
            switch (br.def.style)
            {
                case "timber": TimberBridge(g, br); break;
                case "boardwalk": Boardwalk(g, br); break;
                case "ramp": RampBridge(g, br); break;
                default: StoneBridge(g, br); break;
            }
        }

        /// <summary>Deck height along a bridge, t in 0..1.</summary>
        float DeckY(Bridge br, float t)
        {
            if (br.def.style == "ramp") return 0.05f + br.def.rise * Ease(t);
            if (br.def.style == "boardwalk")
            {
                float ramp = Mathf.Clamp(2.8f / br.len, 0.02f, 0.45f);
                return br.def.rise * Mathf.Clamp01(Mathf.Min(t, 1f - t) / ramp) + 0.05f;
            }
            return 0.05f + br.def.rise * Mathf.Sin(Mathf.PI * t);
        }

        /// <summary>The water under a bridge (t0..t1 along it), for the arch opening.</summary>
        bool WaterSpan(Bridge br, out float t0, out float t1)
        {
            t0 = 1f; t1 = 0f;
            for (int i = 0; i <= 60; i++)
            {
                float t = i / 60f;
                if (InWater(br.a + br.dir * br.len * t, 0.3f)) { t0 = Mathf.Min(t0, t); t1 = Mathf.Max(t1, t); }
            }
            return t1 > t0;
        }

        List<Vector3> Line(Bridge br, float off, float dy, int n, Func<float, float> y = null)
        {
            var l = new List<Vector3>();
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector2 p = br.a + br.dir * br.len * t + br.side * off;
                l.Add(new Vector3(p.x, (y != null ? y(t) : DeckY(br, t)) + dy, p.y));
            }
            return l;
        }

        /// <summary>The walking surface: a textured ribbon and invisible collider slabs under it.</summary>
        void Deck(Transform g, Bridge br, int n, string tex, bool planksAcross)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float w = br.def.width, tile = ZooTex.Tile(tex);
            var c = Line(br, 0f, 0f, n);
            float acc = 0f;
            for (int i = 0; i <= n; i++)
            {
                if (i > 0) acc += (c[i] - c[i - 1]).magnitude;
                Vector3 s = new Vector3(br.side.x, 0f, br.side.y) * (w * 0.5f);
                v.Add(B.P(c[i] - s)); v.Add(B.P(c[i] + s));
                if (planksAcross) { uv.Add(new Vector2(acc / tile, 0f)); uv.Add(new Vector2(acc / tile, w / tile)); }
                else { uv.Add(new Vector2(0f, acc / tile)); uv.Add(new Vector2(w / tile, acc / tile)); }
                if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            Solid(g, "deck", ZooBuilder.UpFacing("zooDeck", v, tri, uv), ZooTex.Mat(tex));
            // fascia boards along both edges
            var fas = ZooMat.Solid(tex == "boards" ? new Color(0.32f, 0.22f, 0.14f) : new Color(0.62f, 0.6f, 0.55f));
            foreach (float sg in new[] { -1f, 1f })
                Solid(g, "fascia", Wall(Line(br, sg * w * 0.5f, 0f, n), Line(br, sg * w * 0.5f, -0.32f, n), 2f), fas);
            for (int i = 0; i < n; i++) Slab(g, c[i], c[i + 1], w, 0.3f);
        }

        /// <summary>A classical masonry footbridge: an arch over the water, ashlar spandrels, voussoirs, parapets with
        /// coping, and lamp piers at the four corners (after the Palladian bridges of English landscape gardens).</summary>
        void StoneBridge(Transform g, Bridge br)
        {
            int n = Mathf.Max(8, Mathf.CeilToInt(br.len / 0.8f));
            float w = br.def.width;
            Deck(g, br, n, "paving", false);
            var stone = ZooTex.Mat("stone");
            float t0, t1;
            bool water = WaterSpan(br, out t0, out t1);
            float pad = 0.6f / br.len;
            t0 = Mathf.Max(0.06f, t0 - pad); t1 = Mathf.Min(0.94f, t1 + pad);
            Func<float, float> arch = t =>
            {
                if (!water || t <= t0 || t >= t1) return 0.06f;
                float k = (t - t0) / (t1 - t0);
                return 0.06f + Mathf.Min(DeckY(br, 0.5f) - 0.55f, br.def.rise * 0.85f) * Mathf.Sin(Mathf.PI * k);
            };
            foreach (float sg in new[] { -1f, 1f })
            {
                float o = sg * (w * 0.5f + 0.02f);
                Solid(g, "spandrel", Wall(Line(br, o, -0.3f, n), Line(br, o, 0f, n, arch), ZooTex.Tile("stone")), stone);
                // voussoir ring: a lighter band of stones round the arch
                if (water)
                {
                    int m = 14;
                    for (int i = 0; i < m; i++)
                    {
                        float ta = Mathf.Lerp(t0, t1, i / (float)m), tb = Mathf.Lerp(t0, t1, (i + 1) / (float)m);
                        Vector2 pa = br.a + br.dir * br.len * ta + br.side * (o + sg * 0.05f), pb = br.a + br.dir * br.len * tb + br.side * (o + sg * 0.05f);
                        Bar(g, "voussoir", new Vector3(pa.x, arch(ta) + 0.12f, pa.y), new Vector3(pb.x, arch(tb) + 0.12f, pb.y), 0.12f, 0.3f, ZooMat.Solid(new Color(0.8f, 0.77f, 0.7f)));
                    }
                }
                // parapet and coping
                float po = sg * (w * 0.5f + 0.18f);
                var top = Line(br, po, 0.95f, n);
                var bot = Line(br, po, -0.32f, n);
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = (top[i] + bot[i]) * 0.5f, b = (top[i + 1] + bot[i + 1]) * 0.5f;
                    Bar(g, "parapet", a, b, 0.36f, 1.27f, ZooMat.Solid(new Color(0.64f, 0.61f, 0.55f)), true);
                    Bar(g, "coping", top[i] + Vector3.up * 0.05f, top[i + 1] + Vector3.up * 0.05f, 0.48f, 0.1f, ZooMat.Solid(new Color(0.82f, 0.8f, 0.75f)));
                }
                // corner piers with lanterns
                foreach (float te in new[] { 0f, 1f })
                {
                    Vector2 p = br.a + br.dir * br.len * te + br.side * po - br.dir * (te == 0f ? 0.3f : -0.3f);
                    B.Box(g, "pier", p.x, 0.7f, p.y, 0.7f, 1.4f, 0.7f, ZooMat.Solid(new Color(0.7f, 0.67f, 0.61f)), true);
                    B.Box(g, "pierCap", p.x, 1.45f, p.y, 0.85f, 0.12f, 0.85f, ZooMat.Solid(new Color(0.84f, 0.82f, 0.77f)));
                    B.Box(g, "lantern", p.x, 1.75f, p.y, 0.3f, 0.45f, 0.3f, ZooMat.Glow(ZooMat.Lamp));
                    B.Box(g, "lanternCap", p.x, 2.02f, p.y, 0.4f, 0.08f, 0.4f, ZooMat.Solid(ZooMat.Dark));
                }
            }
            // the barrel of the arch (its underside)
            if (water)
            {
                var v = new List<Vector3>(); var tri = new List<int>(); var uv = new List<Vector2>();
                int m = 16;
                for (int i = 0; i <= m; i++)
                {
                    float tt = Mathf.Lerp(t0, t1, i / (float)m);
                    Vector2 p = br.a + br.dir * br.len * tt;
                    foreach (float sg in new[] { -1f, 1f })
                    {
                        Vector2 q = p + br.side * sg * (w * 0.5f + 0.02f);
                        v.Add(B.P(q.x, arch(tt), q.y)); uv.Add(new Vector2(sg > 0 ? w / 2.5f : 0f, tt * br.len / 2.5f));
                    }
                    if (i > 0) { int k = v.Count - 4; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
                }
                Solid(g, "barrel", ZooBuilder.TwoSided("zooBarrel", v, tri, uv), stone);
            }
        }

        /// <summary>A lacquered "moon bridge" (taiko-bashi) of timber: a steep arch, red rails with gilt finials.</summary>
        void TimberBridge(Transform g, Bridge br)
        {
            int n = Mathf.Max(10, Mathf.CeilToInt(br.len / 0.7f));
            float w = br.def.width;
            Deck(g, br, n, "boards", true);
            Material red = ZooMat.Solid(new Color(0.62f, 0.12f, 0.08f)), dark = ZooMat.Solid(new Color(0.24f, 0.16f, 0.1f)), gold = ZooMat.Solid(new Color(0.85f, 0.66f, 0.25f));
            foreach (float sg in new[] { -1f, 1f })
            {
                float o = sg * (w * 0.5f - 0.08f);
                var bot = Line(br, o, 0f, n); var top = Line(br, o, 1.0f, n); var mid = Line(br, o, 0.5f, n);
                var str = Line(br, sg * (w * 0.5f - 0.3f), -0.45f, n);
                for (int i = 0; i < n; i++)
                {
                    Bar(g, "rail", top[i], top[i + 1], 0.12f, 0.1f, red, true);
                    Bar(g, "midRail", mid[i], mid[i + 1], 0.07f, 0.07f, red);
                    Bar(g, "stringer", str[i], str[i + 1], 0.25f, 0.35f, dark);
                }
                int step = Mathf.Max(1, Mathf.RoundToInt(n / (br.len / 1.1f)));
                for (int i = 0; i <= n; i += step)
                {
                    B.Beam(g, "baluster", bot[i], top[i] + Vector3.up * 0.05f, 0.11f, red);
                    if (i == 0 || i + step > n) { B.Sphere(g, "giboshi", top[i] + Vector3.up * 0.22f, 0.24f, gold); B.Beam(g, "post", bot[i] - Vector3.up * 0.4f, top[i] + Vector3.up * 0.1f, 0.18f, red); }
                }
            }
            // cross beams under the deck and two pairs of legs at the banks
            var cl = Line(br, 0f, -0.45f, n);
            for (int i = 0; i <= n; i += 2)
            {
                Vector3 s = new Vector3(br.side.x, 0f, br.side.y) * (w * 0.5f);
                Bar(g, "crossBeam", cl[i] - s, cl[i] + s, 0.16f, 0.2f, dark);
            }
            foreach (float te in new[] { 0.18f, 0.82f })
                foreach (float sg in new[] { -1f, 1f })
                {
                    Vector2 p = br.a + br.dir * br.len * te + br.side * sg * (w * 0.5f - 0.3f);
                    B.Beam(g, "leg", new Vector3(p.x, 0f, p.y), new Vector3(p.x, DeckY(br, te) - 0.4f, p.y), 0.22f, dark);
                }
        }

        /// <summary>A plank boardwalk on piles across water, with a viewing bay at the middle.</summary>
        void Boardwalk(Transform g, Bridge br)
        {
            int n = Mathf.Max(8, Mathf.CeilToInt(br.len / 1.0f));
            float w = br.def.width;
            Deck(g, br, n, "boards", true);
            Material wood = ZooMat.Solid(new Color(0.36f, 0.26f, 0.17f)), rope = ZooMat.Solid(new Color(0.72f, 0.64f, 0.48f));
            // which side faces the island (or the lake's middle)?
            Vector2 midP = (br.a + br.b) * 0.5f; float bay = 1f;
            foreach (var l in lakes) if ((midP - new Vector2(l.x, l.z)).magnitude < l.radius + 3f) bay = Vector2.Dot(new Vector2(l.x, l.z) - midP, br.side) > 0f ? 1f : -1f;
            float bayT0 = 0.5f - 2.2f / br.len, bayT1 = 0.5f + 2.2f / br.len;
            foreach (float sg in new[] { -1f, 1f })
            {
                float o = sg * (w * 0.5f - 0.06f);
                var bot = Line(br, o, 0f, n); var top = Line(br, o, 0.95f, n); var mid = Line(br, o, 0.5f, n);
                for (int i = 0; i <= n; i++)
                {
                    float t = i / (float)n;
                    bool open = sg == bay && t > bayT0 && t < bayT1;
                    if (i % 2 == 0 && !open) B.Beam(g, "post", bot[i], top[i] + Vector3.up * 0.06f, 0.13f, wood);
                    if (i < n && !(sg == bay && t + 1f / n > bayT0 && t < bayT1))
                    {
                        Bar(g, "rail", top[i], top[i + 1], 0.1f, 0.08f, wood, true);
                        Bar(g, "rope", mid[i], mid[i + 1], 0.04f, 0.04f, rope);
                    }
                    if (i % 3 == 0 && DeckY(br, t) > 0.2f)
                    {
                        Vector2 p = br.a + br.dir * br.len * t + br.side * sg * (w * 0.5f - 0.1f);
                        B.Cylinder(g, "pile", p.x, 0f, p.y, 0.22f, DeckY(br, t) - 0.05f, wood);
                    }
                }
            }
            // the viewing bay: a platform out over the water, railed on three sides, with a bench
            float yb = DeckY(br, 0.5f);
            Vector2 c = midP + br.side * bay * (w * 0.5f + 1.5f);
            float yaw = Mathf.Atan2(br.dir.x, br.dir.y) * Mathf.Rad2Deg;
            B.Box(g, "bayDeck", c.x, yb - 0.15f, c.y, 3f, 0.3f, 4.4f, ZooTex.Mat("boards"), true, false, yaw + 90f);
            Vector2 outer = c + br.side * bay * 1.45f;
            Bar(g, "bayRail", new Vector3(outer.x - br.dir.x * 2.2f, yb + 0.95f, outer.y - br.dir.y * 2.2f), new Vector3(outer.x + br.dir.x * 2.2f, yb + 0.95f, outer.y + br.dir.y * 2.2f), 0.1f, 0.08f, wood, true);
            foreach (float e in new[] { -1f, 1f })
            {
                Vector2 q0 = midP + br.dir * e * 2.2f + br.side * bay * (w * 0.5f), q1 = q0 + br.side * bay * 3f;
                Bar(g, "bayRail", new Vector3(q0.x, yb + 0.95f, q0.y), new Vector3(q1.x, yb + 0.95f, q1.y), 0.1f, 0.08f, wood, true);
                B.Beam(g, "bayPost", new Vector3(q1.x, 0f, q1.y), new Vector3(q1.x, yb + 1f, q1.y), 0.15f, wood);
            }
            Prop(g, f.propBench, c.x - br.side.x * bay * 0.4f, c.y - br.side.y * bay * 0.4f, Mathf.Atan2(-br.side.x * bay, -br.side.y * bay) * Mathf.Rad2Deg + 180f, 1f, false, yb, "bench");
        }

        // ================================================================== furniture

        /// <summary>Places a prop model (or the procedural stand-in of `fallback`), facing yaw (0 = its front looks at -z).</summary>
        GameObject Prop(Transform parent, string model, float x, float z, float yaw, float scale, bool collide, float y = 0f, string fallback = null)
        {
            GameObject src = null;
            if (!string.IsNullOrEmpty(model)) src = GameDatabase.Instance != null ? GameDatabase.Instance.GetModelPrefab(model) : null;
            if (src == null && fallback != null) src = Template(fallback);
            if (src == null) return null;
            GameObject go = UnityEngine.Object.Instantiate(src);
            go.SetActive(true);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = B.P(x, y, z);
            go.transform.localRotation = Quaternion.Euler(0f, yaw * B.sx, 0f);
            go.transform.localScale = new Vector3(B.sx < 0f ? -scale : scale, scale, scale);
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (!collide) { UnityEngine.Object.Destroy(c); continue; }
                c.gameObject.layer = 15; c.enabled = true; B.colliders.Add(c); Geo.ProbeIgnore.Add(c);
            }
            return go;
        }

        GameObject Template(string kind)
        {
            switch (kind)
            {
                case "lamp": return tplLamp ?? (tplLamp = MakeLamp());
                case "bench": return tplBench ?? (tplBench = MakeBench());
                case "bin": return tplBin ?? (tplBin = MakeBin());
            }
            return null;
        }

        GameObject Tpl(string name) { var g = new GameObject(name); g.transform.SetParent(templates, false); return g; }

        static GameObject Prim(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var g = GameObject.CreatePrimitive(t);
            UnityEngine.Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            if (rot.HasValue) g.transform.localRotation = rot.Value;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g;
        }

        /// <summary>A Victorian park lamp: fluted base, slim post, a lantern with a glowing pane.</summary>
        GameObject MakeLamp()
        {
            var g = Tpl("lampTpl"); var t = g.transform;
            var iron = ZooMat.Solid(new Color(0.13f, 0.17f, 0.15f));
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 0.25f, 0), new Vector3(0.34f, 0.25f, 0.34f), iron);
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 0.6f, 0), new Vector3(0.22f, 0.12f, 0.22f), iron);
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 2.1f, 0), new Vector3(0.1f, 1.5f, 0.1f), iron);
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 3.55f, 0), new Vector3(0.2f, 0.05f, 0.2f), iron);
            Prim(t, PrimitiveType.Cube, new Vector3(0, 3.85f, 0), new Vector3(0.36f, 0.5f, 0.36f), ZooMat.Glow(ZooMat.Lamp));
            foreach (float a in new[] { 0f, 90f })
                Prim(t, PrimitiveType.Cube, new Vector3(0, 3.85f, 0), new Vector3(0.42f, 0.52f, 0.04f), iron, Quaternion.Euler(0f, a, 0f)).transform.localScale = new Vector3(0.04f, 0.52f, 0.42f);
            Prim(t, PrimitiveType.Cube, new Vector3(0, 4.14f, 0), new Vector3(0.5f, 0.08f, 0.5f), iron);
            Prim(t, PrimitiveType.Cube, new Vector3(0, 4.25f, 0), new Vector3(0.3f, 0.14f, 0.3f), iron, Quaternion.Euler(0f, 45f, 0f));
            Prim(t, PrimitiveType.Sphere, new Vector3(0, 4.38f, 0), new Vector3(0.1f, 0.1f, 0.1f), iron);
            return g;
        }

        /// <summary>A park bench (front = -z): cast-iron ends, wooden slats.</summary>
        GameObject MakeBench()
        {
            var g = Tpl("benchTpl"); var t = g.transform;
            var iron = ZooMat.Solid(new Color(0.13f, 0.17f, 0.15f)); var wood = ZooMat.Solid(new Color(0.5f, 0.35f, 0.2f));
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                Prim(t, PrimitiveType.Cube, new Vector3(x, 0.22f, -0.15f), new Vector3(0.06f, 0.44f, 0.06f), iron);
                Prim(t, PrimitiveType.Cube, new Vector3(x, 0.45f, 0.12f), new Vector3(0.06f, 0.9f, 0.06f), iron, Quaternion.Euler(-10f, 0f, 0f));
                Prim(t, PrimitiveType.Cube, new Vector3(x, 0.62f, -0.1f), new Vector3(0.06f, 0.05f, 0.45f), iron);
            }
            for (int i = 0; i < 4; i++) Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.45f, -0.25f + i * 0.12f), new Vector3(1.8f, 0.04f, 0.09f), wood);
            for (int i = 0; i < 3; i++) Prim(t, PrimitiveType.Cube, new Vector3(0f, 0.62f + i * 0.14f, 0.14f + i * 0.025f), new Vector3(1.8f, 0.09f, 0.035f), wood, Quaternion.Euler(-10f, 0f, 0f));
            return g;
        }

        GameObject MakeBin()
        {
            var g = Tpl("binTpl"); var t = g.transform;
            var green = ZooMat.Solid(new Color(0.12f, 0.28f, 0.2f));
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 0.42f, 0), new Vector3(0.46f, 0.42f, 0.46f), green);
            Prim(t, PrimitiveType.Cylinder, new Vector3(0, 0.88f, 0), new Vector3(0.52f, 0.04f, 0.52f), ZooMat.Solid(new Color(0.13f, 0.17f, 0.15f)));
            return g;
        }

        /// <summary>A tree: 0 = coconut palm, 1 = broadleaf shade tree, 2 = flowering shrub. No colliders.</summary>
        void Tree(Transform parent, float x, float z, int kind, float y0 = 0f)
        {
            if (treeCount >= 170) return;
            if (!string.IsNullOrEmpty(f.propTree) && Prop(parent, f.propTree, x, z, (float)rng.NextDouble() * 360f, 0.8f + (float)rng.NextDouble() * 0.4f, false, y0) != null) return;
            treeCount++;
            float s = 0.8f + (float)rng.NextDouble() * 0.45f;
            var bark = ZooMat.Solid(new Color(0.42f, 0.34f, 0.26f));
            Color[] greens = { new Color(0.2f, 0.4f, 0.16f), new Color(0.26f, 0.46f, 0.18f), new Color(0.17f, 0.34f, 0.15f) };
            var leaf = ZooMat.Solid(greens[rng.Next(greens.Length)]);
            if (kind == 0)
            {   // palm: a gently curved trunk and drooping fronds
                float lean = (float)rng.NextDouble() * Mathf.PI * 2f, bend = 0.35f + (float)rng.NextDouble() * 0.5f;
                Vector3 prev = new Vector3(x, y0, z);
                int segN = 6; float H = 6.5f * s;
                for (int i = 1; i <= segN; i++)
                {
                    float k = i / (float)segN;
                    Vector3 p = new Vector3(x + Mathf.Sin(lean) * bend * k * k * 2f, y0 + H * k, z + Mathf.Cos(lean) * bend * k * k * 2f);
                    B.Beam(parent, "palmTrunk", prev, p, 0.32f - k * 0.1f, bark);
                    prev = p;
                }
                var frond = ZooMat.Solid(new Color(0.22f, 0.44f, 0.16f));
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f + (float)rng.NextDouble() * 0.3f;
                    Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Vector3 m1 = prev + d * 1.4f * s + Vector3.up * 0.45f, m2 = prev + d * 2.8f * s - Vector3.up * 0.6f;
                    var f1 = B.Beam(parent, "frond", prev, m1, 0.1f, frond); if (f1 != null) f1.transform.localScale = new Vector3(0.75f * s, 0.05f, f1.transform.localScale.z);
                    var f2 = B.Beam(parent, "frond", m1, m2, 0.1f, frond); if (f2 != null) f2.transform.localScale = new Vector3(0.55f * s, 0.05f, f2.transform.localScale.z);
                }
                for (int i = 0; i < 3; i++) B.Sphere(parent, "coconut", prev + new Vector3(Mathf.Sin(i * 2.1f) * 0.25f, -0.3f, Mathf.Cos(i * 2.1f) * 0.25f), 0.24f, ZooMat.Solid(new Color(0.35f, 0.28f, 0.12f)));
            }
            else if (kind == 1)
            {   // broadleaf: trunk, three overlapping crowns
                float H = 2.6f * s;
                B.Cylinder(parent, "trunk", x, y0, z, 0.32f * s, H, bark);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 2.1f + (float)rng.NextDouble();
                    var crown = B.Sphere(parent, "crown", new Vector3(x + Mathf.Sin(a) * 0.9f * s, y0 + H + 0.6f * s + i * 0.35f * s, z + Mathf.Cos(a) * 0.9f * s), 2.6f * s, i == 1 ? ZooMat.Solid(greens[(i + 1) % 3]) : leaf);
                    crown.transform.localScale = new Vector3(2.7f * s, 2.0f * s, 2.5f * s);
                }
            }
            else
            {   // flowering shrub
                var bloom = ZooMat.Solid(rng.NextDouble() < 0.5 ? new Color(0.88f, 0.3f, 0.5f) : new Color(0.95f, 0.75f, 0.3f));
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 2.1f;
                    B.Sphere(parent, "shrub", new Vector3(x + Mathf.Sin(a) * 0.4f, y0 + 0.5f, z + Mathf.Cos(a) * 0.4f), 1.1f * s, leaf).transform.localScale = new Vector3(1.2f * s, 0.9f * s, 1.1f * s);
                    B.Sphere(parent, "blossom", new Vector3(x + Mathf.Sin(a) * 0.55f, y0 + 0.85f, z + Mathf.Cos(a) * 0.55f), 0.35f, bloom);
                }
            }
        }

        /// <summary>Lamps, benches and bins along the paths; palms and shade trees on the verges and open ground.</summary>
        void Furnish(Transform t)
        {
            var g = B.Group("furniture", t).transform;
            foreach (var s in segs)
            {
                if (s.len < 8f) continue;
                bool boards = s.def.style == "boardwalk" || s.def.style == "boards";
                float side = 1f;
                if (s.def.lamps)
                    for (float u = 6f; u < s.len - 3f; u += 16f, side = -side)
                    {
                        Vector2 p = s.a + s.dir * u + s.side * side * (s.w * 0.5f + 0.55f);
                        if (Blocked(p, 0.35f) || Crowded(p, 1.5f)) { p = s.a + s.dir * u - s.side * side * (s.w * 0.5f + 0.55f); if (Blocked(p, 0.35f) || Crowded(p, 1.5f)) continue; }
                        Claim(p, 1f); lampCount++;
                        Prop(g, f.propLamp, p.x, p.y, 0f, 1f, false, 0f, "lamp");
                    }
                if (s.def.benches && !boards)
                    for (float u = 13f; u < s.len - 5f; u += 24f)
                    {
                        float sg = ((int)(u / 24f) & 1) == 0 ? -1f : 1f;
                        Vector2 p = s.a + s.dir * u + s.side * sg * (s.w * 0.5f + 0.75f);
                        if (Blocked(p, 0.5f) || Crowded(p, 1.4f)) continue;
                        Claim(p, 1.2f); benchCount++;
                        Vector2 face = -s.side * sg;   // the bench looks at the path
                        float yaw = Mathf.Atan2(-face.x, -face.y) * Mathf.Rad2Deg;
                        Prop(g, f.propBench, p.x, p.y, yaw, 1f, false, 0f, "bench");
                        benchSpots.Add(new Vector3(p.x, p.y, yaw));
                        Vector2 b = p + s.dir * 1.5f;
                        if (!Blocked(b, 0.2f) && !Crowded(b, 0.5f)) { Claim(b, 0.5f); Prop(g, f.propBin, b.x, b.y, 0f, 1f, false, 0f, "bin"); }
                    }
                if (s.def.trees)
                    for (float u = 4f; u < s.len - 2f; u += 9f + (float)rng.NextDouble() * 4f)
                        foreach (float sg in new[] { -1f, 1f })
                        {
                            Vector2 p = s.a + s.dir * u + s.side * sg * (s.w * 0.5f + 2.6f + (float)rng.NextDouble() * 1.2f);
                            if (Blocked(p, 1.6f) || Crowded(p, 2.2f) || rng.NextDouble() < 0.3) continue;
                            Claim(p, 2f);
                            Tree(g, p.x, p.y, rng.NextDouble() < 0.55 ? 0 : rng.NextDouble() < 0.7 ? 1 : 2);
                        }
            }
            foreach (var r in rings)
            {
                if (!r.def.lamps && !r.def.benches) continue;
                float circ = 2f * Mathf.PI * r.r;
                int nl = Mathf.Max(4, Mathf.RoundToInt(circ / 15f));
                for (int i = 0; i < nl; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 2f / nl;
                    Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                    Vector2 p = r.hub + dir * (r.r + r.w * 0.5f + 0.55f);
                    if (r.def.lamps && !Blocked(p, 0.3f) && !Crowded(p, 1.5f)) { Claim(p, 1f); lampCount++; Prop(g, f.propLamp, p.x, p.y, 0f, 1f, false, 0f, "lamp"); }
                    if (r.def.benches && (i & 1) == 1)
                    {
                        Vector2 q = r.hub + new Vector2(Mathf.Sin(a + 0.12f), Mathf.Cos(a + 0.12f)) * (r.r + r.w * 0.5f + 0.8f);
                        if (Blocked(q, 0.5f) || Crowded(q, 1.4f)) continue;
                        Claim(q, 1.2f); benchCount++;
                        Vector2 face = -new Vector2(Mathf.Sin(a), Mathf.Cos(a));   // toward the hub
                        Prop(g, f.propBench, q.x, q.y, Mathf.Atan2(-face.x, -face.y) * Mathf.Rad2Deg, 1f, false, 0f, "bench");
                        benchSpots.Add(new Vector3(q.x, q.y, Mathf.Atan2(-face.x, -face.y) * Mathf.Rad2Deg));
                    }
                }
            }
            // plazas: benches round the rim facing in, lamps on the rim
            foreach (var z in plazas)
            {
                int k = z.r > 5f ? 6 : 4;
                for (int i = 0; i < k; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 2f / k;
                    Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                    Vector2 p = z.c + dir * (z.r - 0.9f);
                    if (OnPath(p, 0.6f) || Crowded(p, 1.2f) || InBuilding(p, 0.5f)) continue;
                    Claim(p, 1.2f);
                    if ((i & 1) == 0 && z.r > 4.5f) { benchCount++; Prop(g, f.propBench, p.x, p.y, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 1f, false, 0f, "bench"); }
                    else { lampCount++; Prop(g, f.propLamp, p.x, p.y, 0f, 1f, false, 0f, "lamp"); }
                }
            }
            // scattered palms and shade trees on open ground (a loose grid with jitter)
            for (float x = -f.halfWidth + 6f; x < f.halfWidth - 6f; x += 13f)
                for (float z = -f.back + 6f; z < f.front - 6f; z += 13f)
                {
                    if (rng.NextDouble() < 0.45) continue;
                    Vector2 p = new Vector2(x + ((float)rng.NextDouble() - 0.5f) * 8f, z + ((float)rng.NextDouble() - 0.5f) * 8f);
                    if (Blocked(p, 2.5f) || Crowded(p, 3f)) continue;
                    Claim(p, 2.5f);
                    Tree(g, p.x, p.y, rng.NextDouble() < 0.6 ? 0 : rng.NextDouble() < 0.75 ? 1 : 2);
                    if (rng.NextDouble() < 0.4)
                    {   // a little lawn under it
                        Solid(g, "lawn", Annulus(p, 0f, 2.2f + (float)rng.NextDouble(), 0f, 360f, 0.03f, ZooTex.Tile("grass")), ZooTex.Mat("grass"));
                    }
                }
        }
    }

    /// <summary>
    /// A handful of warm point lights over the plazas that come on at dusk and go off at dawn (the lamp heads only glow;
    /// these actually light the paving and the visitors). Kept to a few so the forward renderer's light budget holds.
    /// </summary>
    public class ZooNightLights : MonoBehaviour
    {
        public CelestialBody body; public double lat, lon;
        readonly List<Light> lights = new List<Light>();
        float check;
        bool? on;

        public void Add(Vector3 localPos, float range)
        {
            var g = new GameObject("nightLight"); g.transform.SetParent(transform, false); g.transform.localPosition = localPos;
            var l = g.AddComponent<Light>();
            l.type = LightType.Point; l.range = range; l.intensity = 1.1f; l.color = new Color(1f, 0.82f, 0.58f);
            l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
            l.cullingMask = (1 << 0) | (1 << 15) | (1 << 16) | (1 << 17);   // default, local scenery, kerbals
            l.enabled = false;
            lights.Add(l);
        }

        void Update()
        {
            check -= Time.deltaTime;
            if (check > 0f) return;
            check = 8f;
            bool night = false;
            try { night = body != null && !Geo.IsDaylight(body, lat, lon); } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooGrounds:1211", swallowedEx); }
            if (on == night) return;
            on = night;
            foreach (var l in lights) if (l != null) l.enabled = night;
        }
    }

    /// <summary>Fountain jets that breathe in and out.</summary>
    public class ZooFountainAnim : MonoBehaviour
    {
        Transform[] kids; Vector3[] baseScale; float phase;
        void Start()
        {
            kids = new Transform[transform.childCount]; baseScale = new Vector3[kids.Length];
            for (int i = 0; i < kids.Length; i++) { kids[i] = transform.GetChild(i); baseScale[i] = kids[i].localScale; }
            phase = UnityEngine.Random.value * 10f;
        }
        void Update()
        {
            if (kids == null) return;
            float t = Time.time * 2.2f + phase;
            for (int i = 0; i < kids.Length; i++)
            {
                float k = 1f + Mathf.Sin(t + i * 0.9f) * 0.12f;
                kids[i].localScale = new Vector3(baseScale[i].x * (2f - k), baseScale[i].y * k, baseScale[i].z * (2f - k));
            }
        }
    }
}
