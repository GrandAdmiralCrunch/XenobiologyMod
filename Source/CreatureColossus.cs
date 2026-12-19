using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// STOMP { }: the footfalls of a giant. Each listed foot transform is watched; when it comes down after being lifted,
    /// the ground shakes (camera shake), dust bursts out, and anything under the foot is crushed.
    ///   feet = footL1, footR1, footL2, footR2   transforms in the model (bones whose head is at the sole)
    ///   liftHeight = 1.5        metres a foot must rise above its lowest recent height to count as lifted
    ///   crushRadius = 5         metres around the sole (horizontally) that are crushed
    ///   crushDamage = 3000      per part caught under the foot (Xenobiology part wear / BDArmory hitpoints)
    ///   creatureDamage = 500    to other creatures underfoot
    ///   shove = 6               m/s pushed outward to vessels near the foot (heavier ones less)
    ///   shakeRadius = 900       camera shake within this distance of the foot...
    ///   shakeStrength = 0.6     ...metres of jitter at the foot, falling off with distance
    ///   dust = 1                dust burst scale (0 = none)
    ///   dustColor = 0.55,0.45,0.32,0.85
    ///   message = ...           shown when one of your vessels is stepped on
    /// </summary>
    public class StompInfo
    {
        public readonly List<string> feet = new List<string>();
        public float liftHeight = 1.5f, crushRadius = 5f, crushDamage = 3000f, creatureDamage = 500f, shove = 6f;
        public float shakeRadius = 900f, shakeStrength = 0.6f, dust = 1f;
        public Color dustColor = new Color(0.55f, 0.45f, 0.32f, 0.85f);
        public string message = "";
        public static StompInfo Parse(ConfigNode n)
        {
            if (n == null) return null;
            var s = new StompInfo();
            string f = n.GetValue("feet");
            if (!string.IsNullOrEmpty(f)) foreach (var x in f.Split(',')) { var t = x.Trim(); if (t.Length > 0) s.feet.Add(t); }
            n.TryGetValue("liftHeight", ref s.liftHeight); n.TryGetValue("crushRadius", ref s.crushRadius); n.TryGetValue("crushDamage", ref s.crushDamage);
            n.TryGetValue("creatureDamage", ref s.creatureDamage); n.TryGetValue("shove", ref s.shove);
            n.TryGetValue("shakeRadius", ref s.shakeRadius); n.TryGetValue("shakeStrength", ref s.shakeStrength); n.TryGetValue("dust", ref s.dust);
            n.TryGetValue("message", ref s.message);
            string c = n.GetValue("dustColor"); if (!string.IsNullOrEmpty(c)) s.dustColor = ConfigNode.ParseColor(c);
            return s.feet.Count > 0 ? s : null;
        }
    }

    /// <summary>
    /// GRAB { }: raptorial claws that snatch vessels and kerbals, hold them up to the mouth, and hurl them away.
    ///   grasp = graspL, graspR  transforms between the claws; the held vessel follows their midpoint
    ///   range = 30              metres from the grasp point to the target to start a strike (grabAnim)
    ///   catchRadius = 14        metres from the grasp point at the moment the claws close (hitTime)
    ///   maxMass = 80            tonnes; heavier vessels are struck (ATTACK) instead
    ///   grabKerbals = true
    ///   duration = 2.2, hitTime = 0.55   the strike (grabAnim; falls back to attackAnim)
    ///   holdMin = 5, holdMax = 9         seconds held (holdAnim, looped; falls back to alertAnim)
    ///   holdDps = 120           damage per second to random parts while held
    ///   throwSpeed = 35         m/s it is flung away with when let go (0 = dropped)
    ///   breakFree = 0.05        fraction of the creature's hp lost while holding that makes it let go
    ///   cooldown = 20
    ///   message = ...           shown when one of your vessels is caught
    /// </summary>
    public class GrabInfo
    {
        public readonly List<string> grasp = new List<string>();
        public float range = 30f, catchRadius = 14f, maxMass = 80f, duration = 2.2f, hitTime = 0.55f;
        public float holdMin = 5f, holdMax = 9f, holdDps = 120f, throwSpeed = 35f, breakFree = 0.05f, cooldown = 20f;
        public bool grabKerbals = true;
        public string message = "";
        public static GrabInfo Parse(ConfigNode n)
        {
            if (n == null) return null;
            var g = new GrabInfo();
            string f = n.GetValue("grasp") ?? "graspL, graspR";
            foreach (var x in f.Split(',')) { var t = x.Trim(); if (t.Length > 0) g.grasp.Add(t); }
            n.TryGetValue("range", ref g.range); n.TryGetValue("catchRadius", ref g.catchRadius); n.TryGetValue("maxMass", ref g.maxMass);
            n.TryGetValue("duration", ref g.duration); n.TryGetValue("hitTime", ref g.hitTime);
            n.TryGetValue("holdMin", ref g.holdMin); n.TryGetValue("holdMax", ref g.holdMax); n.TryGetValue("holdDps", ref g.holdDps);
            n.TryGetValue("throwSpeed", ref g.throwSpeed); n.TryGetValue("breakFree", ref g.breakFree); n.TryGetValue("cooldown", ref g.cooldown);
            n.TryGetValue("grabKerbals", ref g.grabKerbals); n.TryGetValue("message", ref g.message);
            g.holdMax = Mathf.Max(g.holdMin, g.holdMax);
            return g;
        }
    }

    /// <summary>Camera shake for footfalls and impacts: jitters the flight camera for the frames it renders.</summary>
    public static class XenoShake
    {
        static float amp, t0;
        static bool hooked;
        static Camera shaken;
        static Vector3 applied;

        public static void Impulse(Vector3 at, float radius, float strength)
        {
            Camera cam = Cam();
            if (cam == null || radius <= 0f || strength <= 0f) return;
            float d = (cam.transform.position - at).magnitude;
            if (d > radius) return;
            float f = 1f - d / radius;
            float a = strength * f * f;
            float now = Current();
            if (a > now) { amp = a; t0 = Time.time; }
            if (!hooked) { Camera.onPreCull += Pre; Camera.onPostRender += Post; hooked = true; }
        }

        static Camera Cam() { return FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null; }
        static float Current() { return amp * Mathf.Exp(-(Time.time - t0) * 5f); }

        static void Pre(Camera c)
        {
            if (shaken != null || c == null || c != Cam()) return;
            float k = Current();
            if (k < 0.004f || Time.timeScale <= 0f) return;
            // a low rumble with a fast rattle on top
            float t = Time.time * 30f;
            applied = new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, Mathf.PerlinNoise(t, t * 0.5f) - 0.5f) * 2f * k;
            c.transform.position += applied; shaken = c;
        }

        static void Post(Camera c)
        {
            if (c == null || c != shaken) return;
            c.transform.position -= applied; applied = Vector3.zero; shaken = null;
        }
    }

    public partial class CreatureController
    {
        // ------------------------------------------------------------------ STOMP

        Transform[] stompFeet;
        float[] footMin;
        bool[] footLifted;
        bool stompReady;

        void TickStomp(float dt)
        {
            var S = def.stomp;
            if (S == null || hidden || airborne || Lod > 1) return;
            if (!stompReady)
            {
                stompReady = true;
                var list = new List<Transform>();
                foreach (var n in S.feet) { var t = FindChildRecursive(n); if (t != null) list.Add(t); }
                if (list.Count < S.feet.Count) XenoLog.Warn(def.name + ": STOMP found " + list.Count + " of " + S.feet.Count + " feet");
                stompFeet = list.ToArray(); footMin = new float[stompFeet.Length]; footLifted = new bool[stompFeet.Length];
                for (int i = 0; i < footMin.Length; i++) footMin[i] = float.MaxValue;
            }
            if (stompFeet.Length == 0) return;
            Vector3 up = Geo.Up(body, WorldPos);
            Vector3 basePos = transform.position;
            for (int i = 0; i < stompFeet.Length; i++)
            {
                var f = stompFeet[i]; if (f == null) continue;
                float h = Vector3.Dot(f.position - basePos, up);
                // the lowest recent height of this foot is its sole on the ground; it drifts up slowly (slopes, rearing)
                footMin[i] = Mathf.Min(footMin[i] == float.MaxValue ? h : footMin[i] + S.liftHeight * 0.15f * dt, h);
                float above = h - footMin[i];
                if (above > S.liftHeight) footLifted[i] = true;
                else if (footLifted[i] && above < S.liftHeight * 0.3f)
                {
                    footLifted[i] = false;
                    Footfall(f.position - up * above, up);
                }
            }
        }

        void Footfall(Vector3 at, Vector3 up)
        {
            var S = def.stomp;
            if (S.dust > 0f && IsNear(4000f))
            {
                float r = S.crushRadius;
                XenoFx.Burst(at + up * r * 0.2f, S.dustColor, Mathf.RoundToInt(26 * S.dust), r * 0.6f, r * 1.8f, r * 0.25f, r * 0.7f, -0.05f);
                Vector3 side = Vector3.Cross(up, transform.forward).normalized, fwd = Vector3.Cross(side, up);
                for (int k = 0; k < 6; k++)
                {   // a ring of dust rolling out along the ground
                    float a = k / 6f * Mathf.PI * 2f;
                    Vector3 d = side * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                    XenoFx.Burst(at + d * r * 0.9f + up * r * 0.1f, S.dustColor, Mathf.RoundToInt(6 * S.dust), r * 0.8f, r * 1.6f, r * 0.2f, r * 0.5f, -0.02f);
                }
            }
            XenoShake.Impulse(at, S.shakeRadius, S.shakeStrength);
            if (audio != null && def.sounds != null && !string.IsNullOrEmpty(def.sounds.footstep)) audio.Play(def.sounds.footstep, 0.12f);

            float R = S.crushRadius;
            foreach (Vessel v in FlightGlobals.VesselsLoaded.ToArray())
            {
                if (v == null || v.mainBody != body || v.packed || v == rider || v == held || MountController.IsRiding(v)) continue;
                if (v.vesselType == VesselType.Flag || v.vesselType == VesselType.SpaceObject) continue;
                if ((v.GetWorldPos3D() - (Vector3d)at).magnitude > R + XenoCombat.VesselRadius(v) + 4f) continue;
                bool crushed = false;
                foreach (Part p in v.parts.ToArray())
                {
                    if (p == null) continue;
                    Vector3 d = p.transform.position - at;
                    float vert = Vector3.Dot(d, up);
                    if (vert > R * 1.6f || vert < -R * 0.5f) continue;
                    if ((d - up * vert).magnitude > R) continue;
                    XenoCombat.DamagePart(p, S.crushDamage, def.displayName); crushed = true;
                }
                if (v.parts.Count == 0) continue;
                Vector3 away = Vector3.ProjectOnPlane(v.transform.position - at, up);
                if (away.magnitude < R * 2.5f && S.shove > 0f)
                {
                    float k = S.shove * Mathf.Clamp01(20f / Mathf.Max(1f, (float)v.totalMass)) * (1f - Mathf.Clamp01(away.magnitude / (R * 2.5f)));
                    Vector3 dv = (away.sqrMagnitude > 0.01f ? away.normalized : transform.right) * k + up * k * 0.4f;
                    foreach (Part p in v.parts) if (p != null && p.Rigidbody != null) p.Rigidbody.AddForce(dv, ForceMode.VelocityChange);
                }
                if (crushed && v == FlightGlobals.ActiveVessel)
                    ScreenMessages.PostScreenMessage("<color=#FF7050>" + (string.IsNullOrEmpty(S.message) ? "The " + def.displayName + " stepped on " + v.vesselName + "!" : S.message) + "</color>",
                        4f, ScreenMessageStyle.UPPER_CENTER);
            }
            var sp = XenoSpawner.Instance;
            if (sp != null && S.creatureDamage > 0f)
                foreach (var c in sp.Creatures.ToArray())
                {
                    if (c == null || c == this || c.airborne || c.health == null || c.health.Dead) continue;
                    Vector3 d = c.transform.position - at;
                    if (Vector3.ProjectOnPlane(d, up).magnitude > R + c.def.size * 0.4f || Mathf.Abs(Vector3.Dot(d, up)) > R * 2f) continue;
                    c.health.TakeDamage(S.creatureDamage, c.transform.position, null, true, "stomp");
                }
        }

        // ------------------------------------------------------------------ GRAB

        Transform[] graspT;
        Vessel grabTarget, held;
        float grabCooldown, holdDmgTick, holdHp0, ignoreTimer;
        Vector3 heldComLocal, lastGrasp, graspVel;
        Quaternion heldRel;
        bool haveLastGrasp;
        readonly List<Collider> ignoredParts = new List<Collider>();
        public Vessel Held { get { return held; } }

        Vector3 GraspPoint()
        {
            if (graspT == null)
            {
                var list = new List<Transform>();
                foreach (var n in def.grab.grasp) { var t = FindChildRecursive(n); if (t != null) list.Add(t); }
                graspT = list.ToArray();
                if (graspT.Length == 0) XenoLog.Warn(def.name + ": GRAB found no grasp transform (" + string.Join(", ", def.grab.grasp.ToArray()) + ")");
            }
            if (graspT.Length == 0) return transform.position + transform.forward * def.size * 0.5f + transform.up * def.size * 0.4f;
            Vector3 s = Vector3.zero; foreach (var t in graspT) s += t.position;
            return s / graspT.Length;
        }

        Quaternion GraspRotation() { return graspT != null && graspT.Length > 0 && graspT[0] != null ? graspT[0].rotation : transform.rotation; }

        bool CanGrab(Vessel v)
        {
            var G = def.grab;
            if (G == null || v == null || !v.loaded || v.packed || v.mainBody != body || v == rider || MountController.IsRiding(v)) return false;
            if (v.vesselType == VesselType.Flag || v.vesselType == VesselType.SpaceObject || v.vesselType == VesselType.Debris && v.totalMass < 0.05) return false;
            if (v.isEVA) return G.grabKerbals;
            return v.totalMass <= G.maxMass;
        }

        /// <summary>From the AI (ThinkProvoked): strike with the claws if the target is in reach. true = started.</summary>
        bool TryGrab(Vessel v)
        {
            var G = def.grab;
            if (G == null || grabCooldown > 0f || held != null || InAction || airborne || !CanGrab(v)) return false;
            float d = (float)(v.CoMD - (Vector3d)GraspPoint()).magnitude - XenoCombat.VesselRadius(v);
            if (d > G.range) return false;
            grabTarget = v;
            targetHeading = Geo.Bearing(body, lat, lon, v.latitude, v.longitude);
            Enter(CreatureState.Grab, G.duration);
            grabCooldown = G.cooldown * Rand(0.8f, 1.2f);
            return true;
        }

        void UpdateGrab(float p)
        {
            var G = def.grab;
            targetSpeed = 0f;
            if (grabTarget != null && grabTarget.mainBody == body) targetHeading = Geo.Bearing(body, lat, lon, grabTarget.latitude, grabTarget.longitude);
            if (!attackHit && p >= G.hitTime)
            {
                attackHit = true;
                Vector3 g = GraspPoint();
                Vessel best = null; float bd = float.MaxValue;
                foreach (Vessel v in FlightGlobals.VesselsLoaded)
                {
                    if (!CanGrab(v)) continue;
                    float gap;
                    Part np = XenoCombat.NearestPart(v, g, out gap);
                    if (np == null || gap > G.catchRadius) continue;
                    if (gap < bd) { bd = gap; best = v; }
                }
                if (best != null) Catch(best);
                else if (grabTarget != null && grabTarget.loaded)
                {   // missed the grip: the claws still rake whatever they hit
                    float gap; Part np = XenoCombat.NearestPart(grabTarget, g, out gap);
                    if (np != null && gap < G.catchRadius * 1.6f && def.attack != null) XenoCombat.DamagePart(np, def.attack.partDamage, def.displayName);
                }
            }
            if (p >= 1f)
            {
                grabTarget = null;
                if (held != null) Enter(CreatureState.Hold, Rand(G.holdMin, G.holdMax));
                else { Enter(CreatureState.Alert); stateTimer = Rand(1f, 3f); }
            }
        }

        void Catch(Vessel v)
        {
            held = v;
            Vector3 g = GraspPoint(); Quaternion gr = GraspRotation();
            heldRel = Quaternion.Inverse(gr) * v.transform.rotation;
            heldComLocal = v.transform.InverseTransformPoint(v.CoM);
            holdHp0 = health != null ? health.hp : 0f;
            haveLastGrasp = false; holdDmgTick = 0.5f;
            ignoredParts.Clear();
            if (health != null)
                foreach (var p in v.parts)
                    foreach (var col in p.GetComponentsInChildren<Collider>(true))
                        if (col != null && !col.isTrigger) { foreach (var hb in health.Hitboxes) Physics.IgnoreCollision(col, hb, true); ignoredParts.Add(col); }
            if (v == FlightGlobals.ActiveVessel || IsNear(1500f))
                ScreenMessages.PostScreenMessage("<color=#FF6040>" + (string.IsNullOrEmpty(def.grab.message) ? "The " + def.displayName + " has seized " + v.vesselName + "!" : def.grab.message) + "</color>",
                    5f, ScreenMessageStyle.UPPER_CENTER);
            XenoShake.Impulse(g, 300f, 0.3f);
        }

        void UpdateHold(float p, float dt)
        {
            var G = def.grab;
            targetSpeed = 0f;
            if (held == null || !held.loaded || held.packed || held.parts.Count == 0) { RideGuard.Free(held); held = null; Enter(CreatureState.Alert); stateTimer = Rand(1f, 3f); return; }
            holdDmgTick -= dt;
            if (holdDmgTick <= 0f && G.holdDps > 0f)
            {   // gnawing: a random part each half second
                holdDmgTick = 0.5f;
                var p0 = held.parts[rng.Next(held.parts.Count)];
                XenoCombat.DamagePart(p0, G.holdDps * 0.5f, def.displayName);
                if (IsNear(600f) && p0 != null) XenoFx.Burst(p0.transform.position, new Color(0.8f, 0.75f, 0.6f, 0.8f), 8, 1f, 5f, 0.06f, 0.2f, 1f);
            }
            bool hurt = health != null && holdHp0 - health.hp > health.info.hp * G.breakFree;
            if (hurt || p >= 1f) { Release(!hurt); Enter(CreatureState.Alert); stateTimer = Rand(2f, 4f); }
        }

        void Release(bool fling)
        {
            var v = held; RideGuard.Free(held); held = null;
            if (v == null) return;
            ignoreTimer = 3f;
            if (!v.loaded || v.packed) return;
            Vector3 up = Geo.Up(body, WorldPos);
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, up).normalized;
            Vector3 side = Vector3.Cross(up, fwd) * (rng.NextDouble() < 0.5 ? 1f : -1f);
            Vector3 vel = graspVel;
            if (fling && def.grab.throwSpeed > 0f) vel += (fwd * 0.55f + side * 0.45f + up * 0.6f).normalized * def.grab.throwSpeed;
            try { v.SetWorldVelocity((Vector3d)vel); } catch (Exception e) { XenoLog.Warn("Release: " + e.Message); }
            if (v == FlightGlobals.ActiveVessel || IsNear(1500f))
                ScreenMessages.PostScreenMessage(fling ? string.Format("<color=#FFB060>The {0} hurls {1} away!</color>", def.displayName, v.vesselName)
                                                       : string.Format("<color=#B0FFB0>{0} breaks free!</color>", v.vesselName), 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>Pins the held vessel to the claws every physics step.</summary>
        void FixedUpdate()
        {
            if (ignoreTimer > 0f && held == null)
            {
                ignoreTimer -= Time.fixedDeltaTime;
                if (ignoreTimer <= 0f)
                {
                    if (health != null)
                        foreach (var col in ignoredParts) if (col != null) foreach (var hb in health.Hitboxes) if (hb != null) Physics.IgnoreCollision(col, hb, false);
                    ignoredParts.Clear();
                }
            }
            if (held == null) return;
            if ((health != null && health.Dead) || !held.loaded || held.packed || held.parts.Count == 0) { Release(false); return; }
            float dt = Time.fixedDeltaTime;
            Vector3 g = GraspPoint();
            if (haveLastGrasp) graspVel = Vector3.ClampMagnitude((g - lastGrasp) / Mathf.Max(1e-3f, dt), 80f);
            lastGrasp = g; haveLastGrasp = true;
            Quaternion rot = GraspRotation() * heldRel;
            try
            {
                held.SetRotation(rot);
                held.SetPosition(g - rot * heldComLocal);
                held.SetWorldVelocity((Vector3d)graspVel);
                foreach (var p in held.parts) if (p != null && p.Rigidbody != null) p.Rigidbody.angularVelocity = Vector3.zero;
                held.IgnoreGForces(2);
                RideGuard.Hold(held);      // held "landed" so Principia leaves it alone (see RideGuard)
            }
            catch (Exception e) { XenoLog.Warn("Hold: " + e.Message); RideGuard.Free(held); held = null; }
        }

        // ------------------------------------------------------------------ air harassment (flyers with SPORES)

        /// <summary>A provoked spore flyer takes off and circles its target at standoff range, spitting.</summary>
        void AirHarass(float dt)
        {
            var f = def.flight;
            if (!airborne) { targetSpeed = 0f; if (!InAction) StartTakeoff(); return; }
            state = CreatureState.Glide;
            glideTimer = Mathf.Max(glideTimer, 6f);
            stoopPhase = 0; energyFlight = false;
            double n, e; Geo.Delta(body, lat, lon, provoker.latitude, provoker.longitude, out n, out e);
            double dist = Math.Sqrt(n * n + e * e);
            double R = Mathf.Clamp(def.spores.range * 0.45f, 35f, 400f);
            double brg = Math.Atan2(e, n) * Geo.Rad2Deg;
            double radial = Math.Max(-1.0, Math.Min(1.0, (dist - R) / R));        // > 0: too far out, < 0: too close
            float side = FlankSide >= 0f ? 1f : -1f;
            targetHeading = brg + side * (90.0 - 70.0 * radial);
            targetSpeed = dist > R * 2.0 ? f.maxSpeed : f.cruiseSpeed * 1.15f;
            double wantAlt = Math.Max(provoker.altitude + f.cruiseHeight * 0.8, groundAlt + 15.0);
            double la = lat, lo = lon;
            Geo.Offset(body, ref la, ref lo, Math.Cos(heading * Geo.Deg2Rad) * speed * 3, Math.Sin(heading * Geo.Deg2Rad) * speed * 3);
            double ahead = Math.Max(Geo.Terrain(body, la, lo), body.ocean ? 0 : double.MinValue);
            float targetV = ahead > alt - 12 ? f.climbRate : Mathf.Clamp((float)(wantAlt - alt) * 0.35f, -f.sinkRate * 3f, f.climbRate);
            vSpeed = Mathf.MoveTowards(vSpeed, targetV, 3f * dt);
        }

        /// <summary>Called every frame (Update): cooldowns and the giant's footfalls.</summary>
        void TickColossus(float dt)
        {
            if (grabCooldown > 0f) grabCooldown -= dt;
            if (def.stomp != null) TickStomp(dt);
        }
    }
}
