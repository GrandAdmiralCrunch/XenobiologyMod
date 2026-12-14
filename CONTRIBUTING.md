# Contributing

Xenobiology is meant as a framework: Core runs the creatures, and anyone can give life to their own planets. Bug reports,
fixes and biospheres for other planet packs are all welcome.

## Adding life to a planet pack
Your pack only needs **Xenobiology** (Core). The rest is configs and assets in your own folder.

1. Start from `Extras/ExamplePack/templates/new_world_template.cfg.txt`: a biosphere, a small tree of life, a species and a fossil.
2. Read `GameData/Xenobiology/ModdersGuide.md` for every node and key. `XenobiologyKerbin` and `XenobiologyKerbol` are complete worked examples.
3. Use `PROCEDURAL` bodies to start without any models, as the example pack does. Add `.mu` models later.
4. Check your configs: `python Tools/xeno_tool.py validate <path to GameData>` lists every problem, and `python Tools/xeno_tool.py tree <path to GameData> <biosphere>` prints your tree of life.
5. Field Guide outlines can be drawn for you: `python Tools/xeno_tool.py outlines <path to GameData>`.

Ship it in your own pack with `:NEEDS[Xenobiology]` where useful, or open a pull request here if it belongs with the stock packs.

**Wanted:** biospheres for OPM (Tekto, Urlum, Thatmo), Kerbol Star System 2, Cosmic Serenity, Starpunk Cluster and Promised Worlds.

## Pull requests
- Keep each one to a single topic, and describe what changed in a few lines.
- CI runs `xeno_tool.py validate` for every combination of packs. It must pass.
- The plugin can't be built in CI (KSP's assemblies can't be redistributed). Build it locally (see the README) and test in game before asking for a review.
- Comments say *why* the code does something. History belongs in git and `CHANGELOG.md`, not in comments.
- Add a line to the "Unreleased" section of `CHANGELOG.md` for anything a player would notice.

## Reporting bugs
Use the bug report form. `KSP.log` is the most useful thing you can attach.
