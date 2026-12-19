# Optional plugins

`Source/` builds `Xenobiology.dll`, which references nothing but KSP itself. The projects here build three further
plugins into `GameData/Xenobiology/Plugins/`. Each one is optional: Xenobiology works without it, and KSP does not
load a plugin whose `KSPAssemblyDependency` mods are missing.

| Project | Builds | Needs at run time | What it does |
|---|---|---|---|
| `XenozooKsc` | `XenozooKsc.dll` | Harmony | The Xenozoo at the Space Center: stock-style hover, tooltip and facility menu, a "Zoo Overview" camera, the zoo's animals out at the Space Center, animals kept inside their enclosures, lamp and interior lights at night and during eclipses (`zooLightShadows` in `Settings.cfg`). |
| `XenoKerbalism` | `XenoKerbalism.dll` | Harmony (and does nothing without Kerbalism) | Kerbalism science: Xenobiology's science becomes Kerbalism drive files and is credited by Kerbalism (`Xenobiology.KerbalismBridge` is the hand-over point). Kerbalism power: the `XenoKerbalismPower` part module puts the mod's continuous ElectricCharge draws in Kerbalism's planner and background simulation. Configs: `Patches/XenoKerbalism.cfg`, `Patches/XenoKerbalismPower.cfg`. |
| `XenozooBureaucracy` | `XenozooBureaucracyBridge.dll` | Bureaucracy, Harmony | The Xenozoo as a Bureaucracy facility: upgrades as construction projects, income and upkeep through the monthly budget, the zoo's direct science through Bureaucracy's research queue. |

## Building

```
dotnet build Bridges/XenozooKsc/XenozooKsc.csproj -c Release -p:KSPDIR="C:\path\to\Kerbal Space Program"
dotnet build Bridges/XenoKerbalism/XenoKerbalism.csproj -c Release -p:KSPDIR="..."
dotnet build Bridges/XenozooBureaucracy/XenozooBureaucracyBridge.csproj -c Release -p:KSPDIR="..."
```

Each project also builds `Source/Xenobiology.csproj`. The mods a plugin compiles against are looked for under
`KSPDIR\GameData`; point at them elsewhere with `-p:HarmonyDll=...`, `-p:KerbalismDll=...` (Kerbalism's releases keep
the real assembly in `Kerbalism112.kbin`) and `-p:BureaucracyDll=...`.

These plugins reach into Xenobiology with Harmony patches and private-member access, as they were written outside
the mod. Folding `XenozooKsc` into `Xenobiology.dll` as ordinary code would remove most of that.
