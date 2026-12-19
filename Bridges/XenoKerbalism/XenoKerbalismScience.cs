// XenoKerbalism: optional plugin, Xenobiology's science through Kerbalism's science system.
//
// Xenobiology itself has no reference to Kerbalism. This plugin is only loaded when Harmony is installed (which
// Kerbalism needs anyway) and does nothing unless Kerbalism is loaded; then it registers the three delegates of
// Xenobiology.KerbalismBridge and installs two Harmony patches on Kerbalism:
//   * StoreFile: field notes, photos, recordings, fossil / lair surveys and lab analyses become a file on a drive of
//     the vessel (or EVA kerbal) that did the work. Nothing is submitted to stock R&D.
//   * RecoveryPrefix (on VesselRecovery.OnVesselRecovered): CO-Z specimens are credited through Kerbalism when the
//     vessel is recovered (live / dead multiplier already in the saved amount); the nodes are removed so stock
//     recovery pays nothing.
//   * MaxValuePostfix (on SubjectData.ScienceMaxValue): Kerbalism prices a subject from its EXPERIMENT_DEFINITION, but
//     Xenobiology prices it per species (the stock subject's scienceCap). The postfix makes Kerbalism use that
//     per-subject value, so every file is exactly one experiment "DataSize" (set to the EVA report size by
//     Patches\XenoKerbalism.cfg) whatever it is worth.
// Kerbalism types appear in method bodies only, never in a field, a base type or a signature, and those methods run
// only after Kerbalism has been found: the plugin loads cleanly without it.
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using KERBALISM;
using UnityEngine;
using Xenobiology;

[assembly: AssemblyTitle("XenoKerbalism")]
[assembly: AssemblyDescription("Optional Kerbalism support for Xenobiology: science files and the power planner")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: KSPAssembly("XenoKerbalism", 1, 0)]
[assembly: KSPAssemblyDependency("Xenobiology", 0, 0)]
[assembly: KSPAssemblyDependency("0Harmony", 0, 0)]

