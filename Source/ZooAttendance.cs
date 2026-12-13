using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Visitors and the gate. Every animal on show draws a crowd; the crowd pays for tickets and spends at
    /// the kiosks, and in career that money arrives as funds while the upkeep is paid out separately.
    ///
    /// Each species on exhibit draws visitors per day from:
    ///   base 40, +12 per sqrt(metre) of size, +30 if dangerous, +120 for megafauna (or a unique animal),
    ///   +60 if from another world, +35 while it has young;
    ///   x herd (1 + 0.15 per extra animal, up to 6), x research (1 + 0.08 per tier: better signs and talks),
    ///   x wellbeing (0.5 + 0.5 x average wellbeing).
    /// New species bring a rush: an extra 150% of their draw, halving every 8 days. Feeding shows bring a buzz
    /// (+8% each, fading over a couple of days). Variety helps (+3% per kind of enclosure in use), and reputation
    /// moves the total between x0.85 and x1.15. The day's total saturates toward each level's visitor capacity.
    /// </summary>
    public partial class ZooScenario
    {
        public double visitorsPerDay, ticketsToday, spendToday;
        public double visitorsTotal, ticketsTotal;
        public double dayVisitors, dayTickets, dayUpkeep, dayClock;     // the running day, for the daily report
        public double buzz;                                            // feeding-show excitement, fades
        public readonly Dictionary<string, double> Novelty = new Dictionary<string, double>();   // species -> UT it went on show
        public readonly List<KeyValuePair<string, double>> TopDraws = new List<KeyValuePair<string, double>>();
        double lastReportReal = -999;
        const double NoveltyHalfLifeDays = 8.0;

        /// <summary>Fees per visitor at this level: ticket, and what they spend inside (food, maps, plush aliens).</summary>
        public void Fees(out double ticket, out double spend, out double cap)
        {
            var L = ZooDefs.Facility.Level(Level);
            ticket = L != null && L.ticket > 0 ? L.ticket : 4.0 + Level;
            spend = L != null && L.spendPerVisitor > 0 ? L.spendPerVisitor : 1.0 + Level;
            cap = L != null && L.visitorCap > 0 ? L.visitorCap : new[] { 1500.0, 4000.0, 9000.0, 15000.0 }[Mathf.Clamp(Level - 1, 0, 3)];
        }

        /// <summary>One species' daily draw (before the zoo-wide multipliers).</summary>
        public double Draw(LifeformDef d, List<ZooResident> here)
        {
            if (d == null || here.Count == 0) return 0;
            var adult = d.adultDef ?? d;
            double a = 40.0 + 12.0 * Math.Sqrt(Math.Max(0.1, adult.size));
            if (ZooDefs.Dangerous(adult)) a += 30;
            if (adult.unique || adult.size >= 6f) a += 120;
            var home = FlightGlobals.GetHomeBody();
            if (adult.celestialBody != null && home != null && adult.celestialBody != home) a += 60;
            if (here.Any(r => r.matureUT > 0)) a += 35;
            a *= 1.0 + 0.15 * Math.Min(here.Count - 1, 6);
            a *= 1.0 + 0.08 * Tier(adult);
            a *= 0.5 + 0.5 * here.Average(r => r.wellbeing) / 100.0;
            double since;
            if (Novelty.TryGetValue(adult.name, out since))
            {
                double days = (Planetarium.GetUniversalTime() - since) / DaySeconds;
                if (days >= 0 && days < 60) a *= 1.0 + 1.5 * Math.Pow(0.5, days / NoveltyHalfLifeDays);
            }
            return a;
        }

        /// <summary>Visitors per day now, and the list of top draws (for the window).</summary>
        public double Attendance()
        {
            TopDraws.Clear();
            double raw = 0;
            foreach (var g in Residents.Where(r => !r.InQuarantine).GroupBy(r => { var d = r.Def; return d != null ? (d.adultDef ?? d).name : r.species; }))
            {
                var list = g.ToList();
                var d = list[0].Def;
                double a = Draw(d, list);
                raw += a;
                if (d != null) TopDraws.Add(new KeyValuePair<string, double>((d.adultDef ?? d).displayName, a));
            }
            TopDraws.Sort((x, y) => y.Value.CompareTo(x.Value));
            if (raw <= 0) return 0;
            int kinds = Residents.Where(r => !r.InQuarantine).Select(r => ZooDefs.Facility.Enclosure(r.enclosure)).Where(e => e != null).Select(e => e.kind + e.style).Distinct().Count();
            raw *= 1.0 + 0.03 * kinds;
            raw *= 1.0 + buzz;
            if (Career && Reputation.Instance != null) raw *= 0.85 + 0.3 * Mathf.Clamp01(Reputation.CurrentRep / 1000f);
            double ticket, spend, cap; Fees(out ticket, out spend, out cap);
            return cap * (1.0 - Math.Exp(-raw / cap));          // crowds thin out as the gate nears capacity
        }

        /// <summary>A new species on show: the papers write it up and the crowds come.</summary>
        void Arrival(LifeformDef d, bool silent)
        {
            if (d == null) return;
            var adult = d.adultDef ?? d;
            if (Novelty.ContainsKey(adult.name)) return;
            Novelty[adult.name] = Planetarium.GetUniversalTime();
            if (!silent && visitorsEnabled)
                ScreenMessages.PostScreenMessage("<color=#FFD878>Xenozoo: the papers are full of the new " + adult.displayName + ". Expect crowds!</color>", 6f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void FeedingBuzz() { buzz = Math.Min(0.5, buzz + 0.08); }

        /// <summary>The day's money: tickets and spending in, upkeep out (career); attendance is kept in every mode.</summary>
        void Economy(float days)
        {
            buzz *= Math.Pow(0.5, days / 1.0);                  // a feeding show is old news in a day or two
            visitorsPerDay = visitorsEnabled ? Attendance() : 0;
            double ticket, spend, cap; Fees(out ticket, out spend, out cap);
            ticketsToday = visitorsPerDay * ticket; spendToday = visitorsPerDay * spend;
            var L = ZooDefs.Facility.Level(Level);
            double upkeep = Career && upkeepEnabled ? ((L != null ? L.upkeepPerDay : 1000) + ZooDefs.Facility.upkeepPerResident * Residents.Count) : 0;
            double income = Career ? ticketsToday + spendToday : 0;
            visitorsToday = income; upkeepToday = upkeep;
            double v = visitorsPerDay * days;
            visitorsTotal += v; dayVisitors += v; dayTickets += income * days; dayUpkeep += upkeep * days; dayClock += days;
            if (Career)
            {
                if (Funding.Instance != null)
                {
                    if (income * days > 0.01) Funding.Instance.AddFunds(income * days, TransactionReasons.Progression);
                    if (upkeep * days > 0.01) Funding.Instance.AddFunds(-upkeep * days, TransactionReasons.StructureRepair);
                }
                int megafauna = Residents.Where(r => !r.InQuarantine).Select(r => r.Def).Where(d => d != null && (d.unique || d.size >= 6f)).Distinct().Count();
                double rep = visitorsEnabled ? 0.15 * SpeciesCount + 0.5 * megafauna : 0;
                if (Reputation.Instance != null && rep > 0) Reputation.Instance.AddReputation((float)(rep * days), TransactionReasons.Progression);
                incomeTotal += income * days; upkeepTotal += upkeep * days; ticketsTotal += income * days;
            }
            if (dayClock >= 1.0) DailyReport();
        }

        void DailyReport()
        {
            double perDay = dayVisitors / Math.Max(1.0, dayClock), inc = dayTickets / Math.Max(1.0, dayClock), up = dayUpkeep / Math.Max(1.0, dayClock);
            dayVisitors = dayTickets = dayUpkeep = 0; dayClock = 0;
            // one line a day, and not a flood of them under time warp
            bool scene = HighLogic.LoadedScene == GameScenes.SPACECENTER || HighLogic.LoadedSceneIsFlight;
            if (!scene || perDay < 1 || Time.realtimeSinceStartup - lastReportReal < 20.0 || TimeWarp.CurrentRate > 50f) return;
            lastReportReal = Time.realtimeSinceStartup;
            string msg = string.Format("Xenozoo: {0:N0} visitors yesterday", perDay);
            if (Career) msg += string.Format(" - tickets and kiosks +{0:N0}, upkeep -{1:N0} (net {2}{3:N0} funds)", inc, up, inc - up >= 0 ? "+" : "", inc - up);
            ScreenMessages.PostScreenMessage("<color=#C8E08A>" + msg + "</color>", 6f, ScreenMessageStyle.UPPER_LEFT);
        }

        void SaveAttendance(ConfigNode node)
        {
            node.AddValue("visitorsTotal", visitorsTotal); node.AddValue("ticketsTotal", ticketsTotal); node.AddValue("buzz", buzz);
            var nv = node.AddNode("NOVELTY");
            foreach (var kv in Novelty) nv.AddValue(kv.Key, kv.Value);
        }

        void LoadAttendance(ConfigNode node)
        {
            Novelty.Clear();
            node.TryGetValue("visitorsTotal", ref visitorsTotal); node.TryGetValue("ticketsTotal", ref ticketsTotal); node.TryGetValue("buzz", ref buzz);
            var nv = node.GetNode("NOVELTY");
            if (nv != null) foreach (ConfigNode.Value v in nv.values) { double ut; if (double.TryParse(v.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ut)) Novelty[v.name] = ut; }
        }
    }
}
