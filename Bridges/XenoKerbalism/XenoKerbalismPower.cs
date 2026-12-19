// XenoKerbalismPower: Kerbalism resource-simulation support for the Xenobiology part modules.
//
// Added by GameData\Xenobiology\Patches\XenoKerbalismPower.cfg (only when Kerbalism is installed) to every part that has
// one of the four Xenobiology modules with a continuous ElectricCharge draw. It implements the three hooks Kerbalism finds
// by reflection on any PartModule (Kerbalism 3.x: ResourceSimulator.IsModuleKerbalismAware, ResourceUpdateDelegate,
// Background.BackgroundDelegate):
//
//   PlannerUpdate     editor: the draw appears in the planner's ElectricCharge budget, per part.
//   ResourceUpdate    loaded vessel, every physics frame: Kerbalism takes the ElectricCharge (rates in units/s, negative
//                     = consumed) and Xenobiology stops taking it itself (Xenobiology.KerbalismPowerGate),
//                     answering with the power state Kerbalism saw instead.
//   BackgroundUpdate  unloaded vessel: CO-Z units keep drawing power and starve their specimens when it runs out, exactly
//                     as when loaded; the analysis lab only makes progress while powered.
//
// Modules and what they draw:
//   ModuleXenoContainment  ecPerSpecimen x live specimens (cryo pods: nothing; freezing is a one-off draw)
//   ModuleXenoHydrophone   ecPerSecond while listening and submerged at least minDepth
//   ModuleXenoTracker      ecPerSecond while within maxHeight of the ground
//   ModuleXenoAnalysis     ecPerSecond while an analysis job is running with a scientist aboard
// One-off draws (cryo freeze, net and dart shots, grapple loads) stay with the mod: Kerbalism counts them like any other
// consumption, and the planner, which works in rates, has no place for them.
using System;
using System.Collections.Generic;
using UnityEngine;
using Xenobiology;

namespace XenoKerbalismPower
{
    public class XenoKerbalismPower : PartModule
    {
        private const string EC = "ElectricCharge";

        // Editor only: how many live specimens the planner assumes are in this CO-Z unit.
        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Planner: specimens")]
        [UI_FloatRange(minValue = 0f, maxValue = 4f, stepIncrement = 1f, scene = UI_Scene.Editor)]
        public float plannedSpecimens = -1f;

        // Editor only: whether the planner counts the xeno analysis lab as working.
        [KSPField(isPersistant = true, guiActive = false, guiActiveEditor = true, guiName = "Planner: xeno analysis")]
        [UI_Toggle(enabledText = "Working", disabledText = "Idle", scene = UI_Scene.Editor)]
        public bool plannedAnalysis = true;

        private bool found;
        private ModuleXenoContainment containment;
        private ModuleXenoHydrophone hydrophone;
        private ModuleXenoTracker tracker;
        private ModuleXenoAnalysis analysis;

        private void Find()
        {
            if (found && part != null) return;
            found = true;
            containment = part.FindModuleImplementing<ModuleXenoContainment>();
            hydrophone = part.FindModuleImplementing<ModuleXenoHydrophone>();
            tracker = part.FindModuleImplementing<ModuleXenoTracker>();
            analysis = part.FindModuleImplementing<ModuleXenoAnalysis>();
        }

        private bool PlansSpecimens => containment != null && !containment.cryo && containment.ecPerSpecimen > 0f;
        private bool PlansAnalysis => analysis != null && analysis.ecPerSecond > 0f;

        public override void OnStart(StartState state)
        {
            Find();
            BaseField specimens = Fields["plannedSpecimens"];
            BaseField lab = Fields["plannedAnalysis"];
            specimens.guiActiveEditor = PlansSpecimens;
            lab.guiActiveEditor = PlansAnalysis;
            if (PlansSpecimens)
            {
                // The CO-Z capacity is a volume: a 2.3 m creature takes about one unit, so "full" is about capacity specimens.
                float full = Mathf.Max(1f, Mathf.Floor(containment.capacity));
                UI_FloatRange range = specimens.uiControlEditor as UI_FloatRange;
                if (range != null) range.maxValue = full;
                if (plannedSpecimens < 0f || plannedSpecimens > full) plannedSpecimens = full;
            }
        }

