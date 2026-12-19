using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Xenobiology;

// The Xenozoo's lamp-posts at night. Each lamp-post carries a point light named "lampLight",
// made switched off by ZooModels.LampLight. This turns them on at 5 PM and off
// at 7 AM by the Space Center's clock (sunset and sunrise were not ideal times; the game's own
// InternalLocalTimePart.localSolarTimeFromUT for the home body, the time its KSC clock shows, in hours). If that clock
// is not there, the mod's own night test (Geo.IsDaylight) decides as before. Only those within 300 m of the camera are
// lit, so a distant view does not carry a hundred lights. Checked once a second; the list of lights is
// read again whenever the zoo is rebuilt.
// Shadows: soft shadows on every zoo light cost 70 of 80 FPS in the Zoo Overview, so a light casts
// them only near the camera: within 0.125 x the distance the lamps are lit at, or 40 m, whichever is greater (40 m
// now). They fade in, from nothing at that distance to full at 0.625 of it (25 m), so they do not pop; this part runs
// every frame. The lights are made without shadows (ZooModels). A setting: zooLightShadows in
// Xenobiology's Settings.cfg (XENOBIOLOGY_SETTINGS), true unless it says false; false = no zoo light casts shadows.
// Dark days: an eclipse or the like, hard to time and near monthly on Kerbin, also switches every
// light on. The light level is the share of the Sun's disc left uncovered by other bodies as seen from the zoo (worked
// out from the bodies' places and sizes, so it does not depend on any visual mod); under 0.5 the lights go on, and they
// stay on until it is back over 0.65. The mod's own lights ("nightLight", switched by ZooNightLights on darkness alone)
// are lit for the event as well, and handed back when it ends.
[KSPAddon(KSPAddon.Startup.FlightAndKSC, false)]
public class XenozooLamps : MonoBehaviour
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const float Reach = 300f;
    private const float OnHour = 17f;       // 5 PM
    private const float OffHour = 7f;       // 7 AM
    private static readonly float ShadowReach = Mathf.Max(Reach * 0.125f, 40f);
    private static readonly float ShadowFull = ShadowReach * 0.625f;
    private const float DarkBelow = 0.5f;   // share of the Sun's disc showing under which the lights go on
    private const float DarkAbove = 0.65f;  // ... and over which they go off again
    private static MethodInfo clock;
    private static bool clockSought;

    // the hour at the Space Center, 0-24, or -1 if the game's clock is not available
    private static float Hour()
    {
        if (!clockSought)
        {
            clockSought = true;
            Type t = typeof(Planetarium).Assembly.GetType("InternalLocalTimePart");
            clock = t == null ? null : t.GetMethod("localSolarTimeFromUT", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(CelestialBody), typeof(double) }, null);
            Debug.Log("[XenozooKsc] lamp lights: " + (clock != null ? "on from 5 PM to 7 AM by the Space Center's clock" : "the game's clock was not found, on by darkness"));
        }
        CelestialBody home = FlightGlobals.GetHomeBody();
        if (clock == null || home == null)
        {
            return -1f;
        }
        float h = (float)clock.Invoke(null, new object[] { home, Planetarium.GetUniversalTime() });
        return float.IsNaN(h) ? -1f : Mathf.Repeat(h, 24f);
    }
    private static readonly FieldInfo rootField = typeof(ZooFacility).GetField("root", Any);
    private readonly List<Light> lamps = new List<Light>();
    private GameObject readFrom;
    private float wait;
    private float reread;
    private bool failed;
    private bool dark;
    private static bool shadowsOn = true;
    private static bool shadowsRead;

    // zooLightShadows in XENOBIOLOGY_SETTINGS (the mod reads the last such node, so this does too); on when not given
    private static bool ShadowsOn()
    {
        if (!shadowsRead)
        {
            shadowsRead = true;
            ConfigNode[] nodes = GameDatabase.Instance != null ? GameDatabase.Instance.GetConfigNodes("XENOBIOLOGY_SETTINGS") : null;
            if (nodes != null && nodes.Length != 0)
            {
                nodes[nodes.Length - 1].TryGetValue("zooLightShadows", ref shadowsOn);
            }
            Debug.Log("[XenozooKsc] lamp lights: shadows " + (shadowsOn ? "on" : "off") + " (zooLightShadows in Settings.cfg)");
        }
        return shadowsOn;
    }
    private readonly List<Light> own = new List<Light>();

    // the share of the Sun's disc not covered by another body, seen from this place: 1 = clear, 0 = total eclipse.
    // The body the zoo stands on is left out (its night is the clock's business).
    private static float Sunlight(Vector3d at, CelestialBody ground)
    {
        CelestialBody sun = Planetarium.fetch != null ? Planetarium.fetch.Sun : null;
        if (sun == null || FlightGlobals.Bodies == null)
        {
            return 1f;
        }
        Vector3d toSun = sun.position - at;
        double sunDist = toSun.magnitude;
        if (sunDist <= sun.Radius)
        {
            return 1f;
        }
        double rs = Math.Asin(sun.Radius / sunDist);
        double covered = 0.0;
        for (int i = 0; i < FlightGlobals.Bodies.Count; i++)
        {
            CelestialBody b = FlightGlobals.Bodies[i];
            if (b == null || b == sun || b == ground)
            {
                continue;
            }
            Vector3d to = b.position - at;
            double dist = to.magnitude;
            if (dist >= sunDist || dist <= b.Radius)
            {
                continue;
            }
            double rb = Math.Asin(b.Radius / dist);
            double d = Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(toSun, to) / (sunDist * dist))));
            double part;
            if (d >= rs + rb)
            {
                continue;
            }
            if (d <= Math.Abs(rb - rs))
            {
                part = rb >= rs ? 1.0 : rb * rb / (rs * rs);
            }
            else
            {
                // the lens two overlapping discs share, over the Sun's disc
                double a1 = Math.Acos(Math.Max(-1.0, Math.Min(1.0, (d * d + rs * rs - rb * rb) / (2.0 * d * rs))));
                double a2 = Math.Acos(Math.Max(-1.0, Math.Min(1.0, (d * d + rb * rb - rs * rs) / (2.0 * d * rb))));
                double lens = rs * rs * (a1 - Math.Sin(2.0 * a1) * 0.5) + rb * rb * (a2 - Math.Sin(2.0 * a2) * 0.5);
                part = lens / (Math.PI * rs * rs);
            }
            covered = Math.Max(covered, part);
        }
        return (float)(1.0 - Math.Min(1.0, covered));
    }

    private static Vector3 Eye(Vector3 fallback)
    {
        Camera cam = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : Camera.main;
        return cam != null ? cam.transform.position : fallback;
    }

    // every frame: the lit lights near the camera cast soft shadows, fading out with distance
    private void Shadows()
    {
        if (lamps.Count == 0 || readFrom == null)
        {
            return;
        }
        Vector3 eye = Eye(readFrom.transform.position);
        bool on = ShadowsOn();
        for (int i = 0; i < lamps.Count; i++)
        {
            Light l = lamps[i];
            if (l == null)
            {
                continue;
            }
            float d = l.enabled && on ? (l.transform.position - eye).magnitude : float.MaxValue;
            if (d >= ShadowReach)
            {
                if (l.shadows != LightShadows.None)
                {
                    l.shadows = LightShadows.None;
                }
                continue;
            }
            if (l.shadows != LightShadows.Soft)
            {
                l.shadows = LightShadows.Soft;
            }
            l.shadowStrength = Mathf.Clamp01((ShadowReach - d) / (ShadowReach - ShadowFull));
        }
    }

    private void Update()
    {
        if (failed)
        {
            return;
        }
        try
        {
            Shadows();
        }
        catch (Exception e)
        {
            failed = true;
            Debug.LogWarning("[XenozooKsc] lamp lights stopped: " + e);
            return;
        }
        wait -= Time.unscaledDeltaTime;
        if (wait > 0f)
        {
            return;
        }
        wait = 1f;
        try
        {
            ZooFacility f = ZooFacility.Instance;
            GameObject root = f == null || rootField == null ? null : rootField.GetValue(f) as GameObject;
            if (root == null)
            {
                lamps.Clear();
                readFrom = null;
                return;
            }
            reread -= 1f;
            if (root != readFrom || reread <= 0f || lamps.Count > 0 && lamps[0] == null)
            {
                readFrom = root;
                reread = 15f;
                lamps.Clear();
                own.Clear();
                foreach (Light l in root.GetComponentsInChildren<Light>(true))
                {
                    if (l != null && l.name == "lampLight")
                    {
                        lamps.Add(l);
                    }
                    else if (l != null && l.name == "nightLight")
                    {
                        own.Add(l);
                    }
                }
            }
            if (lamps.Count == 0 && own.Count == 0)
            {
                return;
            }
            float hour = Hour();
            bool night = hour >= 0f
                ? hour >= OnHour || hour < OffHour
                : f.site != null && f.site.body != null && !Geo.IsDaylight(f.site.body, f.site.lat, f.site.lon);
            // a dark day: an eclipse or the like takes the Sun away
            bool wasDark = dark;
            CelestialBody ground = f.site != null ? f.site.body : null;
            if (ground != null)
            {
                float sunlight = Sunlight(new Vector3d(root.transform.position.x, root.transform.position.y, root.transform.position.z), ground);
                dark = dark ? sunlight <= DarkAbove : sunlight < DarkBelow;
                if (dark != wasDark)
                {
                    Debug.Log("[XenozooKsc] lamp lights: " + (dark ? "on, the Sun is covered (" : "the Sun is back (") + sunlight.ToString("F2") + " of its disc showing)");
                }
            }
            if (dark || wasDark)
            {
                // the mod's own lights: on for the event, then back to what ZooNightLights would have them
                bool ownOn = dark || !Geo.IsDaylight(ground, f.site.lat, f.site.lon);
                for (int i = 0; i < own.Count; i++)
                {
                    if (own[i] != null && own[i].enabled != ownOn)
                    {
                        own[i].enabled = ownOn;
                    }
                }
            }
            night = night || dark;
            Vector3 eye = Eye(root.transform.position);
            for (int i = 0; i < lamps.Count; i++)
            {
                Light l = lamps[i];
                if (l == null)
                {
                    continue;
                }
                bool on = night && (l.transform.position - eye).sqrMagnitude < Reach * Reach;
                if (l.enabled != on)
                {
                    l.enabled = on;
                }
            }
        }
        catch (Exception e)
        {
            failed = true;
            Debug.LogWarning("[XenozooKsc] lamp lights stopped: " + e);
        }
    }
}
