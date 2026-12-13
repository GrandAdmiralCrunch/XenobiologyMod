using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>One ribbon, read from a XENO_RIBBON node anywhere in GameData.</summary>
    public class XenoRibbonDef
    {
        public string code, texture, name, description;
        public int prestige;
        public XenoAchievement trigger;
        public int count = 1;            // per-kerbal threshold on the trigger's counter
        public float percent;            // Discover only: % of all registered species (overrides count when > 0)
        public bool worldFirst;          // only the kerbal(s) behind the first such achievement in the save
        public bool newToSave;           // only when the subject is new to the whole save
        public string body = "";         // filter: the achievement happened on / is about this body
        public string subject = "";      // filter: species / fossil / clade / lair / panspermia name
        public object ffRibbon;          // Final Frontier's Ribbon object once registered

        public static XenoRibbonDef Parse(ConfigNode n)
        {
            var d = new XenoRibbonDef
            {
                code = n.GetValue("code"),
                texture = n.GetValue("texture"),
                name = n.GetValue("name"),
                description = n.GetValue("description") ?? "",
                body = n.GetValue("body") ?? "",
                subject = n.GetValue("subject") ?? "",
            };
            if (string.IsNullOrEmpty(d.code) || string.IsNullOrEmpty(d.texture) || string.IsNullOrEmpty(d.name)) return null;
            if (d.code.IndexOf(' ') >= 0) { XenoLog.Warn("XENO_RIBBON " + d.code + ": codes cannot contain spaces"); return null; }
            string t = n.GetValue("trigger");
            try { d.trigger = (XenoAchievement)Enum.Parse(typeof(XenoAchievement), t, true); }
            catch { XenoLog.Warn("XENO_RIBBON " + d.code + ": unknown trigger '" + t + "'"); return null; }
            n.TryGetValue("prestige", ref d.prestige);
            n.TryGetValue("count", ref d.count);
            n.TryGetValue("percent", ref d.percent);
            n.TryGetValue("worldFirst", ref d.worldFirst);
            n.TryGetValue("newToSave", ref d.newToSave);
            return d;
        }

        /// <summary>Does this event, for this kerbal, earn the ribbon?</summary>
        public bool Earned(XenoAchievementEvent e, KerbalXenoRecord r)
        {
            if (e.kind != trigger) return false;
            if (worldFirst && !e.firstEver) return false;
            if (newToSave && !e.newToSave) return false;
            if (body.Length > 0 && !string.Equals(body, e.body, StringComparison.OrdinalIgnoreCase)) return false;
            if (subject.Length > 0 && !string.Equals(subject, e.subject, StringComparison.OrdinalIgnoreCase)) return false;
            return worldFirst || MeetsThreshold(r);
        }

        /// <summary>For the catch-up pass: counter ribbons a kerbal has qualified for, whatever event did it.</summary>
        public bool QualifiesFromRecord(KerbalXenoRecord r)
        {
            if (worldFirst || newToSave || r == null) return false;
            if (subject.Length > 0) return r.Has(trigger, subject);
            return MeetsThreshold(r);
        }

        bool MeetsThreshold(KerbalXenoRecord r)
        {
            if (r == null) return false;
            int have = r.Count(trigger, body);
            if (trigger == XenoAchievement.Discover && percent > 0f)
            {
                int total = body.Length > 0
                    ? XenoDatabase.Lifeforms.Values.Count(l => string.Equals(l.body, body, StringComparison.OrdinalIgnoreCase))
                    : XenoDatabase.Lifeforms.Count;
                return total > 0 && have >= Mathf.CeilToInt(total * percent / 100f);
            }
            return have >= Math.Max(1, count);
        }
    }

    /// <summary>
    /// Final Frontier integration, by reflection only: dormant unless Nereid's FinalFrontier.dll is loaded.
    /// Registers every XENO_RIBBON at the main menu (before any save's Hall of Fame is read) and awards
    /// them from XenoEvents. A catch-up pass on each scene load hands out counter ribbons earned before
    /// Final Frontier was installed, or while it was missing.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class XenoFFBridge : MonoBehaviour
    {
        public static bool Active { get; private set; }
        public static readonly List<XenoRibbonDef> Ribbons = new List<XenoRibbonDef>();

        static object ff;
        static MethodInfo mRegister, mAward, mIsAwarded;

        void Start()
        {
            DontDestroyOnLoad(this);
            Type t = null;
            foreach (var la in AssemblyLoader.loadedAssemblies)
            {
                if (la.assembly == null || la.name != "FinalFrontier") continue;
                t = la.assembly.GetType("Nereid.FinalFrontier.ExternalInterface");
                if (t != null) break;
            }
            if (t == null) { XenoLog.Info("Final Frontier not installed: xenobiology ribbons disabled"); Destroy(this); return; }
            try
            {
                ff = Activator.CreateInstance(t);
                mRegister = t.GetMethod("RegisterRibbon", new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(bool), typeof(int) });
                mAward = t.GetMethod("AwardRibbonToKerbal", new[] { typeof(object), typeof(ProtoCrewMember) });
                mIsAwarded = t.GetMethod("IsRibbonAwardedToKerbal", new[] { typeof(object), typeof(ProtoCrewMember) });
                if (mRegister == null || mAward == null) throw new MissingMethodException("Final Frontier ExternalInterface API not as expected");
            }
            catch (Exception e) { XenoLog.Error("Final Frontier bridge failed to start: " + e.Message); Destroy(this); return; }

            LoadAndRegister();
            Active = Ribbons.Count > 0;
            if (!Active) { Destroy(this); return; }
            XenoEvents.OnAchievement += OnAchievement;
            GameEvents.onLevelWasLoadedGUIReady.Add(OnSceneReady);
        }

        void OnDestroy()
        {
            XenoEvents.OnAchievement -= OnAchievement;
            GameEvents.onLevelWasLoadedGUIReady.Remove(OnSceneReady);
        }

        static void LoadAndRegister()
        {
            Ribbons.Clear();
            var seen = new HashSet<string>();
            foreach (UrlDir.UrlConfig u in GameDatabase.Instance.GetConfigs("XENO_RIBBON"))
            {
                XenoRibbonDef d = XenoRibbonDef.Parse(u.config);
                if (d == null) { XenoLog.Warn("Skipping malformed XENO_RIBBON in " + u.url); continue; }
                if (!seen.Add(d.code)) { XenoLog.Warn("Duplicate XENO_RIBBON code " + d.code + " in " + u.url); continue; }
                if (!GameDatabase.Instance.ExistsTexture(d.texture)) XenoLog.Warn("Ribbon " + d.code + ": texture " + d.texture + " not found");
                try
                {
                    d.ffRibbon = mRegister.Invoke(ff, new object[] { d.code, d.texture, d.name, d.description, d.worldFirst, d.prestige });
                    if (d.ffRibbon != null) Ribbons.Add(d);
                }
                catch (Exception e) { XenoLog.Error("Registering ribbon " + d.code + " failed: " + (e.InnerException ?? e).Message); }
            }
            XenoLog.Info("Registered " + Ribbons.Count + " xenobiology ribbons with Final Frontier");
        }

        static bool IsAwarded(XenoRibbonDef d, ProtoCrewMember k)
        {
            if (mIsAwarded == null) return false;
            try { return (bool)mIsAwarded.Invoke(ff, new object[] { d.ffRibbon, k }); } catch { return false; }
        }

        static void Award(XenoRibbonDef d, ProtoCrewMember k)
        {
            if (k == null || d.ffRibbon == null || IsAwarded(d, k)) return;
            try
            {
                mAward.Invoke(ff, new object[] { d.ffRibbon, k });
                XenoLog.Info("Ribbon '" + d.name + "' awarded to " + k.name);
                if (HighLogic.LoadedSceneIsFlight)
                    ScreenMessages.PostScreenMessage("<color=#E8C76A>" + k.name + " earned the " + d.name + " ribbon</color>", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            catch (Exception e) { XenoLog.Error("Awarding ribbon " + d.code + " failed: " + (e.InnerException ?? e).Message); }
        }

        static void OnAchievement(XenoAchievementEvent e)
        {
            var scen = XenoScenario.Instance;
            if (scen == null || e.crew.Count == 0) return;
            foreach (var k in e.crew)
            {
                if (k == null) continue;
                KerbalXenoRecord r = scen.RecordFor(k.name);
                foreach (var d in Ribbons) if (d.Earned(e, r)) Award(d, k);
            }
        }

        void OnSceneReady(GameScenes s)
        {
            if (s == GameScenes.SPACECENTER || s == GameScenes.FLIGHT || s == GameScenes.TRACKSTATION) StartCoroutine(CatchUp());
        }

        /// <summary>Hand out counter ribbons already earned (old saves, Final Frontier installed late).</summary>
        IEnumerator CatchUp()
        {
            yield return new WaitForSeconds(2f);   // let Final Frontier finish loading its Hall of Fame
            var scen = XenoScenario.Instance;
            if (scen == null || HighLogic.CurrentGame == null) yield break;
            foreach (var r in scen.Records.Values.ToArray())
            {
                ProtoCrewMember k = null;
                try { k = HighLogic.CurrentGame.CrewRoster[r.name]; } catch (Exception swallowedEx) { XenoLog.Swallowed("XenoFFBridge:196", swallowedEx); }
                if (k == null) continue;
                foreach (var d in Ribbons) if (d.QualifiesFromRecord(r)) Award(d, k);
            }
        }
    }
}
