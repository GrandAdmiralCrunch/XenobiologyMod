using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Lets BDArmory turrets, AI pilots, radar, IR seekers and laser/GPS munitions target creatures, without changing
    /// BDArmory. BDArmory only ever targets vessels, so each hostile creature near an armed craft gets a stand-in:
    /// an invisible, collider-less one-part vessel ("xenoBDATarget", with an unarmed weapon manager on team Xenofauna)
    /// held on the creature's body centre every physics step, with the creature's velocity so guns lead correctly.
    /// Sensor patches in BDArmoryCompat report the creature's radar cross-section, heat and landed/flying state for it.
    /// Shots and blasts still land on the creature's own hitboxes (the stand-in has nothing to hit), through the
    /// damage hooks in BDArmoryCompat; a missile that fuses on the stand-in explodes on the creature.
    ///
    /// The big ones (size >= gpsMinSize, or bdaGPS = true) are also published as BDArmory GPS targets named
    /// "Xeno: ...", refreshed every 2 s, for GPS bombs and cruise missiles (fixed at launch, so best on slow giants).
    ///
    /// Stand-ins never reach a save: they are stripped from the save file as it is written, swept on scene start,
    /// and removed when the creature dies or leaves range.
    ///
    /// Per species (LIFEFORM keys): bdaTarget = auto | always | never   (auto: species with AGGRO, SPORES, GRAB, STOMP,
    /// or ATTACK with Territorial temperament); bdaHeat = K (default 330, a cold airframe is ~300); bdaRCS = m²
    /// (default 0.12 x size², clamped 0.2..800); bdaGPS = true/false.
    /// Global: XENO_BDA_TARGETS { maxTargets = 8  range = 6000  gpsRange = 40000  gpsMinSize = 25 }.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class XenoBDATargets : MonoBehaviour
    {
        public const string PartName = "xenoBDATarget", TeamName = "Xenofauna", NamePrefix = "Xeno: ";
        public static int MaxTargets = 8;
        public static float Range = 6000f, GpsRange = 40000f, GpsMinSize = 25f;

        public class Proxy
        {
            public CreatureHealth h;
            public CreatureController c;
            public Vessel v;
            public float heat, rcs;
            public bool ready;
            public Vector3 lp, lv;            // body-local centre and velocity (m, m/s)
            public float sampleT = -1f;
            public float born;
            public bool Airborne { get { return c != null && (c.airborne || c.def.habitat == Habitat.Air); } }
            public bool Splashed { get { return c != null && (c.Swimming || c.def.habitat == Habitat.Water); } }
            public bool Underwater { get { return c != null && c.def.habitat == Habitat.Underwater; } }
        }

        static readonly Dictionary<Guid, Proxy> byVessel = new Dictionary<Guid, Proxy>();
        readonly Dictionary<CreatureHealth, Proxy> byCreature = new Dictionary<CreatureHealth, Proxy>();
        readonly Dictionary<CreatureHealth, float> failedAt = new Dictionary<CreatureHealth, float>();
        readonly Dictionary<CreatureHealth, string> gpsNames = new Dictionary<CreatureHealth, string>();
        readonly List<Vector3d> armed = new List<Vector3d>();
        readonly List<object> armedTeams = new List<object>();
        int tick;
        static bool settingsRead;

        /// <summary>The stand-in for this vessel, or null (used by the sensor patches).</summary>
        public static Proxy Find(Vessel v)
        {
            if (v == null || byVessel.Count == 0) return null;
            Proxy p; return byVessel.TryGetValue(v.id, out p) ? p : null;
        }
        public static bool IsProxy(Vessel v)
        {
            if (v == null) return false;
            if (Find(v) != null) return true;
            if (v.rootPart != null && v.rootPart.partInfo != null) return v.rootPart.partInfo.name == PartName;
            return v.vesselName != null && v.vesselName.StartsWith(NamePrefix) && HasProxyPart(v.protoVessel);
        }
        static bool HasProxyPart(ProtoVessel pv) { return pv != null && pv.protoPartSnapshots != null && pv.protoPartSnapshots.Any(s => s.partName == PartName); }

        void Start()
        {
            ReadSettings();
            if (!BDArmoryCompat.TargetingActive || PartLoader.getPartInfoByName(PartName) == null)
            {
                if (BDArmoryCompat.Active) XenoLog.Warn("BDArmory creature targeting off: " + (PartLoader.getPartInfoByName(PartName) == null ? "part " + PartName + " not loaded" : "sensor patches missing"));
                enabled = false; return;
            }
            GameEvents.onGameStateSave.Add(StripSave);
            StartCoroutine(Sweep());
            InvokeRepeating("Tick", 2f, 1f);
        }

        void OnDestroy()
        {
            GameEvents.onGameStateSave.Remove(StripSave);
            foreach (var p in byCreature.Values.ToList()) Kill(p);
            byCreature.Clear(); byVessel.Clear();
            ClearGps();
        }

        static void ReadSettings()
        {
            if (settingsRead) return;
            settingsRead = true;
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("XENO_BDA_TARGETS"))
            {
                n.TryGetValue("maxTargets", ref MaxTargets); n.TryGetValue("range", ref Range);
                n.TryGetValue("gpsRange", ref GpsRange); n.TryGetValue("gpsMinSize", ref GpsMinSize);
            }
            MaxTargets = Mathf.Clamp(MaxTargets, 0, 32);
        }

        /// <summary>Remove stand-ins left over from a crash or an old save, and our stale GPS entries.</summary>
        IEnumerator Sweep()
        {
            while (!FlightGlobals.ready) yield return null;
            yield return new WaitForSeconds(0.5f);
            var fs = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.flightState : null;
            int n = 0;
            if (fs != null)
                foreach (var pv in fs.protoVessels.ToList())
                {
                    if (!HasProxyPart(pv) || Find(pv.vesselRef) != null) continue;
                    if (pv.vesselRef != null && pv.vesselRef != FlightGlobals.ActiveVessel) pv.vesselRef.Die();
                    else fs.protoVessels.Remove(pv);
                    n++;
                }
            if (n > 0) XenoLog.Info("BDArmory targeting: removed " + n + " stale creature stand-in vessel(s).");
            ClearGps();
        }

        /// <summary>onGameStateSave fires after the flight state is written into the node: drop our stand-in VESSELs.</summary>
        void StripSave(ConfigNode root)
        {
            try
            {
                var fs = root.GetNode("FLIGHTSTATE") ?? (root.GetNode("GAME") != null ? root.GetNode("GAME").GetNode("FLIGHTSTATE") : null);
                if (fs == null) return;
                foreach (ConfigNode vn in fs.GetNodes("VESSEL"))
                    if (vn.GetNodes("PART").Any(pn => pn.GetValue("name") == PartName)) fs.RemoveNode(vn);
            }
            catch (Exception e) { XenoLog.Warn("BDArmory targeting save strip: " + e.Message); }
        }

        // ------------------------------------------------------------------ selection (1 Hz)

        public static bool Hostile(LifeformDef d)
        {
            string mode = (d.bdaTarget ?? "auto").ToLowerInvariant();
            if (mode == "never") return false;
            if (mode == "always") return true;
            return d.aggro != null || d.spores != null || d.grab != null || d.stomp != null
                || (d.attack != null && d.temperament == Temperament.Territorial);
        }

        void FindArmed()
        {
            armed.Clear(); armedTeams.Clear();
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || Find(v) != null || IsProxy(v)) continue;
                PartModule wm = null;
                foreach (Part p in v.parts) { foreach (PartModule m in p.Modules) if (m.moduleName == "MissileFire") { wm = m; break; } if (wm != null) break; }
                if (wm == null) continue;
                armed.Add(v.CoM);
                object team = BDArmoryCompat.TeamOf(wm);
                if (team != null && !armedTeams.Contains(team)) armedTeams.Add(team);
            }
        }

        double NearestArmedSqr(Vector3d pos)
        {
            double best = double.MaxValue;
            for (int i = 0; i < armed.Count; i++) { double d = (armed[i] - pos).sqrMagnitude; if (d < best) best = d; }
            return best;
        }

        void Tick()
        {
            try
            {
                if (!FlightGlobals.ready || FlightGlobals.ActiveVessel == null) return;
                if (IsProxy(FlightGlobals.ActiveVessel)) LeaveProxy();
                FindArmed();
                CelestialBody body = FlightGlobals.currentMainBody;

                // drop stand-ins whose creature died, despawned, left or whose vessel was destroyed
                foreach (var p in byCreature.Values.ToList())
                {
                    bool gone = p.h == null || p.h.Dead || p.c == null || p.c.body != body || p.c.Ridden;
                    bool vesselGone = p.v == null || p.v.state == Vessel.State.DEAD;
                    if (gone || vesselGone) { if (vesselGone && !gone) failedAt[p.h] = Time.time; Kill(p); }
                }

                var cand = new List<KeyValuePair<CreatureHealth, double>>();
                if (armed.Count > 0 && MaxTargets > 0)
                    foreach (CreatureHealth h in XenoCombat.Living)
                    {
                        if (h == null || h.Dead || h.creature == null || h.creature.body != body || h.creature.Ridden) continue;
                        if (!Hostile(h.creature.def)) continue;
                        double r = byCreature.ContainsKey(h) ? Range * 1.15 : Range;
                        double d = NearestArmedSqr(h.Centre);
                        if (d < r * r) cand.Add(new KeyValuePair<CreatureHealth, double>(h, d));
                    }
                cand.Sort((a, b) => a.Value.CompareTo(b.Value));
                var want = new HashSet<CreatureHealth>(cand.Take(MaxTargets).Select(kv => kv.Key));

                foreach (var p in byCreature.Values.ToList()) if (!want.Contains(p.h)) Kill(p);

                int spawned = 0;
                foreach (var h in want)
                {
                    if (byCreature.ContainsKey(h) || spawned >= 2) continue;
                    float t; if (failedAt.TryGetValue(h, out t) && Time.time - t < 20f) continue;
                    if (Spawn(h)) spawned++; else failedAt[h] = Time.time;
                }

                foreach (var p in byCreature.Values)
                    if (p.ready && p.v != null && p.v.loaded) { KeepTeam(p); Hide(p.v); }

                if (++tick % 2 == 0) UpdateGps(body);
            }
            catch (Exception e) { XenoLog.Warn("BDArmory targeting: " + e.Message); }
        }

        // ------------------------------------------------------------------ stand-in vessels

        static VesselRanges Ranges()
        {
            var r = new VesselRanges();
            float unpack = Mathf.Max(Range * 1.15f + 3000f, 12000f);
            foreach (var s in new[] { r.prelaunch, r.landed, r.splashed, r.flying, r.subOrbital, r.orbit, r.escaping })
            {
                s.load = unpack + 2500f; s.unload = unpack + 3000f;
                s.unpack = unpack; s.pack = unpack + 500f;
            }
            return r;
        }

        bool Spawn(CreatureHealth h)
        {
            try
            {
                CreatureController c = h.creature;
                CelestialBody b = c.body;
                Vector3d wp = h.Centre;
                double lat = b.GetLatitude(wp), lon = b.GetLongitude(wp), alt = b.GetAltitude(wp);
                uint fid = ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState);
                ConfigNode[] parts = { ProtoVessel.CreatePartNode(PartName, fid, null) };
                // Spawn FLYING on an orbit built from the creature's state: a LANDED vessel without colliders sits packed
                // forever ("waiting for ground contact").
                double ut = Planetarium.GetUniversalTime();
                Vector3d vel = b.getRFrmVel(wp);
                var orbit = new Orbit();
                orbit.UpdateFromStateVectors((wp - b.position).xzy, vel.xzy, b, ut);
                ConfigNode disc = ProtoVessel.CreateDiscoveryNode(DiscoveryLevels.Owned, UntrackedObjectClass.A, double.PositiveInfinity, double.PositiveInfinity);
                ConfigNode vn = ProtoVessel.CreateVesselNode(NamePrefix + c.def.displayName, VesselType.Unknown, orbit, 0, parts, disc);
                vn.SetValue("sit", "FLYING", true); vn.SetValue("landed", "False", true); vn.SetValue("splashed", "False", true);
                vn.SetValue("lat", lat.ToString("R"), true); vn.SetValue("lon", lon.ToString("R"), true); vn.SetValue("alt", alt.ToString("R"), true);
                vn.SetValue("hgt", "-1", true); vn.SetValue("landedAt", "", true); vn.SetValue("prst", "False", true);

                ProtoVessel pv = HighLogic.CurrentGame.AddVessel(vn);
                Vessel v = pv != null ? pv.vesselRef : null;
                if (v == null) return false;
                v.vesselRanges = Ranges();

                LifeformDef d = c.def;
                var p = new Proxy
                {
                    h = h, c = c, v = v, born = Time.time,
                    heat = d.bdaHeat > 0f ? d.bdaHeat : 330f,
                    rcs = d.bdaRCS > 0f ? d.bdaRCS : Mathf.Clamp(0.12f * d.size * d.size, 0.2f, 800f),
                };
                byCreature[h] = p; byVessel[v.id] = p;
                XenoLog.Dbg("BDArmory target stand-in for " + d.displayName + " (rcs " + p.rcs.ToString("F1") + " m², heat " + p.heat.ToString("F0") + " K)");
                return true;
            }
            catch (Exception e) { XenoLog.Warn("BDArmory targeting: stand-in spawn failed: " + e.Message); return false; }
        }

        void Kill(Proxy p)
        {
            if (p.h != null) byCreature.Remove(p.h);
            if (p.v != null)
            {
                byVessel.Remove(p.v.id);
                try { if (p.v.state != Vessel.State.DEAD && p.v != FlightGlobals.ActiveVessel) p.v.Die(); } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoBDATargets:283", swallowedEx); }
            }
        }

        /// <summary>Once the stand-in's part exists: hide it, take away its colliders, hide its map icon, set its team.</summary>
        void Setup(Proxy p)
        {
            Vessel v = p.v;
            if (v.parts == null || v.parts.Count == 0) return;
            foreach (Part part in v.parts)
            {
                foreach (var r in part.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                foreach (var col in part.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                // Stock CollisionEnhancer line-casts the part's path against layer 15, which holds the creature's own
                // hitboxes and lair colliders: it "punched through" and exploded the stand-in every few frames.
                foreach (var ce in part.GetComponentsInChildren<CollisionEnhancer>(true)) ce.enabled = false;
                part.crashTolerance = 1e6f; part.maxTemp = 1e5; part.skinMaxTemp = 1e5; part.explosionPotential = 0f;
                part.SetHighlightType(Part.HighlightType.Disabled);
            }
            if (v.orbitRenderer != null) { v.orbitRenderer.drawIcons = OrbitRendererBase.DrawIcons.NONE; v.orbitRenderer.drawMode = OrbitRendererBase.DrawMode.OFF; }
            KeepTeam(p);
            p.ready = true;
        }

        /// <summary>Renderers and colliders can come back when a part is rebuilt (module sync, vessel reload).</summary>
        static void Hide(Vessel v)
        {
            foreach (Part part in v.parts)
            {
                foreach (var r in part.GetComponentsInChildren<Renderer>(true)) if (r.enabled) r.enabled = false;
                foreach (var col in part.GetComponentsInChildren<Collider>(true)) if (col.enabled) col.enabled = false;
                foreach (var ce in part.GetComponentsInChildren<CollisionEnhancer>(true)) if (ce.enabled) ce.enabled = false;
            }
        }

        /// <summary>If the camera ever lands on a stand-in, go back to the nearest real vessel.</summary>
        static void LeaveProxy()
        {
            Vessel cur = FlightGlobals.ActiveVessel, best = null; double bd = double.MaxValue;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v == cur || IsProxy(v) || v.vesselType == VesselType.Debris || v.vesselType == VesselType.Flag) continue;
                double d = (v.CoM - cur.CoM).sqrMagnitude;
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) foreach (Vessel v in FlightGlobals.Vessels) if (v != null && !IsProxy(v) && v.vesselType != VesselType.Flag && v.vesselType != VesselType.SpaceObject) { best = v; break; }
            if (best != null)
            {
                XenoLog.Warn("BDArmory targeting: a creature stand-in became the active vessel; switching back to " + best.vesselName);
                FlightGlobals.ForceSetActiveVessel(best);   // the switch guard only blocks switching TO stand-ins
            }
        }

        void KeepTeam(Proxy p)
        {
            foreach (Part part in p.v.parts)
                foreach (PartModule m in part.Modules)
                    if (m.moduleName == "MissileFire") BDArmoryCompat.EnsureTeam(m, TeamName);
        }

        void LateUpdate()
        {
            // sample each creature's centre in the body frame after the creatures have moved this frame
            float now = Time.time;
            foreach (var p in byCreature.Values)
            {
                if (p.h == null || p.c == null || p.c.body == null) continue;
                Vector3 lp = p.c.body.transform.InverseTransformPoint(p.h.Centre);
                if (p.sampleT >= 0f)
                {
                    float dt = now - p.sampleT;
                    if (dt > 1e-4f)
                    {
                        Vector3 nv = (lp - p.lp) / dt;
                        if ((lp - p.lp).sqrMagnitude > 200f * 200f || nv.sqrMagnitude > 600f * 600f) nv = Vector3.zero;   // teleported
                        p.lv = Vector3.Lerp(p.lv, nv, 0.5f);
                    }
                }
                p.lp = lp; p.sampleT = now;
            }
        }

        void FixedUpdate()
        {
            foreach (var p in byCreature.Values)
            {
                Vessel v = p.v;
                if (v == null || !v.loaded || p.c == null) continue;
                if (!p.ready) { Setup(p); if (!p.ready) continue; }
                if (p.sampleT < 0f) continue;
                CelestialBody b = p.c.body;
                float ahead = Mathf.Clamp(Time.fixedTime - p.sampleT, -0.1f, 0.25f);
                Vector3d wp = b.transform.TransformPoint(p.lp + p.lv * ahead);
                if (v.packed)
                {
                    v.latitude = b.GetLatitude(wp); v.longitude = b.GetLongitude(wp); v.altitude = b.GetAltitude(wp);
                    continue;
                }
                Vector3d srfVel = b.transform.TransformVector(p.lv);
                Vector3d frame = b.inverseRotation ? Vector3d.zero : b.getRFrmVel(wp);
                v.SetPosition(wp);
                v.SetWorldVelocity(srfVel + frame - Krakensbane.GetFrameVelocity());
                foreach (Part part in v.parts)
                {
                    if (part.rb != null) part.rb.angularVelocity = Vector3.zero;
                    part.skinTemperature = p.heat; part.temperature = p.heat;
                }
            }
        }

        // ------------------------------------------------------------------ GPS targets for the giants

        void UpdateGps(CelestialBody body)
        {
            if (!BDArmoryCompat.GpsAvailable) return;
            Vector3d me = FlightGlobals.ActiveVessel.CoM;
            var live = new List<KeyValuePair<string, Vector3d>>();
            var seen = new HashSet<CreatureHealth>();
            foreach (CreatureHealth h in XenoCombat.Living)
            {
                if (h == null || h.Dead || h.creature == null || h.creature.body != body) continue;
                LifeformDef d = h.creature.def;
                bool gps = d.bdaGPS >= 0 ? d.bdaGPS == 1 : d.size >= GpsMinSize && Hostile(d);
                if (!gps || (h.Centre - (Vector3)me).sqrMagnitude > GpsRange * GpsRange) continue;
                string nm;
                if (!gpsNames.TryGetValue(h, out nm))
                {
                    int k = 1; string baseName = NamePrefix + d.displayName;
                    nm = baseName;
                    while (gpsNames.Values.Contains(nm)) nm = baseName + " " + (++k);
                    gpsNames[h] = nm;
                }
                seen.Add(h);
                Vector3d wp = h.Centre;
                live.Add(new KeyValuePair<string, Vector3d>(nm, new Vector3d(body.GetLatitude(wp), body.GetLongitude(wp), body.GetAltitude(wp))));
            }
            foreach (var h in gpsNames.Keys.ToList()) if (!seen.Contains(h)) gpsNames.Remove(h);
            BDArmoryCompat.SetGpsTargets(NamePrefix, live, armedTeams);
        }

        void ClearGps()
        {
            gpsNames.Clear();
            if (BDArmoryCompat.GpsAvailable) BDArmoryCompat.SetGpsTargets(NamePrefix, new List<KeyValuePair<string, Vector3d>>(), null);
        }
    }
}
