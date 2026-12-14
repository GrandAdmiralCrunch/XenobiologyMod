# Changelog

## Unreleased
- **More natural creature sounds.** Calls can ship several takes (`call_1`, `call_2` …) and never repeat one twice in a row. Pitch and loudness vary a little each time; distant calls are muffled and arrive late; thin air is quieter, vacuum silent, and water muffles calls heard across the surface.
- **Install check and validator cover sounds.** Missing sound files are now reported alongside models and images.
- **For modders: public events.** `XenoEvents` now also has `OnCreatureSpawned`, `OnCreatureKilled`, `OnCreatureRemoved` (with the reason: despawned, killed, captured, eaten or transformed), `OnObserved`, `OnKnowledgeChanged` and `OnExtinction`. See "Plugin API" in the Modder's Guide.
- **For modders: `XENO_PACK`.** Packs declare their name and the config format they were written for (format 1). KSP.log lists installed packs, and Xenobiology warns players when a pack needs a newer version.
- **For modders:** `xeno_tool.py validate` now also catches circular panspermia ancestry, life stages or metamorphoses that loop, HUNT prey and METAMORPHOSIS targets that are missing or on another world, lair residents and flocks that are missing or on another world, and lifeform ids in `diet` followed by other words. A clade parent cycle no longer crashes the validator.
- **Split into separate downloads.** Core (`Xenobiology`) has the plugin, Field Guide, parts and Xenozoo, and no creatures. Kerbin's life is in `XenobiologyKerbin`; Laythe, Eve, Jool, Duna and the moons are in `XenobiologyKerbol`. Install the ones you want, or build your own biospheres on Core alone. Cross-pack panspermia links appear when both packs are installed. **Delete the old `GameData/Xenobiology` before installing**; Xenobiology warns at the main menu if old files are left over.
- **Install check.** At load, every model, silhouette and portrait the configs ask for is checked. If any are missing (an interrupted download or unzip), KSP.log lists them by mod folder and a dialog says which folder to reinstall (GitHub #1).
- **Creatures no longer stay buried on rescaled or re-sculpted terrain.** If a creature was placed below the real ground, its ground check could never find the surface again, so you could hear it but not see it. The check now retries from higher up.
- **Alt+F8 shows the nearest creature**: its distance, height above the ground and whether it is being drawn. **Log nearest creature** writes this to KSP.log for bug reports.

## 0.2.1 (2026-12-13): bug fixes
- **Story contracts no longer fail the moment they are accepted** (GitHub #7, reported by Gutigwolfe). Every `XENO_STORY` contract was given a zero-length deadline. Story contracts now have no deadline unless the story sets `deadlineYears`, and contracts saved under 0.2.0 are repaired on load.
- **Settlement roads sit on the ground and can be walked on** (GitHub #6, reported by Raptor22a). Roads, plazas and walls measured from far away could lock at a coarse terrain height and float 1 to 1.5 m up. Only nearby measurements settle now, and road, path and paving meshes get colliders, so kerbals and townsfolk stand on them.
- **Radial parts attach the right way round** (PR #4 by Dream-eye): bait dispenser, hydrophone, net launcher, specimen grapple, tracking camera, tranquilizer launcher and communicator. The communicator also no longer sinks 3.5 cm into the surface.
- **The Xenolinguistic Communicator can be clicked in the VAB again**: its model had no collider (GitHub #5, reported by Dream-eye).
- Errors the plugin can safely carry on from are now logged once in KSP.log instead of being silently ignored, which makes bug reports more useful.

## 0.2.0 (2026-12-05): hostile life, civilisations, capture gear and new movement
Most of this release is new plugin systems for planet packs. The stock content is the same 107 species as 0.1.0. Two planet packs built on it are released alongside as separate downloads: **Aveina System** (a living world with a civilisation) and **Cimexus System** (a hostile insectoid hive world).

### Combat (optional, per species)
- **`HEALTH {}`**: hit points, armour (fraction and mm), weak-spot bones, ichor in the species' blood colour, corpses that stay for a while, and damage from rams, crashes and landing legs. `HITBOX {}` spheres and boxes replace the automatic hitbox, so vessels can drive between a giant's legs.
- **BDArmory support** (soft dependency, reflection only). Bullets, rockets, missiles and bombs damage creatures, armour penetration follows BDArmory's own rules, and high-explosive rounds detonate. Guard mode, AI pilots, radar, IRST and heat seekers can lock onto hostile creatures through an invisible stand-in marker. If BDArmory changes in a way the hook doesn't recognise, the plugin logs one warning and creatures fall back to collision damage.
- **`ATTACK partDamage`**: creatures damage the part they bite. Without BDArmory each part has a wear pool and explodes when it runs out. Kerbals on EVA can be badly hurt and killed.
- **`AGGRO {}`**: creatures attack vessels that land nearby, or hover low and slow, and call others of their kind.
- **`SPORES {}`**: anti-air. Slow lobbed spore pods with lead and spread that burst into lingering acid clouds. Flying spore species circle and harass.
- **`swarm = true`**: swarm species have their own object pool (up to 120), separate from the wildlife caps.
- **`XENO_HIVE {}`**: solid, destructible hive structures placed in deterministic fields. They have resident populations, an alarm, waves pouring out of their exits, rearming, and damage that persists between visits. A hive can go dormant when its species is extinct.
- **Extinction:** a per-save record of kills and extinctions (`extinguishes`, `killScience`, `extinctionMessage`). Extinct species never spawn again in that save, and the Field Guide marks them EXTINCT with the date and who did it.
- **Colossi:** `STOMP {}` (footfalls shake the camera and crush what is underfoot) and `GRAB {}` (strike, catch, hold, gnaw, fling).
- **Dragons:** `DRAGON {}` (patrols, perching, strafing fire passes, a sleep cycle in its lair) and `HOARD {}` on a lair (loot it with the field kit, if you dare).

### Movement
- **Natural locomotion** for all ground creatures: a smooth heading wobble, personal space so groups don't walk in single file, pace variation, flanking approaches, formations that turn with the leader, and slope whiskers that steer round cliffs. New lifeform keys `meander` and `maxSlope`.
- **Energy flight** for flyers: airspeed follows gravity and drag, so dives gain speed, pull-ups zoom and stalls happen. New FLIGHT keys `diveSpeed`, `diveAngle`, `pullUpAngle`, `pitchRate`, `stoopChance` and `ridgeLift`, and a rider HUD showing airspeed, path angle and DIVE / OVERSPEED / STALL. The Kerbin spiketail now dives, with a new dive animation.

### Civilisations (used by Aveina System)
- **Xenolinguistics:** `XENO_LANGUAGE`. EVA kerbals can converse with speakers of a language to decipher it stage by stage, for a new Xenolinguistics science experiment. The Xenolinguistic Communicator (a late-game inventory part) makes the sessions faster.
- **Trade and towns:** `XENO_GOOD`, `XENO_MARKET`, `XENO_SETTLEMENT`, `XENO_CARAVAN` and `XENO_ROAD`. EVA kerbals can trade with merchants, study a settlement's writings and monuments, and meet townsfolk going about their day.
- **Stories:** `XENO_STORY` (hand-written career contracts) and `XENO_DIALOGUE`.
- **Lairs** can bend fields, paths and outlying buildings to the terrain under them (`conform*` and `snap*` objects in the model).

### Capture and specimen gear
- **Tranquilizer Launcher** (a turret) and a **dart pistol** on the EVA field kit. Sedated animals can be captured from 150 m, and dangerous species must be sedated first.
- **Tranquilizer Dart Pack:** a stackable cargo item holding 12 darts. Reloading the launcher or the pistol uses up one pack, from the kerbal's inventory or from any container on the vessel.
- **Net Launcher:** lobs a net that brings flyers down and holds animals up to 4.5 m for a short while.
- **Bait Dispenser:** lures animals in, with several kinds of bait.
- **Specimen Grapple:** loads a sedated or netted animal into containment on its own vessel, with no EVA needed.
- **Containment:** the CO-Z/A Aqua-Tank for water animals, the CO-Z/XL Megacage for animals up to 8 m, and the Cryo-Stasis Pod, which keeps a specimen alive on any journey.
- Specimens left on an unattended vessel for too long now die. Cryo-Stasis Pods are exempt.

### Xenozoo (beta, off by default)
- An upgradable zoo at the KSC for the animals you bring home. It has themed enclosures, an aquarium with glass tunnels, a Night House, the Skyfari cable car, visitors who pay for tickets, keepers who gain experience, zoo contracts and keeper ribbons.
- It has not been tested in game yet, so it is **switched off**. To try it, set `xenozooEnabled = true` in `GameData/Xenobiology/Settings.cfg`. While it is off, nothing is built at the KSC and no zoo contracts are offered. A zoo already in a save is kept as it is and comes back when the setting is turned on.

### Ribbons
- With **Final Frontier** installed, kerbals earn Xenobiology ribbons for discoveries and other achievements (`XENO_RIBBON` nodes, so planet packs can add their own).

### For modders
- New wiki tutorial, **Creating Your Own Lifeforms**: designing a creature, adding it to any planet, testing it, custom models, patching stock species and publishing a pack.
- **Example pack** (`Extras/ExamplePack` in the repository, also a separate small download): three species and a fossil for stock Kerbin, plus annotated templates for a lifeform and for a new world.
- The Modder's Guide now warns that each `key = value` must be on its own line in a real config, and points to the tutorial.

### Other changes
- The Modder's Guide has new sections on combat, hives, extinction and movement.
- The plugin is now version 0.2.0 (`KSPAssembly Xenobiology 0.2`).

### Compatibility
- Saves from 0.1.0 load as before. New records are added to the existing `XenoScenario` node.
- Combat only applies to species that have a `HEALTH` block. No stock species has one, so stock wildlife behaves as in 0.1.0.
- The combat, civilisation and flight systems are new. Please report anything odd with your `KSP.log`.

## 0.1.0 (2026-10-24): first public release
### Content
- 107 animated species on Kerbin (63), Laythe (37), Eve (5) and Jool (2), each with a 3D model, portrait and Field Guide silhouette.
- Trees of life for Kerbin, Duna (extinct), Laythe, Eve and Jool: 91 clades, 30 fossil types and 4 panspermia events.
- Three lairs: the Cyclops' Cave, the Glowworm Grotto and the Glimmering Reef. One landmark fossil: the Fallen Titan.
- Geysers and fumaroles on Laythe's uplands (new `XENO_FEATURE` node). Geyserkites gather around them.
- With Microbiology Expansion: its microbes are placed on the trees of life, and the Mun, Minmus, Dres, Eeloo and Tylo get microbial biospheres, plus two new crossings (the Munar Splash and the Chlorine Rain).

### Gameplay
- Observation (EVA), fossil study, lair surveys and live specimen capture, each giving science.
- Parts: Xenofauna Tracking Camera, Hydrophone, CO-Z Containment Unit.
- Lab analysis: scientists in any science lab analyse CO-Z specimens and fossil samples. Each new species or fossil type analysed gives science and +1 evidence for its lineage.
- Rideable sleeping animals.

### For modders
- Config-driven content: `XENO_BIOSPHERE`, `XENO_CLADE`, `XENO_LIFEFORM`, `XENO_FOSSIL`, `XENO_PANSPERMIA`, `XENO_LAIR`, `XENO_FEATURE`.
- `xeno_tool.py` validates configs, prints trees and renders silhouettes.
- `FOREST {}` lairs (generated forests) are in the plugin but marked experimental. No stock forest ships in this release.
