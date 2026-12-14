using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>Kills and extinctions, per save. A species marked extinct never spawns again in this save.</summary>
    public class ExtinctionRecord
    {
        public string id, by = "";
        public double ut;
    }

    public partial class XenoScenario
    {
        public readonly Dictionary<string, ExtinctionRecord> Extinct = new Dictionary<string, ExtinctionRecord>();
        public readonly Dictionary<string, int> Kills = new Dictionary<string, int>();
        public static event Action<string> OnExtinction;     // species name

        /// <summary>Extinct in the wild: no more spawn anywhere. Captives at the Xenozoo may still live (see ExtinctEverywhere).</summary>
        public static bool IsExtinct(string species)
        {
            return Instance != null && species != null && Instance.Extinct.ContainsKey(species);
        }

        /// <summary>Extinct in the wild and no living captive at the Xenozoo: the species is truly gone.</summary>
        public static bool ExtinctEverywhere(string species)
        {
            return IsExtinct(species) && ZooScenario.LivingCount(species) == 0;
        }

        public static int KillCount(string species)
        {
            int n; return Instance != null && Instance.Kills.TryGetValue(species, out n) ? n : 0;
        }

        public static void RecordKill(LifeformDef def, Vessel killer, HealthInfo info)
        {
            if (Instance == null || def == null) return;
            int n; Instance.Kills.TryGetValue(def.name, out n);
            Instance.Kills[def.name] = n + 1;
            if (n == 0 && info != null && info.killScience > 0f && ResearchAndDevelopment.Instance != null)
            {
                ResearchAndDevelopment.Instance.AddScience(info.killScience, TransactionReasons.ScienceTransmission);
                ScreenMessages.PostScreenMessage(string.Format("<color=#9FE07F>First {0} killed: +{1:F0} science</color>", def.displayName, info.killScience), 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            XenoLog.Info(string.Format("Kill: {0} (#{1}) by {2}", def.name, n + 1, killer != null ? killer.vesselName : "unknown"));
        }

        public void MarkExtinct(IEnumerable<string> species, string by, string message)
        {
            bool any = false;
            foreach (string s in species)
            {
                if (string.IsNullOrEmpty(s) || Extinct.ContainsKey(s)) continue;
                Extinct[s] = new ExtinctionRecord { id = s, by = by ?? "", ut = Planetarium.GetUniversalTime() };
                any = true;
                XenoLog.Info("Extinct: " + s);
                if (OnExtinction != null) OnExtinction(s);
                XenoEvents.Extinct(s);
            }
            if (!any) return;
            int captives = 0;
            foreach (string s in species) captives += ZooScenario.LivingCount(s);
            if (captives > 0)
                message = (string.IsNullOrEmpty(message) ? "The species is extinct in the wild." : message) + "\n\n" +
                    (captives == 1 ? "One survivor lives on in captivity at the Xenozoo." : captives + " survivors live on in captivity at the Xenozoo.") +
                    " The species is not yet lost.";
            if (!string.IsNullOrEmpty(message))
            {
                ScreenMessages.PostScreenMessage("<color=#E0C090>" + message + "</color>", 12f, ScreenMessageStyle.UPPER_CENTER);
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "xenoExtinction", "Extinction",
                    message, "Close", false, HighLogic.UISkin);
            }
            Recompute(true);
        }

        void LoadCombat(ConfigNode node)
        {
            Extinct.Clear(); Kills.Clear(); DestroyedHives.Clear();
            foreach (string s in node.GetValues("hiveDead")) DestroyedHives.Add(s);
            DamagedHives.Clear();
            foreach (string s in node.GetValues("hiveHp"))
            {
                int bar = s.LastIndexOf('|'); float hp;
                if (bar > 0 && float.TryParse(s.Substring(bar + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hp)) DamagedHives[s.Substring(0, bar)] = hp;
            }
            foreach (ConfigNode n in node.GetNodes("EXTINCT"))
            {
                var r = new ExtinctionRecord { id = n.GetValue("id") };
                if (string.IsNullOrEmpty(r.id)) continue;
                r.by = n.GetValue("by") ?? ""; n.TryGetValue("ut", ref r.ut);
                Extinct[r.id] = r;
            }
            foreach (ConfigNode n in node.GetNodes("KILLS"))
            {
                string id = n.GetValue("id"); int c = 0;
                if (!string.IsNullOrEmpty(id) && n.TryGetValue("count", ref c)) Kills[id] = c;
            }
        }

        void SaveCombat(ConfigNode node)
        {
            foreach (string s in DestroyedHives) node.AddValue("hiveDead", s);
            foreach (var kv in DamagedHives) node.AddValue("hiveHp", kv.Key + "|" + kv.Value.ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
            foreach (var r in Extinct.Values)
            {
                var n = node.AddNode("EXTINCT");
                n.AddValue("id", r.id); n.AddValue("by", r.by); n.AddValue("ut", r.ut);
            }
            foreach (var kv in Kills)
            {
                var n = node.AddNode("KILLS");
                n.AddValue("id", kv.Key); n.AddValue("count", kv.Value);
            }
        }
    }
}
