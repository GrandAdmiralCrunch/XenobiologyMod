# CKAN metadata

These go to [KSP-CKAN/NetKAN](https://github.com/KSP-CKAN/NetKAN) as `NetKAN/<identifier>.netkan`, one pull request.

- `Xenobiology.netkan`: the existing entry, plus `recommends` for the two packs. Core stays on SpaceDock, so the SpaceDock download must be the Core zip only.
- `XenobiologyKerbin.netkan` and `XenobiologyKerbol.netkan`: new entries. They read the matching zip from each GitHub release, so every release needs `XenobiologyKerbin-<version>.zip` and `XenobiologyKerbol-<version>.zip` attached (`Tools/make_release.py` builds them).
