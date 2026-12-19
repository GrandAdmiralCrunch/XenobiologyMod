// Sits on the model of a visitor who carries something: after the animation has moved the bones it poses the arms. A balloon floats on its string
// above the right hand; a camera is carried in the right hand and, at an exhibit, raised to the eyes with both. Keepers:
// a clipboard is hugged to the chest with the left arm and, at an exhibit, read and written on; a coffee mug is carried
// in the left hand and, at an exhibit, sipped from.
using UnityEngine;

namespace Xenobiology
{
    public class ZooKerbalHands : MonoBehaviour
    {
        public float pace;                  // how fast the visitor walks, m/s; 0 when standing or sitting
        public bool looking;                // standing at an exhibit
        // upper arm, elbow, its second half, wrist, fingers, their second half
        private Transform[] right = new Transform[6];
        private Transform[] left = new Transform[6];
        private Transform[] body = new Transform[4];        // spine, neck, right and left shoulder
        private Quaternion[] bodyWas = new Quaternion[4];
        private Quaternion[] bodySet = new Quaternion[4];
        private Transform eyeL, eyeR, jaw;
        private Transform balloon, thread;
        private Transform held;             // a camera
        private Vector3 grip;               // from the hand to the camera's foot, on a full-sized kerbal
        private Vector3 aim;                // from the place in front of the eyes to the camera's foot
        private float shot;                 // 0 the thing is carried, 1 the camera is at the eyes, the clipboard up, the mug at the lips
        private Transform board, pen, mug;
        private float length;               // of the string, m
        private float seed;
        private Vector3 lean;

        private static Mesh balloonMesh, threadMesh;
        private static Material[] colors = new Material[6];
        private static Material threadMaterial, penMaterial;

        // Where the balloon hand is, on a full-sized kerbal: in front of the right shoulder, the fist up, the palm forward.
        // The model's origin is 0.262 m above its feet, its right is +x and it faces +z.
        private static Vector3 HandAt = new Vector3(0.195f, 0.065f, 0.10f);
        private static Vector3 ElbowTo = new Vector3(0.6f, -1f, -0.1f);

