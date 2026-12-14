#!/usr/bin/env python3
"""Build the release zips from the repository's GameData.

Usage:  python Tools/make_release.py <version> [--out <dir>]

Writes one zip per download: Xenobiology (Core), XenobiologyKerbin and XenobiologyKerbol, each holding
GameData/<folder>, plus the example pack.
"""
import os, sys, zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PACKS = ["Xenobiology", "XenobiologyKerbin", "XenobiologyKerbol"]
SKIP_EXT = (".blend", ".blend1", ".cs", ".csproj", ".pyc")


def add_tree(z, src, arc):
    for dirpath, dirs, files in os.walk(src):
        dirs[:] = sorted(d for d in dirs if d not in ("__pycache__", "ForestCache"))
        for f in sorted(files):
            if f.endswith(SKIP_EXT):
                continue
            full = os.path.join(dirpath, f)
            z.write(full, os.path.join(arc, os.path.relpath(full, src)).replace(os.sep, "/"))


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    version = sys.argv[1]
    out = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else os.path.join(ROOT, "release")
    os.makedirs(out, exist_ok=True)
    for pack in PACKS:
        path = os.path.join(out, "%s-%s.zip" % (pack, version))
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            add_tree(z, os.path.join(ROOT, "GameData", pack), "GameData/" + pack)
            for f in ("README.md", "LICENSE", "CHANGELOG.md") if pack == "Xenobiology" else ("LICENSE",):
                z.write(os.path.join(ROOT, f), f)
        with zipfile.ZipFile(path) as z:
            bad = z.testzip()
            print("%-40s %4d files  %6.1f MB%s" % (os.path.basename(path), len(z.namelist()), os.path.getsize(path) / 1e6,
                                                   "  CORRUPT: " + bad if bad else ""))
    path = os.path.join(out, "Xenobiology-ExamplePack-%s.zip" % version)
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        add_tree(z, os.path.join(ROOT, "Extras", "ExamplePack"), "")
    print("%-40s" % os.path.basename(path))


if __name__ == "__main__":
    main()
