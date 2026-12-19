// The zoo's trees (a trunk with balls on top, palms made of
// boxes) become Parallax's: every other ball tree an oak, the rest pines, and Parallax palms for the palms. Each is scaled to the room it has, so that it does not grow into lamps, signs, fences or buildings. Without
// Parallax's models or textures the old trees stay. Likewise the hedge and the bushes (green balls) become clipped oak
// leaves (Parallax's Kerbin shrub is a purple lavender) and their blossoms (colored balls) its roses.
// Three steps, from ZooModels.Tidy: the old trees are taken out of the finished grounds (Uproot), everything that stands
// there is noted (Survey, also for the signs, which are built later), and last the new ones are planted (Plant).
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    public static class ZooTrees
    {
        private static bool pending;                            // trees were taken out and wait to be planted
        // the old trees: foot, height, palm or not, layer
        private static List<Vector3> feet = new List<Vector3>();
        private static List<float> heights = new List<float>();
        private static List<bool> palms = new List<bool>();
        private static List<int> layers = new List<int>();
        // what stands in the zoo, as boxes: middle, half size, turn
        private static List<Vector3> boxAt = new List<Vector3>();
        private static List<Vector3> boxHalf = new List<Vector3>();
        private static List<Quaternion> boxTurn = new List<Quaternion>();
        private static List<bool> boxRound = new List<bool>();
        private static List<Vector3[]> paths = new List<Vector3[]>();       // triangles of the walks

        // the old bushes: foot, size, 0 hedge 1 bush 2 blossom, layer
        private static List<Vector3> bushAt = new List<Vector3>();
        private static List<Vector3> bushSize = new List<Vector3>();
        private static List<int> bushKind = new List<int>();
        private static List<int> bushLayer = new List<int>();

        private static bool tried;
        private static Mesh roseMesh;
        private static Material roseMat;
        private static Mesh[] trunkMesh = new Mesh[3];          // oak, pine, palm
        private static Mesh[] leafMesh = new Mesh[3];
        private static Material[] trunkMat = new Material[3];
        private static Material[] leafMat = new Material[3];
        private static List<object> handles = new List<object>();           // they keep the textures loaded

        public static void Uproot(GameObject g)
        {
            pending = false;
            feet.Clear();
            heights.Clear();
            palms.Clear();
            layers.Clear();
            bushAt.Clear();
            bushSize.Clear();
            bushKind.Clear();
            bushLayer.Clear();
            boxAt.Clear();
            boxHalf.Clear();
            boxTurn.Clear();
            boxRound.Clear();
            paths.Clear();
            if (!Ready())
            {
                return;
            }
            Transform root = g.transform;
            Transform[] all = g.GetComponentsInChildren<Transform>(true);
            List<GameObject> old = new List<GameObject>();
            bool bushes = roseMesh != null && roseMat != null && roseMat.mainTexture != null;
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                Transform p = t.parent;
                if (p == null)
                {
                    continue;
                }
                int at = t.GetSiblingIndex();
                int bush = (t.name == "hedge") ? 0 : ((t.name == "shrub") ? 1 : ((t.name == "blossom") ? 2 : -1));
                if (bush >= 0)
                {
                    if (bushes)
                    {
                        // a ball's foot; a blossom sat 0.85 m above the ground, a bush's ball 0.1 m
                        Vector3 foot = root.InverseTransformPoint(p.TransformPoint(t.localPosition));
                        foot.y -= (bush == 2) ? 0.88f : (t.localScale.y * 0.5f + ((bush == 1) ? 0.1f : 0f));
                        bushAt.Add(foot);
                        bushSize.Add(t.localScale);
                        bushKind.Add(bush);
                        bushLayer.Add(t.gameObject.layer);
                        old.Add(t.gameObject);
                    }
                }
                else if (t.name == "trunk" && Named(p, at + 1, "crown"))
                {
                    Vector3 foot = root.InverseTransformPoint(p.TransformPoint(t.localPosition - new Vector3(0f, t.localScale.y, 0f)));
                    float top = foot.y;
                    old.Add(t.gameObject);
                    for (int k = at + 1; Named(p, k, "crown"); k++)
                    {
                        Transform c = p.GetChild(k);
                        top = Mathf.Max(top, root.InverseTransformPoint(c.position).y + c.localScale.y * 0.5f);
                        old.Add(c.gameObject);
                    }
                    Note(foot, top - foot.y, false, t.gameObject.layer);
                }
                else if (t.name == "palmTrunk" && !Named(p, at - 1, "palmTrunk"))
                {
                    Vector3 along = t.localRotation * new Vector3(0f, 0f, t.localScale.z * 0.5f);
                    Vector3 foot = root.InverseTransformPoint(p.TransformPoint(t.localPosition + ((along.y > 0f) ? -along : along)));
                    float top = foot.y;
                    int k = at;
                    for (; Named(p, k, "palmTrunk"); k++)
                    {
                        top = Mathf.Max(top, root.InverseTransformPoint(p.GetChild(k).position).y);
                        old.Add(p.GetChild(k).gameObject);
                    }
                    for (; Named(p, k, "frond") || Named(p, k, "coconut"); k++)
                    {
                        old.Add(p.GetChild(k).gameObject);
                    }
                    Note(foot, top - foot.y + 1.2f, true, t.gameObject.layer);
                }
            }
            for (int i = 0; i < old.Count; i++)
            {
                UnityEngine.Object.DestroyImmediate(old[i]);
            }
            pending = feet.Count + bushAt.Count > 0;
        }

        private static bool Named(Transform p, int i, string name)
        {
            return i >= 0 && i < p.childCount && p.GetChild(i).name == name;
        }

        private static void Note(Vector3 foot, float height, bool palm, int layer)
        {
            feet.Add(foot);
            heights.Add(height);
            palms.Add(palm);
            layers.Add(layer);
        }

        /// <summary>Notes what stands in a group, before it is baked.</summary>
        public static void Survey(GameObject g)
        {
            if (!pending)
            {
                return;
            }
            Transform root = Top(g.transform);
            Quaternion unturn = Quaternion.Inverse(root.rotation);
            MeshFilter[] all = g.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < all.Length; i++)
            {
                Mesh m = all[i].sharedMesh;
                Transform t = all[i].transform;
                string n = t.name;
                if (m == null || n == "shrub" || n == "blossom" || n == "reed" || n == "riprap")
                {
                    continue;
                }
                if (n == "walk" || n == "ringWalk" || n == "plaza")
                {
                    if (m.isReadable)
                    {
                        Vector3[] v = m.vertices;
                        int[] tri = m.triangles;
                        Vector3[] w = new Vector3[tri.Length];
                        for (int k = 0; k < tri.Length; k++)
                        {
                            w[k] = root.InverseTransformPoint(t.TransformPoint(v[tri[k]]));
                        }
                        paths.Add(w);
                    }
                    continue;
                }
                Vector3 half = Vector3.Scale(m.bounds.extents, t.lossyScale);
                half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
                Quaternion turn = unturn * t.rotation;
                Vector3 mid = root.InverseTransformPoint(t.TransformPoint(m.bounds.center));
                float up = Mathf.Abs((turn * Vector3.right).y) * half.x + Mathf.Abs((turn * Vector3.up).y) * half.y + Mathf.Abs((turn * Vector3.forward).y) * half.z;
                if (mid.y + up < 0.7f)
                {
                    continue;       // lawns, kerbs, low walls
                }
                boxAt.Add(mid);
                boxHalf.Add(half);
                boxTurn.Add(turn);
                // domes and the like: their box's corners are empty
                boxRound.Add(half.x > 4f && half.z > 4f && half.x < half.z * 1.3f && half.z < half.x * 1.3f && m.vertexCount > 60);
            }
        }

        private static Transform Top(Transform t)
        {
            while (t.parent != null && t.name != "Xenozoo")
            {
                t = t.parent;
            }
            return t;
        }

        /// <summary>Plants the trees and bakes them.</summary>
        public static void Plant(GameObject g)
        {
            if (!pending)
            {
                return;
            }
            pending = false;
            Transform root = Top(g.transform);
            GameObject grove = new GameObject("trees");
            grove.transform.SetParent(root, false);
            int balls = 0;
            int tight = 0;
            for (int i = 0; i < feet.Count; i++)
            {
                int kind = 2;
                float radius = 19f;         // of the model's crown, m
                float size;
                // the same tree looks the same every time
                float luck = Mathf.Repeat(Mathf.Sin(feet[i].x * 12.9898f + feet[i].z * 78.233f) * 43758.5453f, 1f);
                if (palms[i])
                {
                    size = heights[i] / 50f;
                }
                else
                {
                    kind = balls & 1;
                    balls++;
                    radius = (kind == 0) ? 10.4f : 4.3f;
                    size = ((kind == 0) ? 2.5f : 2.2f) * (0.9f + 0.25f * luck) / radius;
                }
                float tall = size * ((kind == 0) ? 22f : ((kind == 1) ? 10.3f : 50f));
                float room = Room(i, tall, kind == 2);
                if (size * radius > room)
                {
                    size = Mathf.Max(room, 0.8f) / radius;
                    tight++;
                }
                GameObject tree = new GameObject((kind == 0) ? "oak" : ((kind == 1) ? "pine" : "palm"));
                tree.transform.SetParent(grove.transform, false);
                tree.transform.localPosition = feet[i];
                tree.transform.localRotation = Quaternion.Euler(0f, luck * 3600f, 0f);
                tree.transform.localScale = new Vector3(size, size, size);
                Part(tree.transform, "trunk", trunkMesh[kind], trunkMat[kind], layers[i]);
                Part(tree.transform, "leaves", leafMesh[kind], leafMat[kind], layers[i]);
            }
            for (int i = 0; i < bushAt.Count; i++)
            {
                Bush(grove.transform, i);
            }
            ZooKerbals.Solidify(grove);         // trunks, hedges and bushes, before baking
            StaticBatchingUtility.Combine(grove);
            Debug.Log("[Xenobiology] ZooTrees: " + feet.Count + " trees, " + balls + " of them oaks and pines, " + tight + " smaller for want of room; " + boxAt.Count + " things around; " + bushAt.Count + " bushes");
        }

        private static void Bush(Transform grove, int i)
        {
            int kind = bushKind[i];
            Vector3 size = bushSize[i];
            float luck = Mathf.Repeat(Mathf.Sin(bushAt[i].x * 12.9898f + bushAt[i].z * 78.233f) * 43758.5453f, 1f);
            bool rose = kind == 2;
            // an oak's crown, 20.6 m wide and high from 1.9 m up, pressed to the size of the old ball
            Vector3 scale = rose ? new Vector3(0.016f, 0.016f, 0.016f) : new Vector3(size.x * 1.25f / 20.6f, size.y * 1.15f / 20.6f, size.x * 1.25f / 20.6f);
            GameObject b = new GameObject((kind == 0) ? "hedge" : (rose ? "roses" : "bush"));
            b.layer = bushLayer[i];
            b.transform.SetParent(grove, false);
            b.transform.localPosition = bushAt[i] + new Vector3(0f, rose ? -0.02f : (-1.9f * scale.y - 0.02f), 0f);
            b.transform.localRotation = Quaternion.Euler(0f, luck * 3600f, 0f);
            b.transform.localScale = scale;
            b.AddComponent<MeshFilter>().sharedMesh = rose ? roseMesh : leafMesh[0];
            b.AddComponent<MeshRenderer>().sharedMaterial = rose ? roseMat : leafMat[0];
        }

        private static void Part(Transform tree, string name, Mesh m, Material mat, int layer)
        {
            GameObject g = new GameObject(name);
            g.layer = layer;
            g.transform.SetParent(tree, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>How wide a crown may be at a tree's place, m from its trunk.</summary>
        private static float Room(int tree, float tall, bool palm)
        {
            Vector3 foot = feet[tree];
            float room = 99f;
            for (int i = 0; i < boxAt.Count; i++)
            {
                Vector3 d = foot - boxAt[i];
                float reach = boxHalf[i].magnitude + 6f;
                if (d.x * d.x + d.z * d.z > reach * reach)
                {
                    continue;
                }
                Quaternion back = Quaternion.Inverse(boxTurn[i]);
                // a palm's leaves are all at the top
                for (float h = palm ? 0.55f : 0.1f; h < 1.01f; h += 0.15f)
                {
                    Vector3 p = back * (d + new Vector3(0f, tall * h, 0f));
                    float gap;
                    if (boxRound[i])
                    {
                        float out1 = Mathf.Max(0f, Mathf.Sqrt(p.x * p.x + p.z * p.z) - Mathf.Max(boxHalf[i].x, boxHalf[i].z));
                        float up1 = Mathf.Max(0f, Mathf.Abs(p.y) - boxHalf[i].y);
                        gap = Mathf.Sqrt(out1 * out1 + up1 * up1);
                    }
                    else
                    {
                        Vector3 o = new Vector3(Mathf.Max(0f, Mathf.Abs(p.x) - boxHalf[i].x), Mathf.Max(0f, Mathf.Abs(p.y) - boxHalf[i].y), Mathf.Max(0f, Mathf.Abs(p.z) - boxHalf[i].z));
                        gap = o.magnitude;
                    }
                    room = Mathf.Min(room, gap - 0.15f);
                }
            }
            if (!palm)
            {
                // visitors walk upright: half a meter of leaves over the edge of a path is enough
                for (int i = 0; i < paths.Count; i++)
                {
                    room = Mathf.Min(room, PathGap(foot, paths[i]) + 0.5f);
                }
            }
            for (int i = 0; i < feet.Count; i++)
            {
                if (i != tree)
                {
                    float x = feet[i].x - foot.x;
                    float z = feet[i].z - foot.z;
                    room = Mathf.Min(room, Mathf.Sqrt(x * x + z * z) * 0.55f);
                }
            }
            return room;
        }

        // from a point to a walk, on the flat
        private static float PathGap(Vector3 p, Vector3[] t)
        {
            float best = 99f;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                float a = Side(p, t[i], t[i + 1]);
                float b = Side(p, t[i + 1], t[i + 2]);
                float c = Side(p, t[i + 2], t[i]);
                if ((a >= 0f && b >= 0f && c >= 0f) || (a <= 0f && b <= 0f && c <= 0f))
                {
                    return 0f;
                }
                best = Mathf.Min(best, Mathf.Min(Edge(p, t[i], t[i + 1]), Mathf.Min(Edge(p, t[i + 1], t[i + 2]), Edge(p, t[i + 2], t[i]))));
            }
            return best;
        }

        private static float Side(Vector3 p, Vector3 a, Vector3 b)
        {
            return (b.x - a.x) * (p.z - a.z) - (b.z - a.z) * (p.x - a.x);
        }

        private static float Edge(Vector3 p, Vector3 a, Vector3 b)
        {
            float x = b.x - a.x;
            float z = b.z - a.z;
            float l = x * x + z * z;
            float k = (l < 1e-6f) ? 0f : Mathf.Clamp01(((p.x - a.x) * x + (p.z - a.z) * z) / l);
            float dx = p.x - a.x - x * k;
            float dz = p.z - a.z - z * k;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ---- the models --------------------------------------------------------------------------------------------
        private static bool Ready()
        {
            if (!tried)
            {
                tried = true;
                try
                {
                    Load(0, "oakTrunkLOD0", "oakLeavesLOD1", "oakTrunk", "oakLeaves", new Color(0.58f, 0.66f, 0.46f), 0.18f);
                    Load(1, "pinetrunk0", "pineleaves1", "trunk", "spruce", new Color(0.5f, 0.6f, 0.7f), 0.5f);
                    LoadRoses();
                    Load(2, "palmtreetrunk", "palmtreeleaves", "palmtree", "palmleaf", new Color(0.52f, 0.62f, 0.42f), 0.5f);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Xenobiology] ZooTrees: no Parallax trees: " + ex);
                }
                Debug.Log("[Xenobiology] ZooTrees: Parallax trees " + (Complete() ? "ready" : "NOT available, the zoo keeps its own"));
            }
            return Complete();
        }

        private static bool Complete()
        {
            for (int i = 0; i < 3; i++)
            {
                if (trunkMesh[i] == null || leafMesh[i] == null || trunkMat[i] == null || leafMat[i] == null || trunkMat[i].mainTexture == null || leafMat[i].mainTexture == null)
                {
                    return false;
                }
            }
            return true;
        }

        private static void Load(int i, string trunk, string leaves, string trunkTex, string leafTex, Color tint, float cutoff)
        {
            trunkMesh[i] = ModelMesh(trunk);
            leafMesh[i] = BothSides(ModelMesh(leaves));
            trunkMat[i] = new Material(Shader.Find("KSP/Diffuse"));
            trunkMat[i].mainTexture = Picture(trunkTex);
            leafMat[i] = new Material(Shader.Find("KSP/Alpha/Cutoff"));
            leafMat[i].mainTexture = Picture(leafTex);
            leafMat[i].color = tint;
            leafMat[i].SetFloat("_Cutoff", cutoff);
            Matte(leafMat[i]);
            Matte(trunkMat[i]);
        }

        // leaves are no mirrors: without this a palm seen against the sun was white
        private static void Matte(Material m)
        {
            Zero(m, "_SpecColor");
            Zero(m, "_RimColor");
            if (m.HasProperty("_Shininess"))
            {
                m.SetFloat("_Shininess", 0.01f);
            }
            if (m.HasProperty("_Glossiness"))
            {
                m.SetFloat("_Glossiness", 0f);
            }
            if (m.HasProperty("_Smoothness"))
            {
                m.SetFloat("_Smoothness", 0f);
            }
        }

        private static void Zero(Material m, string color)
        {
            if (m.HasProperty(color))
            {
                m.SetColor(color, new Color(0f, 0f, 0f, 1f));
            }
        }

        private static void LoadRoses()
        {
            roseMesh = BothSides(ModelMesh("roses"));
            roseMat = new Material(Shader.Find("KSP/Alpha/Cutoff"));
            roseMat.mainTexture = Picture("roses");
            roseMat.color = new Color(0.7f, 0.67f, 0.64f);
            roseMat.SetFloat("_Cutoff", 0.5f);
            Matte(roseMat);
        }

        private static Mesh ModelMesh(string name)
        {
            string url = "Parallax_StockScatterTextures/Models/Kerbin/" + name;
            if (!GameDatabase.Instance.ExistsModel(url))
            {
                return null;
            }
            MeshFilter f = GameDatabase.Instance.GetModelPrefab(url).GetComponentInChildren<MeshFilter>(true);
            return (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) ? null : f.sharedMesh;
        }

        // leaves are flat cards, and the game's shader draws only their fronts
        private static Mesh BothSides(Mesh m)
        {
            if (m == null)
            {
                return null;
            }
            int[] t = m.triangles;
            int[] both = new int[t.Length * 2];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                both[i] = t[i];
                both[i + 1] = t[i + 1];
                both[i + 2] = t[i + 2];
                both[t.Length + i] = t[i];
                both[t.Length + i + 1] = t[i + 2];
                both[t.Length + i + 2] = t[i + 1];
            }
            Mesh n = new Mesh();
            n.name = m.name + " both sides";
            Vector3[] v = m.vertices;
            Vector3[] d = m.normals;
            if (d.Length == v.Length)
            {
                // Parallax's leaves all face straight up, so a whole crown mirrored the light at once and turned white;
                // rounded, it is lit like a crown
                Vector3 mid = m.bounds.center - new Vector3(0f, m.bounds.extents.y * 0.4f, 0f);
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 o = v[i] - mid;
                    o = new Vector3(o.x / Mathf.Max(0.001f, m.bounds.extents.x), o.y / Mathf.Max(0.001f, m.bounds.extents.y), o.z / Mathf.Max(0.001f, m.bounds.extents.z));
                    d[i] = (o.normalized * 0.75f + d[i] * 0.25f).normalized;
                }
            }
            n.vertices = v;
            n.normals = d;
            n.uv = m.uv;
            n.triangles = both;
            n.RecalculateBounds();
            return n;
        }

        // Parallax keeps its textures in a bundle that its KSPTextureLoader reads
        private static Texture Picture(string name)
        {
            object h = Handle("Parallax_StockScatterTextures/Textures/Kerbin/PluginData/" + name + ".dds");
            if (h == null)
            {
                return null;
            }
            handles.Add(h);
            return h.GetType().GetMethod("GetTexture", Type.EmptyTypes).Invoke(h, null) as Texture;
        }

        /// <summary>One of Parallax's textures, or null; whoever asks for it lets go of it (it is an IDisposable).</summary>
        public static object Handle(string path)
        {
            Type loader = null;
            Type handle = null;
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < all.Length && loader == null; i++)
            {
                loader = all[i].GetType("KSPTextureLoader.TextureLoader", false);
                handle = all[i].GetType("KSPTextureLoader.TextureHandle", false);
            }
            if (loader == null || handle == null)
            {
                return null;
            }
            MethodInfo[] m = loader.GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < m.Length; i++)
            {
                ParameterInfo[] p = m[i].GetParameters();
                if (m[i].Name == "LoadTexture" && m[i].IsGenericMethodDefinition && p.Length == 1 && p[0].ParameterType == typeof(string))
                {
                    return m[i].MakeGenericMethod(new Type[] { typeof(Texture2D) }).Invoke(null, new object[] { path });
                }
            }
            return null;
        }
    }
}
