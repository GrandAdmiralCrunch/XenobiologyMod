using System;
using System.Collections.Generic;

namespace Xenobiology
{
    /// <summary>The kinds of xenobiology achievement other systems (Final Frontier ribbons, contracts) can react to.</summary>
    public enum XenoAchievement
    {
        Discover,     // a kerbal observed a species (subject = species name)
        Capture,      // a live specimen went into a CO-Z unit (subject = species name)
        Analyse,      // a lab analysis finished (subject = "species:x" / "fossil:x" / artifact key)
        Fossil,       // a fossil outcrop was studied (subject = fossil name)
        Clade,        // a clade was resolved in a tree of life (subject = clade name)
        Panspermia,   // a panspermia event was confirmed (subject = event name)
        LairSurvey,   // a lair's interior was surveyed (subject = lair name)
        ZooKeeping,   // another whole day of service as a Xenozoo keeper (counter = days served)
    }

    /// <summary>One achievement, passed to XenoEvents.OnAchievement.</summary>

    public class XenoAchievementEvent
    {
        public XenoAchievement kind;
        public string subject = "";
        public string body = "";
        /// <summary>True when this is the first achievement of this kind anywhere in the save (world first).</summary>
        public bool firstEver;
        /// <summary>True when the subject is new to the whole save (a brand-new species, fossil type, ...).</summary>
        public bool newToSave;
        /// <summary>Kerbals credited with it. May be empty (e.g. a probe or a MicrobiologyExpansion poll).</summary>
        public readonly List<ProtoCrewMember> crew = new List<ProtoCrewMember>();

        public override string ToString()
        {
            var names = new List<string>();
            foreach (var k in crew) if (k != null) names.Add(k.name);
            return kind + " '" + subject + "' on " + body + (firstEver ? " [world first]" : "") + (newToSave ? " [new]" : "") + " by " + (names.Count == 0 ? "nobody" : string.Join(", ", names.ToArray()));
        }
    }

    /// <summary>Why a creature left the world. Passed to <see cref="XenoEvents.OnCreatureRemoved"/>.</summary>
    public enum XenoRemoval
    {
        Despawned,      // out of range, scene change, or tidied away by its lair, town or zoo
        Killed,         // its health reached zero (the corpse may stay for a while)
        Captured,       // loaded into a CO-Z unit, carrier, net or other container
        Eaten,          // caught by a predator (HUNT)
        Transformed,    // became another species (METAMORPHOSIS); OnCreatureSpawned follows for the new form
    }

    /// <summary>
    /// The public events of Xenobiology Core, for other mods to build on. These are part of the stable API:
    /// names and arguments only change with a new <see cref="XenoDatabase.FormatVersion"/>.
    ///
    /// Every event is raised on the main thread. A listener that throws is logged and skipped; the others still run.
    /// Achievements are raised after XenoScenario's records are updated, so listeners can read
    /// XenoScenario.Instance.Records for up-to-date per-kerbal counters. Nothing in Core references Final Frontier
    /// or Contract Configurator; their bridges subscribe here like any other mod.
    /// </summary>
    public static class XenoEvents
    {
        /// <summary>A discovery, capture, analysis or other milestone (see <see cref="XenoAchievement"/>).</summary>
        public static event Action<XenoAchievementEvent> OnAchievement;

        /// <summary>A creature was created in the world and initialised. Fired for wild creatures, lair residents,
        /// townsfolk and Xenozoo animals alike.</summary>
        public static event Action<CreatureController> OnCreatureSpawned;

        /// <summary>A creature's health reached zero: (the creature, the vessel that killed it or null).
        /// Its corpse stays for a while; OnCreatureRemoved with Killed follows when it is gone.</summary>
        public static event Action<CreatureController, Vessel> OnCreatureKilled;

        /// <summary>A creature is about to leave the world, and why. Its fields are still readable.</summary>
        public static event Action<CreatureController, XenoRemoval> OnCreatureRemoved;

        /// <summary>A species was observed: (species, who observed it, biome display name, first sighting in this save).</summary>
        public static event Action<LifeformDef, string, string, bool> OnObserved;

        /// <summary>The save's knowledge changed: a discovery, fossil study, clade or panspermia reveal.
        /// Re-read XenoScenario.Instance rather than relying on the cause.</summary>
        public static event Action OnKnowledgeChanged;

        /// <summary>A species went extinct in this save (species name).</summary>
        public static event Action<string> OnExtinction;

        internal static void Fire(XenoAchievementEvent e)
        {
            XenoLog.Dbg("Achievement: " + e);
            Raise(OnAchievement, h => h(e), "OnAchievement");
        }

        internal static void Spawned(CreatureController c) { Raise(OnCreatureSpawned, h => h(c), "OnCreatureSpawned"); }
        internal static void Killed(CreatureController c, Vessel by) { Raise(OnCreatureKilled, h => h(c, by), "OnCreatureKilled"); }
        internal static void Removed(CreatureController c, XenoRemoval why) { Raise(OnCreatureRemoved, h => h(c, why), "OnCreatureRemoved"); }
        internal static void Observed(LifeformDef l, string observer, string biome, bool isNew) { Raise(OnObserved, h => h(l, observer, biome, isNew), "OnObserved"); }
        internal static void KnowledgeChanged() { Raise(OnKnowledgeChanged, h => h(), "OnKnowledgeChanged"); }
        internal static void Extinct(string species) { Raise(OnExtinction, h => h(species), "OnExtinction"); }

        static void Raise<T>(T evt, Action<T> call, string what) where T : class
        {
            var d = evt as Delegate;
            if (d == null) return;
            foreach (Delegate h in d.GetInvocationList())
            {
                try { call((T)(object)h); }
                catch (Exception ex) { XenoLog.Error(what + " listener failed: " + ex); }
            }
        }
    }
}
