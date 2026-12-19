// The Xenozoo's visitors and keepers look like real kerbals.
//
// ZooVisitors.Figure builds them from spheres and cylinders. Here each figure gets a copy of the
// game's own EVA kerbal model instead: the Vintage suit (it has no neck ring), light blue for visitors (vintage_male_2 /
// vintage_female_2) and brown for zoo keepers (vintage_male_1 / vintage_female_1), without helmet, jetpack or packs, half of them male and half female, each with a random TextureReplacer face for its
// gender; a keeper has the gender and the face of the kerbal who was appointed. Children wear
// the same light blue as grown-up visitors, with the game's own face, nothing of TextureReplacer's (gray-and-blue Slim suits and random Vintage colors were tried and dropped). It is only a model: skinned meshes, bones and the stock animation clips. No part, crew member, script, collider or rigidbody is ever created, so nothing
// reaches the roster, the save or physics. If anything is missing the figure keeps its original look.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    public static class ZooKerbals
    {
        private static GameObject[] templates = new GameObject[2];      // 0 male, 1 female; inactive, kept across scenes
        private static bool[] failed = new bool[2];
        private static List<Texture2D>[] faces;
        private static Dictionary<Texture2D, Material> faceMats = new Dictionary<Texture2D, Material>();
        private static Material[] suits = new Material[6];      // male, female in orange; brown; blue
        private static bool[] suitTried = new bool[6];
        private static int owedSex = -1;        // the other half of a pair of visitors, one of each
        // The models are not children of the figures. Those hang, through the zoo's root, under the planet's PQS, whose
        // origin is the planet's center: 3000 km away on this Kerbin, where a float resolves 0.25 m, so every bone and
        // every skin of an animated model would snap to its own place. The models sit at the top of the scene and
        // follow their figures (Pose); these two lists run in parallel.
        private static List<GameObject> figures = new List<GameObject>();
        private static List<GameObject> models = new List<GameObject>();

        /// <summary>
        /// End of ZooVisitors.Figure: dress the finished figure as a kerbal. extra 5 = zoo keeper; keepers are made first,
        /// one per appointed kerbal and in that order, so the crowd's size is the keeper's place in the list.
        /// </summary>
        public static void Dress(GameObject go, int extra, System.Collections.ICollection crowd, List<string> keepers)
        {
            GameObject k = null;
            try
            {
                bool keeper = extra == 5;
                int sex = keeper ? KeeperSex(keepers, crowd.Count) : VisitorSex();
                // ZooVisitors.Spawn makes a child at 0.68 of full size, grown-ups at 0.95 or more
                bool child = !keeper && go.transform.localScale.x < 0.8f;
                int color = keeper ? 1 : 2;         // keepers brown, visitors of any age blue
                GameObject t = Template(sex);
                if (t == null)
                {
                    sex = 1 - sex;
                    t = Template(sex);
                }
                if (t == null)
                {
                    return;
                }
                k = UnityEngine.Object.Instantiate(t);
                k.name = "zooKerbal";
                Transform[] all = k.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    all[i].gameObject.layer = go.layer;
                }
                ProtoCrewMember pcm = keeper ? KeeperCrew(keepers, crowd.Count) : null;
                Texture2D face = null;
                if (!child && (pcm == null || !TextureReplacerFace(pcm, out face)))
                {
                    face = Face(sex);
                }
                SkinnedMeshRenderer[] smrs = k.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    string n = smrs[i].name;
                    if (face != null && (n.StartsWith("headMesh") || n.EndsWith("_pCube1") || n.EndsWith("_polySurface51")))
                    {
                        smrs[i].sharedMaterial = FaceMaterial(face, smrs[i].sharedMaterial);
                    }
                    else if (n.IndexOf("body01", StringComparison.Ordinal) >= 0)
                    {
                        Material b = Suit(sex, color, smrs[i].sharedMaterial);
                        if (b != null)
                        {
                            smrs[i].sharedMaterial = b;
                        }
                    }
                }
                figures.Add(go);
                models.Add(k);              // Pose shows it
                // only now drop the old look; the leg transforms stay, ZooVisitors.Pose still turns them
                MeshRenderer[] old = go.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < old.Length; i++)
                {
                    old[i].enabled = false;
                }
                if (keeper)
                {
                    // half of the keepers carry something: a mug of coffee one time in four, else a clipboard; picked again about every 5 minutes (ZooKerbalHands.Keeper)
                    try
                    {
                        (k.AddComponent(typeof(ZooKerbalHands)) as ZooKerbalHands).Keeper(go.layer);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[Xenobiology] ZooKerbals: a keeper goes with empty hands: " + ex);
                    }
                }
                else if (extra == 3 || extra == 4)
                {
                    Give(k, go, extra);
                }
            }
            catch (Exception ex)
            {
                if (k != null)
                {
                    UnityEngine.Object.Destroy(k);
                }
                Debug.LogWarning("[Xenobiology] ZooKerbals: a visitor keeps its old look: " + ex);
            }
        }

        /// <summary>The visitors the mod itself gives a balloon (3) or a camera (4) get a real one, keepers a clipboard (5) or
        /// a mug (6); whatever goes wrong, they just have none.</summary>
        private static void Give(GameObject k, GameObject go, int what)
        {
            try
            {
                ZooKerbalHands hands = k.AddComponent(typeof(ZooKerbalHands)) as ZooKerbalHands;
                float size = go.transform.localScale.x;
                bool has = (what == 3) ? hands.GiveBalloon(size, go.layer) : ((what == 4) ? hands.GiveCamera(-1, size, go.layer) : ((what == 5) ? hands.GiveClipboard(go.layer) : hands.GiveMug(go.layer)));
                if (!has)
                {
                    UnityEngine.Object.Destroy(hands);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: somebody goes with empty hands: " + ex);
            }
        }

        /// <summary>Civilians: random, but every two of them are one male and one female.</summary>
        private static int VisitorSex()
        {
            int sex = owedSex;
            if (sex >= 0)
            {
                owedSex = -1;
                return sex;
            }
            sex = UnityEngine.Random.Range(0, 2);
            owedSex = 1 - sex;
            return sex;
        }

        /// <summary>The kerbal appointed to the keeper's place in the list; null if there is none.</summary>
        private static ProtoCrewMember KeeperCrew(List<string> keepers, int index)
        {
            if (keepers != null && index < keepers.Count && HighLogic.CurrentGame != null && HighLogic.CurrentGame.CrewRoster != null
                && HighLogic.CurrentGame.CrewRoster.Exists(keepers[index]))
            {
                return HighLogic.CurrentGame.CrewRoster[keepers[index]];
            }
            return null;
        }

        /// <summary>A keeper has the gender of the kerbal who was appointed.</summary>
        private static int KeeperSex(List<string> keepers, int index)
        {
            ProtoCrewMember pcm = KeeperCrew(keepers, index);
            if (pcm != null)
            {
                return (pcm.gender == ProtoCrewMember.Gender.Female) ? 1 : 0;
            }
            return UnityEngine.Random.Range(0, 2);
        }

        /// <summary>
        /// The face TextureReplacer gives this very kerbal, by its own rules (the player's choice, or its pick for a kerbal
        /// left on "generic"). False if TextureReplacer cannot be asked; true with a null face if it leaves the stock one.
        /// </summary>
        private static bool TextureReplacerFace(ProtoCrewMember pcm, out Texture2D face)
        {
            face = null;
            try
            {
                Type t = Type.GetType("TextureReplacer.Mapper, TextureReplacer");
                if (t == null)
                {
                    return false;
                }
                object mapper = t.GetProperty("Instance").GetValue(null, null);
                if (mapper == null)
                {
                    return false;
                }
                object look = t.GetMethod("GetAppearance").Invoke(mapper, new object[] { pcm });
                object skin = t.GetMethod("GetKerbalSkin").Invoke(mapper, new object[] { pcm, look });
                face = skin.GetType().GetField("Head").GetValue(skin) as Texture2D;
                Debug.Log("[Xenobiology] ZooKerbals: keeper " + pcm.name + " has TextureReplacer face " + skin.GetType().GetField("Name").GetValue(skin));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: no TextureReplacer face for " + pcm.name + ": " + ex.Message);
                return false;
            }
        }

        /// <summary>Start of ZooVisitors.Update: drop the models of visitors who left, hide those of hidden ones. Not
        /// hooked to ZooVisitors.OnDestroy: on a rebuild that runs after the new crowd is made.</summary>
        public static void Tick()
        {
            for (int i = figures.Count - 1; i >= 0; i--)
            {
                if (figures[i] == null || models[i] == null)
                {
                    if (models[i] != null)
                    {
                        UnityEngine.Object.Destroy(models[i]);
                    }
                    figures.RemoveAt(i);
                    models.RemoveAt(i);
                }
                else if (models[i].activeSelf && !figures[i].activeInHierarchy)
                {
                    models[i].SetActive(false);
                }
            }
        }

        /// <summary>Start of ZooVisitors.Pose: place the kerbal where its figure is and animate it from the visitor's state.</summary>
        public static void Pose(GameObject go, float pause, bool sitting, float speed, float scale, bool animate)
        {
            int n = figures.IndexOf(go);
            if (n < 0 || models[n] == null)
            {
                return;
            }
            // from the zoo's root down by hand, in small numbers (see the note on the lists above)
            Transform fig = go.transform;
            Transform group = fig.parent;
            Transform root = group.parent;
            Quaternion groupRot = root.rotation * group.localRotation;
            // the figures face -z; the model faces +z and has its feet 0.262 m below its origin
            Transform k = models[n].transform;
            Vector3 p = group.localPosition + group.localRotation * fig.localPosition;
            // The root's matrix, not root.position: this far from its parent's origin the two differ by some 0.25 m, and
            // the matrix is what the scenery is drawn with. The paving is drawn 0.05 m above the ground they walk on.
            Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
            float h = sitting ? (SeatTop + 0.118f * scale - 0.18f * scale) : (0.262f * scale + 0.05f);
            k.rotation = groupRot * fig.localRotation * Quaternion.Euler(0f, 180f, 0f);
            k.position = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * p + groupRot * new Vector3(0f, h, 0f);
            if (sitting)
            {
                // from the middle of the seat to where the back touches the bench's (0.145 m behind the middle)
                k.position += k.rotation * new Vector3(0f, 0f, 0.179f * scale - 0.145f);
            }
            k.localScale = fig.localScale;
            if (!models[n].activeSelf)
            {
                models[n].SetActive(true);
            }
            ZooKerbalHands hands = models[n].GetComponent(typeof(ZooKerbalHands)) as ZooKerbalHands;
            if (hands != null)
            {
                hands.pace = (sitting || pause > 0f) ? 0f : speed;
                hands.looking = !sitting && pause > 0f;
            }
            if (!animate)
            {
                return;
            }
            Animation a = models[n].GetComponent<Animation>();
            if (a == null)
            {
                return;
            }
            string clip;
            float rate = 1f;
            Sit(a, sitting);
            if (sitting)
            {
                clip = "docking";       // the command seat pose, under the bench's own (Sit)
            }
            else if (pause > 0f)
            {
                // looking at an exhibit: change idles every 9 s or so
                int seed = go.GetHashCode() & 0xffff;
                int pick = ((int)((Time.time + (seed % 90) * 0.1f) / 9f) + seed) % 6;
                clip = (pick == 0) ? "idle_a" : ((pick == 1) ? "idle_d" : ((pick == 2) ? "idle_f" : ((pick == 3) ? "idle_g" : "idle")));
                if (a[clip] == null || (hands != null && hands.Busy()))
                {
                    clip = "idle";
                }
            }
            else
            {
                // stock kerbals walk at 0.8 m/s and run at 2.2; small ones take more steps
                float v = speed / Mathf.Max(0.3f, scale);
                if (v > 1.75f && a["wkC_run"] != null)
                {
                    clip = "wkC_run";
                    rate = v / 2.2f;
                }
                else
                {
                    clip = "wkC_forward";
                    rate = v / 0.8f;
                }
            }
            AnimationState st = a[clip];
            if (st == null)
            {
                return;
            }
            st.speed = rate;
            a.CrossFade(clip, 0.3f);
        }

        // The bench model's seat is this high. A seated kerbal's origin is 0.122 m above its seat (times its scale; children
        // are 0.68), of which it sinks in a little; ZooVisitors.Pose has already raised the figure by 0.18 m times its scale.
        public static float SeatTop = 0.478f;

        /// <summary>The command seat pose has the feet hanging down: on a bench, with their short legs, they went through the
        /// seat. Sitting down also plays, over it, a still clip of the legs and arms: leaning back, the legs straight out, the
        /// hands in the lap.</summary>
        private static void Sit(Animation a, bool sitting)
        {
            AnimationState st = a["zooSit"];
            if (st == null)
            {
                return;
            }
            st.layer = 1;
            if (sitting)
            {
                a.CrossFade("zooSit", 0.3f);
            }
            else if (st.enabled && st.weight > 0f)
            {
                a.Blend("zooSit", 0f, 0.3f);
            }
        }

        // The bench pose: for the left and then the right side, hip, knee (two), foot, toes, upper arm, elbow (two), wrist, the
        // local rotations (x y z w). Baked from a posed kerbal; the arms' bones are not the same
        // in males and females.
        private static string SitBones = "hip01,knee_a01,knee_b01,foot01,ball01,arm01 1,elbow_a01,elbow_b01,wrist01";
        private static string SitMale = "0.0999 -0.0753 0.6784 0.7240 0.0117 0.0015 0.1260 0.9920 -0.0031 -0.0005 -0.0253 0.9997 -0.2006 -0.0209 -0.3585 0.9115 0.0000 -0.0000 -0.4658 0.8849 -0.0439 0.1500 0.3511 0.9232 0.0016 0.5689 0.3136 0.7603 0.0008 0.0399 0.0210 0.9990 -0.5850 -0.0660 -0.0517 -0.8067 -0.0737 -0.0995 -0.7251 0.6774 0.0117 0.0015 0.1279 0.9917 -0.0031 -0.0005 -0.0240 0.9997 -0.2010 -0.0221 -0.3602 0.9107 0.0000 -0.0000 -0.4658 0.8849 -0.0407 0.1485 0.3238 0.9335 0.0017 0.5755 0.3182 0.7534 0.0008 0.0399 0.0210 0.9990 0.5807 0.0583 0.0552 0.8102";
        private static string SitFemale = "0.0999 -0.0753 0.6784 0.7240 0.0117 0.0015 0.1260 0.9920 -0.0031 -0.0005 -0.0253 0.9997 -0.1869 0.0017 -0.3465 0.9192 -0.0083 -0.0159 -0.4819 0.8761 -0.2723 0.0446 0.3487 0.8957 0.1195 0.3002 0.4362 0.8399 -0.0080 0.1742 0.0953 0.9800 -0.6910 -0.0922 -0.0755 -0.7130 -0.0737 -0.0995 -0.7251 0.6774 0.0117 0.0015 0.1279 0.9917 -0.0031 -0.0005 -0.0240 0.9997 -0.1873 0.0005 -0.3482 0.9185 0.0054 -0.0234 -0.4816 0.8761 -0.2664 0.0512 0.3208 0.9075 0.0984 0.2929 0.4554 0.8350 -0.0081 0.1746 0.0956 0.9800 0.7059 0.0823 0.0811 0.6989";

        private static void AddSit(Animation a, Transform rig, string name, string pose)
        {
            string[] bones = SitBones.Split(',');
            string[] v = pose.Split(' ');
            AnimationClip c = new AnimationClip();
            c.name = name;
            c.legacy = true;
            c.wrapMode = WrapMode.Loop;
            Transform[] all = rig.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < 2 * bones.Length; i++)
            {
                string bone = ((i < bones.Length) ? "bn_l_" : "bn_r_") + bones[i % bones.Length];
                Transform t = null;
                for (int j = 0; j < all.Length; j++)
                {
                    if (all[j].name == bone)
                    {
                        t = all[j];
                    }
                }
                if (t == null)
                {
                    Debug.LogWarning("[Xenobiology] ZooKerbals: no bone " + bone + ", no bench pose");
                    return;
                }
                string path = t.name;
                for (Transform p = t.parent; p != rig; p = p.parent)
                {
                    path = p.name + "/" + path;
                }
                for (int k = 0; k < 4; k++)
                {
                    float x = float.Parse(v[i * 4 + k], System.Globalization.CultureInfo.InvariantCulture);
                    string axis = (k == 0) ? "x" : ((k == 1) ? "y" : ((k == 2) ? "z" : "w"));
                    c.SetCurve(path, typeof(Transform), "localRotation." + axis, AnimationCurve.Linear(0f, x, 1f, x));
                }
            }
            a.AddClip(c, name);
        }

        /// <summary>
        /// In place of StaticBatchingUtility.Combine in ZooFacility. Baking uses the pieces' world matrices, and it depends
        /// on the moment the scene is loaded how far the zoo is from the world's origin then: if that is still in the
        /// middle of the planet, 3000 km away, floats resolve 0.25 m there, and every piece is baked that much off, each
        /// differently: benches sunk into the ground under visitors who seem to hover, gaps in cages, lettering behind its board. So the zoo is taken to the origin, upright, while it is
        /// baked, and put back exactly where it was.
        /// </summary>
        public static void Combine(GameObject g)
        {
            Transform root = g.transform;
            while (root.parent != null && root.name != "Xenozoo")
            {
                root = root.parent;
            }
            if (root.name != "Xenozoo")
            {
                ZooModels.Tidy(g);
                StaticBatchingUtility.Combine(g);
                return;
            }
            Transform planet = root.parent;
            Vector3 pos = root.localPosition;
            Quaternion rot = root.localRotation;
            Vector3 size = root.localScale;
            Debug.Log("[Xenobiology] ZooKerbals: baking " + g.name + ", " + root.position.magnitude.ToString("N0") + " m from the world's origin");
            root.SetParent(null, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            try
            {
                ZooModels.Tidy(g);
                StaticBatchingUtility.Combine(g);
            }
            finally
            {
                root.SetParent(planet, false);
                root.localPosition = pos;
                root.localRotation = rot;
                root.localScale = size;
            }
        }

        private static GameObject Template(int sex)
        {
            if (templates[sex] != null)
            {
                return templates[sex];
            }
            if (failed[sex])
            {
                return null;
            }
            GameObject g = null;
            try
            {
                g = Build((sex == 0) ? "kerbalEVAVintage" : "kerbalEVAfemaleVintage");
                if (g == null)
                {
                    g = Build((sex == 0) ? "kerbalEVA" : "kerbalEVAfemale");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: " + ex);
            }
            failed[sex] = g == null;
            templates[sex] = g;
            Debug.Log("[Xenobiology] ZooKerbals: " + ((sex == 0) ? "male" : "female") + " visitor model " + ((g == null) ? "NOT available" : g.name) + ", " + Faces(sex).Count + " faces");
            return g;
        }

        private static GameObject Build(string part)
        {
            AvailablePart ap = PartLoader.getPartInfoByName(part);
            if (ap == null || ap.partPrefab == null)
            {
                return null;
            }
            Transform src = ap.partPrefab.transform;
            KerbalEVA eva = ap.partPrefab.GetComponent<KerbalEVA>();
            Animation anim = ap.partPrefab.GetComponent<Animation>();
            Transform rig = src.Find("globalMove01");
            Transform model = src.Find("model01");
            if (eva == null || anim == null || rig == null || model == null || anim.GetClip("wkC_forward") == null || anim.GetClip("idle") == null)
            {
                return null;
            }
            GameObject g = new GameObject("zooKerbal_" + part);
            g.SetActive(false);         // before anything is parented to it: no copied script ever wakes up
            UnityEngine.Object.DontDestroyOnLoad(g);
            Dictionary<Transform, Transform> map = new Dictionary<Transform, Transform>();
            CopyBranch(rig, g.transform, map);
            Transform m = CopyBranch(model, g.transform, map);
            // the copied skins still point at the part prefab's bones
            SkinnedMeshRenderer[] from = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < from.Length; i++)
            {
                SkinnedMeshRenderer to = map[from[i].transform].GetComponent<SkinnedMeshRenderer>();
                Transform[] bones = from[i].bones;
                for (int j = 0; j < bones.Length; j++)
                {
                    Transform b;
                    if (bones[j] != null && map.TryGetValue(bones[j], out b))
                    {
                        bones[j] = b;
                    }
                    else
                    {
                        bones[j] = null;
                    }
                }
                to.bones = bones;
                Transform rb;
                if (from[i].rootBone != null && map.TryGetValue(from[i].rootBone, out rb))
                {
                    to.rootBone = rb;
                }
            }
            Drop(eva.helmetTransform, map);
            Drop(eva.neckRingTransform, map);
            Drop(eva.JetpackTransform, map);
            // decals and the like hang on the packs: keep nothing but skinned meshes
            MeshRenderer[] loose = m.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < loose.Length; i++)
            {
                UnityEngine.Object.DestroyImmediate(loose[i].gameObject);
            }
            // ragdoll, colliders, scripts, lights
            Strip(g, 0);
            Strip(g, 1);
            Strip(g, 2);
            Solid(g, ap.partPrefab);
            Animation a = g.AddComponent<Animation>();
            a.playAutomatically = false;
            a.cullingType = AnimationCullingType.BasedOnRenderers;
            AddClip(a, anim, "idle");
            AddClip(a, anim, "idle_a");
            AddClip(a, anim, "idle_d");
            AddClip(a, anim, "idle_f");
            AddClip(a, anim, "idle_g");
            AddClip(a, anim, "wkC_forward");
            AddClip(a, anim, "wkC_run");
            AddClip(a, anim, "docking");
            bool female = part.IndexOf("female", StringComparison.Ordinal) >= 0;
            AddSit(a, g.transform, "zooSit", female ? SitFemale : SitMale);
            return g;
        }

        // The game's own kerbal collider on a zoo kerbal ("you should still add the game's
        // standard kerbal collider data I think, just in case they do accidentally hit"). The capsule of the kerbalEVA
        // part (the one on the part itself, else the largest outside the ragdoll's bones), copied with its place, on a
        // child "zooBody" on the kerbals' own layer (17, which none of the zoo's ray and overlap tests look at: those are
        // all on 15), and a kinematic rigidbody on the model so moving it every frame is cheap. The zoo's code still
        // moves them, physics does not; Apart keeps them from overlapping, with this capsule's radius.
        private static void Solid(GameObject g, Part prefab)
        {
            try
            {
                CapsuleCollider stock = prefab.GetComponent<CapsuleCollider>();
                if (stock == null)
                {
                    CapsuleCollider[] all = prefab.GetComponentsInChildren<CapsuleCollider>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i].isTrigger || all[i].GetComponent<Rigidbody>() != null || all[i].GetComponent<Joint>() != null)
                        {
                            continue;       // a ragdoll bone
                        }
                        if (stock == null || all[i].height * all[i].radius > stock.height * stock.radius)
                        {
                            stock = all[i];
                        }
                    }
                }
                GameObject body = new GameObject("zooBody");
                body.layer = 17;
                body.transform.SetParent(g.transform, false);
                CapsuleCollider c = body.AddComponent<CapsuleCollider>();
                if (stock != null)
                {
                    body.transform.localPosition = prefab.transform.InverseTransformPoint(stock.transform.position);
                    body.transform.localRotation = Quaternion.Inverse(prefab.transform.rotation) * stock.transform.rotation;
                    c.center = stock.center;
                    c.radius = stock.radius;
                    c.height = stock.height;
                    c.direction = stock.direction;
                }
                else
                {
                    c.center = new Vector3(0f, 0.1f, 0f);
                    c.radius = 0.25f;
                    c.height = 0.75f;
                    c.direction = 1;
                }
                bodyRadius = c.radius;
                Rigidbody rb = g.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                Debug.Log("[Xenobiology] ZooKerbals: " + g.name + " collider " + ((stock != null) ? "from the part (" + stock.name + ")" : "NOT found on the part, a plain capsule")
                    + ": radius " + c.radius.ToString("F3") + ", height " + c.height.ToString("F3") + ", center " + c.center.ToString("F3") + ", axis " + c.direction);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: no collider on the zoo kerbals: " + e.Message);
            }
        }
        private static float bodyRadius = 0.28f;        // the game's kerbal capsule, once a model is built

        private static Transform CopyBranch(Transform src, Transform parent, Dictionary<Transform, Transform> map)
        {
            GameObject c = UnityEngine.Object.Instantiate(src.gameObject, parent, false);
            c.name = src.name;          // the clips address bones by path
            c.SetActive(true);
            Transform[] a = src.GetComponentsInChildren<Transform>(true);
            Transform[] b = c.GetComponentsInChildren<Transform>(true);
            if (a.Length != b.Length)
            {
                throw new Exception("kerbal copy has " + b.Length + " transforms instead of " + a.Length);
            }
            for (int i = 0; i < a.Length; i++)
            {
                map[a[i]] = b[i];
            }
            return c.transform;
        }

        private static void Drop(Transform original, Dictionary<Transform, Transform> map)
        {
            Transform c;
            if (original != null && map.TryGetValue(original, out c) && c != null)
            {
                UnityEngine.Object.DestroyImmediate(c.gameObject);
            }
        }

        // joints need their rigidbodies, so they go first
        private static void Strip(GameObject g, int pass)
        {
            Component[] all = g.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Component c = all[i];
                if (c == null || c is Transform || c is SkinnedMeshRenderer)
                {
                    continue;
                }
                if ((pass == 0 && c is Joint) || (pass == 1 && c is Rigidbody) || pass == 2)
                {
                    UnityEngine.Object.DestroyImmediate(c);
                }
            }
        }

        private static void AddClip(Animation to, Animation from, string name)
        {
            AnimationClip c = from.GetClip(name);
            if (c != null)
            {
                to.AddClip(c, name);
                to[name].wrapMode = WrapMode.Loop;
            }
        }

        // ---- TextureReplacer's faces: GameData/TextureReplacer/Skins/**/<name>.m or .f/kerbalHead ------------------
        private static List<Texture2D> Faces(int sex)
        {
            if (faces == null)
            {
                faces = new List<Texture2D>[2];
                faces[0] = new List<Texture2D>();
                faces[1] = new List<Texture2D>();
                List<GameDatabase.TextureInfo> db = GameDatabase.Instance.databaseTexture;
                for (int i = 0; i < db.Count; i++)
                {
                    GameDatabase.TextureInfo ti = db[i];
                    if (ti == null || ti.name == null || ti.texture == null || !ti.name.StartsWith("TextureReplacer/Skins/"))
                    {
                        continue;
                    }
                    int slash = ti.name.LastIndexOf('/');
                    string file = ti.name.Substring(slash + 1);
                    string dir = ti.name.Substring(0, slash);
                    int dot = dir.LastIndexOf('.');
                    if (dot < dir.LastIndexOf('/') || (file != "kerbalHead" && file != "kerbalGirl_06_BaseColor"))
                    {
                        continue;
                    }
                    string flags = dir.Substring(dot + 1);
                    if (flags.IndexOf('x') >= 0 || flags.IndexOf('e') >= 0)
                    {
                        continue;       // excluded from random use, or made for a head without eyes
                    }
                    faces[(flags.IndexOf('f') >= 0) ? 1 : 0].Add(ti.texture);
                }
            }
            return faces[sex];
        }

        private static Texture2D Face(int sex)
        {
            List<Texture2D> l = Faces(sex);
            return (l.Count == 0) ? null : l[UnityEngine.Random.Range(0, l.Count)];
        }

        private static Material FaceMaterial(Texture2D face, Material basis)
        {
            Material m;
            if (!faceMats.TryGetValue(face, out m) || m == null)
            {
                m = new Material(basis);
                m.mainTexture = face;
                faceMats[face] = m;
            }
            return m;
        }

        /// <summary>The wanted Vintage suit (color 0 orange, 1 brown, 2 blue) from the game's own suit list; null (keep the
        /// model's own) if it is not there.</summary>
        private static Material Suit(int sex, int color, Material basis)
        {
            int n = sex + color * 2;
            if (!suitTried[n])
            {
                suitTried[n] = true;
                string id = ((sex == 0) ? "vintage_male_" : "vintage_female_") + color;
                SuitCombos sc = GameDatabase.Instance.GetComponent<SuitCombos>();
                SuitCombo combo = (sc == null) ? null : sc.GetCombo(id);
                if (combo != null && combo.defaultSuitTexture != null && templates[sex].name.EndsWith("Vintage"))
                {
                    suits[n] = new Material(basis);
                    suits[n].mainTexture = combo.defaultSuitTexture;
                }
                Debug.Log("[Xenobiology] ZooKerbals: suit " + id + " " + ((suits[n] == null) ? "not found" : suits[n].mainTexture.name));
            }
            return suits[n];
        }

        // ---- the crowd ------------------------------------------------------------------
        // ZooScenario's and ZooVisitors' members are reached by name here.

        /// <summary>
        /// End of ZooScenario.OnLoad (every game and scene load) and start of ZooVisitors.Init: the attendance. The mod works
        /// it out only in its tick, every 0.05 day (72 game minutes here); until then visitorsPerDay is 0, the zoo window
        /// says nothing of visitors and the walkers are kept at the minimum. Money is not touched: the tick computes it
        /// again before it charges anything, and the Bureaucracy bridge asks Attendance() itself.
        /// </summary>
        public static void Attendance(object scenario)
        {
            if (scenario == null)
            {
                return;
            }
            try
            {
                Type t = scenario.GetType();
                System.Reflection.FieldInfo per = t.GetField("visitorsPerDay");
                System.Reflection.FieldInfo on = t.GetField("visitorsEnabled");
                System.Reflection.MethodInfo m = t.GetMethod("Attendance", Type.EmptyTypes);
                if (per == null || on == null || m == null)
                {
                    return;
                }
                double n = (bool)on.GetValue(scenario) ? (double)m.Invoke(scenario, null) : 0.0;
                if (double.IsNaN(n) || double.IsInfinity(n) || n < 0.0)
                {
                    n = 0.0;
                }
                per.SetValue(scenario, n);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: attendance not worked out on load: " + e.Message);
            }
        }

        /// <summary>
        /// ZooVisitors.Init, the loop that puts visitors anywhere on the grounds when the zoo is built: one for every twenty
        /// visitors a day, rounded (a hundred at first), but never more than the zoo keeps on its grounds at this hour (fewer at
        /// night). The rest come in through the gate as before.
        /// </summary>
        public static int FirstCrowd(int target, object scenario)
        {
            double perDay = 0.0;
            if (scenario != null)
            {
                System.Reflection.FieldInfo per = scenario.GetType().GetField("visitorsPerDay");
                if (per != null)
                {
                    perDay = (double)per.GetValue(scenario);
                }
            }
            int n = (int)Math.Floor(perDay / 20.0 + 0.5);
            if (n > target)
            {
                n = target;
            }
            if (n < 0)
            {
                n = 0;
            }
            if (Time.frameCount != loggedFrame)
            {
                loggedFrame = Time.frameCount;      // once per build of the zoo, not once per pass of the loop
                Debug.Log("[Xenobiology] ZooKerbals: " + perDay.ToString("F0") + " visitors a day, " + n + " on the grounds at once (the zoo keeps " + target + ")");
            }
            return n;
        }
        private static int loggedFrame = -1;

        /// <summary>
        /// ZooVisitors.Distract, the chance that a passing visitor stops at an exhibit's sign (0.6 in the mod): a tenth of
        /// that at an empty enclosure or a building site. A stop looks at its enclosure's middle.
        /// </summary>
        public static double StopChance(Vector4 stop)
        {
            Refresh();
            if (occupied == null)
            {
                return 0.6;         // not found out: as the mod has it
            }
            return Full(stop) ? 0.6 : 0.06;
        }
        private static List<Vector2> occupied;
        private static float occupiedAt;

        private static bool Full(Vector4 stop)
        {
            for (int i = 0; i < occupied.Count; i++)
            {
                if (Mathf.Abs(occupied[i].x - stop.z) < 0.05f && Mathf.Abs(occupied[i].y - stop.w) < 0.05f)
                {
                    return true;
                }
            }
            return false;
        }

        // the occupied enclosures, found again every 2 s; what lies ahead of each turning is worked out again with them
        private static void Refresh()
        {
            if (Time.time >= occupiedAt || Time.time < occupiedAt - 3f)
            {
                occupiedAt = Time.time + 2f;
                FindOccupied();
                ahead.Clear();
                stopNode = null;
                toAnimals = null;
            }
        }

        /// <summary>
        /// ZooVisitors.NextNode, where a strolling visitor picks the next path at a junction (rng.Next(count) in the mod):
        /// a path whose way ahead (45 m along the paths) has signs of empty enclosures or building sites and none of
        /// enclosures with animals is taken a tenth as often as the others; still taken now and then, and
        /// never avoided when it leads nearer to an enclosure with animals.
        /// </summary>
        public static int Pick(System.Random rng, int count, List<KeyValuePair<int, float>> choices, int at, List<Vector2> nodes, List<List<KeyValuePair<int, float>>> adj, List<Vector4> stops)
        {
            if (count <= 1 || choices == null || choices.Count != count || nodes == null || adj == null || stops == null || at < 0 || at >= nodes.Count)
            {
                return rng.Next(count);
            }
            Refresh();
            if (occupied == null)
            {
                return rng.Next(count);
            }
            if (nodes != graph || stopNode == null || stopNode.Length != stops.Count)
            {
                graph = nodes;
                ahead.Clear();
                Signs(nodes, stops);
                toAnimals = null;
            }
            if (toAnimals == null || toAnimals.Length != nodes.Count)
            {
                ToAnimals(nodes, adj);
            }
            double[] w = new double[count];
            double total = 0.0;
            for (int i = 0; i < count; i++)
            {
                int b = choices[i].Key;
                // never kept from the animals: a path that brings the visitor nearer to an enclosure with animals is taken
                // as often as any (the empty ones may lie on the way; the test saw the animals lose visitors without this)
                bool nearer = b >= 0 && b < nodes.Count && toAnimals[b] < toAnimals[at] - 0.01f;
                w[i] = nearer ? 1.0 : Ahead(at, b, nodes, adj);
                total += w[i];
            }
            double r = rng.NextDouble() * total;
            for (int i = 0; i < count; i++)
            {
                r -= w[i];
                if (r < 0.0)
                {
                    return i;
                }
            }
            return count - 1;
        }
        private static List<Vector2> graph;
        private static Dictionary<long, double> ahead = new Dictionary<long, double>();
        private static int[] stopNode;          // the junction nearest each sign
        private static bool[] stopFull;
        private static float[] toAnimals;       // along the paths from each junction to the nearest sign of an occupied enclosure

        private static void ToAnimals(List<Vector2> nodes, List<List<KeyValuePair<int, float>>> adj)
        {
            int n = nodes.Count;
            float[] dist = new float[n];
            bool[] done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                dist[i] = float.MaxValue;
            }
            for (int s = 0; s < stopNode.Length; s++)
            {
                if (stopFull[s] && stopNode[s] >= 0)
                {
                    dist[stopNode[s]] = 0f;
                }
            }
            while (true)
            {
                int c = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && dist[i] < float.MaxValue && (c < 0 || dist[i] < dist[c]))
                    {
                        c = i;
                    }
                }
                if (c < 0)
                {
                    break;
                }
                done[c] = true;
                List<KeyValuePair<int, float>> next = adj[c];
                for (int j = 0; j < next.Count; j++)
                {
                    int o = next[j].Key;
                    if (o >= 0 && o < n && !done[o])
                    {
                        float d = dist[c] + (nodes[o] - nodes[c]).magnitude;
                        if (d < dist[o])
                        {
                            dist[o] = d;
                        }
                    }
                }
            }
            toAnimals = dist;
        }

        private static void Signs(List<Vector2> nodes, List<Vector4> stops)
        {
            stopNode = new int[stops.Count];
            stopFull = new bool[stops.Count];
            for (int s = 0; s < stops.Count; s++)
            {
                Vector2 p = new Vector2(stops[s].x, stops[s].y);
                int best = -1;
                float d = float.MaxValue;
                for (int n = 0; n < nodes.Count; n++)
                {
                    float e = (nodes[n] - p).sqrMagnitude;
                    if (e < d)
                    {
                        d = e;
                        best = n;
                    }
                }
                stopNode[s] = best;
                stopFull[s] = Full(stops[s]);
            }
        }

        // 0.1 if what lies within 45 m beyond the turning from at to b, not back through at, has signs of empty
        // enclosures only; 1 otherwise (signs of animals, or no signs at all: a plaza, a path on)
        private static double Ahead(int at, int b, List<Vector2> nodes, List<List<KeyValuePair<int, float>>> adj)
        {
            long key = (long)at * 100000L + b;
            double known;
            if (ahead.TryGetValue(key, out known))
            {
                return known;
            }
            int n = nodes.Count;
            float[] dist = new float[n];
            bool[] done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                dist[i] = float.MaxValue;
            }
            dist[b] = (nodes[b] - nodes[at]).magnitude;
            done[at] = true;            // not back through where the visitor stands
            bool any = false, full = false, empty = false;
            while (true)
            {
                int c = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!done[i] && dist[i] <= 45f && (c < 0 || dist[i] < dist[c]))
                    {
                        c = i;
                    }
                }
                if (c < 0)
                {
                    break;
                }
                done[c] = true;
                for (int s = 0; s < stopNode.Length; s++)
                {
                    if (stopNode[s] == c)
                    {
                        any = true;
                        if (stopFull[s])
                        {
                            full = true;
                        }
                        else
                        {
                            empty = true;
                        }
                    }
                }
                List<KeyValuePair<int, float>> next = adj[c];
                for (int j = 0; j < next.Count; j++)
                {
                    int o = next[j].Key;
                    if (o >= 0 && o < n && !done[o])
                    {
                        float d = dist[c] + (nodes[o] - nodes[c]).magnitude;
                        if (d < dist[o])
                        {
                            dist[o] = d;
                        }
                    }
                }
            }
            double weight = (any && empty && !full) ? 0.1 : 1.0;
            ahead[key] = weight;
            return weight;
        }

        // the middles of the enclosures that have an animal on show (not one in quarantine)
        private static void FindOccupied()
        {
            try
            {
                System.Reflection.Assembly mod = typeof(ZooKerbals).Assembly;
                object facility = Instance(mod, "Xenobiology.ZooFacility");
                object scenario = Instance(mod, "Xenobiology.ZooScenario");
                if (facility == null || scenario == null)
                {
                    occupied = null;
                    return;
                }
                HashSet<string> shown = new HashSet<string>();
                System.Collections.IEnumerable residents = scenario.GetType().GetField("Residents").GetValue(scenario) as System.Collections.IEnumerable;
                foreach (object r in residents)
                {
                    string pen = r.GetType().GetField("enclosure").GetValue(r) as string;
                    if (!string.IsNullOrEmpty(pen))
                    {
                        shown.Add(pen);
                    }
                }
                List<Vector2> found = new List<Vector2>();
                System.Collections.IDictionary pens = facility.GetType().GetField("pens").GetValue(facility) as System.Collections.IDictionary;
                foreach (System.Collections.DictionaryEntry e in pens)
                {
                    if (shown.Contains((string)e.Key))
                    {
                        Type pt = e.Value.GetType();
                        found.Add(new Vector2((float)(double)pt.GetField("cx").GetValue(e.Value), (float)(double)pt.GetField("cz").GetValue(e.Value)));
                    }
                }
                occupied = found;
            }
            catch (Exception e)
            {
                occupied = null;
                Debug.LogWarning("[Xenobiology] ZooKerbals: occupied enclosures not found: " + e.Message);
            }
        }

        // ---- signposts --------------------------------------------------------------------

        /// <summary>End of ZooFacility.SignSpot (every return): where an enclosure's sign stands, in the zoo's frame.</summary>
        public static void SignAt(string id, float x, float z)
        {
            if (id != null)
            {
                if (!Built(EnclosureOf(id)))
                {
                    exhibitSigns.Remove(id);        // no sign there (SignHidden): signposts and lamp-posts need not keep clear
                    return;
                }
                exhibitSigns[id] = new Vector2(x, z);
            }
        }

        // ---- no signs for exhibits that are not built ----------------------------------------
        // The mod put an "Under construction" sign at every exhibit above the zoo's level and named them on the
        // signposts. Now signs are removed if the exhibit is not in the zoo's present inventory (that level does not
        // have it fully built), and a junction whose signpost loses every arm gets a lamp-post instead.

        /// <summary>Start of ZooSigns.Build: true = no sign (and no hologram) for this exhibit, the zoo has not built it.</summary>
        public static bool SignHidden(object def)
        {
            return !Built(def);
        }

        // ZooScenario.Unlocked(def): the zoo's level has the exhibit. True when it cannot be told.
        private static bool Built(object def)
        {
            try
            {
                object scen = Instance(typeof(ZooKerbals).Assembly, "Xenobiology.ZooScenario");
                if (def == null || scen == null)
                {
                    return true;
                }
                return (bool)scen.GetType().GetMethod("Unlocked").Invoke(scen, new object[] { def });
            }
            catch (Exception)
            {
                return true;
            }
        }

        private static System.Collections.IList Enclosures()
        {
            Type defs = typeof(ZooKerbals).Assembly.GetType("Xenobiology.ZooDefs");
            object f = (defs == null) ? null : defs.GetField("Facility").GetValue(null);
            return (f == null) ? null : f.GetType().GetField("enclosures").GetValue(f) as System.Collections.IList;
        }

        private static object EnclosureOf(string id)
        {
            try
            {
                System.Collections.IList all = Enclosures();
                for (int i = 0; all != null && i < all.Count; i++)
                {
                    if ((string)all[i].GetType().GetField("id").GetValue(all[i]) == id)
                    {
                        return all[i];
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        // The names ZooWayfinding.Landmarks gives exhibits (a wedge's wing, "Hagenbeck Panorama", else the display name;
        // none for the sea pen or exhibits inside buildings) of which no exhibit is built.
        private static HashSet<string> UnbuiltNames()
        {
            HashSet<string> built = new HashSet<string>();
            HashSet<string> unbuilt = new HashSet<string>();
            System.Collections.IList all = Enclosures();
            for (int i = 0; all != null && i < all.Count; i++)
            {
                object e = all[i];
                Type t = e.GetType();
                if (t.GetField("kind").GetValue(e).ToString() == "SeaPen" || !string.IsNullOrEmpty((string)t.GetField("building").GetValue(e)))
                {
                    continue;
                }
                string wing = (string)t.GetField("wing").GetValue(e);
                bool wedge = (bool)t.GetProperty("Wedge").GetValue(e, null);
                string name = wedge ? wing : ((wing == "Panorama") ? "Hagenbeck Panorama" : (string)t.GetField("displayName").GetValue(e));
                if (name == null)
                {
                    continue;
                }
                (Built(e) ? built : unbuilt).Add(name);
            }
            unbuilt.ExceptWith(built);
            return unbuilt;
        }

        /// <summary>
        /// ZooWayfinding.Fingerpost, the landmarks it chooses from: without the exhibits that are not built, the rest by
        /// the paths (WalkedPaths). When none is left in the fingerpost's reach (14-250 m; the mod then builds no post)
        /// the junction is remembered for a lamp-post (LampPosts).
        /// </summary>
        public static object Walked(object marks, Vector2 at, object grounds)
        {
            List<string> before = null;         // the arms it would have had with every exhibit named
            try
            {
                System.Collections.IList list = marks as System.Collections.IList;
                if (list != null && list.Count > 0)
                {
                    System.Collections.IList all = (System.Collections.IList)Activator.CreateInstance(list.GetType());
                    for (int k = 0; k < list.Count; k++)
                    {
                        all.Add(list[k]);
                    }
                    before = Arms(WalkedPaths(all, at, grounds) as System.Collections.IList, at);
                    HashSet<string> gone = UnbuiltNames();
                    System.Reflection.FieldInfo fn = list[0].GetType().GetField("name");
                    for (int k = list.Count - 1; k >= 0 && gone.Count > 0; k--)
                    {
                        string name = (string)fn.GetValue(list[k]);
                        if (name != null && gone.Contains(name))
                        {
                            list.RemoveAt(k);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: signposts still name exhibits not built: " + e.Message);
            }
            object result = WalkedPaths(marks, at, grounds);
            try
            {
                List<string> after = Arms(result as System.Collections.IList, at);
                if (after.Count == 0)
                {
                    bare.Add(at);
                }
                if (before != null && before.Count > 0)
                {
                    postsNamed++;
                    string was = string.Join(", ", before.ToArray());
                    string now = string.Join(", ", after.ToArray());
                    if (after.Count == 0)
                    {
                        postsEmptied++;
                        Debug.Log("[Xenobiology] ZooKerbals: signpost at " + at.ToString("F0") + " has nothing built to name (was: " + was + "): a lamp-post");
                    }
                    else if (after.Count < before.Count)
                    {
                        postsFewer++;
                        Debug.Log("[Xenobiology] ZooKerbals: signpost at " + at.ToString("F0") + " loses " + (before.Count - after.Count) + " arm(s): " + now + " (was: " + was + ")");
                    }
                    else if (was != now)
                    {
                        postsRenamed++;
                        Debug.Log("[Xenobiology] ZooKerbals: signpost at " + at.ToString("F0") + " names other places: " + now + " (was: " + was + ")");
                    }
                }
            }
            catch (Exception)
            {
            }
            return result;
        }
        private static int postsNamed, postsEmptied, postsFewer, postsRenamed;

        // The arms ZooWayfinding.Fingerpost makes of these landmarks (its own rules: nearest first, 14-250 m, no name
        // twice, at least 40 degrees from the arms already chosen, three at most).
        private static List<string> Arms(System.Collections.IList list, Vector2 at)
        {
            List<string> names = new List<string>();
            if (list == null || list.Count == 0)
            {
                return names;
            }
            System.Reflection.FieldInfo fp = list[0].GetType().GetField("p");
            System.Reflection.FieldInfo fn = list[0].GetType().GetField("name");
            Vector2[] at2 = new Vector2[list.Count];
            string[] name = new string[list.Count];
            float[] keys = new float[list.Count];
            int[] order = new int[list.Count];
            for (int k = 0; k < list.Count; k++)
            {
                at2[k] = (Vector2)fp.GetValue(list[k]);
                name[k] = (string)fn.GetValue(list[k]);
                keys[k] = (at2[k] - at).sqrMagnitude + k * 1e-6f;       // as OrderBy: equal distances stay in order
                order[k] = k;
            }
            Array.Sort(keys, order);
            List<float> angles = new List<float>();
            for (int o = 0; o < order.Length && names.Count < 3; o++)
            {
                int k = order[o];
                float d = (at2[k] - at).magnitude;
                if (d < 14f || d > 250f || names.Contains(name[k]))
                {
                    continue;
                }
                float a = Mathf.Atan2(at2[k].x - at.x, at2[k].y - at.y) * 57.29578f;
                bool close = false;
                for (int q = 0; q < angles.Count; q++)
                {
                    close |= Mathf.Abs(Mathf.DeltaAngle(a, angles[q])) < 40f;
                }
                if (!close)
                {
                    names.Add(name[k]);
                    angles.Add(a);
                }
            }
            return names;
        }
        private static List<Vector2> bare = new List<Vector2>();     // junctions whose signpost has nothing to name
        private static Dictionary<string, Vector2> exhibitSigns = new Dictionary<string, Vector2>();

        /// <summary>
        /// ZooWayfinding.Fingerpost, the landmarks it chooses from (signposts give the distance
        /// along the paths and point the way the paths go, not as the crow flies). The mod's fingerpost keeps its own
        /// rules (the nearest three, 14-250 m along the paths (it was 180 as the crow flies), at least 40 degrees apart, so
        /// one per path leaving the junction, distance rounded to 5 m), but each landmark it
        /// is given is moved to a point along the first path leaving the junction on the shortest walk there, at the
        /// length of that walk: the walk graph of the paths (ZooGrounds.BuildWalkGraph), shortest walks from the junction,
        /// and for each landmark the walk along the paths to the point of them best placed for it (within 10 m of the
        /// nearest: a building is reached at its door, which need not be on the side nearest a path),
        /// plus the step from there: to an exhibit's sign where it has one (SignAt), else to the landmark itself. (A first
        /// try let the last step be any length, so the junction itself won for anything near and the arm pointed across
        /// the grass.) A landmark no walk reaches is left out. marks is the List of ZooWayfinding.Mark (name, p) from
        /// Landmarks(); grounds the ZooGrounds.
        /// </summary>
        private static object WalkedPaths(object marks, Vector2 at, object grounds)
        {
            try
            {
                System.Collections.IList list = marks as System.Collections.IList;
                if (list == null || list.Count == 0 || grounds == null)
                {
                    return marks;
                }
                if (!ReferenceEquals(grounds, walkFor) || walkNodes == null)
                {
                    object graph = grounds.GetType().GetMethod("BuildWalkGraph").Invoke(grounds, null);
                    walkNodes = (List<Vector2>)graph.GetType().GetField("nodes").GetValue(graph);
                    walkAdj = (List<List<KeyValuePair<int, float>>>)graph.GetType().GetField("adj").GetValue(graph);
                    walkFor = grounds;
                    signOfName = SignsByName();
                }
                List<Vector2> nodes = walkNodes;
                List<List<KeyValuePair<int, float>>> adj = walkAdj;
                // shortest walks from the junction. The mod leaves several nodes within a few meters at a junction (where a
                // ring meets a path its own node and the path's stay apart), so the walk starts from every node within 4 m
                // of the fingerpost, each at its own distance: starting from the nearest alone, a walk could begin with a
                // 2 m step the wrong way and the arm pointed back up the path (the Exit arm by the gate pointed north).
                float[] dist = new float[nodes.Count];
                int[] prev = new int[nodes.Count];
                bool[] done = new bool[nodes.Count];
                bool any = false;
                for (int i = 0; i < nodes.Count; i++)
                {
                    float d = (nodes[i] - at).magnitude;
                    dist[i] = (d < 4f && adj[i].Count > 0) ? d : float.MaxValue;
                    prev[i] = -1;
                    any |= dist[i] < float.MaxValue;
                }
                if (!any)
                {
                    return marks;
                }
                for (int round = 0; round < nodes.Count; round++)
                {
                    int u = -1;
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        if (!done[i] && dist[i] < float.MaxValue && (u < 0 || dist[i] < dist[u]))
                        {
                            u = i;
                        }
                    }
                    if (u < 0)
                    {
                        break;
                    }
                    done[u] = true;
                    for (int e = 0; e < adj[u].Count; e++)
                    {
                        int v = adj[u][e].Key;
                        float nd = dist[u] + (nodes[v] - nodes[u]).magnitude;
                        if (nd < dist[v])
                        {
                            dist[v] = nd;
                            prev[v] = u;
                        }
                    }
                }
                Type mt = list[0].GetType();
                System.Reflection.FieldInfo fp = mt.GetField("p");
                System.Reflection.FieldInfo fn = mt.GetField("name");
                for (int k = 0; k < list.Count; k++)
                {
                    object m = list[k];
                    string name = (string)fn.GetValue(m);
                    Vector2 target = (Vector2)fp.GetValue(m);
                    Vector2 sign;
                    if (name != null && signOfName.TryGetValue(name, out sign))
                    {
                        target = sign;
                    }
                    // the paths' nearest approach to it, and the shortest walk to there
                    float offMin = float.MaxValue;
                    for (int a = 0; a < nodes.Count; a++)
                    {
                        if (dist[a] == float.MaxValue)
                        {
                            continue;
                        }
                        for (int e = 0; e < adj[a].Count; e++)
                        {
                            float off = (Closest(nodes[a], nodes[adj[a][e].Key], target) - target).magnitude;
                            if (off < offMin)
                            {
                                offMin = off;
                            }
                        }
                    }
                    float cost = float.MaxValue;
                    int via = -1;
                    Vector2 reach = target;
                    for (int a = 0; a < nodes.Count; a++)
                    {
                        if (dist[a] == float.MaxValue)
                        {
                            continue;
                        }
                        for (int e = 0; e < adj[a].Count; e++)
                        {
                            int b = adj[a][e].Key;
                            Vector2 pt = Closest(nodes[a], nodes[b], target);
                            float off = (pt - target).magnitude;
                            if (off > offMin + 10f)
                            {
                                continue;
                            }
                            // walk to a, then along a-b to the point
                            float c = dist[a] + (pt - nodes[a]).magnitude + off;
                            if (c < cost)
                            {
                                cost = c;
                                via = a;
                                reach = pt;
                            }
                        }
                    }
                    if (cost == float.MaxValue)
                    {
                        cost = 1e6f;            // no walk there: out of the fingerpost's reach
                    }
                    // the arm points along the walk: at its first point at least 8 m from the fingerpost (past the
                    // junction's own nodes), else at the landmark
                    Vector2 way = target - at;
                    if (via >= 0)
                    {
                        List<Vector2> route = new List<Vector2>();
                        for (int n = via; n >= 0 && route.Count <= nodes.Count; n = prev[n])
                        {
                            route.Insert(0, nodes[n]);
                        }
                        route.Add(reach);
                        route.Add(target);
                        for (int r = 0; r < route.Count; r++)
                        {
                            if ((route[r] - at).sqrMagnitude >= 64f)
                            {
                                way = route[r] - at;
                                break;
                            }
                        }
                    }
                    if (way.sqrMagnitude < 1e-6f)
                    {
                        way = Vector2.up;
                    }
                    fp.SetValue(m, at + way.normalized * cost);
                    list[k] = m;
                }
                return marks;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: signposts left as the crow flies: " + e.Message);
                return marks;
            }
        }
        private static Vector2 Closest(Vector2 a, Vector2 b, Vector2 p)
        {
            Vector2 d = b - a;
            float t = (d.sqrMagnitude < 1e-6f) ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude);
            return a + d * t;
        }
        private static object walkFor;
        private static List<Vector2> walkNodes;
        private static List<List<KeyValuePair<int, float>>> walkAdj;
        private static Dictionary<string, Vector2> signOfName = new Dictionary<string, Vector2>();

        // exhibits' display names to where their signs stand (the fingerposts name exhibits by display name)
        private static Dictionary<string, Vector2> SignsByName()
        {
            Dictionary<string, Vector2> byName = new Dictionary<string, Vector2>();
            Type defs = typeof(ZooKerbals).Assembly.GetType("Xenobiology.ZooDefs");
            object f = (defs == null) ? null : defs.GetField("Facility").GetValue(null);
            System.Collections.IList all = (f == null) ? null : f.GetType().GetField("enclosures").GetValue(f) as System.Collections.IList;
            if (all == null)
            {
                return byName;
            }
            for (int i = 0; i < all.Count; i++)
            {
                object e = all[i];
                string id = (string)e.GetType().GetField("id").GetValue(e);
                string name = (string)e.GetType().GetField("displayName").GetValue(e);
                Vector2 spot;
                if (id != null && name != null && exhibitSigns.TryGetValue(id, out spot) && !byName.ContainsKey(name))
                {
                    byName.Add(name, spot);
                }
            }
            return byName;
        }

        /// <summary>
        /// Start of ZooFacility.SignSpot: an exhibit's sign stands where GameData/Xenobiology/Patches/XenozooSigns.cfg puts it
        /// (XENOZOO_SIGN_SPOTS, SIGN nodes: id, x, z, yaw; the zoo's own frame), if it names that exhibit (the Cloud and Twilight Domes had their signs on their inner sides, 12-13 m from any walkway, and
        /// visitors stop only within 5 m; the same cfg turns those domes round so their airlocks face away from the main
        /// path, and their signs stand on the side facing it). True with the place; false for any other exhibit (the mod
        /// decides, as before). An indoor exhibit's display (the mod's lectern) stands on the side facing its hall's walk
        /// (IndoorDisplay).
        /// </summary>
        public static bool SignOverride(object pen, out float x, out float z, out float yaw)
        {
            x = 0f;
            z = 0f;
            yaw = 0f;
            try
            {
                object def = (pen == null) ? null : pen.GetType().GetField("def").GetValue(pen);
                string id = (def == null) ? null : (string)def.GetType().GetField("id").GetValue(def);
                if (id == null || GameDatabase.Instance == null)
                {
                    return false;
                }
                ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_SIGN_SPOTS");
                for (int c = 0; c < cfg.Length; c++)
                {
                    ConfigNode[] signs = cfg[c].GetNodes("SIGN");
                    for (int i = 0; i < signs.Length; i++)
                    {
                        if (signs[i].GetValue("id") != id)
                        {
                            continue;
                        }
                        x = Num(signs[i], "x");
                        z = Num(signs[i], "z");
                        string y = signs[i].GetValue("yaw");
                        yaw = (y == null) ? 0f : float.Parse(y, System.Globalization.CultureInfo.InvariantCulture);
                        return true;
                    }
                }
                return IndoorDisplay(def, id, out x, out z, out yaw);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: a sign's place in XenozooSigns.cfg not read: " + e.Message);
            }
            return false;
        }

        // An indoor exhibit's display (several faced away from the visitors). The mod puts the
        // lectern of every tank, vivarium and nocturnal house 0.9 m off its south side facing south; the Aquarium Hall's
        // tanks and the Insectarium's south cases stand south of their hall's walk (XENOZOO_INDOOR_WALKS), so theirs faced
        // the back wall. Here it stands off the side facing the nearest walk of its hall, turned to it: 0.9 m off, or less
        // where the walk is close (the Insectarium's walk runs between two rows of cases 2.7 m apart; the lectern
        // stands no nearer than 0.45 m, so its base clears the glass, and leaves 0.9 m to the walk's line where it can).
        private static bool IndoorDisplay(object def, string id, out float x, out float z, out float yaw)
        {
            x = 0f;
            z = 0f;
            yaw = 0f;
            Type t = def.GetType();
            string building = (string)t.GetField("building").GetValue(def);
            string kind = t.GetField("kind").GetValue(def).ToString();
            if (string.IsNullOrEmpty(building) || (kind != "Tank" && kind != "Vivarium" && kind != "Nocturnal"))
            {
                return false;
            }
            float ex = Convert.ToSingle(t.GetField("x").GetValue(def));
            float ez = Convert.ToSingle(t.GetField("z").GetValue(def));
            float hw = Convert.ToSingle(t.GetField("width").GetValue(def)) * 0.5f;
            float hl = Convert.ToSingle(t.GetField("length").GetValue(def)) * 0.5f;
            Vector2 c = new Vector2(ex, ez);
            Vector2 best = Vector2.zero;
            float near = float.MaxValue;
            ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_INDOOR_WALKS");
            for (int k = 0; k < cfg.Length; k++)
            {
                ConfigNode[] walks = cfg[k].GetNodes("WALK");
                for (int i = 0; i < walks.Length; i++)
                {
                    if (walks[i].GetValue("building") != building)
                    {
                        continue;
                    }
                    Vector2 q = Closest(new Vector2(Num(walks[i], "x0"), Num(walks[i], "z0")),
                        new Vector2(Num(walks[i], "x1"), Num(walks[i], "z1")), c);
                    float d = (q - c).magnitude;
                    if (d < near)
                    {
                        near = d;
                        best = q;
                    }
                }
            }
            if (near == float.MaxValue)
            {
                return false;           // no walk in its hall: the mod's place
            }
            Vector2 to = best - c;
            // the side facing the walk: north or south unless the walk passes beside it
            bool ns = Mathf.Abs(to.y) - hl >= Mathf.Abs(to.x) - hw;
            float s = ns ? Mathf.Sign(to.y) : Mathf.Sign(to.x);
            float gap = ns ? Mathf.Abs(to.y) - hl : Mathf.Abs(to.x) - hw;
            float off = Mathf.Clamp(gap - 0.9f, 0.45f, 0.9f);
            if (ns)
            {
                x = ex;
                z = ez + s * (hl + off);
                yaw = (s < 0f) ? 0f : 180f;
            }
            else
            {
                x = ex + s * (hw + off);
                z = ez;
                yaw = (s < 0f) ? 90f : -90f;
            }
            Debug.Log("[Xenobiology] ZooKerbals: " + id + "'s display faces its hall's walk, at " + x.ToString("F2") + ", "
                + z.ToString("F2") + " yaw " + yaw.ToString("F0"));
            return true;
        }

        /// <summary>
        /// ZooWayfinding.Build, the junctions that get a signpost (fingerpost): none within 5 m of an exhibit's sign or
        /// 15 m of another signpost, both strictly less (they stood in each other's way and said the same;
        /// first 15 m from exhibit signs and map boards, then 5 m from exhibit signs only: map boards and other signs do
        /// not count). Of two signposts too close together the one nearer an exhibit goes first: they are kept farthest
        /// from the exhibits first. The signs are placed before the wayfinding (ZooFacility.Build: BuildSigns, then
        /// ZooWayfinding).
        /// </summary>
        public static IEnumerable<Vector2> Signposts(IEnumerable<Vector2> plazas, Vector2[] maps)
        {
            List<Vector2> all = new List<Vector2>(plazas);
            List<Vector2> fixedSigns = new List<Vector2>(exhibitSigns.Values);
            List<Vector2> free = new List<Vector2>();
            List<float> fromExhibit = new List<float>();
            int byExhibit = 0;
            for (int i = 0; i < all.Count; i++)
            {
                float near = Nearest(all[i], fixedSigns);
                if (near < 5f)
                {
                    byExhibit++;
                    continue;
                }
                free.Add(all[i]);
                fromExhibit.Add(near);
            }
            Vector2[] order = free.ToArray();
            float[] keys = new float[order.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = -fromExhibit[i];          // farthest from an exhibit first
            }
            Array.Sort(keys, order);
            List<Vector2> kept = new List<Vector2>();
            int bySignpost = 0;
            for (int i = 0; i < order.Length; i++)
            {
                if (Nearest(order[i], kept) < 15f)
                {
                    bySignpost++;
                    continue;
                }
                kept.Add(order[i]);
            }
            // the junctions that lost their signpost get a lamp-post instead (LampPosts), where there is room for one
            dropped.Clear();
            bare.Clear();
            postsNamed = postsEmptied = postsFewer = postsRenamed = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (!kept.Contains(all[i]))
                {
                    dropped.Add(all[i]);
                }
            }
            keptPosts = kept;
            mapBoards = (maps == null) ? new List<Vector2>() : new List<Vector2>(maps);
            Debug.Log("[Xenobiology] ZooKerbals: signposts at " + kept.Count + " of " + all.Count + " junctions (" + byExhibit + " within 5 m of an exhibit sign, " + bySignpost + " within 15 m of another signpost; " + fixedSigns.Count + " exhibit signs known)");
            return kept;
        }

        private static List<Vector2> dropped = new List<Vector2>();
        private static List<Vector2> keptPosts = new List<Vector2>();
        private static List<Vector2> mapBoards = new List<Vector2>();

        /// <summary>
        /// End of ZooWayfinding.Build: a lamp-post at each junction whose signpost was dropped, the zoo's own
        /// path lamp (ZooGrounds.Prop with the facility's propLamp, as along the paths), where the signpost would have
        /// stood. Not where another prop already stands within 1.5 m, nor within 2.5 m of a sign or a map board.
        /// </summary>
        public static void LampPosts(object grounds, Transform parent)
        {
            // a signpost with nothing to name was not built (its exhibits are not either): a lamp-post there too
            for (int i = 0; i < bare.Count; i++)
            {
                keptPosts.Remove(bare[i]);
                if (!dropped.Contains(bare[i]))
                {
                    dropped.Add(bare[i]);
                }
            }
            int unnamed = bare.Count;
            List<Vector2> unnamedAt = new List<Vector2>(bare);
            int unnamedLamps = 0;
            bare.Clear();
            Debug.Log("[Xenobiology] ZooKerbals: signposts without the exhibits not built: " + postsNamed + " junctions had arms, " + postsFewer
                + " lose some, " + postsRenamed + " name other places instead, " + postsEmptied + " lose all (lamp-post); " + (unnamed - postsEmptied) + " had none before either");
            if (grounds == null || parent == null || dropped.Count == 0)
            {
                return;
            }
            int put = 0;
            try
            {
                Type g = grounds.GetType();
                System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.MethodInfo prop = g.GetMethod("Prop", any);
                System.Reflection.MethodInfo crowded = g.GetMethod("Crowded", any);
                System.Reflection.MethodInfo claim = g.GetMethod("Claim", any);
                Type defs = typeof(ZooKerbals).Assembly.GetType("Xenobiology.ZooDefs");
                System.Reflection.PropertyInfo facP = (defs == null) ? null : defs.GetProperty("Facility", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                System.Reflection.FieldInfo facF = (defs == null) ? null : defs.GetField("Facility", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                object facility = (facP != null) ? facP.GetValue(null, null) : ((facF != null) ? facF.GetValue(null) : null);
                System.Reflection.FieldInfo lamp = (facility == null) ? null : facility.GetType().GetField("propLamp");
                if (prop == null || crowded == null || lamp == null)
                {
                    Debug.LogWarning("[Xenobiology] ZooKerbals: no lamp-posts at the junctions (the grounds' lamp code was not found)");
                    return;
                }
                string model = lamp.GetValue(facility) as string;
                List<Vector2> signs = new List<Vector2>(exhibitSigns.Values);
                for (int i = 0; i < dropped.Count; i++)
                {
                    Vector2 p = dropped[i];
                    if (Nearest(p, signs) < 2.5f || Nearest(p, mapBoards) < 2.5f || Nearest(p, keptPosts) < 2.5f)
                    {
                        continue;
                    }
                    if ((bool)crowded.Invoke(grounds, new object[] { p, 1.5f }))
                    {
                        continue;
                    }
                    if (prop.Invoke(grounds, new object[] { parent, model, p.x, p.y, 0f, 1f, false, 0f, "lamp" }) != null)
                    {
                        put++;
                        if (unnamedAt.Contains(p))
                        {
                            unnamedLamps++;
                        }
                        if (claim != null)
                        {
                            claim.Invoke(grounds, new object[] { p, 1f });
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: lamp-posts at the junctions failed: " + e.Message);
            }
            Debug.Log("[Xenobiology] ZooKerbals: " + put + " lamp-posts where " + dropped.Count + " signposts were left out (" + unnamed + " with nothing built to name, " + unnamedLamps + " of them got a lamp-post)");
        }

        private static float Nearest(Vector2 p, List<Vector2> others)
        {
            float best = float.MaxValue;
            for (int i = 0; i < others.Count; i++)
            {
                float d = (others[i] - p).magnitude;
                if (d < best)
                {
                    best = d;
                }
            }
            return best;
        }

        // ---- indoor exhibits --------------------------------------------------------------------
        // The mod makes a visitor stop only for exhibits outside buildings (ZooFacility: pens whose def.building is empty),
        // and its paths end at the halls' doors, so nobody looked at the tanks, the vivaria or the nocturnal houses; the
        // keepers make their rounds to the same stops, so they never went there either. The halls are walked through now:
        // GameData/Xenobiology/Patches/XenozooIndoorWalks.cfg (XENOZOO_INDOOR_WALKS, WALK nodes: building, x0 z0 x1 z1,
        // width) gives the lines walked inside each hall, from a node of the paths (ends within 2.5 m of one join it). They
        // are added to the walk graph, not drawn. Each exhibit in that hall gets a stop on its walk, the point nearest its
        // middle (a node, so a keeper sent there comes off the walk right by it), looking at its middle. A hall above the
        // zoo's level is left out. Visitors stand on the hall's floor (Floor), found by a ray down at the walk's nodes.

        /// <summary>
        /// ZooVisitors.Init, after the stops for the exhibits outside: the walks inside the halls and a stop for every
        /// exhibit in them, then the lanes clear of things (Lanes). graph is the ZooGrounds.WalkGraph just built,
        /// visitors the ZooVisitors component.
        /// </summary>
        public static void Indoors(object graph, List<Vector4> stops, Component visitors)
        {
            IndoorWalks(graph, stops, visitors);
            PathStops(graph, stops);
            Lanes(graph, visitors);
        }

        /// <summary>
        /// A sign placed off the walks with "stop = path" in XenozooSigns.cfg (Monkey Island's, on the Lagoon Boardwalk's
        /// viewing bay; ): its exhibit's stop moves to the nearest point of the walks, made a node
        /// (the path cut there), so visitors stop as they pass and a keeper sent there stands on the walk, not on the water
        /// between it and the sign.
        /// </summary>
        private static void PathStops(object graph, List<Vector4> stops)
        {
            try
            {
                ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_SIGN_SPOTS");
                if (graph == null || stops == null || cfg.Length == 0)
                {
                    return;
                }
                object facility = Instance(typeof(ZooKerbals).Assembly, "Xenobiology.ZooFacility");
                System.Collections.IDictionary pens = (facility == null) ? null : (System.Collections.IDictionary)facility.GetType().GetField("pens").GetValue(facility);
                List<Vector2> nodes = (List<Vector2>)graph.GetType().GetField("nodes").GetValue(graph);
                List<List<KeyValuePair<int, float>>> adj = (List<List<KeyValuePair<int, float>>>)graph.GetType().GetField("adj").GetValue(graph);
                System.Reflection.MethodInfo node = graph.GetType().GetMethod("Node");
                System.Reflection.MethodInfo edge = graph.GetType().GetMethod("Edge");
                for (int c = 0; c < cfg.Length; c++)
                {
                    ConfigNode[] signs = cfg[c].GetNodes("SIGN");
                    for (int i = 0; i < signs.Length; i++)
                    {
                        string id = signs[i].GetValue("id");
                        if (signs[i].GetValue("stop") != "path" || pens == null || id == null || !pens.Contains(id))
                        {
                            continue;
                        }
                        object pen = pens[id];
                        Vector2 mid = new Vector2((float)(double)pen.GetType().GetField("cx").GetValue(pen), (float)(double)pen.GetType().GetField("cz").GetValue(pen));
                        int s = -1;
                        for (int k = 0; k < stops.Count; k++)
                        {
                            if (Mathf.Abs(stops[k].z - mid.x) < 0.05f && Mathf.Abs(stops[k].w - mid.y) < 0.05f)
                            {
                                s = k;
                            }
                        }
                        if (s < 0)
                        {
                            continue;
                        }
                        Vector2 spot = new Vector2(stops[s].x, stops[s].y);
                        int ba = -1, bb = -1;
                        float bt = 0f, bd = float.MaxValue, bw = 1.4f;
                        for (int a = 0; a < nodes.Count; a++)
                        {
                            for (int e = 0; e < adj[a].Count; e++)
                            {
                                int b = adj[a][e].Key;
                                if (b <= a)
                                {
                                    continue;
                                }
                                Vector2 d = nodes[b] - nodes[a];
                                float t = (d.sqrMagnitude < 1e-6f) ? 0f : Mathf.Clamp01(Vector2.Dot(spot - nodes[a], d) / d.sqrMagnitude);
                                float dist = (nodes[a] + d * t - spot).magnitude;
                                if (dist < bd)
                                {
                                    bd = dist;
                                    ba = a;
                                    bb = b;
                                    bt = t;
                                    bw = adj[a][e].Value;
                                }
                            }
                        }
                        if (ba < 0 || bd > 8f)
                        {
                            continue;
                        }
                        Vector2 p = nodes[ba] + (nodes[bb] - nodes[ba]) * bt;
                        int n = (int)node.Invoke(graph, new object[] { p, 0.3f });
                        if (n != ba && n != bb)
                        {
                            Unlink(adj, ba, bb);
                            edge.Invoke(graph, new object[] { ba, n, bw });
                            edge.Invoke(graph, new object[] { n, bb, bw });
                        }
                        stops[s] = new Vector4(nodes[n].x, nodes[n].y, mid.x, mid.y);
                        Debug.Log("[Xenobiology] ZooKerbals: the " + id + " stop is on the walk at " + nodes[n].ToString("F1") + ", " + bd.ToString("F1") + " m from its sign");
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: stops of placed signs not moved to the walks: " + e.Message);
            }
        }

        private static void Unlink(List<List<KeyValuePair<int, float>>> adj, int a, int b)
        {
            for (int i = adj[a].Count - 1; i >= 0; i--)
            {
                if (adj[a][i].Key == b)
                {
                    adj[a].RemoveAt(i);
                }
            }
            for (int i = adj[b].Count - 1; i >= 0; i--)
            {
                if (adj[b][i].Key == a)
                {
                    adj[b].RemoveAt(i);
                }
            }
        }

        private static void IndoorWalks(object graph, List<Vector4> stops, Component visitors)
        {
            floorRects.Clear();
            floorHeights.Clear();
            try
            {
                ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_INDOOR_WALKS");
                if (graph == null || stops == null || cfg == null || cfg.Length == 0)
                {
                    return;
                }
                System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.Assembly mod = typeof(ZooKerbals).Assembly;
                object facility = Instance(mod, "Xenobiology.ZooFacility");
                object scenario = Instance(mod, "Xenobiology.ZooScenario");
                Type defs = mod.GetType("Xenobiology.ZooDefs");
                object fdef = (defs == null) ? null : defs.GetField("Facility").GetValue(null);
                if (facility == null || scenario == null || fdef == null)
                {
                    return;
                }
                int level = (int)scenario.GetType().GetProperty("Level").GetValue(scenario, null);
                System.Collections.IList buildings = (System.Collections.IList)fdef.GetType().GetField("buildings").GetValue(fdef);
                System.Collections.IDictionary pens = (System.Collections.IDictionary)facility.GetType().GetField("pens").GetValue(facility);
                System.Reflection.MethodInfo node = graph.GetType().GetMethod("Node");
                System.Reflection.MethodInfo edge = graph.GetType().GetMethod("Edge");
                List<Vector2> nodes = (List<Vector2>)graph.GetType().GetField("nodes").GetValue(graph);

                // the walks, by hall
                List<string> halls = new List<string>();
                List<Vector4> rects = new List<Vector4>();          // x, z, half width, half length
                List<List<Vector4>> walks = new List<List<Vector4>>();
                List<List<float>> widths = new List<List<float>>();
                for (int c = 0; c < cfg.Length; c++)
                {
                    ConfigNode[] ws = cfg[c].GetNodes("WALK");
                    for (int i = 0; i < ws.Length; i++)
                    {
                        string id = ws[i].GetValue("building");
                        object bd = null;
                        for (int k = 0; k < buildings.Count; k++)
                        {
                            object b = buildings[k];
                            if ((string)b.GetType().GetField("id").GetValue(b) == id)
                            {
                                bd = b;
                            }
                        }
                        if (bd == null || (int)bd.GetType().GetField("level").GetValue(bd) > level)
                        {
                            continue;
                        }
                        int h = halls.IndexOf(id);
                        if (h < 0)
                        {
                            halls.Add(id);
                            Type bt = bd.GetType();
                            rects.Add(new Vector4((float)bt.GetField("x").GetValue(bd), (float)bt.GetField("z").GetValue(bd), 0.5f * (float)bt.GetField("width").GetValue(bd), 0.5f * (float)bt.GetField("length").GetValue(bd)));
                            walks.Add(new List<Vector4>());
                            widths.Add(new List<float>());
                            h = halls.Count - 1;
                        }
                        walks[h].Add(new Vector4(Num(ws[i], "x0"), Num(ws[i], "z0"), Num(ws[i], "x1"), Num(ws[i], "z1")));
                        float w = 1.4f;
                        string wv = ws[i].GetValue("width");
                        if (wv != null)
                        {
                            w = float.Parse(wv, System.Globalization.CultureInfo.InvariantCulture);
                        }
                        widths[h].Add(w);
                    }
                }

                int added = 0;
                string shown = "";
                for (int h = 0; h < halls.Count; h++)
                {
                    // the exhibits of this hall and their points on its walks
                    List<Vector2> middles = new List<Vector2>();
                    List<int> onWalk = new List<int>();
                    List<float> at = new List<float>();
                    string ids = "";
                    foreach (System.Collections.DictionaryEntry e in pens)
                    {
                        object pen = e.Value;
                        object def = pen.GetType().GetField("def", bf).GetValue(pen);
                        if ((string)def.GetType().GetField("building").GetValue(def) != halls[h])
                        {
                            continue;
                        }
                        Vector2 mid = new Vector2((float)(double)pen.GetType().GetField("cx").GetValue(pen), (float)(double)pen.GetType().GetField("cz").GetValue(pen));
                        int best = -1;
                        float bestT = 0f, bestD = float.MaxValue;
                        for (int s = 0; s < walks[h].Count; s++)
                        {
                            Vector4 q = walks[h][s];
                            Vector2 a = new Vector2(q.x, q.y), b = new Vector2(q.z, q.w);
                            Vector2 d = b - a;
                            float t = (d.sqrMagnitude < 1e-6f) ? 0f : Mathf.Clamp01(Vector2.Dot(mid - a, d) / d.sqrMagnitude);
                            Vector2 p = a + d * t;
                            // only a point inside the hall: the way in does not count
                            if (Mathf.Abs(p.x - rects[h].x) > rects[h].z || Mathf.Abs(p.y - rects[h].y) > rects[h].w)
                            {
                                continue;
                            }
                            float dist = (p - mid).magnitude;
                            if (dist < bestD)
                            {
                                bestD = dist;
                                best = s;
                                bestT = t;
                            }
                        }
                        if (best < 0)
                        {
                            continue;
                        }
                        middles.Add(mid);
                        onWalk.Add(best);
                        at.Add(bestT);
                        ids += ((ids.Length > 0) ? ", " : "") + (string)def.GetType().GetField("id").GetValue(def);
                    }
                    // the walks, cut at those points, into the graph
                    List<int> made = new List<int>();
                    for (int s = 0; s < walks[h].Count; s++)
                    {
                        Vector4 q = walks[h][s];
                        Vector2 a = new Vector2(q.x, q.y), b = new Vector2(q.z, q.w);
                        List<float> cuts = new List<float>();
                        cuts.Add(0f);
                        cuts.Add(1f);
                        for (int m = 0; m < onWalk.Count; m++)
                        {
                            if (onWalk[m] == s && at[m] > 0.02f && at[m] < 0.98f)
                            {
                                cuts.Add(at[m]);
                            }
                        }
                        cuts.Sort();
                        int prev = -1;
                        for (int m = 0; m < cuts.Count; m++)
                        {
                            bool end = m == 0 || m == cuts.Count - 1;
                            int n = (int)node.Invoke(graph, new object[] { a + (b - a) * cuts[m], end ? 2.5f : 0.3f });
                            if (prev >= 0 && prev != n)
                            {
                                edge.Invoke(graph, new object[] { prev, n, widths[h][s] });
                            }
                            prev = n;
                            if (!made.Contains(n))
                            {
                                made.Add(n);
                            }
                        }
                    }
                    for (int m = 0; m < middles.Count; m++)
                    {
                        Vector4 q = walks[h][onWalk[m]];
                        Vector2 p = new Vector2(q.x, q.y) + (new Vector2(q.z, q.w) - new Vector2(q.x, q.y)) * at[m];
                        stops.Add(new Vector4(p.x, p.y, middles[m].x, middles[m].y));
                        added++;
                    }
                    // the floor: straight down at the walk's nodes inside the hall
                    float floor = HallFloor(visitors, nodes, made, rects[h], halls[h]);
                    floorRects.Add(rects[h]);
                    floorHeights.Add(floor);
                    shown += ((shown.Length > 0) ? "; " : "") + ids + " (" + halls[h] + ", floor " + floor.ToString("F2") + " m: " + floorLog + ")";
                    floorLog = "";
                }
                Debug.Log("[Xenobiology] ZooKerbals: walks through " + halls.Count + " halls, " + added + " stops for exhibits inside: " + shown);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: no walks through the halls: " + e);
            }
        }
        private static List<Vector4> floorRects = new List<Vector4>();
        private static List<float> floorHeights = new List<float>();

        private static float Num(ConfigNode n, string key)
        {
            return float.Parse(n.GetValue(key), System.Globalization.CultureInfo.InvariantCulture);
        }

        // the hall's floor: the highest of the hall's own colliders (under its group bld_<id>) that a ray down from 1.5 m
        // meets at its walk nodes, the middle one of those; 0 (the ground) if the hall has none there. Only the hall's own,
        // and only colliders the zoo keeps (ZooBuilder.colliders): a primitive's collider that is to go is destroyed only
        // at the end of the frame, and other things under the walks (the sand of a building site for a case of a higher
        // level) gave 0.28 or 0.34 m, varying from one build to the next. Measured in the visitors' own frame, the one
        // they are placed in (ZooBuilder.P adds nothing to the height). floorLog also has the zoo's ground plate there.
        private static float HallFloor(Component visitors, List<Vector2> nodes, List<int> made, Vector4 rect, string hall)
        {
            Transform group = (visitors == null) ? null : visitors.transform;
            Transform root = (group == null) ? null : group.parent;
            if (root == null)
            {
                return 0f;
            }
            Physics.SyncTransforms();
            float sx = Mirror();
            Quaternion groupRot = root.rotation * group.localRotation;
            Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
            Vector3 up = groupRot * Vector3.up;
            HashSet<Collider> kept = Kept();
            List<float> found = new List<float>();
            for (int i = 0; i < made.Count; i++)
            {
                Vector2 p = nodes[made[i]];
                if (Mathf.Abs(p.x - rect.x) > rect.z - 0.3f || Mathf.Abs(p.y - rect.y) > rect.w - 0.3f)
                {
                    continue;
                }
                Vector3 at = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * (group.localPosition + group.localRotation * new Vector3(p.x * sx, 0f, p.y));
                RaycastHit[] hits = Physics.RaycastAll(at + up * 1.5f, -up, 2.5f, 1 << 15, QueryTriggerInteraction.Ignore);
                float y = -1f, ground = 0f;
                for (int k = 0; k < hits.Length; k++)
                {
                    float h = Vector3.Dot(hits[k].point - at, up);
                    if (hits[k].collider.name == "plateau")
                    {
                        ground = h;
                    }
                    else if (h > y && h < 0.8f && (kept == null || kept.Contains(hits[k].collider)) && InGroup(hits[k].collider.transform, "bld_" + hall))
                    {
                        y = h;
                    }
                }
                found.Add((y < -0.5f) ? 0f : y);
                floorLog = "over the ground at " + ground.ToString("F2") + " m, the hall's floor at " + ((y < -0.5f) ? "none" : y.ToString("F2"));
            }
            if (found.Count == 0)
            {
                return 0f;
            }
            found.Sort();
            return found[found.Count / 2];
        }

        private static string floorLog = "";

        private static bool InGroup(Transform t, string group)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p.name == group)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Start of ZooWayfinding.DrawMap (the visitor map boards; the map shows all of it): the walks through
        /// the halls, as paths drawn over the halls' floors and under their exhibits. The map's own frame is worked out as
        /// DrawMap does; the paths themselves (PATH nodes) the mod draws already.
        /// </summary>
        public static void MapWalks(object c)
        {
            try
            {
                ConfigNode[] cfg = GameDatabase.Instance.GetConfigNodes("XENOZOO_INDOOR_WALKS");
                System.Reflection.Assembly mod = typeof(ZooKerbals).Assembly;
                Type defs = mod.GetType("Xenobiology.ZooDefs");
                Type painter = mod.GetType("Xenobiology.ZooPanelPainter");
                object f = (defs == null) ? null : defs.GetField("Facility").GetValue(null);
                if (c == null || cfg == null || cfg.Length == 0 || f == null || painter == null)
                {
                    return;
                }
                System.Reflection.MethodInfo line = null;
                System.Reflection.MethodInfo[] ms = painter.GetMethods();
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i].Name == "Line" && ms[i].GetParameters().Length == 6)
                    {
                        line = ms[i];
                    }
                }
                if (line == null)
                {
                    return;
                }
                object scenario = Instance(mod, "Xenobiology.ZooScenario");
                int level = (scenario == null) ? 99 : (int)scenario.GetType().GetProperty("Level").GetValue(scenario, null);
                Type ft = f.GetType();
                float hw = (float)ft.GetField("halfWidth").GetValue(f);
                float z0 = -(float)ft.GetField("back").GetValue(f);
                float top = (float)ft.GetField("front").GetValue(f) + 22f;
                float s = Mathf.Min(0.96f / (hw * 2f), 0.82f / (top - z0));
                float ox = 0.04f + (0.96f - hw * 2f * s) * 0.5f;
                float oy = 0.04f;
                System.Collections.IList buildings = (System.Collections.IList)ft.GetField("buildings").GetValue(f);
                Color path = new Color(0.97f, 0.95f, 0.9f);
                int drawn = 0;
                for (int k = 0; k < cfg.Length; k++)
                {
                    ConfigNode[] ws = cfg[k].GetNodes("WALK");
                    for (int i = 0; i < ws.Length; i++)
                    {
                        string id = ws[i].GetValue("building");
                        bool built = false;
                        for (int b = 0; b < buildings.Count; b++)
                        {
                            object bd = buildings[b];
                            if ((string)bd.GetType().GetField("id").GetValue(bd) == id && (int)bd.GetType().GetField("level").GetValue(bd) <= level)
                            {
                                built = true;
                            }
                        }
                        if (!built)
                        {
                            continue;
                        }
                        float w = 1.4f;
                        string wv = ws[i].GetValue("width");
                        if (wv != null)
                        {
                            w = float.Parse(wv, System.Globalization.CultureInfo.InvariantCulture);
                        }
                        Vector2 a = new Vector2(ox + (Num(ws[i], "x0") + hw) * s, oy + (Num(ws[i], "z0") - z0) * s);
                        Vector2 e = new Vector2(ox + (Num(ws[i], "x1") + hw) * s, oy + (Num(ws[i], "z1") - z0) * s);
                        line.Invoke(null, new object[] { c, a, e, Mathf.Max(0.005f, w * s), path, 0.66f });
                        drawn++;
                    }
                }
                if (Time.frameCount != mapLogged)
                {
                    mapLogged = Time.frameCount;
                    Debug.Log("[Xenobiology] ZooKerbals: " + drawn + " walks through the halls drawn on the visitor maps");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: walks through the halls not drawn on the map: " + e.Message);
            }
        }
        private static int mapLogged = -1;

        /// <summary>
        /// ZooVisitors.Pose, the height a visitor stands at (ZooGrounds.WalkY, bridges only): inside a hall that has walks,
        /// on its floor instead of in it.
        /// </summary>
        public static float Floor(float y, Vector2 p)
        {
            for (int i = 0; i < floorRects.Count; i++)
            {
                Vector4 r = floorRects[i];
                if (Mathf.Abs(p.x - r.x) < r.z && Mathf.Abs(p.y - r.y) < r.w && floorHeights[i] > y)
                {
                    return floorHeights[i];
                }
            }
            return y;
        }

        // ---- lanes clear of things -----------------------------------------------------------
        // A visitor walks a path on a lane: the line between its two nodes moved sideways by v.off, a random amount up to
        // half the path's width less 0.7 m (ZooVisitors.StartEdge). Visitors do not use physics, so lanes ran through
        // fingerposts and junction lamp-posts (they stand on the junctions), sign kiosks, benches and the fountain, and
        // Clear pushed them out only after they had walked in (visitors should keep out of things with
        // colliders on their way). When the walk graph is built, each path is tried at nine sideways places against the
        // zoo's solid things (layer 15, the ones the animals' ground probe ignores: posts, signs, fences, walls, props;
        // floors and the ground do not count) with a kerbal-sized body every half metre; a path where some places are
        // blocked keeps the list of clear ones, and a visitor starting along it takes the clear place nearest to its
        // random one (Lane, at the end of StartEdge). Paths with every place clear, or none, are left as they were.

        /// <summary>End of ZooVisitors.StartEdge: the visitor's sideways place on the path from node a to b, moved to a clear one.</summary>
        public static float Lane(float off, int a, int b)
        {
            float[] free;
            if (!freeLanes.TryGetValue(EdgeKey(a, b), out free) || free == null || free.Length == 0)
            {
                return off;
            }
            float sign = (a < b) ? 1f : -1f;        // kept as seen going from the lower node to the higher
            float want = off * sign, best = free[0];
            for (int i = 1; i < free.Length; i++)
            {
                if (Mathf.Abs(free[i] - want) < Mathf.Abs(best - want))
                {
                    best = free[i];
                }
            }
            return best * sign;
        }
        private static Dictionary<long, float[]> freeLanes = new Dictionary<long, float[]>();

        private static long EdgeKey(int a, int b)
        {
            return ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
        }

        private static void Lanes(object graph, Component visitors)
        {
            freeLanes.Clear();
            try
            {
                Transform group = (visitors == null) ? null : visitors.transform;
                Transform root = (group == null) ? null : group.parent;
                if (graph == null || root == null)
                {
                    return;
                }
                List<Vector2> nodes = (List<Vector2>)graph.GetType().GetField("nodes").GetValue(graph);
                List<List<KeyValuePair<int, float>>> adj = (List<List<KeyValuePair<int, float>>>)graph.GetType().GetField("adj").GetValue(graph);
                Type geo = typeof(ZooKerbals).Assembly.GetType("Xenobiology.Geo");
                HashSet<Collider> things = (geo == null) ? null : geo.GetField("ProbeIgnore").GetValue(null) as HashSet<Collider>;
                if (things == null)
                {
                    return;
                }
                // the fountain's own colliders (its model's basin and column): visitors go round them too
                Collider[] all = root.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && (all[i].name == "col_basin" || all[i].name == "col_column"))
                    {
                        Walkers.Add(all[i]);
                    }
                }
                Physics.SyncTransforms();
                float sx = Mirror();
                Quaternion groupRot = root.rotation * group.localRotation;
                Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
                Vector3 origin = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * group.localPosition;
                Vector3 up = groupRot * Vector3.up;
                int paths = 0, partly = 0, none = 0;
                for (int a = 0; a < nodes.Count; a++)
                {
                    for (int e = 0; e < adj[a].Count; e++)
                    {
                        int b = adj[a][e].Key;
                        if (b <= a)
                        {
                            continue;
                        }
                        float m = Mathf.Max(0f, adj[a][e].Value * 0.5f - 0.7f);
                        Vector2 d = nodes[b] - nodes[a];
                        float len = d.magnitude;
                        if (m < 0.05f || len < 0.1f)
                        {
                            continue;
                        }
                        paths++;
                        Vector2 dir = d / len, side = new Vector2(dir.y, -dir.x);
                        List<float> ok = new List<float>();
                        for (int k = 0; k < 9; k++)
                        {
                            float off = -m + 2f * m * k / 8f;
                            if (LaneClear(nodes[a], dir, side, off, len, origin, groupRot, up, sx, things))
                            {
                                ok.Add(off);
                            }
                        }
                        if (ok.Count < 9)
                        {
                            freeLanes[EdgeKey(a, b)] = ok.ToArray();
                            if (ok.Count == 0)
                            {
                                none++;
                            }
                            else
                            {
                                partly++;
                            }
                        }
                    }
                }
                Debug.Log("[Xenobiology] ZooKerbals: lanes clear of things: " + paths + " paths tried, " + partly + " with some lanes blocked (visitors keep to the clear ones), " + none + " with none clear (left as they were)");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: lanes not checked: " + e.Message);
            }
        }

        private static bool LaneClear(Vector2 a, Vector2 dir, Vector2 side, float off, float len, Vector3 origin, Quaternion groupRot, Vector3 up, float sx, HashSet<Collider> things)
        {
            for (float t = 0f; t <= len + 0.01f; t += 0.5f)
            {
                Vector2 p = a + dir * Mathf.Min(t, len) + side * off;
                Vector3 at = origin + groupRot * new Vector3(p.x * sx, Floor(0f, p), p.y);
                int n = Physics.OverlapCapsuleNonAlloc(at + up * 0.62f, at + up * 1.3f, 0.32f, hits, 1 << 15, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    if (hits[i] != null && (things.Contains(hits[i]) || Walkers.Contains(hits[i])))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        // ---- animals placed on open ground  -----------------------------------------------------
        // Monkey Island's animals were placed at random points of the island, most of which lie under its lookout tower
        // (a floor 3.6 m up that the animals' ground probe lands on) or among its poles and the hut, and stayed stuck
        // there, shaking: pushed out of what they overlapped (XenozooPens.Avoid) and back inside the island's edge.

        /// <summary>
        /// ZooFacility.SpawnInPen: pen.RandomPoint(rng, margin, out la, out lo) -> this. Up to 24 of the pen's random points
        /// are tried for one with nothing the animals go round within its margin and no raised floor (a lookout, a ledge)
        /// over it; the last one if none is.
        /// </summary>
        public static void OpenPoint(object pen, System.Random rng, double margin, out double la, out double lo)
        {
            la = 0.0;
            lo = 0.0;
            System.Reflection.MethodInfo pick = pen.GetType().GetMethod("RandomPoint");
            object[] args = { rng, margin, 0.0, 0.0 };
            pick.Invoke(pen, args);
            la = (double)args[2];
            lo = (double)args[3];
            try
            {
                object site = pen.GetType().GetField("site").GetValue(pen);
                System.Reflection.MethodInfo toLocal = site.GetType().GetMethod("ToLocal");
                float floor = (float)(double)pen.GetType().GetField("floorY").GetValue(pen);
                object facility = Instance(typeof(ZooKerbals).Assembly, "Xenobiology.ZooFacility");
                GameObject rootObj = (facility == null) ? null : facility.GetType().GetField("root", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(facility) as GameObject;
                Type geo = typeof(ZooKerbals).Assembly.GetType("Xenobiology.Geo");
                HashSet<Collider> probeIgnore = (geo == null) ? null : geo.GetField("ProbeIgnore").GetValue(null) as HashSet<Collider>;
                if (rootObj == null || probeIgnore == null)
                {
                    return;
                }
                Transform root = rootObj.transform;
                Physics.SyncTransforms();
                float sx = Mirror();
                Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
                Vector3 up = root.rotation * Vector3.up;
                float r = Mathf.Clamp((float)margin * 0.6f, 0.4f, 1.6f);
                for (int tries = 0; tries < 24; tries++)
                {
                    if (tries > 0)
                    {
                        pick.Invoke(pen, args);
                        la = (double)args[2];
                        lo = (double)args[3];
                    }
                    object[] loc = { la, lo, 0.0, 0.0, 0.0, 0.0 };
                    toLocal.Invoke(site, loc);
                    float x = (float)(double)loc[3], z = (float)(double)loc[5];
                    Vector3 at = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * new Vector3(x * sx, floor, z);
                    if (OpenGround(at, up, r, floor, probeIgnore))
                    {
                        if (tries > 0)
                        {
                            Debug.Log("[Xenobiology] ZooKerbals: an animal placed on open ground after " + (tries + 1) + " tries");
                        }
                        return;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: open ground for an animal not looked for: " + e.Message);
            }
        }

        private static bool OpenGround(Vector3 at, Vector3 up, float r, float floor, HashSet<Collider> probeIgnore)
        {
            int n = Physics.OverlapCapsuleNonAlloc(at + up * (0.2f + r), at + up * Mathf.Max(0.2f + r, 2.2f), r, hits, 1 << 15, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (hits[i] != null && Obstacles.Contains(hits[i]))
                {
                    return false;
                }
            }
            // what the animals' ground probe would land on: the highest thing below 8 m up that it does not ignore
            RaycastHit[] down = Physics.RaycastAll(at + up * 8f, -up, 9f, 1 << 15, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < down.Length; i++)
            {
                if (down[i].collider != null && !probeIgnore.Contains(down[i].collider) && Vector3.Dot(down[i].point - at, up) > 0.4f)
                {
                    return false;
                }
            }
            return true;
        }

        // ---- colliders ----------------------------------------------------------------------
        // Lamp-posts, signposts, benches, trees and much else were built without colliders (the mod drops them), so EVA
        // kerbals walked through them. Solidify adds simple ones while the pieces still have their own meshes (from
        // ZooModels.Tidy, before a group is baked, and ZooTrees.Plant): each on a child named "zooCollider", layer 15 like
        // the mod's own, in Geo.ProbeIgnore (the animals' ground probes do not stand on them) and in ZooFacility's
        // myColliders (taken out again when the zoo is torn down). The zoo's animals and visitors do not use physics:
        // Obstacles (XenozooPens) and Walkers (Clear) are what they keep clear of.
        // Left without, on purpose: flat ground, small plants, water and light effects, the extra parts of
        // things that already collide, overhead pieces, the stream's bank stones, tank sand and water.

        /// <summary>Colliders the zoo's animals go round (things inside enclosures).</summary>
        public static HashSet<Collider> Obstacles = new HashSet<Collider>();
        /// <summary>Colliders the zoo's visitors go round (lamps, posts, signs, trees, bushes, rocks; not benches).</summary>
        public static HashSet<Collider> Walkers = new HashSet<Collider>();
        private static Dictionary<Mesh, float> trunkFoot = new Dictionary<Mesh, float>();

        public static void Solidify(GameObject g)
        {
            if (g == null)
            {
                return;
            }
            Transform zoo = g.transform;
            while (zoo.parent != null && zoo.name != "Xenozoo")
            {
                zoo = zoo.parent;
            }
            if (zoo.name != "Xenozoo")
            {
                return;
            }
            List<Collider> made = new List<Collider>();
            try
            {
                Prune(Obstacles);
                Prune(Walkers);
                HashSet<Collider> kept = Kept();
                MeshFilter[] all = g.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i].transform;
                    Mesh m = all[i].sharedMesh;
                    if (m == null || t.parent == null || t.name == "zooCollider" || t.Find("zooCollider") != null)
                    {
                        continue;
                    }
                    string n = t.name, p = t.parent.name;
                    bool animals, walkers;
                    int shape = Shape(n, p, out animals, out walkers);
                    // A cube or cylinder of the mod comes with a collider that ZooBuilder.Register destroys when the piece is
                    // not to collide, but only at the end of the frame: it is still here now. Only those the builder kept
                    // count (its colliders list; models' own colliders are not among what this looks for).
                    Collider own = t.GetComponent<Collider>();
                    if (own != null && own.enabled && (kept == null || kept.Contains(own)))
                    {
                        // it has one already: the animals still have to go round it (the farm's barn and hay too)
                        if (animals || ((n == "barn" || n == "hay") && p.StartsWith("enc_")))
                        {
                            Obstacles.Add(own);
                        }
                        if (walkers)
                        {
                            Walkers.Add(own);
                        }
                        continue;
                    }
                    if (shape == 0)
                    {
                        continue;
                    }
                    Collider c = AddCollider(t, m, shape);
                    if (c == null)
                    {
                        continue;
                    }
                    made.Add(c);
                    if (animals)
                    {
                        Obstacles.Add(c);
                    }
                    if (walkers)
                    {
                        Walkers.Add(c);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooKerbals: colliders in " + g.name + ": " + e.Message);
            }
            Register(made);
            if (made.Count > 0)
            {
                Debug.Log("[Xenobiology] ZooKerbals: " + made.Count + " colliders added in " + g.name + " (animals go round " + Obstacles.Count + ", visitors " + Walkers.Count + ")");
            }
        }

        // 0 none, 1 box, 2 upright capsule (a cylinder), 3 tree trunk, 4 rock, 5 lamp-post, 6 its own mesh (the aviary's net)
        private static int Shape(string n, string p, out bool animals, out bool walkers)
        {
            animals = false;
            walkers = false;
            bool pen = p.StartsWith("enc_");
            if (n == "zoo_lamp_body")
            {
                walkers = true;
                return 5;
            }
            if (n == "post" && p == "fingerpost")
            {
                walkers = true;
                return 2;
            }
            if (n == "zoo_bench_body")
            {
                return 1;           // visitors sit on them
            }
            if (n == "zoo_bin_body" || n == "zoo_kiosk_body" || (n == "Cube" && p == "panel") || n == "endPillar")
            {
                walkers = true;
                return 1;
            }
            if (n == "trunk" && (p == "oak" || p == "pine" || p == "palm"))
            {
                walkers = true;
                return 3;
            }
            if ((n == "hedge" || n == "bush") && p == "trees")
            {
                walkers = true;
                return 1;
            }
            if (n == "riprap" || n == "slopeBoulder" || (n == "boulder" && p == "lake"))
            {
                walkers = true;
                return 4;
            }
            if (n == "seaPost" || n == "seaRail" || n == "picket" || (n == "rail" && pen) || (n == "stake" && p.StartsWith("lot_")) || (n == "platform" && p.StartsWith("station")))
            {
                return 1;
            }
            if (n == "skin" && p.StartsWith("enc_aviary"))
            {
                return 6;           // the Songbird Aviary's net: its own shape, hollow
            }
            if (pen)
            {
                // inside the enclosures (animals must not pass through them either)
                // not the Monkey Island hut's posts and roof (not needed; they left the island's animals no room)
                if (n == "shelter" || n == "shelterPost" || n == "trough" || n == "pole" || n == "deadwood")
                {
                    animals = true;
                    return 1;
                }
                if (n == "rocks")
                {
                    animals = true;
                    return 4;
                }
                if (n == "trunk" && p.StartsWith("enc_aviary"))
                {
                    return 2;       // the birds already go round the aviary's trees (XenozooPens)
                }
                if (n == "branch" || n == "rope" || n == "hazard" || n == "poolCoping" || n == "rampEdge" || n == "caseTree" || n == "caseRock" || n == "caseLog" || n == "bank" || n == "bankMound")
                {
                    return 1;
                }
            }
            return 0;
        }

        private static Collider AddCollider(Transform t, Mesh m, int shape)
        {
            Bounds b = m.bounds;
            if (b.size.sqrMagnitude < 1e-8f)
            {
                return null;
            }
            GameObject k = new GameObject("zooCollider");
            k.layer = 15;
            k.transform.SetParent(t, false);
            Vector3 s = t.lossyScale;
            float sx = Mathf.Max(1e-4f, Mathf.Abs(s.x)), sy = Mathf.Max(1e-4f, Mathf.Abs(s.y));
            if (shape == 1 || (shape == 4 && !(m.isReadable && m.vertexCount <= 4000)))
            {
                BoxCollider box = k.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = new Vector3(Mathf.Abs(b.size.x), Mathf.Abs(b.size.y), Mathf.Abs(b.size.z));
                return box;
            }
            if (shape == 4)
            {
                MeshCollider rock = k.AddComponent<MeshCollider>();
                rock.sharedMesh = m;
                rock.convex = true;
                return rock;
            }
            if (shape == 6)
            {
                if (!m.isReadable)
                {
                    UnityEngine.Object.Destroy(k);
                    return null;
                }
                MeshCollider net = k.AddComponent<MeshCollider>();
                net.sharedMesh = m;
                return net;
            }
            CapsuleCollider cap = k.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            if (shape == 2)
            {
                cap.center = b.center;
                cap.height = b.size.y;
                cap.radius = Mathf.Max(b.size.x, b.size.z) * 0.5f;
            }
            else if (shape == 5)
            {
                // the post, not the lantern head: 0.12 m round
                cap.center = b.center;
                cap.height = b.size.y;
                cap.radius = 0.12f / sx;
            }
            else
            {
                // a tree: the trunk at its foot, up to 4 m
                float foot = TrunkFoot(m);
                float h = Mathf.Min(b.size.y, 4f / sy);
                cap.radius = Mathf.Max(foot, 0.08f / sx);
                cap.height = Mathf.Max(h, cap.radius * 2f);
                cap.center = new Vector3(b.center.x, b.min.y + h * 0.5f, b.center.z);
            }
            return cap;
        }

        // how thick a trunk is at its foot (the lowest fifth of the mesh), in the mesh's units
        private static float TrunkFoot(Mesh m)
        {
            float r;
            if (trunkFoot.TryGetValue(m, out r))
            {
                return r;
            }
            Bounds b = m.bounds;
            r = Mathf.Min(b.size.x, b.size.z) * 0.25f;
            if (m.isReadable)
            {
                Vector3[] v = m.vertices;
                float low = b.min.y + b.size.y * 0.2f, most = 0f;
                for (int i = 0; i < v.Length; i++)
                {
                    if (v[i].y <= low)
                    {
                        most = Mathf.Max(most, new Vector2(v[i].x - b.center.x, v[i].z - b.center.z).magnitude);
                    }
                }
                if (most > 0f)
                {
                    r = most;
                }
            }
            trunkFoot[m] = r;
            return r;
        }

        // the colliders ZooBuilder kept (ZooFacility.builder.colliders), or null if they cannot be found
        private static HashSet<Collider> Kept()
        {
            try
            {
                object facility = Instance(typeof(ZooKerbals).Assembly, "Xenobiology.ZooFacility");
                System.Reflection.FieldInfo bf = (facility == null) ? null : facility.GetType().GetField("builder", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                object builder = (bf == null) ? null : bf.GetValue(facility);
                System.Reflection.FieldInfo cf = (builder == null) ? null : builder.GetType().GetField("colliders", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                List<Collider> list = (cf == null) ? null : cf.GetValue(builder) as List<Collider>;
                return (list == null) ? null : new HashSet<Collider>(list);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Prune(HashSet<Collider> set)
        {
            List<Collider> gone = new List<Collider>();
            foreach (Collider c in set)
            {
                if (c == null)
                {
                    gone.Add(c);
                }
            }
            for (int i = 0; i < gone.Count; i++)
            {
                set.Remove(gone[i]);
            }
        }

        // as the mod's own: Geo.ProbeIgnore and ZooFacility.myColliders
        private static void Register(List<Collider> made)
        {
            if (made.Count == 0)
            {
                return;
            }
            System.Reflection.Assembly mod = typeof(ZooKerbals).Assembly;
            Type geo = mod.GetType("Xenobiology.Geo");
            System.Reflection.FieldInfo pf = (geo == null) ? null : geo.GetField("ProbeIgnore", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            HashSet<Collider> ignore = (pf == null) ? null : pf.GetValue(null) as HashSet<Collider>;
            object facility = Instance(mod, "Xenobiology.ZooFacility");
            System.Reflection.FieldInfo mf = (facility == null) ? null : facility.GetType().GetField("myColliders", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            HashSet<Collider> mine = (mf == null) ? null : mf.GetValue(facility) as HashSet<Collider>;
            for (int i = 0; i < made.Count; i++)
            {
                if (ignore != null)
                {
                    ignore.Add(made[i]);
                }
                if (mine != null)
                {
                    mine.Add(made[i]);
                }
            }
        }

        /// <summary>
        /// Start of ZooVisitors.Pose: a walking visitor is moved clear of lamp-posts, signposts, signs, trees, bushes and rocks
        /// (Walkers): they are moved by the mod's code, not physics, and walked through them. A visitor on a bench is left
        /// alone. Returns the visitor's place on the grounds (x, z of the zoo's frame).
        /// </summary>
        public static Vector2 Clear(Vector2 pos, GameObject go, float scale, bool sitting)
        {
            try
            {
                pos = Apart(pos, go, scale, sitting);
            }
            catch (Exception e)
            {
                if (!apartFailed)
                {
                    apartFailed = true;
                    Debug.LogWarning("[Xenobiology] ZooKerbals: kerbals not kept apart: " + e);
                }
            }
            if (sitting || go == null || Walkers.Count == 0)
            {
                return pos;
            }
            Transform group = go.transform.parent;
            Transform root = (group == null) ? null : group.parent;
            if (root == null)
            {
                return pos;
            }
            float sx = Mirror();
            Quaternion groupRot = root.rotation * group.localRotation;
            Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
            Vector3 at = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * (group.localPosition + group.localRotation * new Vector3(pos.x * sx, 0f, pos.y));
            Vector3 up = groupRot * Vector3.up;
            float r = 0.3f * Mathf.Max(0.5f, scale);
            Vector3 mid = at + up * (0.55f * scale);
            int n = Physics.OverlapCapsuleNonAlloc(at + up * (0.1f + r), at + up * Mathf.Max(0.1f + r, 1.05f * scale - r), r, hits, 1 << 15, QueryTriggerInteraction.Ignore);
            Vector3 push = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                if (hits[i] != null && Walkers.Contains(hits[i]))
                {
                    push += Away(hits[i], mid, up, r);
                }
            }
            if (push.sqrMagnitude < 1e-8f)
            {
                return pos;
            }
            if (push.magnitude > 0.5f)
            {
                push = push.normalized * 0.5f;
            }
            Vector3 local = Quaternion.Inverse(groupRot) * push;
            return pos + new Vector2(local.x * sx, local.z);
        }
        private static Collider[] hits = new Collider[16];

        // ---- visitors and keepers do not walk through each other ----------------------------
        // "Add basic colliders to the Kerbals and Keepers so when they walk into each other they will not pass through
        // each other. Also avoid this situation where possible." They are moved by the mod's code, not by physics, so a
        // Unity collider would stop nothing: each has a body here instead, a circle on the ground (0.28 m, smaller for
        // children; the radius is the game's kerbal capsule's, see Solid), kept in lists with where it was last frame.
        //  - no overlap: two bodies closer than their radii together are moved apart, half the way each (all of it for
        //    the one walking when the other sits on a bench);
        //  - avoiding it: a walker with somebody ahead within 0.8 m of touching steps to its own right, the nearer the
        //    faster (up to 1 m/s), so two meeting head on pass right side to right side and a faster one goes round a
        //    slower one; the mod's path following draws it back to its lane afterwards.
        // At most 0.3 m a frame. Runs in Clear, before the props are cleared, so nobody is left pushed into a lamp-post.
        private static List<GameObject> bodyOf = new List<GameObject>();
        private static List<Vector2> bodyAt = new List<Vector2>();      // where it was put last frame
        private static List<float> bodyR = new List<float>();
        private static List<bool> bodySeated = new List<bool>();
        private static List<int> bodyFrame = new List<int>();
        private static bool apartFailed;

        // Kerbals on EVA near the zoo, as places in the zoo's frame ("Zoo kerbals should also
        // react to avoid EVA kerbals from the player or otherwise"). Found once a frame: every loaded vessel that is a
        // kerbal on EVA, within 3 m of the zoo's ground level. The frame is that of Clear (the zoo's root and the
        // visitors' group, by hand).
        private static List<Vector2> evaAt = new List<Vector2>();
        private static int evaFrame = -1;
        private static void Evas(GameObject go)
        {
            if (Time.frameCount == evaFrame)
            {
                return;
            }
            evaFrame = Time.frameCount;
            evaAt.Clear();
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || FlightGlobals.VesselsLoaded == null)
            {
                return;
            }
            Transform group = go.transform.parent;
            Transform root = (group == null) ? null : group.parent;
            if (root == null)
            {
                return;
            }
            float sx = Mirror();
            Quaternion groupRot = root.rotation * group.localRotation;
            Vector4 drawn = root.localToWorldMatrix.GetColumn(3);
            Vector3 origin = new Vector3(drawn.x, drawn.y, drawn.z) + root.rotation * group.localPosition;
            Quaternion back = Quaternion.Inverse(groupRot);
            float level = go.transform.localPosition.y;
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
            {
                Vessel v = loaded[i];
                if (v == null || !v.isEVA || v.rootPart == null)
                {
                    continue;
                }
                Vector3 local = back * (v.rootPart.transform.position - origin);
                if (Mathf.Abs(local.y - level) < 3f && Mathf.Abs(local.x) < 2000f && Mathf.Abs(local.z) < 2000f)
                {
                    evaAt.Add(new Vector2(local.x * sx, local.z));
                }
            }
        }

        private static Vector2 Apart(Vector2 pos, GameObject go, float scale, bool sitting)
        {
            if (go == null)
            {
                return pos;
            }
            int me = -1;
            for (int i = bodyOf.Count - 1; i >= 0; i--)
            {
                if (bodyOf[i] == null)
                {
                    // left the zoo
                    bodyOf.RemoveAt(i);
                    bodyAt.RemoveAt(i);
                    bodyR.RemoveAt(i);
                    bodySeated.RemoveAt(i);
                    bodyFrame.RemoveAt(i);
                    if (me > i)
                    {
                        me--;
                    }
                }
                else if (bodyOf[i] == go)
                {
                    me = i;
                }
            }
            int now = Time.frameCount;
            if (me < 0)
            {
                me = bodyOf.Count;
                bodyOf.Add(go);
                bodyAt.Add(pos);
                bodyR.Add(0f);
                bodySeated.Add(false);
                bodyFrame.Add(now);
            }
            // a body not placed for a while (the crowd was hidden) starts again from where it is
            Vector2 step = (now - bodyFrame[me] <= 2) ? pos - bodyAt[me] : Vector2.zero;
            Vector2 dir = (step.sqrMagnitude > 1e-8f) ? step.normalized : Vector2.zero;
            float r = bodyRadius * Mathf.Max(0.5f, scale);
            bodyR[me] = r;
            bodySeated[me] = sitting;
            bodyFrame[me] = now;
            if (sitting)
            {
                bodyAt[me] = pos;
                return pos;
            }
            Vector2 right = new Vector2(dir.y, -dir.x);
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Vector2 from = pos;
            Evas(go);
            // three rounds: stepping clear of one kerbal can be a step into another (the first round also steps aside)
            for (int round = 0; round < 3; round++)
            {
                Vector2 push = Vector2.zero;
                for (int i = 0; i < bodyOf.Count; i++)
                {
                    if (i == me || now - bodyFrame[i] > 2)
                    {
                        continue;
                    }
                    Vector2 d = pos - bodyAt[i];
                    float dist = d.magnitude;
                    float touch = r + bodyR[i];
                    if (dist >= touch + 0.8f)
                    {
                        continue;
                    }
                    if (round == 0 && dir != Vector2.zero && Vector2.Dot(dir, -d) > 0.2f * dist)
                    {
                        // somebody ahead: step to the right
                        push += right * (Mathf.Clamp01(1f - (dist - touch) / 0.8f) * dt);
                    }
                    if (dist < touch)
                    {
                        Vector2 away = (dist > 1e-4f) ? d / dist : ((dir != Vector2.zero) ? right : new Vector2(1f, 0f));
                        push += away * ((touch - dist) * (bodySeated[i] ? 1f : 0.5f));
                    }
                }
                // kerbals on EVA, the player's or any other: they do not give way, the zoo kerbal does
                for (int i = 0; i < evaAt.Count; i++)
                {
                    Vector2 d = pos - evaAt[i];
                    float dist = d.magnitude;
                    float touch = r + bodyRadius;
                    if (dist >= touch + 0.8f)
                    {
                        continue;
                    }
                    if (round == 0 && dir != Vector2.zero && Vector2.Dot(dir, -d) > 0.2f * dist)
                    {
                        push += right * (Mathf.Clamp01(1f - (dist - touch) / 0.8f) * dt);
                    }
                    if (dist < touch)
                    {
                        Vector2 away = (dist > 1e-4f) ? d / dist : ((dir != Vector2.zero) ? right : new Vector2(1f, 0f));
                        push += away * (touch - dist);
                    }
                }
                if (push.sqrMagnitude < 1e-10f)
                {
                    break;
                }
                pos += push;
            }
            if ((pos - from).magnitude > 0.3f)
            {
                pos = from + (pos - from).normalized * 0.3f;
            }
            bodyAt[me] = pos;
            return pos;
        }

        /// <summary>How far, across the ground, a body of radius r at p has to move to be clear of a collider.</summary>
        public static Vector3 Away(Collider c, Vector3 p, Vector3 up, float r)
        {
            Vector3 q = c.ClosestPoint(p);
            Vector3 d = Vector3.ProjectOnPlane(p - q, up);
            if ((q - p).sqrMagnitude < 1e-8f || d.sqrMagnitude < 1e-8f)
            {
                // inside it: out the nearest way across, from its middle
                Vector3 from = Vector3.ProjectOnPlane(p - c.bounds.center, up);
                if (from.sqrMagnitude < 1e-8f)
                {
                    from = Vector3.ProjectOnPlane(Vector3.right, up);
                }
                return from.normalized * r;
            }
            float dist = d.magnitude;
            return (dist < r) ? d / dist * (r - dist) : Vector3.zero;
        }

        // the zoo's mirror (ZooBuilder.sx), found again each frame
        internal static float Mirror()
        {
            if (Time.frameCount != mirrorFrame)
            {
                mirrorFrame = Time.frameCount;
                mirror = 1f;
                try
                {
                    object facility = Instance(typeof(ZooKerbals).Assembly, "Xenobiology.ZooFacility");
                    System.Reflection.FieldInfo bf = (facility == null) ? null : facility.GetType().GetField("builder", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    object builder = (bf == null) ? null : bf.GetValue(facility);
                    System.Reflection.FieldInfo sf = (builder == null) ? null : builder.GetType().GetField("sx", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    if (sf != null)
                    {
                        mirror = ((float)sf.GetValue(builder) < 0f) ? -1f : 1f;
                    }
                }
                catch (Exception)
                {
                    mirror = 1f;
                }
            }
            return mirror;
        }
        private static int mirrorFrame = -1;
        private static float mirror = 1f;

        private static object Instance(System.Reflection.Assembly mod, string type)
        {
            Type t = mod.GetType(type);
            System.Reflection.PropertyInfo p = (t == null) ? null : t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            return (p == null) ? null : p.GetValue(null, null);
        }
    }
}
