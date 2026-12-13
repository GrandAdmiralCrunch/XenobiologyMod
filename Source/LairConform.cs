using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Makes parts of a lair model follow the terrain instead of the flat plane the model was built on, so a
    /// settlement can have large fields, roads and outlying huts on rolling ground.
    ///   conform*  (mesh objects): every vertex keeps its height above the model's base plane, but measured from
    ///             the ground under it (fields, crop rows, paths, low walls). Build them finely subdivided.
    ///   snap*     (any object): the object's pivot is moved up or down by the ground's rise relative to the site
    ///             centre (buildings and huts; give them footings below their pivot).
    /// On load every vertex sits conformLift above the sampled PQS height (safe: never inside the terrain). Then, while
    /// a vessel is within conformRefineRange, sweeps re-measure everything within ~900 m of it with raycasts against
    /// the terrain colliders (the surface actually drawn) and put those vertices conformRayLift above it - flush.
    /// LairDef keys: conformLift (default 0.25), conformRayLift (default 0.03), conformRefineRange (m, default 1500).
    /// </summary>
    public class LairConform : MonoBehaviour
    {
        class ConformMesh { public MeshFilter mf; public Vector3[] baseVerts; public float[] heightAbove; public double[] lat, lon, pqs; }
        class SnapObj { public Transform t; public Vector3 baseLocal; }

        LairInstance L;
        readonly List<ConformMesh> meshes = new List<ConformMesh>();
        readonly List<SnapObj> snaps = new List<SnapObj>();
        float timer;
        float lift = 0.25f, rayLift = 0.03f, refineRange = 1500f;

        public static void Attach(LairInstance L, GameObject go)
        {
            var c = go.AddComponent<LairConform>();
            c.L = L;
            c.lift = L.def.conformLift; c.rayLift = L.def.conformRayLift; c.refineRange = L.def.conformRefineRange;
            Vector3 up = go.transform.up; Vector3 origin = go.transform.position;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.StartsWith("conform", StringComparison.OrdinalIgnoreCase))
                {
                    var mf = t.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Mesh m = Instantiate(mf.sharedMesh); m.MarkDynamic(); mf.sharedMesh = m;    // own copy: the prefab mesh is shared
                    // garden kerbs, hedges and pool copings are solid: a collider that follows the conformed mesh
                    // (one exported with the model would stay on the flat build plane)
                    string ln = n.ToLowerInvariant();
                    // roads, paths, yards and plazas are walked on too (GitHub #6: kerbals and townsfolk sank into them)
                    if ((ln.StartsWith("conform_kerb") || (ln.StartsWith("conform_hedge") && !ln.StartsWith("conform_hedgeleaf")) || IsWalkable(ln))
                        && t.GetComponent<MeshCollider>() == null)
                    {
                        var mc = t.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = m; t.gameObject.layer = 15;
                    }
                    var cm = new ConformMesh { mf = mf, baseVerts = m.vertices };
                    cm.heightAbove = new float[cm.baseVerts.Length];
                    for (int i = 0; i < cm.baseVerts.Length; i++)
                        cm.heightAbove[i] = Vector3.Dot(t.TransformPoint(cm.baseVerts[i]) - origin, up);
                    c.meshes.Add(cm);
                }
                else if (n.StartsWith("snap", StringComparison.OrdinalIgnoreCase))
                    c.snaps.Add(new SnapObj { t = t, baseLocal = t.localPosition });
            }
            if (c.meshes.Count == 0 && c.snaps.Count == 0) { Destroy(c); return; }
            c.Apply(false);
            XenoLog.Info(string.Format("Lair {0}: conforming {1} meshes, {2} snapped objects to the terrain", L.def.name, c.meshes.Count, c.snaps.Count));
        }

        static readonly string[] Walkable = { "conform_flagstone", "conform_dirtpath", "conform_oreyard", "conform_saltcrust",
            "conform_orchardfloor", "conform_fieldstone", "conform_paving", "conform_cobble", "conform_road", "conform_path" };
        static bool IsWalkable(string ln) { foreach (var w in Walkable) if (ln.StartsWith(w)) return true; return false; }

        // ---- per-vertex ground from the real terrain colliders (NaN until a ray has hit), kept between sweeps
        readonly Dictionary<ConformMesh, double[]> rayGround = new Dictionary<ConformMesh, double[]>();
        readonly Dictionary<SnapObj, double> snapGround = new Dictionary<SnapObj, double>();
        readonly RaycastHit[] hitBuf = new RaycastHit[16];

        /// <summary>Terrain collider altitude under a point (the highest hit that is not part of the lair), or NaN.</summary>
        double RayGround(double lat, double lon)
        {
            CelestialBody b = L.body;
            double g = Geo.Terrain(b, lat, lon);
            Vector3d top = b.GetWorldSurfacePosition(lat, lon, g + 40.0);
            Vector3 down = -(Vector3)((top - b.position).normalized);
            int n = Physics.RaycastNonAlloc(top, down, hitBuf, 120f, 1 << 15, QueryTriggerInteraction.Ignore);
            double best = double.NaN; float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = hitBuf[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform) || Geo.IsHitbox(h.collider)) continue;
                if (h.distance < bestD) { bestD = h.distance; best = g + 40.0 - h.distance; }
            }
            return best;
        }

        /// <summary>Place every conform vertex and snap object from the best ground known for it: a collider hit
        /// (sits rayLift above it - flush, roads no longer ride 0.3 m over the grass) or the PQS sample (lift above it).</summary>
        void Apply(bool unused)
        {
            CelestialBody b = L.body;
            double baseAlt = L.alt + L.def.sink;                  // terrain altitude at the site centre
            Vector3 up = transform.up;
            foreach (var cm in meshes)
            {
                if (cm.mf == null) continue;
                Transform t = cm.mf.transform;
                double[] rg; rayGround.TryGetValue(cm, out rg);
                Vector3[] v = new Vector3[cm.baseVerts.Length];
                if (cm.lat == null)
                {   // where each vertex stands, and the PQS height there, never change: work them out once
                    cm.lat = new double[v.Length]; cm.lon = new double[v.Length]; cm.pqs = new double[v.Length];
                    for (int i = 0; i < v.Length; i++)
                    {
                        Vector3 w0 = t.TransformPoint(cm.baseVerts[i]);
                        cm.lat[i] = b.GetLatitude(w0); cm.lon[i] = b.GetLongitude(w0); cm.pqs[i] = Geo.Terrain(b, cm.lat[i], cm.lon[i]);
                    }
                }
                for (int i = 0; i < v.Length; i++)
                {
                    double la = cm.lat[i], lo = cm.lon[i];
                    double g = (rg != null && !double.IsNaN(rg[i])) ? rg[i] + rayLift : cm.pqs[i] + lift;
                    Vector3d target = b.GetWorldSurfacePosition(la, lo, g + cm.heightAbove[i]);
                    v[i] = t.InverseTransformPoint(target);
                }
                Mesh m = cm.mf.sharedMesh;
                m.vertices = v; m.RecalculateNormals(); m.RecalculateBounds();
                var mc = cm.mf.GetComponent<MeshCollider>();
                if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = m; }
            }
            foreach (var s in snaps)
            {
                if (s.t == null) continue;
                s.t.localPosition = s.baseLocal;
                Vector3 w = s.t.position;
                double g;
                if (!snapGround.TryGetValue(s, out g) || double.IsNaN(g)) g = Geo.Terrain(b, b.GetLatitude(w), b.GetLongitude(w));
                s.t.position = w + up * (float)(g - baseAlt);
            }
        }

        // ---- sweeps: re-measure everything near the active vessel against the colliders, a few thousand rays a frame,
        // whenever it has moved 35 m or every 20 s (terrain quads near a kerbal are rebuilt finer as it walks about).
        Vector3d lastSweepAt; float sweepClock; bool sweeping; int sweeps;
        readonly Dictionary<ConformMesh, byte[]> settled = new Dictionary<ConformMesh, byte[]>();
        const float ColliderReach = 900f;                       // beyond this PQS has no colliders worth asking
        // Terrain quads (and their colliders) are only at full detail near the vessel. A vertex measured farther out
        // sits on a coarse chord of the ground, up to a metre or two off (GitHub #6: roads and walls floating, steps
        // between vertices measured at different detail), so it is re-measured on every sweep until it has been
        // measured from close by; only close measurements may settle.
        const float FineReach = 280f;

        void Update()
        {
            if (L == null || sweeping) return;
            timer -= Time.deltaTime; sweepClock += Time.deltaTime;
            if (timer > 0f) return;
            timer = 1f;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || v.mainBody != L.body) return;
            Vector3d vp = v.GetWorldPos3D();
            if ((vp - transform.position).magnitude > refineRange) return;
            if (sweeps > 0 && (vp - lastSweepAt).magnitude < 35.0 && sweepClock < 20f) return;
            // wait until terrain colliders exist under the vessel
            Vector3 vup = (Vector3)(vp - L.body.position).normalized;
            bool terrain = false;
            int n = Physics.RaycastNonAlloc((Vector3)vp + vup * 30f, -vup, hitBuf, 200f, 1 << 15, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hitBuf[i].collider != null && !hitBuf[i].collider.transform.IsChildOf(transform) && !Geo.IsHitbox(hitBuf[i].collider)) { terrain = true; break; }
            if (!terrain) return;
            lastSweepAt = vp; sweepClock = 0f;
            StartCoroutine(Sweep(vp));
        }

        System.Collections.IEnumerator Sweep(Vector3d vp)
        {
            sweeping = true;
            float t0 = Time.realtimeSinceStartup; int rays = 0, hits = 0, budget = 0, skipped = 0;
            CelestialBody b = L.body;
            float reach2 = ColliderReach * ColliderReach, fine2 = FineReach * FineReach;
            double offSum = 0, offMax = 0; int offN = 0;
            foreach (var cm in meshes)
            {
                if (cm.mf == null) continue;
                Transform t = cm.mf.transform;
                double[] rg;
                if (!rayGround.TryGetValue(cm, out rg)) { rg = new double[cm.baseVerts.Length]; for (int i = 0; i < rg.Length; i++) rg[i] = double.NaN; rayGround[cm] = rg; }
                byte[] st;                                                           // settled: two sweeps agreed to 2 cm -> stop re-measuring
                if (!settled.TryGetValue(cm, out st) || st.Length != rg.Length) { st = new byte[rg.Length]; settled[cm] = st; }
                for (int i = 0; i < rg.Length; i++)
                {
                    if (cm.lat == null) break;
                    if (st[i] >= 2) { skipped++; continue; }
                    Vector3d w = b.GetWorldSurfacePosition(cm.lat[i], cm.lon[i], cm.pqs[i]);
                    double d2 = (w - vp).sqrMagnitude;
                    if (d2 > reach2) continue;
                    double g = RayGround(cm.lat[i], cm.lon[i]); rays++;
                    if (!double.IsNaN(g))
                    {
                        bool fine = d2 <= fine2;
                        if (fine && !double.IsNaN(rg[i]) && Math.Abs(rg[i] - g) < 0.02) { if (st[i] < 2) st[i]++; } else st[i] = 0;
                        rg[i] = g; hits++;
                        if (fine) { double o = g - cm.pqs[i]; offSum += o; offN++; if (Math.Abs(o) > Math.Abs(offMax)) offMax = o; }
                    }
                    if (++budget >= 2500) { budget = 0; yield return null; if (cm.mf == null) break; }
                }
            }
            foreach (var s in snaps)
            {
                if (s.t == null) continue;
                Vector3 w = transform.TransformPoint(s.baseLocal);          // the pivot before any snapping
                if (((Vector3d)w - vp).sqrMagnitude > reach2) continue;
                double g = RayGround(b.GetLatitude(w), b.GetLongitude(w)); rays++;
                if (double.IsNaN(g)) continue;
                hits++;
                double old;                                                      // don't nudge a building for a few cm of collider noise
                if (!snapGround.TryGetValue(s, out old) || Math.Abs(old - g) > 0.05) snapGround[s] = g;
            }
            Apply(true);
            sweeps++;
            if (sweeps <= 2 || sweeps % 10 == 0)
                XenoLog.Info(string.Format("Lair {0}: terrain conform sweep {1}: {2} rays, {3} on terrain colliders, {5} settled vertices skipped ({4:F0} ms over several frames); "
                    + "collider minus PQS height near the vessel: mean {6:F2} m, largest {7:F2} m over {8} vertices; vessel {9:F0} m from the centre",
                    L.def.name, sweeps, rays, hits, (Time.realtimeSinceStartup - t0) * 1000f, skipped,
                    offN > 0 ? offSum / offN : 0.0, offMax, offN, (vp - (Vector3d)transform.position).magnitude));
            if (rays > 50 && hits == 0)
                XenoLog.Warn("Lair " + L.def.name + ": no terrain collider found under any of " + rays + " vertices (layer 15); the settlement stays on the PQS height");
            sweeping = false;
        }
    }
}
