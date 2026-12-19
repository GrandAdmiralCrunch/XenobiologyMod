using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    // =====================================================================================================
    //  Trade with a sapient species: coins and goods (EVA cargo parts), markets, treasuries and study sites.
    //
    //  XENO_GOOD                         // one per cargo part that the plugin treats as an artifact
    //  {
    //      part = xenoAveinaiGold        displayName = Aveinai gold coin      body = Aveina
    //      currency = 10                 // > 0: a coin worth this many units (the market's unit is the silver coin = 1)
    //      reputation = 12               // per item recovered at the space centre
    //      science = 30                  // recovery science per item (diminishing: one science subject per good)
    //      scienceCap = 150              // that subject's cap
    //      labScience = 60               // one-off lab analysis (ModuleXenoAnalysis), on any vessel carrying it
    //      evidenceFor = pan_ashfall     evidence = 1      // tree-of-life evidence once analysed in a lab
    //      specimen = aveina_skyreed     // buying it counts as observing that lifeform; the lab analysis is that species' analysis
    //      utility = lantern | primer | chart     primerBonus = 0.5
    //      description = ...
    //  }
    //
    //  XENO_MARKET                      // what a settlement's merchants sell and buy
    //  {
    //      name = highvale_market        displayName = Highvale market      language = aveina_vael
    //      minStage = numbers            // comprehension stage needed to haggle (a communicator also works)
    //      greeting = ...
    //      SELL { good = xenoVashiLantern  price = 4  stock = 3 }      // price in silver; stock per local day
    //      BUY  { part = evaRepairKit  displayName = EVA repair kit  price = 3  perDay = 4 }
    //  }
    //
    //  XENO_SETTLEMENT                  // extras for a XENO_LAIR
    //  {
    //      lair = aveina_highvale     market = highvale_market     merchantVariant = merchant
    //      VAULT { at = vault  radius = 5  warnRadius = 12  gold = 40  silver = 160  guardVariant = warden  angerDays = 4  reputationPenalty = 20  takeGold = 5  takeSilver = 10 }
    //      STUDY { name = library  displayName = the university's tablets  at = library  radius = 10  kind = language  language = aveina_vael
    //              minStage = numbers  points = 6  perDay = 2  science = 25  text = ...  }
    //      STUDY { name = statue  displayName = the statue of the First Watcher  at = statue  radius = 12  kind = lore  science = 60  once = true  text = ... }
    //  }
    //
    //  XENO_DIALOGUE                    // special speakers (an astronomer, philosophers): each finished conversation reveals the next ENTRY
    //  {
    //      name = ruunsul_astronomer  language = aveina_vael  variant = astronomer  lair = aveina_ruunsul  minStage = materials
    //      greeting = (shown once, the first time the kerbals can understand him)
    //      before = (shown while the language is not yet good enough)
    //      ENTRY { title = ...  text = ...  science = 30  gift = xenoStarChart  giftCount = 1  minStage = numbers  points = 2 }
    //  }
    // =====================================================================================================

    public class GoodDef
    {
        public string part, displayName, body, description = "", utility = "", specimen;
        public float currency, reputation, science, scienceCap, labScience, primerBonus = 0.5f;
        public string[] evidenceFor = new string[0];
        public int evidence = 1;
        public CelestialBody celestialBody;
        public bool IsCoin { get { return currency > 0f; } }
        public string Key { get { return !string.IsNullOrEmpty(specimen) ? "species:" + specimen : "artifact:" + part; } }
    }

    public class MarketOffer { public string good; public GoodDef def; public float price; public int stock = 3; }
    public class MarketBuy { public string part, displayName; public float price; public int perDay = 3; }

    public class MarketDef
    {
        public string name, displayName, language, minStage, greeting = "";
        public readonly List<MarketOffer> sells = new List<MarketOffer>();
        public readonly List<MarketBuy> buys = new List<MarketBuy>();
    }

    public class VaultDef
    {
        public string at = "vault", guardVariant = "warden";
        public float radius = 5f, warnRadius = 12f, angerDays = 4f, reputationPenalty = 20f, aggroTime = 60f;
        public int gold = 40, silver = 160, takeGold = 5, takeSilver = 10;
    }

    public class StudyDef
    {
        public string name, displayName, at, kind = "lore", language, minStage, text = "", requiredTrait = "";
        public float radius = 10f, points = 5f, science;
        public int perDay = 2;
        public bool once;
    }

    /// <summary>GATHER: something a visitor may take with their own hands at a spot (ore at a mine face).</summary>
    public class GatherDef
    {
        public string name, displayName, at, good, verb = "Gather", text = "", language, minStage;
        public float radius = 6f, seconds = 6f;
        public int perDay = 6, count = 1;
    }

    /// <summary>WORK: a townsperson turns your goods into something else for a fee (the smelter: ore into bronze).</summary>
    public class WorkDef
    {
        public string name, displayName, at, workerVariant = "smith", input, output, verb = "Work", text = "", language, minStage;
        public float radius = 8f, fee;
        public int inputCount = 1, outputCount = 1, perDay = 4;
    }

    public class SettlementDef
    {
        public string lair, market, merchantVariant = "merchant";
        public VaultDef vault;
        public readonly List<StudyDef> studies = new List<StudyDef>();
        public readonly List<GatherDef> gathers = new List<GatherDef>();
        public readonly List<WorkDef> works = new List<WorkDef>();
    }

    public class DialogueEntry { public string title, text = "", gift, minStage; public float science, points; public int giftCount = 1; }

    public class DialogueDef
    {
        public string name, language, variant, lair, minStage, greeting = "", before = "";
        public readonly List<DialogueEntry> entries = new List<DialogueEntry>();
    }

    public static class XenoTrade
    {
        public static readonly Dictionary<string, GoodDef> Goods = new Dictionary<string, GoodDef>();
        public static readonly Dictionary<string, MarketDef> Markets = new Dictionary<string, MarketDef>();
        public static readonly Dictionary<string, SettlementDef> Settlements = new Dictionary<string, SettlementDef>();
        public static readonly List<DialogueDef> Dialogues = new List<DialogueDef>();

        static string[] List(string s) { return string.IsNullOrEmpty(s) ? new string[0] : s.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray(); }

        /// <summary>Called from XenoDatabase.Load() after the languages.</summary>
        public static void Load()
        {
            Goods.Clear(); Markets.Clear(); Settlements.Clear(); Dialogues.Clear();
            if (GameDatabase.Instance == null) return;
            foreach (UrlDir.UrlConfig u in GameDatabase.Instance.GetConfigs("XENO_GOOD"))
            {
                ConfigNode n = u.config;
                var g = new GoodDef { part = n.GetValue("part") };
                if (string.IsNullOrEmpty(g.part)) continue;
                g.displayName = n.GetValue("displayName") ?? g.part; g.body = n.GetValue("body"); g.description = n.GetValue("description") ?? "";
                g.utility = n.GetValue("utility") ?? ""; g.specimen = n.GetValue("specimen");
                n.TryGetValue("currency", ref g.currency); n.TryGetValue("reputation", ref g.reputation); n.TryGetValue("science", ref g.science);
                n.TryGetValue("scienceCap", ref g.scienceCap); n.TryGetValue("labScience", ref g.labScience); n.TryGetValue("primerBonus", ref g.primerBonus);
                n.TryGetValue("evidence", ref g.evidence); g.evidenceFor = List(n.GetValue("evidenceFor"));
                if (g.scienceCap <= 0) g.scienceCap = g.science * 5f;
                g.celestialBody = FlightGlobals.Bodies != null ? FlightGlobals.Bodies.FirstOrDefault(b => b.name == g.body || b.bodyName == g.body) : null;
                Goods[g.part] = g;
            }
            foreach (UrlDir.UrlConfig u in GameDatabase.Instance.GetConfigs("XENO_MARKET"))
            {
                ConfigNode n = u.config;
                var m = new MarketDef { name = n.GetValue("name") };
                if (string.IsNullOrEmpty(m.name)) continue;
                m.displayName = n.GetValue("displayName") ?? m.name; m.language = n.GetValue("language"); m.minStage = n.GetValue("minStage"); m.greeting = n.GetValue("greeting") ?? "";
                foreach (ConfigNode s in n.GetNodes("SELL"))
                {
                    var o = new MarketOffer { good = s.GetValue("good") }; s.TryGetValue("price", ref o.price); s.TryGetValue("stock", ref o.stock);
                    if (o.good != null && Goods.TryGetValue(o.good, out o.def)) m.sells.Add(o);
                    else XenoLog.Warn("Market " + m.name + ": unknown good " + o.good);
                }
                foreach (ConfigNode s in n.GetNodes("BUY"))
                {
                    var b = new MarketBuy { part = s.GetValue("part") }; b.displayName = s.GetValue("displayName") ?? b.part;
                    s.TryGetValue("price", ref b.price); s.TryGetValue("perDay", ref b.perDay);
                    if (!string.IsNullOrEmpty(b.part) && PartLoader.getPartInfoByName(b.part) != null) m.buys.Add(b);
                }
                Markets[m.name] = m;
            }
            foreach (UrlDir.UrlConfig u in GameDatabase.Instance.GetConfigs("XENO_SETTLEMENT"))
            {
                ConfigNode n = u.config;
                var s = new SettlementDef { lair = n.GetValue("lair"), market = n.GetValue("market") };
                if (string.IsNullOrEmpty(s.lair)) continue;
                s.merchantVariant = n.GetValue("merchantVariant") ?? s.merchantVariant;
                ConfigNode v = n.GetNode("VAULT");
                if (v != null)
                {
                    var vd = new VaultDef(); vd.at = v.GetValue("at") ?? vd.at; vd.guardVariant = v.GetValue("guardVariant") ?? vd.guardVariant;
                    v.TryGetValue("radius", ref vd.radius); v.TryGetValue("warnRadius", ref vd.warnRadius); v.TryGetValue("angerDays", ref vd.angerDays);
                    v.TryGetValue("reputationPenalty", ref vd.reputationPenalty); v.TryGetValue("aggroTime", ref vd.aggroTime);
                    v.TryGetValue("gold", ref vd.gold); v.TryGetValue("silver", ref vd.silver); v.TryGetValue("takeGold", ref vd.takeGold); v.TryGetValue("takeSilver", ref vd.takeSilver);
                    s.vault = vd;
                }
                foreach (ConfigNode t in n.GetNodes("STUDY"))
                {
                    var sd = new StudyDef { name = t.GetValue("name") };
                    if (string.IsNullOrEmpty(sd.name)) continue;
                    sd.displayName = t.GetValue("displayName") ?? sd.name; sd.at = t.GetValue("at") ?? sd.name; sd.kind = t.GetValue("kind") ?? sd.kind;
                    sd.language = t.GetValue("language"); sd.minStage = t.GetValue("minStage"); sd.text = t.GetValue("text") ?? ""; sd.requiredTrait = t.GetValue("requiredTrait") ?? "";
                    t.TryGetValue("radius", ref sd.radius); t.TryGetValue("points", ref sd.points); t.TryGetValue("science", ref sd.science);
                    t.TryGetValue("perDay", ref sd.perDay); t.TryGetValue("once", ref sd.once);
                    s.studies.Add(sd);
                }
                foreach (ConfigNode t in n.GetNodes("GATHER"))
                {
                    var gd = new GatherDef { name = t.GetValue("name"), good = t.GetValue("good") };
                    if (string.IsNullOrEmpty(gd.name) || string.IsNullOrEmpty(gd.good)) continue;
                    gd.displayName = t.GetValue("displayName") ?? gd.name; gd.at = t.GetValue("at") ?? gd.name; gd.verb = t.GetValue("verb") ?? gd.verb;
                    gd.text = t.GetValue("text") ?? ""; gd.language = t.GetValue("language"); gd.minStage = t.GetValue("minStage");
                    t.TryGetValue("radius", ref gd.radius); t.TryGetValue("seconds", ref gd.seconds); t.TryGetValue("perDay", ref gd.perDay); t.TryGetValue("count", ref gd.count);
                    if (!Goods.ContainsKey(gd.good)) XenoLog.Warn("Settlement " + s.lair + ": GATHER " + gd.name + " gives unknown good " + gd.good);
                    s.gathers.Add(gd);
                }
                foreach (ConfigNode t in n.GetNodes("WORK"))
                {
                    var wd = new WorkDef { name = t.GetValue("name"), input = t.GetValue("input"), output = t.GetValue("output") };
                    if (string.IsNullOrEmpty(wd.name) || string.IsNullOrEmpty(wd.input) || string.IsNullOrEmpty(wd.output)) continue;
                    wd.displayName = t.GetValue("displayName") ?? wd.name; wd.at = t.GetValue("at") ?? wd.name; wd.verb = t.GetValue("verb") ?? wd.verb;
                    wd.workerVariant = t.GetValue("workerVariant") ?? wd.workerVariant; wd.text = t.GetValue("text") ?? "";
                    wd.language = t.GetValue("language"); wd.minStage = t.GetValue("minStage");
                    t.TryGetValue("radius", ref wd.radius); t.TryGetValue("fee", ref wd.fee); t.TryGetValue("inputCount", ref wd.inputCount);
                    t.TryGetValue("outputCount", ref wd.outputCount); t.TryGetValue("perDay", ref wd.perDay);
                    if (!Goods.ContainsKey(wd.input) || !Goods.ContainsKey(wd.output)) XenoLog.Warn("Settlement " + s.lair + ": WORK " + wd.name + " uses an unknown good");
                    s.works.Add(wd);
                }
                Settlements[s.lair] = s;
            }
            foreach (UrlDir.UrlConfig u in GameDatabase.Instance.GetConfigs("XENO_DIALOGUE"))
            {
                ConfigNode n = u.config;
                var d = new DialogueDef { name = n.GetValue("name"), language = n.GetValue("language"), variant = n.GetValue("variant"), lair = n.GetValue("lair"),
                                          minStage = n.GetValue("minStage"), greeting = n.GetValue("greeting") ?? "", before = n.GetValue("before") ?? "" };
                if (string.IsNullOrEmpty(d.name) || string.IsNullOrEmpty(d.variant)) continue;
                foreach (ConfigNode e in n.GetNodes("ENTRY"))
                {
                    var de = new DialogueEntry { title = e.GetValue("title") ?? "", text = e.GetValue("text") ?? "", gift = e.GetValue("gift"), minStage = e.GetValue("minStage") };
                    e.TryGetValue("science", ref de.science); e.TryGetValue("points", ref de.points); e.TryGetValue("giftCount", ref de.giftCount);
                    d.entries.Add(de);
                }
                Dialogues.Add(d);
            }
            if (Goods.Count + Markets.Count + Settlements.Count + Dialogues.Count > 0)
                XenoLog.Info(string.Format("Trade: {0} goods, {1} markets, {2} settlements, {3} dialogues", Goods.Count, Markets.Count, Settlements.Count, Dialogues.Count));
        }

        public static GoodDef Good(string part) { GoodDef g; return part != null && Goods.TryGetValue(part, out g) ? g : null; }

        /// <summary>Evidence from lab-analysed artifacts (e.g. a cinder-iron ingot for the Ashfall).</summary>
        public static int EvidenceFor(string target)
        {
            var scen = XenoScenario.Instance;
            if (scen == null) return 0;
            int e = 0;
            foreach (var g in Goods.Values)
                if (g.evidenceFor.Length > 0 && Array.IndexOf(g.evidenceFor, target) >= 0 && scen.Analysed.Contains("artifact:" + g.part)) e += g.evidence;
            return e;
        }

        public static int StageIndex(LanguageDef d, string stage)
        {
            if (d == null || string.IsNullOrEmpty(stage)) return -1;
            for (int i = 0; i < d.stages.Count; i++) if (d.stages[i].name == stage) return i;
            return -1;
        }

        public static bool StageReached(LanguageDef d, string stage)
        {
            if (d == null || string.IsNullOrEmpty(stage)) return true;
            var sc = XenoLinguistics.Instance;
            int need = StageIndex(d, stage);
            return need < 0 || (sc != null && d.StageAt(sc.Points(d)) >= need);
        }

        // ------------------------------------------------------------------ inventories

        public static ModuleInventoryPart Inventory(Part p) { return p != null ? p.FindModuleImplementing<ModuleInventoryPart>() : null; }

        /// <summary>How many of a part the inventory holds (stacks summed). KSP's TotalAmountOfPartStored returns -1 for
        /// "none", which once made every purse read negative and every purchase fail: count the slots ourselves.</summary>
        public static int Count(ModuleInventoryPart inv, string part)
        {
            if (inv == null || string.IsNullOrEmpty(part)) return 0;
            int n = 0;
            try
            {
                for (int i = 0; i < inv.storedParts.Count; i++) { var sp = inv.storedParts.At(i); if (sp != null && sp.partName == part) n += Math.Max(1, sp.quantity); }
            }
            catch { return 0; }
            return n;
        }

        public static bool Has(ModuleInventoryPart inv, Func<GoodDef, bool> pred)
        {
            if (inv == null) return false;
            try { foreach (string pn in inv.InventoryPartsList) { var g = Good(pn); if (g != null && pred(g)) return true; } } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:285", swallowedEx); }
            return false;
        }

        public static bool Remove(ModuleInventoryPart inv, string part, int n)
        {
            if (n <= 0) return true;
            int before = Count(inv, part);
            if (inv == null || before < n) return false;
            // slot by slot (smallest stacks first), so stacked coins come off a stack instead of the whole stack vanishing
            int left = n;
            try
            {
                var slots = Slots(inv).Where(sp => sp != null && sp.partName == part).OrderBy(sp => sp.quantity).ToList();
                foreach (var sp in slots)
                {
                    if (left <= 0) break;
                    int q = Math.Max(1, sp.quantity), take = Math.Min(left, q);
                    bool ok = q - take > 0 ? inv.UpdateStackAmountAtSlot(sp.slotIndex, q - take, sp.variantName) : inv.ClearPartAtSlot(sp.slotIndex);
                    if (ok) left -= take;
                }
            }
            catch (Exception e) { XenoLog.Warn("Inventory remove failed: " + e.Message); }
            if (Count(inv, part) != before - n)
            {   // fall back on the stock call for whatever is still owed
                int owed = Count(inv, part) - (before - n);
                if (owed > 0) try { inv.RemoveNPartsFromInventory(part, owed, false); } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:311", swallowedEx); }
            }
            Changed(inv);
            return Count(inv, part) == before - n;
        }

        public static List<StoredPart> Slots(ModuleInventoryPart inv)
        {
            var l = new List<StoredPart>();
            if (inv != null) for (int i = 0; i < inv.storedParts.Count; i++) { var sp = inv.storedParts.At(i); if (sp != null) l.Add(sp); }
            return l;
        }

        /// <summary>Tell the inventory UI and the vessel's mass/cost that the contents changed.</summary>
        public static void Changed(ModuleInventoryPart inv)
        {
            try { if (inv != null && inv.part != null) GameEvents.onModuleInventoryChanged.Fire(inv); } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:327", swallowedEx); }
        }

        /// <summary>How many of a part one inventory slot holds (its ModuleCargoPart stackableQuantity).</summary>
        public static int StackSize(string part)
        {
            var ap = PartLoader.getPartInfoByName(part);
            var cp = ap != null && ap.partPrefab != null ? ap.partPrefab.FindModuleImplementing<ModuleCargoPart>() : null;
            return cp != null ? Math.Max(1, cp.stackableQuantity) : 1;
        }

        // NOTE: KSP's StoredPart.IsFull is inverted (it returns quantity &lt; stackCapacity), so the old "!sp.IsFull" test
        // skipped every stack that still had room and coins went to empty slots, or were lost when there were none.
        static bool HasRoom(StoredPart sp, string part) { return sp != null && sp.partName == part && sp.stackCapacity > 1 && sp.quantity < sp.stackCapacity; }

        /// <summary>How many more of a part fit: room left in its stacks, plus whole empty slots.</summary>
        public static int Room(ModuleInventoryPart inv, string part)
        {
            if (inv == null || PartLoader.getPartInfoByName(part) == null) return 0;
            int room = 0, empty = 0;
            try
            {
                foreach (var sp in Slots(inv)) if (HasRoom(sp, part)) room += sp.stackCapacity - sp.quantity;
                for (int i = 0; i < inv.InventorySlots; i++) if (!inv.storedParts.ContainsKey(i)) empty++;
            }
            catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:352", swallowedEx); }
            return room + empty * StackSize(part);
        }

        /// <summary>Adds n of a cargo part: tops up the part's existing stacks first, then opens new stacks in empty
        /// slots and fills those. Returns how many fitted.</summary>
        public static int Add(ModuleInventoryPart inv, string part, int n)
        {
            if (inv == null || n <= 0 || PartLoader.getPartInfoByName(part) == null) return 0;
            int added = 0;
            try
            {
                foreach (var sp in Slots(inv).Where(x => HasRoom(x, part)).OrderByDescending(x => x.quantity).ToList())
                {
                    if (added >= n) break;
                    int put = Math.Min(n - added, sp.stackCapacity - sp.quantity);
                    if (put > 0 && inv.UpdateStackAmountAtSlot(sp.slotIndex, sp.quantity + put, sp.variantName)) added += put;
                }
                int cap = StackSize(part);
                while (added < n)
                {
                    int slot = inv.FirstEmptySlot();
                    if (slot < 0 || !inv.StoreCargoPartAtSlot(part, slot)) break;
                    added++;
                    int put = Math.Min(n - added, cap - 1);
                    if (put > 0 && inv.UpdateStackAmountAtSlot(slot, 1 + put, "")) added += put;
                }
            }
            catch (Exception e) { XenoLog.Warn("Inventory add failed: " + e.Message); }
            Changed(inv);
            return added;
        }

        /// <summary>Pays out `value` silver in the fewest coins (gold first, the rest in silver). With checkOnly it only
        /// tells whether the coins would fit. Returns the value actually handed over.</summary>
        public static int GiveCoins(ModuleInventoryPart inv, int value, bool checkOnly = false)
        {
            var coins = Goods.Values.Where(g => g.IsCoin && g.currency > 0f).OrderByDescending(g => g.currency).ToList();
            if (inv == null || coins.Count == 0 || value <= 0) return 0;
            int left = value, given = 0;
            var plan = new List<KeyValuePair<GoodDef, int>>();
            for (int i = 0; i < coins.Count; i++)
            {
                int unit = Mathf.RoundToInt(coins[i].currency); if (unit <= 0) continue;
                int k = i == coins.Count - 1 ? left / unit : (left / unit);
                if (k > 0) { plan.Add(new KeyValuePair<GoodDef, int>(coins[i], k)); left -= k * unit; }
            }
            if (checkOnly)
            {   // each kind needs its own stacks; count slots the plan would open
                int slotsNeeded = 0, empty = 0;
                try { for (int i = 0; i < inv.InventorySlots; i++) if (!inv.storedParts.ContainsKey(i)) empty++; } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:402", swallowedEx); }
                foreach (var kv in plan)
                {
                    int top = 0; foreach (var sp in Slots(inv)) if (HasRoom(sp, kv.Key.part)) top += sp.stackCapacity - sp.quantity;
                    int rest = Math.Max(0, kv.Value - top), cap = StackSize(kv.Key.part);
                    slotsNeeded += (rest + cap - 1) / cap;
                }
                return slotsNeeded <= empty ? value : 0;
            }
            foreach (var kv in plan) given += Add(inv, kv.Key.part, kv.Value) * Mathf.RoundToInt(kv.Key.currency);
            return given;
        }

        /// <summary>Total coin value (in silver) carried.</summary>
        public static float Purse(ModuleInventoryPart inv, out int gold, out int silver)
        {
            gold = 0; silver = 0; float v = 0f;
            foreach (var g in Goods.Values)
            {
                if (!g.IsCoin) continue;
                int c = Count(inv, g.part);
                if (c <= 0) continue;
                v += c * g.currency;
                if (g.currency >= 5f) gold += c; else silver += c;
            }
            return v;
        }

        /// <summary>Pays `price` silver: silver coins first, then the smallest number of higher coins, change in silver.</summary>
        public static bool Pay(ModuleInventoryPart inv, float price)
        {
            int dummyG, dummyS;
            if (Purse(inv, out dummyG, out dummyS) + 1e-3f < price) return false;
            var coins = Goods.Values.Where(g => g.IsCoin).OrderBy(g => g.currency).ToList();
            if (coins.Count == 0) return false;
            float left = price;
            foreach (var c in coins)
            {
                int have = Count(inv, c.part);
                int use = Math.Min(have, (int)Math.Floor((left + 1e-3f) / c.currency));
                if (use > 0 && Remove(inv, c.part, use)) left -= use * c.currency;
            }
            if (left > 1e-3f)
            {   // break a bigger coin and take change in the smallest coin
                foreach (var c in coins)
                {
                    if (c.currency + 1e-3f < left || Count(inv, c.part) <= 0) continue;
                    if (!Remove(inv, c.part, 1)) continue;
                    float change = c.currency - left; left = 0f;
                    var small = coins[0];
                    int nChange = (int)Math.Round(change / small.currency);
                    if (nChange > 0) Add(inv, small.part, nChange);          // change stacks onto the silver already carried
                    break;
                }
            }
            return left <= 1e-3f;
        }

        /// <summary>Something new arrives in a kerbal's hands (bought, given or taken).</summary>
        public static void OnAcquired(GoodDef g, Vessel v, string who)
        {
            if (g == null || v == null) return;
            var scen = XenoScenario.Instance;
            LifeformDef l;
            if (!string.IsNullOrEmpty(g.specimen) && scen != null && XenoDatabase.Lifeforms.TryGetValue(g.specimen, out l) && !scen.IsDiscovered(l))
                scen.RecordObservation(l, who, ScienceUtil.GetBiomedisplayName(v.mainBody, Geo.Biome(v.mainBody, v.latitude, v.longitude)));
            if (g.utility == "chart") RevealSettlements(v.mainBody, g.displayName);
        }

        public static void RevealSettlements(CelestialBody b, string source)
        {
            var scen = XenoScenario.Instance;
            if (scen == null || b == null) return;
            var names = new List<string>();
            foreach (var d in XenoDatabase.Lairs.Values)
            {
                if (d.celestialBody != b || !d.waypoint) continue;
                LairRecord rec = LairManager.Site(d);
                if (rec == null || rec.discovered) continue;
                rec.discovered = true; names.Add(d.displayName);
            }
            if (names.Count > 0)
                ScreenMessages.PostScreenMessage("<color=#E8D8A0>The " + source + " marks places you had not found: " + string.Join(", ", names.ToArray()) + ".</color>", 8f, ScreenMessageStyle.UPPER_CENTER);
        }

        // ------------------------------------------------------------------ recovery: reputation and science

        public static void OnRecovered(ProtoVessel pv)
        {
            if (pv == null || Goods.Count == 0) return;
            var counts = new Dictionary<string, int>();
            try
            {
                foreach (ProtoPartSnapshot pps in pv.protoPartSnapshots)
                {
                    if (Goods.ContainsKey(pps.partName)) counts[pps.partName] = (counts.ContainsKey(pps.partName) ? counts[pps.partName] : 0) + 1;
                    foreach (ProtoPartModuleSnapshot pm in pps.modules)
                        if (pm.moduleName == "ModuleInventoryPart" && pm.moduleValues != null) ScanStored(pm.moduleValues, counts);
                }
                foreach (ProtoCrewMember c in pv.GetVesselCrew())
                    if (c != null && c.InventoryNode != null) ScanStored(c.InventoryNode, counts);
            }
            catch (Exception e) { XenoLog.Warn("Artifact recovery scan failed: " + e.Message); }
            if (counts.Count == 0) return;
            var tst = XenoTradeState.Instance;
            if (tst != null) foreach (var kv in counts) tst.Set("recovered:" + kv.Key, tst.Get("recovered:" + kv.Key) + kv.Value);   // story contracts
            float rep = 0f; double sci = 0;
            var lines = new List<string>();
            foreach (var kv in counts)
            {
                GoodDef g = Goods[kv.Key];
                int n = kv.Value;
                float r = g.reputation * n;
                if (r > 0f && Reputation.Instance != null) rep += Reputation.Instance.AddReputation(r, TransactionReasons.VesselRecovery);
                float s = SubmitRecoveryScience(g, n, pv);
                sci += s;
                lines.Add(string.Format("{0} x{1}{2}{3}", g.displayName, n, r > 0 ? string.Format("  +{0:F0} reputation", r) : "", s > 0 ? string.Format("  +{0:F1} science", s) : ""));
            }
            XenoLog.Info("Recovered artifacts: " + string.Join("; ", lines.ToArray()));
            if (KSP.UI.Screens.MessageSystem.Instance != null)
                KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message("Alien artifacts recovered",
                    "The museum and the R&D department are fighting over these:\n\n" + string.Join("\n", lines.ToArray()),
                    KSP.UI.Screens.MessageSystemButton.MessageButtonColor.YELLOW, KSP.UI.Screens.MessageSystemButton.ButtonIcons.ACHIEVE));
        }

        static void ScanStored(ConfigNode n, Dictionary<string, int> counts)
        {
            foreach (ConfigNode c in n.nodes)
            {
                string pn = c.GetValue("partName");
                if (!string.IsNullOrEmpty(pn) && Goods.ContainsKey(pn))
                {
                    int q = 1; c.TryGetValue("quantity", ref q);
                    counts[pn] = (counts.ContainsKey(pn) ? counts[pn] : 0) + Math.Max(1, q);
                }
                ScanStored(c, counts);
            }
        }

        static float SubmitRecoveryScience(GoodDef g, int n, ProtoVessel pv)
        {
            try
            {
                if (g.science <= 0f || ResearchAndDevelopment.Instance == null) return 0f;
                if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX) return 0f;
                ScienceExperiment exp = ResearchAndDevelopment.GetExperiment("xenoArtifact");
                if (exp == null) return 0f;
                CelestialBody body = g.celestialBody ?? FlightGlobals.GetHomeBody();
                ScienceSubject subj = ResearchAndDevelopment.GetExperimentSubject(exp, ExperimentSituations.SrfLanded, g.part, g.displayName, body, "", "");
                subj.scienceCap = g.scienceCap * subj.subjectValue;
                float total = 0f;
                for (int i = 0; i < n; i++) total += KerbalismBridge.SubmitArtifact(ResearchAndDevelopment.Instance, g.science * subj.dataScale, subj, 1f, pv, false);
                return total;
            }
            catch (Exception e) { XenoLog.Warn("Artifact science failed: " + e.Message); return 0f; }
        }
    }

    /// <summary>Save-game state: market stock, vault contents, a town's anger, study and dialogue progress.</summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.FLIGHT, GameScenes.SPACECENTER, GameScenes.TRACKSTATION)]
    public class XenoTradeState : ScenarioModule
    {
        public static XenoTradeState Instance { get; private set; }
        public readonly Dictionary<string, double> Num = new Dictionary<string, double>();          // "stock:<market>:<good>:<day>", "vaultG:<lair>", ...
        public readonly Dictionary<string, double> AngerUntil = new Dictionary<string, double>();   // lair -> UT

        public override void OnAwake()
        {
            base.OnAwake(); Instance = this;
            GameEvents.onVesselRecovered.Add(OnRecovered);
        }
        void OnDestroy() { GameEvents.onVesselRecovered.Remove(OnRecovered); if (Instance == this) Instance = null; }
        void OnRecovered(ProtoVessel pv, bool quick) { XenoTrade.OnRecovered(pv); }

        public double Get(string k, double def = 0) { double v; return Num.TryGetValue(k, out v) ? v : def; }
        public void Set(string k, double v) { Num[k] = v; }

        public bool Angry(string lair) { double t; return lair != null && AngerUntil.TryGetValue(lair, out t) && Planetarium.GetUniversalTime() < t; }

        public override void OnLoad(ConfigNode node)
        {
            Num.Clear(); AngerUntil.Clear();
            ConfigNode n = node.GetNode("NUM");
            if (n != null) foreach (ConfigNode.Value v in n.values) { double d; if (double.TryParse(v.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) Num[v.name] = d; }
            n = node.GetNode("ANGER");
            if (n != null) foreach (ConfigNode.Value v in n.values) { double d; if (double.TryParse(v.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) AngerUntil[v.name] = d; }
        }

        public override void OnSave(ConfigNode node)
        {
            ConfigNode n = node.AddNode("NUM");
            foreach (var kv in Num) n.AddValue(kv.Key, kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            n = node.AddNode("ANGER");
            foreach (var kv in AngerUntil) n.AddValue(kv.Key, kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Added to every EVA kerbal: trade with merchants, take coins from a treasury (the wardens will not like it),
    /// study a settlement's writings and monuments.
    /// </summary>
    public class ModuleXenoSettlement : PartModule
    {
        float uiTimer;
        LairInstance lair;
        SettlementDef sdef;
        CreatureController merchant;
        bool closedSaid;
        StudyDef study;
        GatherDef gather; WorkDef work; CreatureController worker;
        GatherDef digging; float digLeft; ScreenMessage digMsg;
        bool inVault, warned;
        double nextAlarm;
        bool showTrade;
        Rect win = new Rect(120, 100, 600, 560);
        Vector2 scroll;
        MarketDef market;
        string tradeNote = "";
        CreatureController harvestTarget, harvesting; float harvestLeft; ScreenMessage harvestMsg;
        CaravanRun caravanRun;                                  // a road caravan's merchant is the one in reach (XenoRoads.cs)
        RoadPiece portal;                                       // standing at a tunnel mouth

        ProtoCrewMember Crew { get { return part.protoModuleCrew != null && part.protoModuleCrew.Count > 0 ? part.protoModuleCrew[0] : null; } }
        string Who { get { return Crew != null ? Crew.name : vessel.vesselName; } }
        void Msg(string s, float t = 4f) { ScreenMessages.PostScreenMessage(s, t, ScreenMessageStyle.UPPER_CENTER); }
        double Day(LanguageDef d) { return d != null ? d.DayIndex(Planetarium.GetUniversalTime()) : Math.Floor(Planetarium.GetUniversalTime() / 21600.0); }
        LanguageDef Lang(string name) { LanguageDef d; return name != null && XenoLanguages.All.TryGetValue(name, out d) ? d : null; }

        bool HasCommunicator()
        {
            var inv = XenoTrade.Inventory(part);
            if (inv == null) return false;
            try
            {
                foreach (string pn in inv.InventoryPartsList)
                {
                    AvailablePart ap = PartLoader.getPartInfoByName(pn);
                    if (ap != null && ap.partPrefab != null && ap.partPrefab.FindModuleImplementing<ModuleXenoCommunicator>() != null) return true;
                }
            }
            catch (Exception swallowedEx) { XenoLog.Swallowed("XenoTrade:642", swallowedEx); }
            return false;
        }

        Vector3d SpotPos(LairInstance L, string name, out bool found)
        {
            found = false;
            Transform t = L.FindChild(name);
            if (t != null) { found = true; return t.position; }
            return L.transform.position;
        }

        // ------------------------------------------------------------------ events

        [KSPEvent(guiActive = true, guiName = "Trade", active = false)]
        public void Trade()
        {
            if (merchant == null || (sdef == null && caravanRun == null)) return;
            var st = XenoTradeState.Instance;
            MarketDef m;
            if (caravanRun != null)
            {
                if (string.IsNullOrEmpty(caravanRun.def.market) || !XenoTrade.Markets.TryGetValue(caravanRun.def.market, out m)) { Msg("The caravan's goods are all spoken for."); return; }
            }
            else
            {
                if (st != null && st.Angry(sdef.lair)) { Msg("The merchant covers the wares and turns away: nobody here trades with thieves. (Come back in a few days.)", 6f); return; }
                if (string.IsNullOrEmpty(sdef.market) || !XenoTrade.Markets.TryGetValue(sdef.market, out m)) { Msg("This merchant has nothing to sell you."); return; }
            }
            LanguageDef d = Lang(m.language);
            if (!XenoTrade.StageReached(d, m.minStage) && !HasCommunicator())
            {
                var stg = d != null ? d.stages[Math.Max(0, XenoTrade.StageIndex(d, m.minStage))] : null;
                Msg(string.Format("The merchant holds up fingers and coins and says a great deal, but you cannot follow the haggling. Learn more {0} first ({1}), or bring a communicator.",
                    d != null ? d.displayName : "of their language", stg != null ? stg.displayName : m.minStage), 7f);
                return;
            }
            market = m; showTrade = true; tradeNote = m.greeting;
            if (st != null) st.Set("seen:" + m.name, 1);                              // its prices are known from now on
        }

        [KSPEvent(guiActive = true, guiName = "Harvest", active = false)]
        public void Harvest()
        {
            if (harvesting != null) { harvesting = null; if (harvestMsg != null) ScreenMessages.RemoveMessage(harvestMsg); Msg("You stop."); return; }
            var c = harvestTarget; if (c == null || c.def.harvest == null) return;
            var st = XenoTradeState.Instance; if (st == null) return;
            var h = c.def.harvest;
            if (st.Get(HarvestKey(c)) >= h.perDay) { Msg("This one has been picked clean today. Come back tomorrow, or find another."); return; }
            harvesting = c; harvestLeft = h.seconds;
            harvestMsg = ScreenMessages.PostScreenMessage(h.verb + "...", h.seconds + 1f, ScreenMessageStyle.UPPER_CENTER);
        }

        string HarvestKey(CreatureController c)
        {
            double dayLen = c.body.solarDayLength > 1 ? c.body.solarDayLength : 21600.0;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "harvest:{0}:{1:F4}:{2:F4}:{3}", c.def.name, c.lat, c.lon, Math.Floor(Planetarium.GetUniversalTime() / dayLen));
        }

        void FinishHarvest()
        {
            var c = harvesting; harvesting = null;
            if (harvestMsg != null) ScreenMessages.RemoveMessage(harvestMsg);
            var st = XenoTradeState.Instance; var inv = XenoTrade.Inventory(part);
            if (c == null || st == null || inv == null) return;
            var h = c.def.harvest;
            int got = XenoTrade.Add(inv, h.good, h.count);
            if (got <= 0) { Msg("Your hands are full: you have nowhere to put it."); return; }
            string k = HarvestKey(c); st.Set(k, st.Get(k) + 1);
            st.Set("gathered:" + h.good, st.Get("gathered:" + h.good) + got);
            GoodDef gd = XenoTrade.Good(h.good);
            Msg("<color=#9CF0C8>" + (string.IsNullOrEmpty(h.text) ? Who + " has " + (gd != null ? gd.displayName : h.good) + "." : h.text.Replace("%who%", Who)) + "</color>", 6f);
            XenoTrade.OnAcquired(gd, vessel, Who);
        }

        [KSPEvent(guiActive = true, guiName = "Open saddlebags", active = false)]
        public void Bags()
        {
            var c = Saddlebags.BagBeastNear(vessel);
            if (c != null && Saddlebags.Instance != null) Saddlebags.Instance.Open(vessel, c);
        }

        [KSPEvent(guiActive = true, guiName = "Walk through the tunnel", active = false)]
        public void Tunnel()
        {
            if (portal == null || XenoRoads.Instance == null || vessel != FlightGlobals.ActiveVessel) return;
            XenoRoads.Instance.ThroughTunnel(vessel, portal);
        }

        [KSPEvent(guiActive = true, guiName = "Study", active = false)]
        public void Study()
        {
            if (study == null || lair == null) return;
            var st = XenoTradeState.Instance; if (st == null) return;
            string key = "study:" + lair.def.name + ":" + study.name;
            if (study.once && st.Get(key + ":done") > 0) { Msg("You have already studied " + study.displayName + "."); return; }
            ProtoCrewMember k = Crew;
            if (!string.IsNullOrEmpty(study.requiredTrait) && (k == null || !string.Equals(k.trait, study.requiredTrait, StringComparison.OrdinalIgnoreCase)))
            { Msg("Only a " + study.requiredTrait + " can make sense of " + study.displayName + "."); return; }
            string biome = Geo.Biome(vessel.mainBody, vessel.latitude, vessel.longitude);
            if (study.kind == "language")
            {
                LanguageDef d = Lang(study.language);
                if (d == null) return;
                if (!XenoTrade.StageReached(d, study.minStage))
                {
                    var sg = d.stages[Math.Max(0, XenoTrade.StageIndex(d, study.minStage))];
                    Msg(string.Format("Rows of wedge-and-hook signs. Without more {0} ({1}) they are just marks.", d.displayName, sg.displayName), 6f); return;
                }
                double day = Day(d);
                string dk = key + ":day"; if (st.Get(dk, -1) != day) { st.Set(dk, day); st.Set(key + ":n", 0); }
                if (st.Get(key + ":n") >= study.perDay) { Msg("The scholars gently take the tablets away: enough for today."); return; }
                st.Set(key + ":n", st.Get(key + ":n") + 1);
                bool comm = HasCommunicator();
                int lvl = (k != null ? k.experienceLevel : 0) + (comm ? 2 : 0);
                bool trained = string.IsNullOrEmpty(d.requiredTrait) || (k != null && string.Equals(k.trait, d.requiredTrait, StringComparison.OrdinalIgnoreCase));
                float gain = study.points * (1f + 0.5f * lvl) * (trained ? 1f : (comm ? 0.5f : 0f));
                if (gain <= 0f) { Msg("Only a " + d.requiredTrait + " (or someone with a communicator) can learn from the tablets."); return; }
                Msg("<color=#C8B08A>" + Who + " spends hours with " + study.displayName + ".</color>", 5f);
                st.Set(key + ":done", 1);                                         // story contracts: "has studied it"
                ModuleXenoConverse.Advance(this, d, gain, lvl, comm, Who);
                if (study.science > 0f) XenoScience.Collect(this, "xenoStudy", lair.def.name + "_" + study.name, study.displayName, study.science, biome, study.text);
            }
            else
            {
                if (st.Get(key + ":done") <= 0 && !string.IsNullOrEmpty(study.text) && KSP.UI.Screens.MessageSystem.Instance != null)
                    KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message(lair.def.displayName + ": " + study.displayName, study.text,
                        KSP.UI.Screens.MessageSystemButton.MessageButtonColor.ORANGE, KSP.UI.Screens.MessageSystemButton.ButtonIcons.ACHIEVE));
                st.Set(key + ":done", 1);
                Msg("<color=#C8B08A>" + Who + " studies " + study.displayName + ".</color>", 5f);
                if (study.science > 0f) XenoScience.Collect(this, "xenoStudy", lair.def.name + "_" + study.name, study.displayName, study.science, biome, study.text);
            }
        }

        [KSPEvent(guiActive = true, guiName = "Gather", active = false)]
        public void Gather()
        {
            if (digging != null) { digging = null; Msg("You stop."); return; }
            if (gather == null || lair == null) return;
            var st = XenoTradeState.Instance; if (st == null) return;
            if (st.Angry(sdef.lair)) { Msg("Two of them step in front of the face and fold their arms. Not after what you did."); return; }
            LanguageDef d = Lang(gather.language);
            if (!XenoTrade.StageReached(d, gather.minStage) && !HasCommunicator())
            { Msg("They watch you warily. Learn a little more of their language before you help yourself.", 5f); return; }
            double day = Day(d); string dk = "gather:" + sdef.lair + ":" + gather.name + ":" + day;
            if (st.Get(dk) >= gather.perDay) { Msg("A miner takes the pick gently from your hands: the face is worked out for today."); return; }
            var inv = XenoTrade.Inventory(part);
            if (inv == null || (inv.FirstEmptySlot() < 0 && !inv.ContainsPart(gather.good))) { Msg("Your hands are full: you have nowhere to put it."); return; }
            digging = gather; digLeft = Mathf.Max(0.5f, gather.seconds);
            digMsg = new ScreenMessage("", 2f, ScreenMessageStyle.UPPER_CENTER);
            Msg(Who + ": " + gather.verb.ToLowerInvariant() + "...", 2f);
        }

        void FinishGather()
        {
            GatherDef g = digging; digging = null;
            if (digMsg != null) ScreenMessages.RemoveMessage(digMsg);
            var st = XenoTradeState.Instance; var inv = XenoTrade.Inventory(part);
            if (g == null || st == null || inv == null || sdef == null) return;
            int got = XenoTrade.Add(inv, g.good, g.count);
            if (got <= 0) { Msg("Your hands are full: you have nowhere to put it."); return; }
            double day = Day(Lang(g.language)); string dk = "gather:" + sdef.lair + ":" + g.name + ":" + day;
            st.Set(dk, st.Get(dk) + 1);
            st.Set("gathered:" + g.good, st.Get("gathered:" + g.good) + got);
            GoodDef gd = XenoTrade.Good(g.good);
            Msg("<color=#C8B08A>" + (string.IsNullOrEmpty(g.text) ? Who + " has " + (gd != null ? gd.displayName : g.good) + "." : g.text.Replace("%who%", Who)) + "</color>  (" + Math.Max(0, g.perDay - (int)st.Get(dk)) + " more today)", 6f);
            XenoTrade.OnAcquired(gd, vessel, Who);
        }

        [KSPEvent(guiActive = true, guiName = "Work", active = false)]
        public void Work()
        {
            if (work == null || sdef == null) return;
            var st = XenoTradeState.Instance; var inv = XenoTrade.Inventory(part);
            if (st == null || inv == null) return;
            WorkDef w = work;
            if (st.Angry(sdef.lair)) { Msg("The smith turns back to the furnace. Nobody here works for thieves."); return; }
            if (worker == null)
            {
                bool asleep = false;                                     // tell "nobody lives here" from "they're in bed"
                if (XenoSpawner.Instance != null)
                    foreach (var c in XenoSpawner.Instance.Creatures)
                        if (c != null && c.homeLair == lair && !c.AtWork && string.Equals(c.variant, w.workerVariant, StringComparison.OrdinalIgnoreCase)) { asleep = true; break; }
                Msg(asleep ? "The " + w.workerVariant + " has banked the fire and gone to sleep. Come back in the morning."
                           : "Nobody is at the " + w.displayName + " to do it for you. Come back when they are at work.");
                return;
            }
            LanguageDef d = Lang(w.language);
            if (!XenoTrade.StageReached(d, w.minStage) && !HasCommunicator())
            { Msg("The " + w.workerVariant + " looks at what you hold out, then at you, and waits. You cannot explain what you want yet.", 5f); return; }
            GoodDef gin = XenoTrade.Good(w.input), gout = XenoTrade.Good(w.output);
            if (gin == null || gout == null) return;
            if (XenoTrade.Count(inv, w.input) < w.inputCount) { Msg(string.Format("The {0} wants {1} x {2} for that. You have {3}.", w.workerVariant, w.inputCount, gin.displayName, XenoTrade.Count(inv, w.input))); return; }
            int gs, ss; if (XenoTrade.Purse(inv, out gs, out ss) + 1e-3f < w.fee) { Msg(string.Format("The fee is {0:F0} silver, and you cannot pay it.", w.fee)); return; }
            double day = Day(d); string dk = "work:" + sdef.lair + ":" + w.name + ":" + day;
            if (st.Get(dk) >= w.perDay) { Msg("The furnace is full for today. Come back tomorrow."); return; }
            if (!XenoTrade.Remove(inv, w.input, w.inputCount)) return;
            if (w.fee > 0f && !XenoTrade.Pay(inv, w.fee)) { XenoTrade.Add(inv, w.input, w.inputCount); Msg("You cannot pay the fee."); return; }
            int got = XenoTrade.Add(inv, w.output, w.outputCount);
            if (got <= 0) { XenoTrade.Add(inv, w.input, w.inputCount); Msg("You have nowhere to put it."); return; }
            st.Set(dk, st.Get(dk) + 1);
            st.Set("made:" + w.output, st.Get("made:" + w.output) + got);
            Msg("<color=#FFC080>" + (string.IsNullOrEmpty(w.text) ? "The work is done." : w.text.Replace("%who%", Who)) + "</color>", 7f);
            XenoTrade.OnAcquired(gout, vessel, Who);
        }

        [KSPEvent(guiActive = true, guiName = "Take gold coins", active = false)]
        public void TakeGold() { Take(true); }

        [KSPEvent(guiActive = true, guiName = "Take silver coins", active = false)]
        public void TakeSilver() { Take(false); }

        void Take(bool gold)
        {
            if (!inVault || sdef == null || sdef.vault == null) return;
            var st = XenoTradeState.Instance; if (st == null) return;
            var v = sdef.vault;
            string k = (gold ? "vaultG:" : "vaultS:") + sdef.lair;
            int left = (int)st.Get(k, gold ? v.gold : v.silver);
            if (left <= 0) { Msg(gold ? "The gold is gone. Only dust and empty chests." : "The silver chests are empty."); return; }
            var coin = XenoTrade.Goods.Values.Where(g => g.IsCoin).OrderBy(g => g.currency).ToList();
            if (coin.Count == 0) return;
            GoodDef cd = gold ? coin[coin.Count - 1] : coin[0];
            int want = Math.Min(left, gold ? v.takeGold : v.takeSilver);
            int got = XenoTrade.Add(XenoTrade.Inventory(part), cd.part, want);
            if (got <= 0) { Msg("Your inventory is full."); return; }
            st.Set(k, left - got);
            bool first = !st.Angry(sdef.lair);
            st.AngerUntil[sdef.lair] = Planetarium.GetUniversalTime() + v.angerDays * (vessel.mainBody.solarDayLength > 1 ? vessel.mainBody.solarDayLength : 21600.0);
            if (first && Reputation.Instance != null && v.reputationPenalty > 0f)
                Reputation.Instance.AddReputation(-v.reputationPenalty, TransactionReasons.None);
            Msg(string.Format("<color=#FFD070>{0} stuffs {1} {2} into a pocket.</color>  ({3} left)", Who, got, cd.displayName + (got > 1 ? "s" : ""), left - got), 5f);
            if (first) Msg("<color=#FF7060>Theft! The whole town will remember this.</color>", 6f);
            Alarm(true);
        }

        /// <summary>The guards (and only the guards) go for the intruder.</summary>
        void Alarm(bool theft)
        {
            if (lair == null || sdef == null || sdef.vault == null) return;
            var sp = XenoSpawner.Instance; if (sp == null) return;
            int n = 0;
            foreach (var c in sp.Creatures)
            {
                if (c == null || !(c.homeLair == lair || c.lair == lair)) continue;
                if (!string.Equals(c.variant, sdef.vault.guardVariant, StringComparison.OrdinalIgnoreCase)) continue;
                c.Provoke(vessel, sdef.vault.aggroTime); n++;
            }
            if (n > 0 && Planetarium.GetUniversalTime() >= nextAlarm)
            {
                nextAlarm = Planetarium.GetUniversalTime() + 20;
                Msg(theft ? "<color=#FF7060>\"Tesh! Tesh! Tahl-dor!\" The wardens are coming.</color>" : "<color=#FF7060>\"Tesh!\" The wardens lower their spears and charge!</color>", 6f);
            }
        }

        // ------------------------------------------------------------------ per-frame

        public void Update()
        {
            if (!HighLogic.LoadedSceneIsFlight || vessel == null || !vessel.isEVA) return;
            if (digging != null)
            {
                digLeft -= TimeWarp.deltaTime;
                if (digMsg != null)
                {
                    digMsg.message = string.Format("{0}: {1:P0}", digging.verb, Mathf.Clamp01(1f - digLeft / Mathf.Max(0.5f, digging.seconds)));
                    ScreenMessages.PostScreenMessage(digMsg);
                }
                if (digLeft <= 0f) FinishGather();
            }
            if (harvesting != null)
            {
                harvestLeft -= TimeWarp.deltaTime;
                if (harvesting == null || (harvesting.WorldPos - vessel.GetWorldPos3D()).magnitude > harvesting.def.harvest.range + harvesting.def.size * 0.4 + 3)
                { harvesting = null; Msg("You walked away."); }
                else if (harvestLeft <= 0f) FinishHarvest();
            }
            uiTimer -= Time.deltaTime;
            if (uiTimer > 0f) return;
            uiTimer = 0.4f;
            var lm = LairManager.Instance;
            lair = lm != null ? lm.NearestLoaded(vessel, 1500) : null;
            sdef = null; merchant = null; study = null; gather = null; work = null; worker = null;
            bool closedNear = false;
            SettlementDef s;
            if (lair != null && XenoTrade.Settlements.TryGetValue(lair.def.name, out s)) sdef = s;
            Vector3d me = vessel.GetWorldPos3D();
            if (sdef != null)
            {
                // merchants within 8 m
                var sp = XenoSpawner.Instance;
                double best = 8;
                if (sp != null && !string.IsNullOrEmpty(sdef.market))
                    foreach (var c in sp.Creatures)
                    {
                        if (c == null || c.homeLair != lair || !string.Equals(c.variant, sdef.merchantVariant, StringComparison.OrdinalIgnoreCase)) continue;
                        double d = (c.WorldPos - me).magnitude;
                        if (d >= best) continue;
                        if (!c.AtWork) { closedNear = true; continue; }                   // asleep at the stall, or off home for the night
                        best = d; merchant = c;
                    }
                // study points
                double bs = double.MaxValue;
                foreach (var sd in sdef.studies)
                {
                    bool f; Vector3d p = SpotPos(lair, sd.at, out f);
                    if (!f) continue;
                    double d = (p - me).magnitude;
                    if (d < sd.radius && d < bs) { bs = d; study = sd; }
                }
                // gathering places and workshops
                double bg = double.MaxValue;
                foreach (var gd in sdef.gathers)
                {
                    bool f; Vector3d p = SpotPos(lair, gd.at, out f);
                    double d = (p - me).magnitude;
                    if (f && d < gd.radius && d < bg) { bg = d; gather = gd; }
                }
                double bw = double.MaxValue;
                foreach (var wd in sdef.works)
                {
                    bool f; Vector3d p = SpotPos(lair, wd.at, out f);
                    double d = (p - me).magnitude;
                    if (f && d < wd.radius && d < bw) { bw = d; work = wd; }
                }
                if (work != null && XenoSpawner.Instance != null)
                {
                    bool f; Vector3d wp = SpotPos(lair, work.at, out f); double bd = 18;
                    foreach (var c in XenoSpawner.Instance.Creatures)
                    {
                        if (c == null || c.homeLair != lair || !c.AtWork || !string.Equals(c.variant, work.workerVariant, StringComparison.OrdinalIgnoreCase)) continue;
                        double d = (c.WorldPos - wp).magnitude;
                        if (d < bd) { bd = d; worker = c; }
                    }
                }
                // the vault
                bool wasIn = inVault;
                inVault = false;
                if (sdef.vault != null)
                {
                    bool f; Vector3d p = SpotPos(lair, sdef.vault.at, out f);
                    if (f)
                    {
                        double d = (p - me).magnitude;
                        if (d < sdef.vault.warnRadius && !warned && vessel == FlightGlobals.ActiveVessel)
                        { warned = true; Msg("<color=#FFB060>A warden steps across the doorway: \"Tesh!\" This room is not for strangers.</color>", 6f); }
                        if (d > sdef.vault.warnRadius * 2) warned = false;
                        inVault = d < sdef.vault.radius;
                        if (inVault) Alarm(false);
                    }
                }
                if (inVault && !wasIn && vessel == FlightGlobals.ActiveVessel) Msg("<color=#FFD070>Chests of gold and silver coins, stamped with the smith-kings' marks.</color>", 5f);
            }
            caravanRun = null;
            var roads = XenoRoads.Instance;
            if (merchant == null && roads != null)
            {
                CaravanRun run; var cm = roads.CaravanMerchant(me, 8, out run);
                if (cm != null) { merchant = cm; caravanRun = run; }
            }
            if (showTrade && caravanRun != null && merchant != null)                // the caravan waits while you haggle
                merchant.HoldForConversation(Geo.Bearing(merchant.body, merchant.lat, merchant.lon, vessel.latitude, vessel.longitude), 1.5f);
            // something to pick within reach (vashan glowcaps)
            harvestTarget = null;
            if (XenoSpawner.Instance != null)
            {
                double hb = double.MaxValue;
                foreach (var c in XenoSpawner.Instance.Creatures)
                {
                    if (c == null || c.def.harvest == null) continue;
                    double d = (c.WorldPos - me).magnitude - c.def.size * 0.4;
                    if (d < c.def.harvest.range && d < hb) { hb = d; harvestTarget = c; }
                }
            }
            var hv = Events["Harvest"]; hv.active = harvestTarget != null || harvesting != null;
            if (harvesting != null) hv.guiName = "Stop " + harvesting.def.harvest.verb.ToLowerInvariant();
            else if (harvestTarget != null) hv.guiName = harvestTarget.def.harvest.verb + " (" + harvestTarget.def.displayName + ")";
            var bb = Saddlebags.BagBeastNear(vessel); var be = Events["Bags"]; be.active = bb != null;
            if (bb != null) be.guiName = "Open " + bb.def.displayName + "'s saddlebags";
            portal = roads != null ? roads.PortalNear(me) : null;
            var tw = Events["Tunnel"]; tw.active = portal != null;
            if (portal != null) tw.guiName = string.Format("Walk through the tunnel ({0:F0} m)", portal.span.s1 - portal.span.s0);
            var tr = Events["Trade"]; tr.active = merchant != null;
            if (merchant != null) tr.guiName = caravanRun != null ? "Trade with the caravan" : "Trade with the merchant";
            if (closedNear && merchant == null && !closedSaid && vessel == FlightGlobals.ActiveVessel)
            { closedSaid = true; Msg("The stall is shut: its keeper is asleep, or has gone home for the night. Come back by day.", 5f); }
            if (!closedNear) closedSaid = false;
            var ge = Events["Gather"]; ge.active = gather != null || digging != null;
            if (digging != null) ge.guiName = "Stop " + digging.verb.ToLowerInvariant();
            else if (gather != null) ge.guiName = gather.verb;
            var we = Events["Work"]; we.active = work != null;
            if (work != null)
            {
                GoodDef gi = XenoTrade.Good(work.input);
                we.guiName = string.Format("{0} ({1} x {2}{3})", work.verb, work.inputCount, gi != null ? gi.displayName : work.input, work.fee > 0 ? string.Format(" + {0:F0} silver", work.fee) : "");
            }
            if (digging != null && (gather != digging)) { digging = null; Msg("You walked away from the face."); }
            var sv = Events["Study"]; sv.active = study != null;
            if (study != null) sv.guiName = "Study " + study.displayName;
            Events["TakeGold"].active = inVault; Events["TakeSilver"].active = inVault;
            if (showTrade && (merchant == null || (merchant.WorldPos - me).magnitude > 12)) showTrade = false;
        }

        // ------------------------------------------------------------------ trade window

        float uiScaleApplied;

        void OnGUI()
        {
            if (UiScale.Sync(ref uiScaleApplied, ref win)) rich = null;      // the game's UI scale changed: rebuild the styles
            if (!showTrade || market == null || !HighLogic.LoadedSceneIsFlight || vessel != FlightGlobals.ActiveVessel) return;
            GUI.skin = UiScale.Skin;
            win = GUILayout.Window(GetInstanceID(), win, DrawTrade, market.displayName, GUILayout.Width(UiScale.Px(600)), GUILayout.Height(UiScale.Px(560)));
        }

        static GUIStyle rich, small, head, price, note, btn;
        static readonly Dictionary<string, Texture> icons = new Dictionary<string, Texture>();
        int tab;                                                     // 0 buy, 1 sell
        bool noteGood;

        /// <summary>The part's inventory icon (GameData/.../Parts/@thumbs/&lt;name&gt;_icon), cached.</summary>
        static Texture Icon(string part)
        {
            Texture t;
            if (icons.TryGetValue(part, out t)) return t;
            var ap = PartLoader.getPartInfoByName(part);
            if (ap != null && !string.IsNullOrEmpty(ap.partUrl))
            {
                int k = ap.partUrl.LastIndexOf("Parts/", StringComparison.Ordinal);
                string url = k >= 0 ? ap.partUrl.Substring(0, k + 6) + "@thumbs/" + part + "_icon" : null;
                if (url != null) t = GameDatabase.Instance.GetTexture(url, false);
            }
            icons[part] = t;
            return t;
        }

        void Styles()
        {
            if (rich != null) return;
            rich = new GUIStyle(UiScale.Skin.label) { richText = true, wordWrap = true, fontSize = UiScale.Font(13) };
            small = new GUIStyle(rich) { fontSize = UiScale.Font(11) };
            head = new GUIStyle(rich) { fontSize = UiScale.Font(15), fontStyle = FontStyle.Bold };
            price = new GUIStyle(rich) { fontSize = UiScale.Font(14), alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
            note = new GUIStyle(rich) { fontSize = UiScale.Font(13), fontStyle = FontStyle.Italic };
            btn = new GUIStyle(UiScale.Skin.button) { fontSize = UiScale.Font(13), fontStyle = FontStyle.Bold };
        }

        void DrawTrade(int id)
        {
            Styles();
            var inv = XenoTrade.Inventory(part);
            int g, s; float purse = XenoTrade.Purse(inv, out g, out s);
            var st = XenoTradeState.Instance;
            LanguageDef d = Lang(market.language);
            double day = Day(d);
            // purse and the merchant's words
            GUILayout.BeginHorizontal();
            var gi = Icon(CoinPart(true)); var si = Icon(CheapestCoin());
            if (gi != null) GUILayout.Label(gi, GUILayout.Width(UiScale.Px(28)), GUILayout.Height(UiScale.Px(28)));
            GUILayout.Label(string.Format("<b>{0}</b>", g), head, GUILayout.Width(UiScale.Px(36)));
            if (si != null) GUILayout.Label(si, GUILayout.Width(UiScale.Px(28)), GUILayout.Height(UiScale.Px(28)));
            GUILayout.Label(string.Format("<b>{0}</b>", s), head, GUILayout.Width(UiScale.Px(36)));
            GUILayout.Label(string.Format(UiScale.Rich("{0}'s purse: worth <b>{1:F0} silver</b>  <size=11>(a gold coin is {2})</size>"), Who, purse, GoldValue()), rich);
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(tradeNote))
                GUILayout.Label((noteGood ? "<color=#B8E8A0>" : "<color=#F0C8A0>") + tradeNote + "</color>", note);
            GUILayout.Space(UiScale.Px(4));
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(tab == 0, string.Format(" Buy ({0}) ", market.sells.Count), btn)) tab = 0;
            if (market.buys.Count > 0 && GUILayout.Toggle(tab == 1, string.Format(" Sell ({0}) ", market.buys.Count(b => XenoTrade.Count(inv, b.part) > 0)), btn)) tab = 1;
            GUILayout.EndHorizontal();
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(UiScale.Px(380)));
            if (tab == 0)
                foreach (var o in market.sells)
                {
                    string sk = "stock:" + market.name + ":" + o.good + ":" + day;
                    int sold = st != null ? (int)st.Get(sk) : 0, left = o.stock - sold, have = XenoTrade.Count(inv, o.good);
                    GUILayout.BeginHorizontal(UiScale.Skin.box);
                    Row(o.good, o.def.displayName, o.def.description + Elsewhere(o.good, o.price),
                        left > 0 ? string.Format("{0} left today{1}", left, have > 0 ? " - you carry " + have : "") : "<color=#E08080>sold out until tomorrow</color>");
                    GUILayout.Label(string.Format(UiScale.Rich("{0:F0}<size=11> silver</size>"), o.price), price, GUILayout.Width(UiScale.Px(70)));
                    bool can = left > 0 && purse + 1e-3f >= o.price;
                    GUI.enabled = can;
                    if (GUILayout.Button(purse + 1e-3f >= o.price ? "Buy" : "Too dear", btn, GUILayout.Width(UiScale.Px(80)), GUILayout.Height(UiScale.Px(40)))) Buy(o, sk, sold);
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
            else
                foreach (var b in market.buys)
                {
                    string bk = "bought:" + market.name + ":" + b.part + ":" + day;
                    int got = st != null ? (int)st.Get(bk) : 0, have = XenoTrade.Count(inv, b.part), want = Math.Max(0, b.perDay - got);
                    GUILayout.BeginHorizontal(UiScale.Skin.box);
                    Row(b.part, b.displayName, Paid(b.part, b.price),
                        string.Format("you carry {0}; they will take {1} more today", have, want));
                    GUILayout.Label(string.Format(UiScale.Rich("{0:F0}<size=11> silver</size>"), b.price), price, GUILayout.Width(UiScale.Px(70)));
                    GUILayout.BeginVertical(GUILayout.Width(UiScale.Px(80)));
                    GUI.enabled = have > 0 && want > 0;
                    if (GUILayout.Button("Sell 1", btn)) Sell(b, bk, got, 1);
                    if (GUILayout.Button("Sell " + Math.Min(have, want), btn)) Sell(b, bk, got, Math.Min(have, want));
                    GUI.enabled = true;
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close", btn)) showTrade = false;
            GUI.DragWindow();
        }

        void Row(string part_, string title, string desc, string status)
        {
            var ic = Icon(part_);
            if (ic != null) GUILayout.Label(ic, GUILayout.Width(UiScale.Px(56)), GUILayout.Height(UiScale.Px(56)));
            else GUILayout.Space(UiScale.Px(60));
            GUILayout.BeginVertical();
            GUILayout.Label("<b>" + title + "</b>", rich);
            if (!string.IsNullOrEmpty(desc)) GUILayout.Label(desc, small);
            GUILayout.Label(UiScale.Rich("<size=11><color=#C8C8A0>") + status + "</color></size>", small);
            GUILayout.EndVertical();
        }

        /// <summary>Under a sell row: what you paid for one, if a market you have seen sells it.</summary>
        string Paid(string good, float here)
        {
            var st = XenoTradeState.Instance; if (st == null) return "";
            var parts = new List<string>();
            foreach (var m in XenoTrade.Markets.Values)
            {
                if (m == market || st.Get("seen:" + m.name) <= 0) continue;
                foreach (var o in m.sells)
                    if (o.good == good) parts.Add(string.Format("{0:F0} at {1}", o.price, m.displayName.Split(':')[0].Replace(" market", "")));
            }
            return parts.Count == 0 ? "" : "<color=#A0C8E8>Sold for " + string.Join(", ", parts.ToArray()) + "</color>";
        }

        /// <summary>"Fetches 9 at Highvale, 10 at Ruunsul": markets you have traded at that pay more than this price.</summary>
        string Elsewhere(string good, float here)
        {
            var st = XenoTradeState.Instance; if (st == null) return "";
            var parts = new List<string>();
            foreach (var m in XenoTrade.Markets.Values)
            {
                if (m == market || st.Get("seen:" + m.name) <= 0) continue;
                foreach (var b in m.buys)
                    if (b.part == good && b.price > here + 0.5f) parts.Add(string.Format("{0:F0} at {1}", b.price, m.displayName.Split(':')[0].Replace(" market", "")));
            }
            return parts.Count == 0 ? "" : "\n<color=#9FD89F>Fetches " + string.Join(", ", parts.ToArray()) + "</color>";
        }

        string GoldValue()
        {
            var coins = XenoTrade.Goods.Values.Where(x => x.IsCoin).OrderBy(x => x.currency).ToList();
            return coins.Count > 1 ? coins[coins.Count - 1].currency.ToString("F0") + " silver" : "-";
        }

        static string CoinPart(bool highest)
        {
            var coins = XenoTrade.Goods.Values.Where(x => x.IsCoin).OrderBy(x => x.currency).ToList();
            return coins.Count == 0 ? "" : (highest ? coins[coins.Count - 1].part : coins[0].part);
        }

        void Buy(MarketOffer o, string stockKey, int sold)
        {
            var inv = XenoTrade.Inventory(part);
            var st = XenoTradeState.Instance;
            noteGood = false;
            if (inv == null || st == null) return;
            if (XenoTrade.Room(inv, o.good) < 1) { tradeNote = "Your hands are full: you have nowhere to put it."; return; }
            int g0, s0; float before = XenoTrade.Purse(inv, out g0, out s0);
            if (!XenoTrade.Pay(inv, o.price)) { tradeNote = "You cannot afford it."; return; }
            if (XenoTrade.Add(inv, o.good, 1) <= 0)
            {   // refund exactly what was taken
                int g1, s1; float after = XenoTrade.Purse(inv, out g1, out s1);
                XenoTrade.Add(inv, CheapestCoin(), Mathf.RoundToInt(before - after));
                tradeNote = "It does not fit in your inventory. The merchant hands your coins back."; return;
            }
            st.Set(stockKey, sold + 1);
            int g2, s2; XenoTrade.Purse(inv, out g2, out s2);
            noteGood = true;
            tradeNote = string.Format("\"Ena tahl, ena sul.\" The merchant wraps the {0} in a cloth for you. ({1:F0} silver paid; {2} gold and {3} silver left)", o.def.displayName, o.price, g2, s2);
            XenoTrade.OnAcquired(o.def, vessel, Who);
        }

        static bool CanStack(ModuleInventoryPart inv, string good)
        {
            return XenoTrade.Room(inv, good) > 0;
        }

        void Sell(MarketBuy b, string key, int got, int n)
        {
            var inv = XenoTrade.Inventory(part);
            var st = XenoTradeState.Instance;
            noteGood = false;
            if (inv == null || st == null || n <= 0) return;
            int owed = (int)b.price * n;
            if (!XenoTrade.Remove(inv, b.part, n)) { tradeNote = "You fumble in your pack and cannot find it."; return; }
            if (XenoTrade.GiveCoins(inv, owed, true) < owed)
            {   // never take the goods without room for the coins: hand them back
                XenoTrade.Add(inv, b.part, n);
                tradeNote = "You have no room for the coins. Make space in your pack (or your beast's saddlebags) first."; return;
            }
            int paid = XenoTrade.GiveCoins(inv, owed);
            st.Set(key, got + n);
            st.Set("sold:" + b.part, st.Get("sold:" + b.part) + n);
            st.Set("earned", st.Get("earned") + paid);                                  // story contracts: silver earned trading
            noteGood = true;
            tradeNote = n == 1 ? string.Format("The merchant turns the {0} over and over, then counts out {1} silver.", b.displayName, paid)
                               : string.Format("The merchant checks each {0} and counts out {1} silver for the {2}.", b.displayName, paid, n);
            if (paid < owed) tradeNote += string.Format(" ({0} silver would not fit in your pack.)", owed - paid);
        }

        static string CheapestCoin() { var c = XenoTrade.Goods.Values.Where(x => x.IsCoin).OrderBy(x => x.currency).FirstOrDefault(); return c != null ? c.part : null; }
    }

    /// <summary>EVA cargo parts that the plugin treats as artifacts get this for their part info.</summary>
    public class ModuleXenoArtifact : PartModule
    {
        public override string GetInfo()
        {
            var g = XenoTrade.Good(part != null && part.partInfo != null ? part.partInfo.name : null);
            if (g == null) return "An alien artifact.";
            var lines = new List<string>();
            if (g.reputation > 0) lines.Add(string.Format("<b>Recovered:</b> +{0:F0} reputation each", g.reputation));
            if (g.science > 0) lines.Add(string.Format("<b>Recovered:</b> {0:F0} science each (diminishing)", g.science));
            if (g.labScience > 0) lines.Add(string.Format("<b>Lab analysis:</b> {0:F0} science once", g.labScience));
            if (g.IsCoin) lines.Add(string.Format("<b>Currency:</b> worth {0:F0} silver", g.currency));
            if (g.utility == "lantern") lines.Add("Carried on EVA, its glow hides your lamps from things that hunt by light.");
            if (g.utility == "primer") lines.Add(string.Format("Carried in conversation: +{0:P0} comprehension", g.primerBonus));
            if (g.utility == "chart") lines.Add("Reveals the other settlements when you get it.");
            return string.Join("\n", lines.ToArray());
        }
    }
}

namespace Xenobiology
{
    /// <summary>Special speakers (XENO_DIALOGUE): each finished conversation reveals their next story.</summary>
    public static class XenoDialogues
    {
        static void Mail(string title, string body, KSP.UI.Screens.MessageSystemButton.MessageButtonColor col)
        {
            if (KSP.UI.Screens.MessageSystem.Instance != null)
                KSP.UI.Screens.MessageSystem.Instance.AddMessage(new KSP.UI.Screens.MessageSystem.Message(title, body, col, KSP.UI.Screens.MessageSystemButton.ButtonIcons.MESSAGE));
        }

        public static DialogueDef For(CreatureController c, LanguageDef d)
        {
            if (c == null || d == null || string.IsNullOrEmpty(c.variant)) return null;
            string lairName = c.homeLair != null ? c.homeLair.def.name : (c.lair != null ? c.lair.def.name : null);
            foreach (var dd in XenoTrade.Dialogues)
            {
                if (!string.Equals(dd.variant, c.variant, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(dd.language) && dd.language != d.name) continue;
                if (!string.IsNullOrEmpty(dd.lair) && dd.lair != lairName) continue;
                return dd;
            }
            return null;
        }

        /// <returns>extra comprehension (fraction) this session earns: good conversations teach more</returns>
        public static float OnSession(PartModule pm, CreatureController c, LanguageDef d, string who)
        {
            var dd = For(c, d);
            var st = XenoTradeState.Instance;
            if (dd == null || st == null) return 0f;
            var col = KSP.UI.Screens.MessageSystemButton.MessageButtonColor.BLUE;
            if (!XenoTrade.StageReached(d, dd.minStage))
            {
                if (!string.IsNullOrEmpty(dd.before)) ScreenMessages.PostScreenMessage("<color=#E8D8A0>" + dd.before + "</color>", 8f, ScreenMessageStyle.UPPER_CENTER);
                return 0f;
            }
            string k = "dlg:" + dd.name;
            if (st.Get(k + ":greeted") <= 0 && !string.IsNullOrEmpty(dd.greeting))
            {
                st.Set(k + ":greeted", 1);
                ScreenMessages.PostScreenMessage("<color=#E8D8A0>" + dd.greeting + "</color>", 10f, ScreenMessageStyle.UPPER_CENTER);
                Mail(c.def.displayName + " " + c.variant, dd.greeting, col);
            }
            int idx = (int)st.Get(k);
            if (idx >= dd.entries.Count)
            {
                ScreenMessages.PostScreenMessage("<color=#C8C8C8>" + who + " and the " + c.variant + " talk for a long time. There is always more to say.</color>", 5f, ScreenMessageStyle.UPPER_CENTER);
                return 0.25f;
            }
            var e = dd.entries[idx];
            if (!XenoTrade.StageReached(d, e.minStage))
            {
                ScreenMessages.PostScreenMessage("<color=#C8C8C8>The " + c.variant + " is trying to tell you something important, but it is beyond your " + d.displayName + " for now.</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
                return 0.25f;
            }
            st.Set(k, idx + 1);
            Mail(e.title, e.text, col);
            ScreenMessages.PostScreenMessage("<color=#E8D8A0>" + e.title + "</color>  <color=#A0A0A0>(see Messages)</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            Vessel v = pm.vessel;
            if (e.science > 0f)
                XenoScience.Collect(pm, "xenoDialogue", dd.name + "_" + idx, e.title, e.science, Geo.Biome(v.mainBody, v.latitude, v.longitude), e.text, "Conversation notes stored");
            if (!string.IsNullOrEmpty(e.gift))
            {
                int n = XenoTrade.Add(XenoTrade.Inventory(pm.part), e.gift, Math.Max(1, e.giftCount));
                var g = XenoTrade.Good(e.gift);
                if (n > 0)
                {
                    ScreenMessages.PostScreenMessage(string.Format("<color=#FFD070>The {0} gives {1} {2}.</color>", c.variant, who, g != null ? g.displayName : e.gift), 7f, ScreenMessageStyle.UPPER_CENTER);
                    XenoTrade.OnAcquired(g, v, who);
                }
                else ScreenMessages.PostScreenMessage("The " + c.variant + " wants to give you something, but your hands are full.", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            return 0.5f + e.points / 10f;
        }
    }
}
