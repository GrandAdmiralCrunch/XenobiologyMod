using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>Surface-coordinate helpers. Everything is stored as lat/lon/alt so it survives
    /// KSP's floating origin shifts and planet rotation.</summary>
    public static class Geo
    {
        public const double Deg2Rad = Math.PI / 180.0;
        public const double Rad2Deg = 180.0 / Math.PI;
        public const int SceneryMask = 1 << 15; // "Local Scenery" (PQS terrain colliders)

        /// <summary>Creature hitboxes (CreatureCombat.cs) live on layer 15 too, so BDArmory bullets and vessels hit them.
        /// Every Xenobiology ground / line-of-sight probe must skip them, or a creature stands on its own back and climbs.</summary>
        public static readonly HashSet<Collider> Hitboxes = new HashSet<Collider>();
        public static bool IsHitbox(Collider c) { return c != null && Hitboxes.Contains(c); }
        /// <summary>Scenery colliders that kerbals and vessels collide with but creature ground probes see through
        /// (zoo fences, cage bars, glass tunnels, pier decks): creatures must not stand on them.</summary>
        public static readonly HashSet<Collider> ProbeIgnore = new HashSet<Collider>();
        static RaycastHit[] rayBuf = new RaycastHit[24];

        /// <summary>Physics.Raycast on the scenery layer, ignoring creature hitboxes. Nearest remaining hit.</summary>
        public static bool RaycastScenery(Vector3 origin, Vector3 dir, out RaycastHit hit, float dist)
        {
            if (Hitboxes.Count == 0 && ProbeIgnore.Count == 0) return Physics.Raycast(origin, dir, out hit, dist, SceneryMask, QueryTriggerInteraction.Ignore);
            int n = Physics.RaycastNonAlloc(origin, dir, rayBuf, dist, SceneryMask, QueryTriggerInteraction.Ignore);
            if (n == rayBuf.Length) { rayBuf = new RaycastHit[rayBuf.Length * 2]; n = Physics.RaycastNonAlloc(origin, dir, rayBuf, dist, SceneryMask, QueryTriggerInteraction.Ignore); }
            hit = default(RaycastHit); float best = float.MaxValue; bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (rayBuf[i].collider == null || Hitboxes.Contains(rayBuf[i].collider) || ProbeIgnore.Contains(rayBuf[i].collider)) continue;
                if (rayBuf[i].distance < best) { best = rayBuf[i].distance; hit = rayBuf[i]; found = true; }
            }
            return found;
        }

        public static double WrapLon(double lon)
        {
            while (lon > 180) lon -= 360;
            while (lon < -180) lon += 360;
            return lon;
        }

        /// <summary>Move (lat,lon) by metres north/east.</summary>
        public static void Offset(CelestialBody b, ref double lat, ref double lon, double north, double east)
        {
            double r = b.Radius;
            lat += north / r * Rad2Deg;
            double c = Math.Cos(lat * Deg2Rad);
            if (Math.Abs(c) < 1e-4) c = 1e-4;
            lon = WrapLon(lon + east / (r * c) * Rad2Deg);
            if (lat > 89.9) lat = 89.9;
            if (lat < -89.9) lat = -89.9;
        }

        /// <summary>Metres north/east from point A to point B (small-distance approximation).</summary>
        public static void Delta(CelestialBody b, double lat1, double lon1, double lat2, double lon2, out double north, out double east)
        {
            double r = b.Radius;
            north = (lat2 - lat1) * Deg2Rad * r;
            east = WrapLon(lon2 - lon1) * Deg2Rad * r * Math.Cos((lat1 + lat2) * 0.5 * Deg2Rad);
        }

        /// <summary>Compass heading (deg, 0 = north, 90 = east) from A to B.</summary>
        public static double Bearing(CelestialBody b, double lat1, double lon1, double lat2, double lon2)
        {
            double n, e; Delta(b, lat1, lon1, lat2, lon2, out n, out e);
            return (Math.Atan2(e, n) * Rad2Deg + 360.0) % 360.0;
        }

        /// <summary>False for gas giants: no terrain and no ocean, only sky.</summary>
        public static bool HasSurface(CelestialBody b) { return b.pqsController != null || b.ocean; }

        /// <summary>Terrain height above sea level (negative = sea floor).</summary>
        public static double Terrain(CelestialBody b, double lat, double lon)
        {
            if (b.pqsController == null) return 0;
            return b.TerrainAltitude(lat, lon, true);
        }

        /// <summary>Precise ground altitude using loaded terrain colliders when available.</summary>
        /// <param name="deepRetry">If the ray misses, try again from DeepHeadroom metres up. A ray that starts below the
        /// real ground passes out through the back of the terrain mesh and hits nothing, so a creature placed too low
        /// (rescaled or re-sculpted terrain, where the guess can be off by hundreds of metres) would stay buried:
        /// heard but not seen. Not for townsfolk, whose short ray keeps roofs from catching them.</param>
        public static double GroundAltitude(CelestialBody b, double lat, double lon, double guess, out Vector3 normal, double headroom = 60.0, bool deepRetry = false)
        {
            normal = Vector3.zero;
            Vector3d top = b.GetWorldSurfacePosition(lat, lon, guess + headroom);
            Vector3d up = (top - b.position).normalized;
            RaycastHit hit;
            if (RaycastScenery(top, -up, out hit, (float)headroom + 140f)
                || (deepRetry && headroom < DeepHeadroom
                    && RaycastScenery(b.GetWorldSurfacePosition(lat, lon, guess + DeepHeadroom), -up, out hit, (float)DeepHeadroom + 140f)))
            {
                normal = hit.normal;
                return b.GetAltitude(hit.point);
            }
            return guess;
        }

        public const double DeepHeadroom = 800.0;

        public static Vector3 Up(CelestialBody b, Vector3d worldPos) { return (worldPos - b.position).normalized; }

        /// <summary>World-space unit vectors for north and east at a surface point.</summary>
        public static void Frame(CelestialBody b, double lat, double lon, out Vector3 up, out Vector3 north, out Vector3 east)
        {
            up = b.GetSurfaceNVector(lat, lon);
            Vector3 axis = b.transform.up;
            north = Vector3.ProjectOnPlane(axis, up).normalized;
            if (north.sqrMagnitude < 0.5f) north = Vector3.ProjectOnPlane(b.transform.forward, up).normalized;
            // east: direction of increasing longitude, measured numerically to avoid handedness doubts
            Vector3d p0 = b.GetWorldSurfacePosition(lat, lon, 0);
            Vector3d p1 = b.GetWorldSurfacePosition(lat, lon + 0.001, 0);
            east = Vector3.ProjectOnPlane((Vector3)(p1 - p0), up).normalized;
        }

        static readonly System.Collections.Generic.HashSet<CelestialBody> stars = new System.Collections.Generic.HashSet<CelestialBody>();
        static float starsAt = -999f;

        /// <summary>
        /// The star that lights this body. Planetarium.fetch.Sun is only the stock Sun: in a Kopernicus
        /// pack with other star systems (Velis orbits the Sun at interstellar distance), using it made
        /// "day" on Aveina depend on where Kerbol happened to be. Stars are the bodies a Sun / KopernicusStar
        /// component lights; the first one up the orbit chain is the body's star.
        /// </summary>
        public static CelestialBody StarOf(CelestialBody b)
        {
            if (Time.unscaledTime - starsAt > 30f || stars.Count == 0)
            {
                starsAt = Time.unscaledTime; stars.Clear();
                foreach (var s in UnityEngine.Object.FindObjectsOfType<Sun>()) if (s != null && s.sun != null) stars.Add(s.sun);
                if (Planetarium.fetch != null && Planetarium.fetch.Sun != null) stars.Add(Planetarium.fetch.Sun);
            }
            for (CelestialBody c = b; c != null; c = c.referenceBody)
            {
                if (stars.Contains(c)) return c;
                if (c.referenceBody == c) break;
            }
            return Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
        }

        public static bool IsDaylight(CelestialBody b, double lat, double lon)
        {
            CelestialBody star = StarOf(b);
            if (star == null || b == star) return true;
            Vector3d p = b.GetWorldSurfacePosition(lat, lon, 0);
            Vector3d toSun = (star.position - p).normalized;
            return Vector3d.Dot(b.GetSurfaceNVector(lat, lon), toSun) > -0.05;
        }

        public static string Biome(CelestialBody b, double lat, double lon)
        {
            try { return ScienceUtil.GetExperimentBiome(b, lat, lon); } catch { return ""; }
        }

        public static string CompassName(double bearing)
        {
            string[] n = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            return n[(int)Math.Round(((bearing % 360) + 360) % 360 / 45.0) % 8];
        }
    }

    /// <summary>Deterministic hashing so the same territory always hosts the same species/fossils.</summary>
    public static class XenoHash
    {
        public static uint Hash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619; }
                return h;
            }
        }

        public static uint Mix(uint a, int b)
        {
            unchecked
            {
                uint h = a ^ (uint)b * 0x9E3779B1u;
                h ^= h >> 16; h *= 0x85EBCA6Bu; h ^= h >> 13; h *= 0xC2B2AE35u; h ^= h >> 16;
                return h;
            }
        }

        public static float Unit(uint h) { return (h & 0xFFFFFF) / (float)0x1000000; }

        public static float Cell(string body, int cx, int cy, string what, int salt = 0)
        {
            uint h = Hash(body + "|" + what);
            h = Mix(h, cx); h = Mix(h, cy); h = Mix(h, salt);
            return Unit(h);
        }

        public static double CellSizeDeg(CelestialBody b)
        {
            return XenoSettings.TerritoryCellKm * 1000.0 / b.Radius * Geo.Rad2Deg;
        }
    }
}
