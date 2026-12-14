#!/usr/bin/env python3
"""xeno_sessile_clips.py - Phase 4.8: readable motion for the one-bone sessiles.

The audit flagged these as static because it only measures rotation. In fact the shipped clips pulse their scale
by 2-3%, which is too small to read in game. The new clips are still scale and tilt only (one or two bones):
    Frostcushion  idle   breathes: swells in height by 5% (and 2% across), with a slow lean of about 2 deg
                  alert  hunches: flattens by 12% and spreads a little, with a small shiver
    Carpet Sponge idle   pumps: a quick swell and slow settle every 4 s, and a sway in the current
                  alert  clamps down flat (15%) and holds, pulsing faintly
    Puffburst     idle   the ball breathes (5%) and the stalk sways
                  alert  the ball swells up (to 115%) and trembles, a warning before it bursts
                  burst  untouched
The clip names stay idle/alert, so no config changes are needed.

Usage: python xeno_sessile_clips.py --gamedata <GameData> [--out <dir>] [--write]
"""
import argparse, glob, math, os, shutil, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import xeno_clips as XC

TWO_PI = 2 * math.pi
AX = XC.axis_angle
X = np.array([1.0, 0, 0]); Z = np.array([0, 0, 1.0])
FILES = {"frostcushion": os.path.join("AveinaSystem", "Models", "Frostcushion", "frostcushion.mu"),
         "carpetsponge": os.path.join("AveinaSystem", "Models", "Carpetsponge", "carpetsponge.mu"),
         "puffburst": os.path.join("XenobiologyKerbol", "Models", "Laythe", "Puffburst", "puffburst.mu")}


def ease(x):
    x = min(1.0, max(0.0, x)); return x * x * (3 - 2 * x)


def tilt(rx, rz):
    return [("matrix", AX(X, rx) @ AX(Z, rz))]


def clips_for(stem):
    if stem == "frostcushion":
        def idle(u):
            b = math.sin(TWO_PI * 2 * u)
            return {"body": tilt(1.8 * math.sin(TWO_PI * u), 1.5 * math.sin(TWO_PI * u + 1.9)),
                    "__scale__": {"body": (1 + 0.02 * b, 1 + 0.05 * b, 1 + 0.02 * b)}}, (0, 0, 0)
        def alert(u):
            sh = 0.008 * math.sin(TWO_PI * 10 * u)
            return {"body": tilt(0.6 * math.sin(TWO_PI * 6 * u), 0.0),
                    "__scale__": {"body": (1.04 + sh, 0.88 - sh, 1.04 + sh)}}, (0, 0, 0)
        return [("idle", idle, 8.0), ("alert", alert, 2.0)]
    if stem == "carpetsponge":
        def pump(u, n):
            x = (u * n) % 1.0
            return ease(x / 0.3) * (1 - ease((x - 0.3) / 0.7))
        def idle(u):
            p = pump(u, 2)
            return {"body": tilt(2.0 * math.sin(TWO_PI * u), 1.2 * math.sin(TWO_PI * u + 1.2)),
                    "__scale__": {"body": (1 + 0.015 * p, 1 + 0.06 * p, 1 + 0.015 * p)}}, (0, 0, 0)
        def alert(u):
            f = 0.85 + 0.01 * math.sin(TWO_PI * 4 * u)
            return {"body": tilt(0.4 * math.sin(TWO_PI * 2 * u), 0.0),
                    "__scale__": {"body": (1.03, f, 1.03)}}, (0, 0, 0)
        return [("idle", idle, 8.0), ("alert", alert, 2.0)]
    if stem == "puffburst":
        def idle(u):
            b = math.sin(TWO_PI * u)
            return {"body": tilt(3.0 * math.sin(TWO_PI * u + 0.5), 2.0 * math.sin(TWO_PI * 2 * u)),
                    "ball": [("yaw", 6 * math.sin(TWO_PI * u))],
                    "__scale__": {"ball": 1 + 0.05 * b}}, (0, 0, 0)
        def alert(u):
            tr = math.sin(TWO_PI * 12 * u)
            return {"body": tilt(1.2 * tr, 1.0 * math.sin(TWO_PI * 9 * u)),
                    "ball": [("yaw", 4 * math.sin(TWO_PI * 7 * u))],
                    "__scale__": {"ball": 1.12 + 0.03 * tr}}, (0, 0, 0)
        return [("idle", idle, 4.0), ("alert", alert, 1.0)]
    raise KeyError(stem)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gamedata", required=True); ap.add_argument("--out", default=None)
    ap.add_argument("--write", action="store_true")
    a = ap.parse_args()
    ksp = os.path.dirname(os.path.normpath(a.gamedata))
    for stem, rel in FILES.items():
        f = os.path.join(a.gamedata, rel)
        if not os.path.exists(f): continue
        rig = XC.Rig(f)
        for name, fn, L in clips_for(stem):
            rig.add_clip(name, fn, L, samples_per_sec=15)
        if a.out:
            dst = os.path.join(a.out, rel); os.makedirs(os.path.dirname(dst), exist_ok=True); rig.save(dst, backup=False)
        elif a.write:
            bdir = os.path.join(ksp, "XenobiologyDev", "backup", "sessiles_before_phase4_20261115"); os.makedirs(bdir, exist_ok=True)
            if not os.path.exists(os.path.join(bdir, os.path.basename(f))): shutil.copy2(f, bdir)
            rig.save(f, backup=False)
        print(stem, "ok")

if __name__ == "__main__":
    main()
