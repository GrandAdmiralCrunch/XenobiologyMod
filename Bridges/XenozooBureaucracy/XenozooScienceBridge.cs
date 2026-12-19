using System;
using System.Reflection;
using Bureaucracy;
using HarmonyLib;
using UnityEngine;
using Xenobiology;

// Third part of the Xenozoo / Bureaucracy bridge ("all science should be credited through
// Bureaucracy's science system").
//
// Under Bureaucracy with "handle science" on (Career), science is not credited when earned: it goes into the Research
// department's queue (ResearchManager.NewScienceReceived) and the research budget pays it out over time. Bureaucracy
// catches stock science (GameEvents.OnScienceRecieved) and Kerbalism's (onSubjectsReceived), so everything Xenobiology
// earns through Kerbalism (samples, analysis, recovery, live specimens given to the zoo, artifacts: KerbalismBridge)
// already goes that way. Four awards did not: Xenobiology adds them straight to the science total with
// ResearchAndDevelopment.AddScience, which fires neither event:
//  - ZooScenario.Study          a behavior study of a species at the Xenozoo (the study levels)
//  - ZooScenario.FirstExhibit   the first of a species put on exhibit
//  - XenoScenario.RecordKill    the first kill of a species
//  - XenoScenario.HiveDestroyed a hive destroyed
// Here, while one of those four runs, a positive AddScience for a science reason is handed to Bureaucracy's research
// queue under a subject of its own, and is not credited directly. Without Bureaucracy's science handling (setting off,
// or not Career) nothing changes. Bureaucracy's own payouts (ScienceEvent.ProgressResearch) run outside those four
// methods and are never caught.
[KSPAddon(KSPAddon.Startup.Instantly, true)]
public class XenozooScienceBridge : MonoBehaviour
{
    private const string Tag = "[XenozooScienceBridge] ";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool installed;
    private static int depth;           // inside one of the four awards
    private static string subjectId;    // what the award running now is for
    private static string subjectTitle;

    private void Awake()
    {
        if (installed)
        {
            return;
        }
        installed = true;
        try
        {
            MethodInfo addScience = typeof(ResearchAndDevelopment).GetMethod("AddScience", Any, null, new[] { typeof(float), typeof(TransactionReasons) }, null);
            MethodInfo study = Find(typeof(ZooScenario), "Study", 1);
            MethodInfo firstExhibit = Find(typeof(ZooScenario), "FirstExhibit", 2);
            MethodInfo recordKill = Find(typeof(XenoScenario), "RecordKill", 3);
            MethodInfo hiveDestroyed = Find(typeof(XenoScenario), "HiveDestroyed", 2);
            if (addScience == null || typeof(ResearchManager).GetMethod("NewScienceReceived", Any) == null)
            {
                Debug.LogWarning(Tag + "ResearchAndDevelopment.AddScience or Bureaucracy's ResearchManager.NewScienceReceived not found: Xenobiology's direct science awards stay direct");
                return;
            }
            Harmony harmony = new Harmony("XenozooScienceBridge");
            int n = 0;
            n += Scope(harmony, study, nameof(StudyPrefix));
            n += Scope(harmony, firstExhibit, nameof(FirstExhibitPrefix));
            n += Scope(harmony, recordKill, nameof(RecordKillPrefix));
            n += Scope(harmony, hiveDestroyed, nameof(HiveDestroyedPrefix));
            harmony.Patch(addScience, new HarmonyMethod(Own(nameof(AddSciencePrefix))));
            Debug.Log(Tag + "installed: " + n + " of 4 Xenobiology science awards go through Bureaucracy's research queue");
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "not installed: " + e);
        }
    }

    private static MethodInfo Find(Type t, string name, int parameters)
    {
        foreach (MethodInfo m in t.GetMethods(Any))
        {
            if (m.Name == name && m.GetParameters().Length == parameters)
            {
                return m;
            }
        }
        Debug.LogWarning(Tag + t.Name + "." + name + " not found: its science stays direct");
        return null;
    }

    private static MethodInfo Own(string name)
    {
        return typeof(XenozooScienceBridge).GetMethod(name, Any);
    }

    private static int Scope(Harmony harmony, MethodInfo target, string prefix)
    {
        if (target == null)
        {
            return 0;
        }
        harmony.Patch(target, new HarmonyMethod(Own(prefix)), null, null, new HarmonyMethod(Own(nameof(ScopeFinalizer))));
        return 1;
    }

    // a def's name for the queue: its displayName, else its name
    private static void Names(object def, out string id, out string shown)
    {
        id = "unknown";
        shown = "unknown";
        if (def == null)
        {
            return;
        }
        try
        {
            FieldInfo n = def.GetType().GetField("name", Any);
            FieldInfo d = def.GetType().GetField("displayName", Any);
            string name = n == null ? null : n.GetValue(def) as string;
            string display = d == null ? null : d.GetValue(def) as string;
            id = string.IsNullOrEmpty(name) ? (display ?? "unknown") : name;
            shown = string.IsNullOrEmpty(display) ? id : display;
        }
        catch
        {
        }
    }

    private static void Enter(string kind, string title, object def)
    {
        string id, shown;
        Names(def, out id, out shown);
        depth++;
        subjectId = "xenobiology_" + kind + "@" + id;
        subjectTitle = title + ": " + shown;
    }

    private static void StudyPrefix(ZooResident __0, out bool __state)
    {
        __state = true;
        object def = null;
        try
        {
            def = __0 == null ? null : __0.Def;
        }
        catch
        {
        }
        Enter("study", "Xenozoo behavior study", def);
    }

    private static void FirstExhibitPrefix(object __0, out bool __state)
    {
        __state = true;
        Enter("exhibit", "First on exhibit at the Xenozoo", __0);
    }

    private static void RecordKillPrefix(object __0, out bool __state)
    {
        __state = true;
        Enter("kill", "First specimen killed", __0);
    }

    private static void HiveDestroyedPrefix(object __0, out bool __state)
    {
        __state = true;
        object def = null;
        try
        {
            FieldInfo f = __0 == null ? null : __0.GetType().GetField("def", Any);
            def = f == null ? null : f.GetValue(__0);
        }
        catch
        {
        }
        Enter("hive", "Hive destroyed", def);
    }

    private static void ScopeFinalizer(bool __state)
    {
        if (__state && depth > 0)
        {
            depth--;
        }
    }

    private static bool AddSciencePrefix(float value, TransactionReasons reason)
    {
        if (depth <= 0 || value <= 0f)
        {
            return true;
        }
        try
        {
            if (HighLogic.CurrentGame == null || HighLogic.CurrentGame.Mode != Game.Modes.CAREER
                || SettingsClass.Instance == null || !SettingsClass.Instance.HandleScience || ResearchManager.Instance == null)
            {
                return true;
            }
            // only id and title are used by Bureaucracy's queue; the subject is not registered with R&D
            ScienceSubject subject = new ScienceSubject(subjectId ?? "xenobiology", subjectTitle ?? "Xenobiology", 1f, 1f, value);
            ResearchManager.Instance.NewScienceReceived(value, subject);
            ScreenMessages.PostScreenMessage("<color=#9FE07F>" + value.ToString("F1") + " science sent to the Research department</color>", 5f, ScreenMessageStyle.UPPER_CENTER);
            Debug.Log(Tag + value.ToString("F2") + " science (" + subjectTitle + ") queued with Bureaucracy's research");
            return false;
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "could not queue " + value + " science with Bureaucracy, credited directly: " + e);
            return true;
        }
    }
}
