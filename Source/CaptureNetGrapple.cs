using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    // =====================================================================================================
    /// <summary>
    /// Net launcher: a radial turret that throws a weighted net. It brings flyers down out of the air and holds
    /// anything up to 4.5 m for half a minute (CreatureController.Net). Nets are slow and lob in an arc, so it works
    /// best inside 60 m. Netted animals can be captured from range or loaded by a Specimen Grapple.
    /// </summary>
    public class ModuleXenoNet : XenoTurretModule
    {
        [KSPField] public float range = 80f;
        [KSPField] public float holdTime = 35f;
        [KSPField] public float reloadTime = 6f;
        [KSPField] public float netSpeed = 32f;
        [KSPField] public float ecPerShot = 3f;
        [KSPField] public int maxNets = 6;

        [KSPField(isPersistant = true, guiActive = true, guiActiveEditor = true, guiName = "Nets")]
        public int nets = 6;
        [KSPField(guiActive = true, guiName = "Target")]
        public string status = "none";

        CreatureController target;
        float cooldown, scanTimer;
        class Shot { public GameObject go; public CreatureController target; public Vector3 pos, vel; public float life; }
        readonly List<Shot> flying = new List<Shot>();

        public override string GetInfo()
        {
            return string.Format("Throws a weighted capture net.\n<b>Range:</b> {0:F0} m\n<b>Nets:</b> {1}\n<b>Holds:</b> animals up to {2:F1} m for {3:F0} s\nBrings flyers down.", range, maxNets, CreatureController.MaxNetSize, holdTime);
        }

        public override void OnStart(StartState state) { FindTurret(); if (state == StartState.Editor) nets = maxNets; }

        CreatureController Pick()
        {
            // flyers first (that is what a net is for), then anything small enough that is not already held
            var c = PickTarget(range, x => !x.Subdued && x.airborne && x.def.size <= CreatureController.MaxNetSize);
            return c ?? PickTarget(range, x => !x.Subdued && x.def.size <= CreatureController.MaxNetSize && !PartUtil.Underwater(x));
        }

        [KSPEvent(guiActive = true, guiName = "Fire Net")]
        public void FireNet()
        {
            if (target == null) target = Pick();
            if (target == null) { ScreenMessages.PostScreenMessage("Nothing to net within " + range.ToString("F0") + " m.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            if (nets <= 0) { ScreenMessages.PostScreenMessage("Out of nets.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            if (cooldown > 0f) return;
            if (!PartUtil.DrawEC(part, ecPerShot, 1.0)) { ScreenMessages.PostScreenMessage("Not enough power to fire.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            nets--; cooldown = reloadTime;
            var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(g.GetComponent<Collider>());
            g.name = "xeno_net_shot";
            g.transform.localScale = new Vector3(0.8f, 0.15f, 0.8f);
            g.GetComponent<Renderer>().sharedMaterial = ZooMat.Glass(new Color(0.12f, 0.1f, 0.08f, 0.6f));
            Vector3 eye = Eye;
            g.transform.position = eye;
            Vector3 to = target.transform.position - eye;
            Vector3 up = (Vector3)FlightGlobals.getUpAxis(eye);
            Vector3 vel = to.normalized * netSpeed + up * Mathf.Min(12f, to.magnitude * 0.12f);   // a lob
            flying.Add(new Shot { go = g, target = target, pos = eye, vel = vel, life = range / netSpeed * 2f + 1f });
        }

        [KSPAction("Fire Net")] public void FireAction(KSPActionParam p) { FireNet(); }

        [KSPEvent(guiActive = false, guiActiveUnfocused = true, externalToEVAOnly = true, unfocusedRange = 4f, guiName = "Repack Nets")]
        public void Repack() { nets = maxNets; ScreenMessages.PostScreenMessage("Nets repacked.", 3f, ScreenMessageStyle.UPPER_CENTER); }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.loaded) return;
            float dt = Time.deltaTime;
            if (cooldown > 0f) cooldown -= dt;
            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.5f;
                if (target == null || target.Subdued || target.ZooDead || (target.transform.position - Eye).magnitude > range * 1.1f) target = Pick();
                bool known = target != null && XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(target.def);
                status = target == null ? "none" : string.Format("{0}, {1:F0} m{2}", known ? target.def.displayName : "lifeform", (target.transform.position - Eye).magnitude, target.airborne ? ", flying" : "");
            }
            if (target != null) Aim(target.transform.position); else Aim(Vector3.zero, true);
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var s = flying[i];
                s.life -= dt;
                if (s.go == null || s.target == null || s.life <= 0f) { if (s.go != null) Destroy(s.go); flying.RemoveAt(i); continue; }
                // gravity, plus a gentle pull toward the target (the net's guide weights)
                Vector3 aim = s.target.transform.position + s.target.transform.up * s.target.def.size * 0.3f;
                Vector3 g = (Vector3)FlightGlobals.getGeeForceAtPosition(s.pos);
                Vector3 want = (aim - s.pos).normalized * netSpeed;
                s.vel = Vector3.MoveTowards(s.vel + g * dt, want, 18f * dt);
                Vector3 step = s.vel * dt;
                s.go.transform.localScale = new Vector3(0.8f, 0.15f, 0.8f) * (1f + Mathf.Min(1.5f, (s.pos - Eye).magnitude * 0.03f));
                if ((aim - s.pos).magnitude <= step.magnitude + Mathf.Max(1.2f, s.target.def.size * 0.6f))
                {
                    float dist = (aim - Eye).magnitude;
                    bool hit = UnityEngine.Random.value < Mathf.Lerp(0.95f, 0.55f, dist / Mathf.Max(1f, range));
                    string msg = hit ? s.target.Net(vessel, holdTime) : "The net falls short.";
                    if (msg != null) ScreenMessages.PostScreenMessage("<color=#FFD080>" + msg + "</color>", 4f, ScreenMessageStyle.UPPER_CENTER);
                    Destroy(s.go); flying.RemoveAt(i); continue;
                }
                s.pos += step;
                s.go.transform.position = s.pos;
                s.go.transform.Rotate(0f, 400f * dt, 0f, Space.Self);
            }
        }

        public void OnDestroy() { foreach (var s in flying) if (s.go != null) Destroy(s.go); flying.Clear(); }
    }

    // =====================================================================================================
    /// <summary>
    /// Specimen Grapple: a telescoping arm with a soft claw. It picks up a subdued animal (sedated or netted), or a
    /// small harmless one, within reach and loads it straight into a containment unit on the same vessel. No EVA needed:
    /// rovers and VTOLs can collect alone.
    /// </summary>
    public class ModuleXenoGrapple : PartModule
    {
        [KSPField] public float reach = 25f;
        [KSPField] public float maxSize = 6f;
        [KSPField] public float ecPerLoad = 10f;
        [KSPField] public string boomTransform = "boom", clawTransform = "claw";

        [KSPField(guiActive = true, guiName = "Grapple")]
        public string status = "idle";

        Transform boom, claw; Vector3 boomRest; Quaternion clawRest;
        [KSPField] public float boomTravel = 0.9f;        // metres the telescoping inner boom slides out
        float anim;   // 0..1 extension
        float scanTimer;
        CreatureController candidate;

        public override string GetInfo()
        {
            return string.Format("Loads animals into containment without EVA.\n<b>Reach:</b> {0:F0} m\n<b>Largest:</b> {1:F1} m\nNeeds the animal sedated or netted, unless it is small and harmless.", reach, maxSize);
        }

        public override void OnStart(StartState state)
        {
            boom = part.FindModelTransform(boomTransform); claw = part.FindModelTransform(clawTransform);
            if (boom != null) boomRest = boom.localPosition;
            if (claw != null) clawRest = claw.localRotation;
        }

        bool Grabbable(CreatureController c)
        {
            if (c == null || c.zooPen != null || c.lair != null || c.Ridden || c.ZooDead || c.state == CreatureState.Underground || c.def.size > maxSize) return false;
            return c.Subdued || (!c.Dangerous && c.def.size <= 1.0f);
        }

        CreatureController Find()
        {
            var sp = XenoSpawner.Instance; if (sp == null) return null;
            Vector3 p = part.transform.position; CreatureController best = null; float bd = reach;
            foreach (var c in sp.Creatures)
            {
                if (!Grabbable(c)) continue;
                float d = (c.transform.position - p).magnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        [KSPEvent(guiActive = true, guiName = "Load Specimen", active = false)]
        public void LoadSpecimen()
        {
            var c = Find();
            if (c == null) { ScreenMessages.PostScreenMessage("Nothing the grapple can lift within " + reach + " m.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            var boxes = vessel.FindPartModulesImplementing<ModuleXenoContainment>();
            var box = boxes.FirstOrDefault(b => b.WhyNot(c.def) == null);
            if (box == null)
            {
                string why = boxes.Count == 0 ? "There is no containment unit on this vessel." : boxes[0].WhyNot(c.def);
                ScreenMessages.PostScreenMessage(why, 4f, ScreenMessageStyle.UPPER_CENTER); return;
            }
            if (!PartUtil.DrawEC(part, ecPerLoad, 1.0)) { ScreenMessages.PostScreenMessage("Not enough power for the grapple.", 3f, ScreenMessageStyle.UPPER_CENTER); return; }
            anim = 1f;
            string biomeDisplay = ScienceUtil.GetBiomedisplayName(c.body, c.biome);
            if (XenoScenario.Instance != null) XenoScenario.Instance.RecordObservation(c.def, vessel.vesselName + " (grapple)", biomeDisplay, vessel.GetVesselCrew());
            box.Store(c, vessel.vesselName);
            if (XenoScenario.Instance != null) XenoScenario.Instance.RecordCapture(c.def, vessel.vesselName);
            var sp = XenoSpawner.Instance; if (sp != null) sp.Creatures.Remove(c);
            c.removal = XenoRemoval.Captured;
            Destroy(c.gameObject);
            ScreenMessages.PostScreenMessage("<color=#7CFC9A>The grapple lifts the " + c.def.displayName + " into the " + box.part.partInfo.title + ".</color>", 4f, ScreenMessageStyle.UPPER_CENTER);
        }

        [KSPAction("Load Specimen")] public void LoadAction(KSPActionParam p) { LoadSpecimen(); }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null) return;
            if (anim > 0f)
            {   // reach out and back over two seconds
                anim = Mathf.Max(0f, anim - Time.deltaTime * 0.5f);
                float e = Mathf.Sin(anim * Mathf.PI);
                if (boom != null) boom.localPosition = boomRest + Vector3.forward * (boomTravel * e);   // out from the hull (Blender +Y)
                if (claw != null) claw.localRotation = clawRest * Quaternion.AngleAxis(-35f * e, Vector3.right);
            }
            scanTimer -= Time.deltaTime;
            if (scanTimer > 0f) return;
            scanTimer = 0.5f;
            candidate = Find();
            Events["LoadSpecimen"].active = candidate != null;
            if (candidate != null)
            {
                bool known = XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(candidate.def);
                Events["LoadSpecimen"].guiName = "Load " + (known ? candidate.def.displayName : "Lifeform");
                status = string.Format("{0} in reach ({1:F0} m)", known ? candidate.def.displayName : "lifeform", (candidate.transform.position - part.transform.position).magnitude);
            }
            else status = "nothing in reach";
        }
    }
}
