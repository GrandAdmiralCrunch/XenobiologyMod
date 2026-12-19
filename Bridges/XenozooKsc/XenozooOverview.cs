using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using KSP.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Xenobiology;

// The zoo overview at the Space Center: a "Zoo Overview" button in the Xenozoo window moves the
// camera to the zoo. There: right drag turns, the wheel zooms, the arrow keys (or WASD, or a middle drag) move about, a
// click on a visitor, a keeper or an animal follows them, a right click or Esc goes back to the overview, a right click
// in the overview centers it again, and the flight scene's own "space center" button at the top of the screen returns
// to the normal view. The camera flies there and back (Flight, below), as Seamless does between scenes.
//  - The stock camera (SpaceCenterCamera2) is left as it is and only told to ignore input; the game's camera is taken off
//    it and hung on an object at the top of the scene. Under the stock one it would move in steps of 0.25 m: that hangs
//    below the planet, 3000 km from its origin.
//  - The kerbals have no colliders. A click is tested against an upright capsule around each of them, and against the
//    boxes around an animal's skins, so a click on empty ground does nothing, and of several under the cursor the one nearest to
//    the camera is taken. What is behind a wall cannot be clicked; glass, nets, bars and fences are seen through.
//  - Before any change of scene the camera goes back to where it was, so that KSP (and Seamless) find everything as usual.
[KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
[DefaultExecutionOrder(10000)]      // after ZooVisitors.Update has placed the kerbals for this frame
public class XenozooOverview : MonoBehaviour
{
    public struct View
    {
        public Vector3 focus;       // in the zoo's frame: x along the shore, y up, z toward the sea
        public float yaw, pitch, dist;

        public static View Blend(View a, View b, float k)
        {
            View v;
            v.focus = Vector3.LerpUnclamped(a.focus, b.focus, k);
            v.yaw = a.yaw + Mathf.DeltaAngle(a.yaw, b.yaw) * k;
            v.pitch = Mathf.LerpUnclamped(a.pitch, b.pitch, k);
            v.dist = Mathf.Exp(Mathf.LerpUnclamped(Mathf.Log(a.dist), Mathf.Log(b.dist), k));
            return v;
        }
    }

    // A camera move from the Space Center's view to the zoo ("a Seamless style transition"): it turns to
    // where it is going and flies there, slowly near both ends. The way back is the same, backwards: turning round to the
    // Space Center and there to its own view made one dizzy. Everything in the zoo's frame.
    private struct Pose
    {
        public Vector3 at;
        public float yaw, pitch;

        public Quaternion Turn { get { return Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right); } }
    }

    private sealed class Flight
    {
        private const int Steps = 120;
        private readonly Pose a, b;         // the Space Center's view, the zoo's
        private readonly Vector3 look;      // what there is to see at the zoo
        private readonly bool back;
        private readonly float turn;        // from the first direction to the last
        private readonly float length;      // s
        private readonly float[] way = new float[Steps + 1];    // how much the view has changed by each step of the way
        private readonly Pose[] poses = new Pose[Steps + 1];
        private float time, side;

        public Flight(Pose a, Vector3 lookA, Pose b, Vector3 look, bool back)
        {
            this.a = a;
            this.b = b;
            this.look = look;
            this.back = back;
            turn = Mathf.DeltaAngle(a.yaw, b.yaw);
            // As Seamless paces its zooms: the same share of the distance to what there is to see in the same time
            poses[0] = a;
            for (int i = 1; i <= Steps; i++)
            {
                Pose p = poses[i] = At((float)i / Steps);
                Pose last = poses[i - 1];
                float near = Mathf.Max(1.5f, Mathf.Min((p.at - lookA).magnitude, (p.at - look).magnitude));
                way[i] = way[i - 1] + (p.at - last.at).magnitude / near + Quaternion.Angle(last.Turn, p.Turn) * Mathf.Deg2Rad;
            }
            length = Mathf.Clamp(1.2f + 0.5f * way[Steps], 2.2f, 5f);
        }

        /// <summary>The camera's place now; false when it has arrived.</summary>
        public bool Next(float dt, out Pose now)
        {
            time += dt;
            float x = Mathf.Min(time / length, 1f);
            float done = x - Mathf.Sin(2f * Mathf.PI * x) / (2f * Mathf.PI);
            done = (back ? 1f - done : done) * way[Steps];
            int i = 1;
            while (i < Steps && way[i] < done)
            {
                i++;
            }
            float step = way[i] - way[i - 1];
            float k = step > 1e-6f ? Mathf.Clamp01((done - way[i - 1]) / step) : 0f;
            Pose p = poses[i - 1], q = poses[i];
            now.at = Vector3.Lerp(p.at, q.at, k);
            now.yaw = Mathf.Lerp(p.yaw, q.yaw, k);
            now.pitch = Mathf.Lerp(p.pitch, q.pitch, k);
            return x < 1f;
        }

        private Pose At(float s)
        {
            Pose p;
            p.at = Vector3.LerpUnclamped(a.at, b.at, s);
            // up first or down last, and in a slight arc: clear of what stands on the ground
            float rise = b.at.y - a.at.y;
            float flatWay = new Vector2(b.at.x - a.at.x, b.at.z - a.at.z).magnitude;
            p.at.y = a.at.y + rise * (rise > 0f ? 1f - (1f - s) * (1f - s) : s * s) + Mathf.Min(60f, 0.04f * flatWay) * 4f * s * (1f - s);
            p.yaw = a.yaw + turn * Ease(s);
            p.pitch = Mathf.Lerp(a.pitch, b.pitch, Ease(s));
            // on the way it looks where it is going, unless that is right below
            Vector3 d = look - p.at;
            float flat = new Vector2(d.x, d.z).magnitude;
            float k = Ease(s / 0.35f) * (1f - Ease((s - 0.55f) / 0.45f)) * Ease((flat - 60f) / 240f);
            side += Mathf.DeltaAngle(side, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg - p.yaw);      // never the other way round halfway
            p.yaw += side * k;
            p.pitch = Mathf.Lerp(p.pitch, Mathf.Atan2(-d.y, flat) * Mathf.Rad2Deg, k);
            return p;
        }

        private static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }

    private const string Tag = XenozooKsc.Tag;
    private const string FacilityLock = "XenozooOverview";
    private const string FollowLock = "XenozooFollow";      // keeps Esc from opening the pause menu while following
    private const float MoveTime = 0.9f;

    public static XenozooOverview Instance { get; private set; }
    public static bool Active { get { return Instance != null && Instance.active; } }
    public GameObject Followed { get; private set; }

    private static bool patched;
    private static AccessTools.FieldRef<bool> windowVisible;
    private static AccessTools.FieldRef<Rect> windowRect;
    private static FieldInfo modelsField;

    private bool active;
    private Flight flight;          // on the way there or back
    private bool leaving;
    private SpaceCenterCamera2 stock;
    private Transform rig;
    private GameObject button;
    private View shown;             // where the camera is
    private View goal;              // where it is going
    private View overview;          // what to come back to from following
    private View from;              // start of a move between the two
    private float moving = 1f;      // 0..1; 1 = not moving
    private CreatureController beast;       // the animal that is followed, if it is one
    private float beastUp, beastSize;       // its middle above its feet, and how big it is
    private Vector3 downAt;
    private bool rightDownInLock;
    private float rightTurned;
    private float rightDownTime;
    private int escHold;
    private GameObject lit;
    private MaterialPropertyBlock block;
    private static readonly int Rim = Shader.PropertyToID("_RimColor");
    private static readonly int Falloff = Shader.PropertyToID("_RimFalloff");

    private void Start()
    {
        Instance = this;
        try
        {
            Patch();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "no zoo overview: " + e);
            enabled = false;
        }
    }

    private static void Patch()
    {
        if (patched)
        {
            return;
        }
        windowVisible = AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(ZooUI), "visible"));
        windowRect = AccessTools.StaticFieldRefAccess<Rect>(AccessTools.Field(typeof(ZooUI), "win"));
        modelsField = AccessTools.Field(typeof(ZooKerbals), "models");
        MethodInfo draw = AccessTools.Method(typeof(ZooUI), "Draw");
        MethodInfo stockUpdate = AccessTools.Method(typeof(SpaceCenterCamera2), "Update");
        MethodInfo load = AccessTools.Method(typeof(HighLogic), "LoadScene", new[] { typeof(GameScenes) });
        if (modelsField == null || draw == null || stockUpdate == null || load == null)
        {
            throw new MissingMethodException("Xenobiology or KSP is not as expected");
        }
        Harmony h = new Harmony("XenozooOverview");
        h.Patch(draw, new HarmonyMethod(typeof(XenozooOverview), nameof(WindowPrefix)));
        h.Patch(stockUpdate, new HarmonyMethod(typeof(XenozooOverview), nameof(StockCameraPrefix)));
        h.Patch(load, new HarmonyMethod(typeof(XenozooOverview), nameof(LoadScenePrefix)) { priority = Priority.First });
        patched = true;
    }

    // ---- patches ----

    // The button, in the title bar of the Xenozoo window
    private static void WindowPrefix()
    {
        if (HighLogic.LoadedScene != GameScenes.SPACECENTER || Instance == null || Instance.active)
        {
            return;
        }
        float s = Mathf.Clamp(GameSettings.UI_SCALE, 0.5f, 4f);
        Rect w = windowRect();
        if (GUI.Button(new Rect(w.width - Mathf.Round(138f * s), Mathf.Round(4f * s), Mathf.Round(108f * s), Mathf.Round(18f * s)), "Zoo Overview"))
        {
            Instance.Enter();
        }
    }

    private static bool StockCameraPrefix()
    {
        return !Active;
    }

    private static void LoadScenePrefix()
    {
        if (Active)
        {
            Instance.Exit();
        }
    }

    // ---- in and out ----

    private static Transform Zoo()
    {
        ZooFacility zoo = ZooFacility.Instance;
        GameObject root = zoo == null || XenozooKsc.Root == null ? null : XenozooKsc.Root(zoo);
        return root == null ? null : root.transform;
    }

    private static List<GameObject> Kerbals()
    {
        return modelsField.GetValue(null) as List<GameObject>;
    }

    public void Enter()
    {
        try
        {
            stock = FindObjectOfType<SpaceCenterCamera2>();
            if (active || Zoo() == null || FlightCamera.fetch == null || stock == null || stock.GetCameraTransform() == null)
            {
                return;
            }
            if (FlightCamera.fetch.transform.parent != stock.GetCameraTransform())
            {
                return;     // somebody else has the camera at the moment
            }
            windowVisible() = false;
            Transform zoo = Zoo();
            shown = overview = goal = Home();
            moving = 1f;
            Followed = null;
            beast = null;
            following = leaving = false;
            Vector3 look;
            Pose start = StockPose(zoo, out look);
            flight = new Flight(start, look, Where(goal), goal.focus, false);
            rig = new GameObject("XenozooOverviewCamera").transform;
            Set(zoo, start);
            FlightCamera.fetch.transform.NestToParent(rig);
            active = true;
            downAt = new Vector3(-1000f, -1000f);
            Locks();
            MakeButton();
            Debug.Log(Tag + "zoo overview on");
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "zoo overview: " + e);
            Exit();
        }
    }

    private static View Home()
    {
        ZooFacilityDef f = ZooDefs.Facility;
        View v;
        v.focus = new Vector3(0f, 0f, (f.front - f.back) * 0.5f - 12f);
        v.yaw = 0f;             // in by the entrance, looking out to sea
        v.pitch = 48f;
        v.dist = 232f;          // all of the grounds in view
        return v;
    }

    private static Pose Where(View v)
    {
        Pose p;
        p.yaw = v.yaw;
        p.pitch = v.pitch;
        p.at = Vector3.zero;
        p.at = v.focus - p.Turn * Vector3.forward * v.dist;
        return p;
    }

    private static Pose Where(Transform t, Transform zoo)
    {
        Quaternion q = Quaternion.Inverse(zoo.rotation);
        Vector3 f = q * t.forward;
        Pose p;
        p.at = q * (t.position - zoo.position);
        p.yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        p.pitch = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
        return p;
    }

    /// <summary>Where the Space Center's own camera is, and the point it turns around.</summary>
    private Pose StockPose(Transform zoo, out Vector3 look)
    {
        Pose p = Where(stock.GetCameraTransform(), zoo);
        look = p.at + p.Turn * Vector3.forward * Mathf.Max(60f, stock.GetZoom());
        return p;
    }

    private void Set(Transform zoo, Pose p)
    {
        rig.SetPositionAndRotation(zoo.position + zoo.rotation * p.at, zoo.rotation * p.Turn);
    }

    /// <summary>Flies back to the Space Center's view.</summary>
    public void Leave()
    {
        Transform zoo = Zoo();
        if (!active || leaving)
        {
            return;
        }
        if (zoo == null || stock == null || stock.GetCameraTransform() == null)
        {
            Exit();
            return;
        }
        Pose here = Where(rig, zoo);
        Vector3 look;
        Pose there = StockPose(zoo, out look);
        flight = new Flight(there, look, here, flight != null ? goal.focus : shown.focus, true);
        leaving = true;
        following = false;
        Followed = null;
        beast = null;
        Light(null);
        escHold = 0;
        InputLockManager.RemoveControlLock(FollowLock);
        if (button != null)
        {
            Destroy(button);
            button = null;
        }
    }

    /// <summary>Back to the Space Center's view at once.</summary>
    public void Exit()
    {
        if (!active)
        {
            return;
        }
        active = leaving = following = false;
        flight = null;
        Followed = null;
        beast = null;
        Light(null);
        InputLockManager.RemoveControlLock(FacilityLock);
        InputLockManager.RemoveControlLock(FollowLock);
        if (FlightCamera.fetch != null && FlightCamera.fetch.transform.parent == rig)
        {
            Transform back = stock != null ? stock.GetCameraTransform() : null;
            if (back == null && LocalSpace.fetch != null)
            {
                back = LocalSpace.fetch.transform;
            }
            FlightCamera.fetch.transform.NestToParent(back);
        }
        if (rig != null)
        {
            Destroy(rig.gameObject);
            rig = null;
        }
        if (button != null)
        {
            Destroy(button);
            button = null;
        }
        Debug.Log(Tag + "zoo overview off");
    }

    private void OnDestroy()
    {
        Exit();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Locks()
    {
        // set again if somebody has cleared them all, as the pause menu does
        if ((InputLockManager.GetControlLock(FacilityLock) & ControlTypes.KSC_FACILITIES) == 0)
        {
            InputLockManager.SetControlLock(ControlTypes.KSC_FACILITIES, FacilityLock);
        }
        if (Followed != null || Input.GetKey(KeyCode.Escape) && escHold > 0)
        {
            escHold = 3;        // a few frames longer than the key is down: the pause menu opens when it comes up
            if ((InputLockManager.GetControlLock(FollowLock) & ControlTypes.KSC_UI) == 0)
            {
                InputLockManager.SetControlLock(ControlTypes.KSC_UI, FollowLock);
            }
        }
        else if (escHold > 0 && --escHold == 0)
        {
            InputLockManager.RemoveControlLock(FollowLock);
        }
    }

    // ---- every frame ----

    private void Update()
    {
        if (!active)
        {
            return;
        }
        Transform zoo = Zoo();
        if (zoo == null || FlightCamera.fetch == null || stock == null || !stock.enabled || FlightCamera.fetch.transform.parent != rig)
        {
            Exit();
            return;
        }
        if (flight != null)
        {
            Fly(zoo);
            return;
        }
        if (Followed != null && !Followed.activeInHierarchy || Followed == null && following || following && (object)beast != null && !Exhibit(beast))
        {
            Return();       // gone home
        }
        // a pause menu, another window's text field, the game in the background
        if (!InputLockManager.IsLocked(ControlTypes.CAMERACONTROLS))
        {
            Controls(zoo);
        }
        else
        {
            Light(null);
        }
        Locks();
        Place(zoo);
    }

    private bool following;

    private void Fly(Transform zoo)
    {
        Locks();
        Pose now;
        bool under = flight.Next(Mathf.Min(Time.unscaledDeltaTime, 0.05f), out now);
        Set(zoo, now);
        if (under)
        {
            return;
        }
        flight = null;
        if (leaving)
        {
            Exit();
            return;
        }
        shown = goal;
        ScreenMessages.PostScreenMessage("Click a visitor or an animal to follow them", 5f, ScreenMessageStyle.UPPER_CENTER);
    }

    private void Controls(Transform zoo)
    {
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() || ZooUI.MouseOverWindow();
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

        if (following && Input.GetKeyDown(KeyCode.Escape))
        {
            escHold = 3;
            Return();
        }
        if (Input.GetMouseButtonDown(1))
        {
            downAt = Input.mousePosition;
            rightDownTime = Time.unscaledTime;
            rightDownInLock = CameraMouseLook.MouseLocked || overUi;
            rightTurned = 0f;
        }
        if (Input.GetMouseButton(1))
        {
            rightTurned += Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y"));      // a turn, not a click
        }
        if (Input.GetMouseButtonUp(1) && !rightDownInLock && Time.unscaledTime - rightDownTime < 0.4f && rightTurned < 0.6f && (Input.mousePosition - downAt).magnitude < 6f)
        {
            if (following)
            {
                Return();
            }
            else
            {
                Recenter();
            }
        }

        bool look = !overUi && CameraMouseLook.GetMouseLook();
        if (look)
        {
            goal.yaw += Input.GetAxis("Mouse X") * stock.rotateSpeed * dt;
            goal.pitch -= Input.GetAxis("Mouse Y") * stock.elevationSpeed * dt;
        }
        if (!overUi)
        {
            float wheel = GameSettings.AXIS_MOUSEWHEEL.GetAxis();
            if (wheel != 0f)
            {
                goal.dist *= Mathf.Exp(-1.4f * Mathf.Clamp(wheel, -0.5f, 0.5f));
            }
        }
        if (GameSettings.ZOOM_IN.GetKey())
        {
            goal.dist *= Mathf.Exp(-1.5f * dt);
        }
        if (GameSettings.ZOOM_OUT.GetKey())
        {
            goal.dist *= Mathf.Exp(1.5f * dt);
        }

        if (!following)
        {
            Vector3 move = Vector3.zero;
            bool typing = GUIUtility.keyboardControl != 0;
            if (Input.GetKey(KeyCode.UpArrow) || !typing && Input.GetKey(KeyCode.W)) move.z += 1f;
            if (Input.GetKey(KeyCode.DownArrow) || !typing && Input.GetKey(KeyCode.S)) move.z -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || !typing && Input.GetKey(KeyCode.D)) move.x += 1f;
            if (Input.GetKey(KeyCode.LeftArrow) || !typing && Input.GetKey(KeyCode.A)) move.x -= 1f;
            // edge scrolling: the pointer on the window's outermost pixels moves the view that
            // way, like the keys; not while a mouse button is held (turning, dragging, clicking) or the game is in the
            // background
            if (Application.isFocused && !look && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
            {
                Vector3 m = Input.mousePosition;
                float edge = Mathf.Max(3f, Screen.height / 270f);
                if (m.x >= 0f && m.y >= 0f && m.x <= Screen.width && m.y <= Screen.height)
                {
                    if (m.x <= edge) move.x -= 1f;
                    if (m.x >= Screen.width - 1 - edge) move.x += 1f;
                    if (m.y <= edge) move.z -= 1f;
                    if (m.y >= Screen.height - 1 - edge) move.z += 1f;
                }
            }
            if (move != Vector3.zero)
            {
                float fast = Input.GetKey(KeyCode.LeftShift) ? 2.5f : 1f;
                goal.focus += Quaternion.AngleAxis(goal.yaw, Vector3.up) * move.normalized * (Mathf.Max(goal.dist * 0.55f, 4f) * fast * dt);
            }
            if (!look && !overUi && Input.GetMouseButton(2))
            {
                goal.focus -= Quaternion.AngleAxis(goal.yaw, Vector3.up) * new Vector3(Input.GetAxis("Mouse X"), 0f, Input.GetAxis("Mouse Y")) * (goal.dist * 0.03f);
            }
        }

        GameObject under = overUi || look ? null : Under(Input.mousePosition, zoo);
        Light(under == Followed ? null : under);
        if (Input.GetMouseButtonDown(0))
        {
            downAt = overUi ? new Vector3(-1000f, -1000f) : Input.mousePosition;
        }
        if (Input.GetMouseButtonUp(0) && under != null && under != Followed && (Input.mousePosition - downAt).magnitude < 6f)
        {
            Follow(under);
        }
    }

    public void Follow(GameObject k)
    {
        Transform zoo = Zoo();
        if (k == null || zoo == null || k.GetComponent<CreatureController>() != null && !Exhibit(k.GetComponent<CreatureController>()))
        {
            return;
        }
        if (!following)
        {
            overview = goal;
        }
        Followed = k;
        following = true;
        Light(null);
        from = shown;
        moving = 0f;
        beast = k.GetComponent<CreatureController>();
        if (beast != null)
        {
            Measure(beast, zoo);
        }
        goal.focus = Middle(zoo);
        goal.dist = beast != null ? Mathf.Clamp(goal.dist, Mathf.Max(1f, beastSize * 2.4f), Mathf.Max(1.6f, beastSize * 4f)) : Mathf.Clamp(goal.dist, 1.8f, 3f);
        goal.pitch = beast != null ? Mathf.Clamp(goal.pitch, 14f, 22f) : Mathf.Clamp(goal.pitch, 8f, 14f);
        float clear;
        for (int i = 0; !ClearYaw(zoo, goal, out clear) && i < 2; i++)
        {
            goal.dist *= 0.65f;     // walls all around: nearer
        }
        goal.yaw = clear;
        ScreenMessages.PostScreenMessage("Right click or Esc to return to the overview", 4f, ScreenMessageStyle.UPPER_CENTER);
    }

    public void Return()
    {
        if (!following)
        {
            return;
        }
        Followed = null;
        beast = null;
        following = false;
        from = shown;
        goal = overview;
        moving = 0f;
    }

    /// <summary>The overview as it was at first.</summary>
    public void Recenter()
    {
        from = shown;
        goal = overview = Home();
        moving = 0f;
    }

    private void Measure(CreatureController c, Transform zoo)
    {
        Bounds b = new Bounds(c.transform.position + zoo.up * (c.def.size * 0.4f), Vector3.one * (c.def.size * 0.5f));
        bool first = true;
        foreach (Renderer r in Skins(c.gameObject))
        {
            if (first)
            {
                b = r.bounds;
                first = false;
            }
            else
            {
                b.Encapsulate(r.bounds);
            }
        }
        beastUp = Vector3.Dot(b.center - c.transform.position, zoo.up);
        beastSize = Mathf.Max(0.15f, b.extents.magnitude * 0.75f);
    }

    /// <summary>The middle of whoever is followed: a kerbal's head, an animal's body.</summary>
    private Vector3 Middle(Transform zoo)
    {
        Vector3 at = Followed.transform.position;
        Vector3 up = new Vector3(0f, 0.2f * Followed.transform.localScale.x, 0f);
        if (beast != null)
        {
            // it is put there only at the end of the frame
            Vector3 soon = beast.WorldPos;
            if ((soon - at).sqrMagnitude < 25f)
            {
                at = soon;
            }
            up.y = beastUp;
        }
        return Quaternion.Inverse(zoo.rotation) * (at - zoo.position) + up;
    }

    // The direction nearest to the present one from which nothing stands in the way
    private static bool ClearYaw(Transform zoo, View v, out float yaw)
    {
        Vector3 at = zoo.position + zoo.rotation * v.focus;
        for (int i = 0; i < 24; i++)
        {
            yaw = v.yaw + (i % 2 == 0 ? 1f : -1f) * ((i + 1) / 2) * 15f;
            Vector3 back = zoo.rotation * (Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(v.pitch, Vector3.right) * Vector3.back);
            int n = Physics.SphereCastNonAlloc(at, 0.3f, back, hits, v.dist, 1 << 15, QueryTriggerInteraction.Ignore);
            bool clear = true;
            for (int j = 0; j < n && clear; j++)
            {
                clear = hits[j].distance <= 0f || !Solid(hits[j].collider);
            }
            if (clear)
            {
                return true;
            }
        }
        yaw = v.yaw;
        return false;
    }

    private void Place(Transform zoo)
    {
        ZooFacilityDef f = ZooDefs.Facility;
        if (following && Followed != null)
        {
            goal.focus = Middle(zoo);
            goal.dist = beast != null ? Mathf.Clamp(goal.dist, Mathf.Max(0.6f, beastSize * 1.2f), Mathf.Max(40f, beastSize * 10f)) : Mathf.Clamp(goal.dist, 1.2f, 40f);
            goal.pitch = Mathf.Clamp(goal.pitch, -5f, 85f);
        }
        else
        {
            // the view's middle stays inside the zoo's borders, however it is moved: keys, edge scrolling, dragging
            // (it could go 20 m past them before)
            goal.focus.x = Mathf.Clamp(goal.focus.x, -f.halfWidth, f.halfWidth);
            goal.focus.z = Mathf.Clamp(goal.focus.z, -f.back, f.front);
            goal.focus.y = 0f;
            goal.dist = Mathf.Clamp(goal.dist, 8f, 600f);
            goal.pitch = Mathf.Clamp(goal.pitch, 4f, 85f);
        }
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (moving < 1f)
        {
            moving = Mathf.Min(1f, moving + dt / MoveTime);
            shown = View.Blend(from, goal, Mathf.SmoothStep(0f, 1f, moving));
        }
        else
        {
            // a little give in turning and zooming; the kerbal or animal itself is kept exactly in the middle
            View eased = View.Blend(shown, goal, 1f - Mathf.Exp(-14f * dt));
            if (following)
            {
                eased.focus = goal.focus;
            }
            shown = eased;
        }
        Pose p = Where(shown);
        if (!following)
        {
            p.at.y = Mathf.Max(p.at.y, 1.5f);
        }
        Set(zoo, p);
    }

    // ---- who is it ----

    /// <summary>The kerbal or animal under a point of the screen, or null.</summary>
    public GameObject Under(Vector3 screen, Transform zoo)
    {
        Camera cam = FlightCamera.fetch.mainCamera;
        Ray ray = cam.ScreenPointToRay(screen);
        Vector3 up = zoo.up;
        float perPixel = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;    // at 1 m
        float slack = perPixel * 5f * Screen.height / 1080f;     // far away a kerbal is smaller than the cursor's point
        Pick pick = new Pick();
        foreach (GameObject k in Kerbals())
        {
            if (k == null || !k.activeInHierarchy)
            {
                continue;
            }
            float size = k.transform.localScale.x;
            Vector3 p = k.transform.position;
            float miss = RayToSegment(ray, p - up * (0.1f * size), p + up * (0.35f * size), out float depth);
            if (pick.Better(miss <= 0.2f * size, miss, depth, slack) && !(Hidden(ray.origin, p + up * (0.4f * size)) && Hidden(ray.origin, p)))
            {
                pick.Take(k, miss <= 0.2f * size, miss, depth);
            }
        }
        if (XenoSpawner.Instance == null)
        {
            return pick.who;
        }
        foreach (CreatureController c in XenoSpawner.Instance.Creatures)
        {
            if (!Exhibit(c) || c.Lod >= 3 || !c.gameObject.activeInHierarchy)
            {
                continue;
            }
            // most have no hitboxes: their skins, if they are near the cursor at all
            Vector3 p = c.transform.position + up * (0.4f * c.def.size);
            float miss = RayToSegment(ray, p, p + up * (0.1f * c.def.size), out float depth);
            if (miss > 1.5f * c.def.size + slack * depth)
            {
                continue;
            }
            bool inside = false, first = true;
            Bounds all = new Bounds();
            foreach (Renderer r in Skins(c.gameObject))
            {
                Bounds b = r.bounds;
                if (first)
                {
                    all = b;
                    first = false;
                }
                else
                {
                    all.Encapsulate(b);
                }
                b.extents *= 0.85f;
                if (b.IntersectRay(ray, out float at) && (!inside || at < depth))
                {
                    inside = true;
                    depth = at;
                }
            }
            if (first)
            {
                continue;
            }
            p = all.center;
            if (!inside)
            {
                miss = RayToSegment(ray, p, p + up * 0.01f, out depth);
            }
            if (pick.Better(inside, miss, depth, slack) && !Hidden(ray.origin, p))
            {
                pick.Take(c.gameObject, inside, miss, depth);
            }
        }
        return pick.who;
    }

    // One of the zoo's own residents in its enclosure: no wild animal, no live feed of a feeding show, nothing
    // that only came along with another animal
    private static bool Exhibit(CreatureController c)
    {
        return c != null && c.zooPen != null && !c.zooFeeder && !string.IsNullOrEmpty(c.zooResidentId) && !c.ZooDead;
    }

    private sealed class Pick
    {
        public GameObject who;
        private bool inside;
        private float depth, miss;

        public bool Better(bool inside, float miss, float depth, float slack)
        {
            if (depth < 0.3f || !inside && miss > slack * depth)
            {
                return false;
            }
            return who == null || inside && !this.inside || inside == this.inside && (inside ? depth < this.depth : miss / depth < this.miss);
        }

        public void Take(GameObject who, bool inside, float miss, float depth)
        {
            this.who = who;
            this.inside = inside;
            this.miss = miss / depth;
            this.depth = depth;
        }
    }

    private static readonly RaycastHit[] hits = new RaycastHit[64];

    private static bool Hidden(Vector3 eye, Vector3 p)
    {
        Vector3 d = p - eye;
        float m = d.magnitude;
        if (m <= 1f)
        {
            return false;
        }
        int n = Physics.RaycastNonAlloc(eye, d / m, hits, m - 0.5f, 1 << 15, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            if (Solid(hits[i].collider))
            {
                return true;
            }
        }
        return false;
    }

    // A wall, roof or rock; not an animal, glass or a net, the bars of a cage or a fence
    private static bool Solid(Collider c)
    {
        if (c.GetComponent<CreatureHitbox>() != null)
        {
            return false;
        }
        if (c.gameObject.name == "zooCollider")
        {
            return false;       // added for walkers (ZooKerbals.Solidify): clicks see past them, as before they were there
        }
        Renderer r = c.GetComponent<Renderer>();
        if (r != null && r.sharedMaterial != null && r.sharedMaterial.renderQueue >= 2900)
        {
            return false;
        }
        if (r == null)
        {
            // a model's own collider: the enclosures that are models are domes and an aviary
            Transform t = c.transform;
            while (t != null && !t.name.StartsWith("enc_"))
            {
                t = t.parent;
            }
            if (t != null)
            {
                return false;
            }
        }
        if (c is BoxCollider || c is CapsuleCollider)
        {
            // the unit cubes and cylinders the mod builds with
            Vector3 s = c.transform.lossyScale;
            s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            int thin = (s.x < 0.35f ? 1 : 0) + (s.y < 0.35f ? 1 : 0) + (s.z < 0.35f ? 1 : 0);
            return thin < 2;
        }
        return true;
    }

    private static float RayToSegment(Ray r, Vector3 a, Vector3 b, out float depth)
    {
        Vector3 u = b - a, w = a - r.origin;
        float uu = Vector3.Dot(u, u), ud = Vector3.Dot(u, r.direction), wu = Vector3.Dot(w, u), wd = Vector3.Dot(w, r.direction);
        float den = uu - ud * ud;
        float s = den < 1e-6f ? 0f : Mathf.Clamp01((ud * wd - wu) / den);
        Vector3 p = a + u * s;
        depth = Vector3.Dot(p - r.origin, r.direction);
        return (p - (r.origin + r.direction * depth)).magnitude;
    }

    // The one under the cursor is lit up, like a building
    private void Light(GameObject k)
    {
        if (k == lit)
        {
            return;
        }
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }
        if (lit != null)
        {
            foreach (Renderer r in Skins(lit))
            {
                r.SetPropertyBlock(null);
            }
        }
        lit = k;
        if (k == null)
        {
            return;
        }

        block.SetColor(Rim, SpaceCenterBuilding.highlightColor);
        block.SetFloat(Falloff, 1.2f);
        foreach (Renderer r in Skins(k))
        {
            r.SetPropertyBlock(block);
        }
    }

    // A kerbal (without what it carries), or all of an animal
    private static IEnumerable<Renderer> Skins(GameObject g)
    {
        bool animal = g.GetComponent<CreatureController>() != null;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
        {
            if (r.enabled && (r is SkinnedMeshRenderer || animal && r is MeshRenderer))
            {
                yield return r;
            }
        }
    }

    // ---- the button ----

    private static Sprite[] art;

    // The flight scene's own blue button (ButtonSpaceCenter, 4 states one above the other) without its helicopter
    // request. That scene's pictures are not loaded here, so it is carried along in the DLL.
    private static Sprite[] Art()
    {
        if (art != null && art[0] != null)
        {
            return art;
        }
        Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ButtonBlank.png"))
        {
            byte[] bytes = new byte[s.Length];
            int n = 0;
            while (n < bytes.Length)
            {
                n += s.Read(bytes, n, bytes.Length - n);
            }
            ImageConversion.LoadImage(t, bytes);
        }
        t.wrapMode = TextureWrapMode.Clamp;
        Vector2 mid = new Vector2(0.5f, 0.5f);
        art = new[]
        {
            Sprite.Create(t, new Rect(0f, 107f, 178f, 36f), mid),
            Sprite.Create(t, new Rect(0f, 71f, 178f, 36f), mid),
            Sprite.Create(t, new Rect(0f, 35f, 178f, 36f), mid),
            Sprite.Create(t, new Rect(0f, 0f, 178f, 35f), mid)
        };
        return art;
    }

    private void MakeButton()
    {
        Sprite[] a = Art();
        button = new GameObject("XenozooReturnButton", typeof(RectTransform));
        button.layer = LayerMask.NameToLayer("UI");
        RectTransform rt = (RectTransform)button.transform;
        rt.SetParent(UIMasterController.Instance.mainCanvas.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -34f);       // below the funds
        rt.sizeDelta = new Vector2(178f, 36f);
        Image im = button.AddComponent<Image>();
        im.sprite = a[0];
        Button b = button.AddComponent<Button>();
        b.targetGraphic = im;
        b.transition = Selectable.Transition.SpriteSwap;
        b.spriteState = new SpriteState { highlightedSprite = a[1], pressedSprite = a[2], disabledSprite = a[3], selectedSprite = a[0] };
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener(Leave);

        GameObject label = new GameObject("Label", typeof(RectTransform));
        label.layer = button.layer;
        RectTransform lt = (RectTransform)label.transform;
        lt.SetParent(rt, false);
        lt.anchorMin = Vector2.zero;
        lt.anchorMax = Vector2.one;
        lt.offsetMin = new Vector2(8f, 6f);
        lt.offsetMax = new Vector2(-8f, -6f);
        TextMeshProUGUI text = label.AddComponent<TextMeshProUGUI>();
        text.font = UISkinManager.TMPFont;
        text.text = "RETURN TO SPACE CENTER";
        text.fontSize = 13f;
        text.enableWordWrapping = false;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        float wide = text.GetPreferredValues(text.text).x;
        if (wide > 160f)
        {
            text.fontSize *= 160f / wide;
        }
    }
}
