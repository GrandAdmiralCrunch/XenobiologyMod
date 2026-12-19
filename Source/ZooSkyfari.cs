using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// The Skyfari (after San Diego Zoo's aerial tram): an aerial cableway between two stations, over the enclosures.
    /// A loop of gondolas runs continuously, out on one lane and back on the other. An EVA kerbal standing at a
    /// station presses the mount key (Y) and boards the next gondola; it rides to the far station and steps off there.
    ///
    /// XENO_ZOO { SKYFARI { level = 2  height = 20  speed = 3  cars = 8
    ///                     STATION { x = .. z = .. }   STATION { .. }    // exactly two
    ///                     TOWER { x = .. z = .. } ... } }               // in order from the first station
    /// </summary>
    public class ZooSkyfariDef
    {
        public int level = 2, cars = 8;
        public float height = 20f, speed = 3f, laneHalf = 1.6f, hang = 2.6f;
        public readonly List<Vector2> stations = new List<Vector2>(), towers = new List<Vector2>();

        public static ZooSkyfariDef From(ConfigNode n)
        {
            var d = new ZooSkyfariDef();
            n.TryGetValue("level", ref d.level); n.TryGetValue("cars", ref d.cars);
            n.TryGetValue("height", ref d.height); n.TryGetValue("speed", ref d.speed);
            foreach (ConfigNode s in n.GetNodes("STATION")) { float x = 0, z = 0; s.TryGetValue("x", ref x); s.TryGetValue("z", ref z); d.stations.Add(new Vector2(x, z)); }
            foreach (ConfigNode s in n.GetNodes("TOWER")) { float x = 0, z = 0; s.TryGetValue("x", ref x); s.TryGetValue("z", ref z); d.towers.Add(new Vector2(x, z)); }
            return d.stations.Count == 2 ? d : null;
        }
    }

    public class ZooSkyfari : MonoBehaviour
    {
        ZooSkyfariDef def;
        ZooBuilder B;
        readonly List<Vector3> loop = new List<Vector3>();      // cable points (site frame), lane A out then lane B back
        readonly List<float> cum = new List<float>();
        float length, laneLen;                                  // full loop, and the length of one lane
        readonly List<Transform> cars = new List<Transform>();
        // riding
        int rideCar = -1, waitCar = -1; float boardS, alightS; int alightStation;
        float hintTimer;
        Vector3 lastSeat; bool haveLast;
        double t0;

        public static ZooSkyfari Build(GameObject parent, ZooBuilder builder, ZooSkyfariDef d)
        {
            var go = new GameObject("Skyfari");
            go.transform.SetParent(parent.transform, false);
            var s = go.AddComponent<ZooSkyfari>();
            s.def = d; s.B = builder;
            s.Construct();
            return s;
        }

        // ------------------------------------------------------------------ geometry

        Vector3 Flat(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }

        void Construct()
        {
            var a = def.stations[0]; var b = def.stations[1];
            float low = def.hang + 0.2f;                            // cable height at a station: the cabin floor just above the platform
            var centre = new List<Vector3>();
            Vector2 dirA = ((def.towers.Count > 0 ? def.towers[0] : b) - a).normalized, dirB = ((def.towers.Count > 0 ? def.towers[def.towers.Count - 1] : a) - b).normalized;
            centre.Add(Flat(a, low));
            centre.Add(Flat(a + dirA * 22f, def.height * 0.6f));
            foreach (var t in def.towers) centre.Add(Flat(t, def.height));
            centre.Add(Flat(b + dirB * 22f, def.height * 0.6f));
            centre.Add(Flat(b, low));
            // densify so the cable sags gently between supports
            var dense = new List<Vector3>();
            for (int i = 0; i < centre.Count - 1; i++)
                for (int k = 0; k < 10; k++)
                {
                    float u = k / 10f; Vector3 p = Vector3.Lerp(centre[i], centre[i + 1], u);
                    float span = (centre[i + 1] - centre[i]).magnitude;
                    p.y -= Mathf.Sin(u * Mathf.PI) * Mathf.Min(1.5f, span * 0.015f);
                    dense.Add(p);
                }
            dense.Add(centre[centre.Count - 1]);
            // two lanes, offset sideways
            var laneA = new List<Vector3>(); var laneB = new List<Vector3>();
            for (int i = 0; i < dense.Count; i++)
            {
                Vector3 t = (dense[Mathf.Min(i + 1, dense.Count - 1)] - dense[Mathf.Max(i - 1, 0)]); t.y = 0; t.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, t).normalized * def.laneHalf;
                laneA.Add(dense[i] + side); laneB.Add(dense[i] - side);
            }
            laneB.Reverse();
            loop.AddRange(laneA); loop.AddRange(laneB);
            cum.Add(0f);
            for (int i = 1; i < loop.Count; i++) cum.Add(cum[i - 1] + (loop[i] - loop[i - 1]).magnitude);
            laneLen = cum[laneA.Count - 1];
            length = cum[cum.Count - 1] + (loop[0] - loop[loop.Count - 1]).magnitude;

            var steel = ZooMat.Solid(new Color(0.85f, 0.45f, 0.12f));   // Skyfari orange
            var dark = ZooMat.Solid(ZooMat.Dark);
            // cables
            var cab = B.Group("cables", transform);
            for (int i = 0; i < loop.Count; i++) B.Beam(cab.transform, "cable", loop[i], loop[(i + 1) % loop.Count], 0.06f, dark);
            // towers: a tapering column with a crossarm carrying both lanes
            foreach (var t in def.towers)
            {
                var g = B.Group("tower", transform);
                Vector3 dir = Vector3.zero; int idx = centre.FindIndex(c => Mathf.Abs(c.x - t.x) < 0.01f && Mathf.Abs(c.z - t.y) < 0.01f);
                if (idx > 0 && idx < centre.Count - 1) dir = centre[idx + 1] - centre[idx - 1];
                dir.y = 0; dir.Normalize(); Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                for (int s = -1; s <= 1; s += 2)
                    B.Beam(g.transform, "leg", Flat(t, 0f) + side * 2.2f * s, Flat(t, def.height - 0.6f) + side * 0.5f * s, 0.45f, steel, true);
                B.Beam(g.transform, "brace", Flat(t, def.height * 0.4f) - side * 1.5f, Flat(t, def.height * 0.4f) + side * 1.5f, 0.25f, steel);
                B.Beam(g.transform, "arm", Flat(t, def.height - 0.3f) - side * (def.laneHalf + 0.6f), Flat(t, def.height - 0.3f) + side * (def.laneHalf + 0.6f), 0.35f, steel);
                foreach (int s in new[] { -1, 1 }) B.Cylinder(g.transform, "sheave", t.x + side.x * def.laneHalf * s, def.height - 0.45f, t.y + side.z * def.laneHalf * s, 0.7f, 0.25f, dark);
            }
            // stations: a paved platform, a roof on four posts, and the bull-wheel
            for (int i = 0; i < 2; i++)
            {
                var p = def.stations[i]; Vector2 d = i == 0 ? dirA : dirB;
                var g = B.Group("station" + i, transform);
                Vector3 c = Flat(p, 0f);
                B.Box(g.transform, "platform", p.x, 0.06f, p.y, 9f, 0.12f, 9f, ZooMat.Solid(new Color(0.55f, 0.5f, 0.44f)), false, false, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
                Vector3 fwd = new Vector3(d.x, 0, d.y), side = Vector3.Cross(Vector3.up, fwd);
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                    { Vector3 q = c + side * 4.2f * sx + fwd * 4.2f * sz; B.Cylinder(g.transform, "post", q.x, 0f, q.z, 0.35f, def.hang + 2.2f, steel, true); }
                B.Box(g.transform, "roof", p.x, def.hang + 2.4f, p.y, 10f, 0.3f, 10f, ZooMat.Solid(new Color(0.95f, 0.6f, 0.2f)), true, false, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
                Vector3 w = c - fwd * 2.5f;
                B.Cylinder(g.transform, "bullwheel", w.x, def.hang + 0.05f, w.z, def.laneHalf * 2f + 0.4f, 0.3f, dark);
            }
            // gondolas
            var carMat = ZooMat.Solid(new Color(0.95f, 0.55f, 0.15f));
            var glass = ZooMat.Glass(ZooMat.GlassTint);
            for (int i = 0; i < Math.Max(1, def.cars); i++)
            {
                var car = new GameObject("gondola" + i).transform;
                car.SetParent(transform, false);
                Part(car, PrimitiveType.Cube, new Vector3(0, def.hang * 0.5f + 0.9f, 0), new Vector3(0.12f, def.hang - 1.0f, 0.12f), dark);   // hanger
                Part(car, PrimitiveType.Cube, new Vector3(0, def.hang + 0.1f, 0), new Vector3(0.4f, 0.25f, 0.8f), dark);                   // grip
                Part(car, PrimitiveType.Cube, new Vector3(0, 0.05f, 0), new Vector3(1.6f, 0.1f, 1.9f), carMat, true);                       // floor (a kerbal stands on it)
                Part(car, PrimitiveType.Cube, new Vector3(0, 1.85f, 0), new Vector3(1.7f, 0.12f, 2.0f), carMat);                           // roof
                foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                    Part(car, PrimitiveType.Cube, new Vector3(0.78f * sx, 0.95f, 0.92f * sz), new Vector3(0.08f, 1.8f, 0.08f), carMat);
                foreach (int sz in new[] { -1, 1 }) Part(car, PrimitiveType.Cube, new Vector3(0, 0.55f, 0.94f * sz), new Vector3(1.6f, 0.9f, 0.05f), carMat);   // ends
                foreach (int sx in new[] { -1, 1 }) Part(car, PrimitiveType.Cube, new Vector3(0.8f * sx, 1.2f, 0), new Vector3(0.03f, 1.1f, 1.8f), glass);     // windows
                cars.Add(car);
            }
            t0 = Planetarium.GetUniversalTime();
            PlaceCars();
        }

        GameObject Part(Transform car, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, bool collide = false)
        {
            var g = GameObject.CreatePrimitive(t);
            g.transform.SetParent(car, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            var c = g.GetComponent<Collider>();
            if (!collide) Destroy(c); else { g.layer = 15; Geo.ProbeIgnore.Add(c); }
            return g;
        }

        void OnDestroy() { RideGuard.CarFree(); Thaw(); foreach (var c in GetComponentsInChildren<Collider>(true)) Geo.ProbeIgnore.Remove(c); }

        /// <summary>Cable point and travel direction at loop distance s.</summary>
        void Sample(float s, out Vector3 p, out Vector3 dir)
        {
            s = Mathf.Repeat(s, length);
            int i = cum.BinarySearch(s); if (i < 0) i = ~i - 1;
            i = Mathf.Clamp(i, 0, loop.Count - 1);
            Vector3 a = loop[i], b = loop[(i + 1) % loop.Count];
            float seg = (i + 1 < cum.Count ? cum[i + 1] : length) - cum[i];
            p = Vector3.Lerp(a, b, seg > 1e-4f ? (s - cum[i]) / seg : 0f);
            dir = b - a; dir.y = 0; if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward; dir.Normalize();
        }

        float CarS(int i)
        {
            double t = Planetarium.GetUniversalTime() - t0;
            return Mathf.Repeat((float)(t * def.speed) + i * length / cars.Count, length);
        }

        void PlaceCars()
        {
            for (int i = 0; i < cars.Count; i++)
            {
                Vector3 p, d; Sample(CarS(i), out p, out d);
                cars[i].localPosition = B.P(p - Vector3.up * def.hang);
                cars[i].localRotation = Quaternion.LookRotation(B.P(d), Vector3.up);
            }
        }

        void Update() { PlaceCars(); if (HighLogic.LoadedSceneIsFlight) Boarding(); }

        // ------------------------------------------------------------------ riding

        Vector3 StationWorld(int i) { return transform.parent.TransformPoint(B.P(Flat(def.stations[i], 0.5f))); }

        void Boarding()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || !v.isEVA) { if (rideCar >= 0) EndRide(false); waitCar = -1; return; }
            if (rideCar >= 0) return;
            int near = -1;
            for (int i = 0; i < 2; i++) if ((v.GetWorldPos3D() - (Vector3d)StationWorld(i)).magnitude < 6.0) near = i;
            if (near < 0) { waitCar = -1; return; }
            hintTimer -= Time.deltaTime;
            if (waitCar < 0 && hintTimer <= 0f)
            {
                hintTimer = 6f;
                ScreenMessages.PostScreenMessage(string.Format("<color=#FFC060>Skyfari: press [{0}] to ride to the other station</color>", XenoSettings.MountKey), 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            bool keyOk = !InputLockManager.IsLocked(ControlTypes.EVA_INPUT) && GUIUtility.keyboardControl == 0;
            if (waitCar < 0 && keyOk && Input.GetKeyDown(XenoSettings.MountKey))
            {
                // the next gondola to reach this station's departure point
                boardS = near == 0 ? 0f : cum[loop.Count / 2];          // lane A starts at station 0, lane B at station 1
                alightS = near == 0 ? laneLen : length - 0.5f;
                alightStation = 1 - near;
                float best = float.MaxValue;
                for (int i = 0; i < cars.Count; i++)
                {
                    float wait = Mathf.Repeat(boardS - CarS(i), length);
                    if (wait < best) { best = wait; waitCar = i; }
                }
                ScreenMessages.PostScreenMessage(string.Format("Waiting for the next gondola ({0:F0} s)...", best / def.speed), 4f, ScreenMessageStyle.UPPER_CENTER);
            }
            if (waitCar >= 0 && Mathf.Repeat(CarS(waitCar) - boardS, length) < 2f)
            {
                rideCar = waitCar; waitCar = -1; haveLast = false;
                ScreenMessages.PostScreenMessage("All aboard the Skyfari!", 3f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        void FixedUpdate()
        {
            if (rideCar < 0) return;
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || !v.isEVA || v.rootPart == null) { EndRide(false); return; }
            PlaceCars();
            float travelled = Mathf.Repeat(CarS(rideCar) - boardS, length), trip = Mathf.Repeat(alightS - boardS, length);
            if (travelled >= trip - 0.5f) { EndRide(true); return; }
            Vector3 seat = cars[rideCar].position + cars[rideCar].up * 0.4f;
            Vector3 vel = haveLast ? (seat - lastSeat) / Mathf.Max(1e-3f, TimeWarp.fixedDeltaTime) : Vector3.zero;
            lastSeat = seat; haveLast = true;
            // Ride kinematic: a free rigidbody teleported every step fights gravity and the EVA controller (jitter,
            // ragdolls). Kinematic, the kerbal is simply carried; velocities are still set so the camera and the
            // physics around it see it moving.
            foreach (Part p in v.parts)
                if (p.rb != null && !p.rb.isKinematic) { p.rb.isKinematic = true; if (!frozen.Contains(p.rb)) frozen.Add(p.rb); }
            v.SetPosition(seat);
            v.SetRotation(Quaternion.LookRotation(cars[rideCar].forward, v.upAxis));
            foreach (Part p in v.parts) if (p.rb != null && !p.rb.isKinematic) { p.rb.velocity = vel; p.rb.angularVelocity = Vector3.zero; }
            v.Landed = false; v.Splashed = false;
            RideGuard.CarHold(v);      // held "landed" in the car, so Principia leaves the kerbal alone (see RideGuard)
        }

        readonly List<Rigidbody> frozen = new List<Rigidbody>();

        void Thaw()
        {
            foreach (var rb in frozen) if (rb != null) { rb.isKinematic = false; rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            frozen.Clear();
        }


        void EndRide(bool arrived)
        {
            RideGuard.CarFree();
            Thaw();
            Vessel v = FlightGlobals.ActiveVessel;
            if (arrived && v != null && v.isEVA)
            {
                v.SetPosition(StationWorld(alightStation) + (Vector3)v.upAxis * 0.4f);
                foreach (Part p in v.parts) if (p.rb != null) { p.rb.velocity = Vector3.zero; p.rb.angularVelocity = Vector3.zero; }
                ScreenMessages.PostScreenMessage("Skyfari: please mind the gap as you step off.", 3f, ScreenMessageStyle.UPPER_CENTER);
            }
            rideCar = -1; waitCar = -1;
        }
    }
}
