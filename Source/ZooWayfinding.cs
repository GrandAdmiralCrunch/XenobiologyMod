using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Wayfinding: illustrated site maps with "you are here" on big kiosks (inside the gate, at the fountain, and
    /// where the lagoon walk meets the central walk), and fingerposts at the path junctions pointing to the nearest
    /// sights with their distance. Painted with the panel canvas, built once per facility build.
    /// </summary>
    public class ZooWayfinding
    {
        readonly ZooBuilder B; readonly ZooGrounds G; readonly ZooSigns signs; readonly ZooFacilityDef f;
        readonly IDictionary<string, ZooPen> pens;
        public readonly List<Texture2D> textures = new List<Texture2D>();

        public ZooWayfinding(ZooBuilder b, ZooGrounds g, ZooSigns s, IDictionary<string, ZooPen> pens)
        { B = b; G = g; signs = s; f = ZooDefs.Facility; this.pens = pens; }

        /// <summary>Where the map boards stand (all face -z, so the map's "up" is toward the sea).</summary>
        public static readonly Vector2[] MapSpots = { new Vector2(-9f, -112f), new Vector2(0f, 64.6f), new Vector2(-8f, -6f) };

        public void Build(Transform parent)
        {
            var scen = ZooScenario.Instance;
            foreach (var spot in MapSpots)
            {
                var tex = ZooPanelPainter.Render(1024, 640, new Color(0.93f, 0.9f, 0.82f), c => DrawMap(c, spot));
                if (tex == null) continue;
                textures.Add(tex);
                signs.Board(parent, spot.x, spot.y, 0f, signs.FaceFor(tex), new Color(0.2f, 0.4f, 0.3f), 1.3f);
            }
            int posts = 0;
            foreach (var p in ZooKerbals.Signposts(G.PlainPlazas(), MapSpots))      // spaced out; the junctions left over get lamp-posts below
            {
                if (MapSpots.Any(m => (m - p).magnitude < 8f)) continue;
                if (Fingerpost(parent, p)) posts++;
            }
            XenoLog.Info("Xenozoo wayfinding: " + MapSpots.Length + " maps, " + posts + " fingerposts");
            ZooKerbals.LampPosts(G, parent);
        }

        // ------------------------------------------------------------------ landmarks

        struct Mark { public string name; public Vector2 p; }

        List<Mark> Landmarks()
        {
            var scen = ZooScenario.Instance; var l = new List<Mark>();
            int level = scen != null ? scen.Level : 1;
            foreach (var b in f.buildings)
                if (b.level <= level && b.id != "gate" && b.id != "intake") l.Add(new Mark { name = b.displayName, p = new Vector2(b.x, b.z) });
            var wings = new HashSet<string>();
            foreach (var e in f.enclosures)
            {
                if (e.kind == ZooKind.SeaPen || !string.IsNullOrEmpty(e.building)) continue;
                if (e.Wedge || e.wing == "Panorama")
                {
                    if (wings.Add(e.wing)) l.Add(new Mark { name = e.Wedge ? e.wing : "Hagenbeck Panorama", p = e.Wedge ? new Vector2(e.hubX, e.hubZ) : new Vector2(e.x, e.z) });
                    continue;
                }
                l.Add(new Mark { name = e.displayName, p = new Vector2(e.x, e.z) });
            }
            foreach (var w in G.MapLakes()) l.Add(new Mark { name = "The Lagoon", p = new Vector2(w.x, w.z) });
            foreach (var br in f.bridges) if (!string.IsNullOrEmpty(br.displayName)) l.Add(new Mark { name = br.displayName, p = new Vector2((br.x0 + br.x1) * 0.5f, (br.z0 + br.z1) * 0.5f) });
            if (f.skyfari != null && level >= f.skyfari.level) foreach (var st in f.skyfari.stations) l.Add(new Mark { name = "Skyfari", p = st });
            var sea = f.enclosures.FirstOrDefault(e => e.kind == ZooKind.SeaPen);
            if (sea != null && scen != null && scen.Unlocked(sea)) l.Add(new Mark { name = "Sea Pen Tunnel", p = new Vector2(f.portalX, f.front - 3f) });
            l.Add(new Mark { name = "Exit", p = new Vector2(0f, -f.back + 4f) });
            return l;
        }

        bool Fingerpost(Transform parent, Vector2 at)
        {
            var picks = new List<Mark>();
            // each landmark moved to a point along the first path of the walk there, at the walking distance: the arm points
            // the way the path goes and gives the distance along it; exhibits not built yet are left out (ZooKerbals.Walked)
            foreach (var m in ((List<Mark>)ZooKerbals.Walked(Landmarks(), at, G)).OrderBy(m => (m.p - at).sqrMagnitude))
            {
                float d = (m.p - at).magnitude;
                if (d < 14f || d > 250f || picks.Any(q => q.name == m.name)) continue;
                float a = Mathf.Atan2(m.p.x - at.x, m.p.y - at.y);
                if (picks.Any(q => Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, Mathf.Atan2(q.p.x - at.x, q.p.y - at.y) * Mathf.Rad2Deg)) < 40f)) continue;
                picks.Add(m);
                if (picks.Count == 3) break;
            }
            if (picks.Count == 0) return false;
            var g = B.Group("fingerpost", parent).transform;
            Material green = ZooMat.Solid(new Color(0.12f, 0.26f, 0.2f)), gold = ZooMat.Solid(new Color(0.82f, 0.64f, 0.26f));
            B.Cylinder(g, "post", at.x, 0f, at.y, 0.14f, 3.0f, green);
            B.Cylinder(g, "postFoot", at.x, 0f, at.y, 0.3f, 0.3f, green);
            B.Sphere(g, "finial", new Vector3(at.x, 3.1f, at.y), 0.2f, gold);
            for (int i = 0; i < picks.Count; i++)
            {
                var m = picks[i];
                float d = (m.p - at).magnitude;
                string label = m.name + "   " + (Mathf.Round(d / 5f) * 5f).ToString("0") + " m";
                var tex = ZooPanelPainter.Render(512, 96, new Color(0.12f, 0.26f, 0.2f), c =>
                {
                    ZooPanelPainter.Rect(c, 0.04f, 0.08f, 5.25f, 0.84f, new Color(0.15f, 0.31f, 0.24f), 0.9f);
                    ZooPanelPainter.Text(c, "<b>" + label + "</b>", 0.25f, 0.82f, 0.62f, new Color(0.96f, 0.92f, 0.8f), 4.9f, false, FontStyle.Normal, 1);
                });
                if (tex == null) continue;
                textures.Add(tex);
                Vector2 dir = (m.p - at).normalized;
                float h = 2.65f - i * 0.36f;
                Vector3 dirL = B.P(dir.x, 0f, dir.y).normalized;
                var arm = new GameObject("arm"); arm.transform.SetParent(g, false);
                arm.transform.localPosition = B.P(at.x + dir.x * 0.78f, h, at.y + dir.y * 0.78f);
                arm.transform.localRotation = Quaternion.LookRotation(Vector3.Cross(dirL, Vector3.up), Vector3.up);
                var face = signs.FaceFor(tex);
                Prim(arm.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(1.3f, 0.26f, 0.05f), green);
                Prim(arm.transform, PrimitiveType.Cube, new Vector3(0.68f, 0f, 0f), new Vector3(0.19f, 0.19f, 0.05f), green, new Vector3(0f, 0f, 45f));   // the point
                Prim(arm.transform, PrimitiveType.Quad, new Vector3(-0.02f, 0f, -0.027f), new Vector3(1.24f, 0.233f, 1f), face);
                Prim(arm.transform, PrimitiveType.Quad, new Vector3(0.02f, 0f, 0.027f), new Vector3(1.24f, 0.233f, 1f), face, new Vector3(0f, 180f, 0f));
            }
            return true;
        }

        static void Prim(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Vector3? euler = null)
        {
            var g = GameObject.CreatePrimitive(t);
            UnityEngine.Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            if (euler.HasValue) g.transform.localRotation = Quaternion.Euler(euler.Value);
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        // ------------------------------------------------------------------ the map

        /// <summary>Is the ground just beyond the seawall under water? (A zoo sited by lat/lon can stand inland.)</summary>
        static bool SeaBeyondWall()
        {
            try
            {
                ZooSite s = ZooFacility.Instance != null ? ZooFacility.Instance.site : null;
                return s == null || s.TerrainY(0.0, ZooDefs.Facility.front + 15.0) < s.SeaY;
            }
            catch (Exception) { return true; }
        }

        void DrawMap(ZooPanelPainter.Ctx c, Vector2 here)
        {
            ZooKerbals.MapWalks(c);      // the walks through the halls
            var scen = ZooScenario.Instance;
            Color ink = new Color(0.16f, 0.18f, 0.16f), band = new Color(0.14f, 0.3f, 0.23f);
            ZooPanelPainter.Rect(c, 0f, 0.885f, 1.6f, 0.115f, band, 0.9f);
            ZooPanelPainter.Text(c, "<b>" + f.title.ToUpperInvariant() + "</b>", 0.04f, 0.975f, 0.05f, new Color(0.97f, 0.94f, 0.84f), 1.1f, false, FontStyle.Normal, 1);
            ZooPanelPainter.Text(c, "VISITOR MAP", 1.56f, 0.968f, 0.03f, new Color(0.85f, 0.9f, 0.82f), 0.4f, true);
            float hw = f.halfWidth, z0 = -f.back, z1 = f.front + 22f;
            float ox = 0.04f, oy = 0.04f, mw = 0.96f, mh = 0.82f;
            float s = Mathf.Min(mw / (hw * 2f), mh / (z1 - z0));
            ox += (mw - hw * 2f * s) * 0.5f;
            Func<float, float, Vector2> M = (x, z) => new Vector2(ox + (x + hw) * s, oy + (z - z0) * s);
            // sea (or, where the zoo stands inland, more ground), plateau
            bool sea = SeaBeyondWall();
            ZooPanelPainter.Poly(c, new[] { M(-hw, f.front), M(hw, f.front), M(hw, z1), M(-hw, z1) }, sea ? new Color(0.55f, 0.75f, 0.86f) : new Color(0.74f, 0.79f, 0.62f), 0.85f);
            ZooPanelPainter.Poly(c, new[] { M(-hw, z0), M(hw, z0), M(hw, f.front), M(-hw, f.front) }, new Color(0.82f, 0.86f, 0.7f), 0.85f);
            // water
            foreach (var w in G.MapLakes()) ZooPanelPainter.Disc(c, M(w.x, w.z), w.radius * s, new Color(0.45f, 0.66f, 0.8f), 0.8f, 32);
            foreach (var st in G.MapStreams()) for (int i = 0; i + 1 < st.Count; i++) ZooPanelPainter.Line(c, M(st[i].x, st[i].y), M(st[i + 1].x, st[i + 1].y), 4f * s, new Color(0.45f, 0.66f, 0.8f), 0.8f);
            // paths
            Color path = new Color(0.97f, 0.95f, 0.9f);
            var widths = G.MapSegmentWidths().ToList(); int k = 0;
            foreach (var p in G.MapSegments()) ZooPanelPainter.Line(c, M(p.x, p.y), M(p.z, p.w), Mathf.Max(0.006f, widths[k++] * s), path, 0.75f);
            foreach (var r in G.MapRings())
            {
                var a = new List<Vector2>(); var b = new List<Vector2>();
                for (int i = 0; i <= 48; i++) { float t = i * Mathf.PI * 2f / 48f; Vector2 d = new Vector2(Mathf.Sin(t), Mathf.Cos(t)); a.Add(M(r.x + d.x * (r.z - r.w * 0.5f), r.y + d.y * (r.z - r.w * 0.5f))); b.Add(M(r.x + d.x * (r.z + r.w * 0.5f), r.y + d.y * (r.z + r.w * 0.5f))); }
                ZooPanelPainter.Band(c, a, b, path, 0.75f);
            }
            // buildings
            foreach (var bd in f.buildings)
            {
                if (scen != null && bd.level > scen.Level) continue;      // not built yet: not on the map
                Vector2 a = M(bd.x - bd.width * 0.5f, bd.z - bd.length * 0.5f), b = M(bd.x + bd.width * 0.5f, bd.z + bd.length * 0.5f);
                ZooPanelPainter.Rect(c, a.x, a.y, b.x - a.x, b.y - a.y, new Color(0.62f, 0.56f, 0.46f), 0.7f);
                ZooPanelPainter.Rect(c, a.x + 0.003f, a.y + 0.003f, b.x - a.x - 0.006f, b.y - a.y - 0.006f, new Color(0.93f, 0.86f, 0.68f), 0.69f);
            }
            // enclosures, numbered
            int n = 0;
            var legend = new List<KeyValuePair<string, Color>>();
            foreach (var e in f.enclosures)
            {
                if (e.kind == ZooKind.SeaPen) continue;
                if (scen != null && !scen.Unlocked(e)) continue;      // not built yet: neither drawn, numbered nor listed
                bool open = scen == null || scen.Unlocked(e);
                Color col = open ? Color.Lerp(ZooSigns.Accent(e), Color.white, 0.25f) : new Color(0.7f, 0.7f, 0.68f);
                Vector2 mid;
                if (e.Wedge)
                {
                    var a = new List<Vector2>(); var b = new List<Vector2>();
                    for (int i = 0; i <= 10; i++) { float t = (e.angle - e.span * 0.5f + e.span * i / 10f) * Mathf.Deg2Rad; Vector2 d = new Vector2(Mathf.Sin(t), Mathf.Cos(t)); a.Add(M(e.hubX + d.x * e.innerRadius, e.hubZ + d.y * e.innerRadius)); b.Add(M(e.hubX + d.x * e.outerRadius, e.hubZ + d.y * e.outerRadius)); }
                    ZooPanelPainter.Band(c, a, b, col, 0.65f);
                    mid = M(e.Middle.x, e.Middle.y);
                }
                else if (e.Circular) { ZooPanelPainter.Disc(c, M(e.x, e.z), e.radius * s, col, 0.65f); mid = M(e.x, e.z); }
                else
                {
                    Vector2 a = M(e.x - e.width * 0.5f, e.z - e.length * 0.5f), b = M(e.x + e.width * 0.5f, e.z + e.length * 0.5f);
                    ZooPanelPainter.Rect(c, a.x, a.y, b.x - a.x, b.y - a.y, col, string.IsNullOrEmpty(e.building) ? 0.65f : 0.6f);
                    if (e.Terrace) { Vector2 m0 = M(e.x - e.width * 0.5f, e.z - e.length * 0.5f - e.moat); ZooPanelPainter.Rect(c, m0.x, m0.y, b.x - a.x, e.moat * s, new Color(0.45f, 0.66f, 0.8f), 0.65f); }
                    mid = M(e.x, e.z);
                }
                n++;
                if (!string.IsNullOrEmpty(e.building)) { legend.Add(new KeyValuePair<string, Color>(e.displayName, col)); continue; }   // hall exhibits: legend only
                string num = n.ToString();
                ZooPanelPainter.Disc(c, mid, 0.011f, new Color(0.15f, 0.16f, 0.15f), 0.6f, 12);
                ZooPanelPainter.Text(c, "<b>" + num + "</b>", mid.x - 0.0045f * num.Length, mid.y + 0.0075f, 0.015f, Color.white, 0.05f);
                legend.Add(new KeyValuePair<string, Color>(num + "  " + e.displayName, col));
            }
            // bridges, Skyfari
            foreach (var br in G.MapBridges()) ZooPanelPainter.Line(c, M(br.x, br.y), M(br.z, br.w), 0.009f, new Color(0.55f, 0.25f, 0.15f), 0.6f);
            if (f.skyfari != null && (scen == null || scen.Level >= f.skyfari.level))
            {
                var pts = new List<Vector2> { f.skyfari.stations[0] }; pts.AddRange(f.skyfari.towers); pts.Add(f.skyfari.stations[1]);
                for (int i = 0; i + 1 < pts.Count; i++) ZooPanelPainter.Line(c, M(pts[i].x, pts[i].y), M(pts[i + 1].x, pts[i + 1].y), 0.004f, new Color(0.9f, 0.45f, 0.1f), 0.55f);
            }
            // you are here
            Vector2 h = M(here.x, here.y);
            ZooPanelPainter.Disc(c, h, 0.02f, Color.white, 0.5f, 16);
            ZooPanelPainter.Disc(c, h, 0.015f, new Color(0.85f, 0.12f, 0.1f), 0.49f, 16);
            ZooPanelPainter.Rect(c, h.x + 0.022f, h.y - 0.014f, 0.15f, 0.03f, new Color(0.85f, 0.12f, 0.1f), 0.49f);
            ZooPanelPainter.Text(c, "<b>YOU ARE HERE</b>", h.x + 0.028f, h.y + 0.011f, 0.019f, Color.white, 0.14f);
            if (sea) ZooPanelPainter.Text(c, "SEA", M(-hw + 6f, z1 - 4f).x, M(0f, z1 - 4f).y, 0.022f, new Color(0.2f, 0.35f, 0.5f), 0.2f);
            // the legend
            float lx = 1.05f, ly = 0.86f, lh = Mathf.Min(0.024f, 0.8f / Mathf.Max(1, legend.Count));
            foreach (var kv in legend)
            {
                ZooPanelPainter.Rect(c, lx, ly - lh * 0.85f, lh * 0.7f, lh * 0.7f, kv.Value, 0.6f);
                ZooPanelPainter.Text(c, kv.Key, lx + lh, ly, lh * 0.82f, ink, 0.5f, false, FontStyle.Normal, 1);
                ly -= lh;
            }
        }
    }
}
