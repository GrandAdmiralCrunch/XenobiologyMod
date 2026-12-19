using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSP.Localization;
using KSP.UI;
using KSP.UI.Screens;
using KSP.UI.TooltipTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Xenobiology;

[assembly: AssemblyTitle("XenozooKsc")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: KSPAssembly("XenozooKsc", 1, 0)]
[assembly: KSPAssemblyDependency("Xenobiology", 0, 0)]
[assembly: KSPAssemblyDependency("0Harmony", 0, 0)]

// Optional plugin (needs Harmony; Xenobiology.dll has no reference to it). At the Space Center the Xenozoo behaves like a stock building: it lights up under the mouse,
// has the stock tooltip, and a right click opens the stock facility menu (enter, upgrade). It is
// a SpaceCenterBuilding that is registered as a facility just long enough for its Start to find it.
//  - Where the mouse is: ZooFacility's own test (its private "hover"), so its thousands of colliders need nothing added.
//  - The glow: stock sets a property block on every renderer, which would undo the batching of the zoo's 9,000 pieces.
//    Here the rim color of the materials themselves (a few dozen) is changed and put back.
//  - Upgrading goes through ZooScenario.CanUpgrade / Upgrade, which is where the Bureaucracy bridge hooks in. Bureaucracy
//    and KCT replace the Upgrade button's action one physics step after the menu opens, for a stock facility that the
//    zoo does not have; the zoo's is put back after that.
[KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
public class XenozooKsc : MonoBehaviour
{
    internal const string Tag = "[XenozooKsc] ";
    internal static AccessTools.FieldRef<ZooFacility, bool> Hover;
    internal static AccessTools.FieldRef<ZooFacility, GameObject> Root;
    internal static AccessTools.FieldRef<SpaceCenterBuilding, bool> Highlighted;
    internal static XenozooBuilding Building;
    private static bool patched;
    private Transform anchor;

    private void Start()
    {
        try
        {
            Patch();
            StartCoroutine(Place());
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "not available: " + e);
        }
    }

    private static void Patch()
    {
        if (patched)
        {
            return;
        }
        Hover = AccessTools.FieldRefAccess<ZooFacility, bool>("hover");
        Root = AccessTools.FieldRefAccess<ZooFacility, GameObject>("root");
        Highlighted = AccessTools.FieldRefAccess<SpaceCenterBuilding, bool>("highlighted");
        MethodInfo clicks = AccessTools.Method(typeof(ZooFacility), "KscClicks");
        MethodInfo gui = AccessTools.Method(typeof(ZooFacility), "OnGUI");
        MethodInfo values = AccessTools.Method(typeof(KSCFacilityContextMenu), "OnFacilityValuesModified");
        MethodInfo preview = AccessTools.Method(typeof(KSCFacilityContextMenu), "PreviewNextLevel");
        if (clicks == null || gui == null || values == null || preview == null)
        {
            throw new MissingMethodException("Xenobiology or KSP is not as expected");
        }
        Harmony h = new Harmony("XenozooKsc");
        h.Patch(clicks, new HarmonyMethod(typeof(XenozooKsc), nameof(ClicksPrefix)));
        h.Patch(gui, new HarmonyMethod(typeof(XenozooKsc), nameof(GuiPrefix)));
        h.Patch(values, null, new HarmonyMethod(typeof(XenozooKsc), nameof(ValuesPostfix)));
        h.Patch(preview, null, new HarmonyMethod(typeof(XenozooKsc), nameof(PreviewPostfix)));
        patched = true;
    }

    private static GameObject ZooRoot()
    {
        ZooFacility zoo = ZooFacility.Instance;
        return zoo == null ? null : Root(zoo);
    }

    private IEnumerator Place()
    {
        while (ZooRoot() == null || ZooScenario.Instance == null || ZooDefs.Facility == null || PSystemSetup.Instance == null || UISpaceCenter.Instance == null)
        {
            yield return null;
        }
        Tooltip_TitleAndText tooltip = null;
        foreach (SpaceCenterBuilding b in FindObjectsOfType<SpaceCenterBuilding>())
        {
            if (b.tooltipPrefab != null)
            {
                tooltip = b.tooltipPrefab;
                break;
            }
        }
        // The zoo's own root is rebuilt at every level; the building hangs on an object that follows it
        anchor = new GameObject("XenozooAnchor").transform;
        Follow();
        Register(anchor);
        GameObject o = new GameObject("XenozooBuilding");
        o.SetActive(false);
        Building = o.AddComponent<XenozooBuilding>();
        Building.Prepare(tooltip);
        o.SetActive(true);
    }

    private void Follow()
    {
        GameObject root = ZooRoot();
        if (anchor != null && root != null)
        {
            anchor.SetPositionAndRotation(root.transform.position, root.transform.rotation);
        }
    }

    private void Update()
    {
        Follow();
    }

    private void OnDestroy()
    {
        Unregister();
        if (anchor != null)
        {
            Destroy(anchor.gameObject);
        }
    }

    private static void Register(Transform t)
    {
        Unregister();
        PSystemSetup.SpaceCenterFacility f = new PSystemSetup.SpaceCenterFacility();
        f.name = XenozooBuilding.Id;
        f.facilityName = XenozooBuilding.Id;
        f.facilityTransform = t;
        f.spawnPoints = new PSystemSetup.SpaceCenterFacility.SpawnPoint[0];
        List<PSystemSetup.SpaceCenterFacility> list = new List<PSystemSetup.SpaceCenterFacility>(PSystemSetup.Instance.SpaceCenterFacilities);
        list.Add(f);
        PSystemSetup.Instance.SpaceCenterFacilities = list.ToArray();
    }

    internal static void Unregister()
    {
        if (PSystemSetup.Instance == null || PSystemSetup.Instance.SpaceCenterFacilities == null)
        {
            return;
        }
        List<PSystemSetup.SpaceCenterFacility> list = new List<PSystemSetup.SpaceCenterFacility>(PSystemSetup.Instance.SpaceCenterFacilities);
        if (list.RemoveAll(f => f != null && f.name == XenozooBuilding.Id) > 0)
        {
            PSystemSetup.Instance.SpaceCenterFacilities = list.ToArray();
        }
    }

    // ---- patches ----

    // While a menu or a facility is open the zoo does not react either
    private static bool ClicksPrefix(ZooFacility __instance)
    {
        if (Building == null || !InputLockManager.IsLocked(ControlTypes.KSC_FACILITIES))
        {
            return true;
        }
        Hover(__instance) = false;
        return false;
    }

    // Xenobiology's own box at the mouse; the stock tooltip is there instead
    private static bool GuiPrefix()
    {
        return Building == null || !Building.Ready;
    }

    private static void ValuesPostfix(KSCFacilityContextMenu __instance, SpaceCenterBuilding ___host, Button ___UpgradeButton, TextMeshProUGUI ___UpgradeButtonText)
    {
        XenozooBuilding zoo = ___host as XenozooBuilding;
        if (zoo == null)
        {
            return;
        }
        try
        {
            zoo.Fill(__instance, ___UpgradeButton, ___UpgradeButtonText);
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "The facility menu: " + e);
        }
    }

    private static void PreviewPostfix(KSCFacilityContextMenu __instance, SpaceCenterBuilding ___host, bool previewState)
    {
        if (___host is XenozooBuilding)
        {
            __instance.levelStatsText.text = XenozooBuilding.Stats(previewState);
        }
    }
}

