using System;
using System.Collections.Generic;
using System.Linq;
using Contracts;
using KSPAchievements;
using UnityEngine;

namespace Xenobiology
{
    // ---------------------------------------------------------------------------------------------------------
    //  Story contracts: a chain of hand-written career contracts defined in config (XENO_STORY), offered one
    //  after another as their prerequisites are met, and completed by the plugin's own state - towns surveyed,
    //  language stages reached, studies made, stories heard, goods recovered or sold. No Contract Configurator.
    //
    //  XENO_STORY
    //  {
    //      name = aveinai_firstcontact
    //      body = Aveina                      // the body must have been reached (and rewards scale with it)
    //      requires = other_story, ...        // all must be completed first
    //      title = First Contact
    //      synopsis = One line for the contract list
    //      description = The briefing
    //      completed = The message on completion
    //      fundsAdvance = 20000
    //      funds = 120000
    //      reputation = 60
    //      science = 40
    //      prestige = Significant             // Trivial | Significant | Exceptional (stars in the list)
    //      CONDITION
    //      {
    //          type = surveyed                // surveyed | stage | study | dialogue | recovered | sold | discovered
    //          lair = aveina_highvale         // surveyed: a lair, or * for any town of `language`
    //          language = aveina_vael         // surveyed *, stage
    //          stage = names                  // stage
    //          study = stele                  // study (with lair)
    //          dialogue = ruunsul_astronomer  // dialogue (count = stories heard)
    //          parts = xenoAveinaiGold, xenoAveinaiSilver   // recovered / sold (count = how many in total)
    //          lifeform = aveina_aveinai      // discovered
    //          count = 1
    //          label = What the contract list shows for this step
    //      }
    //  }
    // ---------------------------------------------------------------------------------------------------------
    public class StoryCondition
    {
        public string type = "", lair = "", language = "", stage = "", study = "", dialogue = "", lifeform = "", label = "";
        public string[] parts = new string[0];
        public int count = 1;
        // Xenozoo conditions (ZooStory.cs): body = a homeworld ("offworld" = not the home planet), kind = enclosure kind,
        // enclosures = enclosure ids, tier = research tier
        public string body = "", kind = "";
        public string[] enclosures = new string[0];
        public int tier = 1;