        /// <summary>Finds the bones; false if this is not the kerbal it should be.</summary>
        private bool FindArms()
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                string n = t.name;
                if (n.StartsWith("bn_r_"))
                {
                    Arm(right, n.Substring(5), t);
                }
                else if (n.StartsWith("bn_l_"))
                {
                    Arm(left, n.Substring(5), t);
                }
                if (n == "bn_spc01")
                {
                    body[0] = t;
                }
                else if (n == "bn_neck01")
                {
                    body[1] = t;
                }
                else if (n == "bn_r_shld01")
                {
                    body[2] = t;
                }
                else if (n == "bn_l_shld01")
                {
                    body[3] = t;
                }
                else if (n == "jntDrv_l_eye01")
                {
                    eyeL = t;
                }
                else if (n == "jntDrv_r_eye01")
                {
                    eyeR = t;
                }
                else if (n == "be_upperJawEnd01")
                {
                    jaw = t;
                }
            }
            return All(right);
        }

        private static void Arm(Transform[] arm, string n, Transform t)
        {
            int i = (n == "arm01 1") ? 0 : ((n == "elbow_a01") ? 1 : ((n == "elbow_b01") ? 2 : ((n == "wrist01") ? 3 : ((n == "mid_a01") ? 4 : ((n == "mid_b01") ? 5 : -1)))));
            if (i >= 0)
            {
                arm[i] = t;
            }
        }

        private static bool All(Transform[] t)
        {
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == null)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Hands the kerbal a balloon. scale: the visitor's size, 1 for a grown-up.</summary>
        public bool GiveBalloon(float scale, int layer)
        {
            if (!FindArms() || scale < 0.1f)
            {
                return false;
            }
            Material m = Paint(Random.Range(0, 6));
            if (m == null)
            {
                return false;
            }
            seed = Random.Range(0f, 100f);
            length = (0.42f + 0.2f * scale) * Random.Range(0.9f, 1.15f);
            // the model is scaled to the visitor's size; the balloon of a child is nearly as big as a grown-up's
            float size = (0.6f + 0.4f * scale) * Random.Range(0.94f, 1.06f) / scale;
            thread = Piece("string", ThreadMesh(), ThreadMaterial(), layer);
            thread.localScale = new Vector3(0.0035f / scale, length / scale, 0.0035f / scale);
            balloon = Piece("balloon", BalloonMesh(), m, layer);
            balloon.localScale = new Vector3(size, size, size);
            return true;
        }

        /// <summary>Hands the kerbal a camera, at random (n below 0) from those installed: four of Near Future Props, two of
        /// HabTechProps. Children get the small one.</summary>
        public bool GiveCamera(int n, float scale, int layer)
        {
            if (!FindArms())
            {
                return false;
            }
            bool any = n < 0;
            if (any)
            {
                n = (scale < 0.8f) ? 0 : Random.Range(0, 6);
            }
            for (int i = 0; i < 6; i++)
            {
                if (GiveThisCamera(n, layer))
                {
                    return true;
                }
                if (!any)
                {
                    return false;
                }
                n = (n + 1) % 6;
            }
            return false;
        }

        private bool GiveThisCamera(int n, int layer)
        {
            string nf = "NearFutureProps/Props/Cameras/NF_CAMERA_";
            string ht = "HabTechProps/Props/htProps_Camera";
            string lens = null;
            string model;
            grip = new Vector3(-0.075f, -0.045f, -0.010f);
            aim = new Vector3(0f, -0.062f, -0.005f);
            if (n == 0)
            {
                model = nf + "Disposable";
                grip = new Vector3(-0.064f, -0.030f, -0.005f);
                aim = new Vector3(0f, -0.034f, -0.012f);
            }
            else if (n < 4)
            {
                model = nf + ((n == 1) ? "DSLR" : ((n == 2) ? "DSLR_L" : "DSLR_XL"));
            }
            else
            {
                model = ht + "DSLR";
                lens = ht + ((n == 4) ? "LensStandard" : "LensTelephoto");
                grip = new Vector3(-0.074f, -0.042f, -0.008f);
                aim = new Vector3(0.004f, -0.050f, 0.008f);
            }
            if (!GameDatabase.Instance.ExistsModel(model) || (lens != null && !GameDatabase.Instance.ExistsModel(lens)))
            {
                return false;
            }
            GameObject g = new GameObject("camera");
            g.transform.SetParent(transform, false);
            AddModel(g.transform, model, lens != null);
            if (lens != null)
            {
                AddModel(g.transform, lens, true);
            }
            Transform[] all = g.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                all[i].gameObject.layer = layer;
            }
            held = g.transform;
            seed = Random.Range(0f, 100f);
            return true;
        }

        // A keeper's hands (keepers are made once, so what one carries never changed; they
        // should put it down and pick again "about every 15 minutes to keep their look fresh", then "every 5 minutes, actually"). Every
        // 4 to 6 minutes of game time, when the keeper is not at an exhibit using it, the thing in hand goes and the
        // odds are rolled again: nothing one time in two, else a mug of coffee one time in four, else a clipboard.
        private bool keeper;
        private int keeperLayer;
        private float nextPick;

        /// <summary>Makes these a keeper's hands: something to carry by the odds, picked again every 5 minutes or so.</summary>
        public void Keeper(int layer)
        {
            keeper = true;
            keeperLayer = layer;
            Pick();
        }

        private void Pick()
        {
            nextPick = Time.time + Random.Range(4f, 6f) * 60f;
            Drop();
            if (Random.value < 0.5f)
            {
                if (Random.value < 0.25f)
                {
                    GiveMug(keeperLayer);
                }
                else
                {
                    GiveClipboard(keeperLayer);
                }
            }
        }

        // puts down the clipboard and pen or the mug, and lets the body stand as the animation has it
        private void Drop()
        {
            if (board != null)
            {
                Destroy(board.gameObject);
            }
            if (pen != null)
            {
                Destroy(pen.gameObject);
            }
            if (mug != null)
            {
                Destroy(mug.gameObject);
            }
            board = null;
            pen = null;
            mug = null;
            shot = 0f;
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != null && body[i].localRotation == bodySet[i])
                {
                    body[i].localRotation = bodyWas[i];
                }
            }
        }

        /// <summary>Hands a keeper a clipboard with a log on it.</summary>
        public bool GiveClipboard(int layer)
        {
            string model = "NearFutureProps/Props/Paper/Clipboard/NF_PAPR_Clipboard_Log";
            if (!FindArms() || !All(left) || !All(body) || !GameDatabase.Instance.ExistsModel(model))
            {
                return false;
            }
            board = Prop("clipboard", model, 0.75f, layer);
            pen = Piece("pen", ThreadMesh(), PenMaterial(), layer);
            pen.localScale = new Vector3(0.0045f, 0.085f, 0.0045f);
            seed = Random.Range(0f, 100f);
            return true;
        }

        /// <summary>Hands a keeper a mug of coffee.</summary>
        public bool GiveMug(int layer)
        {
            int n = Random.Range(0, 3);
            string model = "NearFutureProps/Props/Food/Coffee/NF_FOOD_CoffeeMug_" + ((n == 0) ? "Blank" : ((n == 1) ? "Flag" : "PTMC"));
            if (!FindArms() || !All(left) || !All(body) || !GameDatabase.Instance.ExistsModel(model))
            {
                return false;
            }
            mug = Prop("mug", model, 1f, layer);
            seed = Random.Range(0f, 100f);
            return true;
        }

        private Transform Prop(string name, string model, float size, int layer)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(transform, false);
            g.transform.localScale = new Vector3(size, size, size);
            AddModel(g.transform, model, false);
            Transform[] all = g.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                all[i].gameObject.layer = layer;
            }
            return g.transform;
        }

        // HabTechProps' camera points backward and is a size bigger than the others
        private static void AddModel(Transform to, string model, bool habTech)
        {
            GameObject m = UnityEngine.Object.Instantiate(GameDatabase.Instance.GetModelPrefab(model));
            m.name = "model";
            m.transform.SetParent(to, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = habTech ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            m.transform.localScale = m.transform.localScale * (habTech ? 0.82f : 1f);
            Collider[] c = m.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < c.Length; i++)
            {
                DestroyImmediate(c[i]);
            }
            m.SetActive(true);
        }

        private Transform Piece(string name, Mesh mesh, Material m, int layer)
        {
            GameObject g = new GameObject(name);
            g.layer = layer;
            g.transform.SetParent(transform, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            return g.transform;
        }

        private void LateUpdate()
        {
            if (keeper && Time.time >= nextPick && !looking)
            {
                Pick();
            }
            if (right[3] == null)
            {
                return;
            }
            if (held != null)
            {
                shot = Mathf.MoveTowards(shot, WantsPhoto() ? 1f : 0f, Time.deltaTime / 0.7f);
                HoldCamera();
            }
            else if (balloon != null && thread != null)
            {
                HoldBalloon();
            }
            else if (board != null)
            {
                shot = Mathf.MoveTowards(shot, looking ? 1f : 0f, Time.deltaTime / 0.8f);
                HoldClipboard();
            }
            else if (mug != null)
            {
                shot = Mathf.MoveTowards(shot, WantsSip() ? 1f : 0f, Time.deltaTime / 0.9f);
                HoldMug();
            }
        }

        /// <summary>At an exhibit: a sip every 11 seconds.</summary>
        private bool WantsSip()
        {
            return looking && mug != null && Mathf.Repeat(Time.time + seed, 11f) < 3f;
        }

        // how far the walk has moved the chest from where it is when the kerbal stands still, on a full-sized kerbal
        private Vector3 Sway()
        {
            return transform.InverseTransformPoint(body[1].position) - new Vector3(0f, 0.086f, -0.031f);
        }

        private void HoldClipboard()
        {
            Transform k = transform;
            float w = Mathf.SmoothStep(0f, 1f, shot);
            Vector3 sway = Sway();
            if (w > 0f)
            {
                Bend(0, k.right, 4f * w);
                Bend(1, k.right, 14f * w);
            }
            // the left arm: around the board, or under it
            Vector3 wrist = Vector3.Lerp(new Vector3(-0.095f, -0.005f, 0.125f), new Vector3(-0.09f, -0.022f, 0.10f), w) + sway;
            Vector3 pole = Vector3.Lerp(new Vector3(-1f, -0.6f, 0.1f), new Vector3(-1f, -0.8f, -0.2f), w);
            Quaternion hand = Quaternion.Slerp(Hand(new Vector3(-0.93f, -0.12f, -0.2f), new Vector3(-0.2f, 0f, 1f)), Hand(new Vector3(-0.6f, -0.15f, -0.78f), new Vector3(0f, -1f, 0.2f)), w);
            Reach(left, k.TransformPoint(wrist), k.TransformDirection(pole), k.rotation * hand, 8f);
            if (w > 0f)
            {
                // the right hand writes for 5 of every 8 seconds
                float t = Time.time + seed;
                Vector3 to = new Vector3(0.095f, 0.10f, 0.095f);
                if (Mathf.Repeat(t, 8f) < 5f)
                {
                    to += new Vector3(0.006f * Mathf.Sin(t * 9f) - 0.012f * Mathf.Sin(t * 1.3f), 0f, 0.004f * Mathf.Sin(t * 13f));
                }
                Quaternion[] was = new Quaternion[6];
                for (int i = 0; i < 6; i++)
                {
                    was[i] = right[i].localRotation;
                }
                Reach(right, k.TransformPoint(to + sway), k.TransformDirection(new Vector3(1f, -0.6f, -0.3f)), k.rotation * Hand(new Vector3(-0.5f, 0.05f, 0.86f), new Vector3(-0.3f, -0.9f, 0.2f)), 30f);
                for (int i = 0; i < 6; i++)
                {
                    right[i].localRotation = Quaternion.Slerp(was[i], right[i].localRotation, w);
                }
            }
            // the board's clip is at its -x end, the paper on its +y side
            Quaternion carried = Hand(new Vector3(-0.12f, -0.99f, 0f), new Vector3(0f, 0.12f, -1f));
            Quaternion read = Hand(new Vector3(0f, -0.45f, -0.89f), new Vector3(0f, 0.89f, -0.45f));
            board.position = k.TransformPoint(Vector3.Lerp(new Vector3(-0.005f, 0.02f, 0.103f), new Vector3(-0.01f, 0.06f, 0.17f), w) + sway);
            board.rotation = k.rotation * Quaternion.Slerp(carried, read, w);
            bool writing = w > 0.6f;
            if (pen.gameObject.activeSelf != writing)
            {
                pen.gameObject.SetActive(writing);
            }
            if (writing)
            {
                pen.position = right[5].position + k.TransformVector(new Vector3(-0.012f, -0.026f, 0.006f));
                pen.rotation = Quaternion.FromToRotation(k.up, k.TransformDirection(new Vector3(0.45f, 0.8f, -0.4f))) * k.rotation;
            }
        }

        private void HoldMug()
        {
            Transform k = transform;
            float w = Mathf.SmoothStep(0f, 1f, shot);
            Vector3 sway = Sway();
            if (w > 0f)
            {
                Bend(1, k.right, -6f * w);
            }
            Vector3 cup = new Vector3(-0.008f, 0.205f, 0.152f);        // where it is sipped from
            if (jaw != null)
            {
                cup = k.InverseTransformPoint(jaw.position) + new Vector3(-0.008f, -0.024f, 0.055f);
            }
            Vector3 wrist = Vector3.Lerp(new Vector3(-0.12f, -0.01f, 0.10f) + sway, cup + new Vector3(-0.077f, -0.08f, -0.042f), w);
            Vector3 pole = Vector3.Lerp(new Vector3(-0.8f, -1f, -0.2f), new Vector3(-1f, -0.7f, -0.1f), w);
            Quaternion hand = Quaternion.Slerp(Hand(new Vector3(-0.25f, -0.2f, -0.94f), new Vector3(-0.95f, 0f, 0.3f)), Hand(new Vector3(-0.4f, -0.75f, -0.5f), new Vector3(-0.85f, 0.3f, 0.4f)), w);
            Reach(left, k.TransformPoint(wrist), k.TransformDirection(pole), k.rotation * hand, 28f);
            Vector3 held = k.InverseTransformPoint(left[4].position) + new Vector3(0.05f, 0.012f, 0.005f);
            mug.position = k.TransformPoint(Vector3.Lerp(held, cup, w));
            // tipped only when it is nearly at the lips
            mug.rotation = k.rotation * Quaternion.AngleAxis(-38f * Mathf.Clamp01(w * 2f - 1f), Vector3.right);
        }

        /// <summary>At an exhibit the camera is up for 4.5 of every 10 seconds.</summary>
        private bool WantsPhoto()
        {
            return looking && held != null && eyeL != null && eyeR != null && All(left) && All(body) && Mathf.Repeat(Time.time + seed, 10f) < 4.5f;
        }

        /// <summary>Wants a still body (the plain idle) for what the hands are doing.</summary>
        public bool Busy()
        {
            return shot > 0f || WantsPhoto() || WantsSip() || (board != null && looking);
        }

        private void HoldCamera()
        {
            Transform k = transform;
            float w = Mathf.SmoothStep(0f, 1f, shot);
            Vector3 front = Vector3.zero;       // before the eyes
            if (w > 0f)
            {
                // a kerbal's arms are short: the head comes down to the camera as well
                Bend(0, k.right, 8f * w);
                Bend(1, k.right, 14f * w);
                Bend(2, k.forward, 12f * w);
                Bend(3, k.forward, -12f * w);
                front = k.InverseTransformPoint((eyeL.position + eyeR.position) * 0.5f) + new Vector3(0f, 0f, 0.085f);
            }
            // carried in the right hand, in front of the chest; walking, it swings and rocks (Swing)
            Vector3 bob;
            Quaternion rock;
            Swing(w, out bob, out rock);
            Vector3 wrist = Vector3.Lerp(new Vector3(0.125f, -0.015f, 0.10f) + bob, front + new Vector3(0.072f, -0.10f, -0.035f), w);
            Vector3 pole = Vector3.Lerp(new Vector3(0.7f, -1f, -0.3f), new Vector3(1f, -0.7f, -0.2f), w);
            Quaternion hand = Quaternion.Slerp(rock * Hand(new Vector3(-0.15f, 0.45f, 0.88f), new Vector3(-0.84f, -0.54f, -0.05f)), Hand(new Vector3(-0.05f, 0.92f, 0.35f), new Vector3(-0.98f, -0.1f, 0.1f)), w);
            Reach(right, k.TransformPoint(wrist), k.TransformDirection(pole), k.rotation * hand, 20f);
            if (w > 0f)
            {
                Quaternion[] was = new Quaternion[6];
                for (int i = 0; i < 6; i++)
                {
                    was[i] = left[i].localRotation;
                }
                hand = Hand(new Vector3(-0.05f, -0.92f, -0.35f), new Vector3(-0.98f, 0.1f, -0.1f));
                Reach(left, k.TransformPoint(front + new Vector3(-0.072f, -0.10f, -0.035f)), k.TransformDirection(new Vector3(-1f, -0.7f, -0.2f)), k.rotation * hand, 20f);
                for (int i = 0; i < 6; i++)
                {
                    left[i].localRotation = Quaternion.Slerp(was[i], left[i].localRotation, w);
                }
            }
            held.position = Vector3.Lerp(right[4].position + k.TransformVector(rock * grip), k.TransformPoint(front + aim), w);
            held.rotation = k.rotation * rock;
        }

        /// <summary>
        /// A carried camera on the move (it stayed level while the rest of the kerbal bobbed, and
        /// kerbals are clumsy). The hand rides on the chest's own bob and roll from the walk clip, swings with the stride
        /// (once to and fro every two steps, timed by the clip) and the camera rocks in it, its nose a little behind the
        /// hand, with a slow wobble on top that no two kerbals share. The hand's swing goes out in front more than back, so
        /// the camera keeps clear of the belly. All of it fades out as the kerbal stops or raises the camera (w).
        /// </summary>
        private void Swing(float w, out Vector3 bob, out Quaternion rock)
        {
            bob = Vector3.zero;
            rock = Quaternion.identity;
            float phase;
            float g = Stride(out phase) * (1f - w);
            if (g <= 0.001f || !All(body))
            {
                return;
            }
            float a = phase * 2f * Mathf.PI;
            float t = Time.time + seed;
            float wobble = Mathf.Sin(t * 1.7f) * 0.6f + Mathf.Sin(t * 2.9f + 1.3f) * 0.4f;
            float fore = Mathf.Sin(a);
            bob = Sway() * g + g * new Vector3(
                0.012f * Mathf.Sin(a + 0.5f),                           // across, with each step
                0.010f * Mathf.Cos(2f * a) - 0.004f,                    // up and down, twice a stride
                (fore > 0f ? 0.022f : 0.009f) * fore + 0.004f);         // to and fro, more out than in
            rock = Quaternion.Euler(
                g * (11f * Mathf.Sin(a - 0.7f) + 3f * wobble),          // nose down and up, behind the hand
                g * (6f * Mathf.Sin(a + 1.1f)),                         // turning left and right
                g * (8f * Mathf.Sin(a) + 4f * wobble));                 // rolling from foot to foot
        }

        /// <summary>How much of the walk or run clip is playing (0 to 1), and where in its cycle it is (0 to 1).</summary>
        private float Stride(out float phase)
        {
            phase = 0f;
            if (anim == null)
            {
                anim = GetComponent<Animation>();
                if (anim == null)
                {
                    return 0f;
                }
            }
            float most = 0f;
            AnimationState s = anim["wkC_forward"];
            if (s != null && s.enabled && s.weight > most)
            {
                most = s.weight;
                phase = Mathf.Repeat(s.normalizedTime, 1f);
            }
            s = anim["wkC_run"];
            if (s != null && s.enabled && s.weight > most)
            {
                most = s.weight;
                phase = Mathf.Repeat(s.normalizedTime, 1f);
            }
            return Mathf.Clamp01(most) * Mathf.Clamp01(pace * 2f);
        }
        private Animation anim;

        /// <summary>Turns a bone of the body by some degrees more than the animation did; not again and again when the
        /// animation stands still (the game is paused).</summary>
        private void Bend(int i, Vector3 axis, float degrees)
        {
            Quaternion now = body[i].localRotation;
            if (now == bodySet[i])
            {
                now = bodyWas[i];
            }
            bodyWas[i] = now;
            body[i].localRotation = now;
            body[i].rotation = Quaternion.AngleAxis(degrees, axis) * body[i].rotation;
            bodySet[i] = body[i].localRotation;
        }

        private void HoldBalloon()
        {
            Transform k = transform;
            Reach(right, k.TransformPoint(HandAt), k.TransformDirection(ElbowTo), k.rotation * Hand(new Vector3(0.10f, 0.95f, 0.30f), new Vector3(-0.04f, -0.86f, 0.52f)), 42f);
            // The balloon trails behind a walker and sways a little. Only the tilt of the string is remembered, not a place:
            // the world's origin jumps in flight.
            float t = Time.time + seed;
            Vector3 to = k.forward * (-0.2f * pace + 0.05f * Mathf.Sin(t * 0.63f)) + k.right * (0.06f * Mathf.Sin(t * 0.9f) + 0.04f);
            lean = Vector3.Lerp(lean, to, 1f - Mathf.Exp(-2.5f * Time.deltaTime));
            Vector3 up = k.up;
            Vector3 dir = (up + lean).normalized;
            Vector3 hand = right[5].position;
            Quaternion along = Quaternion.FromToRotation(up, dir) * k.rotation;
            thread.position = hand;
            thread.rotation = along;
            balloon.position = hand + dir * length;
            balloon.rotation = along;
        }

        /// <summary>A hand's rotation on the kerbal, from where its x (the fingers of the right hand, the wrist of the left)
        /// and its y (the palm, or its back) point.</summary>
        private static Quaternion Hand(Vector3 x, Vector3 y)
        {
            Vector3 z = Vector3.Cross(x, y);
            return Quaternion.LookRotation(z, Vector3.Cross(z, x));
        }

        /// <summary>Two-bone arm: the wrist goes to a place, the elbow points the given way, the hand is turned and closed.
        /// It starts from the model's own bind pose, not from the animation, so the sleeve never twists.</summary>
        private static void Reach(Transform[] arm, Vector3 target, Vector3 pole, Quaternion hand, float closed)
        {
            arm[0].localRotation = new Quaternion(-0.010f, -0.123f, -0.063f, 0.990f);
            arm[1].localRotation = new Quaternion(0.001f, 0f, 0.006f, 1f);
            arm[2].localRotation = new Quaternion(0.001f, 0.040f, 0.021f, 0.999f);
            Vector3 a = arm[0].position;
            Vector3 e = arm[1].position;
            Vector3 w = arm[3].position;
            float l1 = (e - a).magnitude;
            float l2 = (w - e).magnitude;
            if (l1 < 0.001f || l2 < 0.001f)
            {
                return;
            }
            Vector3 u = (target - a).normalized;
            float d = Mathf.Clamp((target - a).magnitude, Mathf.Abs(l1 - l2) + 0.001f, (l1 + l2) * 0.998f);
            float c = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            Vector3 side = Vector3.ProjectOnPlane(pole, u).normalized;
            Vector3 e2 = a + u * (l1 * c) + side * (l1 * Mathf.Sqrt(1f - c * c));
            arm[0].rotation = Quaternion.FromToRotation(e - a, e2 - a) * arm[0].rotation;
            e = arm[1].position;
            arm[1].rotation = Quaternion.FromToRotation(arm[3].position - e, a + u * d - e) * arm[1].rotation;
            arm[3].rotation = hand;
            arm[4].localRotation = new Quaternion(0.003f, 0.008f, 0.046f, 0.999f) * Quaternion.AngleAxis(closed, Vector3.forward);
            arm[5].localRotation = new Quaternion(-0.010f, -0.024f, 0.313f, 0.949f) * Quaternion.AngleAxis(closed * 0.66f, Vector3.forward);
        }

        // ---- the looks of it ------------------------------------------------------------------------------------
        /// <summary>A balloon 0.26 m wide and 0.34 m tall; its origin is the knot the string is tied to.</summary>
        private static Mesh BalloonMesh()
        {
            if (balloonMesh == null)
            {
                float[] r = new float[19];
                float[] y = new float[19];
                r[0] = 0f;
                y[0] = -0.010f;
                r[1] = 0.016f;
                y[1] = -0.012f;
                r[2] = 0.006f;
                y[2] = 0f;
                for (int i = 0; i < 16; i++)
                {
                    float a = Mathf.PI * (0.06f + 0.94f * i / 15f);
                    r[3 + i] = 0.132f * Mathf.Sin(a) * (1f - 0.14f * Mathf.Cos(a));
                    y[3 + i] = 0.172f - 0.168f * Mathf.Cos(a);
                }
                r[18] = 0f;
                balloonMesh = Turn(r, y, 20, "xenozoo_balloon");
            }
            return balloonMesh;
        }

        /// <summary>1 m tall, 1 m in radius: scaled to a string.</summary>
        private static Mesh ThreadMesh()
        {
            if (threadMesh == null)
            {
                float[] r = new float[2];
                float[] y = new float[2];
                r[0] = 1f;
                r[1] = 1f;
                y[1] = 1f;
                threadMesh = Turn(r, y, 6, "xenozoo_string");
            }
            return threadMesh;
        }

        /// <summary>A shape turned on a lathe.</summary>
        private static Mesh Turn(float[] r, float[] y, int around, string name)
        {
            Vector3[] v = new Vector3[r.Length * around];
            int[] tri = new int[(r.Length - 1) * around * 6];
            int n = 0;
            for (int j = 0; j < r.Length; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    float a = 2f * Mathf.PI * i / around;
                    v[j * around + i] = new Vector3(r[j] * Mathf.Cos(a), y[j], r[j] * Mathf.Sin(a));
                    if (j + 1 < r.Length)
                    {
                        int here = j * around + i;
                        int next = j * around + (i + 1) % around;
                        tri[n++] = here;
                        tri[n++] = here + around;
                        tri[n++] = next;
                        tri[n++] = next;
                        tri[n++] = here + around;
                        tri[n++] = next + around;
                    }
                }
            }
            Mesh m = new Mesh();
            m.name = name;
            m.vertices = v;
            m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // the mod's own balloon colors
        private static Material Paint(int n)
        {
            if (colors[n] == null)
            {
                Shader s = Shader.Find("KSP/Specular");
                if (s == null)
                {
                    return null;
                }
                Color c = new Color(0.95f, 0.20f, 0.25f);
                if (n == 1)
                {
                    c = new Color(0.20f, 0.55f, 0.95f);
                }
                else if (n == 2)
                {
                    c = new Color(0.98f, 0.85f, 0.20f);
                }
                else if (n == 3)
                {
                    c = new Color(0.40f, 0.85f, 0.40f);
                }
                else if (n == 4)
                {
                    c = new Color(0.85f, 0.40f, 0.90f);
                }
                else if (n == 5)
                {
                    c = new Color(0.98f, 0.55f, 0.15f);
                }
                colors[n] = new Material(s);
                colors[n].color = c;
                colors[n].SetColor("_SpecColor", new Color(0.45f, 0.45f, 0.45f, 1f));
                colors[n].SetFloat("_Shininess", 0.35f);
            }
            return colors[n];
        }

        private static Material PenMaterial()
        {
            if (penMaterial == null)
            {
                penMaterial = new Material(Shader.Find("KSP/Diffuse"));
                penMaterial.color = new Color(0.10f, 0.14f, 0.42f);
            }
            return penMaterial;
        }

        private static Material ThreadMaterial()
        {
            if (threadMaterial == null)
            {
                threadMaterial = new Material(Shader.Find("KSP/Diffuse"));
                threadMaterial.color = new Color(0.92f, 0.88f, 0.70f);
            }
            return threadMaterial;
        }
    }
}
