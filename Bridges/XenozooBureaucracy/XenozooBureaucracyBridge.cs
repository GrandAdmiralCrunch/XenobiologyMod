using System;
using System.Collections.Generic;
using System.Reflection;
using Bureaucracy;
using HarmonyLib;
using UnityEngine;
using Upgradeables;
using Xenobiology;

[assembly: AssemblyTitle("XenozooBureaucracyBridge")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: KSPAssembly("XenozooBureaucracyBridge", 1, 0)]
[assembly: KSPAssemblyDependency("Xenobiology", 0, 0)]
[assembly: KSPAssemblyDependency("Bureaucracy", 0, 0)]
[assembly: KSPAssemblyDependency("0Harmony", 0, 0)]

// Optional bridge between Xenobiology's Xenozoo and Bureaucracy. KSP loads it only when Xenobiology, Bureaucracy and
// Harmony are all installed (KSPAssemblyDependency); Xenobiology.dll has no reference to it.
//
// Under Bureaucracy a KSC building is not bought outright: an upgrade is started as a construction project that the
// monthly construction budget pays off, and the building goes up a level when it is paid. Bureaucracy does that for the
// stock buildings only; the Xenozoo sold its levels straight for funds from its own window.
//
// Here the zoo becomes one more Bureaucracy facility, "Xenozoo":
//  - it is added to Bureaucracy's facility list (no upkeep cost there; the zoo keeps its own daily upkeep), so its project
//    is saved, loaded, reported, prioritised and cancelled by Bureaucracy like any other;
//  - the zoo window's Upgrade button starts a construction project for the level's price instead of charging funds,
//    whatever the funds on hand, as for a stock building. Pressing it again prioritises the project, a third time
//    offers to cancel it (Bureaucracy's own behaviour);
//  - when Bureaucracy has paid the project off, the zoo goes up the level through its own Upgrade() with the charge
//    suppressed.
// This applies in Career with Bureaucracy's "handle KSC upgrades" setting on and the Xenozoo enabled; otherwise the zoo
// sells the level as before (funds in Career, science in Science mode).
[KSPAddon(KSPAddon.Startup.Instantly, true)]
public class XenozooBureaucracyBridge : MonoBehaviour
{
    public const string FacilityName = "Xenozoo";
    public const string FacilityId = "Xenozoo";

    private const string Tag = "[XenozooBureaucracyBridge] ";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool installed;
    private static bool completing;      // the zoo's own Upgrade() is running for a finished project: do not charge
    private static readonly HashSet<string> Reported = new HashSet<string>();

    // Bureaucracy, private
    private static FieldInfo eventFacilityId;
    private static FieldInfo eventRemaining;
    private static FieldInfo eventOriginalCost;
    private static FieldInfo eventLevelRequested;
    private static MethodInfo facilitySetUpgrading;
    private static MethodInfo managerDrawWarningDialog;
    private static MethodInfo managerSetPriority;

