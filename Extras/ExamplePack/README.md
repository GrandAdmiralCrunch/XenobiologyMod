# Xenobiology Example Pack

A small, working add-on that shows how to add your own creatures to Xenobiology. Copy it, rename it and make it yours.

## What's inside

```
GameData/XenoExamplePack/
    Xenobiology/KerbinAdditions.cfg     the configs (heavily commented)
    PluginData/Silhouettes/*.png        Field Guide outlines, drawn by xeno_tool.py
templates/
    lifeform_template.cfg.txt           every common XENO_LIFEFORM key, with defaults
    new_world_template.cfg.txt          a biosphere, tree, species and fossil for a new planet
```

It adds four things to **stock Kerbin**:

| | type | where | shows |
|---|---|---|---|
| Calcipodidae | new branch (clade) under Hexathera | Kerbin's tree | adding to an existing tree |
| Pebble Tumbler | herd of procedural hexapods | Deserts, Badlands | behaviour, sleep, reused stock sounds |
| Dune Sail | glowing drifter, active at night | Deserts, Badlands, Shores | the `Air` habitat; linked as the tumbler's adult form |
| Copper Reefdart | school of fish in an existing clade | Shores, Water | the `Underwater` habitat, a dense school |
| Pebble-armour Cast | fossil | Badlands, Deserts | adding evidence to a branch |

No models or textures are needed: every creature uses a `PROCEDURAL` body.

## Try it

1. Copy `GameData/XenoExamplePack` into your KSP `GameData` folder. Xenobiology (Core), Xenobiology Kerbin and ModuleManager must be installed.
2. Check it: `python GameData/Xenobiology/Tools/xeno_tool.py validate GameData` (needs Python 3 and `pip install pillow`).
3. In game, go on EVA, press **Alt+F8**, and spawn the Pebble Tumbler.

## Make your own

1. Rename the folder, for example to `MyCritters`.
2. Replace the `xex_` prefix everywhere with your own, so your names never clash with another pack's.
3. Change `XenoExamplePack/` in the `silhouette` paths to your folder name.
4. Edit the species, and add more from `templates/lifeform_template.cfg.txt`.
5. Redraw the outlines: `python GameData/Xenobiology/Tools/xeno_tool.py outlines GameData`.

The full walkthrough, including custom models, sounds, patching stock species and publishing, is the wiki page **Creating Your Own Lifeforms**. Every key is listed in `GameData/Xenobiology/ModdersGuide.md`.

## License

MIT, the same as Xenobiology. Use any part of this pack in your own mods.
