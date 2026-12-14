using System;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// HUNT {}: predators that feed on other spawned creatures (e.g. the Tidestrider picking Burrowshells off the sea
    /// floor). Every interval the predator may pick the nearest prey of the named species within range, walks to it,
    /// and stands over it with its alert clip while the prey shrinks away; then the prey is destroyed and the spawner
    /// tops the population back up as usual. Prey being eaten stops thinking and moving.
    /// </summary>
    public partial class CreatureController
    {
        CreatureController huntTarget;
        float huntCooldown = -1f, eatTimer;
        static float huntMsgCooldownUntil;

        /// <summary>Set on the prey while a predator eats it.</summary>
        public CreatureController caughtBy;
        float eatenTimer = -1f, eatenDuration = 1f;

        /// <returns>true while hunting or eating (normal wandering is skipped)</returns>
        bool ThinkHunt(float dt)
        {
            var h = def.hunt;
            if (eatTimer > 0f)
            {
                eatTimer -= dt; targetSpeed = 0f; state = CreatureState.Alert;
                if (huntTarget != null) targetHeading = Geo.Bearing(body, lat, lon, huntTarget.lat, huntTarget.lon);
                if (eatTimer <= 0f) { huntTarget = null; stateTimer = Rand(4f, 10f); state = CreatureState.Idle; }
                return true;
            }
            if (huntTarget == null)
            {
                if (huntCooldown < 0f) huntCooldown = Rand(0.3f, 1f) * h.interval;
                huntCooldown -= dt;
                if (huntCooldown > 0f) return false;
                huntCooldown = h.interval * Rand(0.6f, 1.4f);
                if (rng.NextDouble() > h.chance) return false;
                huntTarget = FindPrey(h);
                if (huntTarget == null) return false;
            }
            if (huntTarget == null || huntTarget.caughtBy != null && huntTarget.caughtBy != this) { huntTarget = null; return false; }
            double d = (huntTarget.WorldPos - WorldPos).magnitude;
            if (d > h.range * 1.6) { huntTarget = null; return false; }
            float reach = h.reach > 0f ? h.reach : Mathf.Max(1.5f, def.size * 0.33f);
            targetHeading = Geo.Bearing(body, lat, lon, huntTarget.lat, huntTarget.lon);
            {   // pack hunters run the prey down on their own flanks, cutting in only at the end
                double hn, he; Geo.Delta(body, lat, lon, huntTarget.lat, huntTarget.lon, out hn, out he);
                double hd = Math.Sqrt(hn * hn + he * he);
                targetHeading += FlankSide * 40f * Mathf.Clamp01((float)((hd - def.size * 3.0) / (def.size * 12.0 + 20.0)));
            }
            if (d > reach)
            {
                state = CreatureState.Wander; targetSpeed = def.speed;
                return true;
            }
            // reached: stand over it and eat
            eatTimer = h.eatTime; targetSpeed = 0f; state = CreatureState.Alert;
            huntTarget.Caught(this, h.eatTime);
            var av = FlightGlobals.ActiveVessel;
            if (!string.IsNullOrEmpty(h.message) && av != null && (av.GetWorldPos3D() - WorldPos).magnitude < 400 && Time.time > huntMsgCooldownUntil)
            {
                huntMsgCooldownUntil = Time.time + 60f;
                ScreenMessages.PostScreenMessage("<color=#C8E08A>" + h.message + "</color>", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            return true;
        }

        CreatureController FindPrey(HuntInfo h)
        {
            var sp = XenoSpawner.Instance; if (sp == null) return null;
            CreatureController best = null; double bd = h.range; Vector3d me = WorldPos;
            foreach (var c in sp.Creatures)
            {
                if (c == null || c == this || c.def != h.def || c.caughtBy != null || c.Ridden) continue;
                double d = (c.WorldPos - me).magnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        void Caught(CreatureController by, float duration)
        {
            caughtBy = by; eatenDuration = Mathf.Max(0.5f, duration); eatenTimer = 0f;
            speed = 0f; targetSpeed = 0f; state = CreatureState.Alert;
        }

        /// <summary>Prey side: held still while it is eaten, shrinking away over the second half, then gone.</summary>
        void UpdateCaught(float dt)
        {
            if (eatenTimer < 0f) eatenTimer = 0f;
            eatenTimer += dt; speed = 0f; targetSpeed = 0f;
            float t = eatenTimer / eatenDuration;
            if (t > 0.5f) transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.05f, (t - 0.5f) / 0.5f);
            if (t >= 1f || caughtBy == null) { removal = XenoRemoval.Eaten; Destroy(gameObject); }   // the spawner drops the null entry and respawns
        }
    }
}