        public static StoryCondition From(ConfigNode n)
        {
            var c = new StoryCondition();
            c.type = (n.GetValue("type") ?? "").Trim().ToLowerInvariant();
            c.lair = n.GetValue("lair") ?? ""; c.language = n.GetValue("language") ?? ""; c.stage = n.GetValue("stage") ?? "";
            c.study = n.GetValue("study") ?? ""; c.dialogue = n.GetValue("dialogue") ?? ""; c.lifeform = n.GetValue("lifeform") ?? "";
            c.label = n.GetValue("label") ?? c.type;
            c.parts = (n.GetValue("parts") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
            n.TryGetValue("count", ref c.count);
            c.body = n.GetValue("body") ?? ""; c.kind = n.GetValue("kind") ?? "";
            c.enclosures = (n.GetValue("enclosures") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
            n.TryGetValue("tier", ref c.tier);
            return c;
        }

        public ConfigNode ToNode()
        {
            var n = new ConfigNode("CONDITION");
            n.AddValue("type", type); n.AddValue("lair", lair); n.AddValue("language", language); n.AddValue("stage", stage);
            n.AddValue("study", study); n.AddValue("dialogue", dialogue); n.AddValue("lifeform", lifeform); n.AddValue("label", label);
            n.AddValue("parts", string.Join(",", parts)); n.AddValue("count", count);
            n.AddValue("body", body); n.AddValue("kind", kind); n.AddValue("enclosures", string.Join(",", enclosures)); n.AddValue("tier", tier);
            return n;
        }

        /// <summary>Progress toward the condition (0..count), from the plugin's saved state.</summary>
        public int Progress()
        {
            var st = XenoTradeState.Instance; var sc = XenoScenario.Instance; var li = XenoLinguistics.Instance;
            if (type.StartsWith("zoo_")) return Math.Min(count, ZooStory.Progress(this));
            switch (type)
            {
                case "surveyed":
                {
                    if (sc == null) return 0;
                    if (lair != "*") { LairRecord r; return sc.Lairs.TryGetValue(lair, out r) && !string.IsNullOrEmpty(r.surveyedBy) ? count : 0; }
                    LanguageDef d; XenoLanguages.All.TryGetValue(language, out d);
                    int n = 0;
                    foreach (var l in XenoDatabase.Lairs.Values)
                    {
                        bool houses = d == null || d.SpokenBy(l.residentDef) || d.SpokenBy(l.flockDef) || l.flocks.Any(f => d.SpokenBy(f.def));
                        LairRecord r;
                        if (houses && sc.Lairs.TryGetValue(l.name, out r) && !string.IsNullOrEmpty(r.surveyedBy)) n++;
                    }
                    return Math.Min(n, count);
                }
                case "stage":
                {
                    LanguageDef d;
                    if (li == null || !XenoLanguages.All.TryGetValue(language, out d)) return 0;
                    int want = d.stages.FindIndex(s => string.Equals(s.name, stage, StringComparison.OrdinalIgnoreCase));
                    return want >= 0 && d.StageAt(li.Points(d)) >= want ? count : 0;
                }
                case "study": return st != null && st.Get("study:" + lair + ":" + study + ":done") > 0 ? count : 0;
                case "dialogue": return st != null ? Math.Min(count, (int)st.Get("dlg:" + dialogue)) : 0;
                case "recovered": return st != null ? Math.Min(count, (int)parts.Sum(p => st.Get("recovered:" + p))) : 0;
                case "sold": return st != null ? Math.Min(count, (int)parts.Sum(p => st.Get("sold:" + p))) : 0;
                case "made": return st != null ? Math.Min(count, (int)parts.Sum(p => st.Get("made:" + p))) : 0;
                case "gathered": return st != null ? Math.Min(count, (int)parts.Sum(p => st.Get("gathered:" + p))) : 0;
                case "earned": return st != null ? Math.Min(count, (int)st.Get("earned")) : 0;
                case "discovered":
                {
                    LifeformDef l;
                    return sc != null && XenoDatabase.Lifeforms.TryGetValue(lifeform, out l) && sc.IsDiscovered(l) ? count : 0;
                }
            }
            return 0;
        }
    }

    public class StoryDef
    {
        public string name, body, title, synopsis = "", description = "", completed = "";
        public string[] requires = new string[0];
        public float fundsAdvance, funds, reputation, science;
        public float deadlineYears;     // 0 (default) = no deadline
        public Contract.ContractPrestige prestige = Contract.ContractPrestige.Significant;
        public readonly List<StoryCondition> conditions = new List<StoryCondition>();
        public CelestialBody Body { get { return FlightGlobals.Bodies != null ? FlightGlobals.Bodies.FirstOrDefault(b => b.name == body) : null; } }
    }

    public static class XenoStory
    {
        public static readonly Dictionary<string, StoryDef> All = new Dictionary<string, StoryDef>();

        public static void Load()
        {
            All.Clear();
            foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("XENO_STORY"))
            {
                var d = new StoryDef { name = n.GetValue("name"), body = n.GetValue("body") ?? "", title = n.GetValue("title") ?? n.GetValue("name") };
                if (string.IsNullOrEmpty(d.name)) continue;
                d.synopsis = n.GetValue("synopsis") ?? ""; d.description = n.GetValue("description") ?? ""; d.completed = n.GetValue("completed") ?? "";
                d.requires = (n.GetValue("requires") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
                n.TryGetValue("fundsAdvance", ref d.fundsAdvance); n.TryGetValue("funds", ref d.funds);
                n.TryGetValue("reputation", ref d.reputation); n.TryGetValue("science", ref d.science);
                n.TryGetValue("deadlineYears", ref d.deadlineYears);
                string p = n.GetValue("prestige");
                if (!string.IsNullOrEmpty(p)) try { d.prestige = (Contract.ContractPrestige)Enum.Parse(typeof(Contract.ContractPrestige), p, true); } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoStory:153", swallowedEx); }
                foreach (ConfigNode c in n.GetNodes("CONDITION")) d.conditions.Add(StoryCondition.From(c));
                if (!XenoSettings.XenozooEnabled && d.conditions.Any(c => c.type.StartsWith("zoo_"))) continue;   // Xenozoo is off
                All[d.name] = d;
            }
            foreach (var d in All.Values) Check(d);
            if (All.Count > 0) XenoLog.Info("Story contracts: " + All.Count);
        }

        /// <summary>Warn about typos: unknown lairs, languages, stages, studies, dialogues, parts, prerequisites.</summary>
        static void Check(StoryDef d)
        {
            Action<string> bad = m => XenoLog.Warn("Story " + d.name + ": " + m);
            foreach (var r in d.requires) if (!All.ContainsKey(r)) bad("requires unknown story '" + r + "'");
            foreach (var c in d.conditions)
            {
                if (!string.IsNullOrEmpty(c.lair) && c.lair != "*" && !XenoDatabase.Lairs.ContainsKey(c.lair)) bad("unknown lair '" + c.lair + "'");
                LanguageDef ld = null;
                if (!string.IsNullOrEmpty(c.language) && !XenoLanguages.All.TryGetValue(c.language, out ld)) bad("unknown language '" + c.language + "'");
                if (c.type == "stage" && ld != null && !ld.stages.Any(s => string.Equals(s.name, c.stage, StringComparison.OrdinalIgnoreCase))) bad("unknown stage '" + c.stage + "'");
                if (c.type == "study")
                {
                    SettlementDef sd;
                    if (!XenoTrade.Settlements.TryGetValue(c.lair, out sd) || !sd.studies.Any(s => s.name == c.study)) bad("unknown study '" + c.lair + "/" + c.study + "'");
                }
                if (c.type == "dialogue" && !XenoTrade.Dialogues.Any(x => x.name == c.dialogue)) bad("unknown dialogue '" + c.dialogue + "'");
                foreach (var p in c.parts) if (PartLoader.getPartInfoByName(p) == null) bad("unknown part '" + p + "'");
                if (c.type == "discovered" && !XenoDatabase.Lifeforms.ContainsKey(c.lifeform)) bad("unknown lifeform '" + c.lifeform + "'");
                if (c.type.StartsWith("zoo_")) { string w = ZooStory.Check(c); if (w != null) bad(w); continue; }
                if (!new[] { "surveyed", "stage", "study", "dialogue", "recovered", "sold", "made", "gathered", "earned", "discovered" }.Contains(c.type)) bad("unknown condition type '" + c.type + "'");
            }
        }

        public static bool Done(string name)
        {
            var st = XenoTradeState.Instance;
            if (st != null && st.Get("story:" + name + ":done") > 0) return true;
            if (ContractSystem.Instance != null)
                foreach (var c in ContractSystem.Instance.ContractsFinished)
                    if (c is XenoStoryContract && ((XenoStoryContract)c).story == name && c.ContractState == Contract.State.Completed) return true;
            return false;
        }

        public static bool Live(string name)
        {
            if (ContractSystem.Instance == null) return false;
            foreach (var c in ContractSystem.Instance.Contracts)
                if (c is XenoStoryContract && ((XenoStoryContract)c).story == name &&
                    (c.ContractState == Contract.State.Offered || c.ContractState == Contract.State.Active)) return true;
            return false;
        }

        static bool BodyReached(CelestialBody b)
        {
            if (b == null) return true;
            try
            {
                var tree = ProgressTracking.Instance != null ? ProgressTracking.Instance.GetBodyTree(b) : null;
                return tree == null || tree.IsReached;
            }
            catch { return true; }
        }

        /// <summary>The next story ready to be offered: prerequisites done, not done itself, not on offer already.</summary>
        public static StoryDef Next()
        {
            foreach (var d in All.Values)
            {
                if (Done(d.name) || Live(d.name)) continue;
                if (d.requires.Any(r => !Done(r))) continue;
                if (!BodyReached(d.Body)) continue;
                return d;
            }
            return null;
        }
    }

    /// <summary>One story contract; its text, rewards and conditions come from a XENO_STORY node.</summary>
    public class XenoStoryContract : Contract
    {
        public string story = "";
        StoryDef Def { get { StoryDef d; return XenoStory.All.TryGetValue(story, out d) ? d : null; } }

        protected override bool Generate()
        {
            if (XenoStory.All.Count == 0) return false;
            var d = XenoStory.Next();
            if (d == null) return false;
            story = d.name;
            prestige = d.prestige;
            var b = d.Body;
            foreach (var c in d.conditions) AddParameter(new XenoStoryParameter(c), null);
            SetExpiry();
            // GitHub #7: KSP's default is a floating deadline of TimeDeadline (0 s) after acceptance, so a story
            // contract failed the moment it was accepted. Story contracts have no deadline unless one is asked for.
            if (d.deadlineYears > 0f) SetDeadlineYears(d.deadlineYears, b);
            else { deadlineType = DeadlineType.None; TimeDeadline = 0; }
            SetFunds(d.fundsAdvance, d.funds, 0f, b);
            SetReputation(d.reputation, 0f, b);
            if (d.science > 0f) SetScience(d.science, b);
            return true;
        }

        public override bool MeetRequirements() { return XenoStory.All.Count > 0; }
        public override bool CanBeCancelled() { return true; }
        public override bool CanBeDeclined() { return true; }
        protected override string GetHashString() { return "xenostory:" + story; }
        protected override string GetTitle() { var d = Def; return d != null ? d.title : story; }
        protected override string GetDescription() { var d = Def; return d != null ? d.description : ""; }
        protected override string GetSynopsys() { var d = Def; return d != null ? d.synopsis : ""; }
        protected override string MessageCompleted() { var d = Def; return d != null ? d.completed : ""; }
        protected override void OnCompleted()
        {
            var st = XenoTradeState.Instance; if (st != null) st.Set("story:" + story + ":done", 1);
            XenoLog.Info("Story contract completed: " + story);
        }
        protected override void OnSave(ConfigNode node) { node.AddValue("story", story); }
        protected override void OnAccepted()
        {
            // second guard for #7: whatever the save said, never accept with a deadline of zero length
            if (TimeDeadline <= 0 && deadlineType != DeadlineType.None) { deadlineType = DeadlineType.None; dateDeadline = 0; }
        }
        protected override void OnLoad(ConfigNode node)
        {
            story = node.GetValue("story") ?? "";
            // repair contracts offered (or accepted) by 0.2.0, which carry a zero-length floating deadline
            if (deadlineType != DeadlineType.None && TimeDeadline <= 0)
            {
                deadlineType = DeadlineType.None;
                if (dateDeadline > 0 && dateDeadline <= dateAccepted + 1) dateDeadline = 0;
                XenoLog.Info("Story contract " + story + ": removed the zero-length deadline left by 0.2.0");
            }
        }
    }

    /// <summary>One condition of a story contract, re-checked twice a second against the plugin's state.</summary>
    public class XenoStoryParameter : ContractParameter
    {
        StoryCondition cond = new StoryCondition();
        float timer;
        int shown = -1;

        public XenoStoryParameter() { }
        public XenoStoryParameter(StoryCondition c) { cond = c; }

        protected override string GetTitle()
        {
            if (cond.count <= 1) return cond.label;
            return string.Format("{0} ({1}/{2})", cond.label, Math.Max(0, shown), cond.count);
        }
        protected override string GetHashString() { return "xenostorycond:" + cond.type + ":" + cond.label; }
        protected override void OnSave(ConfigNode node) { node.AddNode(cond.ToNode()); }
        protected override void OnLoad(ConfigNode node) { var c = node.GetNode("CONDITION"); if (c != null) cond = StoryCondition.From(c); }

        protected override void OnUpdate()
        {
            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = 0.5f;
            if (Root == null || Root.ContractState != Contract.State.Active) return;
            int p = cond.Progress();
            if (p != shown) { shown = p; GameEvents.Contract.onParameterChange.Fire(Root, this); }
            if (p >= cond.count) { if (State != ParameterState.Complete) SetComplete(); }
            else if (State == ParameterState.Complete) SetIncomplete();
        }
    }
}
