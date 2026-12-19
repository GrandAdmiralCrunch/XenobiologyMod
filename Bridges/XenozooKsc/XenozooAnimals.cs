using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Xenobiology;

// The zoo's animals at the Space Center. Xenobiology only has them in flight. Four things kept
// them away, and all four are dealt with here:
//  - XenoSpawner, which makes the animals, is a flight addon. One is put into this scene; without an active vessel it
//    does nothing of its own (no wild animals, no fossils), it only serves the zoo.
//  - CreatureController.Update stops at once when there is no active vessel.
//  - ZooFacility.FlightTick (animals out or away, predators stalking their neighbors) runs in flight only. Update here
//    does the same, by the same rule: out within 250 m of the camera, away beyond 270 m (ZooCamera).
//  - Feeding shows insist on the flight scene.
// Visitors, keepers, signs, holograms, lights and the cable car already go by the camera in this scene.
//
// Also, in flight as well: the animals in the aquarium tanks shook. Every frame CreatureController.Move drew them toward
// the real sea's level, far below the zoo, and ZooConstrain put them back into the middle of the tank once they had sunk
// through its floor. Now Move leaves a tank animal's height alone, and things that do not move (corals) stand on the floor.
// And a bird that hunts in a feeding show kept the climb it had when the show began, out of the zoo; now it swoops.
[KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
public class XenozooAnimals : MonoBehaviour
{
    private const string Tag = XenozooKsc.Tag;
    private static bool patched;
    private static AccessTools.FieldRef<ZooFacility, bool> residentsOut;
    private static AccessTools.FieldRef<ZooFacility, GameObject> zooRoot;
    private static Action<ZooFacility> sync, despawn, neighbors;
    private static MethodInfo liveIn;
    private static AccessTools.FieldRef<CreatureController, double> swimY;
    private static AccessTools.FieldRef<CreatureController, float> swimTimer, targetSpeed;
    private static AccessTools.FieldRef<CreatureController, CreatureController> chased;

    private GameObject spawner;
    private float syncTimer, neighborTimer;
    private int failures;

    private void Start()
    {
        try
        {
            Patch();
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "no animals at the Space Center: " + e);
            enabled = false;
        }
    }

    private static void Patch()
    {
        if (patched)
        {
            return;
        }
        residentsOut = AccessTools.FieldRefAccess<ZooFacility, bool>("residentsOut");
        zooRoot = AccessTools.FieldRefAccess<ZooFacility, GameObject>("root");
        sync = AccessTools.MethodDelegate<Action<ZooFacility>>(Need(typeof(ZooFacility), "SyncResidents"));
        despawn = AccessTools.MethodDelegate<Action<ZooFacility>>(Need(typeof(ZooFacility), "DespawnAll"));
        neighbors = AccessTools.MethodDelegate<Action<ZooFacility>>(Need(typeof(ZooFacility), "NeighbourReactions"));
        liveIn = Need(typeof(ZooFacility), "LiveIn");
        MethodInfo update = Need(typeof(CreatureController), "Update");
        MethodInfo show = Need(typeof(ZooFacility), "CanStageShow");
        MethodInfo height = Need(typeof(CreatureController), "TargetAltitude");
        MethodInfo constrain = Need(typeof(CreatureController), "ZooConstrain");
        swimY = AccessTools.FieldRefAccess<CreatureController, double>("zooSwimY");
        swimTimer = AccessTools.FieldRefAccess<CreatureController, float>("zooSwimTimer");
        MethodInfo chase = Need(typeof(CreatureController), "ThinkZooChase");
        targetSpeed = AccessTools.FieldRefAccess<CreatureController, float>("targetSpeed");
        chased = AccessTools.FieldRefAccess<CreatureController, CreatureController>("zooChase");
        Harmony h = new Harmony("XenozooAnimals");
        h.Patch(update, null, null, new HarmonyMethod(typeof(XenozooAnimals), nameof(CreatureUpdate)));
        h.Patch(show, null, new HarmonyMethod(typeof(XenozooAnimals), nameof(ShowPostfix)));
        h.Patch(height, new HarmonyMethod(typeof(XenozooAnimals), nameof(HeightPrefix)));
        h.Patch(constrain, new HarmonyMethod(typeof(XenozooAnimals), nameof(ConstrainPrefix)));
        h.Patch(chase, null, new HarmonyMethod(typeof(XenozooAnimals), nameof(ChasePostfix)));
        patched = true;
    }

    private static MethodInfo Need(Type t, string name)
    {
        MethodInfo m = AccessTools.Method(t, name);
        if (m == null)
        {
            throw new MissingMethodException(t.Name, name);
        }
        return m;
    }

    private void Update()
    {
        ZooFacility zoo = ZooFacility.Instance;
        GameObject root = zoo == null ? null : zooRoot(zoo);
        if (root == null || ZooScenario.Instance == null || !XenoDatabase.Loaded)
        {
            return;
        }
        try
        {
            Tick(zoo, root);
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "the animals: " + e);
            if (++failures >= 3)
            {
                enabled = false;
            }
        }
    }

    private void Tick(ZooFacility zoo, GameObject root)
    {
        ZooFacilityDef f = ZooDefs.Facility;
        bool isOut = residentsOut(zoo);
        syncTimer -= Time.unscaledDeltaTime;
        if (syncTimer <= 0f)
        {
            syncTimer = 0.5f;
            double d = ZooCamera.CameraDistance(root, f.halfWidth, f.back, f.front);
            if (d < (isOut ? 270.0 : 250.0))
            {
                if (XenoSpawner.Instance == null)
                {
                    spawner = new GameObject("XenozooSpawner");
                    spawner.AddComponent<XenoSpawner>();
                }
                XenoSpawner.Instance.Creatures.RemoveAll(c => c == null);
                sync(zoo);      // at most four new animals each time
            }
            else if (isOut)
            {
                despawn(zoo);
            }
        }
        if (isOut)
        {
            neighborTimer -= Time.deltaTime;
            if (neighborTimer <= 0f)
            {
                neighborTimer = 5f;
                neighbors(zoo);
            }
        }
    }

    private void OnDestroy()
    {
        if (spawner != null)
        {
            Destroy(spawner);
        }
    }

    // ---- patches ----

    // CreatureController.Update: "if (... || FlightGlobals.ActiveVessel == null) return;" asks this instead
    public static UnityEngine.Object Awaken()
    {
        Vessel v = FlightGlobals.ActiveVessel;
        if (v == null && HighLogic.LoadedScene == GameScenes.SPACECENTER)
        {
            return FlightGlobals.fetch;
        }
        return v;
    }

    private static IEnumerable<CodeInstruction> CreatureUpdate(IEnumerable<CodeInstruction> code)
    {
        MethodInfo vessel = AccessTools.PropertyGetter(typeof(FlightGlobals), "ActiveVessel");
        int n = 0;
        foreach (CodeInstruction i in code)
        {
            if (i.opcode == OpCodes.Call && Equals(i.operand, vessel))
            {
                n++;
                i.operand = AccessTools.Method(typeof(XenozooAnimals), nameof(Awaken));
            }
            yield return i;
        }
        if (n != 1)
        {
            throw new InvalidOperationException("CreatureController.Update asks for the active vessel " + n + " times");
        }
    }

    private static bool InTank(CreatureController c)
    {
        return c.zooPen != null && c.zooPen.tank && ZooDefs.Aquatic(c.def);
    }

    private static bool HeightPrefix(CreatureController __instance, ref double __result)
    {
        if (!InTank(__instance))
        {
            return true;
        }
        __result = __instance.alt;
        return false;
    }

    private static void ConstrainPrefix(CreatureController __instance)
    {
        if (InTank(__instance) && __instance.def.sessile && __instance.zooPen.site != null)
        {
            swimY(__instance) = __instance.zooPen.waterBottom;
            swimTimer(__instance) = 9999f;
            __instance.alt = __instance.zooPen.site.alt + __instance.zooPen.waterBottom;
        }
    }

    private static void ChasePostfix(CreatureController __instance, bool __result)
    {
        if (!__result || !__instance.airborne)
        {
            return;
        }
        CreatureController prey = chased(__instance);
        if (prey == null)
        {
            __instance.vSpeed = 0f;
            return;
        }
        // a glide down to the prey, at flying speed until the last few meters (the chase itself is paced for walkers)
        Vector3 to = prey.transform.position - __instance.transform.position;
        Vector3 up = __instance.transform.position - prey.body.transform.position;
        float away = Vector3.ProjectOnPlane(to, up.normalized).magnitude;
        double height = prey.alt + 0.4 + Mathf.Clamp((away - 2f) * 0.4f, 0f, 8f);
        __instance.vSpeed = Mathf.Clamp((float)(height - __instance.alt) * 1.5f, -14f, 6f);
        if (__instance.def.flight != null)
        {
            float fast = Mathf.Max(__instance.def.flight.cruiseSpeed, __instance.def.fleeSpeed);
            targetSpeed(__instance) = Mathf.Min(fast, 3f + away * 0.5f);
        }
    }

    private static void ShowPostfix(ZooFacility __instance, string enclosureId, ref bool __result)
    {
        if (__result || HighLogic.LoadedScene != GameScenes.SPACECENTER || !residentsOut(__instance) || XenoSpawner.Instance == null)
        {
            return;
        }
        foreach (CreatureController c in (IEnumerable<CreatureController>)liveIn.Invoke(__instance, new object[] { enclosureId }))
        {
            __result = true;
            return;
        }
    }
}
