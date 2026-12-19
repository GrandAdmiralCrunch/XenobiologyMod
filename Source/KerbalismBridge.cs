using System;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Xenobiology's side of the Kerbalism science bridge. Xenobiology has no reference to Kerbalism: the optional
    /// XenoKerbalism plugin (Bridges\XenoKerbalism, loaded only next to Kerbalism and Harmony) registers the three
    /// delegates below, and until it does <see cref="Active"/> is false and every caller uses its stock path.
    ///
    /// Xenobiology makes one stock ScienceSubject per species / fossil / lair and either submits it straight to R&amp;D
    /// or drops a stock ScienceData into a ModuleScienceContainer. Kerbalism removes every ModuleScienceContainer and
    /// keeps science as files on drives, so with Kerbalism's science feature on:
    ///  - Store: field notes, photos, recordings, fossil / lair surveys and lab analyses become a file on a drive of the
    ///    vessel (or EVA kerbal) that did the work. Nothing is submitted to stock R&amp;D.
    ///  - SubmitZoo / SubmitArtifact: the two places the mod pays science straight into R&amp;D on arrival at home are
    ///    credited through Kerbalism instead.
    ///  - SpecimenNode: CO-Z specimens are saved under a node name stock recovery does not read; the plugin credits them
    ///    through Kerbalism when the vessel is recovered.
    /// </summary>
    public static class KerbalismBridge
    {
        /// <summary>
        /// Field science that repeats per biome: the same species is a new subject in every biome it lives in, so with
        /// Kerbalism each one is worth this share. "Per biome" = the experiment definition has a biomeMask (observations,
        /// photos, hydrophone recordings, fossil studies) and CO-Z specimens. Lair surveys, linguistics, studies, dialogues
        /// and lab analyses (biomeMask = 0) keep their full value.
        /// </summary>
        public static float PerBiomeScale = 0.125f;

        /// <summary>Set by the plugin: is Kerbalism's science feature enabled in this game?</summary>
        public static Func<bool> ScienceOn;

        /// <summary>
        /// Set by the plugin: store what was just collected as a Kerbalism file on a drive of the vessel
        /// (vessel, subject, value, sourceTitle, resultText, storedVerb). False only when Kerbalism's science feature is
        /// off (the caller then uses its stock path); true means "handled by Kerbalism", including when nothing could be stored.
        /// </summary>
        public static Func<Vessel, ScienceSubject, float, string, string, string, bool> StoreFile;

        /// <summary>Set by the plugin: credit points of a subject through Kerbalism (subject, points, vessel); the points credited.</summary>
        public static Func<ScienceSubject, double, ProtoVessel, float> Retrieve;

        private static ScienceSubject artifactSubject;   // SubmitArtifact: subject whose cap already includes the gain
        private static float artifactCap;

        /// <summary>True once the XenoKerbalism plugin has registered, which it only does with Kerbalism installed.</summary>
        public static bool Active
        {
            get { return StoreFile != null && Retrieve != null && ScienceOn != null; }
        }

        private static bool Routed
        {
            get
            {
                try { return Active && ScienceOn(); }
                catch (Exception) { return false; }
            }
        }

        /// <summary>Node name ModuleXenoContainment.OnSave uses for its per-specimen science nodes.</summary>
        public static string SpecimenNode
        {
            get { return Routed ? "XENO_SPECIMEN_SCIENCE" : "ScienceData"; }
        }

        /// <summary>See <see cref="StoreFile"/>. Call only when <see cref="Active"/>.</summary>
        public static bool Store(Vessel v, ScienceSubject subject, float value, string sourceTitle, string resultText, string storedVerb)
        {
            return StoreFile != null && StoreFile(v, subject, value, sourceTitle, resultText, storedVerb);
        }

        /// <summary><see cref="PerBiomeScale"/> for a subject of a per-biome experiment, else 1.</summary>
        public static float FieldScale(string subjectId)
        {
            try
            {
                int at = subjectId.IndexOf('@');
                ScienceExperiment e = ResearchAndDevelopment.GetExperiment(at > 0 ? subjectId.Substring(0, at) : subjectId);
                if (e != null && e.biomeMask != 0) return PerBiomeScale;
            }
            catch (Exception) { }
            return 1f;
        }

        // Both of these stand in for a "ResearchAndDevelopment.Instance.SubmitScienceData(amount, subject, xmit, pv, rev)"
        // call (same arguments, same float result = points credited), so the stock path is simply that call.

        /// <summary>ModuleXenoContainment.TransferToZoo: a live specimen handed to the Xenozoo (amount = scienceValue x liveMultiplier).</summary>
        public static float SubmitZoo(ResearchAndDevelopment rnd, float amount, ScienceSubject subject, float xmit, ProtoVessel pv, bool rev)
        {
            if (!Routed) return rnd.SubmitScienceData(amount, subject, xmit, pv, rev);
            try
            {
                if (subject == null || !(amount > 0f)) return 0f;
                amount *= PerBiomeScale;      // specimens are per biome too, see FieldScale
                float gain = HighLogic.CurrentGame.Parameters.Career.ScienceGainMultiplier;
                subject.scienceCap = amount * gain;      // a live specimen's worth, as the plugin's recovery credit does
                return Retrieve(subject, amount * gain, pv);
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] Kerbalism bridge: zoo specimen science failed: " + e);
                return 0f;
            }
        }

        /// <summary>XenoTrade.SubmitRecoveryScience: one recovered trade artifact (amount = good.science x dataScale; the caller has just set scienceCap = good.scienceCap x subjectValue).</summary>
        public static float SubmitArtifact(ResearchAndDevelopment rnd, float amount, ScienceSubject subject, float xmit, ProtoVessel pv, bool rev)
        {
            if (!Routed) return rnd.SubmitScienceData(amount, subject, xmit, pv, rev);
            try
            {
                if (subject == null || !(amount > 0f)) return 0f;
                float gain = HighLogic.CurrentGame.Parameters.Career.ScienceGainMultiplier;
                // The caller resets the cap (without gain) before each batch and then submits several times: add the gain once.
                if (subject != artifactSubject || subject.scienceCap != artifactCap)
                {
                    subject.scienceCap *= gain;
                    artifactSubject = subject;
                    artifactCap = subject.scienceCap;
                }
                float scale = subject.dataScale > 0f ? subject.dataScale : 1f;
                return Retrieve(subject, amount / scale * subject.subjectValue * gain, pv);
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] Kerbalism bridge: artifact science failed: " + e);
                return 0f;
            }
        }
    }
}
