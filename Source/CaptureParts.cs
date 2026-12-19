using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Tranquilizer Dart Packs (part xeno_dartpack): a stackable cargo item, 12 darts each, that reloads the
    /// Tranquilizer Launcher and the EVA dart pistol. Searched for in the KSP 1.12 inventories.
    /// </summary>
    public static class XenoDartPacks
    {
        public const string PartName = "xenoDartPack";
        public const int DartsPerPack = 12;

        /// <summary>Takes one pack from the vessel's inventories (an EVA kerbal's own inventory first). False if none.</summary>
        public static bool Take(Vessel v, out string where)
        {
            where = "";
            if (v == null) return false;
            foreach (Part p in v.parts)
            {
                foreach (var inv in p.FindModulesImplementing<ModuleInventoryPart>())
                {
                    if (inv == null || inv.TotalAmountOfPartStored(PartName) <= 0) continue;
                    // playSound: false. With true, stock EffectList.PlayRandomEffect threw here: the pack was used up and no darts were added.
                    inv.RemoveNPartsFromInventory(PartName, 1, false);
                    where = v.isEVA ? "own inventory" : p.partInfo.title;
                    return true;
                }
            }
            return false;
        }

        public static int Count(Vessel v)
        {
            int n = 0;
            if (v == null) return 0;
            foreach (Part p in v.parts) foreach (var inv in p.FindModulesImplementing<ModuleInventoryPart>()) if (inv != null) n += inv.TotalAmountOfPartStored(PartName);
            return n;
        }
    }

    // =====================================================================================================
    /// <summary>
    /// Creature side of the capture kit: sedation (tranquilizer darts) and lures (bait).
    /// A sedated animal lies down asleep for a while and can be captured from up to 150 m without slipping away;
    /// flyers glide down and land first. Dangerous species must be sedated before anyone can handle them.
    /// Lured animals walk to the bait, feed, and wander off when it is gone.
    /// </summary>
    public partial class CreatureController
    {
        public float sedatedTimer;              // > 0: asleep under sedation
        public float entangledTimer;            // > 0: caught in a net
        float sedDose, sedDoseDecay, lureTimer;
        double lureLat, lureLon;
        GameObject netShroud;
        public bool Sedated { get { return sedatedTimer > 0f; } }
        public bool Entangled { get { return entangledTimer > 0f; } }
        /// <summary>Held still by a dart or a net: can be captured from range and loaded by a grapple.</summary>
        public bool Subdued { get { return Sedated || Entangled; } }
        public const float MaxNetSize = 4.5f;

        /// <summary>A net hits. Flyers are brought down; anything up to MaxNetSize is held for a while.</summary>
        public string Net(Vessel shooter, float seconds)
        {
            if (ZooDead) return null;
            string name = XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(def) ? def.displayName : "lifeform";
            if (def.size > MaxNetSize)
            {
                if (Dangerous && shooter != null) Provoke(shooter, 15f); else Startle(heading + 180.0);
                return "The net is far too small for the " + name + ". It shrugs it off.";
            }
            entangledTimer = seconds;
            if (airborne) { glideTimer = Mathf.Min(glideTimer, 0f); vSpeed = Mathf.Min(vSpeed, -4f); }
            if (def.habitat == Habitat.Air) { cruiseHeight = Mathf.Max(0.5f, def.size * 0.5f); cruiseTimer = seconds + 5f; }
            if (netShroud == null)
            {
                netShroud = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(netShroud.GetComponent<Collider>());
                netShroud.name = "xeno_net";
                netShroud.GetComponent<Renderer>().sharedMaterial = ZooMat.Glass(new Color(0.12f, 0.1f, 0.08f, 0.55f));
                netShroud.transform.SetParent(transform, false);
                netShroud.transform.localPosition = Vector3.up * def.size * 0.3f;
                netShroud.transform.localScale = new Vector3(def.size * 0.7f, def.size * 0.55f, def.size * 1.0f);
            }
            return string.Format("The net wraps the {0}! Held for about {1:F0} s.", name, seconds);
        }

        /// <summary>Darts needed to put this animal under: bigger animals need more.</summary>
        public int DosesNeeded { get { return Mathf.Max(1, Mathf.CeilToInt(def.size / 3f)); } }

        /// <summary>A dart hits. Returns a message for the shooter.</summary>
        public string Dart(Vessel shooter, float potency)
        {
            if (ZooDead) return null;
            sedDose += potency; sedDoseDecay = 25f;
            string name = XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(def) ? def.displayName : "lifeform";
            if (sedDose + 1e-3f >= DosesNeeded)
            {
                float t = Mathf.Clamp(90f / Mathf.Sqrt(Mathf.Max(0.3f, def.size)), 30f, 120f);
                sedatedTimer = t; sedDose = 0f;
                if (airborne && IsFlyer) { glideTimer = 0f; }
                return string.Format("The {0} staggers and lies down. Sedated for about {1:F0} s.", name, t);
            }
            // under-dosed: it bolts, or turns on the shooter
            if (Dangerous && shooter != null) { Provoke(shooter, 20f); return string.Format("The dart only angers the {0}! ({1:0.#}/{2} doses)", name, sedDose, DosesNeeded); }
            Startle(shooter != null ? Geo.Bearing(body, shooter.latitude, shooter.longitude, lat, lon) : heading + 180.0);
            return string.Format("The {0} flinches and runs. ({1:0.#}/{2} doses)", name, sedDose, DosesNeeded);
        }

        public bool Dangerous { get { return ZooDefs.Dangerous(def); } }

        /// <summary>Walk to (la, lo) and feed there for `seconds`.</summary>
        public bool Lure(double la, double lo, float seconds)
        {
            if (Sedated || Ridden || zooPen != null || lair != null || caravan != null || def.sessile || ZooDead) return false;
            lureLat = la; lureLon = lo; lureTimer = seconds;
            if (state == CreatureState.Sleep) Enter(CreatureState.Idle);
            return true;
        }

        /// <returns>true when sedation or a lure took this frame's thinking</returns>
        bool ThinkCapture(float dt)
        {
            if (sedDoseDecay > 0f) { sedDoseDecay -= dt; if (sedDoseDecay <= 0f) sedDose = 0f; }
            if (sedatedTimer > 0f)
            {
                sedatedTimer -= dt;
                if (airborne) { glideTimer = Mathf.Min(glideTimer, 0f); return false; }   // glides down and lands, then sleeps
                targetSpeed = 0f; speed = Mathf.MoveTowards(speed, 0f, 4f * dt);
                if (state != CreatureState.Sleep && state != CreatureState.Landing) Enter(CreatureState.Sleep);
                stateTimer = 9999f;
                if (sedatedTimer <= 0f) { Enter(CreatureState.Alert); stateTimer = Rand(2f, 4f); }   // wakes groggy
                return true;
            }
            if (entangledTimer > 0f)
            {
                entangledTimer -= dt;
                if (entangledTimer <= 0f)
                {
                    if (netShroud != null) { Destroy(netShroud); netShroud = null; }
                    Startle(heading + 180.0);                                     // tears free and runs
                    return false;
                }
                if (airborne) { glideTimer = Mathf.Min(glideTimer, 0f); return false; }
                targetSpeed = 0f; speed = Mathf.MoveTowards(speed, 0f, 6f * dt);
                if (state == CreatureState.Sleep) Enter(CreatureState.Alert);
                state = CreatureState.Alert;
                targetHeading = heading + Math.Sin(Time.time * 5.0 + GetInstanceID()) * 25.0;   // thrashing
                return true;
            }
            if (lureTimer > 0f && !airborne)
            {
                lureTimer -= dt;
                if (WalkTo(lureLat, lureLon, def.speed, 1.0 + def.size * 0.4)) { targetSpeed = 0f; state = CreatureState.Idle; }
                return true;
            }
            return false;
        }
    }

    // =====================================================================================================
    /// <summary>
    /// Tranquilizer launcher: a radial pan/tilt turret that fires sedative darts at the nearest awake animal within
    /// range and line of sight. Bigger animals need several darts within half a minute (CreatureController.Dart).
    /// Darts are restocked on recovery (or by an EVA kerbal with "Reload Darts" from the vessel's stores).
    /// </summary>
    /// <summary>Shared pan/tilt turret aiming (tracking-camera convention: pan about the mount normal, tilt about X).</summary>
    public abstract class XenoTurretModule : PartModule
    {
        [KSPField] public float slewRate = 90f;
        [KSPField] public float minTilt = -20f, maxTilt = 100f;
        [KSPField] public string panTransform = "pan", tiltTransform = "tilt", muzzleTransform = "muzzle";
        protected Transform pan, tilt, muzzle;
        protected Quaternion panRest, tiltRest;

        protected void FindTurret()
        {
            pan = part.FindModelTransform(panTransform); tilt = part.FindModelTransform(tiltTransform); muzzle = part.FindModelTransform(muzzleTransform);
            if (pan != null) panRest = pan.localRotation;
            if (tilt != null) tiltRest = tilt.localRotation;
        }

        protected Vector3 Eye { get { return muzzle != null ? muzzle.position : part.transform.position; } }

        protected static bool Targetable(CreatureController c)
        {
            return c != null && c.zooPen == null && c.lair == null && !c.Ridden && !c.ZooDead && c.state != CreatureState.Underground;
        }

        /// <summary>Nearest creature in range and in sight that passes `ok`.</summary>
        protected CreatureController PickTarget(float range, Func<CreatureController, bool> ok)
        {
            var sp = XenoSpawner.Instance; if (sp == null) return null;
            Vector3 eye = Eye; CreatureController best = null; float bd = range;
            foreach (var c in sp.Creatures)
            {
                if (!Targetable(c) || !ok(c)) continue;
                Vector3 d = c.transform.position + c.transform.up * c.def.size * 0.3f - eye;
                float dist = d.magnitude;
                if (dist > bd || dist < 0.5f) continue;
                RaycastHit hit;
                if (Geo.RaycastScenery(eye, d / dist, out hit, dist - Mathf.Max(1f, c.def.size * 0.5f))) continue;
                bd = dist; best = c;
            }
            return best;
        }

        protected void Aim(Vector3 worldTarget, bool rest = false)
        {
            if (pan == null || tilt == null) return;
            float step = slewRate * Time.deltaTime;
            Quaternion panGoal = panRest, tiltGoal = tiltRest;
            if (!rest)
            {
                Vector3 d = pan.parent.InverseTransformDirection(worldTarget - pan.position);
                Vector3 dr = Quaternion.Inverse(panRest) * d;
                float p = Mathf.Atan2(-dr.x, dr.y) * Mathf.Rad2Deg;
                panGoal = panRest * Quaternion.AngleAxis(p, Vector3.forward);
                Quaternion panNow = pan.localRotation;
                pan.localRotation = panGoal;
                Vector3 dt = Quaternion.Inverse(tiltRest) * tilt.parent.InverseTransformDirection(worldTarget - tilt.position);
                pan.localRotation = panNow;
                float t = Mathf.Clamp(Mathf.Atan2(dt.z, dt.y) * Mathf.Rad2Deg, minTilt, maxTilt);
                tiltGoal = tiltRest * Quaternion.AngleAxis(t, Vector3.right);
            }
            pan.localRotation = Quaternion.RotateTowards(pan.localRotation, panGoal, step);
            tilt.localRotation = Quaternion.RotateTowards(tilt.localRotation, tiltGoal, step);
        }
    }

    public class ModuleXenoTranq : XenoTurretModule
    {
        [KSPField] public float range = 150f;
        [KSPField] public float potency = 1f;
        [KSPField] public float reloadTime = 4f;
        [KSPField] public float dartSpeed = 70f;
        [KSPField] public float ecPerShot = 2f;
        [KSPField] public int maxDarts = 12;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Darts")]
        public int darts = 12;
        [KSPField(isPersistant = true, guiActive = true, guiName = "Auto-fire"), UI_Toggle(disabledText = "Off", enabledText = "On")]
        public bool autoFire = false;
        [KSPField(guiActive = true, guiName = "Target")]
        public string status = "none";

        CreatureController target;
        float cooldown, scanTimer;
        readonly List<Dart> flying = new List<Dart>();

        class Dart { public GameObject go; public CreatureController target; public Vector3 pos; public float life; }

        public override string GetInfo()
        {
            return string.Format("Fires sedative darts at wildlife.\n<b>Range:</b> {0:F0} m\n<b>Darts:</b> {1}\n<b>Reload:</b> {2:F0} s\nLarger animals need one dart per 3 m of body length.", range, maxDarts, reloadTime);
        }

        public override void OnStart(StartState state)
        {
            FindTurret();
            if (state == StartState.Editor) darts = maxDarts;
        }

        CreatureController Pick(Vector3 eye) { return PickTarget(range, c => !c.Sedated); }

        [KSPEvent(guiActive = true, guiName = "Fire Dart")]
        public void FireDart()
        {
            Vector3 eye = muzzle != null ? muzzle.position : part.transform.position;
            if (target == null) target = Pick(eye);
            if (target == null) { ScreenMessages.PostScreenMessage("Nothing to dart within " + range.ToString("F0") + " m.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            if (darts <= 0) { ScreenMessages.PostScreenMessage("Out of darts.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            if (cooldown > 0f) return;
            if (!PartUtil.DrawEC(part, ecPerShot, 1.0)) { ScreenMessages.PostScreenMessage("Not enough power to fire.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            darts--; cooldown = reloadTime;
            var g = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(g.GetComponent<Collider>());
            g.transform.localScale = new Vector3(0.04f, 0.09f, 0.04f);
            g.GetComponent<Renderer>().sharedMaterial = ZooMat.Glow(new Color(1f, 0.55f, 0.15f));
            g.transform.position = eye;
            flying.Add(new Dart { go = g, target = target, pos = eye, life = range / dartSpeed + 1f });
        }

        [KSPAction("Fire Dart")] public void FireAction(KSPActionParam p) { FireDart(); }

        /// <summary>A kerbal on EVA reloads the magazine from a Tranquilizer Dart Pack in their own inventory.</summary>
        [KSPEvent(guiActive = false, guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 4f, guiName = "Reload Darts")]
        public void ReloadDarts()
        {
            if (darts >= maxDarts) { ScreenMessages.PostScreenMessage("The magazine is already full.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            Vessel kerbal = FlightGlobals.ActiveVessel;
            string where;
            if (!XenoDartPacks.Take(kerbal != null && kerbal.isEVA ? kerbal : vessel, out where))
            {
                ScreenMessages.PostScreenMessage("No Tranquilizer Dart Pack to reload from. Carry one in an EVA inventory or a cargo container.", 4f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }
            darts = Mathf.Min(maxDarts, darts + XenoDartPacks.DartsPerPack);
            ScreenMessages.PostScreenMessage("Dart magazine reloaded from a dart pack (" + where + ").", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>Reload from a dart pack stowed anywhere on this vessel (a rover's cargo bay, a container).</summary>
        [KSPEvent(guiActive = true, guiName = "Reload Darts from Cargo")]
        public void ReloadFromCargo()
        {
            if (darts >= maxDarts) { ScreenMessages.PostScreenMessage("The magazine is already full.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            string where;
            if (!XenoDartPacks.Take(vessel, out where)) { ScreenMessages.PostScreenMessage("No Tranquilizer Dart Pack aboard.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            darts = Mathf.Min(maxDarts, darts + XenoDartPacks.DartsPerPack);
            ScreenMessages.PostScreenMessage("Dart magazine reloaded from a dart pack (" + where + ").", 3f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.loaded) return;
            float dt = Time.deltaTime;
            if (cooldown > 0f) cooldown -= dt;
            Vector3 eye = muzzle != null ? muzzle.position : part.transform.position;
            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.5f;
                if (target == null || target.Sedated || target.ZooDead || (target.transform.position - eye).magnitude > range * 1.1f) target = Pick(eye);
                bool known = target != null && XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(target.def);
                status = target == null ? "none" : string.Format("{0}, {1:F0} m, {2} dose{3}", known ? target.def.displayName : "lifeform",
                    (target.transform.position - eye).magnitude, target.DosesNeeded, target.DosesNeeded > 1 ? "s" : "");
                if (autoFire && target != null && cooldown <= 0f && darts > 0) FireDart();
            }
            if (target != null) Aim(target.transform.position + target.transform.up * target.def.size * 0.3f); else Aim(Vector3.zero, true);
            // darts in flight (homing: the turret is good, not perfect, so a few miss at long range)
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var d = flying[i];
                d.life -= dt;
                if (d.go == null || d.target == null || d.life <= 0f) { if (d.go != null) Destroy(d.go); flying.RemoveAt(i); continue; }
                Vector3 aim = d.target.transform.position + d.target.transform.up * d.target.def.size * 0.3f;
                Vector3 step = aim - d.pos;
                float len = step.magnitude, move = dartSpeed * dt;
                if (len <= move + d.target.def.size * 0.3f)
                {
                    float dist = (aim - eye).magnitude;
                    bool hit = UnityEngine.Random.value < Mathf.Lerp(0.98f, 0.7f, dist / Mathf.Max(1f, range));
                    string msg = hit ? d.target.Dart(vessel, potency) : "The dart misses.";
                    if (msg != null) ScreenMessages.PostScreenMessage("<color=#FFD080>" + msg + "</color>", 4f, ScreenMessageStyle.UPPER_CENTER);
                    Destroy(d.go); flying.RemoveAt(i); continue;
                }
                d.pos += step / len * move;
                d.go.transform.position = d.pos;
                d.go.transform.up = step / len;
            }
        }

        public void OnDestroy() { foreach (var d in flying) if (d.go != null) Destroy(d.go); flying.Clear(); }

    }

    // =====================================================================================================
    /// <summary>
    /// Bait dispenser: drops a measure of bait next to the vessel. Animals within range whose diet matches the bait
    /// walk over and feed until it is gone, which brings shy species into capture (or camera) range.
    /// </summary>
    public class ModuleXenoBait : PartModule
    {
        public enum BaitKind { Forage, Meat, Nectar }
        [KSPField] public float range = 400f;
        [KSPField] public float duration = 120f;
        [KSPField] public int maxMeasures = 8;
        [KSPField] public string hopperLid = "lid";

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Bait left")]
        public int measures = 8;
        [KSPField(isPersistant = true)] public int kind;
        [KSPField(guiActive = true, guiName = "Bait")] public string kindName = "Forage";
        [KSPField(guiActive = true, guiName = "Status")] public string status = "ready";

        float active, pulse;
        double baitLat, baitLon;
        GameObject pile;
        Transform lid; Quaternion lidRest;

        public override string GetInfo()
        {
            return string.Format("Drops bait that draws wildlife in.\n<b>Range:</b> {0:F0} m\n<b>Lasts:</b> {1:F0} s per measure\n<b>Measures:</b> {2}\nForage for grazers, meat for predators, nectar for flyers.", range, duration, maxMeasures);
        }

        public override void OnStart(StartState state)
        {
            if (state == StartState.Editor) measures = maxMeasures;
            kindName = ((BaitKind)kind).ToString();
            lid = part.FindModelTransform(hopperLid);
            if (lid != null) lidRest = lid.localRotation;
        }

        [KSPEvent(guiActive = true, guiActiveEditor = true, guiName = "Cycle Bait Type")]
        public void CycleBait() { kind = (kind + 1) % 3; kindName = ((BaitKind)kind).ToString(); }

        [KSPEvent(guiActive = true, guiName = "Drop Bait")]
        public void DropBait()
        {
            if (measures <= 0) { ScreenMessages.PostScreenMessage("The hopper is empty.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            if (!(vessel.Landed || vessel.Splashed)) { ScreenMessages.PostScreenMessage("Land first: the bait has to reach the ground.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            measures--; active = duration; pulse = 0f;
            Vector3 fwd = Vector3.ProjectOnPlane(part.transform.forward, vessel.upAxis).normalized;
            Vector3 spot = part.transform.position + fwd * 3f;
            baitLat = vessel.mainBody.GetLatitude(spot); baitLon = vessel.mainBody.GetLongitude(spot);
            if (pile != null) Destroy(pile);
            pile = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(pile.GetComponent<Collider>());
            pile.transform.localScale = new Vector3(0.9f, 0.3f, 0.9f);
            Color c = kind == 0 ? new Color(0.45f, 0.55f, 0.2f) : kind == 1 ? new Color(0.55f, 0.15f, 0.12f) : new Color(0.95f, 0.75f, 0.2f);
            pile.GetComponent<Renderer>().sharedMaterial = ZooMat.Solid(c);
            double g = Geo.Terrain(vessel.mainBody, baitLat, baitLon); Vector3 n;
            g = Geo.GroundAltitude(vessel.mainBody, baitLat, baitLon, g, out n);
            pile.transform.position = vessel.mainBody.GetWorldSurfacePosition(baitLat, baitLon, Math.Max(g, vessel.mainBody.ocean ? 0 : g));
            pile.transform.SetParent(vessel.mainBody.pqsController != null ? vessel.mainBody.pqsController.transform : vessel.mainBody.transform, true);
            ScreenMessages.PostScreenMessage(kindName + " bait dropped. Wait quietly...", 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        [KSPAction("Drop Bait")] public void DropAction(KSPActionParam p) { DropBait(); }

        [KSPEvent(guiActive = false, guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 4f, guiName = "Refill Hopper")]
        public void Refill() { measures = maxMeasures; ScreenMessages.PostScreenMessage("Hopper refilled.", 3f, ScreenMessageStyle.UPPER_CENTER); }

        public static bool Likes(LifeformDef d, int kind)
        {
            bool predator = ZooDefs.IsPredator(d) || d.attack != null && !d.attack.onlyWhenProvoked;
            switch (kind)
            {
                case 1: return predator;
                case 2: return !predator && ZooDefs.Flying(d);
                default: return !predator && !ZooDefs.Aquatic(d);
            }
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null) return;
            if (lid != null) lid.localRotation = Quaternion.RotateTowards(lid.localRotation, active > duration - 2f ? lidRest * Quaternion.AngleAxis(-70f, Vector3.right) : lidRest, 140f * Time.deltaTime);
            if (active <= 0f) { status = measures > 0 ? "ready" : "empty"; if (pile != null) { Destroy(pile); pile = null; } return; }
            active -= Time.deltaTime; pulse -= Time.deltaTime;
            status = string.Format("baited ({0:F0} s left)", active);
            if (pile != null) pile.transform.localScale = new Vector3(0.9f, 0.3f, 0.9f) * Mathf.Clamp01(active / duration * 1.5f + 0.2f);
            if (pulse > 0f) return;
            pulse = 4f;
            var sp = XenoSpawner.Instance; if (sp == null) return;
            Vector3d at = vessel.mainBody.GetWorldSurfacePosition(baitLat, baitLon, vessel.altitude);
            int drawn = 0;
            foreach (var c in sp.Creatures)
            {
                if (c == null || !Likes(c.def, kind) || (c.WorldPos - at).magnitude > range) continue;
                double la = baitLat, lo = baitLon;
                Geo.Offset(vessel.mainBody, ref la, ref lo, UnityEngine.Random.Range(-2f, 2f), UnityEngine.Random.Range(-2f, 2f));
                if (c.Lure(la, lo, active)) drawn++;
            }
            if (drawn > 0) status = string.Format("{0} drawn in ({1:F0} s left)", drawn, active);
        }

        public void OnDestroy() { if (pile != null) Destroy(pile); }
    }
}