    private void Awake()
    {
        if (installed)
        {
            return;
        }
        installed = true;
        try
        {
            eventFacilityId = typeof(FacilityUpgradeEvent).GetField("facilityId", Any);
            eventRemaining = typeof(FacilityUpgradeEvent).GetField("remainingInvestment", Any);
            eventOriginalCost = typeof(FacilityUpgradeEvent).GetField("originalCost", Any);
            eventLevelRequested = typeof(FacilityUpgradeEvent).GetField("levelRequested", Any);
            PropertyInfo upgrading = typeof(BureaucracyFacility).GetProperty("Upgrading", Any);
            facilitySetUpgrading = upgrading == null ? null : upgrading.GetSetMethod(true);
            managerDrawWarningDialog = typeof(FacilityManager).GetMethod("DrawWarningDialog", Any, null, new[] { typeof(BureaucracyFacility) }, null);
            managerSetPriority = typeof(FacilityManager).GetMethod("SetPriority", Any, null, new[] { typeof(BureaucracyFacility), typeof(bool) }, null);

            ConstructorInfo managerConstructor = typeof(FacilityManager).GetConstructor(Type.EmptyTypes);
            MethodInfo getFacilityById = typeof(FacilityUpgradeEvent).GetMethod("GetFacilityById", Any, null, new[] { typeof(string) }, null);
            MethodInfo onEventCompleted = typeof(FacilityUpgradeEvent).GetMethod("OnEventCompleted", Any, null, Type.EmptyTypes, null);
            MethodInfo canUpgrade = typeof(ZooScenario).GetMethod("CanUpgrade", Any, null, new[] { typeof(string).MakeByRefType(), typeof(string).MakeByRefType() }, null);
            MethodInfo upgrade = typeof(ZooScenario).GetMethod("Upgrade", Any, null, Type.EmptyTypes, null);
            MethodInfo addFunds = typeof(Funding).GetMethod("AddFunds", Any, null, new[] { typeof(double), typeof(TransactionReasons) }, null);

            object[] needed =
            {
                eventFacilityId, eventRemaining, eventOriginalCost, eventLevelRequested, facilitySetUpgrading,
                managerDrawWarningDialog, managerSetPriority, managerConstructor, getFacilityById, onEventCompleted,
                canUpgrade, upgrade, addFunds
            };
            for (int i = 0; i < needed.Length; i++)
            {
                if (needed[i] == null)
                {
                    Debug.LogWarning(Tag + "Xenobiology or Bureaucracy is not as expected (item " + i + " not found); the Xenozoo is not wired into the construction budget.");
                    return;
                }
            }

            Harmony harmony = new Harmony("XenozooBureaucracyBridge");
            harmony.Patch(managerConstructor, null, new HarmonyMethod(Own(nameof(FacilityManagerPostfix))));
            harmony.Patch(getFacilityById, new HarmonyMethod(Own(nameof(GetFacilityByIdPrefix))));
            harmony.Patch(onEventCompleted, new HarmonyMethod(Own(nameof(OnEventCompletedPrefix))));
            harmony.Patch(canUpgrade, null, new HarmonyMethod(Own(nameof(CanUpgradePostfix))));
            harmony.Patch(upgrade, new HarmonyMethod(Own(nameof(UpgradePrefix))));
            harmony.Patch(addFunds, new HarmonyMethod(Own(nameof(AddFundsPrefix))));
            Debug.Log(Tag + "Xenozoo upgrades go through Bureaucracy's construction budget.");
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "Could not install: " + e);
        }
    }

    private static MethodInfo Own(string name)
    {
        return typeof(XenozooBureaucracyBridge).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
    }

    private static void ReportOnce(string where, Exception e)
    {
        if (Reported.Add(where))
        {
            Debug.LogError(Tag + where + " failed (further errors from it are not logged): " + e);
        }
    }

    // Bureaucracy is running this save's facility upgrades, and there is a zoo to upgrade
    private static bool Active()
    {
        return XenoSettings.XenozooEnabled
            && HighLogic.CurrentGame != null
            && HighLogic.CurrentGame.Mode == Game.Modes.CAREER
            && global::Bureaucracy.Bureaucracy.Instance != null
            && FacilityManager.Instance != null
            && SettingsClass.Instance != null
            && SettingsClass.Instance.HandleKscUpgrades;
    }

    private static BureaucracyFacility Facility()
    {
        return FacilityManager.Instance.GetFacilityByName(FacilityName);
    }

    // Every FacilityManager (Bureaucracy makes one per scene) gets the zoo as a facility, before it loads.
    // Also when the zoo is switched off, so that a project saved earlier is not dropped on load.
    private static void FacilityManagerPostfix(FacilityManager __instance)
    {
        try
        {
            if (__instance.GetFacilityByName(FacilityName) == null)
            {
                __instance.Facilities.Add(new BureaucracyFacility(FacilityName));
            }
        }
        catch (Exception e)
        {
            ReportOnce("Adding the Xenozoo to Bureaucracy", e);
        }
    }

    // Bureaucracy looks an upgrade's stock buildings up by id; the zoo's project has none
    private static bool GetFacilityByIdPrefix(string id, ref List<UpgradeableFacility> __result)
    {
        if (id != FacilityId)
        {
            return true;
        }
        __result = new List<UpgradeableFacility>();
        return false;
    }

    // ZooScenario.CanUpgrade(out cost, out why) feeds the zoo window's Upgrade button and its label.
    // Under Bureaucracy "not enough funds" no longer applies, and while a project runs the label shows what is left.
    private static void CanUpgradePostfix(ZooScenario __instance, ref bool __result, ref string cost, ref string why)
    {
        try
        {
            if (!Active())
            {
                return;
            }
            ZooLevelDef next = ZooDefs.Facility.Level(__instance.Level + 1);
            BureaucracyFacility facility = Facility();
            if (next == null || facility == null)
            {
                return;
            }
            if (facility.Upgrading && facility.Upgrade != null)
            {
                float left = (float)eventRemaining.GetValue(facility.Upgrade);
                cost = "under construction, " + left.ToString("N0") + " funds to go" + (facility.IsPriority ? ", priority" : "");
                why = null;
                __result = true;      // the button stays live: it prioritises, then offers to cancel
                return;
            }
            cost = next.funds.ToString("N0") + " funds from the construction budget";
            why = null;
            __result = true;
        }
        catch (Exception e)
        {
            ReportOnce("The zoo's upgrade check", e);
        }
    }

    // ZooScenario.Upgrade(): the zoo's one entry to buying a level
    private static bool UpgradePrefix(ZooScenario __instance)
    {
        try
        {
            if (completing || !Active())
            {
                return true;
            }
            ZooLevelDef next = ZooDefs.Facility.Level(__instance.Level + 1);
            FacilityManager manager = FacilityManager.Instance;
            BureaucracyFacility facility = Facility();
            if (next == null || facility == null)
            {
                return true;
            }
            if (facility.Upgrading)
            {
                // As Bureaucracy does for its own buildings: a second request prioritises, a third offers to cancel
                if (facility.IsPriority)
                {
                    managerDrawWarningDialog.Invoke(manager, new object[] { facility });
                }
                else
                {
                    managerSetPriority.Invoke(manager, new object[] { facility, true });
                    ScreenMessages.PostScreenMessage("Upgrade of " + facility.Name + " prioritized");
                }
                return false;
            }
            FacilityUpgradeEvent project = new FacilityUpgradeEvent(FacilityId, facility);
            eventRemaining.SetValue(project, (float)next.funds);
            eventOriginalCost.SetValue(project, (float)next.funds);
            eventLevelRequested.SetValue(project, next.level);
            facility.Upgrade = project;
            facilitySetUpgrading.Invoke(facility, new object[] { true });
            ScreenMessages.PostScreenMessage("[Bureaucracy]: Upgrade of " + facility.Name + " requested");
            Debug.Log(Tag + "Construction of Xenozoo level " + next.level + " (" + next.name + ") requested for " + next.funds.ToString("N0") + " funds.");
            return false;
        }
        catch (Exception e)
        {
            ReportOnce("Starting the zoo's construction", e);
            return true;
        }
    }

    // The zoo's project is paid off: raise its level through the zoo's own Upgrade(), then let Bureaucracy close the project
    private static bool OnEventCompletedPrefix(FacilityUpgradeEvent __instance)
    {
        try
        {
            if (eventFacilityId.GetValue(__instance) as string != FacilityId)
            {
                return true;
            }
            ZooScenario zoo = ZooScenario.Instance;
            if (zoo == null || ZooDefs.Facility == null)
            {
                // The zoo is not loaded in this scene: leave the project open; Bureaucracy tries again next time
                return false;
            }
            int requested = (int)eventLevelRequested.GetValue(__instance);
            ZooLevelDef next = ZooDefs.Facility.Level(zoo.Level + 1);
            if (next != null && next.level == requested)
            {
                completing = true;
                try
                {
                    zoo.Upgrade();
                }
                finally
                {
                    completing = false;
                }
                Debug.Log(Tag + "Construction finished: the Xenozoo is now level " + zoo.Level + ".");
            }
            else
            {
                Debug.Log(Tag + "Construction finished, but level " + requested + " is no longer the Xenozoo's next level (it is at " + zoo.Level + "); nothing changed.");
            }
            return true;
        }
        catch (Exception e)
        {
            completing = false;
            ReportOnce("Finishing the zoo's construction", e);
            return false;
        }
    }

    // While the zoo's Upgrade() runs for a finished project, its "pay for the level" charge is dropped: the
    // construction budget has already paid.
    private static bool AddFundsPrefix(TransactionReasons reason)
    {
        return !(completing && reason == TransactionReasons.StructureConstruction);
    }
}
