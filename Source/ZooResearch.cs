using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Xenozoo research. Every behaviour study of a species at the zoo deepens what the Field Guide knows about it:
    ///   tier 1  Husbandry      group size, pace, wariness, sleep, the full diet (even prey never seen in the wild)
    ///   tier 2  Behaviour      what hunts it, its defences and special behaviours, flight figures
    ///   tier 3  Life history   every life stage (seen or not), metamorphosis, symbionts, zoo-bred young
    /// Tiers 1 and 3 each give +1 tree-of-life evidence for the species' lineage (as a lab analysis does).
    /// Optional ZOO { husbandry = .. behaviour = .. lifeHistory = .. } text in a XENO_LIFEFORM adds keeper's notes per tier.
    /// </summary>
    public partial class ZooScenario
    {
        public readonly Dictionary<string, int> Research = new Dictionary<string, int>();   // species -> tier 0..3
        public readonly Dictionary<string, int> Born = new Dictionary<string, int>();
        public const int MaxTier = 3;
        public static readonly string[] TierNames = { "Not yet studied", "Husbandry", "Behaviour", "Life history" };

        /// <summary>The lineage a juvenile belongs to is its adult's: research is shared across life stages.</summary>
        public static string ResearchKey(LifeformDef d) { return d == null ? null : (d.adultDef ?? d).name; }

        public static int Tier(LifeformDef d)
        {
            int t; return Instance != null && d != null && Instance.Research.TryGetValue(ResearchKey(d), out t) ? t : 0;
        }

        /// <summary>Tree-of-life evidence from zoo research (XenoScenario.Recompute).</summary>
        public static int Evidence(string species)
        {
            LifeformDef d; if (!XenoDatabase.Lifeforms.TryGetValue(species, out d) || d.adultDef != null) return 0;
            int t = Tier(d);
            return t >= 3 ? 2 : t >= 1 ? 1 : 0;
        }

        /// <summary>Advances research one tier (called from Study). Returns the new tier.</summary>
        int AdvanceResearch(LifeformDef d)
        {
            string key = ResearchKey(d);
            int t; Research.TryGetValue(key, out t);
            if (t >= MaxTier) return t;
            Research[key] = ++t;
            LifeformDef adult = d.adultDef ?? d;
            string body = TierBody(adult, t);
            ScreenMessages.PostScreenMessage("<color=#7CFC9A>Xenozoo research: " + adult.displayName + " — " + TierNames[t] + " (" + t + "/" + MaxTier + ")</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            if (KSP.UI.Screens.MessageSystem.Instance != null)
                KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message("Zoo research: " + adult.displayName,
                    "<b>" + TierNames[t] + "</b>\n" + body + "\n\nThe Field Guide entry has been updated.",
                    KSP.UI.Screens.MessageSystemButton.MessageButtonColor.BLUE, KSP.UI.Screens.MessageSystemButton.ButtonIcons.MESSAGE));
            if ((t == 1 || t == 3) && XenoScenario.Instance != null) XenoScenario.Instance.Recompute(true);
            return t;
        }

        static string TierBody(LifeformDef d, int t)
        {
            switch (t)
            {
                case 1: return "Keepers have learned how it lives day to day: how it groups, how fast and far it moves, when it sleeps, and everything it eats.";
                case 2: return "Months of observation show what it fears, how it defends itself, and what it can do that no field team has seen.";
                case 3: return "The zoo has documented its whole life cycle, from the young to the adult form.";
            }
            return "";
        }

        void LoadResearch(ConfigNode node)
        {
            Research.Clear(); Born.Clear();
            foreach (ConfigNode n in node.GetNodes("RESEARCH"))
            {
                string id = n.GetValue("id"); int t = 0, b = 0;
                if (string.IsNullOrEmpty(id)) continue;
                if (n.TryGetValue("tier", ref t)) Research[id] = Mathf.Clamp(t, 0, MaxTier);
                if (n.TryGetValue("born", ref b) && b > 0) Born[id] = b;
            }
        }

        void SaveResearch(ConfigNode node)
        {
            foreach (string id in Research.Keys.Union(Born.Keys))
            {
                var n = node.AddNode("RESEARCH");
                n.AddValue("id", id);
                int t; Research.TryGetValue(id, out t); n.AddValue("tier", t);
                int b; if (Born.TryGetValue(id, out b)) n.AddValue("born", b);
            }
        }
    }

    /// <summary>The Field Guide's "Xenozoo research" panel on a species page.</summary>
    public static class ZooFieldGuide
    {
        public static void Draw(LifeformDef l, XenoScenario scen, GUIStyle wrap, GUIStyle small, GUIStyle header)
        {
            var zoo = ZooScenario.Instance;
            if (zoo == null || l == null) return;
            LifeformDef adult = l.adultDef ?? l;
            int tier = ZooScenario.Tier(l);
            var here = zoo.Residents.Where(r => r.Def != null && (r.Def == l || r.Def.adultDef == adult || r.Def == adult)).ToList();
            bool kept = here.Count > 0 || zoo.Exhibited.Contains(l.name) || zoo.Exhibited.Contains(adult.name);
            ZooSpeciesInfo info = ZooDefs.Info(adult);

            GUILayout.Space(UiScale.Px(6));
            GUILayout.Label(UiScale.Rich("<color=#A8D8A8>Xenozoo research</color>  <size=10>") + ZooScenario.TierNames[tier] + " (" + tier + "/" + ZooScenario.MaxTier + ")</size>", header);
            if (!kept)
            {
                GUILayout.Label("<color=#A0A0A0>Bring a live specimen to the Xenozoo and study it there to learn more about how it lives.</color>", small);
                return;
            }
            if (here.Count > 0)
            {
                var encs = here.Where(r => !r.InQuarantine).Select(r => ZooDefs.Facility.Enclosure(r.enclosure)).Where(e => e != null).Select(e => e.displayName).Distinct().ToArray();
                GUILayout.Label(string.Format("<b>On exhibit:</b> {0} {1}{2}", here.Count, here.Count == 1 ? "animal" : "animals",
                    encs.Length > 0 ? " in the " + string.Join(", ", encs) : " (quarantine)"), small);
                var next = here.Where(r => !r.InQuarantine).OrderBy(r => r.lastStudyUT).FirstOrDefault();
                if (next != null && tier < ZooScenario.MaxTier)
                {
                    double wait = next.lastStudyUT + zoo.StudyCooldown - Planetarium.GetUniversalTime();
                    GUILayout.Label(wait <= 0 ? "<color=#9FE07F>A behaviour study can be run now (Xenozoo window).</color>"
                        : "<color=#A0A0A0>Next study possible in " + KSPUtil.PrintTimeCompact(wait, false) + ".</color>", small);
                }
            }
            else GUILayout.Label("<color=#A0A0A0>Formerly kept at the Xenozoo.</color>", small);

            if (tier >= 1)
            {
                GUILayout.Label("<b>Husbandry</b>", small);
                var lines = new List<string>();
                lines.Add(adult.maxGroup > 1 ? string.Format("Lives in groups of {0}–{1}", adult.minGroup, adult.maxGroup) : "Solitary");
                lines.Add(string.Format("ambles at {0:0.#} m/s, flees at {1:0.#} m/s", adult.speed, adult.fleeSpeed));
                lines.Add(string.Format("wary within {0:0} m, bolts within {1:0} m", adult.alertDistance, adult.fleeDistance));
                if (adult.sleep != null) lines.Add(adult.sleep.sleepsAt == ActivityTime.Any ? "takes naps at any hour" : "sleeps by " + (adult.sleep.sleepsAt == ActivityTime.Night ? "night" : "day"));
                GUILayout.Label(string.Join("; ", lines.ToArray()) + ".", small);
                if (adult.diet.Length > 0)
                    GUILayout.Label("<b>Full diet:</b> " + string.Join(", ", adult.diet.Select(d => DietFull(d, scen)).Distinct().ToArray()), small);
                if (!string.IsNullOrEmpty(info.husbandry)) GUILayout.Label("<i>" + info.husbandry + "</i>", small);
            }
            if (tier >= 2)
            {
                GUILayout.Label("<b>Behaviour</b>", small);
                var hunters = XenoDatabase.Lifeforms.Values.Where(p => p.lifeStageOf == null && ZooDefs.Preys(p, adult)).Select(p => NameOrHint(p, scen)).Distinct().ToArray();
                GUILayout.Label("<b>Preyed on by:</b> " + (hunters.Length > 0 ? string.Join(", ", hunters) : "nothing known"), small);
                var traits = Traits(adult);
                if (traits.Count > 0) GUILayout.Label("<b>Observed:</b> " + string.Join("; ", traits.ToArray()) + ".", small);
                if (adult.flight != null)
                    GUILayout.Label(string.Format("<b>Flight:</b> cruises at {0:0} m/s, {1:0}–{2:0} m/s range, climbs {3:0.#} m/s", adult.flight.cruiseSpeed, adult.flight.minSpeed, adult.flight.maxSpeed, adult.flight.climbRate), small);
                if (!string.IsNullOrEmpty(info.behaviour)) GUILayout.Label("<i>" + info.behaviour + "</i>", small);
            }
            if (tier >= 3)
            {
                GUILayout.Label("<b>Life history</b>", small);
                var stages = new List<string>();
                foreach (var j in adult.juveniles) stages.Add((string.IsNullOrEmpty(j.lifeStage) ? "Juvenile" : j.lifeStage) + ": " + j.displayName + (scen.IsDiscovered(j) ? "" : " (not yet seen in the wild)"));
                stages.Add("Adult: " + adult.displayName);
                GUILayout.Label(string.Join("  →  ", stages.ToArray()), small);
                foreach (var j in adult.juveniles)
                    if (j.metamorph != null) GUILayout.Label("The " + j.displayName + " undergoes metamorphosis" + (j.metamorph.intoDef != null ? " into the " + j.metamorph.intoDef.displayName : "") + ".", small);
                if (adult.colony != null && adult.colony.def != null)
                    GUILayout.Label(string.Format("Carries a colony of {0}–{1} {2}.", adult.colony.min, adult.colony.max, NameOrHint(adult.colony.def, scen)), small);
                int born; zoo.Born.TryGetValue(adult.name, out born);
                bool breeds = ZooDefs.Info(adult).breeds && !adult.unique;
                GUILayout.Label(breeds ? (born > 0 ? born + " born at the Xenozoo." : "Breeds in captivity when a happy pair shares an enclosure.") : "Has never bred in captivity.", small);
                if (!string.IsNullOrEmpty(info.lifeHistory)) GUILayout.Label("<i>" + info.lifeHistory + "</i>", small);
            }
        }

        static string NameOrHint(LifeformDef p, XenoScenario scen) { return scen.IsDiscovered(p) ? p.displayName : p.displayName + " (not yet seen in the wild)"; }

        static string DietFull(string d, XenoScenario scen)
        {
            LifeformDef l; MicrobeDef m;
            if (XenoDatabase.Lifeforms.TryGetValue(d, out l)) return NameOrHint(l, scen);
            if (XenoDatabase.Microbes.TryGetValue(d, out m)) return m.name;
            return d;
        }

        static List<string> Traits(LifeformDef d)
        {
            var t = new List<string>();
            if (d.burrow != null) t.Add("digs in and tunnels away when frightened");
            if (d.attack != null) t.Add(d.attack.onlyWhenProvoked ? "fights back when cornered" : "attacks anything that comes too close");
            if (d.aggro != null) t.Add("charges vessels that land nearby");
            if (d.roar != null) t.Add("bellows a warning at intruders");
            if (d.throwing != null) t.Add("hurls objects at intruders");
            if (d.flyby != null) t.Add("dives screeching at intruders");
            if (d.leap != null) t.Add("leaps clear of the water");
            if (d.light != null) t.Add("is drawn by lights");
            if (d.spores != null) t.Add("launches spore pods at aircraft");
            if (d.grab != null) t.Add("seizes prey and vessels in its claws");
            if (d.stomp != null) t.Add("its footfalls shake the ground");
            if (d.burst != null) t.Add("bursts when touched");
            if (d.mount != null) t.Add(d.mount.requireAsleep ? "tolerates a rider if approached while asleep" : "can be ridden");
            if (d.harvest != null) t.Add("can be harvested (" + d.harvest.verb.ToLowerInvariant() + ")");
            if (d.hunt != null) t.Add("hunts actively");
            if (d.walkOnWater) t.Add("runs across water");
            if (d.amphibious) t.Add("walks into the sea and along the seabed");
            if (d.swims) t.Add("swims at the surface");
            if (d.sounds != null) t.Add("has a varied vocal repertoire");
            return t;
        }
    }
}