public class XenozooBuilding : SpaceCenterBuilding
{
    public const string Id = "XenozooPark";
    public bool Ready { get; private set; }
    private readonly Dictionary<Material, KeyValuePair<Color, float>> lit = new Dictionary<Material, KeyValuePair<Color, float>>();
    private bool glowing;
    private static readonly int Rim = Shader.PropertyToID("_RimColor");
    private static readonly int Falloff = Shader.PropertyToID("_RimFalloff");

    private string LockId => buildingInfoName + "_ContextMenu";

    public void Prepare(Tooltip_TitleAndText tooltip)
    {
        facilityName = Id;
        buildingInfoName = ZooDefs.Facility.title;
        buildingDescription = Description();
        destructibles = new DestructibleBuilding[0];
        buildingRenderers = new MeshRenderer[0];
        tooltipPrefab = tooltip;
    }

    protected override void OnStart()
    {
        XenozooKsc.Unregister();
        Ready = true;
        Debug.Log(XenozooKsc.Tag + "the Xenozoo highlights and has a facility menu.");
    }

    protected override void OnOnDestroy()
    {
        Glow(false);
    }

    private void Update()
    {
        if (!Ready)
        {
            return;
        }
        bool over = ZooFacility.Instance != null && XenozooKsc.Hover(ZooFacility.Instance);
        if (over && !XenozooKsc.Highlighted(this))
        {
            buildingDescription = Description();
        }
        ColliderHover(over);
        // Not in the Zoo Overview. Stock clears the highlight only while nothing holds
        // KSC_FACILITIES, and the overview holds it throughout, so a highlight on at the way in stayed on up close.
        // "highlighted" itself is left alone: back at the Space Center the glow returns if it is still set, and stock
        // turns it off as usual once the mouse is not over the zoo.
        bool glow = XenozooKsc.Highlighted(this) && !XenozooOverview.Active;
        if (glow != glowing)
        {
            Glow(glow);
        }
    }

