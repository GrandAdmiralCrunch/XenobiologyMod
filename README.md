# Xenobiology

**Animated alien wildlife, fossils and trees of life for Kerbal Space Program 1.12.**

Xenobiology puts living, moving creatures on the planets of the Kerbol system. Herds graze, flocks take off when you land, things swim under Laythe's waves, and some of them do not want you there. Scientists can study fossils in the rock, catch small animals for the lab, and fill in a Field Guide where each world's tree of life is revealed branch by branch, including the panspermia events that carried life from one world to another.

> **Status: v0.2.1.** Bug fixes for 0.2.0, which added capture gear, combat, hives, extinction, civilisations and new creature movement for planet packs, plus the Xenozoo as an opt-in beta. Expect rough edges. Please report problems with your `KSP.log` attached (see [Reporting bugs](#reporting-bugs)).

**Planet packs built on Xenobiology** (separate downloads):
- **Aveina System**: a living world of fungal forests, kaiju and coral seas, home to the Aveinai, a people you can learn to talk to and trade with. It has a dragon too.
- **Cimexus System**: a hostile, ringed desert world held by a single insect hive mind. Bring guns (BDArmory supported).

## Features
- **107 animated species** on Kerbin, Laythe, Eve and Jool: grazing herds, birds, insects, ocean life, a cyclops that throws boulders, sky leviathans and more. Each has its own behaviour (skittish, curious, territorial, aggressive), daily routine, sounds and particle effects.
- **Field Guide** (toolbar button): species pages with portraits and silhouettes, a fossil catalogue, and an interactive **tree of life** for every biosphere. Branches stay hidden until you gather enough evidence.
- **Panspermia.** Some trees lead back to another world. Find the evidence and the Field Guide links the two trees: Duna seeded Kerbin, Kerbin's sea life reached Laythe, Laythe's animals fell into Jool's sky.
- **30 fossil types** (one of them a kilometre-long landmark) for scientists to study on EVA. Each adds evidence to the lineages it belongs to.
- **Lairs:** the Cyclops' Cave, the Glowworm Grotto, and the Glimmering Reef, a 200 m coral reef with tunnels and a cavern you can dive through.
- **Geysers and fumaroles** on Laythe's uplands, with geyserkites riding their steam.
- **Parts:** a Xenofauna Tracking Camera, a Hydrophone that hears sea life up to 4 km away, and the CO-Z Containment Unit for live specimens.
- **Capture gear:** a tranquilizer launcher and dart pistol, dart packs, a net launcher, a bait dispenser, a specimen grapple for uncrewed rovers, and containers for water animals, big animals (up to 8 m) and long journeys (cryo-stasis).
- **Xenozoo (beta, off by default):** a zoo at the KSC for the animals you bring home, with visitors, keepers and contracts. Set `xenozooEnabled = true` in `Settings.cfg` to try it.
- **Lab analysis.** Scientists in a Mobile Processing Lab (or any science lab) can analyse CO-Z specimens and fossil samples for extra science and extra evidence in the tree of life.
- **Rideable animals:** some sleeping creatures can be mounted by an EVA kerbal. Ridden flyers dive, stall and ride updrafts.
- **Science** in career and science modes for observations, photographs, recordings, fossil surveys, lair surveys, specimens and lab analyses.
- **For modders:** everything is defined in config files, so a planet pack can add a whole ecosystem without C#. Start with the wiki tutorial [Creating Your Own Lifeforms](../../wiki/Creating-Your-Own-Lifeforms) and the example pack in `Extras/ExamplePack`; every key is in the [Modder's Guide](GameData/Xenobiology/ModdersGuide.md). New in 0.2:
  - **hostile life:** health and armour, attacks on vessels and kerbals, anti-air spore launchers, swarms, destructible hives with attack waves, colossi that stomp and grab, dragons with fire and hoards, and extinction;
  - **civilisations:** languages to decipher, markets, towns, caravans, roads and story contracts;
  - **movement:** natural steering for groups and energy-based flight with dives.

## Requirements
- Kerbal Space Program **1.12.x** (developed on 1.12.5)
- [ModuleManager](https://forum.kerbalspaceprogram.com/topic/50533-*) **(required)**

Optional:
- **BDArmory** (with its Harmony dependency). Guns, missiles and bombs can hurt creatures that have health, and BDArmory's targeting can lock onto them. Without it, those creatures can still be rammed and crushed.
- **Microbiology Expansion.** Its microbes become leaves on the trees of life, and the Mun, Minmus, Dres, Eeloo and Tylo get microbial biospheres of their own.
- **Parallax Continued.** Creatures stand on Parallax-displaced terrain.
- **Final Frontier.** Kerbals earn ribbons for discoveries.
- **Kerbal Konstructs** is not needed, even for the Xenozoo.

## Installation
Xenobiology comes in separate downloads from the [Releases](../../releases) page. Install Core plus whichever life you want:

| Download | Folder | Size unpacked | Contents |
|---|---|---|---|
| **Xenobiology** (required) | `Xenobiology` | 24 MB | Plugin, Field Guide, parts, Xenozoo. No creatures on its own. |
| Xenobiology Kerbin | `XenobiologyKerbin` | 240 MB | Kerbin's 63 species, 12 fossils and lairs |
| Xenobiology Kerbol System | `XenobiologyKerbol` | 145 MB | Laythe, Eve, Jool and Duna: 44 species and 18 fossils |

Copy each zip's `GameData` folders into your KSP `GameData` folder, and make sure ModuleManager is installed. With both Kerbin and Kerbol installed, the panspermia links between Duna, Kerbin, Laythe and Jool appear in the Field Guide.

**Updating from 0.2 or earlier:** delete the old `GameData/Xenobiology` folder first. It used to hold all the creatures, and the old copies would load twice. Xenobiology warns you at the main menu if it finds them. Your discoveries are kept in your saves.

To uninstall, delete the folders. Discoveries are stored in each save (a `XenoScenario` node), and KSP ignores that node while the mod is missing.

## Playing
1. Land on Kerbin (or Laythe, or Eve...) and go on EVA. Wildlife appears a few hundred metres around you.
2. Get within range of a creature and press **O** (or right-click the kerbal and choose *Observe*) to catalogue it.
3. Scientists can **Study Fossil** at outcrops marked by a faint green glow.
4. Open the **Field Guide** from the toolbar to see what you have found and how the trees of life are filling in.

Settings (spawn density, creature limits, key bindings, spoiler-free mode, the Xenozoo switch) are in `GameData/Xenobiology/Settings.cfg`. **Alt+F8** opens a debug window.

## Compatibility notes
- Planet packs: worlds that are not installed are skipped. Renamed or rescaled stock bodies may place creatures oddly.
- Performance: the creature caps in `Settings.cfg` (`maxActiveCreatures`, `maxCreatureObjects`) are the main levers if your frame rate drops.

## Reporting bugs
Open an [issue](../../issues) with the bug report form. Attach your `KSP.log` (in the KSP folder); lines from Xenobiology start with `[Xenobiology]`.

If a creature is missing or invisible, stand where it should be, press Alt+F8 and click **Log nearest creature** before you send the log.

## Contributing
To give life to your own planets, or to send fixes, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Building from source
The plugin source is in `Source/`. With the .NET SDK installed:

```
cd Source
dotnet build -c Release -p:KSPDIR="C:\path\to\Kerbal Space Program"
```

The released DLL is built with Mono's `mcs` from the same files, without optimisation.

The DLL is written to `GameData/Xenobiology/Plugins`. `Tools/` (repository only) holds the Blender scripts that build the creature models, `xeno_dds.py` (texture conversion) and `xeno_tool.py` (config validator, tree printer and silhouette renderer).

## License
Code and assets are released under the MIT License (see [LICENSE](LICENSE)).

## Credits
- ModuleManager by sarbian, Blowfish and contributors.
- `.mu` export through io_object_mu by taniwha.
- Microbiology Expansion compatibility uses that mod's public data; Microbiology Expansion is a separate mod by its own authors.
