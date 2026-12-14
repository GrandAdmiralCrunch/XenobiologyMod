using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// HEALTH { }: makes a lifeform killable. Optional; species without it are untouched by all of this.
    ///   hp = 400               hit points
    ///   armor = 0.6            0..1: fraction of kinetic (bullet / ram) damage the hide soaks (blasts: half of it)
    ///   armorMM = 20           mm of RHA-equivalent plate; BDArmory rounds that do not penetrate it do 10% damage
    ///   weakSpot = head        transform (bone) name; hits within weakRadius of it do weakMult x damage
    ///   weakRadius = 0.6       metres (scaled with the creature)
    ///   weakMult = 2.5
    ///   corpseTime = 300       seconds a corpse stays before it is removed (at most 40 corpses exist at once)
    ///   bloodColor = 0.2,0.9,0.7
    ///   ramDamage = 1          multiplier on damage taken from collisions with vessels
    ///   hitboxScale = 1        scale of the auto-built hitbox (from the model's bounds)
    ///   extinguishes = a, b    killing this one marks these lifeforms (by name) extinct for the save
    ///   extinctionMessage = ...  shown when that happens
    ///   killScience = 0        science for killing one (paid once per species per save)
    /// </summary>
    public class HealthInfo
    {
        public float hp = 100f, armor = 0f, armorMM = 0f, weakRadius = 0.6f, weakMult = 2.5f, corpseTime = 300f;
        public float ramDamage = 1f, hitboxScale = 1f, killScience = 0f;
        public string weakSpot = "", extinctionMessage = "";
        public Color bloodColor = new Color(0.2f, 0.9f, 0.7f, 1f);
        public readonly List<string> extinguishes = new List<string>();
        /// <summary>HITBOX { transform = head; radius = 5 } spheres that follow a bone, or HITBOX { center = x,y,z; size = x,y,z }
        /// boxes in the model frame (x right, y up, z forward, metres). Any HITBOX replaces the automatic box around the whole
        /// model, so giants can be hit on the body without an invisible wall between their legs.</summary>
        public readonly List<HitboxSpec> boxes = new List<HitboxSpec>();
        public class HitboxSpec { public string transform = ""; public float radius = 1f; public Vector3 center = Vector3.zero, size = Vector3.zero; }

        public static HealthInfo Parse(ConfigNode n)
        {
            if (n == null) return null;
            var h = new HealthInfo();
            n.TryGetValue("hp", ref h.hp); n.TryGetValue("armor", ref h.armor); n.TryGetValue("armorMM", ref h.armorMM);
            n.TryGetValue("weakSpot", ref h.weakSpot); n.TryGetValue("weakRadius", ref h.weakRadius); n.TryGetValue("weakMult", ref h.weakMult);
            n.TryGetValue("corpseTime", ref h.corpseTime); n.TryGetValue("ramDamage", ref h.ramDamage);
            n.TryGetValue("hitboxScale", ref h.hitboxScale); n.TryGetValue("killScience", ref h.killScience);
            n.TryGetValue("extinctionMessage", ref h.extinctionMessage);
            string bc = n.GetValue("bloodColor");
            if (!string.IsNullOrEmpty(bc)) h.bloodColor = ConfigNode.ParseColor(bc);
            string ex = n.GetValue("extinguishes");
            if (!string.IsNullOrEmpty(ex))
                foreach (string s in ex.Split(',')) { string t = s.Trim(); if (t.Length > 0) h.extinguishes.Add(t); }
            foreach (ConfigNode b in n.GetNodes("HITBOX"))
            {
                var s = new HitboxSpec();
                b.TryGetValue("transform", ref s.transform); b.TryGetValue("radius", ref s.radius);
                string c = b.GetValue("center"); if (!string.IsNullOrEmpty(c)) s.center = ConfigNode.ParseVector3(c);
                string z = b.GetValue("size"); if (!string.IsNullOrEmpty(z)) s.size = ConfigNode.ParseVector3(z);
                h.boxes.Add(s);
            }
            h.armor = Mathf.Clamp01(h.armor);
            return h;
        }
    }

    /// <summary>
    /// AGGRO { }: attacks vessels that land (or hover low and slow) nearby. Needs ATTACK; set ATTACK partDamage so it hurts.
    ///   radius = 250          landed / splashed vessels (and kerbals on foot) within this are attacked
    ///   maxHeight = 15        ...and flying ones lower than this above the ground and slower than maxSpeed
    ///   maxSpeed = 12
    ///   callRadius = 150      the same species within this joins in
    ///   aggroTime = 40        seconds it keeps after a target (refreshed while the target stays in range)
    ///   message = ...         shown the first time a vessel is set upon
    /// </summary>
    public class AggroInfo
    {
        public float radius = 250f, maxHeight = 15f, maxSpeed = 12f, callRadius = 150f, aggroTime = 40f;
        public string message = "";
        public static AggroInfo Parse(ConfigNode n)
        {
            if (n == null) return null;
            var a = new AggroInfo();
            n.TryGetValue("radius", ref a.radius); n.TryGetValue("maxHeight", ref a.maxHeight); n.TryGetValue("maxSpeed", ref a.maxSpeed);
            n.TryGetValue("callRadius", ref a.callRadius); n.TryGetValue("aggroTime", ref a.aggroTime); n.TryGetValue("message", ref a.message);
            return a;
        }
    }

    /// <summary>
    /// SPORES { }: anti-air. Lobs slow ballistic spore pods at aircraft and low, slow craft; they burst into an acid cloud.
    ///   range = 1600, minRange = 80      metres to the target
    ///   launchSpeed = 115                m/s (slow on purpose: pods can be outflown and dodged)
    ///   maxTargetSpeed = 250             faster craft are ignored...
    ///   maxTargetHeight = 6000           ...and so are craft higher than this above the ground
    ///   ignoreLanded = true              landed vessels are the swarm's business
    ///   cooldown = 7
    ///   lead = 0.8, spread = 10          aim: 1 = perfect lead; random miss in metres at the target
    ///   damage = 60, burstRadius = 9     on burst, falling off with distance
    ///   acidTime = 6, acidDps = 12, acidRadius = 12    lingering cloud
    ///   color = 0.75,0.85,0.35
    /// </summary>
    public class SporeInfo
    {
        public float range = 1600f, minRange = 80f, launchSpeed = 115f, maxTargetSpeed = 250f, maxTargetHeight = 6000f;
        public float cooldown = 7f, lead = 0.8f, spread = 10f, damage = 60f, burstRadius = 9f, acidTime = 6f, acidDps = 12f, acidRadius = 12f;
        public float windup = 1.4f, releaseAt = 0.47f;   // s of the launch animation (throwAnim) before the pod leaves; 0 = instant
        public float airWindup = 0f;                      // flyers: s of throwAnim played on the wing before the pod leaves (0 = instant)
        public string muzzle = "";                        // transform the pod leaves from (empty = above the creature)
        public bool ignoreLanded = true;
        public Color color = new Color(0.75f, 0.85f, 0.35f, 1f);
        public static SporeInfo Parse(ConfigNode n)
        {
            if (n == null) return null;
            var s = new SporeInfo();
            n.TryGetValue("range", ref s.range); n.TryGetValue("minRange", ref s.minRange); n.TryGetValue("launchSpeed", ref s.launchSpeed);
            n.TryGetValue("maxTargetSpeed", ref s.maxTargetSpeed); n.TryGetValue("maxTargetHeight", ref s.maxTargetHeight);
            n.TryGetValue("ignoreLanded", ref s.ignoreLanded); n.TryGetValue("cooldown", ref s.cooldown);
            n.TryGetValue("lead", ref s.lead); n.TryGetValue("spread", ref s.spread); n.TryGetValue("damage", ref s.damage);
            n.TryGetValue("burstRadius", ref s.burstRadius); n.TryGetValue("acidTime", ref s.acidTime); n.TryGetValue("acidDps", ref s.acidDps);
            n.TryGetValue("acidRadius", ref s.acidRadius);
            n.TryGetValue("windup", ref s.windup); n.TryGetValue("releaseAt", ref s.releaseAt);
            n.TryGetValue("airWindup", ref s.airWindup); n.TryGetValue("muzzle", ref s.muzzle);
            string c = n.GetValue("color"); if (!string.IsNullOrEmpty(c)) s.color = ConfigNode.ParseColor(c);
            return s;
        }
    }

    /// <summary>Global combat tuning and shared helpers.</summary>
    public static class XenoCombat
    {
        public static float BulletDamageScale = 1f;    // hp per kJ of bullet energy
        public static float BlastDamageScale = 1f;
        public static float RamDamageScale = 1f;       // hp per kJ of collision energy
        public static float RamMinSpeed = 2.5f;        // m/s: slower bumps do nothing
        public static float PartDamageScale = 1f;      // creature bites / spores against parts
        public static bool KerbalsCanDie = true;       // bites and spores can kill kerbals on EVA
        public static float KerbalHp = 100f;
        public const int MaxCorpses = 40;
        public static int MaxSwarmObjects = 120;     // hive swarmers (swarm = true), on top of the wildlife cap
        public const int HitboxLayer = 15;             // "Scenery": BDArmory's bullets and KSP's parts both collide with it

        /// <summary>Every living creature with HEALTH, for blast checks.</summary>
        public static readonly List<CreatureHealth> Living = new List<CreatureHealth>();
        public static readonly List<CreatureHealth> Corpses = new List<CreatureHealth>();
        /// <summary>Everything blasts can hurt: living creatures and standing hives.</summary>
        public static readonly List<IXenoDamageable> Targets = new List<IXenoDamageable>();

        public static void ApplyBlast(Vector3 pos, float tntKg, Vessel source)
        {
            if (tntKg <= 0f || Targets.Count == 0) return;
            float range = 14.8f * Mathf.Pow(tntKg, 1f / 3f);           // BDArmory's Hopkinson-Cranz range
            for (int i = Targets.Count - 1; i >= 0; i--)
            {
                if (i >= Targets.Count) continue;                       // a death can remove more than one
                var h = Targets[i];
                if (h == null || h.Dead) continue;
                float d = (h.Centre - pos).magnitude;
                if (d > range + h.Radius) continue;
                float f = 1f - Mathf.Clamp01((d - h.Radius) / range);
                h.TakeDamage(1500f * tntKg * f * f * BlastDamageScale, h.Centre, source, false, "blast");
            }
        }

        // ------------------------------------------------------------------ damage to parts

        static readonly Dictionary<uint, float> partWear = new Dictionary<uint, float>();
        static MethodInfo bdaAddDamage; static bool bdaLooked;

        /// <summary>Hit points a part has against creature attacks when BDArmory is not installed:
        /// sturdier (crash tolerance) and heavier parts last longer. A 0.1 t wheel ~700, a 2 t tank ~1100.</summary>
        public static float PartHp(Part p)
        {
            return 100f * Mathf.Sqrt(Mathf.Max(1f, p.crashTolerance)) * Mathf.Sqrt(Mathf.Max(0.05f, p.mass + p.GetResourceMass()) * 10f);
        }

        /// <summary>Damage a part (or a kerbal on EVA). Through BDArmory's hitpoints when it is installed, else our own wear pool.</summary>
        public static void DamagePart(Part p, float dmg, string by)
        {
            if (p == null || p.vessel == null || dmg <= 0f) return;
            dmg *= PartDamageScale;
            bool kerbal = p.vessel.isEVA;
            if (kerbal && !KerbalsCanDie) return;
            if (!bdaLooked)
            {
                bdaLooked = true;
                if (BDArmoryCompat.Active)
                {
                    foreach (var la in AssemblyLoader.loadedAssemblies)
                        if (la.name == "BDArmory")
                        {
                            var t = la.assembly.GetType("BDArmory.Extensions.PartExtensions");
                            if (t != null) bdaAddDamage = t.GetMethod("AddDamage", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(Part), typeof(float) }, null);
                        }
                }
            }
            if (bdaAddDamage != null)
            {
                try { bdaAddDamage.Invoke(null, new object[] { p, dmg }); return; }
                catch (Exception e) { XenoLog.Warn("BDArmory AddDamage failed, using Xenobiology part wear: " + e.Message); bdaAddDamage = null; }
            }
            float w; partWear.TryGetValue(p.flightID, out w);
            w += dmg; partWear[p.flightID] = w;
            float hp = kerbal ? KerbalHp : PartHp(p);
            if (w >= hp)
            {
                partWear.Remove(p.flightID);
                string who = kerbal ? p.vessel.vesselName : p.partInfo != null ? p.partInfo.title : p.name;
                ScreenMessages.PostScreenMessage(string.Format("<color=#FF8060>{0} was torn apart by the {1}!</color>", who, by), 5f, ScreenMessageStyle.UPPER_CENTER);
                p.explode();
            }
            else if (kerbal && w > hp * 0.5f && w - dmg <= hp * 0.5f)
                ScreenMessages.PostScreenMessage(string.Format("<color=#FFB060>{0} is badly hurt!</color>", p.vessel.vesselName), 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>Nearest part of a vessel to a point, and the gap to its surface (approximate, from collider bounds).</summary>
        public static Part NearestPart(Vessel v, Vector3 point, out float gap)
        {
            Part best = null; gap = float.MaxValue;
            if (v == null || v.parts == null) return null;
            for (int i = 0; i < v.parts.Count; i++)
            {
                Part p = v.parts[i];
                if (p == null) continue;
                float r = 0.6f;
                var cols = p.GetPartColliders();
                if (cols != null && cols.Length > 0) r = Mathf.Max(0.3f, cols[0].bounds.extents.magnitude * 0.7f);
                float g = (p.transform.position - point).magnitude - r;
                if (g < gap) { gap = g; best = p; }
            }
            return best;
        }

        /// <summary>Rough radius of a vessel's hull: biting reach is measured to the hull, not the centre of mass.</summary>
        public static float VesselRadius(Vessel v)
        {
            if (v == null || v.isEVA) return 0.4f;
            float r = 0f;
            Vector3 c = v.CoM;
            foreach (Part p in v.parts) if (p != null) r = Mathf.Max(r, (p.transform.position - c).magnitude);
            return r + 0.5f;
        }
    }

    /// <summary>Tag on each hitbox collider, so hit tests can find the creature.</summary>
    public class CreatureHitbox : MonoBehaviour
    {
        public IXenoDamageable target;                       // a creature (CreatureHealth) or a hive (HiveSite)
        public CreatureHealth health { get { return target as CreatureHealth; } set { target = value; } }
    }

    /// <summary>Hit points, hitboxes, death and the corpse of a creature with a HEALTH node.</summary>

    public class CreatureHealth : MonoBehaviour, IXenoDamageable
    {
        public CreatureController creature;
        public HealthInfo info;
        public float hp;
        public bool Dead { get; private set; }
        public float CorpseRoll { get; private set; }
        /// <summary>True when the model played its dieAnim, which then replaces the roll onto the side.</summary>
        public bool AnimatedDeath { get; private set; }
        public float Radius { get; private set; }
        public float ArmorMM { get { return info.armorMM; } }
        public Vector3 Centre { get { return hitbox != null ? hitbox.bounds.center : boxes.Count > 0 && boxes[0] != null ? boxes[0].bounds.center : transform.position + transform.up * creature.def.size * 0.4f; } }

        BoxCollider hitbox;
        readonly List<Collider> boxes = new List<Collider>();
        /// <summary>Every collider of this creature's hitbox (the automatic box, or the HITBOX shapes).</summary>
        public List<Collider> Hitboxes { get { return boxes; } }
        Transform weak;
        Rigidbody rb;
        float deathTime;
        readonly Dictionary<uint, float> lastRam = new Dictionary<uint, float>();

        public void Init(CreatureController c)
        {
            creature = c; info = c.def.health; hp = info.hp;
            BuildHitbox();
            XenoCombat.Living.Add(this); XenoCombat.Targets.Add(this);
        }

        void OnDestroy()
        {
            XenoCombat.Living.Remove(this); XenoCombat.Targets.Remove(this); XenoCombat.Corpses.Remove(this);
            foreach (var c in boxes) if (c != null) Geo.Hitboxes.Remove(c);
        }

        void BuildHitbox()
        {
            // bounds of every renderer, in the creature's local frame
            var rs = GetComponentsInChildren<Renderer>(true);
            Bounds b = new Bounds(Vector3.up * creature.def.size * 0.4f, Vector3.one * creature.def.size * 0.6f);
            bool first = true;
            foreach (var r in rs)
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                Bounds wb = r.bounds;
                Vector3 c = transform.InverseTransformPoint(wb.center);
                Vector3 e = transform.InverseTransformVector(wb.extents);
                e = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
                var lb = new Bounds(c, e * 2f);
                if (first) { b = lb; first = false; } else b.Encapsulate(lb);
            }
            if (info.boxes.Count > 0)
            {
                foreach (var s in info.boxes)
                {
                    var g = new GameObject("xeno_hitbox");
                    g.layer = XenoCombat.HitboxLayer;
                    Transform bone = string.IsNullOrEmpty(s.transform) ? null : creature.FindChildRecursive(s.transform);
                    if (!string.IsNullOrEmpty(s.transform) && bone == null) XenoLog.Warn(creature.def.name + ": HITBOX transform " + s.transform + " not found");
                    Collider col;
                    if (bone != null)
                    {   // a sphere riding on a bone: follows the animation whatever the bone's axes are
                        g.transform.SetParent(bone, false);
                        var sc = g.AddComponent<SphereCollider>(); sc.radius = s.radius / Mathf.Max(1e-4f, bone.lossyScale.x); col = sc;
                    }
                    else
                    {
                        g.transform.SetParent(transform, false);
                        var bc = g.AddComponent<BoxCollider>(); bc.center = s.center; bc.size = s.size.sqrMagnitude > 0f ? s.size : Vector3.one * s.radius * 2f; col = bc;
                    }
                    g.AddComponent<CreatureHitbox>().health = this;
                    Geo.Hitboxes.Add(col); boxes.Add(col);
                }
                Radius = b.size.magnitude * 0.35f;
            }
            else
            {
                var go = new GameObject("xeno_hitbox");
                go.layer = XenoCombat.HitboxLayer;
                go.transform.SetParent(transform, false);
                hitbox = go.AddComponent<BoxCollider>();
                hitbox.center = b.center;
                hitbox.size = b.size * 0.85f * info.hitboxScale;               // trim limbs and tails out of the box
                go.AddComponent<CreatureHitbox>().health = this;
                Geo.Hitboxes.Add(hitbox);                                      // our own ground probes skip it
                boxes.Add(hitbox);
                Radius = hitbox.size.magnitude * 0.5f;
            }
            weak = creature.FindChildRecursive(info.weakSpot);
            // a kinematic body so vessels hitting the box raise OnCollisionEnter here. Discrete: the body is
            // teleported every frame (lat/lon simulation, floating origin), so speculative contacts would misfire.
            rb = gameObject.GetComponent<Rigidbody>();
            if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        /// <summary>Damage from anything. kinetic: bullets and rams (armour applies fully); blasts get half the armour.</summary>
        public void TakeDamage(float dmg, Vector3 point, Vessel source, bool kinetic, string what)
        {
            if (Dead || dmg <= 0f) return;
            if (weak != null && (point - weak.position).magnitude < info.weakRadius * Mathf.Max(1f, creature.def.size * 0.2f))
                dmg *= info.weakMult;
            dmg *= 1f - info.armor * (kinetic ? 1f : 0.5f);
            hp -= dmg;
            Ichor(point, Mathf.Clamp(dmg / Mathf.Max(1f, info.hp) * 40f, 4f, 40f));
            creature.OnHurt(source);
            XenoLog.Dbg(string.Format("{0} hit by {1} for {2:F0} ({3:F0}/{4:F0})", creature.def.name, what, dmg, Mathf.Max(0, hp), info.hp));
            if (hp <= 0f) Die(source);
        }

        public void Die(Vessel killer)
        {
            if (Dead) return;
            Dead = true; deathTime = Time.time;
            if (creature != null) XenoEvents.Killed(creature, killer);
            XenoCombat.Living.Remove(this); XenoCombat.Targets.Remove(this);
            foreach (var c in boxes) if (c != null) { Geo.Hitboxes.Remove(c); Destroy(c.gameObject); }
            boxes.Clear(); hitbox = null;
            if (rb != null) Destroy(rb);
            var mr = GetComponent<ModelRig>();                                          // a model with dieAnim collapses;
            AnimatedDeath = mr != null && mr.PlayDeath();                               // anything else freezes and rolls over
            if (!AnimatedDeath) foreach (var a in GetComponentsInChildren<Animation>(true)) a.Stop();
            Ichor(transform.position + transform.up * creature.def.size * 0.4f, 60f);
            XenoCombat.Corpses.Add(this);
            while (XenoCombat.Corpses.Count > XenoCombat.MaxCorpses)                  // a big fight leaves at most this many bodies
            {
                var old = XenoCombat.Corpses[0]; XenoCombat.Corpses.RemoveAt(0);
                if (old != null) Destroy(old.gameObject);
            }
            XenoScenario.RecordKill(creature.def, killer, info);
            if (info.extinguishes.Count > 0 && XenoScenario.Instance != null)
                XenoScenario.Instance.MarkExtinct(info.extinguishes, killer != null ? killer.vesselName : "", info.extinctionMessage);
        }

        /// <summary>Called by CreatureController every frame once dead: roll onto the side, then vanish.</summary>
        public bool TickCorpse()
        {
            CorpseRoll = AnimatedDeath ? 0f : Mathf.Lerp(0f, 82f, Mathf.Clamp01((Time.time - deathTime) / 1.2f));
            if (Time.time - deathTime > info.corpseTime) { Destroy(gameObject); return false; }
            return true;
        }

        void OnCollisionEnter(Collision c)
        {
            if (Dead || c.collider == null) return;
            Part p = c.collider.GetComponentInParent<Part>();
            if (p == null || p.vessel == null) return;
            float v = c.relativeVelocity.magnitude;
            if (v < XenoCombat.RamMinSpeed) return;
            float last;
            if (lastRam.TryGetValue(p.flightID, out last) && Time.time - last < 0.4f) return;
            lastRam[p.flightID] = Time.time;
            // energy of the striking vessel, capped at the part's share for big ships (a 300 t lander does not crush with all its mass on one leg)
            float m = Mathf.Min((float)p.vessel.totalMass, Mathf.Max(p.mass + p.GetResourceMass(), 1f) * 8f) * 1000f;
            float kj = 0.5f * m * v * v / 1000f;
            TakeDamage(kj * info.ramDamage * XenoCombat.RamDamageScale, c.contacts.Length > 0 ? c.contacts[0].point : Centre, p.vessel, true, "ram");
        }

        void Ichor(Vector3 at, float count)
        {
            if (!creature.IsNear(600f)) return;
            XenoFx.Burst(at, info.bloodColor, (int)count, 2f, 7f, 0.08f, 0.35f, 1f);
        }
    }

    /// <summary>Small particle helpers shared by ichor, spore pods and acid clouds.</summary>
    public static class XenoFx
    {
        static Material mat;
        static Material Mat() { if (mat == null) mat = CreatureEffects.ParticleMaterial("spores"); return mat; }

        public static ParticleSystem Make(GameObject go, Color col, float life0, float life1, float speed0, float speed1, float size0, float size1, float gravity, bool loop)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = loop; main.playOnAwake = false; main.duration = loop ? 1f : 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed0, speed1);
            main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startColor = col;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 2000;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.2f;
            var col2 = ps.colorOverLifetime; col2.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(col, 0f), new GradientColorKey(col * 0.7f, 1f) }, new[] { new GradientAlphaKey(col.a, 0f), new GradientAlphaKey(0f, 1f) });
            col2.color = g;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Mat();
            return ps;
        }

        // gun fire can land dozens of hits a second: bursts draw from a budget (refills 25/s, holds 25) instead of
        // creating a particle object per bullet
        static float budget = 25f, budgetTime;
        public static void Burst(Vector3 at, Color col, int count, float speed0, float speed1, float size0, float size1, float gravity)
        {
            budget = Mathf.Min(25f, budget + (Time.time - budgetTime) * 25f); budgetTime = Time.time;
            if (budget < 1f) return;
            budget -= 1f;
            var go = new GameObject("xeno_burst");
            go.transform.position = at;
            var ps = Make(go, col, 0.5f, 1.2f, speed0, speed1, size0, size1, gravity, false);
            ps.Emit(count);
            UnityEngine.Object.Destroy(go, 2.5f);
        }
    }

    /// <summary>A spore pod in flight: integrated by hand relative to the planet (immune to floating-origin shifts),
    /// swept against parts, kerbals and terrain each physics step. Bursts on contact or when it reaches the ground.</summary>
    public class SporePod : MonoBehaviour
    {
        CelestialBody body; SporeInfo info; string by;
        Vector3d rel; Vector3d vel;
        float life;
        ParticleSystem trail;
        const int Mask = (1 << 0) | (1 << 15) | (1 << 17) | (1 << 19);       // parts, scenery, EVA, physical objects

        public static void Launch(CelestialBody body, Vector3d from, Vector3 v, SporeInfo info, string by)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            g.name = "XenoSporePod";
            UnityEngine.Object.Destroy(g.GetComponent<Collider>());
            g.transform.localScale = Vector3.one * 0.9f;
            g.GetComponent<Renderer>().sharedMaterial = XenoMaterials.Get(info.color * 0.6f, info.color);
            g.transform.position = from;
            var p = g.AddComponent<SporePod>();
            p.body = body; p.info = info; p.by = by;
            p.rel = from - body.position; p.vel = v;
            var tg = new GameObject("trail"); tg.transform.SetParent(g.transform, false);
            p.trail = XenoFx.Make(tg, new Color(info.color.r, info.color.g, info.color.b, 0.6f), 1.2f, 2.2f, 0.1f, 0.6f, 0.4f, 1.1f, -0.05f, true);
            var em = p.trail.emission; em.rateOverTime = 40f;
            p.trail.Play();
        }

        void FixedUpdate()
        {
            if (body == null) { Destroy(gameObject); return; }
            float dt = Time.fixedDeltaTime;
            life += dt;
            Vector3d from = body.position + rel;
            vel += (Vector3d)FlightGlobals.getGeeForceAtPosition(from) * dt;
            Vector3d step = vel * dt;
            Vector3d to = from + step;
            RaycastHit hit;
            float len = (float)step.magnitude;
            if (len > 0f && Physics.SphereCast(from, 0.45f, (Vector3)(step / len), out hit, len, Mask, QueryTriggerInteraction.Ignore) && !Geo.IsHitbox(hit.collider))
            {
                Burst(hit.point); return;
            }
            rel = to - body.position;
            transform.position = to;
            double alt = body.GetAltitude(to);
            double ground = Math.Max(Geo.Terrain(body, body.GetLatitude(to), body.GetLongitude(to)), body.ocean ? 0.0 : double.MinValue);
            if (alt < ground + 0.3 || life > 40f) Burst(to);
        }

        void Burst(Vector3 at)
        {
            XenoFx.Burst(at, info.color, 80, 3f, 12f, 0.4f, 1.4f, 0.1f);
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null) continue;
                foreach (Part p in v.parts)
                {
                    if (p == null) continue;
                    float d = (p.transform.position - at).magnitude;
                    if (d > info.burstRadius) continue;
                    XenoCombat.DamagePart(p, info.damage * (1f - d / info.burstRadius * 0.7f), by);
                }
            }
            if (info.acidTime > 0f && info.acidDps > 0f) AcidCloud.Spawn(body, at, info, by);
            if (trail != null) { trail.transform.SetParent(null, true); var em = trail.emission; em.rateOverTime = 0f; Destroy(trail.gameObject, 3f); }
            Destroy(gameObject);
        }
    }

    /// <summary>The lingering acid of a burst spore pod: eats at parts and kerbals inside it for a few seconds.</summary>
    public class AcidCloud : MonoBehaviour
    {
        CelestialBody body; SporeInfo info; string by; Vector3d rel; float t, tick;
        ParticleSystem ps;

        public static void Spawn(CelestialBody body, Vector3 at, SporeInfo info, string by)
        {
            var go = new GameObject("XenoAcidCloud");
            go.transform.position = at;
            var a = go.AddComponent<AcidCloud>();
            a.body = body; a.info = info; a.by = by; a.rel = (Vector3d)at - body.position;
            a.ps = XenoFx.Make(go, new Color(info.color.r * 0.8f, info.color.g * 0.8f, info.color.b * 0.5f, 0.35f), 1.5f, 3f, 0.2f, 1.5f, 2f, 4.5f, -0.02f, true);
            var sh = a.ps.shape; sh.radius = info.acidRadius * 0.6f;
            var em = a.ps.emission; em.rateOverTime = 30f;
            a.ps.Play();
        }

        void Update()
        {
            if (body == null) { Destroy(gameObject); return; }
            transform.position = body.position + rel;           // stay put across floating-origin shifts
            t += Time.deltaTime; tick += Time.deltaTime;
            if (t > info.acidTime) { var em = ps.emission; em.rateOverTime = 0f; Destroy(gameObject, 3.5f); enabled = false; return; }
            if (tick < 0.5f) return;
            tick = 0f;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null) continue;
                foreach (Part p in v.parts)
                    if (p != null && (p.transform.position - transform.position).magnitude < info.acidRadius)
                        XenoCombat.DamagePart(p, info.acidDps * 0.5f, by + "'s acid");
            }
        }
    }

    public partial class CreatureController
    {
        public CreatureHealth health;
        float extinctionDeath = -1f;
        float aggroTick, sporeCooldown, sporeTick;
        static readonly HashSet<Guid> aggroAnnounced = new HashSet<Guid>();
        static int sporeWarnings;

        public bool IsNear(float m)
        {
            var v = FlightGlobals.ActiveVessel;
            return v != null && (v.GetWorldPos3D() - WorldPos).magnitude < m;
        }

        void InitCombat()
        {
            if (def.health != null) { health = gameObject.AddComponent<CreatureHealth>(); health.Init(this); }
            sporeCooldown = def.spores != null ? Rand(1f, def.spores.cooldown) : 0f;
        }

        /// <summary>Hurt: fighters turn on the attacker (and the pack with them); everything else runs.</summary>
        public void OnHurt(Vessel source)
        {
            if (def.dragon != null && lair != null && !Ridden) { DragonHurt(source); return; }
            if (Ridden || lair != null) return;
            if (def.attack != null)
            {
                if (source != null) { Provoke(source, def.aggro != null ? def.aggro.aggroTime : 30f); CallPack(source); }
            }
            else if (source != null)
                Startle(Geo.Bearing(body, source.latitude, source.longitude, lat, lon));
        }

        void CallPack(Vessel target)
        {
            float r = def.aggro != null ? def.aggro.callRadius : 60f;
            var sp = XenoSpawner.Instance; if (sp == null) return;
            Vector3d me = WorldPos;
            foreach (var c in sp.Creatures)
                if (c != null && c != this && c.def == def && !c.Provoked && !c.Ridden && (c.WorldPos - me).magnitude < r && (c.health == null || !c.health.Dead))
                    c.Provoke(target, def.aggro != null ? def.aggro.aggroTime : 30f);
        }

        /// <returns>true when the normal update must be skipped (dead, or dying out)</returns>
        bool UpdateCombat(float dt)
        {
            if (health != null && health.Dead)
            {
                speed = 0f;
                health.TickCorpse();
                return true;
            }
            // a species that has just gone extinct: the survivors die off over the next minute or two
            if (XenoScenario.IsExtinct(def.name) && zooPen == null)   // the last captives at the Xenozoo live on
            {
                if (extinctionDeath < 0f) extinctionDeath = Time.time + Rand(5f, 90f);
                else if (Time.time > extinctionDeath)
                {
                    if (health != null) health.Die(null);
                    else { Destroy(gameObject); return true; }
                }
            }
            if (def.aggro != null && (def.attack != null || def.spores != null) && !Ridden && lair == null && zooPen == null) TickAggro(dt);
            if (def.spores != null && !Ridden && zooPen == null) TickSpores(dt);
            return false;
        }

        // ------------------------------------------------------------------ AGGRO

        void TickAggro(float dt)
        {
            aggroTick -= dt;
            if (aggroTick > 0f) return;
            aggroTick = 0.5f + Rand(0f, 0.3f);
            var A = def.aggro;
            Vector3d me = WorldPos;
            Vessel best = null; double bd = A.radius;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v.mainBody != body || v.vesselType == VesselType.Debris || v.vesselType == VesselType.Flag || v.vesselType == VesselType.SpaceObject) continue;
                if (MountController.IsRiding(v)) continue;
                bool grounded = v.LandedOrSplashed || (v.heightFromTerrain >= 0 && v.heightFromTerrain < A.maxHeight && v.srfSpeed < A.maxSpeed);
                if (!grounded) continue;
                double d = (v.GetWorldPos3D() - me).magnitude - XenoCombat.VesselRadius(v);
                if (d < bd) { bd = d; best = v; }
            }
            if (best == null) return;
            if (Provoked && provoker == best) { provokedTimer = Mathf.Max(provokedTimer, A.aggroTime * 0.5f); return; }
            if (Provoked) return;
            Provoke(best, A.aggroTime);
            CallPack(best);
            if (!string.IsNullOrEmpty(A.message) && best == FlightGlobals.ActiveVessel && aggroAnnounced.Add(best.id))
                ScreenMessages.PostScreenMessage("<color=#FF7060>" + A.message + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>ATTACK partDamage: bite the nearest part of a vessel in reach. true = handled (no shove for small biters).</summary>
        bool BiteVessel(Vessel v, Vector3d me)
        {
            float gap;
            Part p = XenoCombat.NearestPart(v, (Vector3)me + transform.up * def.size * 0.3f, out gap);
            if (p == null || gap > def.attack.range) return false;
            XenoCombat.DamagePart(p, def.attack.partDamage, def.displayName);
            if (IsNear(400f))
                XenoFx.Burst(p.transform.position, new Color(0.8f, 0.75f, 0.6f, 0.8f), 12, 1f, 4f, 0.05f, 0.15f, 1f);   // flecks of hull
            return !v.isEVA;
        }

        // ------------------------------------------------------------------ SPORES

        float airSpit = -1f;
        Transform sporeMuzzle; bool muzzleLooked;
        /// <summary>0..1 while a flyer is spitting on the wing (the rig plays throwAnim), else -1.</summary>
        public float AirSpitProgress { get { return airSpit >= 0f && def.spores != null && def.spores.airWindup > 0f ? Mathf.Clamp01(airSpit / def.spores.airWindup) : -1f; } }

        void TickSpores(float dt)
        {
            if (sporeCooldown > 0f) sporeCooldown -= dt;
            if (airSpit >= 0f)
            {   // spitting on the wing: the pod leaves at releaseAt of the air wind-up
                airSpit += dt;
                float p = airSpit / Mathf.Max(0.05f, def.spores.airWindup);
                if (!sporeFired && p >= def.spores.releaseAt)
                {
                    sporeFired = true;
                    if (sporeTarget != null && sporeTarget.mainBody == body && sporeTarget.loaded) FireSpore(sporeTarget);
                }
                if (p >= 1f || !airborne) { airSpit = -1f; sporeTarget = null; sporeFired = false; }
                return;
            }
            sporeTick -= dt;
            if (sporeCooldown > 0f || sporeTick > 0f || InAction) return;
            sporeTick = 0.5f;
            var S = def.spores;
            Vector3d me = WorldPos;
            Vessel best = null; double bd = S.range;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v.mainBody != body || v.vesselType == VesselType.Debris || v.vesselType == VesselType.Flag || v.vesselType == VesselType.SpaceObject) continue;
                if (S.ignoreLanded && v.LandedOrSplashed) continue;
                if (v.srfSpeed > S.maxTargetSpeed) continue;
                if (v.heightFromTerrain > S.maxTargetHeight || (v.heightFromTerrain < 0 && v.altitude - groundAlt > S.maxTargetHeight)) continue;
                double d = (v.GetWorldPos3D() - me).magnitude;
                if (d < S.minRange || d > bd) continue;
                bd = d; best = v;
            }
            if (best == null) return;
            sporeCooldown = S.cooldown * Rand(0.8f, 1.25f);
            targetHeading = Geo.Bearing(body, lat, lon, best.latitude, best.longitude);
            if (S.windup > 0f && !airborne)
            {   // play the launch animation (throwAnim): the sac swells and convulses, the pod leaves at releaseAt
                sporeTarget = best; sporeFired = false;
                Enter(CreatureState.Throw, S.windup);
                return;
            }
            if (audio != null) audio.OnState(CreatureState.Throw);
            if (airborne && S.airWindup > 0f) { sporeTarget = best; sporeFired = false; airSpit = 0f; return; }
            FireSpore(best);
        }

        Vessel sporeTarget; bool sporeFired;

        /// <summary>Called from UpdateThrow while a spore launch is winding up. Returns false if this throw is not a spore launch.</summary>
        bool UpdateSporeThrow(float p)
        {
            if (sporeTarget == null) return false;
            targetSpeed = 0f;
            if (sporeTarget.mainBody == body) targetHeading = Geo.Bearing(body, lat, lon, sporeTarget.latitude, sporeTarget.longitude);
            if (!sporeFired && p >= def.spores.releaseAt)
            {
                sporeFired = true;
                if (sporeTarget.mainBody == body && sporeTarget.loaded) FireSpore(sporeTarget);
            }
            return true;
        }

        void EndSporeThrow() { sporeTarget = null; sporeFired = false; }

        void FireSpore(Vessel best)
        {
            var S = def.spores;
            Vector3d me = WorldPos;
            if (!muzzleLooked) { muzzleLooked = true; if (!string.IsNullOrEmpty(S.muzzle)) sporeMuzzle = FindChildRecursive(S.muzzle); }
            Vector3d from = sporeMuzzle != null ? (Vector3d)sporeMuzzle.position : me + (Vector3d)(transform.up * Mathf.Max(1.5f, def.size * 0.8f));
            Vector3d aimAt = best.CoMD + (Vector3d)(UnityEngine.Random.insideUnitSphere * S.spread);
            Vector3 v0;
            if (!Boulder.Solve(body, from, aimAt, (Vector3d)best.srf_velocity * S.lead, S.launchSpeed, out v0)) return;
            SporePod.Launch(body, from, v0, S, def.displayName);
            if (best == FlightGlobals.ActiveVessel && sporeWarnings < 3)
            {
                sporeWarnings++;
                ScreenMessages.PostScreenMessage(string.Format("<color=#C8E070>Spore launch! A {0} is firing at you, bearing {1:F0}°</color>",
                    def.displayName, Geo.Bearing(body, best.latitude, best.longitude, lat, lon)), 4f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        Quaternion CorpseRotation(Quaternion rot)
        {
            if (health == null || !health.Dead) return rot;
            return rot * Quaternion.Euler(0f, 0f, health.CorpseRoll);
        }
    }
}