    private void Glow(bool on)
    {
        glowing = on;
        if (!on)
        {
            foreach (KeyValuePair<Material, KeyValuePair<Color, float>> m in lit)
            {
                if (m.Key != null)
                {
                    m.Key.SetColor(Rim, m.Value.Key);
                    m.Key.SetFloat(Falloff, m.Value.Value);
                }
            }
            lit.Clear();
            return;
        }
        ZooFacility zoo = ZooFacility.Instance;
        GameObject root = zoo == null ? null : XenozooKsc.Root(zoo);
        if (root == null)
        {
            return;
        }
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || lit.ContainsKey(m) || !m.HasProperty(Rim))
                {
                    continue;
                }
                lit.Add(m, new KeyValuePair<Color, float>(m.GetColor(Rim), m.HasProperty(Falloff) ? m.GetFloat(Falloff) : highlightRimFalloff));
                m.SetColor(Rim, highlightColor);
                m.SetFloat(Falloff, highlightRimFalloff);
            }
        }
    }

    protected override void OnClicked()
    {
        ZooUI.Show();
    }

    protected override AnchoredDialog OnContextMenuSpawn()
    {
        Despawntooltip();
        InputLockManager.SetControlLock(ControlTypes.KSC_FACILITIES, LockId);
        KSCFacilityContextMenu menu = KSCFacilityContextMenu.Create(this, OnDismissed);
        StartCoroutine(OwnUpgradeButton(menu));
        return menu;
    }

    private IEnumerator OwnUpgradeButton(KSCFacilityContextMenu menu)
    {
        yield return new WaitForFixedUpdate();
        yield return new WaitForFixedUpdate();
        yield return null;
        if (menu == null)
        {
            yield break;
        }
        Button b = Traverse.Create(menu).Field("UpgradeButton").GetValue<Button>();
        if (b != null)
        {
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(() => menu.Dismiss(KSCFacilityContextMenu.DismissAction.Upgrade));
        }
    }

    private void OnDismissed(KSCFacilityContextMenu.DismissAction action)
    {
        try
        {
            if (action == KSCFacilityContextMenu.DismissAction.Enter)
            {
                EnterBuilding();
            }
            else if (action == KSCFacilityContextMenu.DismissAction.Upgrade && ZooScenario.Instance != null)
            {
                ZooScenario.Instance.Upgrade();
            }
        }
        catch (Exception e)
        {
            Debug.LogError(XenozooKsc.Tag + "The facility menu's action: " + e);
        }
        finally
        {
            InputLockManager.RemoveControlLock(LockId);
        }
    }

    internal void Fill(KSCFacilityContextMenu menu, Button upgrade, TextMeshProUGUI label)
    {
        ZooScenario zoo = ZooScenario.Instance;
        menu.levelFieldText.text = Localizer.Format("#autoLOC_475323", zoo.Level);
        menu.levelStatsText.text = Stats(false);
        bool can = zoo.CanUpgrade(out _, out _);
        upgrade.interactable = can;
        ZooLevelDef next = ZooDefs.Facility.Level(zoo.Level + 1);
        if (next == null)
        {
            label.text = Localizer.Format("#autoLOC_475336");
        }
        else
        {
            // As stock: "Upgrade" and the full price, whatever the state of the project
            CurrencyModifierQuery price = HighLogic.CurrentGame.Mode == Game.Modes.SCIENCE_SANDBOX
                ? CurrencyModifierQuery.RunQuery(TransactionReasons.StructureConstruction, 0f, -next.science, 0f)
                : CurrencyModifierQuery.RunQuery(TransactionReasons.StructureConstruction, (float)-next.funds, 0f, 0f);
            label.text = Localizer.Format("#autoLOC_475331", price.GetCostLine(true, true, true, false, "\n"));
        }
    }

    private static string Description()
    {
        ZooScenario zoo = ZooScenario.Instance;
        ZooLevelDef level = zoo == null ? null : ZooDefs.Facility.Level(zoo.Level);
        string s = "Keeps and shows the animals brought home from other worlds.";
        if (level != null)
        {
            s += "\nLevel " + level.level + ": " + level.name;
        }
        if (zoo != null && zoo.visitorsPerDay > 0.0)
        {
            s += "\n" + zoo.visitorsPerDay.ToString("N0") + " visitors a day";
        }
        return s;
    }

    internal static string Stats(bool nextLevel)
    {
        ZooScenario zoo = ZooScenario.Instance;
        ZooLevelDef l = zoo == null ? null : ZooDefs.Facility.Level(zoo.Level + (nextLevel ? 1 : 0));
        if (l == null && nextLevel)
        {
            return Stats(false);
        }
        if (l == null)
        {
            return "";
        }
        string s = l.name + "\n* Up to " + l.visitorCap.ToString("N0") + " visitors a day\n* " + l.keeperSlots + " keepers";
        if (HighLogic.CurrentGame.Mode == Game.Modes.CAREER && zoo.upkeepEnabled)
        {
            s += "\n* Upkeep " + l.upkeepPerDay.ToString("N0") + " a day";
        }
        return nextLevel ? "<color=" + XKCDColors.HexFormat.ElectricLime + ">" + s + "</color>" : s;
    }
}