namespace XenoKerbalism
{
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class XenoKerbalismScience : MonoBehaviour
    {
        private static bool done;
        private static bool warned;

        private void Start()
        {
            if (done) return;
            done = true;
            bool kerbalism = false;
            foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
            {
                if (a != null && a.assembly != null && a.assembly.GetName().Name == "Kerbalism")
                {
                    kerbalism = true;
                    break;
                }
            }
            if (!kerbalism) return;      // no Kerbalism: Xenobiology keeps its stock science
            try
            {
                Hook();
                KerbalismBridge.ScienceOn = ScienceOn;
                KerbalismBridge.StoreFile = Store;
                KerbalismBridge.Retrieve = Retrieve;
                Debug.Log("[Xenobiology] Kerbalism bridge installed (science is stored and credited by Kerbalism)");
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] Kerbalism bridge: could not install, Xenobiology keeps its stock science: " + e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ScienceOn()
        {
            return Features.Science;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hook()
        {
            BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Harmony harmony = new Harmony("Xenobiology.KerbalismBridge");
            Type self = typeof(XenoKerbalismScience);

            MethodInfo getter = typeof(SubjectData).GetProperty("ScienceMaxValue", all).GetGetMethod(true);
            harmony.Patch(getter, null, new HarmonyMethod(self.GetMethod("MaxValuePostfix", all)), null, null);

            MethodInfo recovered = typeof(VesselRecovery).GetMethod("OnVesselRecovered", all);
            if (recovered == null) Debug.LogError("[Xenobiology] Kerbalism bridge: VesselRecovery.OnVesselRecovered not found, specimens will not be credited");
            else harmony.Patch(recovered, new HarmonyMethod(self.GetMethod("RecoveryPrefix", all)), null, null, null);
        }

        // Kerbalism: ScienceMaxValue = experiment scienceCap x situation multiplier. Ours: whatever the species is worth.
        // (__instance is a KERBALISM.SubjectData; typed object so that no signature here names a Kerbalism type.)
        private static void MaxValuePostfix(object __instance, ref double __result)
        {
            MaxValue(__instance, ref __result);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void MaxValue(object instance, ref double result)
        {
            UnknownSubjectData sd = instance as UnknownSubjectData;
            if (sd == null) return;
            ScienceSubject s = sd.RnDSubject;
            if (s == null || !(s.scienceCap > 0f)) return;
            if (sd.ExpInfo == null || !sd.ExpInfo.ExperimentId.StartsWith("xeno", StringComparison.Ordinal)) return;
            result = s.scienceCap;
        }

        /// <summary>
        /// Store what Xenobiology just collected as a Kerbalism file on a drive of <paramref name="v"/>.
        /// Returns false only when Kerbalism's science feature is off (the caller then uses its stock path);
        /// true means "handled by Kerbalism", including when nothing could be stored.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Store(Vessel v, ScienceSubject subject, float value, string sourceTitle, string resultText, string storedVerb)
        {
            if (!Features.Science) return false;
            try
            {
                if (v == null || subject == null) return true;
                float gain = HighLogic.CurrentGame.Parameters.Career.ScienceGainMultiplier;
                // Kerbalism keeps RnD subject science in credited points (gain included), so the cap is too.
                subject.scienceCap = value * subject.subjectValue * gain * KerbalismBridge.FieldScale(subject.id);

                SubjectData sd = ScienceDB.GetSubjectDataFromStockId(subject.id, subject, sourceTitle);
                if (sd == null)
                {
                    Debug.LogWarning("[Xenobiology] Kerbalism bridge: no Kerbalism subject for " + subject.id + ", nothing stored");
                    return true;
                }
                if (sd.RnDSubject != subject) sd.CheckRnD();

                double worth = subject.scienceCap;
                double remaining = worth - subject.science;
                if (remaining < 0.01)
                {
                    ScreenMessages.PostScreenMessage("Nothing new to learn about " + sourceTitle + " here (already in the R&D archives).", 3f, ScreenMessageStyle.UPPER_LEFT);
                    return true;
                }

                VesselData vd = v.KerbalismData();
                foreach (Drive d in Drive.GetDrives(vd, true))
                {
                    if (d.files.ContainsKey(sd))
                    {
                        ScreenMessages.PostScreenMessage("Already carrying notes on " + sourceTitle + " from here.", 3f, ScreenMessageStyle.UPPER_LEFT);
                        return true;
                    }
                }

                if (!warned && Math.Abs(sd.ScienceMaxValue - worth) > 0.01 * worth + 0.001)
                {
                    // The file below is still sized from the real SciencePerMB, so it is worth the right amount; only its size is off.
                    warned = true;
                    Debug.LogWarning("[Xenobiology] Kerbalism bridge: per-species value hook is not in effect (Kerbalism says " + sd.ScienceMaxValue.ToString("F2") + ", expected " + worth.ToString("F2") + " for " + subject.id + "); file sizes will not match the EVA report size");
                }
                double perMB = sd.SciencePerMB;
                double size = perMB > 0.0 ? remaining / perMB : sd.ExpInfo.DataSize;
                Drive drive = Drive.FileDrive(vd, size);
                if (drive == null)
                {
                    Message.Post(Lib.Color(Lib.BuildString(sd.FullTitle, " can not be stored"), Lib.Kolor.Red, false), "No hard drive on " + v.vesselName);
                    return true;
                }
                if (!drive.Record_file(sd, size, true, false))
                {
                    Message.Post(Lib.Color(Lib.BuildString(sd.FullTitle, " can not be stored"), Lib.Kolor.Red, false), "Not enough space on hard drive");
                    return true;
                }
                File file;
                if (!string.IsNullOrEmpty(resultText) && drive.files.TryGetValue(sd, out file)) file.resultText = resultText;

                ScreenMessages.PostScreenMessage((string.IsNullOrEmpty(storedVerb) ? "Data stored" : storedVerb) + ": " + sourceTitle + " (" + Lib.HumanReadableDataSize(size) + ")", 3f, ScreenMessageStyle.UPPER_LEFT);
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] Kerbalism bridge: storing science failed: " + e);
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float Retrieve(ScienceSubject subject, double points, ProtoVessel pv)
        {
            SubjectData sd = ScienceDB.GetSubjectDataFromStockId(subject.id, subject, null);
            if (sd == null)
            {
                Debug.LogWarning("[Xenobiology] Kerbalism bridge: no Kerbalism subject for " + subject.id + ", nothing credited");
                return 0f;
            }
            if (sd.RnDSubject != subject) sd.CheckRnD();
            return (float)sd.RetrieveScience(points, false, pv, null);
        }

        // Harmony prefix on VesselRecovery.OnVesselRecovered: runs before stock R&D looks for ScienceData nodes.
        private static void RecoveryPrefix(ProtoVessel pv)
        {
            Recovered(pv);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Recovered(ProtoVessel pv)
        {
            try
            {
                if (pv == null || !Features.Science) return;
                double total = 0.0;
                int count = 0;
                foreach (ProtoPartSnapshot pps in pv.protoPartSnapshots)
                {
                    foreach (ProtoPartModuleSnapshot m in pps.modules)
                    {
                        if (m.moduleName != "ModuleXenoContainment" || m.moduleValues == null) continue;
                        ConfigNode mv = m.moduleValues;
                        ConfigNode[] data = mv.GetNodes("XENO_SPECIMEN_SCIENCE");
                        if (data.Length == 0) data = mv.GetNodes("ScienceData");   // saved without this plugin
                        ConfigNode[] specimens = mv.GetNodes("SPECIMEN");
                        float live = 3f, dead = 1.2f;
                        Multipliers(pps, ref live, ref dead);
                        for (int i = 0; i < data.Length; i++)
                        {
                            bool alive = true;
                            if (i < specimens.Length) specimens[i].TryGetValue("alive", ref alive);
                            double got = Credit(pv, data[i], alive, live, dead);
                            if (got >= 0.0)
                            {
                                total += got;
                                count++;
                            }
                        }
                        // Never leave anything for stock recovery to pay out.
                        mv.RemoveNodes("XENO_SPECIMEN_SCIENCE");
                        mv.RemoveNodes("ScienceData");
                    }
                }
                if (count > 0)
                {
                    Debug.Log("[Xenobiology] Kerbalism bridge: " + count + " specimen(s) recovered, +" + total.ToString("F1") + " science");
                    Message.Post(Lib.BuildString("<b>", count.ToString(), " CO-Z specimen", count == 1 ? "" : "s", "</b> delivered to R&D"), Lib.HumanReadableScience(total, false));
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] Kerbalism bridge: specimen recovery failed: " + e);
            }
        }

        private static void Multipliers(ProtoPartSnapshot pps, ref float live, ref float dead)
        {
            if (pps.partInfo == null || pps.partInfo.partPrefab == null) return;
            Part prefab = pps.partInfo.partPrefab;
            for (int i = 0; i < prefab.Modules.Count; i++)
            {
                PartModule pm = prefab.Modules[i];
                if (pm == null || pm.moduleName != "ModuleXenoContainment") continue;
                live = pm.Fields.GetValue<float>("liveMultiplier");
                dead = pm.Fields.GetValue<float>("deadMultiplier");
                return;
            }
        }

        // Returns the science credited, or -1 when the node could not be used.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static double Credit(ProtoVessel pv, ConfigNode node, bool alive, float live, float dead)
        {
            string id = node.GetValue("subjectID");
            float amount = 0f;                      // species scienceValue x (live or dead multiplier)
            node.TryGetValue("data", ref amount);
            if (string.IsNullOrEmpty(id) || !(amount > 0f) || ResearchAndDevelopment.Instance == null) return -1.0;
            amount *= KerbalismBridge.PerBiomeScale;      // specimens are per biome too, see KerbalismBridge.FieldScale
            string title = node.GetValue("title");

            float gain = HighLogic.CurrentGame.Parameters.Career.ScienceGainMultiplier;
            float mult = alive ? live : dead;
            float cap = (mult > 0f ? amount / mult * Mathf.Max(live, dead) : amount) * gain;   // a live specimen's worth

            ScienceSubject subject = ResearchAndDevelopment.GetSubjectByID(id);
            if (subject != null)
            {
                subject.scienceCap = cap;
                if (!string.IsNullOrEmpty(title)) subject.title = title;
            }
            SubjectData sd = ScienceDB.GetSubjectDataFromStockId(id, subject, null);
            if (sd == null)
            {
                Debug.LogWarning("[Xenobiology] Kerbalism bridge: no Kerbalism subject for specimen " + id);
                return -1.0;
            }
            if (subject == null)
            {
                sd.CreateSubjectInRnD();
                if (sd.RnDSubject == null) return -1.0;
                sd.RnDSubject.scienceCap = cap;
                if (!string.IsNullOrEmpty(title)) sd.RnDSubject.title = title;
            }
            else if (sd.RnDSubject != subject)
            {
                sd.CheckRnD();
            }
            return sd.RetrieveScience(amount * gain, false, pv, null);
        }
    }
}