        public override string GetInfo() => string.Empty;

        // ---- editor planner ----------------------------------------------------------------------------------------
        public string PlannerUpdate(List<KeyValuePair<string, double>> resourceChangeRequest, CelestialBody body, Dictionary<string, double> environment)
        {
            Find();
            string title = string.Empty;
            if (PlansSpecimens && plannedSpecimens > 0f)
                title = Add(resourceChangeRequest, containment.ecPerSpecimen * Mathf.Round(plannedSpecimens), title, "CO-Z life support");
            if (hydrophone != null && hydrophone.listening && (body == null || body.ocean))
                title = Add(resourceChangeRequest, hydrophone.ecPerSecond, title, "hydrophone");
            if (tracker != null)
                title = Add(resourceChangeRequest, tracker.ecPerSecond, title, "tracking camera");
            if (PlansAnalysis && plannedAnalysis)
                title = Add(resourceChangeRequest, analysis.ecPerSecond, title, "xeno analysis");
            return Title(title);
        }

        // ---- loaded vessel -----------------------------------------------------------------------------------------
        public string ResourceUpdate(Dictionary<string, double> availableResources, List<KeyValuePair<string, double>> resourceChangeRequest)
        {
            Find();
            double ec;
            bool powered = availableResources != null && availableResources.TryGetValue(EC, out ec) && ec > double.Epsilon;
            string title = string.Empty;
            if (containment != null)
            {
                double rate = containment.cryo ? 0.0 : containment.ecPerSpecimen * AliveCount(containment);
                title = Add(resourceChangeRequest, rate, title, "CO-Z life support");
                KerbalismPowerGate.Report(containment, powered || rate <= 0.0);
            }
            if (hydrophone != null)
            {
                double rate = HydrophoneListening(hydrophone) ? hydrophone.ecPerSecond : 0.0;
                title = Add(resourceChangeRequest, rate, title, "hydrophone");
                KerbalismPowerGate.Report(hydrophone, powered || rate <= 0.0);
            }
            if (tracker != null)
            {
                double rate = TrackerActive(tracker) ? tracker.ecPerSecond : 0.0;
                title = Add(resourceChangeRequest, rate, title, "tracking camera");
                KerbalismPowerGate.Report(tracker, powered || rate <= 0.0);
            }
            if (analysis != null)
            {
                double rate = analysis.running && !string.IsNullOrEmpty(analysis.jobKey) && ScientistRate(part.protoModuleCrew) > 0f ? analysis.ecPerSecond : 0.0;
                title = Add(resourceChangeRequest, rate, title, "xeno analysis");
                KerbalismPowerGate.Report(analysis, powered || rate <= 0.0);
            }
            return Title(title);
        }

        // ---- unloaded vessel ---------------------------------------------------------------------------------------
        public static string BackgroundUpdate(Vessel v, ProtoPartSnapshot part_snapshot, ProtoPartModuleSnapshot module_snapshot, PartModule proto_part_module, Part proto_part, Dictionary<string, double> availableResources, List<KeyValuePair<string, double>> resourceChangeRequest, double elapsed_s)
        {
            if (part_snapshot == null || proto_part == null || elapsed_s <= 0.0) return Title(string.Empty);
            double ec;
            bool powered = availableResources != null && availableResources.TryGetValue(EC, out ec) && ec > double.Epsilon;
            string title = string.Empty;
            foreach (ProtoPartModuleSnapshot m in part_snapshot.modules)
            {
                if (m.moduleName == "ModuleXenoContainment")
                {
                    ModuleXenoContainment prefab = proto_part.FindModuleImplementing<ModuleXenoContainment>();
                    if (prefab != null) title = BackgroundContainment(v, part_snapshot, m, prefab, powered, resourceChangeRequest, elapsed_s, title);
                }
                else if (m.moduleName == "ModuleXenoAnalysis")
                {
                    ModuleXenoAnalysis prefab = proto_part.FindModuleImplementing<ModuleXenoAnalysis>();
                    if (prefab != null) title = BackgroundAnalysis(part_snapshot, m, prefab, powered, resourceChangeRequest, elapsed_s, title);
                }
                // Hydrophone and tracking camera only work on a loaded vessel.
            }
            return Title(title);
        }

