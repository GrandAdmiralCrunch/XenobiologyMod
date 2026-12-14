#!/usr/bin/env python3
"""xeno_tortoise_clips.py - Phase 4.6: a living idle and alert for the Sea Tortoise.

The rig already has the bones the roadmap asked for (neck, head, tail and two-segment flippers), but the shipped
idle and alert only nod the neck. The factory idle sweeps the neck and head side to side without a pause; the new clips replace it, built from the
rest pose.
    rest  (idleAnim)   two slow breaths: the neck draws in and stretches out, the shell rises a touch, the front
                       flippers press and relax; the head looks round to one side, back, then the other, with
                       holds; small tail and hind-flipper shifts
    watch (alertAnim)  neck raised and stretched, head tracking in short jerky turns, front flippers braced out
walk, run, swim and float are untouched.

Usage: python xeno_tortoise_clips.py --gamedata <GameData> [--out <dir>] [--write]
"""
import argparse, glob, math, os, shutil, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import xeno_clips as XC
import xeno_hex_clips as XH
from xeno_giant_clips import ease, AX, X, Y, Z

TWO_PI = 2 * math.pi


def keyed(u, keys):
    """smoothly eased value through (u, value) keys, looping at u=1"""
    keys = sorted(keys)
    if keys[0][0] > 0: keys = [(0.0, keys[-1][1])] + keys
    if keys[-1][0] < 1: keys = keys + [(1.0, keys[0][1])]
    for (u0, v0), (u1, v1) in zip(keys, keys[1:]):
        if u0 <= u <= u1:
            return v0 + (v1 - v0) * ease((u - u0) / max(1e-9, u1 - u0))
    return keys[-1][1]


def tortoise_clips(rig):
    M = rig.M; idle = M.clipmap["idle"]
    L = 2 * idle.length                                       # 10 s
    look = [(0.0, 0), (0.10, 0), (0.22, 30), (0.42, 30), (0.52, 0), (0.60, 0), (0.70, -24), (0.86, -24), (0.95, 0)]
    def rest(u):
        br = math.sin(TWO_PI * 2 * u)                         # two breaths
        yaw = keyed(u, look)
        R = {}
        R["body"] = AX(X, -1.2 * br)                          # shell front rises on the in-breath
        R["neck"] = rig.model_rot("neck", [("yaw", 0.6 * yaw), ("pitch", 6 * br - 3)])
        R["head"] = rig.model_rot("head", [("yaw", 0.4 * yaw), ("pitch", -3 * br)])
        for s in "RL":
            R["fl1" + s] = rig.model_rot("fl1" + s, [("lift", 1.2 * br - 2.5 * max(0, br))])
            R["fl2" + s] = rig.model_rot("fl2" + s, [("lift", -2.0 * br)])
            R["bl1" + s] = rig.model_rot("bl1" + s, [("yaw", 3 * math.sin(TWO_PI * u + (0 if s == "R" else 2.0)))])
        R["tail"] = rig.model_rot("tail", [("yaw", 6 * math.sin(TWO_PI * u + 0.7))])
        return R, {}, (0, 0, 0)
    track = [(0.0, 0), (0.08, 18), (0.18, 18), (0.24, 8), (0.36, 8), (0.42, -20), (0.55, -20), (0.62, -6),
             (0.74, -6), (0.80, 14), (0.92, 14)]
    def watch(u):
        yaw = keyed(u, track)
        tr = 0.6 * math.sin(TWO_PI * 13 * u)                  # tension tremor
        R = {}
        R["body"] = AX(X, -2.5)                               # front of the shell up
        R["neck"] = rig.model_rot("neck", [("pitch", 22 + tr), ("yaw", 0.55 * yaw)])
        R["head"] = rig.model_rot("head", [("pitch", -10), ("yaw", 0.45 * yaw)])
        for s in "RL":
            R["fl1" + s] = rig.model_rot("fl1" + s, [("lift", -3), ("out", 6)])
            R["fl2" + s] = rig.model_rot("fl2" + s, [("lift", -4)])
        R["tail"] = rig.model_rot("tail", [("lift", 4)])
        return R, {}, (0, 0, 0)
    def plain(add_fn):
        # the factory idle only sweeps the neck and head side to side without pause; these clips replace that
        # sweep (looks with holds), so they start from the rest pose rather than layering on it
        def g(u):
            R, _, _ = add_fn(u)
            return {bn: [("matrix", m)] for bn, m in R.items()}, (0.0, 0.0, 0.0)
        return g
    return [("rest", plain(rest), L), ("watch", plain(watch), L)]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gamedata", required=True); ap.add_argument("--out", default=None)
    ap.add_argument("--write", action="store_true")
    a = ap.parse_args()
    f = glob.glob(os.path.join(a.gamedata, "XenobiologyKerbin", "Models", "Seatortoise", "seatortoise.mu"))[0]
    rig = XC.Rig(f)
    for name, fn, L in tortoise_clips(rig):
        rig.add_clip(name, fn, L, samples_per_sec=15)
    anims = dict(idleAnim="rest", alertAnim="watch")
    if a.out:
        dst = os.path.join(a.out, os.path.relpath(f, a.gamedata)); os.makedirs(os.path.dirname(dst), exist_ok=True)
        rig.save(dst, backup=False)
    elif a.write:
        ksp = os.path.dirname(os.path.normpath(a.gamedata))
        bdir = os.path.join(ksp, "XenobiologyDev", "backup", "seatortoise_before_phase4_20261115"); os.makedirs(bdir, exist_ok=True)
        if not os.path.exists(os.path.join(bdir, "seatortoise.mu")): shutil.copy2(f, bdir)
        rig.save(f, backup=False)
        for e in XH.cfg_species(a.gamedata).get("seatortoise", []):
            t = open(e["cfg"], encoding="utf-8", newline="").read()
            nt, k = XH.edit_cfg_text(t, "seatortoise", anims, {})
            if k: open(e["cfg"], "w", encoding="utf-8", newline="").write(nt)
    print("seatortoise", anims)

if __name__ == "__main__":
    main()
