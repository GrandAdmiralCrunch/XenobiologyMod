// Puts the zoo's loose pieces together: sign arms that stop short of their posts, lamp braces that end in the air, shelter roofs without posts...
// It runs on every finished group of scenery just before that is baked into batches (ZooKerbals.Combine, all three sites).
// Found by measuring every piece's distance to its neighbors in the game.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    public static class ZooModels
    {
        private static Material wood, steel, white, pane, net, moss, bark, stone;
        private static Mesh cube;
        private static bool rockTried;
        private static Mesh rockMesh;
        private static Material rockMat;
        private static object rockHandle;

        public static void Tidy(GameObject g)
        {
            try
            {
                if (g.name == "Xenozoo")
                {
                    Insectarium(g);             // before Uproot, which turns its bushes into Parallax's
                    ZooTrees.Uproot(g);
                    ClearForSigns(g.transform);
                }
                if (g.name == "signs")
                {
                    RaiseSigns(g.transform);
                }
                Transform[] all = g.GetComponentsInChildren<Transform>(true);
                List<Transform> nuts = new List<Transform>();
                int walks = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null || t.parent == null)
                    {
                        continue;
                    }
                    string p = t.parent.name;
                    string n = t.name;
                    if (n == "arm")
                    {
                    if (p == "fingerpost")
                    {
                        SignArm(t);
                    }
                    else if (p == "tower")
                    {
                        t.localScale = t.localScale + new Vector3(0f, 0.25f, 0f);      // down to the legs' heads
                    }
                    }
                    else if (n == "zoo_lamp_body")
                    {
                    LampMesh(t);
                    LampLight(t);
                    }
                    else if (n == "zoo_pavilion_body")
                    {
                    PavilionMesh(t);
                    PavilionLight(t);
                    }
                    else if (n == "zoo_nighthouse_body")
                    {
                    // the Night House model: 40 x 16 m, ceiling 6 m up, in the body's own frame
                    // at half the other lights' brightness
                    InteriorLights(t, new Vector3(0f, 6f, 0f), Quaternion.identity, 40f, 16f, 0.425f);
                    }
                    else if (n == "roof" && p != "bld_insectarium" && (p.StartsWith("bld_") || p.StartsWith("enc_")))
                    {
                    // a hall the mod builds itself (bld_: roof 1.2 m wider than the hall) or a high-security cell (enc_:
                    // 1.6 m wider); the Insectarium's roof is glass (GlassRoof)
                    float over = p.StartsWith("bld_") ? 1.2f : 1.6f;
                    InteriorLights(t.parent, t.localPosition - t.localRotation * new Vector3(0f, t.localScale.y * 0.5f, 0f), t.localRotation,
                        t.localScale.x - over, t.localScale.z - over, 0.85f);
                    }
                    else if (n == "zoo_kiosk_body")
                    {
                    SignBoard(t);
                    }
                    else if (n == "deadwood" && p == "enc_kopje")
                    {
                    Boulder(t.parent);
                    }
                    else if ((n == "rocks" || n == "ledge") && p == "enc_rock")
                    {
                    PenRock(t, n == "ledge" ? 35f : 205f);
                    }
                    else if (n == "terrace" && p == "enc_rock")
                    {
                    RockFence(t);
                    }
                    else if (n == "window" && p.StartsWith("enc_"))
                    {
                    PenWindow(t);
                    }
                    else if (n == "seaRail")
                    {
                    // a rail in the air: a post under the middle of every stretch
                    Box(t.parent, "seaPost", t.localPosition + new Vector3(0f, -0.5f, 0f), new Vector3(0.08f, 1f, 0.08f), Quaternion.identity, Steel(), t.gameObject.layer);
                    }
                    else if (n == "shelter")
                    {
                    Shelter(t);
                    }
                    else if (n == "stake")
                    {
                    if (p.StartsWith("lot_"))
                    {
                        t.localPosition = new Vector3(t.localPosition.x, 0.45f, t.localPosition.z);
                    }
                    }
                    else if (n == "barnRoof")
                    {
                        // its two halves sloped down to the middle: a V instead of a gable
                        t.localRotation = Quaternion.Inverse(t.localRotation);
                    }
                    else if (n == "barn")
                    {
                        Gables(t);
                    }
                    else if (n == "hay")
                    {
                    Hay(t);
                    }
                    else if (n == "trough")
                    {
                    if (t.localScale.y < 0.6f)
                    {
                        t.localPosition = t.localPosition + new Vector3(0f, -0.04f, 0f);
                    }
                    }
                    else if (n == "lantern")
                    {
                    t.localScale = t.localScale + new Vector3(0f, 0.12f, 0f);
                    }
                    else if (n == "archLantern")
                    {
                    t.localScale = t.localScale + new Vector3(0f, 0.08f, 0f);
                    }
                    else if (n == "rampEdge")
                    {
                    t.localPosition = t.localPosition + new Vector3(0f, -0.04f, 0f);
                    }
                    else if (n == "coconut")
                    {
                    nuts.Add(t);
                    if (nuts.Count == 3)
                    {
                        Coconuts(nuts);
                        nuts.Clear();
                    }
                    }
                    else if (n == "blossom")
                    {
                    // a blossom follows its shrub; both sit a little high
                    t.localPosition = t.localPosition + new Vector3(0f, -0.14f, 0f);
                    int k = t.GetSiblingIndex();
                    if (k > 0 && t.parent.GetChild(k - 1).name == "shrub")
                    {
                        t.parent.GetChild(k - 1).localPosition = t.parent.GetChild(k - 1).localPosition + new Vector3(0f, -0.12f, 0f);
                    }
                    }
                    else if (n == "bullwheel")
                    {
                    Axle(t);
                    }
                    else if (n == "post")
                    {
                    if (p.StartsWith("station"))
                    {
                        // a cylinder: its scale is half its height
                        t.localScale = t.localScale + new Vector3(0f, 0.06f, 0f);
                        t.localPosition = t.localPosition + new Vector3(0f, 0.06f, 0f);
                    }
                    }
                    else if (n == "Quad")
                    {
                        if (p == "arm")
                        {
                            // the lettering lay 2 mm before its board
                            t.localPosition = new Vector3(t.localPosition.x, t.localPosition.y, t.localPosition.z * 1.25f);
                        }
                    }
                    else if (n == "ground")
                    {
                        if (p.StartsWith("lot_") || p.StartsWith("enc_"))
                        {
                            Lift(t, 0.012f);
                        }
                    }
                    else if (n == "walk" && p == "path")
                    {
                        // Surfaces at the very same height flicker: where two paths cross, where the ring walk crosses
                        // them, and the plazas with their edging were only 5 and 2 mm above.
                        Lift(t, 0.002f * (walks % 4));
                        walks++;
                    }
                    else if (n == "ringWalk" || (n == "plaza" && p == "plaza"))
                    {
                        Lift(t, 0.010f);
                    }
                    else if (n == "plazaBand")
                    {
                        Lift(t, 0.013f);
                    }
                    else if (p == "stream" && (n == "bed" || n == "water"))
                    {
                        Lift(t, 0.005f);
                    }
                    else if (n == "bowlWater" || n == "ledge")
                    {
                        Lift(t, 0.012f);
                    }
                    else if (n == "rimCap")
                    {
                        Lift(t, 0.004f);
                    }
                    else if (n == "parapet" || n == "coping")
                    {
                        if (p.StartsWith("bridge_"))
                        {
                            t.localScale = t.localScale + new Vector3(0f, 0f, 0.1f);     // slits where its pieces met on the arch
                        }
                    }
                    else if (n == "fascia")
                    {
                        if (p.StartsWith("bridge_"))
                        {
                            Outward(t, 0.012f);
                        }
                    }
                    else if (n == "zoo_nighthouse_glass")
                    {
                        t.localPosition = t.localPosition + new Vector3(0f, 0f, -0.02f);
                    }
                    else if (n == "sheave")
                    {
                    t.localScale = t.localScale + new Vector3(0f, 0.06f, 0f);
                    t.localPosition = t.localPosition + new Vector3(0f, 0.05f, 0f);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: " + ex);
            }
            try
            {
                ZooTrees.Survey(g);
                if (g.name == "wayfinding")
                {
                    ZooTrees.Plant(g);          // the last group of the zoo to be built
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooTrees: " + ex);
            }
            // colliders for what one should not walk through, while the pieces still have their own meshes (before baking)
            ZooKerbals.Solidify(g);
        }

        /// <summary>The cable car is built after everything else and not baked.</summary>
        public static void Skyfari(GameObject root)
        {
            Transform t = root.transform.Find("Skyfari");
            if (t != null)
            {
                Tidy(t.gameObject);
            }
        }

        private static void Lift(Transform t, float by)
        {
            if (t.GetComponent<MeshFilter>() != null)       // a surface, not a group of the same name
            {
                t.localPosition = t.localPosition + new Vector3(0f, by, 0f);
            }
        }

        // a wall of its own mesh, a little proud of what it is flush with
        private static void Outward(Transform t, float by)
        {
            MeshFilter f = t.GetComponent<MeshFilter>();
            Mesh m = (f == null) ? null : f.sharedMesh;
            if (m == null || !m.isReadable || m.name.StartsWith("Cube"))
            {
                return;
            }
            Vector3[] v = m.vertices;
            Vector3[] d = m.normals;
            if (d.Length != v.Length)
            {
                return;
            }
            for (int i = 0; i < v.Length; i++)
            {
                v[i] += d[i] * by;
            }
            m.vertices = v;
            m.RecalculateBounds();
        }

        // the arm's board is 1.3 m long and was hung with its inner end 0.13 m from the middle of a post 0.07 m thick
        private static void SignArm(Transform arm)
        {
            Transform post = arm.parent.Find("post");
            if (post == null)
            {
                return;
            }
            Vector3 d = arm.localPosition - post.localPosition;
            d.y = 0f;
            if (d.magnitude > 0.75f)
            {
                Vector3 to = post.localPosition + d.normalized * 0.71f;
                arm.localPosition = new Vector3(to.x, arm.localPosition.y, to.z);
            }
        }

        // Four posts. A roof without any hovered at the height of the fence.
        private static void Shelter(Transform roof)
        {
            MoveInside(roof);
            // 1 m higher than the mod builds it: the taller animals did not fit under it
            roof.localPosition += new Vector3(0f, 1f, 0f);
            Vector3 s = roof.localScale;
            float tall = 2.6f;
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0) ? -1f : 1f;
                float z = ((i & 2) == 0) ? -1f : 1f;
                Vector3 off = roof.localRotation * new Vector3(x * (s.x * 0.5f - 0.2f), 0f, z * (s.z * 0.5f - 0.2f));
                Box(roof.parent, "shelterPost", roof.localPosition + off + new Vector3(0f, -tall * 0.5f, 0f), new Vector3(0.16f, tall, 0.16f), roof.localRotation, Wood(), roof.gameObject.layer);
            }
        }

        // In the wedge-shaped exhibits the mod puts the shelter across the fence. It moves toward the middle of the exhibit
        // until all of it is at least half a meter inside, and off the trough; if it does not fit at all it shrinks.
        private static void MoveInside(Transform roof)
        {
            Transform exhibit = roof.parent;
            List<Vector3> fence = new List<Vector3>();      // the posts, in their order around the exhibit
            Transform trough = null;
            for (int i = 0; i < exhibit.childCount; i++)
            {
                Transform c = exhibit.GetChild(i);
                if (c.name == "post")
                {
                    fence.Add(c.localPosition);
                }
                else if (c.name == "trough")
                {
                    trough = c;
                }
            }
            if (fence.Count < 3)
            {
                return;
            }
            // the middle of the area the fence encloses
            float area = 0f;
            Vector3 mid = Vector3.zero;
            for (int i = 0; i < fence.Count; i++)
            {
                Vector3 a = fence[i];
                Vector3 b = fence[(i + 1) % fence.Count];
                float k = a.x * b.z - b.x * a.z;
                area += k;
                mid += new Vector3((a.x + b.x) * k, 0f, (a.z + b.z) * k);
            }
            if (Mathf.Abs(area) < 1f)
            {
                return;
            }
            mid /= 3f * area;
            Vector3 from = roof.localPosition;
            for (int shrink = 0; shrink < 4; shrink++)
            {
                for (int step = 0; step <= 20; step++)
                {
                    Vector3 at = Vector3.Lerp(from, new Vector3(mid.x, from.y, mid.z), step / 20f);
                    if (Fits(roof, at, fence, trough))
                    {
                        roof.localPosition = at;
                        return;
                    }
                }
                roof.localScale = new Vector3(roof.localScale.x * 0.85f, roof.localScale.y, roof.localScale.z * 0.85f);
            }
        }

        private static bool Fits(Transform roof, Vector3 at, List<Vector3> fence, Transform trough)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = at + roof.localRotation * new Vector3((((i & 1) == 0) ? -0.5f : 0.5f) * roof.localScale.x, 0f, (((i & 2) == 0) ? -0.5f : 0.5f) * roof.localScale.z);
                bool inside = false;
                for (int j = 0; j < fence.Count; j++)
                {
                    Vector3 a = fence[j];
                    Vector3 b = fence[(j + 1) % fence.Count];
                    if ((a.z > corner.z) != (b.z > corner.z) && corner.x < (b.x - a.x) * (corner.z - a.z) / (b.z - a.z) + a.x)
                    {
                        inside = !inside;
                    }
                    float x = b.x - a.x;
                    float z = b.z - a.z;
                    float t = Mathf.Clamp01(((corner.x - a.x) * x + (corner.z - a.z) * z) / Mathf.Max(0.0001f, x * x + z * z));
                    float dx = corner.x - a.x - x * t;
                    float dz = corner.z - a.z - z * t;
                    if (dx * dx + dz * dz < 0.25f)
                    {
                        return false;
                    }
                }
                if (!inside)
                {
                    return false;
                }
            }
            if (trough != null)
            {
                Vector3 d = Quaternion.Inverse(roof.localRotation) * (trough.localPosition - at);
                if (Mathf.Abs(d.x) < roof.localScale.x * 0.5f + 1.4f && Mathf.Abs(d.z) < roof.localScale.z * 0.5f + 1.4f)
                {
                    return false;
                }
            }
            return true;
        }

        // the triangles under the barn's roof, at both ends; the roof was never meant to be seen into
        private static void Gables(Transform barn)
        {
            float x = barn.localScale.x * 0.5f - 0.01f;
            float z = barn.localScale.z * 0.5f;
            float top = z * 0.6125f;        // a little under the roof's 32 degrees
            Mesh m = new Mesh();
            m.name = "xenozoo_gables";
            m.vertices = new Vector3[] { new Vector3(x, 0f, -z), new Vector3(x, top, 0f), new Vector3(x, 0f, z), new Vector3(-x, 0f, -z), new Vector3(-x, top, 0f), new Vector3(-x, 0f, z) };
            m.triangles = Triangles();
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject g = new GameObject("barnGable");
            g.layer = barn.gameObject.layer;
            g.transform.SetParent(barn.parent, false);
            g.transform.localPosition = barn.localPosition + new Vector3(0f, barn.localScale.y * 0.5f, 0f);
            g.transform.localRotation = barn.localRotation;
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = barn.GetComponent<MeshRenderer>().sharedMaterial;
        }

        private static int[] Triangles()
        {
            int[] t = new int[6];
            t[0] = 0;
            t[1] = 1;
            t[2] = 2;
            t[3] = 3;
            t[4] = 5;
            t[5] = 4;
            return t;
        }

        // the fourth bale was meant to lie on top of the others
        private static void Hay(Transform bale)
        {
            if (bale.localPosition.y < 0.8f)
            {
                return;
            }
            Vector3 sum = Vector3.zero;
            int n = 0;
            Transform p = bale.parent;
            for (int i = 0; i < p.childCount && n < 2; i++)
            {
                Transform c = p.GetChild(i);
                if (c.name == "hay" && c.localPosition.y < 0.8f)
                {
                    sum += c.localPosition;
                    n++;
                }
            }
            if (n == 2)
            {
                bale.localPosition = sum * 0.5f + new Vector3(0f, 0.6f, 0f);
            }
        }

        // three to a palm, around the top of its trunk
        private static void Coconuts(List<Transform> n)
        {
            Vector3 c = (n[0].localPosition + n[1].localPosition + n[2].localPosition) / 3f;
            if ((n[0].localPosition - c).magnitude > 0.5f)
            {
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                n[i].localPosition = c + (n[i].localPosition - c) * 0.55f + new Vector3(0f, 0.12f, 0f);
            }
        }

        // the cable car's wheel hangs from its station's roof
        private static void Axle(Transform wheel)
        {
            Transform roof = wheel.parent.Find("roof");
            if (roof == null || roof.localPosition.y <= wheel.localPosition.y)
            {
                return;
            }
            float h = roof.localPosition.y - wheel.localPosition.y;
            Box(wheel.parent, "axle", wheel.localPosition + new Vector3(0f, h * 0.5f, 0f), new Vector3(0.3f, h, 0.3f), roof.localRotation, Steel(), wheel.gameObject.layer);
        }

        // A sign board's placard hung between its posts without touching them, its roof floated above its frame and its
        // strip light before it. All in the model's own meters: it faces -z, its posts stand at x = +-0.94, z = 0.14.
        private static void SignBoard(Transform body)
        {
            Transform kiosk = body.parent;
            Transform sign = kiosk.parent;
            int layer = body.gameObject.layer;
            Transform panel = (sign == null) ? null : sign.Find("panel");
            if (panel != null)
            {
                for (int i = 0; i < panel.childCount; i++)
                {
                    Transform b = panel.GetChild(i);
                    if (b.name == "Cube")
                    {
                        b.localScale = new Vector3(1.77f, b.localScale.y, b.localScale.z);      // was 1.7: up to the posts
                    }
                }
            }
            for (int side = -1; side <= 1; side += 2)
            {
                // the placard leans: its foot is in front of the posts
                Box(kiosk, "bracket", new Vector3(side * 0.88f, 1.06f, 0.05f), new Vector3(0.10f, 0.07f, 0.20f), Quaternion.identity, Wood(), layer);
                // from the frame up to the roof
                Box(kiosk, "tie", new Vector3(side * 0.94f, 2.53f, 0.14f), new Vector3(0.10f, 0.10f, 1.0f), Quaternion.identity, Wood(), layer);
                Box(kiosk, "kingPost", new Vector3(side * 0.94f, 2.68f, 0.14f), new Vector3(0.10f, 0.36f, 0.10f), Quaternion.identity, Wood(), layer);
                Box(kiosk, "lightArm", new Vector3(side * 0.6f, 2.345f, 0.02f), new Vector3(0.04f, 0.04f, 0.18f), Quaternion.identity, Wood(), layer);
            }
        }

        // Lamps: the braces under the lantern and the bars around its glass ended in the air. All lamps share one mesh.
        // A lamp-post's light ("the lamps at night currently emit no light at all. They should
        // emit a dim area light in about a 10 m radius with it dimming even more near the edges"). The mod lights only
        // its six largest plazas at night (ZooNightLights), nothing at the lamps. Here every lamp-post gets a Unity point
        // light in its lantern (3.5 m up in the lamp's own frame): warm, dim, no shadows, range 15 m so it reaches
        // about 14.6 m along the ground, fading to nothing at the edge as point lights do; on the mod's own night-light
        // layers. It is made switched off: XenozooKsc's XenozooLamps turns the lamps on at night, those near the camera.
        // The Founders' Pavilion's light (the middle plaza is dark at night for want of
        // lamp-posts; rather than more of them, a point light on the building in its middle, "about the same brightness,
        // but much stronger, maybe having like 30m range"). One point light 4.5 m up at the pavilion's middle, the lamps'
        // color and brightness, range 30 m, no shadows (so its roof and posts do not block it). It has the lamps' name,
        // so XenozooLamps switches it with them (5 PM to 7 AM, near the camera).
        private static void PavilionLight(Transform t)
        {
            if (t.Find("lampLight") != null)
            {
                return;
            }
            GameObject g = new GameObject("lampLight");
            g.layer = 15;
            g.transform.SetParent(t, false);
            g.transform.localPosition = new Vector3(0f, 7f, 0f);      // 4.5 m before the shadow trial: right above the pedestal, its shadow would cover the floor
            Light l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 30f;
            l.intensity = 0.85f;
            l.color = new Color(1f, 0.8f, 0.55f);
            l.shadows = LightShadows.None;      // XenozooLamps turns soft shadows on near the camera (all on: 10 FPS in the overview, 80 without)
            l.cullingMask = 229377;
            l.enabled = false;
        }

        // Lights inside the buildings with a solid ceiling ("all interior solid ceilinged (not glass
        // or open-to-sky) buildings should also be lit using interior lighting similar to the lighting in the center
        // complex. Space it sensibly so it covers the whole building, ie if the building is a rectangle twice as long as
        // it is wide, use two light orbs with a light radius slightly more than the width of the building spaced evenly").
        // The Visitor Center, the Aquarium Hall, the Specimen Intake, the Night House (level 2) and the two high-security
        // cells (level 3); not the Insectarium (glass roof), the domes and aviaries (glass, net), the gate (an arch) or
        // the Founders' Pavilion (PavilionLight). As many lights as the hall is times longer than wide (rounded), evenly
        // along its length on its middle line, 1 m under the ceiling; range 1.1 x the hall's width; the pavilion light's
        // color and brightness, no shadows. They have the lamps' name, so XenozooLamps switches them with the lamps
        // (5 PM to 7 AM, near the camera). parent: an unscaled transform; ceiling: the middle of the ceiling in its frame;
        // turn: the hall's axes there (x its width, z its length as the mod has them).
        private static void InteriorLights(Transform parent, Vector3 ceiling, Quaternion turn, float width, float length, float bright)
        {
            if (parent == null || parent.Find("interiorLights") != null || width < 2f || length < 2f)
            {
                return;
            }
            GameObject holder = new GameObject("interiorLights");
            holder.layer = 15;
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = ceiling;
            holder.transform.localRotation = turn;
            bool alongX = width >= length;
            float longSide = alongX ? width : length;
            float shortSide = alongX ? length : width;
            int count = Mathf.Max(1, Mathf.FloorToInt(longSide / shortSide + 0.5f));
            for (int i = 0; i < count; i++)
            {
                float along = -longSide * 0.5f + (i + 0.5f) * longSide / count;
                GameObject g = new GameObject("lampLight");
                g.layer = 15;
                g.transform.SetParent(holder.transform, false);
                g.transform.localPosition = new Vector3(alongX ? along : 0f, -1f, alongX ? 0f : along);
                Light l = g.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = shortSide * 1.1f;
                l.intensity = bright;
                l.color = new Color(1f, 0.8f, 0.55f);
                l.shadows = LightShadows.None;      // XenozooLamps turns soft shadows on near the camera (all on: 10 FPS in the overview, 80 without)
                l.cullingMask = 229377;
                l.enabled = false;
            }
            Debug.Log("[Xenobiology] ZooModels: " + count + " interior light(s) in " + parent.name + " (" + width.ToString("F0") + " x " + length.ToString("F0") + " m, range " + (shortSide * 1.1f).ToString("F1") + " m)");
        }

        private static void LampLight(Transform t)
        {
            if (t.Find("lampLight") != null)
            {
                return;
            }
            GameObject g = new GameObject("lampLight");
            g.layer = 15;
            g.transform.SetParent(t, false);
            g.transform.localPosition = new Vector3(0f, 3.5f, 0f);
            Light l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 15f;
            l.intensity = 0.85f;
            l.color = new Color(1f, 0.8f, 0.55f);
            l.shadows = LightShadows.None;      // XenozooLamps turns soft shadows on near the camera (all on: 10 FPS in the overview, 80 without)
            l.shadowNearPlane = 0.6f;           // past the lantern the light sits in
            l.cullingMask = 229377;
            l.enabled = false;
        }

        private static void LampMesh(Transform t)
        {
            Mesh m;
            Vector3[] v = Shared(t, out m);
            if (v == null)
            {
                return;
            }
            for (int i = 0; i < v.Length; i++)
            {
                float y = v[i].y;
                float r = Mathf.Sqrt(v[i].x * v[i].x + v[i].z * v[i].z);
                if (y > 3.3f && y < 3.45f && r > 0.14f)
                {
                    // a brace's upper end: in to the collar (0.12 m in radius, 3.38 to 3.52 m up)
                    v[i] = new Vector3(v[i].x * (r - 0.1f) / r, y + 0.02f, v[i].z * (r - 0.1f) / r);
                }
                else if (y > 3.49f && y < 3.57f && Mathf.Abs(v[i].x) > 0.1f && Mathf.Abs(v[i].z) > 0.1f)
                {
                    // a bar's lower end: down to the collar, past the corner of the glass
                    v[i] = new Vector3(v[i].x - Mathf.Sign(v[i].x) * 0.047f, y - 0.07f, v[i].z - Mathf.Sign(v[i].z) * 0.047f);
                }
            }
            Put(t, m, v);
        }

        // the little dome on the pavilion's dome stood too high: its rim 0.36 m above the big one
        private static void PavilionMesh(Transform t)
        {
            Mesh m;
            Vector3[] v = Shared(t, out m);
            if (v == null)
            {
                return;
            }
            for (int i = 0; i < v.Length; i++)
            {
                if (v[i].y > 13.95f && Mathf.Abs(v[i].x) < 1.6f && Mathf.Abs(v[i].z) < 1.6f)
                {
                    v[i] = new Vector3(v[i].x, v[i].y - 0.38f, v[i].z);
                }
            }
            Put(t, m, v);
        }

        // the mesh of a model, once: in the model's own axes; null if it was mended before
        private static Vector3[] Shared(Transform t, out Mesh m)
        {
            MeshFilter f = t.GetComponent<MeshFilter>();
            m = (f == null) ? null : f.sharedMesh;
            if (m == null || !m.isReadable || m.name.EndsWith(" mended"))
            {
                return null;
            }
            Vector3[] v = m.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = t.localRotation * Vector3.Scale(v[i], t.localScale) + t.localPosition;
            }
            return v;
        }

        // The Kopje's rock (in place of the pile of brown balls and blocks,
        // which ZooFacility.BuildKopje then leaves out): one of Parallax's boulders with Tylo's mossy stone. Without Parallax the mod's pile is built after all
        // (KopjeRocks).
        /// <summary>
        /// ZooFacility.BuildKopje, the count of its rock-pile loop: 0 when Parallax's boulder is there (Boulder puts it in
        /// the pen), else the mod's 3, so the pen has the mod's own pile of rocks when Parallax is not installed.
        /// </summary>
        public static int KopjeRocks()
        {
            try
            {
                if (!rockTried)
                {
                    rockTried = true;
                    LoadBoulder();
                    Debug.Log("[Xenobiology] ZooModels: the Kopje's rock is " + (rockMesh == null || rockMat == null ? "NOT available, the mod's rock pile is built" : "ready"));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: no rock for the Kopje, the mod's rock pile is built: " + ex.Message);
            }
            return rockMesh == null || rockMat == null ? 3 : 0;
        }

        private static void Boulder(Transform pen)
        {
            try
            {
                if (!rockTried)
                {
                    rockTried = true;
                    LoadBoulder();
                    Debug.Log("[Xenobiology] ZooModels: the Kopje's rock is " + (rockMesh == null || rockMat == null ? "NOT available" : "ready"));
                }
                if (rockMesh == null || rockMat == null)
                {
                    return;
                }
                Vector3 mid = Vector3.zero;
                int walls = 0;
                for (int i = 0; i < pen.childCount; i++)
                {
                    if (pen.GetChild(i).name == "wall")
                    {
                        mid += pen.GetChild(i).localPosition;
                        walls++;
                    }
                }
                if (walls != 4)
                {
                    return;
                }
                mid *= 0.25f;
                // 12 m long, its long side along the pen's, a good third of it in the ground: 3.5 m high
                float size = 0.17f;
                Quaternion turn = Quaternion.Euler(0f, 90f, 0f);
                Vector3 c = rockMesh.bounds.center;
                GameObject g = new GameObject("kopjeRock");
                g.layer = 15;
                g.transform.SetParent(pen, false);
                g.transform.localRotation = turn;
                g.transform.localScale = Vector3.one * size;
                Vector3 off = turn * (c * size);
                g.transform.localPosition = new Vector3(mid.x - off.x, 1.0f - off.y, mid.z - off.z);
                g.AddComponent<MeshFilter>().sharedMesh = rockMesh;
                g.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                g.AddComponent<MeshCollider>().sharedMesh = rockMesh;       // the animals climb it
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: no rock for the Kopje: " + ex);
            }
        }

        // Predator Rock's two stand-in blocks on its terrace, a low "rocks" box and a "ledge" the animals stand on (better rocks with colliders, as the Kopje's, then three times that size): the same Parallax
        // boulder, each 3.75 times its block's longer side, turned its own way, a third of it below the terrace, with its own mesh
        // as collider (not ignored by the animals' ground probe, so they climb it). The block itself is put away (renamed,
        // so no collider is added to it, and hidden; its own collider, the ledge's floor, goes with it).
        private static void PenRock(Transform box, float turn)
        {
            try
            {
                if (!rockTried)
                {
                    rockTried = true;
                    LoadBoulder();
                    Debug.Log("[Xenobiology] ZooModels: the Kopje's rock is " + (rockMesh == null || rockMat == null ? "NOT available" : "ready"));
                }
                if (rockMesh == null || rockMat == null)
                {
                    return;
                }
                Vector3 size = box.localScale, at = box.localPosition;
                float bottom = at.y - size.y * 0.5f;
                Bounds b = rockMesh.bounds;
                float s = Mathf.Max(size.x, size.z) * 3.75f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
                Quaternion q = box.localRotation * Quaternion.Euler(0f, turn, 0f);
                GameObject g = new GameObject("penRock");
                g.layer = 15;
                g.transform.SetParent(box.parent, false);
                g.transform.localRotation = q;
                g.transform.localScale = Vector3.one * s;
                Vector3 off = q * (b.center * s);
                float height = b.size.y * s;
                g.transform.localPosition = new Vector3(at.x - off.x, bottom - 0.33f * height + b.extents.y * s - off.y, at.z - off.z);
                g.AddComponent<MeshFilter>().sharedMesh = rockMesh;
                g.AddComponent<MeshRenderer>().sharedMaterial = rockMat;
                g.AddComponent<MeshCollider>().sharedMesh = rockMesh;       // the animals climb it
                string was = box.name;
                box.name = was + "Gone";
                box.gameObject.SetActive(false);
                Debug.Log("[Xenobiology] ZooModels: Predator Rock's " + was + " is a boulder " + (b.size.x * s).ToString("F1") + " x " + (b.size.z * s).ToString("F1") + " m, " + (height * 0.67f).ToString("F1") + " m above its terrace");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: no boulder for Predator Rock: " + ex.Message);
            }
        }

        // ---- signs placed by Patches/XenozooSigns.cfg ----------------------------------------------
        // A sign put where something else stood (Monkey Island's, on the Lagoon Boardwalk's viewing bay, in place of its
        // bench): a bench within 2.5 m of a placed sign is taken away, and a sign marked "onDeck = true" (and its hologram)
        // stands on whatever deck is under it (the mod builds them at ground height). Only those: unmarked, the dome
        // signs were lifted 1.2-1.9 m onto something beside them.

        private static List<Vector3> PlacedSigns(out List<string> ids)
        {
            List<bool> onDeck;
            return PlacedSigns(out ids, out onDeck);
        }

        private static List<Vector3> PlacedSigns(out List<string> ids, out List<bool> onDeck)
        {
            List<Vector3> spots = new List<Vector3>();
            ids = new List<string>();
            onDeck = new List<bool>();
            ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_SIGN_SPOTS");
            for (int c = 0; c < cfg.Length; c++)
            {
                ConfigNode[] signs = cfg[c].GetNodes("SIGN");
                for (int i = 0; i < signs.Length; i++)
                {
                    float x, z;
                    if (float.TryParse(signs[i].GetValue("x"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                        && float.TryParse(signs[i].GetValue("z"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z))
                    {
                        spots.Add(new Vector3(x, 0f, z));
                        ids.Add(signs[i].GetValue("id"));
                        onDeck.Add(signs[i].GetValue("onDeck") == "true" || signs[i].GetValue("onDeck") == "True");
                    }
                }
            }
            return spots;
        }

        private static void ClearForSigns(Transform root)
        {
            try
            {
                List<string> ids;
                List<Vector3> spots = PlacedSigns(out ids);
                if (spots.Count == 0)
                {
                    return;
                }
                float sx = ZooKerbals.Mirror();
                MeshFilter[] all = root.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i].transform;
                    if (t.name != "zoo_bench_body" || t.parent == null || !t.parent.gameObject.activeSelf)
                    {
                        continue;
                    }
                    Vector3 l = root.InverseTransformPoint(t.parent.position);
                    for (int k = 0; k < spots.Count; k++)
                    {
                        if (new Vector2(l.x * sx - spots[k].x, l.z - spots[k].z).magnitude < 2.5f)
                        {
                            t.parent.name = "benchGone";
                            t.parent.gameObject.SetActive(false);
                            Debug.Log("[Xenobiology] ZooModels: the bench at " + (l.x * sx).ToString("F1") + ", " + l.z.ToString("F1") + " makes way for the " + ids[k] + " sign");
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: benches by the placed signs not cleared: " + ex.Message);
            }
        }

        private static void RaiseSigns(Transform signs)
        {
            try
            {
                List<string> ids;
                List<bool> onDeck;
                PlacedSigns(out ids, out onDeck);
                Transform root = signs.parent;
                Transform holos = (root == null) ? null : root.Find("holos");
                Physics.SyncTransforms();
                for (int k = 0; k < ids.Count; k++)
                {
                    if (!onDeck[k])
                    {
                        continue;
                    }
                    Raise(signs.Find("sign_" + ids[k]), root);
                    if (holos != null)
                    {
                        Raise(holos.Find("holo_" + ids[k]), root);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: placed signs not raised: " + ex.Message);
            }
        }

        // onto the top of whatever is under it (a ray down from 3 m on the zoo's layer), if that is above the ground. Any
        // sign's or hologram's parts aside: when the signs are rebuilt (as the animals change) the old ones are destroyed
        // only at the end of the frame, and the new sign climbed onto the old one, a little higher with every rebuild
        // (seen 1.84 m).
        private static void Raise(Transform t, Transform root)
        {
            if (t == null || root == null)
            {
                return;
            }
            Vector3 up = root.up;
            RaycastHit[] hits = Physics.RaycastAll(t.position + up * 3f, -up, 4f, 1 << 15, QueryTriggerInteraction.Ignore);
            float top = 0f;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.transform.IsChildOf(t) || PartOfSign(hits[i].collider.transform))
                {
                    continue;
                }
                float h = Vector3.Dot(hits[i].point - t.position, up);
                if (h > top && h < 2f)
                {
                    top = h;
                }
            }
            if (top > 0.05f)
            {
                t.localPosition = t.localPosition + t.parent.InverseTransformDirection(up) * top;
                Debug.Log("[Xenobiology] ZooModels: " + t.name + " raised " + top.ToString("F2") + " m onto what is under it");
            }
        }

        private static bool PartOfSign(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith("sign_") || p.name.StartsWith("holo_"))
                {
                    return true;
                }
            }
            return false;
        }

        // Predator Rock's terrace: its row of block "boulders" along the north edge, which hid it
        // from the new path there, goes (renamed and hidden; their colliders go with them), and a fence like the Herd
        // Paddock's behind it runs round the whole terrace: the mod's own ZooBuilder.Fence, 1.8 m high, a post every 4 m,
        // wood, on the terrace's floor (rails at 45% and 92% of the height, above a kerbal's eyes).
        private static void RockFence(Transform terrace)
        {
            try
            {
                Transform pen = terrace.parent;
                int gone = 0;
                for (int i = 0; i < pen.childCount; i++)
                {
                    Transform c = pen.GetChild(i);
                    if (c.name == "boulder")
                    {
                        c.name = "boulderGone";
                        c.gameObject.SetActive(false);
                        gone++;
                    }
                }
                System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.Assembly mod = typeof(ZooModels).Assembly;
                Type ft = mod.GetType("Xenobiology.ZooFacility");
                object facility = ft.GetProperty("Instance").GetValue(null, null);
                object builder = ft.GetField("builder", bf).GetValue(facility);
                System.Collections.IDictionary pens = (System.Collections.IDictionary)ft.GetField("pens").GetValue(facility);
                object rock = pens["rock"];
                object def = rock.GetType().GetField("def").GetValue(rock);
                Type mt = mod.GetType("Xenobiology.ZooMat");
                Material wood = (Material)mt.GetMethod("Solid").Invoke(null, new object[] { mt.GetField("Wood").GetValue(null) });
                builder.GetType().GetMethod("Fence").Invoke(builder, new object[] { pen, def, 1.8f, 4f, wood, wood, true });
                Debug.Log("[Xenobiology] ZooModels: Predator Rock's " + gone + " block boulders gone, a fence round it");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: Predator Rock's fence not built: " + ex.Message);
            }
        }

        // The glass in a walled pen's front (the Megafauna Pen's; ZooFacility.WallRect, every second stretch): the mod's
        // glass is 84% clear and has no frame, so 8 m wide, 7 m high panes read as gaps in the wall ("we
        // should have glass there"). A little more tint and a steel frame: rails top and bottom, an upright every 2 m.
        private static void PenWindow(Transform pane)
        {
            try
            {
                if (penGlass == null)
                {
                    penGlass = Clear(0.72f, 0.86f, 0.92f, 0.3f);
                }
                MeshRenderer r = pane.GetComponent<MeshRenderer>();
                if (r != null)
                {
                    r.sharedMaterial = penGlass;
                }
                Vector3 at = pane.localPosition, size = pane.localScale;
                Quaternion turn = pane.localRotation;
                bool alongX = size.x >= size.z;
                float w = alongX ? size.x : size.z, h = size.y;
                Vector3 along = turn * (alongX ? Vector3.right : Vector3.forward);
                Vector3 rail = alongX ? new Vector3(w, 0.18f, 0.22f) : new Vector3(0.22f, 0.18f, w);
                Box(pane.parent, "windowBar", at + new Vector3(0f, h * 0.5f - 0.09f, 0f), rail, turn, Steel(), pane.gameObject.layer);
                Box(pane.parent, "windowBar", at + new Vector3(0f, -h * 0.5f + 0.09f, 0f), rail, turn, Steel(), pane.gameObject.layer);
                int posts = Mathf.Max(2, Mathf.RoundToInt(w / 2f));
                for (int i = 0; i <= posts; i++)
                {
                    float u = w * ((float)i / posts - 0.5f);
                    Vector3 post = alongX ? new Vector3(0.14f, h, 0.2f) : new Vector3(0.2f, h, 0.14f);
                    Box(pane.parent, "windowBar", at + along * u, post, turn, Steel(), pane.gameObject.layer);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooModels: a pen's window not framed: " + ex.Message);
            }
        }
        private static Material penGlass;

        private static void LoadBoulder()
        {
            string url = "Parallax_StockScatterTextures/Models/Dres/largevar3lod0";
            if (!GameDatabase.Instance.ExistsModel(url))
            {
                return;
            }
            MeshFilter f = GameDatabase.Instance.GetModelPrefab(url).GetComponentInChildren<MeshFilter>(true);
            if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable)
            {
                return;
            }
            object handle = ZooTrees.Handle("Parallax_StockScatterTextures/Textures/Tylo/PluginData/rockatlaslow.dds");
            if (handle == null)
            {
                return;
            }
            Texture2D all = handle.GetType().GetMethod("GetTexture", Type.EmptyTypes).Invoke(handle, null) as Texture2D;
            if (all == null)
            {
                return;
            }
            Mesh mesh = f.sharedMesh;
            Texture picture = all;
            Vector2[] uv = mesh.uv;
            float left = 1f, right = 0f, low = 1f, high = 0f;
            for (int i = 0; i < uv.Length; i++)
            {
                left = Mathf.Min(left, uv[i].x);
                right = Mathf.Max(right, uv[i].x);
                low = Mathf.Min(low, uv[i].y);
                high = Mathf.Max(high, uv[i].y);
            }
            // The sheet is 8192 x 8192 and the rock uses less than a quarter of it: keep that quarter, let go of the rest
            bool quarter = all.width == 8192 && all.height == 8192 && all.mipmapCount > 8 && left >= 0f && right <= 0.5f && low >= 0.4375f && high <= 0.9375f;
            if (quarter && SystemInfo.copyTextureSupport != UnityEngine.Rendering.CopyTextureSupport.None)
            {
                Texture2D part = new Texture2D(4096, 4096, all.format, 8, false);
                part.name = "xenozoo_kopje_rock";
                part.wrapMode = TextureWrapMode.Clamp;
                part.filterMode = FilterMode.Trilinear;
                part.anisoLevel = 8;
                part.Apply(false, true);
                for (int m = 0; m < 8; m++)
                {
                    Graphics.CopyTexture(all, 0, m, 0, 3584 >> m, 4096 >> m, 4096 >> m, part, 0, m, 0, 0);
                }
                mesh = UnityEngine.Object.Instantiate(mesh);
                for (int i = 0; i < uv.Length; i++)
                {
                    uv[i] = new Vector2(uv[i].x * 2f, (uv[i].y - 0.4375f) * 2f);
                }
                mesh.uv = uv;
                picture = part;
                IDisposable d = handle as IDisposable;
                if (d != null)
                {
                    d.Dispose();
                    handle = null;
                }
            }
            rockHandle = handle;
            mesh.RecalculateBounds();
            rockMat = new Material(Shader.Find("KSP/Diffuse"));
            rockMat.mainTexture = picture;
            rockMat.color = new Color(1.35f, 1.32f, 1.25f);
            rockMesh = mesh;
        }

        // The Insectarium: the hall's roof is glass, so that the animals get light and can be seen
        // from above; its cases (their sizes: Patches/XenozooInsectarium.cfg) have lids of netting instead of sheet steel
        // and a strip of planting at the back, where the animals do not go (XenozooPens.cs in XenozooKsc.dll).
        private static void Insectarium(GameObject g)
        {
            Transform[] all = g.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t.parent == null)
                {
                    continue;
                }
                string p = t.parent.name;
                if (p == "bld_insectarium" && t.name == "roof")
                {
                    GlassRoof(t);
                }
                else if (p.StartsWith("enc_viv") && t.name == "lid")
                {
                    NetLid(t);
                }
                else if (p.StartsWith("enc_viv") && t.name == "soil" && t.localScale.z > 3f)
                {
                    Terrarium(t);
                }
            }
        }

        private static void GlassRoof(Transform roof)
        {
            if (white == null)
            {
                white = Paint(0.84f, 0.86f, 0.86f);
            }
            if (pane == null)
            {
                pane = Clear(0.75f, 0.9f, 1f, 0.14f);
            }
            Vector3 size = roof.localScale;
            Vector3 at = roof.localPosition + new Vector3(0f, -0.5f * size.y, 0f);     // its underside, on the pillars
            MeshRenderer r = roof.GetComponent<MeshRenderer>();
            r.sharedMaterial = pane;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            roof.localScale = new Vector3(size.x, 0.06f, size.z);
            roof.localPosition = at + new Vector3(0f, 0.19f, 0f);
            int layer = 0;
            for (int i = 0; i < 5; i++)
            {
                float z = size.z * (i / 4f - 0.5f) * 0.99f;
                Box(roof.parent, "roofBar", at + new Vector3(0f, 0.08f, z), new Vector3(size.x, 0.16f, 0.14f), Quaternion.identity, white, layer);
            }
            for (int i = 0; i < 9; i++)
            {
                float x = size.x * (i / 8f - 0.5f) * 0.99f;
                Box(roof.parent, "roofBar", at + new Vector3(x, 0.08f, 0f), new Vector3(0.14f, 0.13f, size.z), Quaternion.identity, white, layer);
            }
            // the mod's row of pillars ends short of one end of the hall
            float least = 999f, most = -999f;
            Transform any = null;
            for (int i = 0; i < roof.parent.childCount; i++)
            {
                Transform c = roof.parent.GetChild(i);
                if (c.name == "pillar")
                {
                    any = c;
                    least = Mathf.Min(least, c.localPosition.x);
                    most = Mathf.Max(most, c.localPosition.x);
                }
            }
            if (any == null)
            {
                return;
            }
            float mid = roof.localPosition.x;
            float end = (mid - least > most - mid + 1f) ? (2f * mid - least) : ((most - mid > mid - least + 1f) ? (2f * mid - most) : 0f);
            if (end != 0f)
            {
                float z = Mathf.Abs(any.localPosition.z - roof.localPosition.z);
                Material m = any.GetComponent<MeshRenderer>().sharedMaterial;
                Box(roof.parent, "endPillar", new Vector3(end, any.localPosition.y, roof.localPosition.z + z), any.localScale, Quaternion.identity, m, layer);
                Box(roof.parent, "endPillar", new Vector3(end, any.localPosition.y, roof.localPosition.z - z), any.localScale, Quaternion.identity, m, layer);
            }
        }

        private static void NetLid(Transform lid)
        {
            if (net == null)
            {
                net = Clear(0.15f, 0.2f, 0.2f, 0.28f);
            }
            MeshRenderer r = lid.GetComponent<MeshRenderer>();
            r.sharedMaterial = net;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Vector3 at = lid.localPosition;
            Vector3 size = lid.localScale;
            lid.localScale = new Vector3(size.x, 0.015f, size.z);
            for (int i = -1; i < 2; i += 2)
            {
                Box(lid.parent, "caseBar", at + new Vector3(0f, 0f, i * size.z * 0.5f), new Vector3(size.x + 0.1f, 0.1f, 0.1f), Quaternion.identity, Steel(), lid.gameObject.layer);
                Box(lid.parent, "caseBar", at + new Vector3(i * size.x * 0.5f, 0f, 0f), new Vector3(0.1f, 0.1f, size.z + 0.1f), Quaternion.identity, Steel(), lid.gameObject.layer);
            }
            int bars = Mathf.Max(1, Mathf.RoundToInt(size.x / 2.4f));
            for (int i = 1; i < bars; i++)
            {
                Box(lid.parent, "caseBar", at + new Vector3(size.x * ((float)i / bars - 0.5f), 0f, 0f), new Vector3(0.06f, 0.06f, size.z), Quaternion.identity, Steel(), lid.gameObject.layer);
            }
        }

        // all of it within 1.2 m of the back wall (the visitors' side is the low z)
        private static void Terrarium(Transform soil)
        {
            if (moss == null)
            {
                moss = Paint(0.21f, 0.30f, 0.13f);
                bark = Paint(0.30f, 0.21f, 0.13f);
                stone = Paint(0.40f, 0.39f, 0.36f);
            }
            Transform pen = soil.parent;
            float w = soil.localScale.x;
            float x = soil.localPosition.x;
            float y = soil.localPosition.y + soil.localScale.y * 0.5f;
            float z = soil.localPosition.z + soil.localScale.z * 0.5f;
            soil.GetComponent<MeshRenderer>().sharedMaterial = Paint(0.33f, 0.25f, 0.16f);
            Box(pen, "bank", new Vector3(x, y + 0.06f, z - 0.6f), new Vector3(w - 0.12f, 0.14f, 1.1f), Quaternion.identity, moss, 0);
            Piece(pen, "bankMound", PrimitiveType.Sphere, new Vector3(x - 0.30f * w, y + 0.1f, z - 0.55f), new Vector3(1.4f, 0.5f, 0.9f), Quaternion.identity, moss);
            Piece(pen, "bankMound", PrimitiveType.Sphere, new Vector3(x + 0.33f * w, y + 0.1f, z - 0.55f), new Vector3(1.3f, 0.4f, 0.9f), Quaternion.identity, moss);
            Piece(pen, "caseRock", PrimitiveType.Sphere, new Vector3(x + 0.10f * w, y + 0.2f, z - 0.8f), new Vector3(0.6f, 0.42f, 0.45f), Quaternion.Euler(8f, 30f, 12f), stone);
            Piece(pen, "caseRock", PrimitiveType.Sphere, new Vector3(x + 0.10f * w + 0.42f, y + 0.16f, z - 0.9f), new Vector3(0.34f, 0.26f, 0.3f), Quaternion.Euler(0f, 70f, 0f), stone);
            Piece(pen, "caseLog", PrimitiveType.Cylinder, new Vector3(x - 0.12f * w, y + 0.25f, z - 0.85f), new Vector3(0.24f, 0.75f, 0.24f), Quaternion.Euler(0f, 8f, 88f), bark);
            // a bare little tree to sit on
            float tx = x - 0.36f * w;
            float tz = z - 0.4f;
            Piece(pen, "caseTree", PrimitiveType.Cylinder, new Vector3(tx, y + 1.15f, tz), new Vector3(0.13f, 1.15f, 0.13f), Quaternion.Euler(0f, 0f, 4f), bark);
            Piece(pen, "caseTree", PrimitiveType.Cylinder, new Vector3(tx + 0.55f, y + 1.45f, tz), new Vector3(0.07f, 0.65f, 0.07f), Quaternion.Euler(0f, 12f, -68f), bark);
            Piece(pen, "caseTree", PrimitiveType.Cylinder, new Vector3(tx - 0.22f, y + 2.05f, tz), new Vector3(0.06f, 0.4f, 0.06f), Quaternion.Euler(0f, -10f, 42f), bark);
            Piece(pen, "caseTree", PrimitiveType.Cylinder, new Vector3(tx + 0.35f, y + 2.3f, tz), new Vector3(0.05f, 0.45f, 0.05f), Quaternion.Euler(0f, 0f, -50f), bark);
            // bushes as the mod plants them (a ball with this name)
            for (int i = 0; i < 4; i++)
            {
                float at = (i == 0) ? 0.40f : ((i == 1) ? -0.21f : ((i == 2) ? 0.0f : 0.24f));
                float tall = (i == 0) ? 0.8f : ((i == 1) ? 0.55f : ((i == 2) ? 0.75f : 0.6f));
                Piece(pen, "hedge", PrimitiveType.Sphere, new Vector3(x + at * w, y + 0.1f + tall * 0.5f, z - 0.45f), new Vector3(tall * 0.8f, tall, tall * 0.8f), Quaternion.identity, moss);
            }
            Piece(pen, "blossom", PrimitiveType.Sphere, new Vector3(x + 0.32f * w, y + 0.98f, z - 0.8f), new Vector3(0.1f, 0.1f, 0.1f), Quaternion.identity, moss);
            Piece(pen, "blossom", PrimitiveType.Sphere, new Vector3(x - 0.28f * w, y + 0.98f, z - 0.8f), new Vector3(0.1f, 0.1f, 0.1f), Quaternion.identity, moss);
        }

        private static void Piece(Transform parent, string name, PrimitiveType type, Vector3 at, Vector3 size, Quaternion turn, Material m)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            g.name = name;
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localRotation = turn;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        private static Material Clear(float r, float g, float b, float a)
        {
            Material m = new Material(Shader.Find("KSP/Alpha/Translucent"));
            m.color = new Color(r, g, b, a);
            m.renderQueue = 3000;
            return m;
        }

        private static void Put(Transform t, Mesh m, Vector3[] v)
        {
            Quaternion back = Quaternion.Inverse(t.localRotation);
            Vector3 s = t.localScale;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = back * (v[i] - t.localPosition);
                v[i] = new Vector3(p.x / s.x, p.y / s.y, p.z / s.z);
            }
            m.vertices = v;
            m.RecalculateBounds();
            m.name = m.name + " mended";
        }

        private static void Box(Transform parent, string name, Vector3 at, Vector3 size, Quaternion turn, Material m, int layer)
        {
            if (cube == null)
            {
                GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = c.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.DestroyImmediate(c);
            }
            GameObject g = new GameObject(name);
            g.layer = layer;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localRotation = turn;
            g.transform.localScale = size;
            g.AddComponent<MeshFilter>().sharedMesh = cube;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        private static Material Wood()
        {
            if (wood == null)
            {
                wood = Paint(0.36f, 0.25f, 0.16f);
            }
            return wood;
        }

        private static Material Steel()
        {
            if (steel == null)
            {
                steel = Paint(0.36f, 0.38f, 0.41f);
            }
            return steel;
        }

        private static Material Paint(float r, float g, float b)
        {
            Material m = new Material(Shader.Find("KSP/Diffuse"));
            m.color = new Color(r, g, b);
            return m;
        }
    }
}