        // Life support for an unloaded CO-Z unit, the same rule as ModuleXenoContainment.FixedUpdate: while it has power
        // (and, for an Aqua-Tank, enough water) a specimen recovers from starving; without, it starves and dies after
        // survivalTime seconds. lastActiveUT is kept current, so the mod's "reserves run out after reserveDays unattended"
        // rule, which stands in for this simulation when Kerbalism is not there, does not also apply.
        private static string BackgroundContainment(Vessel v, ProtoPartSnapshot p, ProtoPartModuleSnapshot m, ModuleXenoContainment prefab, bool powered, List<KeyValuePair<string, double>> request, double elapsed, string title)
        {
            ConfigNode values = m.moduleValues;
            if (values == null) return title;
            values.SetValue("lastActiveUT", Planetarium.GetUniversalTime(), true);
            if (prefab.cryo) return title;
            ConfigNode[] specimens = values.GetNodes("SPECIMEN");
            int alive = 0;
            foreach (ConfigNode s in specimens)
                if (Alive(s)) alive++;
            if (alive == 0) return title;

            title = Add(request, prefab.ecPerSpecimen * alive, title, "CO-Z life support");
            bool ok = powered;
            if (prefab.aquatic)
            {
                ProtoPartResourceSnapshot water = null;
                foreach (ProtoPartResourceSnapshot r in p.resources)
                    if (r.resourceName == prefab.waterResource) { water = r; break; }
                if (water != null)
                {
                    if (powered) request.Add(new KeyValuePair<string, double>(prefab.waterResource, -(double)prefab.waterPerSpecimen * alive));
                    if (water.maxAmount <= 0.0 || water.amount / water.maxAmount < prefab.minWaterFraction) ok = false;
                }
            }

            List<string> died = null;
            foreach (ConfigNode s in specimens)
            {
                if (!Alive(s)) continue;
                float starve = 0f;
                s.TryGetValue("starve", ref starve);
                starve = ok ? Mathf.Max(0f, starve - (float)elapsed) : starve + (float)elapsed;
                s.SetValue("starve", starve, true);
                if (starve > prefab.survivalTime)
                {
                    s.SetValue("alive", false, true);
                    if (died == null) died = new List<string>();
                    died.Add(SpeciesName(s.GetValue("species")));
                }
            }
            if (died != null) AnnounceDeaths(v, p, died);
            return title;
        }

        // Analysis on an unloaded lab. The mod catches up on load with jobProgress += (now - lastUT) * Rate(), for free;
        // here the lab draws power for that time, and every second it had none is taken out of the catch-up by moving lastUT
        // forward. Nothing is drawn once the current job would be finished (it completes when the vessel is next loaded).
        private static string BackgroundAnalysis(ProtoPartSnapshot p, ProtoPartModuleSnapshot m, ModuleXenoAnalysis prefab, bool powered, List<KeyValuePair<string, double>> request, double elapsed, string title)
        {
            ConfigNode values = m.moduleValues;
            if (values == null || prefab.ecPerSecond <= 0f) return title;
            bool running = false;
            values.TryGetValue("running", ref running);
            string jobKey = values.GetValue("jobKey");
            double progress = 0.0, lastUT = -1.0;
            values.TryGetValue("jobProgress", ref progress);
            values.TryGetValue("lastUT", ref lastUT);
            if (!running || string.IsNullOrEmpty(jobKey) || lastUT <= 0.0) return title;
            float rate = ScientistRate(p.protoModuleCrew);
            if (rate <= 0f) return title;

            double now = Planetarium.GetUniversalTime();
            double jobSeconds = Math.Max(60.0, prefab.hoursPerItem * 3600.0);
            double before = progress + Math.Max(0.0, now - elapsed - lastUT) * rate;
            if (before >= jobSeconds) return title;

            title = Add(request, prefab.ecPerSecond, title, "xeno analysis");
            if (!powered)
            {
                lastUT = Math.Min(now, lastUT + elapsed);
                values.SetValue("lastUT", lastUT, true);
            }
            return title;
        }

