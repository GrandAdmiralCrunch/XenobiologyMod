using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>A living animal at the Xenozoo.</summary>
    public class ZooResident
    {
        public string id, species, enclosure = "";   // enclosure "" = quarantine
        public string origin = "", caughtBy = "";
        public double arrivedUT, lastStudyUT = -1e12, bornUT = -1, matureUT = -1;
        public float wellbeing = 70f, lowDays;
        public LifeformDef Def { get { LifeformDef d; return species != null && XenoDatabase.Lifeforms.TryGetValue(species, out d) ? d : null; } }
        public bool InQuarantine { get { return string.IsNullOrEmpty(enclosure); } }
    }

    /// <summary>
    /// The Xenozoo save state: facility level, residents, keepers and the running economy.
    /// Upkeep and visitors only exist in career; sandbox has every level and no upkeep.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION, GameScenes.EDITOR)]
    public partial class ZooScenario : ScenarioModule
    {
        public static ZooScenario Instance { get; private set; }
        public static event Action OnChanged;          // residents, level or site changed (facility rebuilds placards / spawns)

        public int level = 1;
        public readonly List<ZooResident> Residents = new List<ZooResident>();
        public readonly List<string> Keepers = new List<string>();
        public readonly HashSet<string> Exhibited = new HashSet<string>();   // species that earned their first-exhibit bonus
        public double lastTickUT = -1;
        public double visitorsToday, upkeepToday, incomeTotal, upkeepTotal;
        public bool upkeepEnabled = true, visitorsEnabled = true;
        public int feedingShows;                        // live-prey feeding shows staged (story contracts)

        // persisted site (found once per save so the zoo never moves)
        public bool siteKnown;
        public double siteLat, siteLon, siteHeading, siteAlt, penLat, penLon;

        static readonly System.Random rng = new System.Random();
        const int MaxDaysPerTick = 120;

        public static bool Sandbox { get { return HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX; } }
        public static bool Career { get { return HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode == Game.Modes.CAREER; } }
        public int Level { get { return Sandbox ? ZooDefs.Facility.MaxLevel : Mathf.Clamp(level, 1, ZooDefs.Facility.MaxLevel); } }
        public static double DaySeconds { get { try { return KSPUtil.dateTimeFormatter.Day; } catch { return 21600; } } }

        /// <summary>True when Xenozoo is turned off in the settings: the module does nothing, and any zoo already in
        /// the save is written back exactly as it was loaded, so turning the setting on again restores it.</summary>
        bool dormant;
        ConfigNode dormantData;

        public override void OnAwake()
        {
            base.OnAwake();
            if (HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX) RegisterExperience();   // keeper XP in the roster stays valid even while the zoo is off
            if (!XenoSettings.XenozooEnabled) { dormant = true; return; }
            Instance = this;
            ZooDefs.Ensure();
            GameEvents.onVesselRecovered.Add(OnVesselRecovered);
        }

        void OnDestroy()
        {
            if (dormant) return;
            GameEvents.onVesselRecovered.Remove(OnVesselRecovered);
            if (Instance == this) Instance = null;
        }

        public static void Changed()
        {
            if (Instance != null) ZooRoster.Sync(Instance.Keepers, true, false);      // keepers are Assigned to the zoo in the crew roster
            if (OnChanged != null) try { OnChanged(); } catch (Exception e) { XenoLog.Error("Zoo OnChanged: " + e); }
        }

        // ================================================================== queries

        public IEnumerable<ZooResident> In(string enclosureId) { return Residents.Where(r => r.enclosure == enclosureId); }
        public IEnumerable<ZooResident> Quarantine { get { return Residents.Where(r => r.InQuarantine); } }
        public bool Unlocked(ZooEnclosureDef e)
        {
            if (e.level > Level) return false;
            if (e.kind != ZooKind.SeaPen) return true;
            return Level >= ZooDefs.Facility.tunnelLevel && (!siteKnown || !double.IsNaN(penLat));   // no deep water found: no sea pen
        }

        public static int LivingCount(string species)
        {
            return Instance == null ? 0 : Instance.Residents.Count(r => r.species == species);
        }

        public int SpeciesCount { get { return Residents.Where(r => !r.InQuarantine).Select(r => r.species).Distinct().Count(); } }

        /// <summary>The species an enclosure holds (one species per enclosure), or null when empty.</summary>
        public LifeformDef SpeciesIn(string enclosureId)
        {
            var r = Residents.FirstOrDefault(x => x.enclosure == enclosureId);
            return r != null ? r.Def : null;
        }

        /// <summary>null if this species could move in here now, else why not.</summary>
        public string WhyNotHere(LifeformDef d, ZooEnclosureDef e)
        {
            if (!Unlocked(e)) return "Opens at facility level " + Math.Max(e.level, e.kind == ZooKind.SeaPen ? ZooDefs.Facility.tunnelLevel : 1) + ".";
            string why = ZooDefs.WhyNot(d, e);
            if (why != null) return why;
            var cur = In(e.id).ToList();
            if (cur.Count > 0)
            {
                var other = cur[0].Def;
                if (other != null && (other.adultDef ?? other) != (d.adultDef ?? d))     // one species per enclosure (young and adults together)
                    return "Already houses the " + other.displayName + ".";
                if (other == null && cur[0].species != d.name) return "Occupied.";
            }
            if (cur.Count >= e.capacity) return "Full.";
            return null;
        }

        public ZooEnclosureDef FindEnclosureFor(LifeformDef d)
        {
            ZooEnclosureDef best = null; int bestScore = int.MaxValue;
            foreach (var e in ZooDefs.Facility.enclosures)
            {
                if (WhyNotHere(d, e) != null) continue;
                int score = ZooDefs.Preference(d, e) + (In(e.id).Any() ? -50 : 0);   // join the herd first
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        // ================================================================== arrivals and departures

        /// <summary>A live animal arrives. Goes to the best enclosure, else quarantine, else nowhere (returns null).</summary>
        public ZooResident Deposit(LifeformDef d, string origin, string caughtBy, out string message, bool silent = false)
        {
            message = null;
            if (d == null) return null;
            var e = FindEnclosureFor(d);
            if (e == null && Quarantine.Count() >= ZooDefs.Facility.quarantineSlots)
            {
                string why = ZooDefs.Facility.enclosures.Select(x => WhyNotHere(d, x)).FirstOrDefault(w => w != null);
                message = string.Format("No room at the Xenozoo for the {0} ({1}), and quarantine is full.", d.displayName, why ?? "no enclosure");
                return null;
            }
            var r = new ZooResident
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 10), species = d.name, enclosure = e != null ? e.id : "",
                origin = origin ?? "", caughtBy = caughtBy ?? "", arrivedUT = Planetarium.GetUniversalTime(), wellbeing = 70f
            };
            Residents.Add(r);
            EnsureDiscovered(d, caughtBy);
            if (e != null)
            {
                message = string.Format("The {0} moves into the {1}.", d.displayName, e.displayName);
                FirstExhibit(d, silent);
            }
            else
            {
                string why = ZooDefs.Facility.enclosures.Select(x => WhyNotHere(d, x)).FirstOrDefault(w => w != null);
                message = string.Format("The {0} is held in quarantine: no suitable enclosure yet ({1}).", d.displayName, why ?? "upgrade the zoo");
            }
            XenoLog.Info("Xenozoo: " + message);
            if (!silent) ScreenMessages.PostScreenMessage("<color=#9FE07F>" + message + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            Changed();
            return r;
        }

        /// <summary>An animal at the zoo is a catalogued species (sandbox stock may never have been seen in the wild).</summary>
        static void EnsureDiscovered(LifeformDef d, string by)
        {
            var x = XenoScenario.Instance;
            if (x == null || d == null || x.IsDiscovered(d)) return;
            try { x.RecordObservation(d, string.IsNullOrEmpty(by) ? "Xenozoo keepers" : by, "Xenozoo"); }
            catch (Exception e) { XenoLog.Warn("Zoo discovery record failed: " + e.Message); }
        }

        void FirstExhibit(LifeformDef d, bool silent)
        {
            if (!Exhibited.Add(d.name)) return;
            Arrival(d, silent);
            float sci = d.scienceValue * 1.5f;
            float rep = 3f + d.size;
            string msg = "First " + d.displayName + " on exhibit";
            if (ResearchAndDevelopment.Instance != null && !Sandbox)
            {
                ResearchAndDevelopment.Instance.AddScience(sci, TransactionReasons.ScienceTransmission);
                msg += string.Format(": +{0:F0} science", sci);
            }
            if (Career && Reputation.Instance != null) { Reputation.Instance.AddReputation(rep, TransactionReasons.Progression); msg += string.Format(", +{0:F0} reputation", rep); }
            if (!silent) ScreenMessages.PostScreenMessage("<color=#C8E08A>" + msg + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
        }

        /// <summary>Takes a resident out of the zoo (released, died, eaten, moved away).</summary>
        public void Remove(ZooResident r, string why)
        {
            if (r == null || !Residents.Remove(r)) return;
            XenoLog.Info("Xenozoo: " + r.species + " removed (" + why + ")");
            if (XenoScenario.IsExtinct(r.species) && LivingCount(r.species) == 0)
            {
                var d = r.Def;
                string name = d != null ? d.displayName : r.species;
                string msg = "The last " + name + " has died in captivity. Nothing of the species remains anywhere.";
                ScreenMessages.PostScreenMessage("<color=#E0C090>" + msg + "</color>", 10f, ScreenMessageStyle.UPPER_CENTER);
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "xenoZooLast", "Extinct", msg, "Close", false, HighLogic.UISkin);
            }
            Changed();
        }

        public bool Move(ZooResident r, ZooEnclosureDef e, out string why)
        {
            why = WhyNotHere(r.Def, e);
            if (why != null) return false;
            r.enclosure = e.id;
            FirstExhibit(r.Def, false);
            Changed();
            return true;
        }

        /// <summary>A predator's live-prey feed: takes one animal of a species it eats from elsewhere in the zoo.</summary>
        public ZooResident TakeFeeder(LifeformDef predator, string predatorEnclosure)
        {
            var pool = Residents.Where(r => r.enclosure != predatorEnclosure && !r.InQuarantine && ZooDefs.Preys(predator, r.Def)).ToList();
            // never the last of a kind: only from enclosures with two or more
            var feeder = pool.Where(r => pool.Count(x => x.species == r.species) >= 2).OrderBy(r => r.wellbeing).FirstOrDefault();
            if (feeder == null) return null;
            Residents.Remove(feeder);
            Changed();
            return feeder;
        }

        public IEnumerable<LifeformDef> PreyAvailable(LifeformDef predator, string predatorEnclosure)
        {
            var pool = Residents.Where(r => r.enclosure != predatorEnclosure && !r.InQuarantine && ZooDefs.Preys(predator, r.Def)).ToList();
            return pool.Where(r => pool.Count(x => x.species == r.species) >= 2).Select(r => r.Def).Distinct();
        }

        public void Fed(string enclosureId, float boost)
        {
            foreach (var r in In(enclosureId)) r.wellbeing = Mathf.Min(100f, r.wellbeing + boost);
        }

        // ================================================================== study and keepers

        public double StudyCooldown { get { return DaySeconds * 10; } }

        public bool CanStudy(ZooResident r) { return Planetarium.GetUniversalTime() - r.lastStudyUT >= StudyCooldown && !r.InQuarantine; }

        public float Study(ZooResident r)
        {
            var d = r.Def; if (d == null || !CanStudy(r)) return 0f;
            // every resident of the species counts as studied
            foreach (var x in Residents.Where(x => x.species == r.species)) x.lastStudyUT = Planetarium.GetUniversalTime();
            int keeperLvl = KeeperCrew().Select(c => c.experienceLevel).DefaultIfEmpty(0).Max();
            float sci = d.scienceValue * 0.25f * (1f + 0.2f * keeperLvl) * Mathf.Lerp(0.5f, 1f, r.wellbeing / 100f);
            if (ResearchAndDevelopment.Instance != null && !Sandbox) ResearchAndDevelopment.Instance.AddScience(sci, TransactionReasons.ScienceTransmission);
            if (XenoScenario.Instance != null)
            {
                SpeciesRecord rec;
                if (XenoScenario.Instance.Species.TryGetValue(d.name, out rec)) rec.observations++;
            }
            ScreenMessages.PostScreenMessage(string.Format("<color=#9FE07F>Behaviour study: {0}{1}</color>", d.displayName,
                Sandbox || ResearchAndDevelopment.Instance == null ? "" : string.Format(" (+{0:F1} science)", sci)), 5f, ScreenMessageStyle.UPPER_CENTER);
            AdvanceResearch(d);                                    // the Field Guide learns more (ZooResearch.cs)
            return sci;
        }

        public int KeeperSlots { get { var L = ZooDefs.Facility.Level(Level); return L != null ? L.keeperSlots : 2; } }

        public IEnumerable<ProtoCrewMember> KeeperCrew()
        {
            var roster = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.CrewRoster : null;
            if (roster == null) yield break;
            foreach (string k in Keepers)
            {
                ProtoCrewMember c = roster[k];
                if (c != null && c.rosterStatus != ProtoCrewMember.RosterStatus.Dead && c.rosterStatus != ProtoCrewMember.RosterStatus.Missing) yield return c;
            }
        }

        public IEnumerable<ProtoCrewMember> HireableKeepers()
        {
            var roster = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.CrewRoster : null;
            if (roster == null) yield break;
            foreach (ProtoCrewMember c in roster.Crew)
                if (c.rosterStatus == ProtoCrewMember.RosterStatus.Available && c.experienceTrait != null && c.experienceTrait.TypeName == "Scientist" && !Keepers.Contains(c.name))
                    yield return c;
        }

        /// <summary>Enclosures a keeper looks after (three each). Uncovered enclosures slowly lose wellbeing.</summary>
        public int CoveredEnclosures { get { return Sandbox ? 999 : KeeperCrew().Count() * 3; } }

        // ================================================================== upgrades

        public bool CanUpgrade(out string cost, out string why)
        {
            cost = ""; why = null;
            var next = ZooDefs.Facility.Level(Level + 1);
            if (next == null) { why = "Fully upgraded."; return false; }
            if (Sandbox) { why = "Sandbox: every level is open."; return false; }
            if (Career)
            {
                cost = next.funds.ToString("N0") + " funds";
                if (Funding.Instance == null || Funding.Instance.Funds < next.funds) { why = "Not enough funds."; return false; }
                return true;
            }
            cost = next.science.ToString("F0") + " science";
            if (ResearchAndDevelopment.Instance == null || ResearchAndDevelopment.Instance.Science < next.science) { why = "Not enough science."; return false; }
            return true;
        }

        public void Upgrade()
        {
            string c, why;
            if (!CanUpgrade(out c, out why)) return;
            var next = ZooDefs.Facility.Level(Level + 1);
            if (Career) Funding.Instance.AddFunds(-next.funds, TransactionReasons.StructureConstruction);
            else ResearchAndDevelopment.Instance.AddScience(-next.science, TransactionReasons.StructureConstruction);
            level = next.level;
            ScreenMessages.PostScreenMessage("<color=#9FE07F>" + ZooDefs.Facility.title + " upgraded: " + next.name + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            // quarantine moves into the new enclosures
            foreach (var r in Quarantine.ToList())
            {
                var e = r.Def != null ? FindEnclosureFor(r.Def) : null;
                if (e != null) { r.enclosure = e.id; FirstExhibit(r.Def, false); }
            }
            Changed();
        }

        // ================================================================== time

        void Update()
        {
            if (dormant) return;
            if (!HighLogic.LoadedSceneIsFlight && HighLogic.LoadedScene != GameScenes.SPACECENTER && HighLogic.LoadedScene != GameScenes.TRACKSTATION) return;
            if (!XenoDatabase.Loaded) return;
            double now = Planetarium.GetUniversalTime();
            if (lastTickUT < 0) { lastTickUT = now; return; }
            double day = DaySeconds;
            if (now - lastTickUT < day * 0.05) return;                  // ~ every 18 game minutes
            double days = (now - lastTickUT) / day;
            lastTickUT = now;
            if (days > MaxDaysPerTick) days = MaxDaysPerTick;           // a long absence is capped
            Tick((float)days);
        }

        /// <summary>Advances the zoo by `days` (fractional) game days.</summary>
        public void Tick(float days)
        {
            if (days <= 0f) return;
            bool changed = false;
            int covered = CoveredEnclosures, n = 0;
            var enclosuresInUse = Residents.Where(r => !r.InQuarantine).Select(r => r.enclosure).Distinct().ToList();
            var uncovered = new HashSet<string>(enclosuresInUse.Skip(covered));
            foreach (var r in Residents.ToList())
            {
                var d = r.Def;
                if (d == null) continue;
                float target = TargetWellbeing(r, d, uncovered.Contains(r.enclosure));
                float step = 12f * days;
                r.wellbeing = Mathf.MoveTowards(r.wellbeing, target, step);
                if (r.wellbeing < 15f) r.lowDays += days; else r.lowDays = Mathf.Max(0f, r.lowDays - days);
                if (r.lowDays > 6f && !Sandbox)
                {
                    ScreenMessages.PostScreenMessage("<color=#FF8060>Xenozoo: the " + d.displayName + " has died.</color>", 8f, ScreenMessageStyle.UPPER_CENTER);
                    Remove(r, "poor wellbeing"); changed = true; continue;
                }
                // juveniles grow up
                if (r.matureUT > 0 && Planetarium.GetUniversalTime() >= r.matureUT && d.adultDef != null)
                {
                    r.species = d.adultDef.name; r.matureUT = -1; changed = true;
                    ScreenMessages.PostScreenMessage("<color=#C8E08A>Xenozoo: a young " + d.displayName + " has grown into a " + d.adultDef.displayName + ".</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
                }
                n++;
            }
            changed |= Breed(days);
            Economy(days);
            KeeperService(days);
            if (changed) Changed();
        }

        float TargetWellbeing(ZooResident r, LifeformDef d, bool uncovered)
        {
            if (r.InQuarantine) return 35f;
            float t = 92f;
            int sameHere = Residents.Count(x => x.enclosure == r.enclosure);
            if (ZooDefs.Social(d) && sameHere < 2) t -= 22f;                         // a herd animal alone
            if (uncovered) t -= 18f;                                                  // no keeper
            var me = ZooDefs.Facility.Enclosure(r.enclosure);
            if (me != null)
            {
                foreach (var e in ZooDefs.Facility.enclosures)
                {
                    if (e.id == r.enclosure) continue;
                    var other = SpeciesIn(e.id);
                    if (other == null || !ZooDefs.Preys(other, d)) continue;
                    float dx = e.x - me.x, dz = e.z - me.z;
                    if (dx * dx + dz * dz < 75f * 75f) { t -= 15f; break; }              // a predator next door
                }
            }
            if (ZooDefs.IsPredator(d)) t -= 6f;                                       // hunters grow bored without feeding shows
            if (me != null && ZooDefs.Nocturnal(d) && me.kind != ZooKind.Nocturnal && me.kind != ZooKind.Dome && me.kind != ZooKind.Tank && me.kind != ZooKind.Vivarium)
                t -= 8f;                                                                  // a night animal on show in daylight
            return Mathf.Clamp(t, 5f, 100f);
        }

        bool Breed(float days)
        {
            bool any = false;
            foreach (var g in Residents.Where(r => !r.InQuarantine && r.matureUT < 0).GroupBy(r => r.enclosure + "|" + r.species).ToList())
            {
                var list = g.ToList();
                var d = list[0].Def; if (d == null || d.unique || !ZooDefs.Info(d).breeds) continue;
                var e = ZooDefs.Facility.Enclosure(list[0].enclosure); if (e == null) continue;
                if (list.Count < 2 || In(e.id).Count() >= e.capacity) continue;
                if (list.Count(x => x.wellbeing > 70f) < 2) continue;
                double chance = 1.0 - Math.Pow(1.0 - 0.03, days);   // ~3% per day per happy pair
                if (rng.NextDouble() > chance) continue;
                LifeformDef baby = d.juveniles.Count > 0 ? d.juveniles[0] : d;
                var r = new ZooResident
                {
                    id = Guid.NewGuid().ToString("N").Substring(0, 10), species = baby.name, enclosure = e.id, origin = "Born at the Xenozoo",
                    arrivedUT = Planetarium.GetUniversalTime(), bornUT = Planetarium.GetUniversalTime(), wellbeing = 85f
                };
                if (baby != d) r.matureUT = r.bornUT + ZooDefs.Info(d).matureDays * DaySeconds;
                Residents.Add(r);
                any = true;
                int nb; Born.TryGetValue(d.adultDef != null ? d.adultDef.name : d.name, out nb); Born[d.adultDef != null ? d.adultDef.name : d.name] = nb + 1;
                EnsureDiscovered(baby, "Xenozoo keepers");
                ScreenMessages.PostScreenMessage("<color=#C8E08A>Xenozoo: a " + baby.displayName + " has been born in the " + e.displayName + "!</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            }
            return any;
        }

        // ================================================================== recovery at KSC

        void OnVesselRecovered(ProtoVessel pv, bool quick)
        {
            if (pv == null) return;
            var arrived = new List<string>();
            try
            {
                foreach (ProtoPartSnapshot pps in pv.protoPartSnapshots)
                    foreach (ProtoPartModuleSnapshot pm in pps.modules)
                    {
                        if (pm.moduleName != "ModuleXenoContainment" || pm.moduleValues == null) continue;
                        bool isCryo = false; float reserve = 10f;
                        try
                        {
                            var info = PartLoader.getPartInfoByName(pps.partName);
                            var proto = info != null && info.partPrefab != null ? info.partPrefab.FindModuleImplementing<ModuleXenoContainment>() : null;
                            if (proto != null) { isCryo = proto.cryo; reserve = proto.reserveDays; }
                        }
                        catch (Exception swallowedEx) { XenoLog.Swallowed("ZooScenario:452", swallowedEx); }
                        bool survived = ModuleXenoContainment.SurvivedUnloaded(pm.moduleValues, isCryo, reserve);
                        if (!survived) arrived.Add("The specimens in the " + pps.partName + " did not survive the long trip unattended.");
                        foreach (ConfigNode sn in pm.moduleValues.GetNodes("SPECIMEN"))
                        {
                            bool alive = survived; sn.TryGetValue("alive", ref alive); alive &= survived;
                            LifeformDef d;
                            string sp = sn.GetValue("species");
                            if (!alive || sp == null || !XenoDatabase.Lifeforms.TryGetValue(sp, out d)) continue;
                            string origin = (d.celestialBody != null ? d.celestialBody.displayName.LocalizeRemoveGender() : d.body) + (string.IsNullOrEmpty(sn.GetValue("biome")) ? "" : ", " + sn.GetValue("biome"));
                            string msg;
                            Deposit(d, origin, sn.GetValue("catcher"), out msg, true);
                            arrived.Add(msg);
                        }
                    }
            }
            catch (Exception e) { XenoLog.Warn("Zoo recovery scan failed: " + e.Message); }
            if (arrived.Count == 0) return;
            if (KSP.UI.Screens.MessageSystem.Instance != null)
                KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message("Live specimens delivered to the Xenozoo",
                    string.Join("\n", arrived.ToArray()) + "\n\n(Recovery science is paid as usual.)",
                    KSP.UI.Screens.MessageSystemButton.MessageButtonColor.GREEN, KSP.UI.Screens.MessageSystemButton.ButtonIcons.ACHIEVE));
        }

        // ================================================================== sandbox tools

        /// <summary>Puts one fitting species in every empty unlocked enclosure. Prefers discovered species.</summary>
        public int AutoFill(bool includeUndiscovered, bool kerbinFirst)
        {
            int added = 0;
            var used = new HashSet<string>(Residents.Select(r => r.species));
            var scen = XenoScenario.Instance;
            var pool = XenoDatabase.Lifeforms.Values.Where(l => l.lifeStageOf == null && (includeUndiscovered || scen == null || scen.IsDiscovered(l)))
                .OrderBy(l => used.Contains(l.name) ? 1 : 0).ThenBy(l => kerbinFirst && l.celestialBody != FlightGlobals.GetHomeBody() ? 1 : 0).ThenBy(l => rng.Next()).ToList();
            foreach (var e in ZooDefs.Facility.enclosures)
            {
                if (!Unlocked(e) || In(e.id).Any()) continue;
                var d = pool.FirstOrDefault(l => !used.Contains(l.name) && ZooDefs.WhyNot(l, e) == null)
                     ?? pool.FirstOrDefault(l => ZooDefs.WhyNot(l, e) == null);
                if (d == null) continue;
                int n = ZooDefs.Social(d) ? Mathf.Clamp(d.maxGroup, 2, e.capacity) : 1;
                for (int i = 0; i < n; i++)
                    Residents.Add(new ZooResident { id = Guid.NewGuid().ToString("N").Substring(0, 10), species = d.name, enclosure = e.id, origin = "Sandbox", arrivedUT = Planetarium.GetUniversalTime(), wellbeing = 90f });
                used.Add(d.name); added += n;
                Exhibited.Add(d.name);
                EnsureDiscovered(d, "Sandbox");
            }
            if (added > 0) Changed();
            return added;
        }

        public bool AddDirect(LifeformDef d, ZooEnclosureDef e, out string why)
        {
            why = WhyNotHere(d, e);
            if (why != null) return false;
            Residents.Add(new ZooResident { id = Guid.NewGuid().ToString("N").Substring(0, 10), species = d.name, enclosure = e.id, origin = "Sandbox", arrivedUT = Planetarium.GetUniversalTime(), wellbeing = 90f });
            Exhibited.Add(d.name);
            Arrival(d, false);
            EnsureDiscovered(d, "Sandbox");
            Changed();
            return true;
        }

        public void ClearAll() { Residents.Clear(); Changed(); }

        // ================================================================== persistence

        public override void OnLoad(ConfigNode node)
        {
            ZooFeeding.Load(node);
            if (dormant)
            {
                dormantData = node.CreateCopy();
                ZooRoster.Sync(Keepers, true, true);
                ZooKerbals.Attendance(this);
                return;
            }
            ZooDefs.Ensure();
            Residents.Clear(); Keepers.Clear(); Exhibited.Clear();
            node.TryGetValue("level", ref level);
            node.TryGetValue("lastTickUT", ref lastTickUT);
            LoadAttendance(node);
            LoadKeeping(node);
            node.TryGetValue("upkeepEnabled", ref upkeepEnabled);
            node.TryGetValue("visitorsEnabled", ref visitorsEnabled);
            node.TryGetValue("incomeTotal", ref incomeTotal); node.TryGetValue("upkeepTotal", ref upkeepTotal);
            node.TryGetValue("feedingShows", ref feedingShows);
            node.TryGetValue("siteKnown", ref siteKnown);
            if (siteKnown)
            {
                node.TryGetValue("siteLat", ref siteLat); node.TryGetValue("siteLon", ref siteLon); node.TryGetValue("siteHeading", ref siteHeading);
                node.TryGetValue("siteAlt", ref siteAlt); node.TryGetValue("penLat", ref penLat); node.TryGetValue("penLon", ref penLon);
            }
            foreach (string s in node.GetValues("keeper")) Keepers.Add(s);
            foreach (string s in node.GetValues("exhibited")) Exhibited.Add(s);
            LoadResearch(node);
            foreach (ConfigNode n in node.GetNodes("RESIDENT"))
            {
                var r = new ZooResident { id = n.GetValue("id"), species = n.GetValue("species"), enclosure = n.GetValue("enclosure") ?? "" };
                if (string.IsNullOrEmpty(r.species)) continue;
                if (string.IsNullOrEmpty(r.id)) r.id = Guid.NewGuid().ToString("N").Substring(0, 10);
                r.origin = n.GetValue("origin") ?? ""; r.caughtBy = n.GetValue("caughtBy") ?? "";
                n.TryGetValue("arrivedUT", ref r.arrivedUT); n.TryGetValue("lastStudyUT", ref r.lastStudyUT);
                n.TryGetValue("bornUT", ref r.bornUT); n.TryGetValue("matureUT", ref r.matureUT);
                n.TryGetValue("wellbeing", ref r.wellbeing); n.TryGetValue("lowDays", ref r.lowDays);
                if (ZooDefs.Facility.Enclosure(r.enclosure) == null) r.enclosure = "";   // its enclosure was removed by a config change
                Residents.Add(r);
            }
            Changed();
            ZooRoster.Sync(Keepers, true, true);
            ZooKerbals.Attendance(this);      // today's attendance is known at once, not after the first tick
        }

        public override void OnSave(ConfigNode node)
        {
            if (dormant)
            {
                if (dormantData != null)
                {
                    foreach (ConfigNode.Value v in dormantData.values) if (v.name != "name" && v.name != "scene") node.AddValue(v.name, v.value);
                    foreach (ConfigNode n in dormantData.nodes) node.AddNode(n.CreateCopy());
                }
                return;
            }
            node.AddValue("level", level);
            ZooFeeding.Save(node);
            node.AddValue("lastTickUT", lastTickUT);
            node.AddValue("upkeepEnabled", upkeepEnabled);
            node.AddValue("visitorsEnabled", visitorsEnabled);
            node.AddValue("incomeTotal", incomeTotal); node.AddValue("upkeepTotal", upkeepTotal);
            node.AddValue("siteKnown", siteKnown);
            node.AddValue("feedingShows", feedingShows);
            SaveAttendance(node);
            SaveKeeping(node);
            if (siteKnown)
            {
                node.AddValue("siteLat", siteLat.ToString("R", CultureInfo.InvariantCulture)); node.AddValue("siteLon", siteLon.ToString("R", CultureInfo.InvariantCulture));
                node.AddValue("siteHeading", siteHeading); node.AddValue("siteAlt", siteAlt);
                node.AddValue("penLat", penLat.ToString("R", CultureInfo.InvariantCulture)); node.AddValue("penLon", penLon.ToString("R", CultureInfo.InvariantCulture));
            }
            foreach (string k in Keepers) node.AddValue("keeper", k);
            foreach (string s in Exhibited) node.AddValue("exhibited", s);
            SaveResearch(node);
            foreach (var r in Residents)
            {
                var n = node.AddNode("RESIDENT");
                n.AddValue("id", r.id); n.AddValue("species", r.species); n.AddValue("enclosure", r.enclosure);
                n.AddValue("origin", r.origin); n.AddValue("caughtBy", r.caughtBy);
                n.AddValue("arrivedUT", r.arrivedUT); n.AddValue("lastStudyUT", r.lastStudyUT);
                n.AddValue("bornUT", r.bornUT); n.AddValue("matureUT", r.matureUT);
                n.AddValue("wellbeing", r.wellbeing); n.AddValue("lowDays", r.lowDays);
            }
        }
    }
}
