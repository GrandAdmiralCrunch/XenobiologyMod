using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>The Xenozoo window: facility level and upgrades, enclosures and residents, keepers, the collection,
    /// and (sandbox / debug) tools to stock the zoo without catching anything.</summary>
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public class ZooUI : MonoBehaviour
    {
        static ZooUI instance;
        static bool visible;
        static Rect win = new Rect(260, 90, 760, 600);
        const int WinId = 0x58E2005;
        enum Tab { Enclosures, Collection, Keepers, Sandbox }
        Tab tab = Tab.Enclosures;
        Vector2 scroll;
        string moving;                 // resident id being moved
        string sandboxFilter = "";
        string sandboxEnclosure;
        bool sandboxUndiscovered = true;      // "live feeding" is ZooFeeding.Live, saved with the zoo
        static float uiScaleApplied;
        GUIStyle small, header, wrap, title, bar;

        public static void Show() { visible = true; }
        public static void Toggle() { visible = !visible; }
        public static bool MouseOverWindow()
        {
            if (!visible) return false;
            Vector2 m = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            return win.Contains(m);
        }

        void Awake() { instance = this; }
        void OnDestroy() { if (instance == this) instance = null; }

        void InitStyles()
        {
            if (small != null) return;
            small = new GUIStyle(GUI.skin.label) { fontSize = UiScale.Font(11), wordWrap = true, richText = true };
            wrap = new GUIStyle(GUI.skin.label) { fontSize = UiScale.Font(12), wordWrap = true, richText = true };
            header = new GUIStyle(GUI.skin.label) { fontSize = UiScale.Font(13), fontStyle = FontStyle.Bold, richText = true };
            title = new GUIStyle(GUI.skin.label) { fontSize = UiScale.Font(16), fontStyle = FontStyle.Bold, richText = true };
            bar = new GUIStyle(GUI.skin.box);
        }

        void OnGUI()
        {
            if (UiScale.Sync(ref uiScaleApplied, ref win)) small = null;      // the game's UI scale changed: rebuild the styles
            if (!visible || ZooScenario.Instance == null) return;
            GUI.skin = UiScale.Skin;
            InitStyles();
            // the window is as tall as its content needs, up to 3/4 of the screen (UiScale.Fit*)
            win = GUILayout.Window(WinId, UiScale.FitWindow(win), Draw, ZooDefs.Facility.title);
        }

        void Draw(int id)
        {
            var scen = ZooScenario.Instance; var f = ZooDefs.Facility;
            if (GUI.Button(new Rect(win.width - UiScale.Px(24), UiScale.Px(4), UiScale.Px(20), UiScale.Px(18)), "x")) visible = false;
            if (!XenoDatabase.Loaded) { GUILayout.Label("The species database is not loaded."); GUI.DragWindow(); return; }

            // ---- header: level, upgrade, economy
            var L = f.Level(scen.Level);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUILayout.Label(string.Format("Level {0}: {1}", scen.Level, L != null ? L.name : ""), title);
            if (L != null && !string.IsNullOrEmpty(L.description)) GUILayout.Label(L.description, small);
            GUILayout.Label(string.Format("{0} residents · {1} species on exhibit · {2} in quarantine",
                scen.Residents.Count(r => !r.InQuarantine), scen.SpeciesCount, scen.Quarantine.Count()), small);
            double ticket, spend, cap; scen.Fees(out ticket, out spend, out cap);
            GUILayout.Label(string.Format("Attendance: {0:N0} visitors a day (capacity {1:N0})", scen.visitorsPerDay, cap) + (scen.buzz > 0.02 ? string.Format(" · feeding-show buzz +{0:P0}", scen.buzz) : ""), small);
            if (ZooScenario.Career)
            {
                GUILayout.Label(string.Format("Tickets {0:N0} + kiosks {1:N0} funds a visitor: +{2:N0}/day · Upkeep -{3:N0}/day · Net {4}{5:N0}/day",
                    ticket, spend, scen.visitorsToday, scen.upkeepToday, scen.visitorsToday - scen.upkeepToday >= 0 ? "+" : "", scen.visitorsToday - scen.upkeepToday), small);
                GUILayout.Label(string.Format("Since opening: {0:N0} visitors, {1:N0} funds taken", scen.visitorsTotal, scen.ticketsTotal), small);
            }
            else if (ZooScenario.Sandbox) GUILayout.Label("Sandbox: every level is open and there is no upkeep.", small);
            if (scen.TopDraws.Count > 0)
            {
                double now = Planetarium.GetUniversalTime();
                var tops = scen.TopDraws.Take(3).Select(kv => kv.Key + " " + kv.Value.ToString("N0"));
                var fresh = scen.Novelty.Where(kv => (now - kv.Value) / ZooScenario.DaySeconds < 16).Select(kv => { LifeformDef d; return XenoDatabase.Lifeforms.TryGetValue(kv.Key, out d) ? d.displayName : kv.Key; }).Take(2).ToList();
                GUILayout.Label("Top draws: " + string.Join(", ", tops.ToArray()) + (fresh.Count > 0 ? " · New arrivals: " + string.Join(", ", fresh.ToArray()) : ""), small);
            }
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            string cost, why;
            bool can = scen.CanUpgrade(out cost, out why);
            var next = f.Level(scen.Level + 1);
            if (next != null && !ZooScenario.Sandbox)
            {
                GUILayout.BeginVertical(GUILayout.Width(UiScale.Px(220)));
                GUILayout.Label("Next: <b>" + next.name + "</b>" + (string.IsNullOrEmpty(next.description) ? "" : "\n" + next.description), small);
                GUI.enabled = can;
                if (GUILayout.Button("Upgrade (" + cost + ")")) scen.Upgrade();
                GUI.enabled = true;
                if (!can && why != null) GUILayout.Label("<color=#FFB060>" + why + "</color>", small);
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();

            // ---- tabs
            GUILayout.BeginHorizontal();
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                if (t == Tab.Sandbox && !ZooScenario.Sandbox && !XenoSettings.DebugMode) continue;
                if (GUILayout.Toggle(tab == t, t.ToString(), GUI.skin.button)) tab = t;
            }
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(UiScale.FitHeight(win.height - UiScale.Px(170))));
            UiScale.FitBegin();
            switch (tab)
            {
                case Tab.Enclosures: DrawEnclosures(scen, f); break;
                case Tab.Collection: DrawCollection(scen); break;
                case Tab.Keepers: DrawKeepers(scen); break;
                case Tab.Sandbox: DrawSandbox(scen, f); break;
            }
            UiScale.FitEnd();
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        // ------------------------------------------------------------------ enclosures

        void DrawEnclosures(ZooScenario scen, ZooFacilityDef f)
        {
            var moveR = moving != null ? scen.Residents.FirstOrDefault(r => r.id == moving) : null;
            if (moving != null && moveR == null) moving = null;
            if (moveR != null)
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                GUILayout.Label("Moving the <b>" + (moveR.Def != null ? moveR.Def.displayName : moveR.species) + "</b>: choose an enclosure below.", wrap);
                if (GUILayout.Button("Cancel", GUILayout.Width(UiScale.Px(70)))) moving = null;
                GUILayout.EndHorizontal();
            }

            var q = scen.Quarantine.ToList();
            if (q.Count > 0)
            {
                GUILayout.Label("Quarantine (" + q.Count + "/" + f.quarantineSlots + ")", header);
                foreach (var r in q) ResidentRow(scen, null, r, false);
                GUILayout.Space(UiScale.Px(6));
            }

            foreach (var group in f.enclosures.GroupBy(e => e.kind).OrderBy(g => (int)g.Key))
            {
                GUILayout.Label(ZooDefs.KindName(group.Key) + "s", header);
                foreach (var e in group)
                {
                    bool open = scen.Unlocked(e);
                    var res = scen.In(e.id).ToList();
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("<b>" + e.displayName + UiScale.Rich("</b>  <size=10>(") + ZooDefs.KindName(e.kind) + ", up to " + e.maxSize.ToString("F1") + " m, holds " + e.capacity + ")</size>", wrap);
                    GUILayout.FlexibleSpace();
                    if (!open) GUILayout.Label("<color=#A0A0A0>Opens at level " + Math.Max(e.level, e.kind == ZooKind.SeaPen ? f.tunnelLevel : 1) + "</color>", small, GUILayout.Width(UiScale.Px(150)));
                    else if (moveR != null)
                    {
                        string why = moveR.enclosure == e.id ? "Already here." : scen.WhyNotHere(moveR.Def, e);
                        GUI.enabled = why == null;
                        if (GUILayout.Button(why == null ? "Move here" : "—", GUILayout.Width(UiScale.Px(90))))
                        {
                            string w2; if (scen.Move(moveR, e, out w2)) moving = null;
                        }
                        GUI.enabled = true;
                        if (why != null) GUILayout.Label(UiScale.Rich("<size=10><color=#C0A080>") + why + "</color></size>", small, GUILayout.Width(UiScale.Px(160)));
                    }
                    else if (res.Count > 0)
                    {
                        var d = res[0].Def;
                        if (d != null && ZooDefs.IsPredator(d))
                        {
                            // only a feeding show is offered: with live feeding on and prey to take (the plain "Feed" button had no cost and no limit)
                            bool prey = scen.PreyAvailable(d, e.id).Any();
                            if (prey && ZooFeeding.Live && GUILayout.Button("Feeding show", GUILayout.Width(UiScale.Px(100))) && ZooFacility.Instance != null)
                                ScreenMessages.PostScreenMessage("<color=#C8E08A>" + ZooFacility.Instance.FeedingShow(e.id, ZooFeeding.Live) + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
                        }
                    }
                    GUILayout.EndHorizontal();
                    if (open && res.Count == 0 && moveR == null) GUILayout.Label("<color=#A0A0A0>Awaiting specimen.</color> " + AcceptsText(e), small);
                    foreach (var r in res) ResidentRow(scen, e, r, moveR != null);
                    GUILayout.EndVertical();
                }
            }
            GUILayout.Space(UiScale.Px(4));
            GUILayout.BeginHorizontal();
            ZooFeeding.Set(GUILayout.Toggle(ZooFeeding.Live, " Live feeding (predators take one animal they eat from another enclosure that has at least two)"));
            GUILayout.EndHorizontal();
        }

        public static string AcceptsText(ZooEnclosureDef e)
        {
            if (e.Pool) return "Takes calm swimmers: waterfowl, penguin-like divers and amphibians. Spiral ramps lead down into a wading pool.";
            if (e.Island) return "Takes calm ground animals. A ring of water keeps them on the island, with no fence in the way.";
            if (e.Kopje) return "Takes calm ground animals that like to climb: rocks behind low stone walls.";
            if (e.Petting) return "Takes small, gentle animals (up to " + e.maxSize.ToString("F1") + " m) for the children's farm.";
            switch (e.kind)
            {
                case ZooKind.Paddock: return "Takes calm ground animals from Kerbin-like worlds.";
                case ZooKind.Cage: return "Takes predators, burrowers and other dangerous ground animals.";
                case ZooKind.Aviary: return "Takes calm flyers and floaters.";
                case ZooKind.Tank: return "Takes small aquatic life from any world (sealed water).";
                case ZooKind.SeaPen: return "Takes large aquatic life. Walk the glass tunnel from the seawall to see it.";
                case ZooKind.Vivarium: return "Takes tiny animals, insects and sessile life.";
                case ZooKind.Megafauna: return "Takes giants and lair megafauna.";
                case ZooKind.Dome: return "Takes calm life from worlds whose air Kerbin cannot match.";
                case ZooKind.HighSecurity: return "Takes the most dangerous species.";
                case ZooKind.Nocturnal: return "Takes night-active species. Day and night are swapped inside, so visitors see them awake.";
            }
            return "";
        }

        void ResidentRow(ZooScenario scen, ZooEnclosureDef e, ZooResident r, bool moveMode)
        {
            var d = r.Def;
            GUILayout.BeginHorizontal();
            Texture2D tex = d != null ? (d.portraitTex ?? d.silhouetteTex) : null;
            if (tex != null) GUILayout.Box(tex, GUILayout.Width(UiScale.Px(40)), GUILayout.Height(UiScale.Px(40))); else GUILayout.Box("?", GUILayout.Width(UiScale.Px(40)), GUILayout.Height(UiScale.Px(40)));
            GUILayout.BeginVertical();
            string age = r.matureUT > 0 ? UiScale.Rich(" <size=10>(juvenile)</size>") : "";
            bool lastOfKind = XenoScenario.IsExtinct(r.species);
            GUILayout.Label("<b>" + (d != null ? d.displayName : r.species) + "</b>" + age + (lastOfKind ? "  <color=#E0C090>extinct in the wild</color>" : ""), wrap);
            GUILayout.Label(UiScale.Rich("<size=10>") + (string.IsNullOrEmpty(r.origin) ? "" : r.origin) + (string.IsNullOrEmpty(r.caughtBy) ? "" : " · caught by " + r.caughtBy) + "</size>", small);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            Color c = r.wellbeing > 66 ? new Color(0.5f, 0.9f, 0.5f) : r.wellbeing > 33 ? new Color(0.95f, 0.85f, 0.4f) : new Color(1f, 0.45f, 0.35f);
            GUILayout.Label(string.Format("<color=#{0}>Wellbeing {1:F0}%</color>", ColorUtility.ToHtmlStringRGB(c), r.wellbeing), small, GUILayout.Width(UiScale.Px(100)));
            if (!moveMode)
            {
                GUI.enabled = scen.CanStudy(r);
                if (GUILayout.Button(scen.CanStudy(r) ? "Study" : "Studied", GUILayout.Width(UiScale.Px(66)))) scen.Study(r);
                GUI.enabled = true;
                if (GUILayout.Button("Move", GUILayout.Width(UiScale.Px(52)))) moving = r.id;
                if (GUILayout.Button("Release", GUILayout.Width(UiScale.Px(62))))
                {
                    scen.Remove(r, "released");
                    ScreenMessages.PostScreenMessage("The " + (d != null ? d.displayName : r.species) + " is released" + (d != null && d.celestialBody == FlightGlobals.GetHomeBody() ? " into the wild." : " (shipped home on the next supply run)."), 4f, ScreenMessageStyle.UPPER_CENTER);
                }
            }
            GUILayout.EndHorizontal();
        }

        // ------------------------------------------------------------------ collection

        void DrawCollection(ZooScenario scen)
        {
            foreach (var bio in XenoDatabase.Biospheres.Values.OrderBy(b => b.displayName))
            {
                var species = XenoDatabase.Lifeforms.Values.Where(l => l.parentClade != null && l.parentClade.biosphere == bio.name && l.lifeStageOf == null).ToList();
                if (species.Count == 0) continue;
                var scenX = XenoScenario.Instance;
                if (XenoSettings.SpoilerFree && scenX != null && !scenX.BiosphereKnown(bio)) continue;
                int kept = species.Count(l => scen.Residents.Any(r => r.species == l.name || (r.Def != null && r.Def.adultDef == l)));
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(string.Format("<b>{0}</b>  {1}/{2} species kept", bio.displayName, kept, species.Count), wrap);
                GUILayout.BeginHorizontal();
                int col = 0;
                foreach (var l in species)
                {
                    bool have = scen.Residents.Any(r => r.species == l.name || (r.Def != null && r.Def.adultDef == l));
                    bool known = scenX == null || scenX.IsDiscovered(l);
                    Texture2D tex = known ? (l.portraitTex ?? l.silhouetteTex) : (XenoSettings.ShowUndiscoveredSilhouettes ? l.silhouetteTex : null);
                    GUI.color = have ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                    GUILayout.BeginVertical(GUILayout.Width(UiScale.Px(84)));
                    if (tex != null) GUILayout.Box(tex, GUILayout.Width(UiScale.Px(80)), GUILayout.Height(UiScale.Px(60))); else GUILayout.Box("?", GUILayout.Width(UiScale.Px(80)), GUILayout.Height(UiScale.Px(60)));
                    GUILayout.Label(UiScale.Rich("<size=10>") + (known ? l.displayName : "Unknown") + "</size>", small);
                    GUILayout.EndVertical();
                    GUI.color = Color.white;
                    if (++col % 8 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
        }

        // ------------------------------------------------------------------ keepers

        void DrawKeepers(ZooScenario scen)
        {
            if (ZooScenario.Sandbox) { GUILayout.Label("Sandbox: the enclosures look after themselves.", wrap); return; }
            int used = scen.Residents.Where(r => !r.InQuarantine).Select(r => r.enclosure).Distinct().Count();
            GUILayout.Label(string.Format("Keepers are scientists. Each looks after three occupied enclosures; enclosures without one slowly lose wellbeing. " +
                "Behaviour studies pay more with experienced keepers. Service at KSC slowly earns keepers experience (and, with Final Frontier, ribbons).\n\n<b>{0}/{1}</b> keeper posts filled · {2} occupied enclosures · {3} covered",
                scen.KeeperCrew().Count(), scen.KeeperSlots, used, Math.Min(used, scen.CoveredEnclosures)), wrap);
            foreach (var c in scen.KeeperCrew().ToList())
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                double served; scen.KeeperDays.TryGetValue(c.name, out served);
                int tier = ZooScenario.TierFor(served);
                string next = tier + 1 < ZooScenario.TierDays.Length ? string.Format(" · next experience at {0:F0} days", ZooScenario.TierDays[tier + 1]) : " · senior keeper";
                GUILayout.Label(string.Format(UiScale.Rich("<b>{0}</b>  level {1} scientist\n<size=11>{2:F0} days of service{3}{4}</size>"), c.name, c.experienceLevel, served, next,
                    ZooRoster.Status(c) != ProtoCrewMember.RosterStatus.Available ? " · <color=#E0B060>away on a mission</color>" : ""), wrap);
                if (GUILayout.Button("Dismiss", GUILayout.Width(UiScale.Px(70)))) { scen.Keepers.Remove(c.name); ZooScenario.Changed(); }
                GUILayout.EndHorizontal();
            }
            if (scen.KeeperCrew().Count() >= scen.KeeperSlots) { GUILayout.Label("<color=#A0A0A0>All keeper posts are filled. Upgrade the zoo for more.</color>", small); return; }
            GUILayout.Label("Available scientists", header);
            foreach (var c in scen.HireableKeepers().ToList())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(string.Format("{0}  (level {1})", c.name, c.experienceLevel), wrap);
                if (GUILayout.Button("Appoint", GUILayout.Width(UiScale.Px(70)))) { scen.Keepers.Add(c.name); ZooScenario.Changed(); }
                GUILayout.EndHorizontal();
            }
        }

        // ------------------------------------------------------------------ sandbox

        void DrawSandbox(ZooScenario scen, ZooFacilityDef f)
        {
            GUILayout.Label("Stock the zoo without catching anything. Animals still need a fitting enclosure.", wrap);
            GUILayout.BeginHorizontal();
            sandboxUndiscovered = GUILayout.Toggle(sandboxUndiscovered, " Include undiscovered species");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Fill every empty enclosure", GUILayout.Width(UiScale.Px(200))))
                ScreenMessages.PostScreenMessage(scen.AutoFill(sandboxUndiscovered, true) + " animals added to the Xenozoo.", 4f, ScreenMessageStyle.UPPER_CENTER);
            if (GUILayout.Button("Empty the zoo", GUILayout.Width(UiScale.Px(120)))) scen.ClearAll();
            GUILayout.EndHorizontal();
            if (ZooScenario.Sandbox || XenoSettings.DebugMode)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Advance 1 day", GUILayout.Width(UiScale.Px(120)))) scen.Tick(1f);
                if (GUILayout.Button("Advance 10 days", GUILayout.Width(UiScale.Px(120)))) scen.Tick(10f);
                if (XenoSettings.DebugMode && GUILayout.Button("Re-site the zoo", GUILayout.Width(UiScale.Px(120))))
                {
                    scen.siteKnown = false;
                    if (ZooFacility.Instance != null) { ZooFacility.Instance.site = ZooSite.Resolve(scen, f); ZooFacility.Instance.Rebuild(); }
                }
                if (XenoSettings.DebugMode && !ZooScenario.Sandbox)
                {
                    if (GUILayout.Button("Level -", GUILayout.Width(UiScale.Px(70)))) { scen.level = Math.Max(1, scen.level - 1); ZooScenario.Changed(); }
                    if (GUILayout.Button("Level +", GUILayout.Width(UiScale.Px(70)))) { scen.level = Math.Min(f.MaxLevel, scen.level + 1); ZooScenario.Changed(); }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(UiScale.Px(6));
            GUILayout.Label("Add one animal", header);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Filter:", GUILayout.Width(UiScale.Px(44)));
            sandboxFilter = GUILayout.TextField(sandboxFilter ?? "", GUILayout.Width(UiScale.Px(180)));
            GUILayout.Label("  Enclosure:", GUILayout.Width(UiScale.Px(74)));
            var open = f.enclosures.Where(scen.Unlocked).ToList();
            if (sandboxEnclosure == null || !open.Any(e => e.id == sandboxEnclosure)) sandboxEnclosure = open.Count > 0 ? open[0].id : null;
            var cur = f.Enclosure(sandboxEnclosure);
            if (GUILayout.Button("<", GUILayout.Width(UiScale.Px(24))) && open.Count > 0) sandboxEnclosure = open[(open.FindIndex(e => e.id == sandboxEnclosure) - 1 + open.Count) % open.Count].id;
            GUILayout.Label(cur != null ? cur.displayName : "—", GUILayout.Width(UiScale.Px(170)));
            if (GUILayout.Button(">", GUILayout.Width(UiScale.Px(24))) && open.Count > 0) sandboxEnclosure = open[(open.FindIndex(e => e.id == sandboxEnclosure) + 1) % open.Count].id;
            GUILayout.EndHorizontal();
            if (cur == null) return;
            var scenX = XenoScenario.Instance;
            string flt = (sandboxFilter ?? "").Trim().ToLowerInvariant();
            int shown = 0;
            foreach (var l in XenoDatabase.Lifeforms.Values.OrderBy(x => x.body).ThenBy(x => x.displayName))
            {
                if (!sandboxUndiscovered && scenX != null && !scenX.IsDiscovered(l)) continue;
                if (flt.Length > 0 && !(l.displayName.ToLowerInvariant().Contains(flt) || (l.body ?? "").ToLowerInvariant().Contains(flt))) continue;
                string why = scen.WhyNotHere(l, cur);
                if (why != null && flt.Length == 0) continue;           // unfiltered: only what fits
                if (++shown > 60) { GUILayout.Label(UiScale.Rich("<size=10>...more: narrow the filter</size>"), small); break; }
                GUILayout.BeginHorizontal();
                GUILayout.Label(l.displayName + UiScale.Rich("  <size=10>(") + l.body + ", " + l.habitat + ", " + l.size.ToString("F1") + " m)</size>", wrap);
                GUILayout.FlexibleSpace();
                if (why != null) GUILayout.Label(UiScale.Rich("<size=10><color=#C0A080>") + why + "</color></size>", small, GUILayout.Width(UiScale.Px(240)));
                GUI.enabled = why == null;
                if (GUILayout.Button("Add", GUILayout.Width(UiScale.Px(50)))) { string w; scen.AddDirect(l, cur, out w); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            if (shown == 0) GUILayout.Label("<color=#A0A0A0>Nothing fits this enclosure" + (sandboxUndiscovered ? "." : " among discovered species.") + "</color>", small);
        }
    }
}
