using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    // =====================================================================================================
    //  Xenolinguistics: deciphering a sapient species' language through repeated EVA conversations.
    //
    //  XENO_LANGUAGE
    //  {
    //      name = aveina_vael            displayName = Vael          body = Aveina
    //      speakers = aveina_aveinai     // lifeforms that speak it (comma list)
    //      requiredTrait = Scientist     // only this trait makes progress without a communicator
    //      sessionTime = 45              // seconds at level 0; / (1 + 0.25 level); / communicator speed
    //      pointsPerSession = 2.5        // comprehension (0-100) per session at level 0; x (1 + 0.5 level)
    //      sessionsPerDay = 3            // per body solar day, whole space programme
    //      range = 12                    // start a conversation within this distance
    //      holdRange = 18                // walk further away and the session ends
    //      repeatFactor = 0.5            // second and later sessions with the same individual on one day
    //      STAGE
    //      {
    //          name = names   displayName = Names   at = 10   minLevel = 1   science = 20
    //          requiresSurvey = false     // true: one of the speakers' lairs (settlements) must have been surveyed
    //          evidenceFor = aveina_cirrocephala      evidence = 1       // clade / panspermia evidence once reached
    //          text = What the kerbals learn when this stage is reached (shown in a message and the Field Guide).
    //          phrase = Aveinai | the People                   // "language | gloss": the gloss shows once reached
    //      }
    //  }
    //
    //  Stage i is reached when comprehension >= its `at`. Moving from one stage into the next needs the
    //  next stage's minLevel (and survey); otherwise progress stops just short of it.
    //  ModuleXenoCommunicator (an EVA cargo part) in the kerbal's inventory speeds everything up.
    // =====================================================================================================

    public class LanguageStage
    {
        public string name, displayName, text = "";
        public float at, science;
        public int minLevel;
        public bool requiresSurvey;
        public string[] evidenceFor = new string[0];
        public int evidence = 1;
        public string gift; public int giftCount = 1;     // cargo part handed to the kerbal at this breakthrough
        public readonly List<KeyValuePair<string, string>> phrases = new List<KeyValuePair<string, string>>();
    }

    public class LanguageDef
    {
        public string name, displayName, body, description = "";
        public string[] speakers = new string[0];
        public readonly List<LifeformDef> speakerDefs = new List<LifeformDef>();
        public string requiredTrait = "Scientist";
        public float sessionTime = 45f, pointsPerSession = 2.5f, range = 12f, holdRange = 18f, repeatFactor = 0.5f;
        public int sessionsPerDay = 3;
        public readonly List<LanguageStage> stages = new List<LanguageStage>();
        public CelestialBody celestialBody;

        public bool SpokenBy(LifeformDef l) { return l != null && speakerDefs.Contains(l); }
        /// <summary>Index of the highest stage reached at this comprehension (-1 = none yet).</summary>
        public int StageAt(float points)
        {
            int s = -1;
            for (int i = 0; i < stages.Count; i++) if (points >= stages[i].at - 1e-3f) s = i;
            return s;
        }
        public double DayIndex(double ut)
        {
            double len = celestialBody != null && celestialBody.solarDayLength > 1 ? celestialBody.solarDayLength : 21600.0;
            return Math.Floor(ut / len);
        }
    }

    public static class XenoLanguages
    {
        public static readonly Dictionary<string, LanguageDef> All = new Dictionary<string, LanguageDef>();

        public static LanguageDef For(LifeformDef l)
        {
            if (l == null) return null;
            foreach (var d in All.Values) if (d.SpokenBy(l)) return d;
            return null;
        }

        /// <summary>Called from XenoDatabase.Load() once lifeforms are known.</summary>
        public static void Load()
        {
            All.Clear();
            if (GameDatabase.Instance == null) return;
            foreach (UrlDir.UrlConfig url in GameDatabase.Instance.GetConfigs("XENO_LANGUAGE"))
            {
                ConfigNode n = url.config;
                var d = new LanguageDef();
                d.name = n.GetValue("name"); d.body = n.GetValue("body");
                if (string.IsNullOrEmpty(d.name)) { XenoLog.Warn("XENO_LANGUAGE without a name in " + url.url); continue; }
                d.displayName = n.GetValue("displayName") ?? d.name;
                d.description = n.GetValue("description") ?? "";
                d.speakers = (n.GetValue("speakers") ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToArray();
                d.requiredTrait = n.GetValue("requiredTrait") ?? d.requiredTrait;
                n.TryGetValue("sessionTime", ref d.sessionTime);
                n.TryGetValue("pointsPerSession", ref d.pointsPerSession);
                n.TryGetValue("sessionsPerDay", ref d.sessionsPerDay);
                n.TryGetValue("range", ref d.range);
                n.TryGetValue("holdRange", ref d.holdRange);
                n.TryGetValue("repeatFactor", ref d.repeatFactor);
                foreach (ConfigNode sn in n.GetNodes("STAGE"))
                {
                    var s = new LanguageStage { name = sn.GetValue("name") };
                    s.displayName = sn.GetValue("displayName") ?? s.name;
                    s.text = sn.GetValue("text") ?? "";
                    sn.TryGetValue("at", ref s.at); sn.TryGetValue("science", ref s.science);
                    sn.TryGetValue("minLevel", ref s.minLevel); sn.TryGetValue("requiresSurvey", ref s.requiresSurvey);
                    sn.TryGetValue("evidence", ref s.evidence);
                    s.gift = sn.GetValue("gift"); sn.TryGetValue("giftCount", ref s.giftCount);
                    string ev = sn.GetValue("evidenceFor");
                    if (!string.IsNullOrEmpty(ev)) s.evidenceFor = ev.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
                    foreach (string p in sn.GetValues("phrase"))
                    {
                        int bar = p.IndexOf('|');
                        if (bar < 0) s.phrases.Add(new KeyValuePair<string, string>(p.Trim(), ""));
                        else s.phrases.Add(new KeyValuePair<string, string>(p.Substring(0, bar).Trim(), p.Substring(bar + 1).Trim()));
                    }
                    d.stages.Add(s);
                }
                d.stages.Sort((a, b) => a.at.CompareTo(b.at));
                foreach (string sp in d.speakers)
                {
                    LifeformDef l;
                    if (XenoDatabase.Lifeforms.TryGetValue(sp, out l)) d.speakerDefs.Add(l);
                    else XenoLog.Info("Language " + d.name + ": speaker '" + sp + "' not loaded");
                }
                if (d.speakerDefs.Count == 0) { XenoLog.Info("Language " + d.name + " skipped: no speakers loaded"); continue; }
                if (d.stages.Count == 0) { XenoLog.Warn("Language " + d.name + " has no STAGEs"); continue; }
                d.celestialBody = FlightGlobals.Bodies != null ? FlightGlobals.Bodies.FirstOrDefault(b => b.name == d.body || b.bodyName == d.body) : null;
                if (d.celestialBody == null) d.celestialBody = d.speakerDefs[0].celestialBody;
                All[d.name] = d;
            }
            if (All.Count > 0) XenoLog.Info("Languages: " + string.Join(", ", All.Keys.ToArray()));
        }

        /// <summary>Evidence points from reached language stages for a clade or panspermia event.</summary>
        public static int EvidenceFor(string target)
        {
            var sc = XenoLinguistics.Instance;
            if (sc == null || string.IsNullOrEmpty(target)) return 0;
            int score = 0;
            foreach (var d in All.Values)
            {
                int reached = d.StageAt(sc.Points(d));
                for (int i = 0; i <= reached; i++)
                    if (Array.IndexOf(d.stages[i].evidenceFor, target) >= 0) score += d.stages[i].evidence;
            }
            return score;
        }

        /// <summary>True when a lair (settlement) housing one of the language's speakers has been surveyed.</summary>
        public static bool SettlementSurveyed(LanguageDef d)
        {
            var scen = XenoScenario.Instance;
            if (scen == null) return false;
            foreach (var l in XenoDatabase.Lairs.Values)
            {
                bool houses = d.SpokenBy(l.residentDef) || d.SpokenBy(l.flockDef) || l.flocks.Any(f => d.SpokenBy(f.def));
                if (!houses) continue;
                LairRecord rec;
                if (scen.Lairs.TryGetValue(l.name, out rec) && !string.IsNullOrEmpty(rec.surveyedBy)) return true;
            }
            return false;
        }
    }

    public class LanguageRecord
    {
        public string id;
        public float points;
        public int stageReached = -1;
        public double day = -1;
        public int sessionsToday;
        public int sessions;
        public string firstSpeaker = "";
        public readonly HashSet<int> spokeToday = new HashSet<int>();   // creature instance ids (not saved)
    }

    /// <summary>Save-game state for languages: comprehension per language and today's session count.</summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION, GameScenes.EDITOR)]
    public class XenoLinguistics : ScenarioModule
    {
        public static XenoLinguistics Instance { get; private set; }
        public readonly Dictionary<string, LanguageRecord> Records = new Dictionary<string, LanguageRecord>();

        public override void OnAwake() { base.OnAwake(); Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public LanguageRecord Rec(LanguageDef d)
        {
            LanguageRecord r;
            if (!Records.TryGetValue(d.name, out r)) { r = new LanguageRecord { id = d.name }; Records[d.name] = r; }
            return r;
        }
        public float Points(LanguageDef d) { LanguageRecord r; return Records.TryGetValue(d.name, out r) ? r.points : 0f; }

        public override void OnLoad(ConfigNode node)
        {
            Records.Clear();
            foreach (ConfigNode n in node.GetNodes("LANGUAGE"))
            {
                var r = new LanguageRecord { id = n.GetValue("id") };
                if (string.IsNullOrEmpty(r.id)) continue;
                n.TryGetValue("points", ref r.points); n.TryGetValue("stageReached", ref r.stageReached);
                n.TryGetValue("day", ref r.day); n.TryGetValue("sessionsToday", ref r.sessionsToday); n.TryGetValue("sessions", ref r.sessions);
                r.firstSpeaker = n.GetValue("firstSpeaker") ?? "";
                Records[r.id] = r;
            }
        }

        public override void OnSave(ConfigNode node)
        {
            foreach (var r in Records.Values)
            {
                ConfigNode n = node.AddNode("LANGUAGE");
                n.AddValue("id", r.id); n.AddValue("points", r.points); n.AddValue("stageReached", r.stageReached);
                n.AddValue("day", r.day); n.AddValue("sessionsToday", r.sessionsToday); n.AddValue("sessions", r.sessions);
                n.AddValue("firstSpeaker", r.firstSpeaker);
            }
        }
    }

    /// <summary>
    /// Late-game EVA cargo part: a handheld translator. Carried in a kerbal's inventory it speeds up
    /// language sessions and lets any kerbal (not only the required trait) make progress.
    /// </summary>
    public class ModuleXenoCommunicator : PartModule
    {
        [KSPField] public float progressMultiplier = 3f;    // comprehension per session
        [KSPField] public float speedMultiplier = 3f;       // sessions this many times shorter
        [KSPField] public int levelBonus = 2;               // counts as this many levels higher for stage gates and rate
        [KSPField] public float untrainedFactor = 0.5f;     // rate for kerbals without the required trait
        [KSPField] public int sessionsPerDay = 6;           // daily limit while one is carried
        [KSPField] public float recordingScience = 4f;      // Xenolinguistic Recording per session

        public override string GetInfo()
        {
            return string.Format("<b>Carried on EVA (inventory):</b>\n- Language sessions {0:0.#}x faster\n- {1:0.#}x comprehension per session\n- Counts as +{2} experience levels for language stages\n- Any kerbal can make progress ({3:P0} of a trained linguist)\n- Up to {4} sessions per local day\n- Records each session as science",
                speedMultiplier, progressMultiplier, levelBonus, untrainedFactor, sessionsPerDay);
        }
    }

    /// <summary>Added to every EVA kerbal (ModuleManager): converse with a sapient species to decipher its language.</summary>
    public class ModuleXenoConverse : PartModule
    {
        [KSPField(guiActive = false, guiName = "Language")]
        public string languageStatus = "";

        CreatureController partner;
        LanguageDef lang;
        ModuleXenoCommunicator comm;
        float progress, duration, phraseTimer, uiTimer;
        ScreenMessage progressMsg;
        static readonly System.Random rnd = new System.Random();

        ProtoCrewMember Crew { get { return part.protoModuleCrew != null && part.protoModuleCrew.Count > 0 ? part.protoModuleCrew[0] : null; } }

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (HighLogic.LoadedSceneIsFlight) progressMsg = new ScreenMessage("", 1.2f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>The communicator in this kerbal's inventory, if any.</summary>
        ModuleXenoCommunicator Communicator()
        {
            try
            {
                var inv = part.FindModuleImplementing<ModuleInventoryPart>();
                if (inv == null) return null;
                foreach (string pn in inv.InventoryPartsList)
                {
                    AvailablePart ap = PartLoader.getPartInfoByName(pn);
                    if (ap == null || ap.partPrefab == null) continue;
                    var m = ap.partPrefab.FindModuleImplementing<ModuleXenoCommunicator>();
                    if (m != null) return m;
                }
            }
            catch (Exception e) { XenoLog.Dbg("Inventory check failed: " + e.Message); }
            return null;
        }

        CreatureController NearestSpeaker(double maxDist, out LanguageDef d, out double dist)
        {
            d = null; dist = double.MaxValue; CreatureController best = null;
            var sp = XenoSpawner.Instance;
            if (sp == null || XenoLanguages.All.Count == 0) return null;
            Vector3d me = vessel.GetWorldPos3D();
            foreach (var c in sp.Creatures)
            {
                if (c == null || c.body != vessel.mainBody || c.state == CreatureState.Underground) continue;
                LanguageDef ld = XenoLanguages.For(c.def);
                if (ld == null) continue;
                double dd = (c.WorldPos - me).magnitude;
                if (dd <= maxDist && dd < dist) { dist = dd; best = c; d = ld; }
            }
            return best;
        }

        int EffectiveLevel(ModuleXenoCommunicator m)
        {
            ProtoCrewMember k = Crew;
            return (k != null ? k.experienceLevel : 0) + (m != null ? m.levelBonus : 0);
        }

        bool Trained(LanguageDef d)
        {
            ProtoCrewMember k = Crew;
            return string.IsNullOrEmpty(d.requiredTrait) || (k != null && string.Equals(k.trait, d.requiredTrait, StringComparison.OrdinalIgnoreCase));
        }

        [KSPEvent(guiActive = true, guiName = "Converse", active = false)]
        public void Converse()
        {
            if (partner != null) { EndSession("Conversation ended."); return; }
            LanguageDef d; double dist;
            CreatureController c = NearestSpeaker(60, out d, out dist);
            if (c == null) { Msg("Nobody here to talk to."); return; }
            if (dist > d.range) { Msg(string.Format("Walk closer first ({0:F0} m; conversations need {1:F0} m).", dist, d.range)); return; }
            if (c.state == CreatureState.Flee) { Msg("They are keeping their distance. Wait for them to calm down."); return; }
            if (c.state == CreatureState.Sleep) { Msg("They are asleep. Let them be until morning."); return; }
            if (c.IsVillager && !c.AtWork) { Msg("They are on their way home for the night, and only wave."); return; }
            var ts = XenoTradeState.Instance;
            if (ts != null && c.homeLair != null && ts.Angry(c.homeLair.def.name)) { Msg("They turn their backs, tendrils flat. Nobody in this town will talk to thieves - not for a few days."); return; }
            if (c.Provoked) { Msg("This one is not in the mood for talking!"); return; }
            var sc = XenoLinguistics.Instance;
            if (sc == null) return;
            LanguageRecord r = sc.Rec(d);
            double day = d.DayIndex(Planetarium.GetUniversalTime());
            if (r.day != day) { r.day = day; r.sessionsToday = 0; r.spokeToday.Clear(); }
            comm = Communicator();
            int limit = comm != null ? Math.Max(d.sessionsPerDay, comm.sessionsPerDay) : d.sessionsPerDay;
            if (r.sessionsToday >= limit)
            {
                Msg(string.Format("The {0} have had enough of strangers for today ({1} conversations). Try again tomorrow.", c.def.displayName, limit));
                return;
            }
            // meeting them counts as observing them
            var scen = XenoScenario.Instance;
            string who = Crew != null ? Crew.name : vessel.vesselName;
            if (scen != null && !scen.IsDiscovered(c.def))
                scen.RecordObservation(c.def, who, ScienceUtil.GetBiomedisplayName(vessel.mainBody, Geo.Biome(vessel.mainBody, vessel.latitude, vessel.longitude)));
            partner = c; lang = d; progress = 0f; phraseTimer = 2f;
            int lvl = EffectiveLevel(comm);
            duration = d.sessionTime / (1f + 0.25f * lvl) / (comm != null ? Mathf.Max(1f, comm.speedMultiplier) : 1f);
            Msg(comm != null ? "The communicator chirps and starts listening..." : who + " greets the " + c.def.displayName + " and starts to listen.");
        }

        static void Msg(string s, float t = 4f) { ScreenMessages.PostScreenMessage(s, t, ScreenMessageStyle.UPPER_CENTER); }

        void EndSession(string why)
        {
            partner = null; lang = null;
            if (progressMsg != null) ScreenMessages.RemoveMessage(progressMsg);
            if (!string.IsNullOrEmpty(why)) Msg(why, 3f);
        }

        void SayPhrase()
        {
            var sc = XenoLinguistics.Instance;
            if (lang == null || sc == null) return;
            int reached = lang.StageAt(sc.Points(lang));
            // mostly phrases from reached stages (translated), sometimes one from the next stage (not yet)
            int pick = Math.Min(lang.stages.Count - 1, reached + (rnd.NextDouble() < 0.35 ? 1 : 0));
            if (pick < 0) pick = 0;
            int lo = Math.Max(0, pick - 2);
            int si = lo + rnd.Next(pick - lo + 1);
            var st = lang.stages[si];
            if (st.phrases.Count == 0) return;
            var ph = st.phrases[rnd.Next(st.phrases.Count)];
            bool known = si <= reached && !string.IsNullOrEmpty(ph.Value);
            ScreenMessages.PostScreenMessage("<color=#8FE3D0><i>\"" + ph.Key + "\"</i></color>" + (known ? "  <color=#C8C8C8>(" + ph.Value + ")</color>" : "  <color=#808080>(?)</color>"),
                5f, ScreenMessageStyle.UPPER_LEFT);
        }

        void CompleteSession()
        {
            CreatureController c = partner; LanguageDef d = lang;
            EndSession(null);
            var sc = XenoLinguistics.Instance;
            if (sc == null || d == null) return;
            LanguageRecord r = sc.Rec(d);
            ModuleXenoCommunicator m = comm;
            int lvl = EffectiveLevel(m);
            bool trained = Trained(d);
            string who = Crew != null ? Crew.name : vessel.vesselName;
            r.sessionsToday++; r.sessions++;
            if (string.IsNullOrEmpty(r.firstSpeaker)) r.firstSpeaker = who;

            float gain = d.pointsPerSession * (1f + 0.5f * lvl);
            if (m != null) gain *= m.progressMultiplier;
            if (!trained) gain *= m != null ? m.untrainedFactor : 0f;
            int cid = c != null ? c.GetInstanceID() : 0;
            if (!r.spokeToday.Add(cid)) gain *= d.repeatFactor;
            // a Vael primer (a wax tablet of lessons bought at a market) helps
            GoodDef primer = null;
            var inv = XenoTrade.Inventory(part);
            if (inv != null) foreach (var g in XenoTrade.Goods.Values) if (g.utility == "primer" && XenoTrade.Count(inv, g.part) > 0) { primer = g; break; }
            if (primer != null && gain > 0f) gain *= 1f + primer.primerBonus;

            if (gain <= 0f)
            {
                Msg(string.Format("{0} trades gestures and names with the {1}, but only a {2} could make sense of it - or someone carrying a communicator.", who, c != null ? c.def.displayName : "locals", d.requiredTrait), 6f);
                return;
            }
            // special speakers (an astronomer, philosophers) have things to tell you once you can follow them
            float bonus = XenoDialogues.OnSession(this, c, d, who);
            Advance(this, d, gain * (1f + bonus), lvl, m != null, who, m);
        }

        /// <summary>Adds comprehension (respecting stage gates), announces breakthroughs, files their science and hands over stage gifts.
        /// Used by conversations and by studying a settlement's writings (ModuleXenoSettlement).</summary>
        public static void Advance(PartModule pm, LanguageDef d, float gain, int lvl, bool hasComm, string who, ModuleXenoCommunicator m = null)
        {
            var sc = XenoLinguistics.Instance;
            if (sc == null || d == null || gain <= 0f) return;
            LanguageRecord r = sc.Rec(d);
            if (string.IsNullOrEmpty(r.firstSpeaker)) r.firstSpeaker = who;
            float before = r.points, target = Mathf.Min(100f, before + gain);
            string blocked = null;
            for (int i = 0; i < d.stages.Count; i++)
            {
                var s = d.stages[i];
                if (s.at <= before + 1e-3f || s.at > target) continue;
                if (lvl < s.minLevel) blocked = string.Format("Further progress ({0}) needs a level {1} {2}{3}.", s.displayName, s.minLevel, d.requiredTrait, hasComm ? "" : " or a communicator");
                else if (s.requiresSurvey && !XenoLanguages.SettlementSurveyed(d)) blocked = string.Format("To reach {0}, survey one of their settlements first: the inscriptions are the key.", s.displayName);
                if (blocked != null) { target = Mathf.Max(before, s.at - 0.5f); break; }
            }
            r.points = target;
            int reachedBefore = r.stageReached;
            int reached = d.StageAt(r.points);
            Msg(string.Format("<color=#8FE3D0>{0}: comprehension {1:F0}%</color>", d.displayName, r.points), 5f);
            if (blocked != null) Msg(blocked, 7f);

            Vessel vessel = pm.vessel;
            string biome = Geo.Biome(vessel.mainBody, vessel.latitude, vessel.longitude);
            if (m != null && m.recordingScience > 0f)
                XenoScience.Collect(pm, "xenoLinguistics", d.name + "_rec" + Math.Max(0, reached), d.displayName + " recording", m.recordingScience, biome,
                    "Hours of " + d.displayName + " speech with the speaker's crown postures on video, phrase-matched by the communicator.", "Recording stored");

            for (int i = reachedBefore + 1; i <= reached; i++)
            {
                var s = d.stages[i];
                r.stageReached = i;
                string body = "<b>" + d.displayName + ": " + s.displayName + "</b>\n\n" + s.text;
                if (s.phrases.Count > 0)
                    body += "\n\n" + string.Join("\n", s.phrases.Select(p => "<i>" + p.Key + "</i> - " + p.Value).ToArray());
                if (KSP.UI.Screens.MessageSystem.Instance != null)
                    KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message(
                        (i == d.stages.Count - 1 ? "Language deciphered: " : "Language breakthrough: ") + d.displayName, body,
                        KSP.UI.Screens.MessageSystemButton.MessageButtonColor.BLUE, KSP.UI.Screens.MessageSystemButton.ButtonIcons.ACHIEVE));
                Msg("<color=#7CFC9A>Breakthrough: " + s.displayName + "</color>", 6f);
                if (s.science > 0f)
                    XenoScience.Collect(pm, "xenoLinguistics", d.name + "_" + s.name, d.displayName + ": " + s.displayName, s.science, biome, s.text, "Linguistic notes stored");
                if (!string.IsNullOrEmpty(s.gift))
                {
                    var g = XenoTrade.Good(s.gift);
                    int n = XenoTrade.Add(XenoTrade.Inventory(pm.part), s.gift, s.giftCount);
                    if (n > 0)
                    {
                        Msg(string.Format("<color=#FFD070>They press {0} {1} into {2}'s hands. \"Ena tahl, ena sul\" - a gift, and a debt.</color>", n, g != null ? g.displayName + (n > 1 ? "s" : "") : s.gift, who), 7f);
                        XenoTrade.OnAcquired(g, vessel, who);
                    }
                }
            }
            if (reached > reachedBefore && XenoScenario.Instance != null) XenoScenario.Instance.Recompute(true);
        }

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.isEVA) return;

            if (partner != null)
            {
                if (partner == null || partner.gameObject == null) { EndSession("They walked off."); return; }
                double dist = (partner.WorldPos - vessel.GetWorldPos3D()).magnitude;
                if (dist > lang.holdRange) { EndSession("Too far away - the conversation is lost."); return; }
                if (partner.state == CreatureState.Flee) { EndSession("Something startled them. The conversation is over."); return; }
                partner.HoldForConversation(Geo.Bearing(partner.body, partner.lat, partner.lon, vessel.latitude, vessel.longitude), 1.5f);
                progress += TimeWarp.deltaTime;
                phraseTimer -= TimeWarp.deltaTime;
                if (phraseTimer <= 0f) { phraseTimer = Mathf.Clamp(duration / 4f, 3f, 9f); SayPhrase(); }
                progressMsg.message = string.Format("Conversing with the {0}: {1:P0}", partner.def.displayName, Mathf.Clamp01(progress / Mathf.Max(1f, duration)));
                ScreenMessages.PostScreenMessage(progressMsg);
                if (progress >= duration) CompleteSession();
            }

            uiTimer -= Time.deltaTime;
            if (uiTimer > 0f) return;
            uiTimer = 0.5f;
            LanguageDef d; double dd;
            CreatureController c = NearestSpeaker(60, out d, out dd);
            var ev = Events["Converse"];
            if (partner != null) { ev.active = true; ev.guiName = "End Conversation"; return; }
            ev.active = c != null;
            Fields["languageStatus"].guiActive = c != null;
            if (c == null) return;
            bool known = XenoScenario.Instance != null && XenoScenario.Instance.IsDiscovered(c.def);
            string nm = known ? c.def.displayName : "the strangers";
            ev.guiName = dd <= d.range ? "Converse with " + nm : string.Format("Converse (walk closer: {0:F0} m)", dd);
            var sc = XenoLinguistics.Instance;
            languageStatus = sc == null ? "" : string.Format("{0} {1:F0}%{2}", d.displayName, sc.Points(d), Communicator() != null ? " [communicator]" : "");
        }
    }

    /// <summary>Field Guide section for a species that speaks a language.</summary>
    public static class LanguageUI
    {
        public static void Draw(LifeformDef l, GUIStyle wrap, GUIStyle small)
        {
            LanguageDef d = XenoLanguages.For(l);
            var sc = XenoLinguistics.Instance;
            if (d == null || sc == null) return;
            float pts = sc.Points(d);
            int reached = d.StageAt(pts);
            GUILayout.Space(UiScale.Px(6));
            GUILayout.Label(string.Format("<b>Language:</b> {0}  -  {1:F0}% understood{2}", d.displayName, pts,
                reached >= 0 ? " (" + d.stages[reached].displayName + ")" : ""), small);
            if (reached + 1 < d.stages.Count)
            {
                var nx = d.stages[reached + 1];
                GUILayout.Label(string.Format("<color=#A0A0A0>Next: {0} at {1:F0}% (needs a level {2} {3}{4})</color>", nx.displayName, nx.at, nx.minLevel, d.requiredTrait,
                    nx.requiresSurvey ? " and a surveyed settlement" : ""), small);
            }
            else GUILayout.Label("<color=#7CFC9A>Fully deciphered.</color>", small);
            for (int i = 0; i <= reached; i++)
            {
                var s = d.stages[i];
                if (!string.IsNullOrEmpty(s.text)) GUILayout.Label("<b>" + s.displayName + ".</b> " + s.text, wrap);
            }
        }
    }

    public partial class CreatureController
    {
        public float convoHold;
        double convoBearing;

        /// <summary>Stop, face the speaker and stay put for this many seconds (renewed every frame by ModuleXenoConverse).</summary>
        public void HoldForConversation(double bearing, float seconds)
        {
            convoHold = seconds; convoBearing = bearing;
        }

        bool ThinkConversation(float dt)
        {
            if (convoHold <= 0f || airborne || def.sessile) return false;
            convoHold -= dt;
            if (state == CreatureState.Sleep || state == CreatureState.Wander || state == CreatureState.Follow || state == CreatureState.Approach || state == CreatureState.Idle)
                state = CreatureState.Alert;
            if (state != CreatureState.Alert) return false;   // fleeing / attacking: the conversation code ends the session
            targetHeading = convoBearing; targetSpeed = 0f;
            return true;
        }
    }
}
