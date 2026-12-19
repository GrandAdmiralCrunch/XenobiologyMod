using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Kerbal visitors on the zoo's paths. They come in at the Guardian Gate, wander the footpath network
    /// (crossing the bridges), stop at the info kiosks to look at the animals, sit on benches, and go home through the
    /// gate. Some are children, some carry balloons. Attendance grows with the facility level and with the number of
    /// species on show, and falls off at night (a few night owls stay for the Night House).
    /// Figures are one combined mesh plus two legs, all sharing one palette material: three draw calls a head (fewer
    /// once dynamic batching takes them), no colliders. They only move while a camera is within a kilometre.
    /// </summary>
    public class ZooVisitors : MonoBehaviour
    {
        ZooBuilder B;
        ZooGrounds.WalkGraph G;
        ZooSite site;
        Func<Vector2, float> walkY;
        readonly List<Vector3> benches = new List<Vector3>();       // x, z, yaw
        readonly List<Vector4> stops = new List<Vector4>();         // kiosk x, z, and the pen centre to look at
        int gate = -1;
        int[] towardGate;                                           // next hop to the gate from each node
        readonly List<Visitor> crowd = new List<Visitor>();
        readonly System.Random rng = new System.Random();
        float spawnTimer, targetTimer;
        int target;
        public static int OnGrounds { get; private set; }

        class Visitor
        {
            public GameObject go; public Transform legL, legR;
            public int from, to; public float s, len, off, speed, scale;
            public Vector2 pos; public float yaw, phase;
            public float leaveAt; public bool leaving;
            public float pause; public Vector2 lookAt; public bool sitting; public int bench = -1;
            public int stopsSeen;
            public bool keeper;
            public int goal = -1; public Vector2 goalLook, goalSpot; public float goalStay; public bool approach;
        }

        readonly Dictionary<int, int[]> hops = new Dictionary<int, int[]>();

        /// <summary>Next hop toward a node from every node (Dijkstra from the goal), cached.</summary>
        int[] HopsTo(int goal)
        {
            int[] h; if (hops.TryGetValue(goal, out h)) return h;
            var dist = Enumerable.Repeat(float.MaxValue, G.nodes.Count).ToArray();
            h = Enumerable.Repeat(-1, G.nodes.Count).ToArray();
            dist[goal] = 0f;
            var open = new List<int> { goal };
            while (open.Count > 0)
            {
                int u = open[0]; foreach (int i in open) if (dist[i] < dist[u]) u = i;
                open.Remove(u);
                foreach (var e in G.adj[u])
                {
                    float d = dist[u] + (G.nodes[e.Key] - G.nodes[u]).magnitude;
                    if (d < dist[e.Key]) { dist[e.Key] = d; h[e.Key] = u; if (!open.Contains(e.Key)) open.Add(e.Key); }
                }
            }
            return hops[goal] = h;
        }

        /// <summary>Send a visitor (or keeper) to stand at `spot` looking at `look` for `stay` seconds.</summary>
        void SendTo(Visitor v, Vector2 spot, Vector2 look, float stay)
        {
            int n = G.Nearest(spot);
            if (n < 0) return;
            v.goal = n; v.goalSpot = spot; v.goalLook = look; v.goalStay = stay; v.approach = false;
            v.sitting = false; v.bench = -1; v.pause = 0f;
        }

        /// <summary>A feeding show: nearby visitors hurry to the rail in front of the enclosure's kiosk to watch.</summary>
        public void Attract(Vector2 kiosk, Vector2 pen, float duration)
        {
            Vector2 toward = (kiosk - pen).normalized, side = new Vector2(toward.y, -toward.x);
            int sent = 0;
            foreach (var v in crowd)
            {
                if (v.keeper || v.leaving || (v.pos - kiosk).magnitude > 110f || rng.NextDouble() > 0.75) continue;
                // a loose arc in front of the kiosk, a couple of metres back
                Vector2 spot = kiosk + toward * (1.2f + (float)rng.NextDouble() * 2.5f) + side * (((float)rng.NextDouble() - 0.5f) * 9f);
                SendTo(v, spot, pen, duration);
                v.leaveAt = Mathf.Max(v.leaveAt, Time.time + duration + 30f);
                sent++;
            }
            if (sent > 0) XenoLog.Dbg("Xenozoo: " + sent + " visitors come to watch the feeding");
        }

        public void Init(ZooBuilder b, ZooGrounds g, ZooSite s, IEnumerable<Vector4> kioskStops)
        {
            ZooKerbals.Attendance(ZooScenario.Instance);      // today's attendance, known before the first crowd is made
            B = b; site = s;
            G = g.BuildWalkGraph();
            walkY = g.WalkY;
            benches.AddRange(g.benchSpots);
            stops.AddRange(kioskStops);
            ZooKerbals.Indoors(G, stops, this);      // walks through the halls (XENOZOO_INDOOR_WALKS), a stop at every exhibit inside, clear lanes
            var f = ZooDefs.Facility;
            gate = G.Nearest(g.EntranceBottom ?? new Vector2(0f, -f.back + 2f));   // visitors arrive up the entrance ramp
            if (gate < 0) { enabled = false; return; }
            // next hop to the gate (breadth first, edges weighted by length)
            var dist = Enumerable.Repeat(float.MaxValue, G.nodes.Count).ToArray();
            towardGate = Enumerable.Repeat(-1, G.nodes.Count).ToArray();
            dist[gate] = 0f;
            var open = new List<int> { gate };
            while (open.Count > 0)
            {
                int u = open.OrderBy(i => dist[i]).First(); open.Remove(u);
                foreach (var e in G.adj[u])
                {
                    float d = dist[u] + (G.nodes[e.Key] - G.nodes[u]).magnitude;
                    if (d < dist[e.Key]) { dist[e.Key] = d; towardGate[e.Key] = u; if (!open.Contains(e.Key)) open.Add(e.Key); }
                }
            }
            target = Target();
            // the keepers, going about their rounds
            var scen = ZooScenario.Instance;
            int keepers = scen != null ? Mathf.Clamp(scen.Keepers.Count, 0, 8) : 0;
            for (int i = 0; i < keepers && stops.Count > 0; i++) SpawnKeeper();
            // a crowd already about when the zoo appears
            int first = ZooKerbals.FirstCrowd(target, ZooScenario.Instance);      // the visitors already in the zoo when it loads
            for (int i = 0; i < first; i++) Spawn(true);
            XenoLog.Info(string.Format("Xenozoo visitors: walk graph {0} nodes, {1} stops, {2} benches, {3} visitors", G.nodes.Count, stops.Count, benches.Count, crowd.Count));
        }

        int Target()
        {
            var scen = ZooScenario.Instance; if (scen == null) return 0;
            // the crowd you see follows the day's attendance (a few thousand a day fills the paths)
            int n = Mathf.Clamp(Mathf.RoundToInt(3f + (float)scen.visitorsPerDay / 45f), 3, 70);
            bool day = true;
            try { day = Geo.IsDaylight(site.body, site.lat, site.lon); } catch (Exception swallowedEx) { XenoLog.Swallowed("ZooVisitors:133", swallowedEx); }
            return day ? n : Mathf.Max(2, n / 8);
        }

        // ------------------------------------------------------------------ figures

        static Material palette;
        static Texture2D paletteTex;
        static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
        static Mesh cube, sphere, cyl;
        const int Cells = 8;

        // palette cells: 0 skin, 1 eye white, 2 pupil, 3 shoe, 4-15 shirts, 16-23 trousers, 24-31 hats/balloons
        static readonly Color[] Pal = {
            new Color(0.56f, 0.78f, 0.33f), Color.white, new Color(0.05f, 0.05f, 0.05f), new Color(0.2f, 0.17f, 0.14f),
            new Color(0.9f, 0.9f, 0.88f), new Color(0.85f, 0.45f, 0.12f), new Color(0.2f, 0.42f, 0.75f), new Color(0.8f, 0.2f, 0.22f),
            new Color(0.95f, 0.8f, 0.25f), new Color(0.3f, 0.6f, 0.35f), new Color(0.55f, 0.3f, 0.65f), new Color(0.2f, 0.65f, 0.7f),
            new Color(0.95f, 0.55f, 0.6f), new Color(0.35f, 0.35f, 0.38f), new Color(0.96f, 0.96f, 0.96f), new Color(0.98f, 0.6f, 0.2f),
            new Color(0.2f, 0.24f, 0.36f), new Color(0.45f, 0.36f, 0.25f), new Color(0.22f, 0.22f, 0.24f), new Color(0.7f, 0.66f, 0.55f),
            new Color(0.3f, 0.4f, 0.55f), new Color(0.6f, 0.6f, 0.6f), new Color(0.4f, 0.48f, 0.3f), new Color(0.15f, 0.15f, 0.18f),
            new Color(0.95f, 0.2f, 0.25f), new Color(0.2f, 0.55f, 0.95f), new Color(0.98f, 0.85f, 0.2f), new Color(0.4f, 0.85f, 0.4f),
            new Color(0.85f, 0.4f, 0.9f), new Color(0.92f, 0.88f, 0.7f), new Color(0.2f, 0.2f, 0.2f), new Color(0.9f, 0.55f, 0.15f) };

        static void Init()
        {
            if (palette != null) return;
            paletteTex = new Texture2D(Cells * 4, Cells * 4, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "xenozoo_visitor_palette" };
            for (int i = 0; i < Cells * Cells; i++)
            {
                Color c = Pal[i % Pal.Length];
                int cx = i % Cells, cy = i / Cells;
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) paletteTex.SetPixel(cx * 4 + x, cy * 4 + y, c);
            }
            paletteTex.Apply(false, true);
            palette = new Material(Shader.Find("KSP/Diffuse") ?? Shader.Find("Legacy Shaders/Diffuse")) { mainTexture = paletteTex };
            palette.enableInstancing = true;
            cube = PrimMesh(PrimitiveType.Cube); sphere = PrimMesh(PrimitiveType.Sphere); cyl = PrimMesh(PrimitiveType.Cylinder);
        }

        static Mesh PrimMesh(PrimitiveType t)
        {
            var g = GameObject.CreatePrimitive(t); Mesh m = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g); return m;
        }

        static Vector2 CellUV(int i) { return new Vector2(((i % Cells) + 0.5f) / Cells, ((i / Cells) + 0.5f) / Cells); }

        class Part { public Mesh m; public Matrix4x4 t; public int col; public Part(Mesh m, Vector3 p, Vector3 s, int col, Vector3? e = null) { this.m = m; t = Matrix4x4.TRS(p, Quaternion.Euler(e ?? Vector3.zero), s); this.col = col; } }

        static Mesh Combine(string key, List<Part> parts)
        {
            Mesh cached; if (meshCache.TryGetValue(key, out cached) && cached != null) return cached;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            foreach (var p in parts)
            {
                int o = v.Count; Vector2 c = CellUV(p.col);
                var mv = p.m.vertices; var mn = p.m.normals; var mt = p.m.triangles;
                for (int i = 0; i < mv.Length; i++) { v.Add(p.t.MultiplyPoint3x4(mv[i])); n.Add(p.t.MultiplyVector(mn[i]).normalized); uv.Add(c); }
                foreach (int i in mt) tri.Add(o + i);
            }
            var m = new Mesh { name = "xenozooVisitor_" + key };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            return meshCache[key] = m;
        }

        /// <summary>A visitor: big green kerbal head, shirt, arms; extras by kind (0 plain, 1 sun hat, 2 cap, 3 balloon, 4 camera).</summary>
        Visitor Figure(int shirt, int trousers, int extra, int extraCol, float scale)
        {
            Init();
            string key = shirt + "_" + extra + "_" + extraCol;
            var parts = new List<Part>
            {
                new Part(sphere, new Vector3(0f, 0.92f, 0f), new Vector3(0.52f, 0.5f, 0.5f), 0),                       // head
                new Part(sphere, new Vector3(-0.1f, 0.97f, -0.2f), new Vector3(0.14f, 0.15f, 0.1f), 1),
                new Part(sphere, new Vector3(0.1f, 0.97f, -0.2f), new Vector3(0.14f, 0.15f, 0.1f), 1),
                new Part(sphere, new Vector3(-0.1f, 0.97f, -0.25f), new Vector3(0.06f, 0.07f, 0.04f), 2),
                new Part(sphere, new Vector3(0.1f, 0.97f, -0.25f), new Vector3(0.06f, 0.07f, 0.04f), 2),
                new Part(cube, new Vector3(0f, 0.84f, -0.235f), new Vector3(0.16f, 0.025f, 0.02f), 2),                  // a grin
                new Part(cyl, new Vector3(0f, 0.5f, 0f), new Vector3(0.36f, 0.2f, 0.3f), shirt),                       // torso
                new Part(sphere, new Vector3(0f, 0.68f, 0f), new Vector3(0.36f, 0.14f, 0.3f), shirt),
                new Part(cyl, new Vector3(-0.22f, 0.5f, 0f), new Vector3(0.1f, 0.15f, 0.1f), shirt, new Vector3(0f, 0f, -12f)),
                new Part(cyl, new Vector3(0.22f, 0.5f, 0f), new Vector3(0.1f, 0.15f, 0.1f), shirt, new Vector3(0f, 0f, 12f)),
                new Part(sphere, new Vector3(-0.25f, 0.34f, 0f), new Vector3(0.09f, 0.09f, 0.09f), 0),
                new Part(sphere, new Vector3(0.25f, 0.34f, 0f), new Vector3(0.09f, 0.09f, 0.09f), 0),
                new Part(cube, new Vector3(0f, 0.3f, 0f), new Vector3(0.32f, 0.08f, 0.26f), 16 + trousers % 8),          // belt / hips
            };
            switch (extra)
            {
                case 1: parts.Add(new Part(cyl, new Vector3(0f, 1.17f, 0f), new Vector3(0.62f, 0.01f, 0.62f), 24 + extraCol % 8)); parts.Add(new Part(cyl, new Vector3(0f, 1.22f, 0f), new Vector3(0.34f, 0.06f, 0.34f), 24 + extraCol % 8)); break;
                case 2: parts.Add(new Part(sphere, new Vector3(0f, 1.12f, 0.02f), new Vector3(0.44f, 0.22f, 0.44f), 24 + extraCol % 8)); parts.Add(new Part(cube, new Vector3(0f, 1.1f, -0.22f), new Vector3(0.24f, 0.02f, 0.16f), 24 + extraCol % 8)); break;
                case 3:
                    parts.Add(new Part(cube, new Vector3(0.27f, 1.05f, 0f), new Vector3(0.008f, 1.4f, 0.008f), 29));
                    parts.Add(new Part(sphere, new Vector3(0.27f, 1.9f, 0f), new Vector3(0.36f, 0.42f, 0.36f), 24 + extraCol % 6)); break;
                case 5:
                    parts.Add(new Part(sphere, new Vector3(0f, 1.12f, 0.02f), new Vector3(0.44f, 0.22f, 0.44f), 22)); parts.Add(new Part(cube, new Vector3(0f, 1.1f, -0.22f), new Vector3(0.24f, 0.02f, 0.16f), 22));
                    parts.Add(new Part(cyl, new Vector3(0.3f, 0.2f, 0f), new Vector3(0.2f, 0.1f, 0.2f), 21)); parts.Add(new Part(cube, new Vector3(0.3f, 0.33f, 0f), new Vector3(0.18f, 0.015f, 0.015f), 13)); break;
                case 4: parts.Add(new Part(cube, new Vector3(0f, 0.55f, -0.19f), new Vector3(0.16f, 0.1f, 0.08f), 30)); parts.Add(new Part(cyl, new Vector3(0f, 0.55f, -0.25f), new Vector3(0.06f, 0.03f, 0.06f), 13, new Vector3(90f, 0f, 0f))); break;
            }
            var go = new GameObject("visitor");
            go.transform.SetParent(transform, false);
            var body = new GameObject("body"); body.transform.SetParent(go.transform, false);
            body.AddComponent<MeshFilter>().sharedMesh = Combine(key, parts);
            body.AddComponent<MeshRenderer>().sharedMaterial = palette;
            Mesh leg = Combine("leg" + trousers, new List<Part> { new Part(cyl, new Vector3(0f, -0.14f, 0f), new Vector3(0.12f, 0.14f, 0.12f), 16 + trousers % 8), new Part(cube, new Vector3(0f, -0.28f, -0.04f), new Vector3(0.13f, 0.06f, 0.2f), 3) });
            var v = new Visitor { go = go, scale = scale };
            foreach (float sx in new[] { -1f, 1f })
            {
                var l = new GameObject("leg"); l.transform.SetParent(go.transform, false); l.transform.localPosition = new Vector3(sx * 0.09f, 0.29f, 0f);
                l.AddComponent<MeshFilter>().sharedMesh = leg; l.AddComponent<MeshRenderer>().sharedMaterial = palette;
                if (sx < 0) v.legL = l.transform; else v.legR = l.transform;
            }
            go.transform.localScale = Vector3.one * scale;
            // a copy of the stock EVA kerbal model in place of the figure above, which stays as the fallback (ZooKerbals)
            ZooKerbals.Dress(v.go, extra, crowd, ZooScenario.Instance != null ? ZooScenario.Instance.Keepers : null);
            return v;
        }

        // ------------------------------------------------------------------ crowd

        void Spawn(bool anywhere)
        {
            bool child = rng.NextDouble() < 0.25;
            int extra = rng.NextDouble() < 0.55 ? 0 : 1 + rng.Next(4);
            if (child && rng.NextDouble() < 0.45) extra = 3;     // children get the balloons
            var v = Figure(4 + rng.Next(12), rng.Next(8), extra, rng.Next(8), child ? 0.68f : 0.95f + (float)rng.NextDouble() * 0.12f);
            v.speed = (child ? 1.4f : 1.05f) + (float)rng.NextDouble() * 0.35f;
            v.phase = (float)rng.NextDouble() * 10f;
            v.leaveAt = Time.time + 120f + (float)rng.NextDouble() * 360f;
            if (anywhere)
            {
                int a = rng.Next(G.nodes.Count); int guard = 0;
                while (G.adj[a].Count == 0 && guard++ < 50) a = rng.Next(G.nodes.Count);
                if (G.adj[a].Count == 0) { Destroy(v.go); return; }
                StartEdge(v, a, G.adj[a][rng.Next(G.adj[a].Count)].Key);
                v.s = (float)rng.NextDouble() * v.len;
            }
            else StartEdge(v, gate, G.adj[gate][rng.Next(G.adj[gate].Count)].Key);
            v.pos = Point(v);
            crowd.Add(v);
        }

        void SpawnKeeper()
        {
            var v = Figure(19, 1, 5, 1, 1.0f);   // khaki shirt, brown trousers, cap and a feed bucket
            v.keeper = true; v.speed = 1.15f; v.phase = (float)rng.NextDouble() * 10f; v.leaveAt = float.MaxValue;
            int a = rng.Next(G.nodes.Count), guard = 0;
            while (G.adj[a].Count == 0 && guard++ < 50) a = rng.Next(G.nodes.Count);
            StartEdge(v, a, G.adj[a][0].Key);
            v.pos = Point(v);
            crowd.Add(v);
            NextRound(v);
        }

        void NextRound(Visitor v)
        {
            var st = stops[rng.Next(stops.Count)];
            Vector2 k = new Vector2(st.x, st.y), pen = new Vector2(st.z, st.w);
            // keepers work at the fence beside the kiosk, not in front of it
            Vector2 d = (pen - k).normalized, side = new Vector2(d.y, -d.x) * (rng.NextDouble() < 0.5 ? -2.6f : 2.6f);
            SendTo(v, k + side + d * 0.8f, pen, 15f + (float)rng.NextDouble() * 25f);
        }

        void StartEdge(Visitor v, int a, int b)
        {
            v.from = a; v.to = b; v.s = 0f;
            v.len = Mathf.Max(0.1f, (G.nodes[b] - G.nodes[a]).magnitude);
            float w = G.adj[a].First(e => e.Key == b).Value;
            v.off = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Max(0f, w * 0.5f - 0.7f);
            v.off = ZooKerbals.Lane(v.off, a, b);      // kept to the part of the path that is clear of posts, signs and benches
        }

        Vector2 Point(Visitor v)
        {
            Vector2 a = G.nodes[v.from], b = G.nodes[v.to], d = (b - a) / v.len;
            return a + d * v.s + new Vector2(d.y, -d.x) * v.off;
        }

        int NextNode(Visitor v)
        {
            int at = v.to;
            if (v.goal >= 0) { var h = HopsTo(v.goal); return h[at] >= 0 ? h[at] : v.from; }
            if (v.leaving) return towardGate[at] >= 0 ? towardGate[at] : v.from;
            var opts = G.adj[at].Where(e => e.Key != v.from).ToList();
            if (opts.Count == 0) return v.from;
            return opts[ZooKerbals.Pick(rng, opts.Count, opts, at, G.nodes, G.adj, stops)].Key;      // fewer walks toward empty enclosures
        }

        static Camera Cam()
        {
            if (HighLogic.LoadedSceneIsFlight && FlightCamera.fetch != null && FlightCamera.fetch.mainCamera != null) return FlightCamera.fetch.mainCamera;
            return Camera.main;
        }

        void Update()
        {
            ZooKerbals.Tick();
            if (G == null) return;
            Camera cam = Cam();
            float camD = cam != null ? (cam.transform.position - transform.position).magnitude : 0f;
            bool near = camD < 1000f;
            foreach (var v in crowd) if (v.go.activeSelf != near) v.go.SetActive(near);
            OnGrounds = crowd.Count(v => !v.keeper);
            if (!near) return;

            targetTimer -= Time.deltaTime;
            if (targetTimer <= 0f) { targetTimer = 20f; target = Target(); }
            spawnTimer -= Time.deltaTime;
            int staying = crowd.Count(v => !v.leaving && !v.keeper);
            if (spawnTimer <= 0f)
            {
                spawnTimer = 1.5f + (float)rng.NextDouble() * 2.5f;
                if (staying < target) Spawn(false);
                else if (staying > target + 2) { var v = crowd.FirstOrDefault(x => !x.leaving && !x.keeper && x.goal < 0); if (v != null) v.leaving = true; }
            }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            bool animate = camD < 400f;
            for (int i = crowd.Count - 1; i >= 0; i--)
            {
                var v = crowd[i];
                if (!Step(v, dt)) { Destroy(v.go); crowd.RemoveAt(i); continue; }
                Pose(v, animate);
            }
        }

        /// <summary>One visitor's tick. False when it has left through the gate.</summary>
        bool Step(Visitor v, float dt)
        {
            if (!v.keeper && !v.leaving && v.goal < 0 && Time.time > v.leaveAt) { v.leaving = true; v.sitting = false; v.pause = 0f; }
            if (v.pause > 0f)
            {
                v.pause -= dt;
                Vector2 d = v.lookAt - v.pos;
                if (d.sqrMagnitude > 0.01f) v.yaw = Mathf.MoveTowardsAngle(v.yaw, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 120f * dt);
                if (v.pause <= 0f)
                {
                    v.sitting = false; v.bench = -1;
                    if (v.goal >= 0) { v.goal = -1; v.approach = false; if (v.keeper) NextRound(v); }
                }
                return true;
            }
            if (v.approach)
            {   // the last few metres off the path to the spot
                Vector2 d = v.goalSpot - v.pos;
                float st = v.speed * dt;
                if (d.magnitude <= st) { v.pos = v.goalSpot; v.approach = false; v.pause = v.goalStay; v.lookAt = v.goalLook; return true; }
                v.pos += d.normalized * st;
                v.yaw = Mathf.MoveTowardsAngle(v.yaw, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 240f * dt);
                return true;
            }
            v.s += v.speed * dt;
            if (v.s >= v.len)
            {
                if (v.leaving && v.to == gate) return false;
                if (v.goal >= 0 && v.to == v.goal) { v.approach = true; v.s = v.len; return true; }
                int nx = NextNode(v);
                StartEdge(v, v.to, nx);
            }
            Vector2 want = Point(v), step = want - v.pos;
            float maxStep = v.speed * dt * 1.6f;
            if (step.magnitude > maxStep) step = step.normalized * maxStep;
            if (step.sqrMagnitude > 1e-6f) v.yaw = Mathf.MoveTowardsAngle(v.yaw, Mathf.Atan2(step.x, step.y) * Mathf.Rad2Deg, 240f * dt);
            v.pos += step;
            if (!v.leaving && v.goal < 0 && !v.keeper) Distract(v);
            return true;
        }

        /// <summary>Stop to look at an exhibit, or sit down on a free bench.</summary>
        void Distract(Visitor v)
        {
            if (rng.NextDouble() > 0.02) return;      // checked about once a second each
            foreach (var st in stops)
            {
                Vector2 k = new Vector2(st.x, st.y);
                if ((k - v.pos).sqrMagnitude < 25f && rng.NextDouble() < ZooKerbals.StopChance(st))      // 0.6 at an exhibit with animals, seldom at an empty one
                {
                    v.pause = 6f + (float)rng.NextDouble() * 12f; v.lookAt = new Vector2(st.z, st.w); v.stopsSeen++;
                    return;
                }
            }
            for (int b = 0; b < benches.Count; b++)
            {
                Vector2 p = new Vector2(benches[b].x, benches[b].y);
                if ((p - v.pos).sqrMagnitude > 16f || rng.NextDouble() > 0.35 || crowd.Any(o => o.bench == b)) continue;
                v.sitting = true; v.bench = b; v.pause = 15f + (float)rng.NextDouble() * 30f;
                v.pos = p; float yaw = benches[b].z; v.yaw = yaw;
                v.lookAt = p + new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)) * -3f;
                v.yaw = yaw + 180f;
                return;
            }
        }

        void Pose(Visitor v, bool animate)
        {
            v.pos = ZooKerbals.Clear(v.pos, v.go, v.scale, v.sitting);      // round posts, signs, trees and each other
            ZooKerbals.Pose(v.go, v.pause, v.sitting, v.speed, v.scale, animate);
            float y = ZooKerbals.Floor(walkY(v.pos), v.pos);      // on a hall's floor when inside one
            float bob = 0f, swing = 0f;
            bool walking = v.pause <= 0f;
            if (animate && walking)
            {
                float t = Time.time * v.speed * 4.2f / Mathf.Max(0.5f, v.scale) + v.phase;
                swing = Mathf.Sin(t) * 28f; bob = 0f;      // the kerbal model's own walk moves the body: no added bob
            }
            if (v.sitting) { y += 0.18f * v.scale; swing = 0f; }
            v.go.transform.localPosition = B.P(v.pos.x, y + bob, v.pos.y);
            v.go.transform.localRotation = Quaternion.Euler(0f, (v.yaw + 180f) * B.sx, 0f);   // the figure's face is its -z
            if (!animate) return;
            if (v.sitting) { v.legL.localRotation = Quaternion.Euler(80f, 0f, 0f); v.legR.localRotation = Quaternion.Euler(80f, 0f, 0f); }
            else { v.legL.localRotation = Quaternion.Euler(swing, 0f, 0f); v.legR.localRotation = Quaternion.Euler(-swing, 0f, 0f); }
        }

        void OnDestroy() { OnGrounds = 0; }
    }
}
