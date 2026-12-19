// Keeps a vessel that the mod is carrying out of Principia's hands.
//
// Principia only manages vessels whose situation is FLYING / SUB_ORBITAL / ORBITING / ESCAPING. A mounted kerbal is
// kinematic, has no collisions and is teleported to the saddle every tick, so stock stops seeing ground contact, the
// vessel turns FLYING, Principia starts integrating it and the two fight over its position (and, for the active
// vessel, over the whole reference frame), which shows up as enormous g-forces.
//
// While carried the vessel is therefore held "landed", the same state a kerbal in a seat on a parked rover is in:
// Part.PermanentGroundContact makes Vessel.checkLanded() report landed however it gets called, and the situation is
// corrected immediately so Principia never sees a stale FLYING. G-force sampling is frozen for that vessel only
// (Vessel.IgnoreGForces, re-armed every tick, expiring by itself shortly after release).
//
// Three users, each with its own bookkeeping so they cannot release each other's vessel:
//   Engage / Release      a kerbal riding a creature (MountController). EVA kerbals only.
//   CarHold / CarFree     a kerbal riding the Xenozoo's Skyfari cable car (ZooSkyfari, 0.2.0). EVA kerbals only.
//   Hold / Free           a vessel of any kind held in a colossus' grip (CreatureController GRAB, 0.2.0).
//
// Nothing here is global and nothing is saved: the flags live on the loaded parts and are rebuilt from scratch on
// every scene load, so there is no setting that can be left switched on.
//
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    internal static class RideGuard
    {
        private static Vessel held;
        private static Vessel car;
        private static readonly List<Vessel> gripped = new List<Vessel>();
        private static bool faulted;

        // ---- mount -----------------------------------------------------------------------------------------

        // Called on mount and then on every FixedUpdate / LateUpdate while riding.
        public static void Engage(Vessel v)
        {
            // Kerbal vessels only.
            if (v == null || !v.isEVA || v.vesselType != VesselType.EVA)
            {
                return;
            }
            if (held != v)
            {
                Release();
                held = v;
                Debug.Log("[Xenobiology] RideGuard: holding " + v.vesselName + " as landed while mounted");
            }
            Apply(v);
        }

        // Called at the top of MountController.Dismount, which every exit path goes through (dismount key, vessel
        // switch, scene change, rider packed or destroyed, creature gone, controller destroyed).
        public static void Release()
        {
            Vessel v = held;
            held = null;
            Undo(v);
        }

        // ---- Skyfari cable car -----------------------------------------------------------------------------

        // Called at the end of every ZooSkyfari.FixedUpdate that carried the kerbal (after the mod has cleared Landed).
        public static void CarHold(Vessel v)
        {
            if (v == null || !v.isEVA || v.vesselType != VesselType.EVA)
            {
                return;
            }
            if (car != v)
            {
                CarFree();
                car = v;
                Debug.Log("[Xenobiology] RideGuard: holding " + v.vesselName + " as landed on the Skyfari");
            }
            Apply(v);
        }

        // Called at the top of ZooSkyfari.EndRide and OnDestroy. Does nothing when no ride is in progress.
        public static void CarFree()
        {
            Vessel v = car;
            car = null;
            Undo(v);
        }

        // ---- colossus grip -----------------------------------------------------------------------------------

        // Called every tick a creature repositions the vessel it holds. Any kind of vessel.
        public static void Hold(Vessel v)
        {
            if (v == null)
            {
                return;
            }
            if (!gripped.Contains(v))
            {
                // forget vessels that were destroyed while held
                for (int i = gripped.Count - 1; i >= 0; i--)
                {
                    if (gripped[i] == null)
                    {
                        gripped.RemoveAt(i);
                    }
                }
                gripped.Add(v);
                Debug.Log("[Xenobiology] RideGuard: holding " + v.vesselName + " as landed while gripped");
            }
            Apply(v);
        }

        // Called wherever a creature lets go of (or loses track of) its held vessel, and when the creature is
        // destroyed. Does nothing for a vessel that is not being held.
        public static void Free(Vessel v)
        {
            if ((object)v == null || !gripped.Remove(v))
            {
                return;
            }
            Undo(v);
        }

        // ---- shared ------------------------------------------------------------------------------------------

        private static void Apply(Vessel v)
        {
            try
            {
                // Vessel.checkLanded() dereferences mainBody.pqsController once landed; bodies without a surface
                // have none, so there the flag is skipped and the situation is forced directly below.
                bool hasSurface = v.mainBody != null && v.mainBody.pqsController != null;
                if (hasSurface && v.parts != null)
                {
                    for (int i = 0; i < v.parts.Count; i++)
                    {
                        Part p = v.parts[i];
                        if (p != null)
                        {
                            p.PermanentGroundContact = true;
                        }
                    }
                }
                // The Landed/Splashed flags and the situation are kept right independently of each other.
                // PRELAUNCH is deliberately not accepted as grounded: Vessel.updateSituation() ignores the flags
                // while in it and only leaves it above 2.5 m/s surface speed, which a pinned rider (velocity held
                // at zero) never reaches, so a kerbal stuck there would stay stuck with a stale Landed flag and
                // could drop to FLYING one frame after finally leaving it. A carried vessel is moved to LANDED /
                // SPLASHED, which is also where stock sends a PRELAUNCH vessel once it moves.
                if (!v.Landed && !v.Splashed)
                {
                    if (hasSurface && v.loaded && !v.packed)
                    {
                        v.UpdateLandedSplashed();
                    }
                    if (!v.Landed && !v.Splashed)
                    {
                        v.Landed = true;
                    }
                }
                if (!Grounded(v))
                {
                    // Vessel.LateUpdate fires onVesselSituationChange for this; Principia reads the field in
                    // FixedUpdate, so it must not wait until then.
                    v.situation = v.Splashed ? Vessel.Situations.SPLASHED : Vessel.Situations.LANDED;
                }
                v.IgnoreGForces(5);
            }
            catch (Exception e)
            {
                if (!faulted)
                {
                    faulted = true;
                    Debug.LogError("[Xenobiology] RideGuard: " + e);
                }
            }
        }

        private static void Undo(Vessel v)
        {
            if (v == null)
            {
                return;
            }
            try
            {
                if (v.parts != null)
                {
                    for (int i = 0; i < v.parts.Count; i++)
                    {
                        Part p = v.parts[i];
                        if (p != null)
                        {
                            p.PermanentGroundContact = false;
                            p.GroundContact = false;
                            if (v.GroundContacts != null)
                            {
                                v.GroundContacts.Remove(p);
                            }
                        }
                    }
                }
                // Covers the release teleport / fling and Principia picking the vessel back up afterwards.
                v.IgnoreGForces(25);
                if (v.loaded && !v.packed && v.state != Vessel.State.DEAD)
                {
                    v.UpdateLandedSplashed();
                }
                Debug.Log("[Xenobiology] RideGuard: released " + v.vesselName);
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] RideGuard release: " + e);
            }
        }

        private static bool Grounded(Vessel v)
        {
            return v.situation == Vessel.Situations.LANDED
                || v.situation == Vessel.Situations.SPLASHED;
        }
    }
}
