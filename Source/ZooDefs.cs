using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>Kinds of enclosure at the Xenozoo (Kerbin Xenobiological Park).</summary>
    public enum ZooKind { Paddock, Cage, Aviary, Tank, SeaPen, Vivarium, Megafauna, Dome, HighSecurity, Nocturnal }

    /// <summary>One upgrade level of the facility (LEVEL {} in XENO_ZOO).</summary>
    public class ZooLevelDef
    {
        public int level = 1;
        public string name = "", description = "";
        public double funds;            // career upgrade cost to reach this level
        public float science;           // science-mode upgrade cost (no funds in science saves)
        public double upkeepPerDay;     // career: base daily running cost at this level
        public int keeperSlots = 2;
        public double ticket, spendPerVisitor, visitorCap;   // per visitor (funds); attendance ceiling per day. 0 = defaults by level
    }

    /// <summary>One enclosure (ENCLOSURE {} in XENO_ZOO). Positions are metres in the site frame:
    /// +x = right, +z = toward the sea, y = up from the plateau top.</summary>
    public class ZooEnclosureDef
    {
        public string id, displayName, wing = "";
        public ZooKind kind = ZooKind.Paddock;
        public int level = 1, capacity = 1;
        public float maxSize = 3f;                       // metres
        public float x, z, width = 20f, length = 20f;    // rectangle (footprint)
        public float radius;                             // > 0: circular (aviaries, domes, sea pen)
        public float height = 3f;                        // fences / tank depth / dome & aviary ceiling
        public float floor;                              // y of the enclosure floor (tanks and racks sit on benches)
        public string building = "";                     // tanks and vivarium racks: the hall they stand in
        public string model = "";                        // optional .mu that replaces the procedural build
        public float yaw;                                // model rotation (degrees, clockwise seen from above)
        public float modelScale = 1f;                    // uniform scale for the model (one dome model, several sizes)
        // wedge (a slice of a ring round a hub, Schönbrunn style): outerRadius > 0
        public float hubX, hubZ, innerRadius, outerRadius, angle, span = 40f;   // angle: bearing of the slice's middle (0 = +z, 90 = +x)
        // terrace (Hagenbeck panorama): a raised, barless shelf behind a moat
        public string style = "";                        // "" | terrace
        public float raise, moat = 7f;
        public bool Circular { get { return radius > 0f && !Wedge; } }
        public bool Wedge { get { return outerRadius > 0f; } }
        public bool Terrace { get { return style == "terrace"; } }
        public bool Island { get { return style == "island"; } }      // Monkey Island: kept by a ring of water, no fence
        public bool Pool { get { return style == "pool"; } }          // Lubetkin's Penguin Pool: a wading pool with spiral ramps, for swimmers
        public bool Kopje { get { return style == "kopje"; } }        // a rock outcrop for climbers behind low stone walls
        public bool Petting { get { return style == "petting"; } }    // the children's farm: small, gentle animals, a low picket fence
        public string colour = "";                       // info-panel accent (hex or "r,g,b"); "" = by wing/kind
        /// <summary>Middle of the footprint (wedges: halfway along the slice).</summary>
        public Vector2 Middle
        {
            get
            {
                if (!Wedge) return new Vector2(x, z);
                float a = angle * Mathf.Deg2Rad, r = (innerRadius + outerRadius) * 0.5f;
                return new Vector2(hubX + Mathf.Sin(a) * r, hubZ + Mathf.Cos(a) * r);
            }
        }
        public string KindName { get { return ZooDefs.KindName(kind); } }
    }

    /// <summary>A building on the site (halls, visitor centre). Purely scenery plus floors and walls.</summary>
    public class ZooBuildingDef
    {
        public string id, displayName, model = "";
        public int level = 1;
        public float x, z, width = 20f, length = 12f, height = 6f;
        public Color color = new Color(0.82f, 0.8f, 0.74f);
        public bool glassFront;
        public float yaw;
    }

    /// <summary>A footpath (PATH {}): a straight walk from (x0, z0) to (x1, z1), or a ring round (hubX, hubZ).</summary>
    public class ZooPathDef
    {
        public float x0, z0, x1, z1, width = 5f;
        public float hubX, hubZ, radius;            // radius > 0: a ring
        public Color color = new Color(0.48f, 0.46f, 0.43f);
        public string style = "paved";              // paved | flagstone | gravel | boardwalk
        public bool verge = true, lamps = true, benches = true, trees = true;
    }

    /// <summary>Water on the plateau (WATER {}): a lake (x, z, radius, optional island radius) or a stream along POINTs,
    /// optionally falling over the seawall into the sea.</summary>
    public class ZooWaterDef
    {
        public string type = "lake";                // lake | stream
        public float x, z, radius = 15f, island;    // lake
        public float width = 4f;                    // stream
        public bool falls;                          // stream: a waterfall where it reaches the seawall
        public readonly List<Vector2> points = new List<Vector2>();
    }

    /// <summary>A footbridge (BRIDGE {}) from (x0, z0) to (x1, z1).</summary>
    public class ZooBridgeDef
    {
        public string id = "", displayName = "", style = "stone";   // stone | timber | boardwalk
        public float x0, z0, x1, z1, width = 4.5f, rise = 1.2f;
        public string model = "";                   // optional .mu (spans are scaled along the bridge to fit)
        public float modelSpan = 14f;
    }

    /// <summary>A plaza (PLAZA {}): a paved circle at a junction with an optional centrepiece.</summary>
    public class ZooPlazaDef
    {
        public float x, z, radius = 6f;
        public string feature = "";                 // "" | fountain | planter | statue
        public string model = "";
    }

    /// <summary>The facility: where it goes, its levels and its enclosures (XENO_ZOO, last node wins).</summary>
    public class ZooFacilityDef
    {
        public string title = "Kerbin Xenobiological Park", body = "Kerbin";
        public double lat = double.NaN, lon = double.NaN, heading = double.NaN;   // fixed site; NaN = find a coast near KSC
        public double searchHeading = 90;      // bearing from KSC to look for the shore
        public double minDistance = 1300, maxDistance = 7000;
        public float halfWidth = 150f, back = 130f, front = 110f;   // plateau extents in the site frame
        public float portalX = -30f;           // where the aquarium tunnel leaves the plateau
        public float tunnelRadius = 2.4f, tunnelDepth = 7f, tunnelSlope = 11f;   // degrees
        public float ringRadius = 30f, penNetRadius = 25f;
        public int tunnelLevel = 2;            // level that opens the sea pen and its tunnels
        public float quarantineSlots = 4;
        public readonly List<ZooLevelDef> levels = new List<ZooLevelDef>();
        public readonly List<ZooEnclosureDef> enclosures = new List<ZooEnclosureDef>();
        public readonly List<ZooBuildingDef> buildings = new List<ZooBuildingDef>();
        public readonly List<ZooPathDef> paths = new List<ZooPathDef>();
        public readonly List<ZooWaterDef> waters = new List<ZooWaterDef>();
        public readonly List<ZooBridgeDef> bridges = new List<ZooBridgeDef>();
        public readonly List<ZooPlazaDef> plazas = new List<ZooPlazaDef>();
        public string propLamp = "Xenobiology/Zoo/Models/zoo_lamp", propBench = "Xenobiology/Zoo/Models/zoo_bench", propBin = "Xenobiology/Zoo/Models/zoo_bin",
            propKiosk = "Xenobiology/Zoo/Models/zoo_kiosk", propFountain = "Xenobiology/Zoo/Models/zoo_fountain", propTree = "";
        public bool holograms = true;            // a turning miniature of each species beside its info panel
        public int nightLights = 6;              // real point lights over the biggest plazas at night (0 = none)
        public double upkeepPerResident = 60;    // career: daily cost of each animal (food, vets), on top of the level's upkeep
        public bool entranceRamp = true, slopes = true;   // a ramp from the gate down to the ground; earth slopes round the plateau
        public ZooSkyfariDef skyfari;
        public int MaxLevel { get { return levels.Count == 0 ? 1 : levels.Max(l => l.level); } }
        public ZooLevelDef Level(int n) { return levels.FirstOrDefault(l => l.level == n); }
        public ZooEnclosureDef Enclosure(string id) { return enclosures.FirstOrDefault(e => e.id == id); }
    }

    /// <summary>ZOO {} inside a XENO_LIFEFORM: per-species zoo needs. Everything is optional.</summary>
    public class ZooSpeciesInfo
    {
        public string enclosure;          // force a kind (Paddock, Cage, ...)
        public bool breeds = true;
        public bool? social;              // default: maxGroup > 1
        public bool? needsDome;           // default: worked out from the homeworld's air
        public bool exhibit = true;       // false = never accepted (sentient townsfolk, swarms...)
        public float matureDays = 30f;    // juveniles born at the zoo grow up after this
        public string husbandry, behaviour, lifeHistory;   // keeper's notes revealed by zoo research tiers 1-3
    }

    public static class ZooDefs
    {
        public static ZooFacilityDef Facility;
        public static readonly Dictionary<string, ZooSpeciesInfo> Species = new Dictionary<string, ZooSpeciesInfo>();
        static bool loaded;

        public static void Ensure() { if (!loaded) Load(); }

        public static void Load()
        {
            loaded = true;
            Facility = new ZooFacilityDef();
            Species.Clear();
            ConfigNode[] nodes = GameDatabase.Instance != null ? GameDatabase.Instance.GetConfigNodes("XENO_ZOO") : null;
            if (nodes != null && nodes.Length > 0)
            {
                ConfigNode n = nodes[nodes.Length - 1];
                var f = Facility;
                f.title = n.GetValue("title") ?? f.title;
                f.body = n.GetValue("body") ?? f.body;
                TryD(n, "lat", ref f.lat); TryD(n, "lon", ref f.lon); TryD(n, "heading", ref f.heading);
                TryD(n, "searchHeading", ref f.searchHeading); TryD(n, "minDistance", ref f.minDistance); TryD(n, "maxDistance", ref f.maxDistance);
                n.TryGetValue("halfWidth", ref f.halfWidth); n.TryGetValue("back", ref f.back); n.TryGetValue("front", ref f.front);
                n.TryGetValue("portalX", ref f.portalX);
                n.TryGetValue("tunnelRadius", ref f.tunnelRadius); n.TryGetValue("tunnelDepth", ref f.tunnelDepth); n.TryGetValue("tunnelSlope", ref f.tunnelSlope);
                n.TryGetValue("ringRadius", ref f.ringRadius); n.TryGetValue("penNetRadius", ref f.penNetRadius);
                n.TryGetValue("tunnelLevel", ref f.tunnelLevel); n.TryGetValue("quarantineSlots", ref f.quarantineSlots);
                n.TryGetValue("upkeepPerResident", ref f.upkeepPerResident);
                n.TryGetValue("entranceRamp", ref f.entranceRamp); n.TryGetValue("slopes", ref f.slopes);
                foreach (ConfigNode l in n.GetNodes("LEVEL"))
                {
                    var L = new ZooLevelDef();
                    l.TryGetValue("level", ref L.level);
                    L.name = l.GetValue("name") ?? ("Level " + L.level);
                    L.description = l.GetValue("description") ?? "";
                    l.TryGetValue("funds", ref L.funds); l.TryGetValue("science", ref L.science);
                    l.TryGetValue("upkeepPerDay", ref L.upkeepPerDay); l.TryGetValue("keeperSlots", ref L.keeperSlots);
                    l.TryGetValue("ticket", ref L.ticket); l.TryGetValue("spendPerVisitor", ref L.spendPerVisitor); l.TryGetValue("visitorCap", ref L.visitorCap);
                    f.levels.Add(L);
                }
                foreach (ConfigNode e in n.GetNodes("ENCLOSURE"))
                {
                    var E = new ZooEnclosureDef { id = e.GetValue("id") ?? e.GetValue("name") };
                    if (string.IsNullOrEmpty(E.id)) { XenoLog.Warn("XENO_ZOO ENCLOSURE without id"); continue; }
                    E.displayName = e.GetValue("displayName") ?? E.id;
                    E.wing = e.GetValue("wing") ?? "";
                    string k = e.GetValue("kind");
                    if (!string.IsNullOrEmpty(k)) { try { E.kind = (ZooKind)Enum.Parse(typeof(ZooKind), k, true); } catch { XenoLog.Warn("Zoo enclosure " + E.id + ": unknown kind " + k); } }
                    e.TryGetValue("level", ref E.level); e.TryGetValue("capacity", ref E.capacity); e.TryGetValue("maxSize", ref E.maxSize);
                    e.TryGetValue("x", ref E.x); e.TryGetValue("z", ref E.z);
                    e.TryGetValue("width", ref E.width); e.TryGetValue("length", ref E.length); e.TryGetValue("radius", ref E.radius);
                    e.TryGetValue("height", ref E.height); e.TryGetValue("floor", ref E.floor);
                    E.building = e.GetValue("building") ?? "";
                    E.model = e.GetValue("model") ?? "";
                    e.TryGetValue("yaw", ref E.yaw); e.TryGetValue("modelScale", ref E.modelScale);
                    e.TryGetValue("hubX", ref E.hubX); e.TryGetValue("hubZ", ref E.hubZ);
                    e.TryGetValue("innerRadius", ref E.innerRadius); e.TryGetValue("outerRadius", ref E.outerRadius);
                    e.TryGetValue("angle", ref E.angle); e.TryGetValue("span", ref E.span);
                    E.style = (e.GetValue("style") ?? "").ToLowerInvariant();
                    e.TryGetValue("raise", ref E.raise); e.TryGetValue("moat", ref E.moat);
                    E.colour = e.GetValue("colour") ?? e.GetValue("color") ?? "";
                    if (E.Terrace) E.floor = E.raise;
                    if (E.Wedge) { var m = E.Middle; E.x = m.x; E.z = m.y; }
                    if (f.enclosures.Any(x => x.id == E.id)) f.enclosures.RemoveAll(x => x.id == E.id);   // later patches replace
                    f.enclosures.Add(E);
                }
                foreach (ConfigNode b in n.GetNodes("BUILDING"))
                {
                    var B = new ZooBuildingDef { id = b.GetValue("id") ?? b.GetValue("name") };
                    if (string.IsNullOrEmpty(B.id)) continue;
                    B.displayName = b.GetValue("displayName") ?? B.id;
                    B.model = b.GetValue("model") ?? "";
                    b.TryGetValue("level", ref B.level);
                    b.TryGetValue("x", ref B.x); b.TryGetValue("z", ref B.z);
                    b.TryGetValue("width", ref B.width); b.TryGetValue("length", ref B.length); b.TryGetValue("height", ref B.height);
                    b.TryGetValue("color", ref B.color); b.TryGetValue("glassFront", ref B.glassFront);
                    b.TryGetValue("yaw", ref B.yaw);
                    f.buildings.Add(B);
                }
                ConfigNode sky = n.GetNode("SKYFARI");
                if (sky != null) f.skyfari = ZooSkyfariDef.From(sky);
                foreach (ConfigNode p in n.GetNodes("PATH"))
                {
                    var P = new ZooPathDef();
                    p.TryGetValue("x0", ref P.x0); p.TryGetValue("z0", ref P.z0); p.TryGetValue("x1", ref P.x1); p.TryGetValue("z1", ref P.z1);
                    p.TryGetValue("width", ref P.width); p.TryGetValue("hubX", ref P.hubX); p.TryGetValue("hubZ", ref P.hubZ); p.TryGetValue("radius", ref P.radius);
                    p.TryGetValue("color", ref P.color);
                    P.style = (p.GetValue("style") ?? P.style).ToLowerInvariant();
                    p.TryGetValue("verge", ref P.verge); p.TryGetValue("lamps", ref P.lamps); p.TryGetValue("benches", ref P.benches); p.TryGetValue("trees", ref P.trees);
                    f.paths.Add(P);
                }
                foreach (ConfigNode w in n.GetNodes("WATER"))
                {
                    var W = new ZooWaterDef { type = (w.GetValue("type") ?? "lake").ToLowerInvariant() };
                    w.TryGetValue("x", ref W.x); w.TryGetValue("z", ref W.z); w.TryGetValue("radius", ref W.radius); w.TryGetValue("island", ref W.island);
                    w.TryGetValue("width", ref W.width); w.TryGetValue("falls", ref W.falls);
                    foreach (ConfigNode pt in w.GetNodes("POINT")) { float px = 0, pz = 0; pt.TryGetValue("x", ref px); pt.TryGetValue("z", ref pz); W.points.Add(new Vector2(px, pz)); }
                    f.waters.Add(W);
                }
                foreach (ConfigNode br in n.GetNodes("BRIDGE"))
                {
                    var R = new ZooBridgeDef { id = br.GetValue("id") ?? "", style = (br.GetValue("style") ?? "stone").ToLowerInvariant() };
                    R.displayName = br.GetValue("displayName") ?? "";
                    br.TryGetValue("x0", ref R.x0); br.TryGetValue("z0", ref R.z0); br.TryGetValue("x1", ref R.x1); br.TryGetValue("z1", ref R.z1);
                    br.TryGetValue("width", ref R.width); br.TryGetValue("rise", ref R.rise);
                    R.model = br.GetValue("model") ?? ""; br.TryGetValue("modelSpan", ref R.modelSpan);
                    f.bridges.Add(R);
                }
                foreach (ConfigNode pz in n.GetNodes("PLAZA"))
                {
                    var Z = new ZooPlazaDef();
                    pz.TryGetValue("x", ref Z.x); pz.TryGetValue("z", ref Z.z); pz.TryGetValue("radius", ref Z.radius);
                    Z.feature = (pz.GetValue("feature") ?? "").ToLowerInvariant(); Z.model = pz.GetValue("model") ?? "";
                    f.plazas.Add(Z);
                }
                ConfigNode props = n.GetNode("PROPS");
                if (props != null)
                {
                    f.propLamp = props.GetValue("lamp") ?? f.propLamp; f.propBench = props.GetValue("bench") ?? f.propBench; f.propBin = props.GetValue("bin") ?? f.propBin;
                    f.propKiosk = props.GetValue("kiosk") ?? f.propKiosk; f.propFountain = props.GetValue("fountain") ?? f.propFountain; f.propTree = props.GetValue("tree") ?? f.propTree;
                    props.TryGetValue("holograms", ref f.holograms);
                    props.TryGetValue("nightLights", ref f.nightLights);
                }
            }
            if (Facility.levels.Count == 0) Facility.levels.Add(new ZooLevelDef { level = 1, name = "Field Station" });
            Facility.levels.Sort((a, b) => a.level.CompareTo(b.level));

            // per-species ZOO {} blocks
            foreach (UrlDir.UrlConfig url in GameDatabase.Instance.GetConfigs("XENO_LIFEFORM"))
            {
                ConfigNode z = url.config.GetNode("ZOO");
                string name = url.config.GetValue("name");
                if (z == null || string.IsNullOrEmpty(name)) continue;
                var s = new ZooSpeciesInfo();
                s.enclosure = z.GetValue("enclosure");
                z.TryGetValue("breeds", ref s.breeds);
                z.TryGetValue("exhibit", ref s.exhibit);
                z.TryGetValue("matureDays", ref s.matureDays);
                s.husbandry = z.GetValue("husbandry"); s.behaviour = z.GetValue("behaviour"); s.lifeHistory = z.GetValue("lifeHistory");
                bool b2 = false;
                if (z.TryGetValue("social", ref b2)) s.social = b2;
                if (z.TryGetValue("needsDome", ref b2)) s.needsDome = b2;
                Species[name] = s;
            }
            XenoLog.Info(string.Format("Xenozoo: {0} levels, {1} enclosures, {2} buildings, {3} species ZOO blocks",
                Facility.levels.Count, Facility.enclosures.Count, Facility.buildings.Count, Species.Count));
        }

        static void TryD(ConfigNode n, string key, ref double v)
        {
            string s = n.GetValue(key); double d;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) v = d;
        }

        public static ZooSpeciesInfo Info(LifeformDef d)
        {
            ZooSpeciesInfo s;
            if (d != null && Species.TryGetValue(d.name, out s)) return s;
            return new ZooSpeciesInfo();
        }

        public static string KindName(ZooKind k)
        {
            switch (k)
            {
                case ZooKind.SeaPen: return "Sea Pen";
                case ZooKind.Megafauna: return "Megafauna Pen";
                case ZooKind.Dome: return "Environment Dome";
                case ZooKind.HighSecurity: return "High-Security Cage";
                case ZooKind.Tank: return "Aquarium Tank";
                case ZooKind.Nocturnal: return "Night House Bay";
                default: return k.ToString();
            }
        }

        // ------------------------------------------------------------------ species traits

        public static bool Aquatic(LifeformDef d) { return d.habitat == Habitat.Water || d.habitat == Habitat.Underwater; }
        public static bool Flying(LifeformDef d) { return d.habitat == Habitat.Air || d.habitat == Habitat.Flyer; }

        /// <summary>Dangerous to keepers: attacks, aggro, spores, grabs, stomps or hunts.</summary>
        public static bool Dangerous(LifeformDef d)
        {
            return (d.attack != null && !d.attack.onlyWhenProvoked) || d.aggro != null || d.spores != null || d.grab != null
                || d.stomp != null || d.throwing != null || d.hunt != null || d.health != null && d.aggro != null;
        }

        /// <summary>Does `pred` eat `prey`? HUNT {} or a diet entry naming the prey (or its adult form).</summary>
        public static bool Preys(LifeformDef pred, LifeformDef prey)
        {
            if (pred == null || prey == null || pred == prey) return false;
            if (pred.hunt != null && (pred.hunt.def == prey || pred.hunt.def != null && prey.adultDef == pred.hunt.def)) return true;
            foreach (string s in pred.diet)
                if (string.Equals(s, prey.name, StringComparison.OrdinalIgnoreCase) || prey.adultDef != null && string.Equals(s, prey.adultDef.name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static bool IsPredator(LifeformDef d)
        {
            if (d.hunt != null) return true;
            foreach (string s in d.diet) if (XenoDatabase.Lifeforms.ContainsKey(s)) return true;
            return false;
        }

        /// <summary>Kerbin's air and pressure are close enough to the homeworld's that an open-air enclosure will do.</summary>
        public static bool EnvCompatible(LifeformDef d)
        {
            var info = Info(d);
            if (info.needsDome.HasValue) return !info.needsDome.Value;
            CelestialBody home = d.celestialBody, kerbin = FlightGlobals.GetHomeBody();
            if (home == null || kerbin == null || home == kerbin) return true;
            if (!home.atmosphere) return false;
            if (home.atmosphereContainsOxygen != kerbin.atmosphereContainsOxygen) return false;
            double p = home.atmospherePressureSeaLevel / Math.Max(1.0, kerbin.atmospherePressureSeaLevel);
            return p > 0.4 && p < 2.5;
        }

        /// <summary>Active by night: an ActivityTime.Night species, or one that sleeps through the day.</summary>
        public static bool Nocturnal(LifeformDef d)
        {
            return d.activeTime == ActivityTime.Night || (d.sleep != null && d.sleep.sleepsAt == ActivityTime.Day);
        }

        public static bool Social(LifeformDef d)
        {
            var info = Info(d);
            return info.social.HasValue ? info.social.Value : d.maxGroup > 1;
        }

        /// <summary>null when the species can live in this enclosure, otherwise why not.</summary>
        public static string WhyNot(LifeformDef d, ZooEnclosureDef e)
        {
            if (d == null) return "Unknown species.";
            var info = Info(d);
            if (!info.exhibit) return "The " + d.displayName + " cannot be kept in a zoo.";
            if (!string.IsNullOrEmpty(info.enclosure) && !string.Equals(info.enclosure, e.kind.ToString(), StringComparison.OrdinalIgnoreCase))
                return "Needs a " + info.enclosure + ".";
            if (d.colonyHost != null) return "Lives only on its host species.";
            if (d.swarm) return "Hive swarmers die away from the hive.";
            bool aquatic = Aquatic(d), flying = Flying(d), danger = Dangerous(d), env = EnvCompatible(d);
            if (d.size > e.maxSize) return string.Format("Too big ({0:F1} m; this enclosure takes up to {1:F1} m).", d.size, e.maxSize);
            switch (e.kind)
            {
                case ZooKind.Vivarium:
                    return aquatic && !d.sessile ? "Aquatic: needs a tank." : null;
                case ZooKind.Tank:
                    return aquatic ? null : "Only aquatic species go in tanks.";
                case ZooKind.SeaPen:
                    if (!aquatic) return "Only aquatic species go in the sea pen.";
                    return env || d.celestialBody != null && d.celestialBody.ocean ? null : "Needs a sealed tank (alien water chemistry).";
            }
            if (aquatic) return "Aquatic: needs a tank or the sea pen.";
            if (d.sessile && e.kind != ZooKind.Dome) return "Sessile life goes in the vivarium.";
            switch (e.kind)
            {
                case ZooKind.Paddock:
                    if (flying && d.habitat == Habitat.Air) return "A floater: needs an aviary.";
                    if (danger) return "Dangerous: needs a cage.";
                    if (e.Pool && !(d.swims || d.amphibious || d.walkOnWater)) return "The pool is for swimmers (waterfowl, penguin-like divers, amphibians).";
                    if (e.Petting && (d.temperament == Temperament.Territorial || d.size > e.maxSize)) return "Not gentle enough for the children's farm.";
                    if (d.burrow != null) return "A burrower: needs a cage with a sealed floor.";
                    if (d.unique) return "Megafauna: needs the megafauna pen.";
                    return env ? null : "Needs an environment dome.";
                case ZooKind.Cage:
                    if (d.habitat == Habitat.Air) return "A floater: needs an aviary.";
                    if (d.unique) return "Megafauna: needs the megafauna pen.";
                    if (d.health != null && danger && d.size > 4f) return "Too dangerous: needs the high-security block.";
                    return env ? null : "Needs an environment dome.";
                case ZooKind.Aviary:
                    if (!flying) return "Doesn't fly.";
                    if (danger) return "Dangerous: needs a cage.";
                    return env ? null : "Needs an environment dome.";
                case ZooKind.Megafauna:
                    if (flying && d.habitat == Habitat.Air) return "A floater: needs an aviary.";
                    return d.size >= 6f || d.unique ? null : "Too small for the megafauna pen.";
                case ZooKind.Dome:
                    if (danger) return "Dangerous: needs a cage or the high-security block.";
                    return null;
                case ZooKind.HighSecurity:
                    return danger ? null : "Only dangerous species go in high security.";
                case ZooKind.Nocturnal:
                    if (!Nocturnal(d)) return "Only night-active species live in the Night House.";
                    if (danger && d.size > 3f) return "Too dangerous for a glass-fronted bay.";
                    return null;
            }
            return null;
        }

        /// <summary>How well a species suits a kind (lower = better) so the best free enclosure is chosen.</summary>
        public static int Preference(LifeformDef d, ZooEnclosureDef e)
        {
            int p = 0;
            if (e.kind == ZooKind.Dome) p += EnvCompatible(d) ? 30 : 0;          // domes are for aliens
            if (e.kind == ZooKind.HighSecurity) p += 10;
            if (e.kind == ZooKind.Megafauna) p += d.unique ? 0 : 20;
            if (e.kind == ZooKind.SeaPen) p += d.size < 2.5f ? 15 : 0;             // small fish prefer tanks
            if (e.kind == ZooKind.Nocturnal) p -= 25;                              // night animals belong in the Night House
            if (e.Pool) p -= (d.swims || d.amphibious) ? 20 : 0;                   // swimmers want the pool
            if (e.Petting) p += 8;                                                 // keep the farm for the gentle small ones
            p += Mathf.RoundToInt(Mathf.Clamp(e.maxSize - d.size, 0f, 40f));    // snuggest fit
            return p;
        }
    }
}
