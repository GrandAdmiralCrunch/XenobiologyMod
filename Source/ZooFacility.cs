using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>The zoo's ground frame: an origin on the plateau and a heading toward the sea.
    /// Site coordinates: x right, y up from the plateau top, z toward the sea (metres).</summary>
    public class ZooSite
    {
        public CelestialBody body;
        public double lat, lon, heading, alt;       // alt = plateau top above sea level
        public bool hasPen; public double penLat, penLon;
        public double SeaY { get { return -alt; } }

        public void ToLocal(double la, double lo, double al, out double x, out double y, out double z)
        {
            double n, e; Geo.Delta(body, lat, lon, la, lo, out n, out e);
            double h = heading * Geo.Deg2Rad;
            z = n * Math.Cos(h) + e * Math.Sin(h);
            x = e * Math.Cos(h) - n * Math.Sin(h);
            y = al - alt;
        }

        public void FromLocal(double x, double z, out double la, out double lo)
        {
            double h = heading * Geo.Deg2Rad;
            double n = z * Math.Cos(h) - x * Math.Sin(h), e = z * Math.Sin(h) + x * Math.Cos(h);
            la = lat; lo = lon;
            Geo.Offset(body, ref la, ref lo, n, e);
        }

        public double TerrainY(double x, double z)
        {
            double la, lo; FromLocal(x, z, out la, out lo);
            return Geo.Terrain(body, la, lo) - alt;
        }

        public Vector2 PenLocal
        {
            get { double x, y, z; ToLocal(penLat, penLon, 0, out x, out y, out z); return new Vector2((float)x, (float)z); }
        }

        /// <summary>Finds (once per save) a flat-topped coastal site near KSC with deep water offshore.</summary>
        public static ZooSite Resolve(ZooScenario s, ZooFacilityDef f)
        {
            CelestialBody b = FlightGlobals.Bodies.FirstOrDefault(x => x.name == f.body || x.bodyName == f.body) ?? FlightGlobals.GetHomeBody();
            if (b == null || b.pqsController == null) return null;
            var site = new ZooSite { body = b };
            if (s.siteKnown)
            {
                site.lat = s.siteLat; site.lon = s.siteLon; site.heading = s.siteHeading; site.alt = s.siteAlt;
                site.penLat = s.penLat; site.penLon = s.penLon; site.hasPen = !double.IsNaN(s.penLat);
                return site;
            }
            double kLat = -0.0972, kLon = -74.5577;
            try { if (SpaceCenter.Instance != null && b == FlightGlobals.GetHomeBody()) { kLat = SpaceCenter.Instance.Latitude; kLon = SpaceCenter.Instance.Longitude; } } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooFacility:59", swallowedEx); }

            if (!double.IsNaN(f.lat) && !double.IsNaN(f.lon))
            {
                site.lat = f.lat; site.lon = f.lon; site.heading = double.IsNaN(f.heading) ? f.searchHeading : f.heading;
            }
            else
            {
                double h = f.searchHeading * Geo.Deg2Rad, shoreD = double.NaN;
                bool sawLand = false;
                for (double d = f.minDistance * 0.5; d <= f.maxDistance; d += 20)
                {
                    double la = kLat, lo = kLon; Geo.Offset(b, ref la, ref lo, Math.Cos(h) * d, Math.Sin(h) * d);
                    double t = Geo.Terrain(b, la, lo);
                    if (t > 1.0) sawLand = true;
                    if (d >= f.minDistance && sawLand && t < -0.5) { shoreD = d; break; }
                }
                if (double.IsNaN(shoreD)) shoreD = f.minDistance + f.front + 20;     // no coast found: an inland site, no sea pen
                double back = shoreD - f.front - 12;
                site.lat = kLat; site.lon = kLon; Geo.Offset(b, ref site.lat, ref site.lon, Math.Cos(h) * back, Math.Sin(h) * back);
                site.heading = f.searchHeading;
            }

            // plateau top: just above the highest ground under the footprint (never below 1.4 m above the sea)
            double top = -1e9;
            site.alt = 0;
            for (float x = -f.halfWidth; x <= f.halfWidth + 0.1f; x += 25f)
                for (float z = -f.back; z <= f.front + 0.1f; z += 25f)
                    top = Math.Max(top, site.TerrainY(x, z));
            site.alt = Math.Max(1.4, top + 0.4);

            // the sea pen: deep enough for the tunnel ring all the way round, and far enough out for the ramp
            double need = f.tunnelDepth + f.tunnelRadius + 2.5;
            double rampLen = (site.alt + f.tunnelDepth) / Math.Tan(f.tunnelSlope * Geo.Deg2Rad) + 10.0;
            site.hasPen = false;
            for (double zq = f.front + 8; zq < f.front + 1800; zq += 10)
            {
                if (zq - f.front < rampLen) continue;
                double cz = zq + f.ringRadius;
                bool ok = true;
                for (int i = 0; i < 16 && ok; i++)
                {
                    double a = i * Math.PI * 2 / 16;
                    double y = site.TerrainY(Math.Sin(a) * (f.ringRadius + f.tunnelRadius), cz + Math.Cos(a) * (f.ringRadius + f.tunnelRadius)) + site.alt;
                    if (y > -need) ok = false;
                }
                if (ok && site.TerrainY(0, cz) + site.alt > -need) ok = false;
                if (!ok) continue;
                site.FromLocal(0, cz, out site.penLat, out site.penLon);
                site.hasPen = true;
                break;
            }
            if (!site.hasPen) { site.penLat = double.NaN; site.penLon = double.NaN; }

            s.siteKnown = true;
            s.siteLat = site.lat; s.siteLon = site.lon; s.siteHeading = site.heading; s.siteAlt = site.alt;
            s.penLat = site.penLat; s.penLon = site.penLon;
            XenoLog.Info(string.Format("Xenozoo site: {0:F5}, {1:F5} heading {2:F0}, plateau {3:F1} m{4}", site.lat, site.lon, site.heading, site.alt,
                site.hasPen ? string.Format(", sea pen at {0:F5}, {1:F5}", site.penLat, site.penLon) : ", no deep water found (no sea pen)"));
            return site;
        }
    }

    /// <summary>Runtime geometry of one enclosure (site frame), used to keep its residents inside.</summary>
    public class ZooPen
    {
        public ZooEnclosureDef def;
        public ZooSite site;
        public double cx, cz, centerLat, centerLon;
        public bool circular; public double radius, halfW, halfL;
        public bool wedge; public double hubX, hubZ, r0, r1, aMid, aHalf;   // wedge: radians, bearing from +z toward +x
        public double floorY;
        public bool hasCeiling; public double ceilingH;  // above floor
        public bool dome;                              // ceiling follows a dome (else flat)
        public bool water, tank; public double waterTop, waterBottom;
        public bool reversedLight;                     // Night House: keepers swap day and night so visitors see the animals awake

        public float Margin(LifeformDef d)
        {
            double room = circular ? radius : wedge ? (r1 - r0) * 0.5 : Math.Min(halfW, halfL);
            return 0.4f + Mathf.Min(d.size * 0.5f, (float)room * 0.45f);
        }

        public double CeilingAt(double dx, double dz)
        {
            if (!dome) return floorY + ceilingH;
            double r = Math.Sqrt(dx * dx + dz * dz) / Math.Max(0.1, radius);
            return floorY + ceilingH * Math.Sqrt(Math.Max(0.0, 1.0 - r * r));
        }

        static double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        public bool ContainsLocal(double x, double z, double grow)
        {
            if (wedge)
            {
                double dx = x - hubX, dz = z - hubZ, r = Math.Sqrt(dx * dx + dz * dz);
                if (r < r0 - grow || r > r1 + grow) return false;
                return Math.Abs(Wrap(Math.Atan2(dx, dz) - aMid)) * Math.Max(r, 1.0) < aHalf * Math.Max(r, 1.0) + grow;
            }
            double ex = x - cx, ez = z - cz;
            if (circular) return ex * ex + ez * ez < (radius + grow) * (radius + grow);
            return Math.Abs(ex) < halfW + grow && Math.Abs(ez) < halfL + grow;
        }

        /// <summary>Pulls a site-frame point inside the footprint (shrunk by margin). True if it had to move.</summary>
        public bool ClampLocal(ref double x, ref double z, double margin)
        {
            if (wedge)
            {
                double dx = x - hubX, dz = z - hubZ, r = Math.Sqrt(dx * dx + dz * dz), a = Wrap(Math.Atan2(dx, dz) - aMid);
                double rLo = r0 + margin, rHi = Math.Max(rLo + 0.2, r1 - margin);
                double rc = Math.Max(rLo, Math.Min(rHi, r));
                double lim = Math.Max(0.01, aHalf - margin / Math.Max(1.0, rc));
                double ac = Math.Max(-lim, Math.Min(lim, a));
                if (rc == r && ac == a) return false;
                x = hubX + Math.Sin(aMid + ac) * rc; z = hubZ + Math.Cos(aMid + ac) * rc;
                return true;
            }
            double ex = x - cx, ez = z - cz;
            bool moved = false;
            if (circular)
            {
                double r = Math.Sqrt(ex * ex + ez * ez), lim = Math.Max(0.4, radius - margin);
                if (r > lim) { double k = lim * 0.995 / r; ex *= k; ez *= k; moved = true; }
            }
            else
            {
                double hx = Math.Max(0.3, halfW - margin), hz = Math.Max(0.3, halfL - margin);
                if (ex > hx) { ex = hx; moved = true; } else if (ex < -hx) { ex = -hx; moved = true; }
                if (ez > hz) { ez = hz; moved = true; } else if (ez < -hz) { ez = -hz; moved = true; }
            }
            x = cx + ex; z = cz + ez;
            return moved;
        }

        public bool ContainsWorld(Vector3d world, double grow)
        {
            double la = site.body.GetLatitude(world), lo = site.body.GetLongitude(world), x, y, z;
            site.ToLocal(la, lo, 0, out x, out y, out z);
            return ContainsLocal(x, z, grow);
        }

        public void RandomPoint(System.Random rng, double margin, out double la, out double lo)
        {
            double x, z;
            if (wedge)
            {
                double r = r0 + margin + rng.NextDouble() * Math.Max(0.2, r1 - r0 - 2 * margin), a = aMid + (rng.NextDouble() * 2 - 1) * Math.Max(0.01, aHalf - margin / Math.Max(1.0, r));
                x = hubX + Math.Sin(a) * r; z = hubZ + Math.Cos(a) * r;
            }
            else if (circular) { double r = Math.Sqrt(rng.NextDouble()) * Math.Max(0.2, radius - margin), a = rng.NextDouble() * Math.PI * 2; x = cx + Math.Sin(a) * r; z = cz + Math.Cos(a) * r; }
            else { x = cx + (rng.NextDouble() * 2 - 1) * Math.Max(0.2, halfW - margin); z = cz + (rng.NextDouble() * 2 - 1) * Math.Max(0.2, halfL - margin); }
            site.FromLocal(x, z, out la, out lo);
        }

        /// <summary>The point just inside this pen's fence nearest a target (lat, lon).</summary>
        public void FencePointToward(CreatureController c, double tLat, double tLon, out double la, out double lo)
        {
            double tx, ty, tz; site.ToLocal(tLat, tLon, 0, out tx, out ty, out tz);
            double m = Margin(c.def) + 0.3;
            ClampLocal(ref tx, ref tz, m);
            site.FromLocal(tx, tz, out la, out lo);
        }
    }

    /// <summary>A walk-through glass tube (site frame centre line).</summary>
    public class ZooTube
    {
        public readonly List<Vector3> path = new List<Vector3>();
        public float radius; public bool loop;

        public bool Inside(Vector3 p, float shrink)
        {
            int n = path.Count, segs = loop ? n : n - 1;
            float r2 = (radius - shrink) * (radius - shrink);
            for (int i = 0; i < segs; i++)
            {
                Vector3 a = path[i], b = path[(i + 1) % n], ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                if ((a + ab * t - p).sqrMagnitude < r2) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// The Xenozoo in the world: builds the facility for its current level beside KSC (in the Space Center and
    /// in flight), opens the zoo window when it is clicked at KSC, and in flight keeps the enclosures populated with
    /// their residents, runs feeding shows and predator/prey reactions, and keeps kerbals dry in the glass tunnels.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class ZooFacility : MonoBehaviour
    {
        public static ZooFacility Instance { get; private set; }
        public ZooSite site;
        public readonly Dictionary<string, ZooPen> pens = new Dictionary<string, ZooPen>();
        public readonly List<ZooTube> tubes = new List<ZooTube>();
        GameObject root, signs, holos;
        ZooBuilder builder;
        ZooGrounds grounds;
        ZooSigns signMaker;
        readonly List<Texture2D> wayTextures = new List<Texture2D>();
        ZooVisitors visitors;
        int builtLevel = -1;
        bool dirtySigns, dirtyBuild;
        readonly HashSet<Collider> myColliders = new HashSet<Collider>();
        readonly Dictionary<string, CreatureController> live = new Dictionary<string, CreatureController>();
        readonly List<CreatureController> feeders = new List<CreatureController>();
        static readonly HashSet<Part> dryKerbals = new HashSet<Part>();
        readonly System.Random rng = new System.Random();
        float syncTimer, neighbourTimer;
        bool residentsOut;
        const double ActiveRange = 1700, CullRange = 30000;

        bool SceneOk { get { return HighLogic.LoadedScene == GameScenes.SPACECENTER || HighLogic.LoadedSceneIsFlight; } }

        void Awake()
        {
            if (!SceneOk || !XenoSettings.XenozooEnabled) { Destroy(this); return; }
            Instance = this;
        }

        IEnumerator Start()
        {
            ZooScenario.OnChanged += OnZooChanged;
            if (HighLogic.LoadedSceneIsFlight) TimingManager.FixedUpdateAdd(TimingManager.TimingStage.Early, TunnelTick);
            // wait for the scenario, the database and the planet
            for (int i = 0; i < 600; i++)
            {
                if (ZooScenario.Instance != null && XenoDatabase.Loaded && FlightGlobals.Bodies != null && FlightGlobals.Bodies.Count > 0
                    && (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ready)) break;
                yield return null;
            }
            yield return null;
            if (ZooScenario.Instance == null) yield break;
            ZooDefs.Ensure();
            try
            {
                site = ZooSite.Resolve(ZooScenario.Instance, ZooDefs.Facility);
                if (site != null) Build();
            }
            catch (Exception e) { XenoLog.Error("Xenozoo build failed: " + e); }
        }

        void OnDestroy()
        {
            ZooScenario.OnChanged -= OnZooChanged;
            if (HighLogic.LoadedSceneIsFlight) TimingManager.FixedUpdateRemove(TimingManager.TimingStage.Early, TunnelTick);
            foreach (Part p in dryKerbals.ToList()) RestoreBuoyancy(p);
            dryKerbals.Clear();
            DespawnAll();
            Teardown();
            if (Instance == this) Instance = null;
        }

        void OnZooChanged()
        {
            dirtySigns = true;
            if (ZooScenario.Instance != null && ZooScenario.Instance.Level != builtLevel) dirtyBuild = true;
        }

        // ================================================================== build

        void Teardown()
        {
            foreach (var c in myColliders) Geo.ProbeIgnore.Remove(c);
            myColliders.Clear();
            if (root != null) Destroy(root);
            root = null; signs = null; holos = null; grounds = null; pens.Clear(); tubes.Clear();
            if (signMaker != null) signMaker.Forget();
            foreach (var t in wayTextures) if (t != null) Destroy(t);
            wayTextures.Clear();
            signMaker = null;
        }

        public void Rebuild() { dirtyBuild = true; }

        void Build()
        {
            Teardown();
            var f = ZooDefs.Facility; var scen = ZooScenario.Instance; var b = site.body;
            int level = scen.Level;
            builtLevel = level;
            root = new GameObject("Xenozoo");
            Vector3 up, north, east;
            Geo.Frame(b, site.lat, site.lon, out up, out north, out east);
            double h = site.heading * Geo.Deg2Rad;
            Vector3 fwd = north * (float)Math.Cos(h) + east * (float)Math.Sin(h);
            Vector3 right = -north * (float)Math.Sin(h) + east * (float)Math.Cos(h);
            root.transform.position = b.GetWorldSurfacePosition(site.lat, site.lon, site.alt);
            root.transform.rotation = Quaternion.LookRotation(fwd, up);
            float sx = Vector3.Dot(root.transform.right, right) >= 0f ? 1f : -1f;
            // not a child of the planet's PQS (whose origin is the planet's centre: decimetre float steps out here), but a
            // top-level object that ZooPlace keeps at the site's exact position
            ZooPlace.Adopt(root.transform, b.pqsController != null ? b.pqsController.transform : b.transform, true, site.body, site.lat, site.lon, site.alt, site.heading);
            builder = new ZooBuilder(root.transform, sx);
            var B = builder;

            // ---- the plateau
            float depth = (float)Math.Max(40.0, site.alt + 30.0);
            B.Box(null, "plateau", 0f, -depth * 0.5f, (f.front - f.back) * 0.5f, f.halfWidth * 2f, depth, f.front + f.back, ZooMat.Solid(ZooMat.Concrete), true, true);
            var paths = B.Group("seawall");

            // ---- every enclosure's footprint first: the grounds keep their paths' furniture out of them
            foreach (var e in f.enclosures) if (e.kind != ZooKind.SeaPen) pens[e.id] = MakePen(e);
            var seaDef = f.enclosures.FirstOrDefault(e => e.kind == ZooKind.SeaPen);
            if (seaDef != null && site.hasPen) pens[seaDef.id] = MakeSeaPen(seaDef);

            // ---- the grounds: paths, kerbs, verges, plazas, water, bridges, lamps, benches, trees
            grounds = new ZooGrounds(B, f, site, pens.Values.ToList());
            try
            {
                foreach (var pen in pens.Values) { float sxp, szp, yaw; SignSpot(pen, out sxp, out szp, out yaw); grounds.Reserve(new Vector2(sxp, szp), 3.2f); }
                foreach (var m in ZooWayfinding.MapSpots) grounds.Reserve(m, 2.4f);
                grounds.Build();
                wayTextures.AddRange(grounds.postBatchTextures);
            }
            catch (Exception e) { XenoLog.Error("Xenozoo grounds: " + e); }
            // seawall railing
            float pierX = Mathf.Abs(f.portalX) + 12f;
            for (float x = -f.halfWidth + 2f; x < f.halfWidth - 2f; x += 4f)
                if (Mathf.Abs(x + 2f - f.portalX) > 5f && Mathf.Abs(x + 2f - pierX) > 4f) B.Beam(paths.transform, "seaRail", new Vector3(x, 1.0f, f.front - 0.4f), new Vector3(x + 4f, 1.0f, f.front - 0.4f), 0.08f, ZooMat.Solid(ZooMat.Steel));

            // ---- buildings
            foreach (var bd in f.buildings) if (bd.level <= level) BuildBuilding(bd);

            // ---- enclosures
            foreach (var e in f.enclosures)
            {
                ZooPen pen;
                if (e.kind == ZooKind.SeaPen || !pens.TryGetValue(e.id, out pen)) continue;
                try { if (scen.Unlocked(e)) BuildEnclosure(e, pen); else BuildFoundation(e); }
                catch (Exception ex) { XenoLog.Error("Xenozoo enclosure " + e.id + ": " + ex); }
            }
            // ---- the sea pen, pier and tunnels
            ZooPen seaPen;
            if (seaDef != null && pens.TryGetValue(seaDef.id, out seaPen) && scen.Unlocked(seaDef)) BuildSeaPen(seaDef, seaPen);

            // thousands of bars, posts and ribs: batch them (the root can still move with the planet)
            try { ZooKerbals.Combine(root); } catch (Exception e) { XenoLog.Warn("Xenozoo: static batching failed: " + e.Message); }
            // fountain jets and waterfalls move, so they come after the batch
            if (grounds != null) foreach (var a in grounds.postBatch) { try { a(); } catch (Exception e) { XenoLog.Warn("Xenozoo: " + e.Message); } }
            signs = B.Group("signs");
            holos = B.Group("holograms");
            signMaker = new ZooSigns(B, this) { blocked = (p, g) => grounds != null && grounds.Blocked(p, g) };
            BuildSigns();
            // maps and fingerposts, then the visitors who read them
            if (grounds != null)
            {
                try
                {
                    var wf = B.Group("wayfinding");
                    var way = new ZooWayfinding(B, grounds, signMaker, pens);
                    way.Build(wf.transform);
                    wayTextures.AddRange(way.textures);
                    ZooKerbals.Combine(wf);
                }
                catch (Exception e) { XenoLog.Error("Xenozoo wayfinding: " + e); }
                try
                {
                    var stops = new List<Vector4>();
                    foreach (var pen in pens.Values)
                    {
                        if (pen.def.kind == ZooKind.SeaPen || !string.IsNullOrEmpty(pen.def.building)) continue;
                        float sxp, szp, yaw; SignSpot(pen, out sxp, out szp, out yaw);
                        stops.Add(new Vector4(sxp, szp, (float)pen.cx, (float)pen.cz));
                    }
                    var lg = B.Group("nightLights");
                    var nl = lg.AddComponent<ZooNightLights>();
                    nl.body = site.body; nl.lat = site.lat; nl.lon = site.lon;
                    foreach (var pz in grounds.PlazasBySize().Take(ZooDefs.Facility.nightLights)) nl.Add(B.P(pz.x, 6f, pz.y), Mathf.Max(18f, pz.z * 3.2f));
                    var vg = B.Group("visitors");
                    visitors = vg.AddComponent<ZooVisitors>();
                    visitors.Init(B, grounds, site, stops);
                }
                catch (Exception e) { XenoLog.Error("Xenozoo visitors: " + e); }
            }
            // moving parts are built after the batching: the Skyfari (aerial tram)
            if (f.skyfari != null && level >= f.skyfari.level)
                try { ZooSkyfari.Build(root, B, f.skyfari); ZooModels.Skyfari(root); foreach (var c in root.GetComponentsInChildren<Collider>(true)) myColliders.Add(c); }
                catch (Exception e) { XenoLog.Error("Xenozoo Skyfari: " + e); }
            dirtyBuild = false;
            foreach (var c in B.colliders) myColliders.Add(c);
            XenoLog.Info(string.Format("Xenozoo built: level {0}, {1} enclosures, {2} tunnels, {3} colliders", level, pens.Count, tubes.Count, myColliders.Count));
        }

        void BuildBuilding(ZooBuildingDef bd)
        {
            var B = builder;
            var g = B.Group("bld_" + bd.id);
            if (TryModel(g.transform, bd.model, bd.x, bd.z, bd.yaw)) return;
            var floor = ZooMat.Solid(new Color(0.55f, 0.53f, 0.5f));
            B.Box(g.transform, "floor", bd.x, 0.1f, bd.z, bd.width, 0.2f, bd.length, floor, true, true);
            // an open pavilion: pillars, a roof, a fascia band; visitors walk straight in
            float hw = bd.width * 0.5f - 0.4f, hl = bd.length * 0.5f - 0.4f;
            var pil = ZooMat.Solid(bd.color);
            for (float x = -hw; x <= hw + 0.01f; x += Mathf.Max(4f, bd.width / Mathf.Ceil(bd.width / 8f)))
            {
                B.Box(g.transform, "pillar", bd.x + x, bd.height * 0.5f, bd.z - hl, 0.5f, bd.height, 0.5f, pil, true);
                B.Box(g.transform, "pillar", bd.x + x, bd.height * 0.5f, bd.z + hl, 0.5f, bd.height, 0.5f, pil, true);
            }
            B.Box(g.transform, "roof", bd.x, bd.height + 0.25f, bd.z, bd.width + 1.2f, 0.5f, bd.length + 1.2f, ZooMat.Solid(ZooMat.Roof), true, true);
            B.Box(g.transform, "fascia", bd.x, bd.height - 0.3f, bd.z - bd.length * 0.5f - 0.55f, bd.width + 1.2f, 0.7f, 0.12f, ZooMat.Solid(new Color(0.9f, 0.88f, 0.8f)));
            if (bd.glassFront) B.Box(g.transform, "window", bd.x, bd.height * 0.5f, bd.z + hl + 0.1f, bd.width - 1f, bd.height - 0.8f, 0.08f, ZooMat.Glass(ZooMat.GlassTint), true);
        }

        bool TryModel(Transform parent, string model, float x, float z, float yaw = 0f, float scale = 1f)
        {
            if (string.IsNullOrEmpty(model)) return false;
            GameObject prefab = GameDatabase.Instance.GetModelPrefab(model);
            if (prefab == null) { XenoLog.Warn("Xenozoo: model '" + model + "' not found, using the procedural build"); return false; }
            GameObject go = Instantiate(prefab);
            go.SetActive(true);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = builder.P(x, 0f, z);
            go.transform.localRotation = Quaternion.Euler(0f, yaw * builder.sx, 0f);
            go.transform.localScale = new Vector3(builder.sx < 0f ? -scale : scale, scale, scale);   // a mirrored frame keeps its handedness
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                c.gameObject.layer = 15; c.enabled = true;
                builder.colliders.Add(c);
                if (!c.name.StartsWith("floor", StringComparison.OrdinalIgnoreCase)) Geo.ProbeIgnore.Add(c);   // name floor colliders "floor*"
            }
            foreach (MeshCollider mc in go.GetComponentsInChildren<MeshCollider>(true)) mc.convex = false;
            return true;
        }

        ZooPen MakePen(ZooEnclosureDef e)
        {
            var p = new ZooPen { def = e, site = site, cx = e.x, cz = e.z, circular = e.Circular, radius = e.radius, halfW = e.width * 0.5, halfL = e.length * 0.5, floorY = e.floor };
            if (e.Wedge)
            {
                p.wedge = true; p.hubX = e.hubX; p.hubZ = e.hubZ; p.r0 = e.innerRadius; p.r1 = e.outerRadius;
                p.aMid = e.angle * Geo.Deg2Rad; p.aHalf = e.span * 0.5 * Geo.Deg2Rad;
            }
            site.FromLocal(e.x, e.z, out p.centerLat, out p.centerLon);
            if (e.Island && p.floorY <= 0) p.floorY = 0.6;
            switch (e.kind)
            {
                case ZooKind.Aviary: case ZooKind.Dome: p.hasCeiling = true; p.dome = e.Circular; p.ceilingH = e.height; break;
                case ZooKind.Cage: case ZooKind.HighSecurity: case ZooKind.Vivarium: p.hasCeiling = true; p.ceilingH = e.height; break;
                case ZooKind.Nocturnal: p.hasCeiling = true; p.ceilingH = e.height; p.reversedLight = true; break;
                case ZooKind.Tank: p.hasCeiling = true; p.ceilingH = e.height; p.water = true; p.tank = true; p.waterBottom = e.floor + 0.15; p.waterTop = e.floor + e.height - 0.2; break;
            }
            return p;
        }

        ZooPen MakeSeaPen(ZooEnclosureDef e)
        {
            var f = ZooDefs.Facility;
            Vector2 c = site.PenLocal;
            var p = new ZooPen { def = e, site = site, cx = c.x, cz = c.y, circular = true, radius = f.penNetRadius, centerLat = site.penLat, centerLon = site.penLon };
            p.water = true;
            p.waterTop = site.SeaY - 0.6;
            double bed = site.TerrainY(c.x, c.y);
            p.waterBottom = Math.Max(bed + 1.0, site.SeaY - 30.0);
            p.floorY = bed;
            return p;
        }

        void BuildFoundation(ZooEnclosureDef e)
        {
            var B = builder; var g = B.Group("lot_" + e.id);
            var m = ZooMat.Solid(ZooMat.Sand);
            B.Ground(g.transform, e, m, 0f);
            // survey stakes at the corners
            foreach (var p in ZooBuilder.Outline(e, Mathf.Max(6f, (e.Circular ? e.radius * 6f : e.width + e.length) / 6f)))
                B.Cylinder(g.transform, "stake", p.x, e.floor, p.z, 0.1f, 0.9f, ZooMat.Solid(ZooMat.Buoy));
        }

        void BuildEnclosure(ZooEnclosureDef e, ZooPen pen)
        {
            var B = builder;
            var g = B.Group("enc_" + e.id);
            var t = g.transform;
            var steel = ZooMat.Solid(ZooMat.Steel);
            if (e.Terrace) BuildTerrace(t, e);
            if (TryModel(t, e.model, e.x, e.z, e.yaw, e.modelScale)) return;
            switch (e.kind)
            {
                case ZooKind.Paddock:
                    if (e.Island) { BuildIsland(t, e); break; }
                    if (e.Pool) { BuildPool(t, e); break; }
                    if (e.Kopje) { BuildKopje(t, e); break; }
                    if (e.Petting) { BuildPetting(t, e); break; }
                    B.Ground(t, e, ZooMat.Solid(ZooMat.Grass), e.floor);
                    if (!e.Terrace) B.Fence(t, e, Mathf.Max(1.3f, e.height), 4f, ZooMat.Solid(ZooMat.Wood), ZooMat.Solid(ZooMat.Wood), true);
                    {
                        var m = e.Middle; float s = e.Wedge ? (e.outerRadius - e.innerRadius) * 0.25f : Mathf.Min(e.width, e.length) * 0.3f;
                        B.Box(t, "trough", m.x + s, e.floor + 0.35f, m.y + s * 0.6f, 2.4f, 0.7f, 0.8f, ZooMat.Solid(ZooMat.Wood));
                        B.Box(t, "shelter", m.x - s, e.floor + 1.6f, m.y + s, s * 0.9f, 0.2f, s * 0.7f, ZooMat.Solid(ZooMat.Roof));
                    }
                    break;
                case ZooKind.Megafauna:
                    B.Box(t, "earth", e.x, e.floor + 0.04f, e.z, e.width, 0.08f, e.length, ZooMat.Solid(ZooMat.Sand));
                    WallRect(t, e, e.height, 1.2f, ZooMat.Solid(ZooMat.Concrete), true);
                    break;
                case ZooKind.Cage:
                    B.Ground(t, e, ZooMat.Solid(e.Terrace ? ZooMat.Sand : ZooMat.Dark), e.floor, 0.1f);
                    if (!e.Terrace) B.Cage(t, e, 0.9f, steel, !e.Wedge);
                    {
                        var m = e.Middle;
                        B.Box(t, "rocks", m.x - 3f, e.floor + 0.6f, m.y + 2f, 3f, 1.2f, 2.2f, ZooMat.Solid(new Color(0.42f, 0.4f, 0.37f)));
                        B.Box(t, "ledge", m.x + 4f, e.floor + 1.1f, m.y - 1f, 4f, 2.2f, 3f, ZooMat.Solid(new Color(0.48f, 0.44f, 0.4f)), true, true);
                    }
                    break;
                case ZooKind.HighSecurity:
                    B.Box(t, "slab", e.x, e.floor + 0.05f, e.z, e.width, 0.1f, e.length, ZooMat.Solid(ZooMat.Dark));
                    WallRect(t, e, e.height, 1.6f, ZooMat.Solid(new Color(0.5f, 0.5f, 0.48f)), true, glassFront: true);
                    B.Box(t, "roof", e.x, e.floor + e.height + 0.3f, e.z, e.width + 1.6f, 0.6f, e.length + 1.6f, ZooMat.Solid(new Color(0.4f, 0.4f, 0.38f)), true);
                    for (float x = -e.width * 0.5f; x < e.width * 0.5f; x += 2f)   // hazard stripes along the front
                        B.Box(t, "hazard", e.x + x + 0.5f, e.floor + e.height + 0.1f, e.z - e.length * 0.5f - 0.85f, 1f, 0.4f, 0.1f, ZooMat.Solid((Mathf.RoundToInt(x / 2f) & 1) == 0 ? new Color(0.95f, 0.75f, 0.1f) : ZooMat.Dark));
                    break;
                case ZooKind.Aviary:
                    B.Ground(t, e, ZooMat.Solid(ZooMat.Grass), e.floor);
                    if (e.Circular) B.Dome(t, e.x, e.floor, e.z, e.radius, e.height, steel, ZooMat.Glass(ZooMat.NetTint), 14, 4);
                    else { B.Cage(t, e, 3f, steel, true); B.Box(t, "net", e.x, e.floor + e.height, e.z, e.width, 0.05f, e.length, ZooMat.Glass(ZooMat.NetTint)); }
                    for (int i = 0; i < 4; i++)
                    {   // perch trees
                        float a = i * Mathf.PI * 0.5f + 0.4f, r = e.radius * 0.45f;
                        float px = e.x + Mathf.Sin(a) * r, pz = e.z + Mathf.Cos(a) * r, ph = e.height * 0.35f;
                        B.Cylinder(t, "trunk", px, e.floor, pz, 0.35f, ph, ZooMat.Solid(ZooMat.Wood));
                        B.Beam(t, "branch", new Vector3(px - 1.5f, ph * 0.85f, pz), new Vector3(px + 1.5f, ph, pz), 0.15f, ZooMat.Solid(ZooMat.Wood));
                    }
                    break;
                case ZooKind.Dome:
                    B.Cylinder(t, "plinth", e.x, e.floor - 0.45f, e.z, e.radius * 2f + 1f, 0.5f, ZooMat.Solid(ZooMat.Concrete));
                    B.Cylinder(t, "ground", e.x, e.floor + 0.05f, e.z, e.radius * 2f, 0.04f, ZooMat.Solid(new Color(0.55f, 0.42f, 0.32f)));
                    B.Dome(t, e.x, e.floor + 0.05f, e.z, e.radius, e.height, ZooMat.Solid(new Color(0.85f, 0.86f, 0.88f)), ZooMat.Glass(ZooMat.DomeTint), 18, 5);
                    B.Box(t, "airlock", e.x, 1.6f, e.z - e.radius - 1.2f, 3f, 3.2f, 2.6f, ZooMat.Solid(new Color(0.85f, 0.86f, 0.88f)), true);
                    break;
                case ZooKind.Tank:
                    B.Box(t, "bench", e.x, e.floor * 0.5f, e.z, e.width + 0.4f, e.floor, e.length + 0.4f, ZooMat.Solid(ZooMat.Dark), true, true);
                    B.Box(t, "sand", e.x, e.floor + 0.08f, e.z, e.width, 0.16f, e.length, ZooMat.Solid(ZooMat.Sand));
                    B.Box(t, "water", e.x, e.floor + e.height * 0.5f, e.z, e.width - 0.1f, e.height - 0.2f, e.length - 0.1f, ZooMat.Glass(ZooMat.WaterTint));
                    GlassBox(t, e.x, e.floor, e.z, e.width, e.height, e.length);
                    break;
                case ZooKind.Nocturnal:
                    B.Ground(t, e, ZooMat.Solid(new Color(0.22f, 0.2f, 0.17f)), e.floor);
                    break;
                case ZooKind.Vivarium:
                    B.Box(t, "bench", e.x, e.floor * 0.5f, e.z, e.width + 0.3f, e.floor, e.length + 0.3f, ZooMat.Solid(ZooMat.Wood), true, true);
                    B.Box(t, "soil", e.x, e.floor + 0.05f, e.z, e.width, 0.1f, e.length, ZooMat.Solid(new Color(0.35f, 0.27f, 0.18f)));
                    GlassBox(t, e.x, e.floor, e.z, e.width, e.height, e.length);
                    B.Box(t, "lid", e.x, e.floor + e.height, e.z, e.width, 0.05f, e.length, steel);
                    break;
            }
        }

        // ------------------------------------------------------------------ Lagoon, islands and pools

        /// <summary>A collider that creature ground probes may stand on (ramps, ledges, platforms).</summary>
        void MakeFloor(GameObject g) { if (g == null) return; var c = g.GetComponent<Collider>(); if (c != null) Geo.ProbeIgnore.Remove(c); }

        /// <summary>Monkey Island (after the Tierpark and Singapore islands): the lake's island (its mound is built with the
        /// lake) with palms, a climbing frame with a lookout platform, and a thatched shelter. No fence: the water does it.</summary>
        void BuildIsland(Transform t, ZooEnclosureDef e)
        {
            var B = builder; var wood = ZooMat.Solid(new Color(0.4f, 0.29f, 0.18f)); var rope = ZooMat.Solid(new Color(0.72f, 0.64f, 0.46f));
            bool lake = ZooDefs.Facility.waters.Any(w => w.type != "stream" && w.island > 0f && new Vector2(w.x - e.x, w.z - e.z).magnitude < 1f);
            if (!lake)
            {   // no lake configured round it: a moat ring of its own
                B.Cylinder(t, "islandMound", e.x, 0f, e.z, e.radius * 2f, e.floor, ZooMat.Solid(ZooMat.Grass), true);
                B.MeshObject(t, "moat", B.SectorMesh(e.x, e.z, e.radius + 0.5f, e.radius + 4f, 0f, 360f, 0.08f), ZooTex.Mat("water"));
            }
            float y = e.floor;
            if (grounds != null)
            {
                grounds.PlantTree(t, e.x - e.radius * 0.45f, e.z + e.radius * 0.35f, 0, y);
                grounds.PlantTree(t, e.x + e.radius * 0.5f, e.z + e.radius * 0.25f, 0, y);
                grounds.PlantTree(t, e.x + e.radius * 0.1f, e.z - e.radius * 0.55f, 1, y);
            }
            // the climbing frame: four poles, a lookout deck, rope nets between
            float cx = e.x - e.radius * 0.15f, cz = e.z - e.radius * 0.1f, s = 1.3f, H = 3.6f;
            var poles = new[] { new Vector2(cx - s, cz - s), new Vector2(cx + s, cz - s), new Vector2(cx + s, cz + s), new Vector2(cx - s, cz + s) };
            foreach (var p in poles) B.Cylinder(t, "pole", p.x, y, p.y, 0.22f, H + 0.8f, wood);
            MakeFloor(B.Box(t, "lookout", cx, y + H, cz, s * 2f + 0.4f, 0.15f, s * 2f + 0.4f, wood, true, true));
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = poles[i], b = poles[(i + 1) % 4];
                B.Beam(t, "rope", new Vector3(a.x, y + 0.6f, a.y), new Vector3(b.x, y + H - 0.2f, b.y), 0.05f, rope);
                B.Beam(t, "rope", new Vector3(a.x, y + H - 0.2f, a.y), new Vector3(b.x, y + 0.6f, b.y), 0.05f, rope);
                B.Beam(t, "rail", new Vector3(a.x, y + H + 0.7f, a.y), new Vector3(b.x, y + H + 0.7f, b.y), 0.07f, wood);
            }
            // a ramp log up to the deck
            MakeFloor(B.Beam(t, "climbLog", new Vector3(cx + s + 2.6f, y + 0.1f, cz), new Vector3(cx + s, y + H, cz), 0.35f, wood, true));
            // a thatched shelter
            float hx = e.x + e.radius * 0.35f, hz = e.z - e.radius * 0.3f;
            foreach (float dx in new[] { -1f, 1f }) foreach (float dz in new[] { -1f, 1f }) B.Cylinder(t, "hutPost", hx + dx * 1f, y, hz + dz * 0.8f, 0.14f, 1.6f, wood);
            var thatch = ZooMat.Solid(new Color(0.62f, 0.52f, 0.3f));
            foreach (float sg in new[] { -1f, 1f })
                B.Beam(t, "thatch", new Vector3(hx - 1.3f, y + 2.2f, hz), new Vector3(hx - 1.3f + 0.001f, y + 1.5f, hz + sg * 1.3f), 0.1f, thatch).transform.localScale = new Vector3(2.8f, 0.12f, 1.55f);
        }

        /// <summary>The Penguin Pool, after Lubetkin and Tecton's 1934 pool at London Zoo: a white oval wall, a wading
        /// pool, and two interlocking spiral ramps the animals can walk up.</summary>
        void BuildPool(Transform t, ZooEnclosureDef e)
        {
            var B = builder;
            float R = e.Circular ? e.radius : Mathf.Min(e.width, e.length) * 0.5f;
            Material white = ZooMat.Solid(new Color(0.93f, 0.93f, 0.9f)), tile = ZooMat.Solid(new Color(0.55f, 0.78f, 0.85f));
            B.Cylinder(t, "poolFloor", e.x, 0.02f, e.z, R * 2f - 0.3f, 0.05f, tile);
            // the wall: low at the front for viewing (-z), taller at the back
            int n = 40;
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n, am = (a0 + a1) * 0.5f;
                float h = Mathf.Lerp(1.05f, 2.4f, Mathf.Clamp01(Mathf.Cos(am) * 1.4f + 0.2f));
                Vector3 p0 = new Vector3(e.x + Mathf.Sin(a0) * R, h * 0.5f, e.z + Mathf.Cos(a0) * R), p1 = new Vector3(e.x + Mathf.Sin(a1) * R, h * 0.5f, e.z + Mathf.Cos(a1) * R);
                var w = B.Beam(t, "poolWall", p0, p1, 0.3f, white, true);
                if (w != null) w.transform.localScale = new Vector3(0.3f, h, w.transform.localScale.z + 0.05f);
                B.Beam(t, "poolCoping", p0 + Vector3.up * (h * 0.5f + 0.03f), p1 + Vector3.up * (h * 0.5f + 0.03f), 0.38f, ZooMat.Solid(new Color(0.98f, 0.98f, 0.96f)));
            }
            // the water: a translucent sheet a hand's depth over the floor (the animals wade and paddle)
            B.Cylinder(t, "poolWater", e.x, 0.3f, e.z, R * 2f - 0.35f, 0.02f, ZooMat.Glass(new Color(0.3f, 0.62f, 0.75f, 0.4f)));
            // two spiral ramps, each a cantilevered ribbon of white concrete rising round the pool's middle
            foreach (float k in new[] { 0f, 1f })
            {
                float a0 = k * Mathf.PI + 0.6f, sweep = Mathf.PI * 1.15f, rr = R * 0.42f;
                int m = 16;
                Vector3 prev = Vector3.zero;
                for (int i = 0; i <= m; i++)
                {
                    float u = i / (float)m, a = a0 + sweep * u * (k == 0f ? 1f : -1f);
                    Vector3 p = new Vector3(e.x + Mathf.Sin(a) * (rr + (k == 0f ? 0.6f : -0.6f) * u), 0.12f + 1.55f * u, e.z + Mathf.Cos(a) * (rr + (k == 0f ? 0.6f : -0.6f) * u));
                    if (i > 0)
                    {
                        var r = B.Beam(t, "ramp", prev, p, 0.12f, white, true);
                        if (r != null) { r.transform.localScale = new Vector3(1.0f, 0.12f, r.transform.localScale.z + 0.06f); MakeFloor(r); }
                        B.Beam(t, "rampEdge", prev + Vector3.up * 0.12f + Vector3.Cross(Vector3.up, p - prev).normalized * 0.48f, p + Vector3.up * 0.12f + Vector3.Cross(Vector3.up, p - prev).normalized * 0.48f, 0.06f, white);
                    }
                    prev = p;
                }
            }
            // a nesting cove under the back wall
            B.Box(t, "nests", e.x, 0.45f, e.z + R - 1.0f, R * 0.9f, 0.9f, 1.2f, ZooMat.Solid(new Color(0.85f, 0.85f, 0.82f)), true, true);
        }

        /// <summary>A kopje: a heap of granite boulders with ledges for climbers, behind low stone walls.</summary>
        void BuildKopje(Transform t, ZooEnclosureDef e)
        {
            var B = builder;
            B.Ground(t, e, ZooTex.Mat("gravel", new Color(1.05f, 0.95f, 0.8f)), e.floor);
            var wall = ZooTex.Mat("stone");
            float hw = e.width * 0.5f, hl = e.length * 0.5f, h = Mathf.Max(1.2f, e.height);
            B.Box(t, "wall", e.x, h * 0.5f, e.z - hl, e.width, h, 0.5f, wall, true);
            B.Box(t, "wall", e.x, h * 0.5f, e.z + hl, e.width, h, 0.5f, wall, true);
            B.Box(t, "wall", e.x - hw, h * 0.5f, e.z, 0.5f, h, e.length, wall, true);
            B.Box(t, "wall", e.x + hw, h * 0.5f, e.z, 0.5f, h, e.length, wall, true);
            var granite = new[] { ZooMat.Solid(new Color(0.58f, 0.5f, 0.44f)), ZooMat.Solid(new Color(0.5f, 0.44f, 0.4f)), ZooMat.Solid(new Color(0.64f, 0.56f, 0.48f)) };
            var r = new System.Random(e.id.GetHashCode());
            // tiers of slabs (floors), each a little smaller and higher, with boulders round them
            float sx = e.width * 0.45f, sz = e.length * 0.4f, y = 0f;
            // no pile when Parallax's boulder is there to stand in the pen instead (ZooModels.Boulder)
            int tiers = ZooModels.KopjeRocks();
            for (int tier = 0; tier < tiers; tier++)
            {
                float th = 1.1f + (float)r.NextDouble() * 0.5f;
                float ox = ((float)r.NextDouble() - 0.5f) * 2f, oz = ((float)r.NextDouble() - 0.5f) * 2f;
                MakeFloor(B.Box(t, "ledge", e.x + ox, y + th * 0.5f, e.z + 1.5f + oz, sx, th, sz, granite[tier % 3], true, true, (float)r.NextDouble() * 30f - 15f));
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 3f + (float)r.NextDouble() * 0.5f;
                    float bs = 1.4f + (float)r.NextDouble() * 1.6f;
                    B.Sphere(t, "boulder", new Vector3(e.x + ox + Mathf.Sin(a) * sx * 0.5f, y + th * 0.4f, e.z + 1.5f + oz + Mathf.Cos(a) * sz * 0.5f), bs, granite[(i + tier) % 3]).transform.localScale = new Vector3(bs * 1.2f, bs * 0.8f, bs);
                }
                y += th; sx *= 0.62f; sz *= 0.62f;
            }
            // a lone acacia on the top and a dead branch for perching
            if (grounds != null) grounds.PlantTree(t, e.x - e.width * 0.3f, e.z - e.length * 0.25f, 1);
            B.Beam(t, "deadwood", new Vector3(e.x + e.width * 0.25f, 0.2f, e.z - e.length * 0.2f), new Vector3(e.x + e.width * 0.32f, 3.2f, e.z - e.length * 0.05f), 0.28f, ZooMat.Solid(new Color(0.55f, 0.5f, 0.44f)));
        }

        /// <summary>The children's farm: a white picket fence, a red barn, hay bales and a trough.</summary>
        void BuildPetting(Transform t, ZooEnclosureDef e)
        {
            var B = builder;
            B.Ground(t, e, ZooMat.Solid(new Color(0.55f, 0.5f, 0.3f)), e.floor);
            var white = ZooMat.Solid(new Color(0.94f, 0.93f, 0.9f));
            foreach (var p in ZooBuilder.Outline(e, 0.35f))
                B.Box(t, "picket", p.x, 0.45f, p.z, 0.09f, 0.9f, 0.09f, white);
            B.Fence(t, e, 0.95f, 2.4f, white, white, true);
            // the barn at the back corner
            float bx = e.x + e.width * 0.25f, bz = e.z + e.length * 0.28f;
            var red = ZooMat.Solid(new Color(0.62f, 0.16f, 0.12f));
            B.Box(t, "barn", bx, 1.3f, bz, 4.4f, 2.6f, 3.2f, red, true);
            foreach (float sg in new[] { -1f, 1f })
                B.Box(t, "barnRoof", bx, 3.1f, bz + sg * 0.85f, 4.8f, 0.12f, 2.1f, ZooMat.Solid(new Color(0.3f, 0.3f, 0.32f))).transform.localRotation = Quaternion.Euler(sg * -32f, 0f, 0f);
            B.Box(t, "barnDoor", bx, 1.0f, bz - 1.62f, 1.6f, 2.0f, 0.05f, white);
            B.Box(t, "barnDoorX", bx, 1.0f, bz - 1.66f, 0.12f, 2.2f, 0.04f, red, false, false, 0f).transform.localRotation = Quaternion.Euler(0f, 0f, 38f);
            // hay bales, a trough, a mounting step for small visitors
            var hay = ZooMat.Solid(new Color(0.85f, 0.74f, 0.4f));
            for (int i = 0; i < 4; i++) B.Box(t, "hay", e.x - e.width * 0.3f + i * 1.25f, 0.3f + (i == 3 ? 0.6f : 0f), e.z + e.length * 0.3f - (i == 3 ? 1.25f : 0f), 1.2f, 0.6f, 0.7f, hay, true, true);
            B.Box(t, "trough", e.x - e.width * 0.15f, 0.35f, e.z - e.length * 0.1f, 2.4f, 0.5f, 0.7f, ZooMat.Solid(ZooMat.Wood));
            B.Box(t, "troughWater", e.x - e.width * 0.15f, 0.58f, e.z - e.length * 0.1f, 2.2f, 0.04f, 0.5f, ZooTex.Mat("water"));
        }

        /// <summary>Hagenbeck-style barless shelf: a raised rock terrace with a sheer face over a water moat toward the
        /// walk (-z). Animals are kept by the drop, not by bars, and seen above whatever lives in front.</summary>
        void BuildTerrace(Transform t, ZooEnclosureDef e)
        {
            var B = builder;
            var rock = ZooMat.Solid(new Color(0.5f, 0.46f, 0.41f));
            if (e.Wedge || e.Circular) { XenoLog.Warn("Xenozoo: terrace " + e.id + " must be rectangular"); return; }
            B.Box(t, "terrace", e.x, e.raise * 0.5f, e.z, e.width, e.raise, e.length, rock, true, true);
            // rocky lip and back wall
            for (float x = -e.width * 0.5f + 2f; x < e.width * 0.5f; x += 4.5f)
                B.Box(t, "boulder", e.x + x, e.raise + 0.4f, e.z + e.length * 0.5f - 1.2f, 3.4f, 1.6f + Mathf.PerlinNoise(x * 0.3f, e.z) * 2.5f, 2.2f, rock, true);
            float mz = e.z - e.length * 0.5f - e.moat * 0.5f;
            B.Box(t, "moatBed", e.x, 0.02f, mz, e.width, 0.04f, e.moat, ZooMat.Solid(new Color(0.22f, 0.24f, 0.22f)));
            B.Box(t, "moatWater", e.x, 0.12f, mz, e.width, 0.06f, e.moat, ZooMat.Glass(new Color(0.2f, 0.42f, 0.45f, 0.75f)));
            B.Box(t, "moatWall", e.x, 0.45f, mz - e.moat * 0.5f, e.width, 0.9f, 0.4f, ZooMat.Solid(ZooMat.Concrete), true);
        }

        void GlassBox(Transform t, float x, float y0, float z, float w, float h, float l)
        {
            var gm = ZooMat.Glass(ZooMat.GlassTint);
            builder.Box(t, "glass", x, y0 + h * 0.5f, z - l * 0.5f, w, h, 0.05f, gm, true);
            builder.Box(t, "glass", x, y0 + h * 0.5f, z + l * 0.5f, w, h, 0.05f, gm, true);
            builder.Box(t, "glass", x - w * 0.5f, y0 + h * 0.5f, z, 0.05f, h, l, gm, true);
            builder.Box(t, "glass", x + w * 0.5f, y0 + h * 0.5f, z, 0.05f, h, l, gm, true);
            var fr = ZooMat.Solid(ZooMat.Dark);
            foreach (float sxx in new[] { -1f, 1f }) foreach (float szz in new[] { -1f, 1f })
                builder.Box(t, "frame", x + sxx * w * 0.5f, y0 + h * 0.5f, z + szz * l * 0.5f, 0.1f, h, 0.1f, fr);
        }

        void WallRect(Transform t, ZooEnclosureDef e, float h, float thick, Material m, bool collide, bool glassFront = false)
        {
            float hw = e.width * 0.5f, hl = e.length * 0.5f;
            var B = builder;
            // the side facing the site's main walk (-z) has viewing windows
            if (glassFront) B.Box(t, "frontGlass", e.x, e.floor + h * 0.5f, e.z - hl, e.width, h, 0.4f, ZooMat.Glass(ZooMat.GlassTint), collide);
            else
            {
                int n = Mathf.Max(3, Mathf.RoundToInt(e.width / 8f));
                float seg = e.width / n;
                for (int i = 0; i < n; i++)
                {
                    float x = -hw + seg * (i + 0.5f);
                    bool window = (i % 2) == 1;
                    B.Box(t, window ? "window" : "wall", e.x + x, e.floor + h * 0.5f, e.z - hl, seg, h, thick, window ? ZooMat.Glass(ZooMat.GlassTint) : m, collide);
                }
            }
            B.Box(t, "wall", e.x, e.floor + h * 0.5f, e.z + hl, e.width + thick, h, thick, m, collide);
            B.Box(t, "wall", e.x - hw, e.floor + h * 0.5f, e.z, thick, h, e.length, m, collide);
            B.Box(t, "wall", e.x + hw, e.floor + h * 0.5f, e.z, thick, h, e.length, m, collide);
        }

        // ------------------------------------------------------------------ the sea pen, its pier and the glass tunnels

        void BuildSeaPen(ZooEnclosureDef e, ZooPen pen)
        {
            var f = ZooDefs.Facility; var B = builder;
            var g = B.Group("seaPen"); var t = g.transform;
            float seaY = (float)site.SeaY;
            Vector3 C = new Vector3((float)pen.cx, 0f, (float)pen.cz);
            float bed = (float)site.TerrainY(C.x, C.z);

            // net and floats
            B.MeshObject(t, "net", B.WallRing(C.x, C.z, f.penNetRadius, Mathf.Max(bed, seaY - 32f), seaY + 0.8f, 48), ZooMat.Glass(ZooMat.NetTint));
            for (int i = 0; i < 36; i++)
            {
                float a = i * Mathf.PI * 2f / 36f;
                B.Cylinder(t, "float", C.x + Mathf.Sin(a) * f.penNetRadius, seaY - 0.3f, C.z + Mathf.Cos(a) * f.penNetRadius, 0.9f, 0.9f, ZooMat.Solid(ZooMat.Buoy));
            }

            // ---- tunnel ring round the outside of the net, on the sea floor side
            float R = f.tunnelRadius;
            float ringY = seaY - f.tunnelDepth;
            // ---- the ramp from the seawall: straight, following the bed, never steeper than tunnelSlope
            Vector3 portal = new Vector3(f.portalX, R * 0.62f + 0.05f, f.front);
            Vector3 outDir = new Vector3(portal.x - C.x, 0f, portal.z - C.z).normalized;
            Vector3 end = C + outDir * (f.ringRadius + R * 0.9f);
            var ramp = new ZooTube { radius = R };
            float len = new Vector2(end.x - portal.x, end.z - portal.z).magnitude;
            int steps = Mathf.Max(2, Mathf.CeilToInt(len / 3f));
            float ds = len / steps, slope = Mathf.Tan(f.tunnelSlope * Mathf.Deg2Rad);
            var ys = new float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(portal, end, i / (float)steps);
                float bedY = (float)site.TerrainY(p.x, p.z);
                ys[i] = Mathf.Max(ringY, bedY + R + 0.6f, portal.y - slope * ds * i);
            }
            ys[0] = portal.y;
            for (int i = steps - 1; i >= 0; i--) ys[i] = Mathf.Max(ys[i], ys[i + 1] - slope * ds);   // no climb steeper than the slope
            for (int i = 1; i <= steps; i++) ys[i] = Mathf.Max(ys[i], ys[i - 1] - slope * ds);       // no drop steeper than the slope
            ringY = Mathf.Max(ringY, ys[steps]);
            if (ringY > seaY - R - 0.5f)
            {
                XenoLog.Warn("Xenozoo: the water at the sea pen is too shallow for the tunnel ring; building the pen without tunnels");
                BuildPier(t, C, seaY, bed, false);
                return;
            }
            for (int i = 0; i <= steps; i++) { Vector3 p = Vector3.Lerp(portal, end, i / (float)steps); p.y = ys[i]; ramp.path.Add(p); }
            ramp.path[ramp.path.Count - 1] = new Vector3(end.x, ringY, end.z);

            var ring = new ZooTube { radius = R, loop = true };
            int n = 36;
            float phase = Mathf.Atan2(outDir.x, outDir.z);          // put a ring vertex exactly at the junction
            for (int i = 0; i < n; i++)
            {
                float a = phase + i * Mathf.PI * 2f / n;
                ring.path.Add(new Vector3(C.x + Mathf.Sin(a) * f.ringRadius, ringY, C.z + Mathf.Cos(a) * f.ringRadius));
            }
            Vector3 junction = C + outDir * f.ringRadius; junction.y = ringY;

            var glass = ZooMat.Glass(new Color(0.8f, 0.95f, 1f, 0.12f));
            var grate = ZooMat.Solid(new Color(0.3f, 0.33f, 0.36f));
            B.MeshObject(t, "ringTube", B.TubeMesh(ring.path, R, 18, true, junction, outDir, R * 2.2f), glass, true);
            B.TubeFloor(t, ring.path, R, true, grate);
            B.MeshObject(t, "rampTube", B.TubeMesh(ramp.path, R, 18, false), glass, true);
            B.TubeFloor(t, ramp.path, R, false, grate);
            B.Box(t, "junctionDeck", junction.x + outDir.x * R * 0.5f, ringY - R * 0.62f - 0.15f, junction.z + outDir.z * R * 0.5f, R * 1.6f, 0.3f, R * 1.6f, grate, true);
            // ribs every few metres, and a lit band so the tunnel reads from the surface
            for (int i = 0; i < n; i += 2)
            {
                Vector3 a = ring.path[i], c2 = ring.path[(i + 1) % n];
                B.MeshObject(t, "rib", B.TubeMesh(new[] { a, Vector3.Lerp(a, c2, 0.06f) }, R + 0.06f, 18, false), ZooMat.Solid(ZooMat.Steel));
                B.Sphere(t, "tunnelLight", a + Vector3.up * (R - 0.25f), 0.25f, ZooMat.Glow(new Color(0.6f, 0.9f, 1f)));
            }
            for (int i = 0; i < ramp.path.Count; i += 3)
                B.Sphere(t, "tunnelLight", ramp.path[i] + Vector3.up * (R - 0.25f), 0.22f, ZooMat.Glow(new Color(0.6f, 0.9f, 1f)));
            // the entrance kiosk on the seawall
            B.Box(t, "kiosk", portal.x, 3.6f, portal.z - 2.2f, R * 2f + 2.4f, 0.4f, 5f, ZooMat.Solid(ZooMat.Roof), true);
            foreach (float sgn in new[] { -1f, 1f })
                B.Box(t, "kioskPost", portal.x + sgn * (R + 1f), 1.8f, portal.z - 2.2f, 0.4f, 3.6f, 0.4f, ZooMat.Solid(ZooMat.Concrete), true);
            tubes.Add(ramp); tubes.Add(ring);
            BuildPier(t, C, seaY, bed, true);
        }

        void BuildPier(Transform t, Vector3 C, float seaY, float bed, bool avoidRing)
        {
            var f = ZooDefs.Facility; var B = builder;
            Vector3 start = new Vector3(Mathf.Abs(f.portalX) + 12f, 0f, f.front);
            Vector3 toC = new Vector3(C.x - start.x, 0f, C.z - start.z);
            float dist = toC.magnitude - (f.penNetRadius + 3f);
            if (dist < 4f) return;
            Vector3 dir = toC.normalized, endP = start + dir * dist;
            float deckEnd = Mathf.Min(0f, seaY + 2.0f);
            var wood = ZooMat.Solid(ZooMat.Wood);
            int segs = Mathf.CeilToInt(dist / 6f);
            for (int i = 0; i < segs; i++)
            {
                float t0 = i / (float)segs, t1 = (i + 1) / (float)segs;
                Vector3 a = Vector3.Lerp(start, endP, t0), b2 = Vector3.Lerp(start, endP, t1);
                a.y = Mathf.Lerp(0f, deckEnd, t0) - 0.15f; b2.y = Mathf.Lerp(0f, deckEnd, t1) - 0.15f;
                GameObject deck = B.Beam(t, "deck", a, b2, 0.3f, wood, true);
                if (deck != null) deck.transform.localScale = new Vector3(3.2f, 0.3f, deck.transform.localScale.z + 0.3f);
                foreach (float s in new[] { -1.5f, 1.5f })
                {
                    Vector3 side = Vector3.Cross(Vector3.up, dir) * s;
                    B.Beam(t, "pierRail", a + side + Vector3.up * 1.1f, b2 + side + Vector3.up * 1.1f, 0.08f, ZooMat.Solid(ZooMat.Steel));
                    Vector3 pile = a + side;
                    float pb = (float)site.TerrainY(pile.x, pile.z);
                    float rr = new Vector2(pile.x - C.x, pile.z - C.z).magnitude;
                    if (avoidRing && Mathf.Abs(rr - f.ringRadius) < f.tunnelRadius + 1.5f) continue;
                    if (pb < a.y - 0.5f) B.Cylinder(t, "pile", pile.x, pb, pile.z, 0.35f, a.y - pb, wood);
                }
            }
            // viewing platform at the pen
            B.Box(t, "platform", endP.x, deckEnd - 0.15f, endP.z, 9f, 0.3f, 9f, wood, true);
        }

        // ------------------------------------------------------------------ signs and lamps (rebuilt whenever residents change)

        void BuildSigns()
        {
            if (signs == null || builder == null || signMaker == null) return;
            foreach (var grp in new[] { signs, holos })
            {
                if (grp == null) continue;
                foreach (Transform c in grp.transform)
                {
                    foreach (var col in c.GetComponentsInChildren<Collider>(true)) { Geo.ProbeIgnore.Remove(col); myColliders.Remove(col); }
                    Destroy(c.gameObject);
                }
            }
            // a fresh container each time, so the static batch below starts clean
            Destroy(signs); signs = builder.Group("signs");
            var f = ZooDefs.Facility;
            foreach (var e in f.enclosures)
            {
                ZooPen pen; if (!pens.TryGetValue(e.id, out pen)) continue;
                float sxp, szp, yaw;
                SignSpot(pen, out sxp, out szp, out yaw);
                bool indoor = e.kind == ZooKind.Tank && !e.Pool || e.kind == ZooKind.Vivarium || e.kind == ZooKind.Nocturnal;
                try { signMaker.Build(signs.transform, holos.transform, e, sxp, szp, yaw, indoor); }
                catch (Exception ex) { XenoLog.Warn("Xenozoo sign " + e.id + ": " + ex.Message); }
            }
            try { ZooKerbals.Combine(signs); } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooFacility:946", swallowedEx); }
            dirtySigns = false;
        }

        void SignSpot(ZooPen pen, out float x, out float z, out float yaw)
        {
            // a sign placed by config (XENOZOO_SIGN_SPOTS) stands there; either way ZooKerbals notes where the sign is
            if (!ZooKerbals.SignOverride(pen, out x, out z, out yaw)) DefaultSignSpot(pen, out x, out z, out yaw);
            ZooKerbals.SignAt(pen.def.id, x, z);
        }

        void DefaultSignSpot(ZooPen pen, out float x, out float z, out float yaw)
        {
            var e = pen.def;
            float gap = e.kind == ZooKind.Tank || e.kind == ZooKind.Vivarium || e.kind == ZooKind.Nocturnal ? 0.9f : 2.2f;
            if (e.Wedge)
            {   // Schönbrunn: signs stand at the courts' inner gates, facing the pavilion at the hub
                float a = e.angle * Mathf.Deg2Rad, r = e.innerRadius - 0.6f;
                x = e.hubX + Mathf.Sin(a) * r; z = e.hubZ + Mathf.Cos(a) * r; yaw = e.angle; return;
            }
            if (e.Island)
            {   // on the lake shore, looking across the water at the island
                var lake = ZooDefs.Facility.waters.FirstOrDefault(w => w.type != "stream" && new Vector2(w.x - e.x, w.z - e.z).magnitude < w.radius);
                float lr = lake != null ? lake.radius : e.radius + 6f, lx = lake != null ? lake.x : e.x;
                float sgn = e.x < 0f ? 1f : -1f;
                x = lx + sgn * (lr + 2.0f); z = e.z; yaw = sgn > 0 ? -90f : 90f; return;
            }
            if (e.Terrace)
            {
                x = e.x; z = e.z - e.length * 0.5f - e.moat - 2.2f; yaw = 0f; return;
            }
            if (e.kind == ZooKind.SeaPen)
            {
                var f = ZooDefs.Facility;
                x = Mathf.Abs(f.portalX) + 12f + 4f; z = f.front - 3f; yaw = 0f; return;
            }
            // tanks, racks and caged blocks face -z (the walk in front); others face the spine (x = 0)
            if (e.kind == ZooKind.Tank || e.kind == ZooKind.Vivarium || e.kind == ZooKind.Nocturnal || e.kind == ZooKind.HighSecurity || e.kind == ZooKind.Megafauna || Mathf.Abs(e.x) < 25f
                || e.Pool || e.Kopje || e.Petting)
            {
                float hl = e.Circular ? e.radius : e.length * 0.5f;
                x = e.x; z = e.z - hl - gap; yaw = 0f; return;
            }
            float hw = e.Circular ? e.radius : e.width * 0.5f;
            float s = e.x > 0 ? -1f : 1f;
            x = e.x + s * (hw + gap); z = e.z; yaw = s > 0 ? -90f : 90f;
            // a sign that would stand inside another enclosure moves to the -z side instead
            foreach (var p in pens.Values)
                if (p != pen && p.ContainsLocal(x, z, 1.0)) { float hl = e.Circular ? e.radius : e.length * 0.5f; x = e.x; z = e.z - hl - gap; yaw = 0f; break; }
        }

        // ================================================================== per frame

        void Update()
        {
            ZooPlace.Place();
            if (root == null && !dirtyBuild) { if (site == null) return; }
            if (dirtyBuild && site != null && ZooScenario.Instance != null)
            {
                dirtyBuild = false;
                DespawnAll();
                try { Build(); } catch (Exception e) { XenoLog.Error("Xenozoo rebuild failed: " + e); }
            }
            if (root == null) return;
            if (dirtySigns) { try { BuildSigns(); } catch (Exception e) { XenoLog.Error("Xenozoo signs: " + e); dirtySigns = false; } }

            if (HighLogic.LoadedScene == GameScenes.SPACECENTER) KscClicks();
            else if (HighLogic.LoadedSceneIsFlight) FlightTick();
        }

        // ---- KSC: hover and click

        Vector3 downPos; bool hover;
        void KscClicks()
        {
            hover = false;
            Camera cam = KscCamera();
            if (cam == null) return;
            if (UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject()) return;
            if (ZooUI.MouseOverWindow()) return;
            RaycastHit hit;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out hit, 30000f, 1 << 15, QueryTriggerInteraction.Ignore) && hit.collider != null && myColliders.Contains(hit.collider)) hover = true;
            if (Input.GetMouseButtonDown(0)) downPos = Input.mousePosition;
            if (hover && Input.GetMouseButtonUp(0) && (Input.mousePosition - downPos).magnitude < 6f) ZooUI.Show();
        }

        static Camera KscCamera()
        {
            Camera c = Camera.main;
            if (c != null && c.enabled) return c;
            foreach (Camera k in Camera.allCameras) if (k.enabled && (k.cullingMask & (1 << 15)) != 0) return k;
            return null;
        }

        float uiScaleApplied;

        void OnGUI()
        {
            UiScale.Sync(ref uiScaleApplied);
            if (!hover || HighLogic.LoadedScene != GameScenes.SPACECENTER || ZooScenario.Instance == null) return;
            var L = ZooDefs.Facility.Level(ZooScenario.Instance.Level);
            string s = "<b>" + ZooDefs.Facility.title + "</b>\n" + (L != null ? "Level " + L.level + ": " + L.name : "") + "\n" + (ZooScenario.Instance != null && ZooScenario.Instance.visitorsPerDay > 0 ? string.Format("{0:N0} visitors a day ({1} on the grounds)\n", ZooScenario.Instance.visitorsPerDay, ZooVisitors.OnGrounds) : "") + "<i>Click to open the Xenozoo</i>";
            var st = new GUIStyle(UiScale.Skin.box) { richText = true, alignment = TextAnchor.MiddleLeft, wordWrap = true, fontSize = UiScale.Font(13) };
            Vector2 m = Event.current.mousePosition;
            GUI.Box(new Rect(m.x + UiScale.Px(18), m.y + UiScale.Px(8), UiScale.Px(260), UiScale.Px(82)), s, st);
        }

        // ---- flight: culling, residents, interactions

        void FlightTick()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null) return;
            double d = v.mainBody == site.body ? (v.GetWorldPos3D() - root.transform.position).magnitude : double.MaxValue;
            // the animals follow the flight camera, not the active vessel (ZooCamera); the zoo itself is still shown by the vessel's distance
            var fd = ZooDefs.Facility;
            d = ZooCamera.Gate(d, residentsOut, root, fd.halfWidth, fd.back, fd.front);
            bool show = d < CullRange;
            if (root.activeSelf != show) root.SetActive(show);
            syncTimer -= Time.deltaTime;
            if (syncTimer <= 0f)
            {
                syncTimer = 1.5f;
                if (d < ActiveRange) SyncResidents(); else if (residentsOut) DespawnAll();
            }
            if (residentsOut)
            {
                neighbourTimer -= Time.deltaTime;
                if (neighbourTimer <= 0f) { neighbourTimer = 5f; NeighbourReactions(); }
            }
        }

        void SyncResidents()
        {
            var sp = XenoSpawner.Instance; var scen = ZooScenario.Instance;
            if (sp == null || scen == null) return;
            residentsOut = true;
            var wanted = new HashSet<string>();
            int spawned = 0;
            foreach (var r in scen.Residents)
            {
                if (r.InQuarantine) continue;
                ZooPen pen; var def = r.Def;
                if (def == null || !pens.TryGetValue(r.enclosure, out pen) || !scen.Unlocked(pen.def)) continue;
                if (pen.def.kind == ZooKind.SeaPen && !site.hasPen) continue;
                wanted.Add(r.id);
                CreatureController c;
                if (live.TryGetValue(r.id, out c) && c != null)
                {
                    if (c.ZooDead) { live.Remove(r.id); scen.Remove(r, "killed"); }
                    else if (c.zooPen != pen) { c.zooPen = pen; }      // moved to another enclosure: it walks over... instantly
                    continue;
                }
                if (spawned >= 4) continue;                              // a few per tick keeps the frame time smooth
                c = SpawnInPen(def, pen, r.id);
                if (c != null) { live[r.id] = c; spawned++; }
            }
            foreach (var kv in live.ToList())
                if (!wanted.Contains(kv.Key))
                {
                    if (kv.Value != null && kv.Value.caughtBy == null) Destroy(kv.Value.gameObject);
                    live.Remove(kv.Key);
                }
            feeders.RemoveAll(c => c == null);
        }

        CreatureController SpawnInPen(LifeformDef def, ZooPen pen, string residentId)
        {
            var sp = XenoSpawner.Instance; if (sp == null) return null;
            double la, lo;
            ZooKerbals.OpenPoint(pen, rng, pen.Margin(def) + 0.3, out la, out lo);      // on open ground, not under a lookout or among posts
            var c = sp.Spawn(def, site.body, la, lo);
            if (c == null) return null;
            c.zooPen = pen; c.zooResidentId = residentId;
            c.homeLat = pen.centerLat; c.homeLon = pen.centerLon;
            c.homeRadius = (float)Math.Max(1.0, (pen.circular ? pen.radius : Math.Min(pen.halfW, pen.halfL)) * 0.7);
            return c;
        }

        void DespawnAll()
        {
            foreach (var c in live.Values) if (c != null) Destroy(c.gameObject);
            foreach (var c in feeders) if (c != null) Destroy(c.gameObject);
            live.Clear(); feeders.Clear();
            residentsOut = false;
        }

        IEnumerable<CreatureController> LiveIn(string enclosureId)
        {
            foreach (var c in live.Values) if (c != null && c.zooPen != null && c.zooPen.def.id == enclosureId && !c.ZooDead) yield return c;
        }

        /// <summary>Predators pace the fence toward prey next door; the prey freeze, stare, and sometimes bolt.</summary>
        void NeighbourReactions()
        {
            var scen = ZooScenario.Instance; if (scen == null) return;
            foreach (var pa in pens.Values)
            {
                var pred = scen.SpeciesIn(pa.def.id);
                if (pred == null || !ZooDefs.IsPredator(pred)) continue;
                foreach (var pb in pens.Values)
                {
                    if (pb == pa) continue;
                    var prey = scen.SpeciesIn(pb.def.id);
                    if (prey == null || !ZooDefs.Preys(pred, prey)) continue;
                    double dx = pa.cx - pb.cx, dz = pa.cz - pb.cz;
                    if (dx * dx + dz * dz > 80.0 * 80.0 || rng.NextDouble() > 0.2) continue;
                    var hunter = LiveIn(pa.def.id).Where(c => !c.ZooBusy).OrderBy(c => rng.Next()).FirstOrDefault();
                    if (hunter == null) continue;
                    hunter.ZooStalk(pb.centerLat, pb.centerLon, UnityEngine.Random.Range(10f, 20f));
                    foreach (var q in LiveIn(pb.def.id))
                    {
                        double brg = Geo.Bearing(site.body, q.lat, q.lon, hunter.lat, hunter.lon);
                        q.ZooAlarm(brg, UnityEngine.Random.Range(6f, 12f), rng.NextDouble() < 0.35);
                    }
                }
            }
        }

        // ---- feeding shows

        public bool CanStageShow(string enclosureId)
        {
            return HighLogic.LoadedSceneIsFlight && residentsOut && LiveIn(enclosureId).Any();
        }

        /// <summary>Feeding time. In flight near the zoo with a feeder animal: a live chase. Otherwise the keepers feed
        /// by hand (or, with live prey and no one watching, the chase happens off-camera).</summary>
        public string FeedingShow(string enclosureId, bool livePrey)
        {
            var scen = ZooScenario.Instance; var e = ZooDefs.Facility.Enclosure(enclosureId);
            if (scen == null || e == null) return "No such enclosure.";
            var pred = scen.SpeciesIn(enclosureId);
            if (pred == null) return "The enclosure is empty.";
            ZooResident feeder = livePrey ? scen.TakeFeeder(pred, enclosureId) : null;
            if (feeder == null)
            {
                scen.Fed(enclosureId, 15f);
                return "The keepers throw in the " + (ZooDefs.IsPredator(pred) ? "meat ration" : "feed") + ". The " + pred.displayName + " eats.";
            }
            var preyDef = feeder.Def;
            ZooPen pen;
            if (CanStageShow(enclosureId) && pens.TryGetValue(enclosureId, out pen) && preyDef != null)
            {
                var hunter = LiveIn(enclosureId).OrderBy(c => rng.Next()).First();
                // release the feeder on the far side of the pen
                double hx, hy, hz; site.ToLocal(hunter.lat, hunter.lon, 0, out hx, out hy, out hz);
                double fx = pen.cx - (hx - pen.cx) * 0.8, fz = pen.cz - (hz - pen.cz) * 0.8, la, lo;
                site.FromLocal(fx, fz, out la, out lo);
                var prey = XenoSpawner.Instance.Spawn(preyDef, site.body, la, lo);
                if (prey != null)
                {
                    prey.zooPen = pen; prey.zooFeeder = true;
                    feeders.Add(prey);
                    hunter.ZooAteFeeder += OnAte;
                    hunter.ZooChase(prey, 75f);
                    if (visitors != null) { float sxp, szp, yw; SignSpot(pen, out sxp, out szp, out yw); visitors.Attract(new Vector2(sxp, szp), new Vector2((float)pen.cx, (float)pen.cz), 70f); }
                    return "Feeding time: a " + preyDef.displayName + " is released into the " + e.displayName + ". The " + pred.displayName + " has noticed.";
                }
            }
            scen.Fed(enclosureId, 30f); scen.feedingShows++; scen.FeedingBuzz();
            return "The " + pred.displayName + " catches the " + (preyDef != null ? preyDef.displayName : "feeder") + " while no one is watching.";
        }

        void OnAte(CreatureController hunter)
        {
            hunter.ZooAteFeeder -= OnAte;
            if (ZooScenario.Instance != null && hunter.zooPen != null) { ZooScenario.Instance.Fed(hunter.zooPen.def.id, 30f); ZooScenario.Instance.feedingShows++; ZooScenario.Instance.FeedingBuzz(); }
            ScreenMessages.PostScreenMessage("<color=#C8E08A>The " + hunter.def.displayName + " makes its kill.</color>", 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>Is a loaded vessel near the zoo (for "Transfer to Xenozoo")?</summary>
        public bool Near(Vessel v, double range)
        {
            return root != null && v != null && site != null && v.mainBody == site.body && (v.GetWorldPos3D() - root.transform.position).magnitude < range;
        }

        // ================================================================== dry tunnels

        public static bool InTunnel(Part p) { return p != null && dryKerbals.Contains(p); }

        Vector3 SiteLocal(Vector3 world)
        {
            Vector3 l = root.transform.InverseTransformPoint(world);
            return new Vector3(l.x * builder.sx, l.y, l.z);
        }

        /// <summary>Before physics: an EVA kerbal inside a glass tube below the waterline is dry. Buoyancy is switched off so
        /// the kerbal walks the walkway instead of floating, and the splashed flag is cleared so it walks rather than swims.</summary>
        void TunnelTick()
        {
            if (root == null || tubes.Count == 0 || builder == null || !root.activeInHierarchy)
            {
                if (dryKerbals.Count > 0) { foreach (Part p in dryKerbals.ToList()) RestoreBuoyancy(p); dryKerbals.Clear(); }
                return;
            }
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
            {
                Vessel v = loaded[i];
                if (v == null || !v.isEVA || v.rootPart == null || v.mainBody != site.body) continue;
                Part p = v.rootPart;
                Vector3 pos = p.transform.position;
                if ((pos - root.transform.position).sqrMagnitude > 600f * 600f) { if (dryKerbals.Contains(p)) { RestoreBuoyancy(p); dryKerbals.Remove(p); } continue; }
                Vector3 l = SiteLocal(pos);
                bool inside = false;
                foreach (var t in tubes) if (t.Inside(l, 0.1f)) { inside = true; break; }
                inside &= v.altitude < 1.0;
                if (inside)
                {
                    dryKerbals.Add(p);
                    if (p.partBuoyancy != null) p.partBuoyancy.enabled = false;
                    p.WaterContact = false;
                    p.submergedPortion = 0; p.submergedDynamicPressurekPa = 0;
                    v.Splashed = false;
                }
                else if (dryKerbals.Remove(p)) RestoreBuoyancy(p);
            }
            dryKerbals.RemoveWhere(p => p == null);
        }

        static void RestoreBuoyancy(Part p)
        {
            if (p != null && p.partBuoyancy != null) p.partBuoyancy.enabled = true;
        }
    }
}
