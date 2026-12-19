using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Xenobiology;

// Keeps the zoo's animals inside their enclosures ("insects on the roof or clipping cannot happen"),
// in flight and at the Space Center. What was wrong:
//  - An animal finds its ground by looking straight down from high above. For the insects' cases that is the roof of the
//    Insectarium, so they were put on the roof and then pressed against the lids of their cases by the enclosure's ceiling.
//    In a case the ground is now always the case's own soil.
//  - What hovers (butterflies, moths) measures its height from the natural terrain under the zoo and chooses it without
//    regard to the ceiling, so it was pressed against the dome or lid all the time. Now both are the enclosure's.
//  - The mod allows for an animal's length only, not for its wings, and takes a dome for rounder than it is built: wings cut
//    through the glass and the ribs. Now each animal's real body is measured, wings spread, and kept clear of walls, dome,
//    lid, the trees in the Songbird Aviary and the planting at the back of the insects' cases.
// Birds in paddocks without a roof fly above them as they like: that is intended.
[KSPAddon(KSPAddon.Startup.MainMenu, true)]
public class XenozooPens : MonoBehaviour
{
    private const string Tag = XenozooKsc.Tag;
    public const double Planting = 1.25;        // m at the back of an insects' case (ZooModels.Terrarium)
    private const double Soil = 0.1;            // on the case's floor

    private struct Body
    {
        public float around, up, down;          // from the animal's own origin, m at full size
        public float reach;                     // the farthest point in any direction
        public int looks;
        public float next;
    }

    private static readonly Dictionary<string, Body> bodies = new Dictionary<string, Body>();
    private static AccessTools.FieldRef<CreatureController, double> groundAlt, targetHeading;
    private static AccessTools.FieldRef<CreatureController, float> cruiseHeight;
    private static CreatureController current;      // whose Update is running
    private static ZooPen spawning;                 // where an animal is just being put
    private static Mesh baked;
    private static int failures;

