using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Careers at the Xenozoo: keepers (scientists) slowly gain experience from their service, and earn
    /// Final Frontier ribbons through the XENO_RIBBON system (trigger ZooKeeping: XB_ZooKeeper at 5 days, XB_HeadKeeper at 250).
    ///
    /// Experience uses KSP's own mechanism: entries in the kerbal's career log, of five types registered with
    /// KerbalRoster.AddExperienceType (the same way stock Training1..5 entries set levels). All five sit in one
    /// dedicated "flight" of the career log, where KSP counts only the best entry per body, so a keeper's zoo
    /// experience is always their highest tier, on top of whatever they earn flying:
    ///   15 days: 1 xp · 40 days: 2 · 80 days: 4 · 150 days: 6 · 250 days: 8
    /// Level thresholds are 2, 8, 16, 32 and 64 xp, so long service alone takes a scientist to level 2. Days count
    /// only while the keeper is at KSC (Available), not while they are off on a mission.
    /// </summary>
    public partial class ZooScenario
    {
        public readonly Dictionary<string, double> KeeperDays = new Dictionary<string, double>();
        public static readonly double[] TierDays = { 15, 40, 80, 150, 250 };
        public static readonly float[] TierXP = { 1f, 2f, 4f, 6f, 8f };
        const int ZooFlight = 9900;                       // the career-log "flight" that holds zoo service
        static bool xpRegistered;

        public static string TierType(int i) { return "XenoZookeeper" + (i + 1); }

        static void RegisterExperience()
        {
            if (xpRegistered) return;
            xpRegistered = true;
            try
            {
                KerbalRoster.CalculateExperience(new FlightLog[0]);     // let the roster set up its stock types first
                for (int i = 0; i < TierDays.Length; i++)
                    KerbalRoster.AddExperienceType(TierType(i), "Kept the Xenozoo for " + TierDays[i] + " days", TierXP[i], TierXP[i]);
            }
            catch (Exception e) { XenoLog.Warn("Xenozoo: could not register keeper experience: " + e.Message); }
        }

        /// <summary>Highest service tier reached (-1 = none yet).</summary>
        public static int TierFor(double days) { int t = -1; for (int i = 0; i < TierDays.Length; i++) if (days >= TierDays[i]) t = i; return t; }

        void KeeperService(float days)
        {
            ZooRoster.Sync(Keepers, false, false);      // a keeper back from a mission is taken on again
            if (Sandbox || HighLogic.CurrentGame == null) return;
            RegisterExperience();
            foreach (var c in KeeperCrew().ToList())
            {
                if (ZooRoster.Status(c) != ProtoCrewMember.RosterStatus.Available) continue;     // away on a mission (a keeper Assigned to the zoo reads Available here)
                double before; KeeperDays.TryGetValue(c.name, out before);
                double after = before + days;
                KeeperDays[c.name] = after;
                int t0 = TierFor(before), t1 = TierFor(after);
                if (t1 > t0) GrantTier(c, t1);
                if (XenoScenario.Instance != null) XenoScenario.Instance.RecordZooService(c, (int)Math.Floor(after));   // ribbons: XB_ZooKeeper, XB_HeadKeeper
            }
        }

        void GrantTier(ProtoCrewMember c, int tier)
        {
            try
            {
                string home = FlightGlobals.GetHomeBodyName();
                for (int i = 0; i <= tier; i++)
                    if (!c.careerLog.HasEntry(TierType(i))) c.careerLog.AddEntry(new FlightLog.Entry(ZooFlight, TierType(i), home));
                int oldLevel = c.experienceLevel;
                float xp = KerbalRoster.CalculateExperience(new[] { c.careerLog });
                c.experience = xp;
                c.experienceLevel = KerbalRoster.CalculateExperienceLevel(xp);
                string msg = string.Format("Xenozoo: {0} has kept the zoo for {1} days.", c.name, TierDays[tier]);
                if (c.experienceLevel > oldLevel) msg += " Promoted to level " + c.experienceLevel + "!";
                ScreenMessages.PostScreenMessage("<color=#C8E08A>" + msg + "</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
            }
            catch (Exception e) { XenoLog.Warn("Xenozoo: keeper experience for " + c.name + " failed: " + e.Message); }
        }

        void SaveKeeping(ConfigNode node)
        {
            var k = node.AddNode("KEEPER_SERVICE");
            foreach (var kv in KeeperDays) k.AddValue(kv.Key.Replace(' ', '_'), kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }

        void LoadKeeping(ConfigNode node)
        {
            KeeperDays.Clear();
            var k = node.GetNode("KEEPER_SERVICE");
            if (k == null) return;
            foreach (ConfigNode.Value v in k.values)
            {
                double d;
                if (double.TryParse(v.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) KeeperDays[v.name.Replace('_', ' ')] = d;
            }
        }
    }

}