        // ---- helpers -----------------------------------------------------------------------------------------------
        private static string Add(List<KeyValuePair<string, double>> request, double ecPerSecond, string title, string what)
        {
            if (ecPerSecond <= 0.0) return title;
            request.Add(new KeyValuePair<string, double>(EC, -ecPerSecond));
            return string.IsNullOrEmpty(title) ? what : title;
        }

        // Kerbalism shows this as the consumer's name (planner tooltip, vessel monitor).
        private static string Title(string what) => string.IsNullOrEmpty(what) ? "xenobiology" : "xenobiology " + what;

        private static int AliveCount(ModuleXenoContainment c)
        {
            int n = 0;
            foreach (ModuleXenoContainment.Specimen s in c.specimens)
                if (s.alive) n++;
            return n;
        }

        private static bool Alive(ConfigNode specimen)
        {
            bool alive = true;
            specimen.TryGetValue("alive", ref alive);
            return alive;
        }

        // Same conditions as ModuleXenoHydrophone.Update before it draws.
        private bool HydrophoneListening(ModuleXenoHydrophone h)
        {
            if (!h.listening || vessel == null || !vessel.loaded) return false;
            CelestialBody body = vessel.mainBody;
            if (body == null || !body.ocean) return false;
            double depth = -body.GetAltitude(part.transform.position);
            return depth >= h.minDepth;
        }

        // Same condition as ModuleXenoTracker.Update before it draws.
        private bool TrackerActive(ModuleXenoTracker t)
        {
            if (vessel == null || !vessel.loaded || vessel.mainBody == null) return false;
            double ground = vessel.mainBody.ocean ? Math.Max(vessel.terrainAltitude, 0.0) : vessel.terrainAltitude;
            return vessel.altitude - ground <= t.maxHeight;
        }

        // ModuleXenoAnalysis.Rate(): each scientist in the part adds 1 + 0.5 x experience level.
        private static float ScientistRate(List<ProtoCrewMember> crew)
        {
            float rate = 0f;
            if (crew == null) return rate;
            foreach (ProtoCrewMember c in crew)
            {
                if (c == null) continue;
                string trait = c.experienceTrait != null ? c.experienceTrait.TypeName : c.trait;
                if (trait == "Scientist") rate += 1f + 0.5f * c.experienceLevel;
            }
            return rate;
        }

        private static string SpeciesName(string species)
        {
            LifeformDef def;
            if (species != null && XenoDatabase.Lifeforms != null && XenoDatabase.Lifeforms.TryGetValue(species, out def) && def != null)
                return def.displayName;
            return species ?? "unknown";
        }

        private static void AnnounceDeaths(Vessel v, ProtoPartSnapshot p, List<string> died)
        {
            string unit = p != null && p.partInfo != null ? p.partInfo.title : "CO-Z unit";
            string text = string.Format("<color=#FF8060>{0}: life support in the {1} failed. Dead: {2}.</color>",
                v != null ? v.vesselName : "unloaded vessel", unit, string.Join(", ", died.ToArray()));
            Debug.Log("[XenoKerbalismPower] " + text);
            try { ScreenMessages.PostScreenMessage(text, 8f, ScreenMessageStyle.UPPER_CENTER); }
            catch (Exception) { }
        }
    }
}