    private void Start()
    {
        try
        {
            Patch();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "the zoo's animals are not kept in: " + e);
        }
    }

    private static MethodInfo Need(Type t, string name)
    {
        MethodInfo m = AccessTools.Method(t, name);
        if (m == null)
        {
            throw new MissingMethodException(t.Name, name);
        }
        return m;
    }

    private static void Patch()
    {
        groundAlt = AccessTools.FieldRefAccess<CreatureController, double>("groundAlt");
        targetHeading = AccessTools.FieldRefAccess<CreatureController, double>("targetHeading");
        cruiseHeight = AccessTools.FieldRefAccess<CreatureController, float>("cruiseHeight");
        MethodInfo ground = Need(typeof(Geo), "GroundAltitude");
        MethodInfo update = Need(typeof(CreatureController), "Update");
        MethodInfo probe = Need(typeof(CreatureController), "ProbeTerrain");
        MethodInfo constrain = Need(typeof(CreatureController), "ZooConstrain");
        MethodInfo spawn = Need(typeof(ZooFacility), "SpawnInPen");
        Type me = typeof(XenozooPens);
        Harmony h = new Harmony("XenozooPens");
        h.Patch(ground, new HarmonyMethod(me, nameof(GroundPrefix)));
        h.Patch(update, new HarmonyMethod(me, nameof(UpdatePrefix)), null, null, new HarmonyMethod(me, nameof(UpdateFinalizer)));
        h.Patch(probe, new HarmonyMethod(me, nameof(ProbePrefix)));
        h.Patch(constrain, null, new HarmonyMethod(me, nameof(ConstrainPostfix)));
        h.Patch(spawn, new HarmonyMethod(me, nameof(SpawnPrefix)), new HarmonyMethod(me, nameof(SpawnPostfix)), null, new HarmonyMethod(me, nameof(SpawnFinalizer)));
    }

    // ---- patches ----

    private static void UpdatePrefix(CreatureController __instance)
    {
        current = __instance;
    }

    private static Exception UpdateFinalizer(Exception __exception)
    {
        current = null;
        return __exception;
    }

    private static void SpawnPrefix(ZooPen pen)
    {
        spawning = pen;
    }

    private static Exception SpawnFinalizer(Exception __exception)
    {
        spawning = null;
        return __exception;
    }

    private static void SpawnPostfix(CreatureController __result)
    {
        if (__result == null)
        {
            return;
        }
        Keep(__result, 10f);
        __result.transform.position = __result.WorldPos;
    }

    private static bool InCase(ZooPen pen)
    {
        return pen != null && pen.site != null && pen.def.kind == ZooKind.Vivarium;
    }

    private static bool GroundPrefix(CelestialBody b, double lat, double lon, ref Vector3 normal, ref double __result)
    {
        ZooPen pen = spawning ?? (current == null ? null : current.zooPen);
        if (!InCase(pen))
        {
            return true;
        }
        normal = b.GetSurfaceNVector(lat, lon);
        __result = pen.site.alt + pen.floorY + Soil;
        return false;
    }

    // the ground of what flies
    private static bool ProbePrefix(CreatureController __instance, bool flying, ref Vector3 nrm, ref bool fresh, ref double __result)
    {
        ZooPen pen = __instance.zooPen;
        if (!flying || pen == null || pen.site == null || !pen.hasCeiling || pen.water)
        {
            return true;
        }
        nrm = Vector3.zero;
        fresh = true;
        __result = pen.site.alt + pen.floorY + Soil;
        return false;
    }

    private static void ConstrainPostfix(CreatureController __instance, float dt)
    {
        if (failures > 20)
        {
            return;
        }
        try
        {
            Keep(__instance, dt);
            Avoid(__instance);
        }
        catch (Exception e)
        {
            if (failures++ == 0)
            {
                Debug.LogError(Tag + "keeping an animal in: " + e);
            }
        }
    }

    // ---- the enclosures ----

    private static void Keep(CreatureController c, float dt)
    {
        ZooPen pen = c.zooPen;
        if (pen == null || pen.site == null || !pen.hasCeiling || pen.water)
        {
            return;
        }
        Body body = Measure(c);
        float size = c.transform.localScale.x;
        double around = body.around * size, up = body.up * size, down = body.down * size;
        bool flies = c.airborne || c.def.habitat == Habitat.Air;
        bool inCase = InCase(pen);
        double floor = pen.floorY + (inCase || flies ? Soil : 0.0);
        double lo = flies ? floor + Math.Max(0.1, down) + 0.05 : floor;

        pen.site.ToLocal(c.lat, c.lon, c.alt, out double x, out _, out double z);
        double x1 = x, z1 = z;
        if (inCase || flies)
        {
            Apart(c, around, up, down, dt, ref x, ref z);
        }
        double x0 = x, z0 = z, mx = pen.cx, mz = pen.cz, hi, most;
        if (inCase)
        {
            mz -= Planting * 0.5;
            x = Within(x, pen.cx - pen.halfW + around + 0.12, pen.cx + pen.halfW - around - 0.12);
            z = Within(z, pen.cz - pen.halfL + around + 0.12, pen.cz + pen.halfL - Planting - around - 0.05);
            hi = most = pen.floorY + pen.ceilingH - up - 0.12;
            if (!flies)
            {
                // nose up or nose down in a leap: the other end is not to dip into the soil
                Vector3 n = pen.site.body.GetSurfaceNVector(c.lat, c.lon);
                lo += around * Mathf.Abs(Vector3.Dot(c.transform.forward, n));
            }
        }
        else if (pen.dome)
        {
            // an ellipsoid inside the dome: smaller by the body, the ribs and the flat panels
            double r = pen.radius - around - 0.35, h = pen.ceilingH - Math.Max(up, around * 0.5) - 0.35;
            double least = Math.Min(0.9, (lo - pen.floorY + 0.3) / h);
            double far = r * Math.Sqrt(1.0 - least * least);
            double dx = x - pen.cx, dz = z - pen.cz, d = Math.Sqrt(dx * dx + dz * dz);
            if (d > far)
            {
                dx *= far / d;
                dz *= far / d;
                d = far;
            }
            x = pen.cx + dx;
            z = pen.cz + dz;
            most = pen.floorY + h;
            hi = pen.floorY + h * Math.Sqrt(1.0 - d / r * (d / r));
            if (flies && pen.def.kind == ZooKind.Aviary && string.IsNullOrEmpty(pen.def.model))
            {
                Trees(pen, ref x, ref z, c.alt - pen.site.alt, around, up, down);
            }
        }
        else
        {
            double room = pen.wedge ? (pen.r1 - pen.r0) * 0.5 : Math.Min(pen.halfW, pen.halfL);
            double margin = Math.Min(Math.Max(pen.Margin(c.def), around + 0.15), room * 0.9);
            pen.ClampLocal(ref x, ref z, margin);
            hi = most = pen.floorY + pen.ceilingH - up - 0.15;
            Net net = flies ? NetOf(pen) : null;
            if (net != null)
            {
                // under a tent's sagging net: where that hangs too low, nearer to the middle
                double under = net.Low(x - pen.cx, z - pen.cz, around + 0.2) - up - 0.2;
                for (int i = 0; i < 30 && under < lo + 0.3; i++)
                {
                    x += (pen.cx - x) * 0.06;
                    z += (pen.cz - z) * 0.06;
                    under = net.Low(x - pen.cx, z - pen.cz, around + 0.2) - up - 0.2;
                }
                hi = Math.Min(hi, under);
                // the visitors' bridge runs through its middle
                double aside = around + 1.5;
                if (Math.Abs(z - pen.cz) < aside && c.alt - pen.site.alt - down < 5.4)
                {
                    z = pen.cz + (z < pen.cz ? -aside : aside);
                }
            }
        }
        hi = Math.Max(hi, lo);
        most = Math.Max(most, lo);

        if (x != x1 || z != z1)
        {
            pen.site.FromLocal(x, z, out c.lat, out c.lon);
        }
        if (x != x0 || z != z0)
        {
            // turn back toward the middle, if it is not about to
            pen.site.FromLocal(mx, mz, out double la, out double lo2);
            double home = Geo.Bearing(c.body, c.lat, c.lon, la, lo2);
            if (Math.Abs(Mathf.DeltaAngle((float)targetHeading(c), (float)home)) > 75f)
            {
                targetHeading(c) = home + UnityEngine.Random.Range(-50f, 50f);
            }
        }
        double y = c.alt - pen.site.alt;
        if (flies || inCase)
        {
            if (y > hi)
            {
                c.alt = pen.site.alt + hi;
                c.vSpeed = Mathf.Min(c.vSpeed, 0f);
            }
            else if (y < lo)
            {
                c.alt = pen.site.alt + lo;
                c.vSpeed = Mathf.Max(c.vSpeed, 0f);
            }
        }
        if (inCase)
        {
            groundAlt(c) = pen.site.alt + floor;
        }
        if (c.def.habitat == Habitat.Air)
        {
            float least = (float)(lo - floor), top = (float)(most - floor);
            if (cruiseHeight(c) < least || cruiseHeight(c) > top)
            {
                cruiseHeight(c) = UnityEngine.Random.Range(least, top);     // not all of them just under the roof
            }
        }
    }

    // Not through what stands in the enclosure: shelters and their posts, troughs, rocks, the
    // island's hut, dead wood, the farm's barn and hay. Their colliders are ZooKerbals.Obstacles (added before
    // the zoo is baked); the animals do not use physics, so a body that touches one is moved clear across
    // the ground and turned away from it.
    private static readonly Collider[] near = new Collider[16];
    private static void Avoid(CreatureController c)
    {
        ZooPen pen = c.zooPen;
        if (pen == null || pen.site == null || pen.water || ZooKerbals.Obstacles.Count == 0)
        {
            return;
        }
        Body body = Measure(c);
        float size = c.transform.localScale.x;
        float r = Mathf.Max(0.08f, body.around * size), up = body.up * size, down = body.down * size;
        CelestialBody planet = pen.site.body;
        Vector3d at = planet.GetWorldSurfacePosition(c.lat, c.lon, c.alt);
        Vector3 n = planet.GetSurfaceNVector(c.lat, c.lon);
        Vector3 p = at;
        Vector3 bottom = p - n * down, top = p + n * up;
        Vector3 a = bottom + n * Mathf.Min(r, (up + down) * 0.5f), b = top - n * Mathf.Min(r, (up + down) * 0.5f);
        int hits = Physics.OverlapCapsuleNonAlloc(a, b, r, near, 1 << 15, QueryTriggerInteraction.Ignore);
        Vector3 push = Vector3.zero;
        Vector3 mid = (bottom + top) * 0.5f;
        for (int i = 0; i < hits; i++)
        {
            if (near[i] != null && ZooKerbals.Obstacles.Contains(near[i]))
            {
                push += ZooKerbals.Away(near[i], mid, n, r);
            }
        }
        if (push.sqrMagnitude < 1e-8f)
        {
            return;
        }
        if (push.magnitude > 0.5f)
        {
            push = push.normalized * 0.5f;
        }
        Vector3d to = at + (Vector3d)push;
        double la = planet.GetLatitude(to), lo = planet.GetLongitude(to);
        // turned away, if it is heading into it
        double away = Geo.Bearing(c.body, c.lat, c.lon, la, lo);
        if (Math.Abs(Mathf.DeltaAngle((float)targetHeading(c), (float)away)) > 80f)
        {
            targetHeading(c) = away + UnityEngine.Random.Range(-45f, 45f);
        }
        c.lat = la;
        c.lon = lo;
    }

    // Room for each other: those whose bodies would touch draw aside
    private static void Apart(CreatureController c, double around, double up, double down, float dt, ref double x, ref double z)
    {
        double px = 0, pz = 0;
        if (XenoSpawner.Instance == null)
        {
            return;
        }
        foreach (CreatureController o in XenoSpawner.Instance.Creatures)
        {
            if (o == null || o == c || o.zooPen != c.zooPen)
            {
                continue;
            }
            Body b = Measure(o);
            float size = o.transform.localScale.x;
            if (o.alt - b.down * size > c.alt + up || o.alt + b.up * size < c.alt - down)
            {
                continue;       // one above the other
            }
            c.zooPen.site.ToLocal(o.lat, o.lon, o.alt, out double ox, out _, out double oz);
            double dx = x - ox, dz = z - oz, d = Math.Sqrt(dx * dx + dz * dz), want = around + b.around * size + 0.05;
            if (d >= want)
            {
                continue;
            }
            if (d < 0.02)
            {
                double a = (c.GetHashCode() & 1023) * 0.00614;      // at the very same place: each its own way
                dx = Math.Sin(a);
                dz = Math.Cos(a);
                d = 1.0;
                want = 2.0;
            }
            px += dx / d * (want - d);
            pz += dz / d * (want - d);
        }
        double p = Math.Sqrt(px * px + pz * pz);
        if (p > 1e-4)
        {
            double step = Math.Min(p * Math.Min(1.0, dt * 10.0), 2.6 * dt) / p;
            x += px * step;
            z += pz * step;
        }
    }

    private static double Within(double v, double a, double b)
    {
        return a > b ? (a + b) * 0.5 : Math.Max(a, Math.Min(b, v));
    }

    // The four trees of an aviary that is not a model (ZooFacility.BuildEnclosure): a trunk, and a branch across its top
    private static void Trees(ZooPen pen, ref double x, ref double z, double y, double around, double up, double down)
    {
        double top = pen.def.height * 0.35;
        if (y - down > top + 0.3)
        {
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            double a = i * Math.PI * 0.5 + 0.4;
            double tx = pen.cx + Math.Sin(a) * pen.radius * 0.45, tz = pen.cz + Math.Cos(a) * pen.radius * 0.45;
            if (y + up > top * 0.85 - 0.3)
            {
                tx = Math.Max(tx - 1.5, Math.Min(tx + 1.5, x));        // the nearest point of the branch
            }
            double dx = x - tx, dz = z - tz, d = Math.Sqrt(dx * dx + dz * dz), clear = around + 0.3;
            if (d < clear)
            {
                if (d < 0.01)
                {
                    dz = d = 0.01;
                }
                x = tx + dx / d * clear;
                z = tz + dz / d * clear;
            }
        }
    }

    // ---- how big an animal really is ----

    // SkinnedMeshRenderer.BakeMesh(mesh, useScale) came with Unity 2020; stock KSP's Unity has BakeMesh(mesh) only, which
    // bakes the renderer's scale into the vertices. True: the vertices are unscaled (apply localToWorldMatrix as it is).
    private static MethodInfo bakeUnscaled;
    private static bool bakeSought;

    private static bool Bake(SkinnedMeshRenderer skin, Mesh into)
    {
        if (!bakeSought)
        {
            bakeSought = true;
            bakeUnscaled = typeof(SkinnedMeshRenderer).GetMethod("BakeMesh", new[] { typeof(Mesh), typeof(bool) });
        }
        if (bakeUnscaled != null)
        {
            bakeUnscaled.Invoke(skin, new object[] { into, true });
            return true;
        }
        skin.BakeMesh(into);
        return false;
    }

    // Its skins as they are drawn, looked at a few times over the first seconds: wings are folded or spread
    private static Body Measure(CreatureController c)
    {
        string key = c.def.name + "|" + c.VariantName;
        bool known = bodies.TryGetValue(key, out Body b);
        if (known && (b.looks >= 12 || Time.realtimeSinceStartup < b.next))
        {
            return Generous(b, c);
        }
        if (!known)
        {
            b.around = c.def.size * 0.3f;
            b.up = b.down = c.def.size * 0.2f;
        }
        Transform t = c.transform;
        float bottom = 0f;
        List<Vector3> verts = new List<Vector3>();
        foreach (Renderer r in c.GetComponentsInChildren<Renderer>())
        {
            verts.Clear();
            bool unscaled = true;      // the vertices are in the renderer's own frame (its scale still to be applied)
            SkinnedMeshRenderer skin = r as SkinnedMeshRenderer;
            MeshFilter f = r is MeshRenderer ? r.GetComponent<MeshFilter>() : null;
            if (skin != null && skin.sharedMesh != null)
            {
                if (baked == null)
                {
                    baked = new Mesh();
                }
                unscaled = Bake(skin, baked);
                baked.GetVertices(verts);
            }
            else if (f != null && f.sharedMesh != null)
            {
                if (f.sharedMesh.isReadable)
                {
                    f.sharedMesh.GetVertices(verts);
                }
                else
                {
                    Bounds m = f.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        verts.Add(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)));
                    }
                }
            }
            Matrix4x4 m4 = t.worldToLocalMatrix * (unscaled ? r.transform.localToWorldMatrix : Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one));
            foreach (Vector3 v in verts)
            {
                Vector3 p = m4.MultiplyPoint3x4(v);
                b.around = Mathf.Max(b.around, Mathf.Sqrt(p.x * p.x + p.z * p.z));
                b.up = Mathf.Max(b.up, p.y);
                b.reach = Mathf.Max(b.reach, p.magnitude);
                bottom = Mathf.Min(bottom, p.y);
            }
        }
        b.down = Mathf.Max(b.down, -bottom);
        // it leans into its turns
        if (c.def.habitat == Habitat.Air || c.def.habitat == Habitat.Flyer)
        {
            b.up = Mathf.Max(b.up, b.around * 0.5f);
            b.down = Mathf.Max(b.down, b.around * 0.5f);
        }
        b.looks++;
        b.next = Time.realtimeSinceStartup + 0.4f;
        bodies[key] = b;
        return Generous(b, c);
    }

    // until its wings have been seen a few times: a wing seen flat may next be straight up, so anything up to its whole reach
    // (a duskmoth's wingtip went 7 mm through its case's lid 1.6 s after it came in, with the species size as the guess)
    private static Body Generous(Body b, CreatureController c)
    {
        if (b.looks < 6 && (c.def.habitat == Habitat.Air || c.def.habitat == Habitat.Flyer))
        {
            float most = Mathf.Max(b.reach * 1.15f, c.def.size * 0.9f);
            b.around = Mathf.Max(b.around, most);
            b.up = Mathf.Max(b.up, most);
            b.down = Mathf.Max(b.down, most);
        }
        return b;
    }

    // ---- the Great Aviary's net ----

    private sealed class Net
    {
        private const float Step = 0.5f;
        private readonly float left, near;
        private readonly int wide, deep;
        private readonly float[] low;

        public Net(Vector3[] v, int[] tri)
        {
            float right = -1e6f, far = -1e6f;
            left = near = 1e6f;
            foreach (Vector3 p in v)
            {
                left = Mathf.Min(left, p.x);
                right = Mathf.Max(right, p.x);
                near = Mathf.Min(near, p.z);
                far = Mathf.Max(far, p.z);
            }
            wide = Mathf.CeilToInt((right - left) / Step) + 1;
            deep = Mathf.CeilToInt((far - near) / Step) + 1;
            low = new float[wide * deep];
            for (int i = 0; i < low.Length; i++)
            {
                low[i] = 1e6f;
            }
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                Vector3 a = v[tri[i]], b = v[tri[i + 1]] - a, c = v[tri[i + 2]] - a;
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(b.magnitude, c.magnitude) / (Step * 0.6f)), 1, 60);
                for (int j = 0; j <= n; j++)
                {
                    for (int k = 0; k <= n - j; k++)
                    {
                        Vector3 p = a + b * ((float)j / n) + c * ((float)k / n);
                        int at = Cell(p.x, p.z);
                        low[at] = Mathf.Min(low[at], p.y);
                    }
                }
            }
        }

        private int Cell(double x, double z)
        {
            return Mathf.Clamp((int)((x - left) / Step), 0, wide - 1) + wide * Mathf.Clamp((int)((z - near) / Step), 0, deep - 1);
        }

        /// <summary>The lowest point of the net within r of a place.</summary>
        public double Low(double x, double z, double r)
        {
            float best = 1e6f;
            for (double dx = -r; dx <= r + 0.01; dx += Math.Max(0.1, Math.Min(Step, r)))
            {
                for (double dz = -r; dz <= r + 0.01; dz += Math.Max(0.1, Math.Min(Step, r)))
                {
                    best = Mathf.Min(best, low[Cell(x + dx, z + dz)]);
                }
            }
            return best;
        }
    }

    private static readonly Dictionary<string, Net> nets = new Dictionary<string, Net>();

    private static Net NetOf(ZooPen pen)
    {
        string model = pen.def.model;
        if (string.IsNullOrEmpty(model))
        {
            return null;
        }
        if (!nets.TryGetValue(model, out Net net))
        {
            GameObject prefab = GameDatabase.Instance.GetModelPrefab(model);
            if (prefab != null)
            {
                foreach (MeshFilter f in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (f.name.EndsWith("_net") && f.sharedMesh != null && f.sharedMesh.isReadable)
                    {
                        Vector3[] v = f.sharedMesh.vertices;
                        Quaternion turn = Quaternion.Euler(0f, pen.def.yaw, 0f);
                        for (int i = 0; i < v.Length; i++)
                        {
                            v[i] = turn * f.transform.localRotation * v[i] * pen.def.modelScale;
                        }
                        net = new Net(v, f.sharedMesh.triangles);
                    }
                }
            }
            nets[model] = net;
        }
        return net;
    }
}
