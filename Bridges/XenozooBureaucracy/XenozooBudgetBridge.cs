using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using Bureaucracy;
using HarmonyLib;
using UnityEngine;
using Xenobiology;

// Second half of XenozooBureaucracyBridge.dll (2026-12-08): the Xenozoo's running money goes through Bureaucracy's
// monthly budget instead of the funds balance.
//
// Without this the zoo changes funds itself on every tick (ZooScenario.Economy): + ticket and kiosk income
// (TransactionReasons.Progression) and - upkeep (StructureRepair). With Bureaucracy in a Career game:
//  - those two per-tick fund changes are dropped (reputation from the zoo is unchanged);
//  - INCOME: at each Bureaucracy budget the zoo's daily income at that moment x TimeBetweenBudgetsDays is added to the
//    Gross Budget (Utilities.GetGrossBudget), so it is split between the departments like the rest of the gross;
//  - UPKEEP: at the same budget the zoo's daily upkeep at that moment x TimeBetweenBudgetsDays is taken in one sum out
//    of the Construction department's allocation (Utilities.GetNetBudget("Construction"), which becomes
//    FacilityManager.ThisMonthsBudget, the money that pays construction projects over the month);
//  - if the Construction allocation is smaller than the zoo's monthly upkeep, nothing is taken and the zoo is not funded
//    that month: the allocation is never reduced below what Bureaucracy gave it, and never negative. The "Xenozoo"
//    BureaucracyFacility is then closed, Bureaucracy's own way of reporting a facility it could not fund: its Facilities
//    report says "Xenozoo is closed" instead of "All Facilities fully funded!", and Bureaucracy reopens every facility at
//    the next budget, where the zoo is funded again if the allocation covers it.
//  - while closed: no visitors (visitorsEnabled is off inside each Economy call), so no
//    ticket/kiosk income and no visitor reputation; the next budget adds no zoo income for the closed period; and every
//    resident's wellbeing falls 1 point (1%) a day (TargetWellbeing capped at current - 1 x days during Tick).
// Figures and statements: every figure is integrated, projections included (the Gross Budget
// carries the zoo's income, Construction has the upkeep taken off when it covers it). The zoo's income and upkeep are
// also stated at the bottom, after one blank line: of Bureaucracy's projection window, and of the Budget report a real
// budget makes (message-app Budget Report and the Budget section of the cycle report window).
// Daily rates are recomputed from the zoo's state at budget time (its own per-day fields are not saved and read 0 until
// its first tick after a scene load). Every day here is a home-world solar day, as in Bureaucracy: the
// zoo's per-calendar-day rates (KSPUtil day, which Kronometer may redefine) are converted to per solar day, and the
// month is Bureaucracy's TimeBetweenBudgetsDays.
//
// the UPKEEP no longer comes out of the Construction allocation. It is drawn from the Gross
// Budget, after the income has been added to it: gross = Bureaucracy's gross + zoo income, then - zoo upkeep if that
// covers it. If it does not, nothing is taken and the same rules as before apply (zoo not funded, facility closed, no
// visitors or income, wellbeing falling). So every department's allocation, a share of the gross less costs, carries
// the zoo; Construction is no longer singled out. Where the text above says "Construction allocation", read "Gross
// Budget with the zoo's income".
[KSPAddon(KSPAddon.Startup.Instantly, true)]
public class XenozooBudgetBridge : MonoBehaviour
{
    private const string Tag = "[XenozooBudgetBridge] ";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // The zoo's own strings, replaced by a transpiler with text that says where the money goes
    private const string WindowFormat = "Tickets {0:N0} + kiosks {1:N0} funds a visitor: +{2:N0}/day · Upkeep -{3:N0}/day · Net {4}{5:N0}/day";
    private const string DailyFormat = " - tickets and kiosks +{0:N0}, upkeep -{1:N0} (net {2}{3:N0} funds)";

    private static bool installed;
    private static readonly HashSet<string> Reported = new HashSet<string>();
    private static FieldInfo facilityIsClosed;

    // ZooScenario.Economy is running: its fund changes are dropped
    private static bool inEconomy;
    private static bool visitorsSuspended;    // visitorsEnabled switched off for this Economy call (zoo closed)

    // ZooScenario.Tick is running while the zoo is closed: wellbeing falls ClosedWellbeingPerDay points a day
    public const float ClosedWellbeingPerDay = 1f;
    private static bool closedTick;
    private static float closedTickDays;

    // One budget event (BudgetEvent.OnEventCompleted) in progress
    private static bool inBudget;
    private static bool decided;
    private static bool funded;
    private static double eventIncome;        // monthly, already in the gross budget
    private static double eventUpkeep;        // monthly
    private static double eventAllocation;    // gross budget with the zoo's income, before its upkeep, at the decision
    private static double eventDays;
    private static bool eventWasClosed;      // the zoo was closed for the period this budget closes


    private static bool computingBase;        // GetGrossBudget without the zoo

    // Per-frame cache of the daily rates (Attendance walks every resident)
    private static int ratesFrame = -1;
    private static double ratesIncome, ratesUpkeep;
    private static float projectionTime = -10f;
    private static double projectionAllocation;

    private void Awake()
    {
        if (installed)
        {
            return;
        }
        installed = true;
        try
        {
            facilityIsClosed = typeof(BureaucracyFacility).GetField("isClosed", Any);
            MethodInfo economy = typeof(ZooScenario).GetMethod("Economy", Any, null, new[] { typeof(float) }, null);
            MethodInfo dailyReport = typeof(ZooScenario).GetMethod("DailyReport", Any, null, Type.EmptyTypes, null);
            MethodInfo zooDraw = typeof(ZooUI).GetMethod("Draw", Any, null, new[] { typeof(int) }, null);
            MethodInfo addFunds = typeof(Funding).GetMethod("AddFunds", Any, null, new[] { typeof(double), typeof(TransactionReasons) }, null);
            MethodInfo gross = typeof(global::Bureaucracy.Utilities).GetMethod("GetGrossBudget", Any, null, new[] { typeof(bool) }, null);
            MethodInfo net = typeof(global::Bureaucracy.Utilities).GetMethod("GetNetBudget", Any, null, new[] { typeof(string) }, null);
            MethodInfo budgetCompleted = typeof(BudgetEvent).GetMethod("OnEventCompleted", Any, null, Type.EmptyTypes, null);
            MethodInfo postBudgetReport = typeof(global::Bureaucracy.Bureaucracy).GetMethod("GeneratePostBudgetReport", Any, null, new[] { typeof(double), typeof(double) }, null);
            MethodInfo budgetReport = typeof(BudgetReport).GetMethod("ReportBody", Any, null, Type.EmptyTypes, null);

            object[] needed = { facilityIsClosed, economy, addFunds, gross, net, budgetCompleted };
            for (int i = 0; i < needed.Length; i++)
            {
                if (needed[i] == null)
                {
                    Debug.LogWarning(Tag + "Xenobiology or Bureaucracy is not as expected (item " + i + " not found); the Xenozoo keeps paying and earning straight from funds.");
                    return;
                }
            }

            Harmony harmony = new Harmony("XenozooBudgetBridge");
            harmony.Patch(economy, new HarmonyMethod(Own(nameof(EconomyPrefix))), null, null, new HarmonyMethod(Own(nameof(EconomyFinalizer))));
            harmony.Patch(addFunds, new HarmonyMethod(Own(nameof(AddFundsPrefix))));
            harmony.Patch(gross, null, new HarmonyMethod(Own(nameof(GrossBudgetPostfix))));
            harmony.Patch(budgetCompleted, new HarmonyMethod(Own(nameof(BudgetPrefix))), null, null, new HarmonyMethod(Own(nameof(BudgetFinalizer))));
            if (postBudgetReport != null)
            {
                // Bureaucracy sends its reports to the message app here, before it sets the department budgets: decide first
                harmony.Patch(postBudgetReport, new HarmonyMethod(Own(nameof(PostBudgetReportPrefix))));
            }
            // Consequences of an unfunded month: wellbeing falls while the zoo is closed
            try
            {
                MethodInfo tick = typeof(ZooScenario).GetMethod("Tick", Any, null, new[] { typeof(float) }, null);
                MethodInfo target = typeof(ZooScenario).GetMethod("TargetWellbeing", Any, null, new[] { typeof(ZooResident), typeof(LifeformDef), typeof(bool) }, null);
                if (tick != null && target != null)
                {
                    harmony.Patch(tick, new HarmonyMethod(Own(nameof(TickPrefix))), null, null, new HarmonyMethod(Own(nameof(TickFinalizer))));
                    harmony.Patch(target, null, new HarmonyMethod(Own(nameof(TargetWellbeingPostfix))));
                }
                else
                {
                    Debug.LogWarning(Tag + "ZooScenario.Tick/TargetWellbeing not found: a closed zoo's residents keep their wellbeing.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "Could not install the closed zoo's wellbeing loss: " + e);
            }
            if (budgetReport != null)
            {
                harmony.Patch(budgetReport, null, new HarmonyMethod(Own(nameof(BudgetReportPostfix))));
            }
            else
            {
                Debug.LogWarning(Tag + "BudgetReport.ReportBody not found: no Xenozoo statement in the budget report.");
            }
            // Text only: a failure here must not take the money patches with it
            try
            {
                if (dailyReport != null)
                {
                    harmony.Patch(dailyReport, null, null, new HarmonyMethod(Own(nameof(DailyReportTranspiler))));
                }
                if (zooDraw != null)
                {
                    harmony.Patch(zooDraw, null, null, new HarmonyMethod(Own(nameof(WindowTranspiler))));
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "Could not change the zoo's money text (the budget handling is installed): " + e);
            }
            // Bureaucracy's projection window: the Xenozoo statement at the bottom, after "Net Budget"
            try
            {
                MethodInfo drawMainUi = typeof(UiController).GetMethod("DrawMainUi", Any, null, Type.EmptyTypes, null);
                uiPaddedLabel = typeof(UiController).GetMethod("PaddedLabel", Any, null, new[] { typeof(string), typeof(bool) }, null);
                if (drawMainUi != null && uiPaddedLabel != null)
                {
                    harmony.Patch(uiPaddedLabel, new HarmonyMethod(Own(nameof(PaddedLabelPrefix))));
                    harmony.Patch(drawMainUi, null, null, new HarmonyMethod(Own(nameof(MainUiTranspiler))));
                }
                else
                {
                    Debug.LogWarning(Tag + "Bureaucracy's budget window is not as expected; no Xenozoo row in its projection.");
                }
            }
            catch (Exception e)
            {
                Debug.LogError(Tag + "Could not add the Xenozoo row to Bureaucracy's budget window (the budget handling is installed): " + e);
            }
            Debug.Log(Tag + "Xenozoo income goes into Bureaucracy's gross budget and its upkeep comes out of that gross budget, once a budget period.");
        }
        catch (Exception e)
        {
            Debug.LogError(Tag + "Could not install: " + e);
        }
    }

    private static MethodInfo Own(string name)
    {
        return typeof(XenozooBudgetBridge).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
    }

    private static void ReportOnce(string where, Exception e)
    {
        if (Reported.Add(where))
        {
            Debug.LogError(Tag + where + " failed (further errors from it are not logged): " + e);
        }
    }

    private static string Funds(double amount)
    {
        string symbol = global::Bureaucracy.Utilities.Instance != null ? global::Bureaucracy.Utilities.Instance.FundsSymbol : "√";      // √, the Kerbal funds sign, as in the patched Bureaucracy
        return symbol + amount.ToString("N0", CultureInfo.CurrentCulture);
    }

    // Career with Bureaucracy running and the Xenozoo enabled and loaded
    private static bool Active()
    {
        return XenoSettings.XenozooEnabled
            && ZooScenario.Career
            && ZooScenario.Instance != null
            && ZooDefs.Facility != null
            && global::Bureaucracy.Bureaucracy.Instance != null
            && SettingsClass.Instance != null
            && global::Bureaucracy.Utilities.Instance != null
            && FacilityManager.Instance != null;
    }

    private static bool Bootstrap()
    {
        return global::Bureaucracy.Utilities.Instance.IsBootstrapBudgetCycle;
    }

    private static double MonthDays()
    {
        return Math.Max(0.0, SettingsClass.Instance.TimeBetweenBudgets);
    }

    // The zoo's income and upkeep per day right now, by the same rules as ZooScenario.Economy (Career)
    private static void DailyRates(out double income, out double upkeep)
    {
        if (ratesFrame == Time.frameCount)
        {
            income = ratesIncome;
            upkeep = ratesUpkeep;
            return;
        }
        ZooScenario zoo = ZooScenario.Instance;
        income = 0.0;
        // Closed (not funded at the last budget): no visitors, so no income for this budget period
        if (zoo.visitorsEnabled && !ZooClosed())
        {
            zoo.Fees(out double ticket, out double spend, out double _);
            income = zoo.Attendance() * (ticket + spend);
        }
        upkeep = 0.0;
        if (zoo.upkeepEnabled)
        {
            ZooLevelDef level = ZooDefs.Facility.Level(zoo.Level);
            upkeep = (level != null ? level.upkeepPerDay : 1000.0) + ZooDefs.Facility.upkeepPerResident * zoo.Residents.Count;
        }
        // The zoo's rates are per calendar day (KSPUtil day; Kronometer may redefine it); Bureaucracy counts home-world
        // solar days. Convert to per solar day so that rate x TimeBetweenBudgetsDays covers exactly one budget period.
        double solarPerZooDay = SolarDayInZooDays();
        income *= solarPerZooDay;
        upkeep *= solarPerZooDay;
        if (double.IsNaN(income) || income < 0.0)
        {
            income = 0.0;
        }
        if (double.IsNaN(upkeep) || upkeep < 0.0)
        {
            upkeep = 0.0;
        }
        ratesFrame = Time.frameCount;
        ratesIncome = income;
        ratesUpkeep = upkeep;
    }

    // Length of one home-world solar day (Bureaucracy's day) in zoo days (KSPUtil calendar days)
    private static double SolarDayInZooDays()
    {
        double zooDay = ZooScenario.DaySeconds;
        CelestialBody home = FlightGlobals.GetHomeBody();
        double solarDay = home != null ? home.solarDayLength : 0.0;
        if (!(zooDay > 0.0) || !(solarDay > 0.0) || double.IsInfinity(solarDay))
        {
            return 1.0;
        }
        return solarDay / zooDay;
    }

    private static void MonthlyRates(out double income, out double upkeep)
    {
        if (inBudget)
        {
            income = eventIncome;
            upkeep = eventUpkeep;
            return;
        }
        DailyRates(out double dailyIncome, out double dailyUpkeep);
        income = Math.Round(dailyIncome * MonthDays());
        upkeep = Math.Round(dailyUpkeep * MonthDays());
    }

    // The gross budget the upkeep is drawn from: Bureaucracy's own gross plus the zoo's income
    private static double BaseAllocation(double income)
    {
        computingBase = true;
        try
        {
            return global::Bureaucracy.Utilities.Instance.GetGrossBudget(false) + income;
        }
        finally
        {
            computingBase = false;
        }
    }

    private static void SetZooClosed(bool closed)
    {
        BureaucracyFacility facility = FacilityManager.Instance.GetFacilityByName(XenozooBureaucracyBridge.FacilityName);
        if (facility != null)
        {
            facilityIsClosed.SetValue(facility, closed);
        }
    }

    // ---- the zoo's per-tick money ----

    // The zoo was not funded at the last budget (Bureaucracy keeps the facility closed until the next one)
    public static bool ZooClosed()
    {
        if (!Active())
        {
            return false;
        }
        BureaucracyFacility facility = FacilityManager.Instance.GetFacilityByName(XenozooBureaucracyBridge.FacilityName);
        return facility != null && facility.IsClosed;
    }

    // A closed zoo has no visitors: visitorsEnabled is off for the length of this Economy call only, so attendance,
    // ticket and kiosk income and the visitors' reputation are all zero, and the player's own setting is untouched
    private static void EconomyPrefix(ZooScenario __instance)
    {
        visitorsSuspended = false;
        try
        {
            inEconomy = Active();
            if (inEconomy && __instance.visitorsEnabled && ZooClosed())
            {
                __instance.visitorsEnabled = false;
                visitorsSuspended = true;
            }
        }
        catch (Exception e)
        {
            inEconomy = false;
            ReportOnce("Checking for Bureaucracy before the zoo's economy tick", e);
        }
    }

    private static Exception EconomyFinalizer(ZooScenario __instance, Exception __exception)
    {
        if (visitorsSuspended)
        {
            __instance.visitorsEnabled = true;
            visitorsSuspended = false;
        }
        inEconomy = false;
        return __exception;
    }

    // A closed zoo's residents lose ClosedWellbeingPerDay wellbeing points a day. Tick moves each resident toward
    // TargetWellbeing by at most 12 a day, so the target is capped at (current - 1 x days): a steady decline when the
    // zoo's own conditions are good, and the zoo's own faster decline when they are worse. Feeding still adds its boost.
    private static void TickPrefix(float days)
    {
        closedTick = false;
        try
        {
            if (days > 0f && ZooClosed())
            {
                closedTick = true;
                // Tick counts zoo (calendar) days; the loss is per home-world solar day, like Bureaucracy's days
                closedTickDays = (float)(days / SolarDayInZooDays());
            }
        }
        catch (Exception e)
        {
            ReportOnce("Checking the zoo's funding before its tick", e);
        }
    }

    private static Exception TickFinalizer(Exception __exception)
    {
        closedTick = false;
        return __exception;
    }

    private static void TargetWellbeingPostfix(ZooResident r, ref float __result)
    {
        if (!closedTick || r == null)
        {
            return;
        }
        float capped = Mathf.Max(0f, r.wellbeing - ClosedWellbeingPerDay * closedTickDays);
        if (capped < __result)
        {
            __result = capped;
        }
    }

    private static bool AddFundsPrefix(TransactionReasons reason)
    {
        return !(inEconomy && (reason == TransactionReasons.Progression || reason == TransactionReasons.StructureRepair));
    }

    // ---- the budget ----

    private static void BudgetPrefix()
    {
        inBudget = false;
        decided = false;
        try
        {
            if (!Active() || Bootstrap())
            {
                return;
            }
            eventWasClosed = ZooClosed();          // before Bureaucracy reopens every facility
            DailyRates(out double dailyIncome, out double dailyUpkeep);
            eventDays = MonthDays();
            eventIncome = Math.Round(dailyIncome * eventDays);
            eventUpkeep = Math.Round(dailyUpkeep * eventDays);
            // funded or not is settled here, on the gross with the income in it; the facility is closed later (Decide),
            // after Bureaucracy has reopened every facility
            eventAllocation = BaseAllocation(eventIncome);
            funded = eventUpkeep <= 0.0 || eventAllocation >= eventUpkeep;
            inBudget = true;
        }
        catch (Exception e)
        {
            inBudget = false;
            ReportOnce("Reading the zoo's rates at the budget", e);
        }
    }

    private static Exception BudgetFinalizer(Exception __exception)
    {
        try
        {
            if (inBudget)
            {
                if (!decided && Active())
                {
                    Decide();
                }
                Debug.Log(Tag + "Budget (" + eventDays.ToString("0.##", CultureInfo.InvariantCulture) + " days): Xenozoo income +" + eventIncome.ToString("F0", CultureInfo.InvariantCulture)
                    + " added to the gross budget; upkeep " + eventUpkeep.ToString("F0", CultureInfo.InvariantCulture)
                    + (funded
                        ? " taken from that gross budget of " + eventAllocation.ToString("F0", CultureInfo.InvariantCulture) + "."
                        : " NOT funded: the gross budget of " + eventAllocation.ToString("F0", CultureInfo.InvariantCulture) + " does not cover it; the Xenozoo is closed this month."));
            }
        }
        catch (Exception e)
        {
            ReportOnce("Closing the zoo's budget", e);
        }
        inBudget = false;
        decided = false;
        ratesFrame = -1;           // the zoo may have been reopened or closed: recompute
        projectionTime = -10f;
        return __exception;
    }

    // Acts once per budget on what BudgetPrefix settled: an unfunded zoo is closed
    private static void Decide()
    {
        decided = true;
        if (!funded)
        {
            Unfund();
        }
    }

    private static void Unfund()
    {
        funded = false;
        SetZooClosed(true);
        ScreenMessages.PostScreenMessage("<color=#FFB060>[Bureaucracy]: The gross budget (" + Funds(eventAllocation) + ") cannot cover the Xenozoo's upkeep ("
            + Funds(eventUpkeep) + "). The Xenozoo is closed until the next budget: no visitors, no income, and its animals' wellbeing falls "
            + ClosedWellbeingPerDay.ToString("0.##", CultureInfo.InvariantCulture) + "% a day.</color>", 12f, ScreenMessageStyle.UPPER_CENTER);
    }

    private static void PostBudgetReportPrefix()
    {
        try
        {
            if (inBudget && !decided)
            {
                Decide();
            }
        }
        catch (Exception e)
        {
            ReportOnce("Deciding the zoo's funding", e);
        }
    }

    // Real budget and projections alike: the zoo's income is added, then its upkeep taken off if the sum covers it
    private static void GrossBudgetPostfix(ref double __result)
    {
        if (computingBase)
        {
            return;
        }
        try
        {
            if (!Active() || Bootstrap())
            {
                return;
            }
            MonthlyRates(out double income, out double upkeep);
            double gross = __result + income;
            // in a budget: as settled at its start; a projection: what the coming budget would do at today's figures
            bool covered = inBudget ? funded : upkeep <= 0.0 || gross >= upkeep;
            if (covered && upkeep > 0.0 && gross >= upkeep)
            {
                gross -= upkeep;        // never below zero
            }
            __result = gross;
        }
        catch (Exception e)
        {
            ReportOnce("Putting the zoo's income and upkeep in the gross budget", e);
        }
    }

    // ---- the zoo's own text ----

    public static string ZooWindowFormat()
    {
        try
        {
            if (!Active())
            {
                return WindowFormat;
            }
            MonthlyRates(out double income, out double upkeep);
            string window = WindowWithDailyFigures(income, upkeep);
            if (Bootstrap())
            {
                return window;
            }
            if (Time.realtimeSinceStartup - projectionTime > 1f || projectionTime > Time.realtimeSinceStartup)
            {
                projectionAllocation = BaseAllocation(income);
                projectionTime = Time.realtimeSinceStartup;
            }
            string extra = "\nBudget is settled every month: +" + Funds(income) + " into the gross budget, then upkeep -" + Funds(upkeep) + " out of it";
            if (upkeep > 0.0 && projectionAllocation < upkeep)
            {
                extra += " (gross budget " + Funds(projectionAllocation) + " is too small: the zoo would go unfunded)";
            }
            BureaucracyFacility facility = FacilityManager.Instance.GetFacilityByName(XenozooBureaucracyBridge.FacilityName);
            if (facility != null && facility.IsClosed)
            {
                extra += "\nCLOSED - not funded this budget period (the gross budget could not cover the upkeep): no visitors, no income,"
                    + " wellbeing falling " + ClosedWellbeingPerDay.ToString("0.##", CultureInfo.CurrentCulture) + "% a day. Reopens at the next budget if funded.";
            }
            // The result is a string.Format format: only the zoo's own placeholders may stay unescaped
            return window + extra.Replace("{", "{{").Replace("}", "}}");
        }
        catch (Exception e)
        {
            ReportOnce("The zoo window's money line", e);
            return WindowFormat;
        }
    }

    // The zoo's own per-day fields (placeholders 2-5) read 0 until its first tick after a load: show the month's income
    // and upkeep divided by the days in a month instead. Bureaucracy's month length is read live (MonthDays).
    private static string WindowWithDailyFigures(double income, double upkeep)
    {
        double days = MonthDays();
        if (days > 0.0)
        {
            income /= days;
            upkeep /= days;
        }
        else
        {
            DailyRates(out income, out upkeep);
        }
        double net = income - upkeep;
        CultureInfo c = CultureInfo.CurrentCulture;
        return WindowFormat.Replace("{2:N0}", income.ToString("N0", c)).Replace("{3:N0}", upkeep.ToString("N0", c))
            .Replace("{4}{5:N0}", (net >= 0.0 ? "+" : "") + net.ToString("N0", c));
    }

    public static string ZooDailyFormat()
    {
        try
        {
            if (Active())
            {
                return " - tickets and kiosks +{0:N0}, upkeep -{1:N0} (net {2}{3:N0} a day, settled at the next Bureaucracy budget)";
            }
        }
        catch (Exception e)
        {
            ReportOnce("The zoo's daily message", e);
        }
        return DailyFormat;
    }

    private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, string text, string method, string where)
    {
        MethodInfo call = typeof(XenozooBudgetBridge).GetMethod(method, BindingFlags.Static | BindingFlags.Public);
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldstr && instruction.operand as string == text)
            {
                // In place, so the instruction keeps its labels and exception blocks
                instruction.opcode = OpCodes.Call;
                instruction.operand = call;
                replaced++;
            }
            yield return instruction;
        }
        if (replaced != 1)
        {
            Debug.LogWarning(Tag + where + ": expected 1 copy of the zoo's text, found " + replaced + "; that text is unchanged.");
        }
    }

    // ---- The Xenozoo statement: bottom of the projection window and of the real Budget report ----

    // The two lines, for the coming budget at today's figures (projection) or for the budget being made (real)
    private static string[] ZooStatement()
    {
        double income, upkeep, allocation;
        bool covered, closedPeriod;
        if (inBudget)
        {
            if (!decided)
            {
                Decide();
            }
            income = eventIncome;
            upkeep = eventUpkeep;
            allocation = eventAllocation;
            covered = funded;
            closedPeriod = eventWasClosed;
        }
        else
        {
            MonthlyRates(out income, out upkeep);
            allocation = BaseAllocation(income);
            covered = upkeep <= 0.0 || allocation >= upkeep;
            closedPeriod = ZooClosed();
        }
        string incomeLine = closedPeriod
            ? "Xenozoo Income: " + Funds(0.0) + " (zoo closed: no visitors)"
            : "Xenozoo Income (in Gross Budget): " + Funds(income);
        string upkeepLine;
        if (covered)
        {
            upkeepLine = "Xenozoo Upkeep (from Gross Budget): " + Funds(upkeep);
        }
        else if (inBudget)
        {
            upkeepLine = "Xenozoo Upkeep: " + Funds(upkeep) + " NOT FUNDED - Gross Budget " + Funds(allocation) + " too small, zoo closed";
        }
        else
        {
            upkeepLine = "Xenozoo Upkeep: " + Funds(upkeep) + " NOT COVERED - Gross Budget " + Funds(allocation) + " too small, zoo would close";
        }
        return new[] { incomeLine, upkeepLine };
    }

    // BudgetReport.ReportBody (built only during a real budget: message-app Budget Report and the cycle report window)
    private static void BudgetReportPostfix(ref string __result)
    {
        try
        {
            if (!inBudget || !Active() || Bootstrap())
            {
                return;
            }
            string body = __result ?? "";
            if (body.Length > 0 && !body.EndsWith("\n"))
            {
                body += Environment.NewLine;
            }
            __result = body + Environment.NewLine + string.Join(Environment.NewLine, ZooStatement()) + Environment.NewLine;
        }
        catch (Exception e)
        {
            ReportOnce("The Xenozoo statement in the budget report", e);
        }
    }

    // Projection window (UiController.DrawMainUi): after its last row, "Net Budget", a blank line and the statement
    private const string NetBudgetRow = "Net Budget: ";
    private static MethodInfo uiPaddedLabel;
    private static UiController pendingWindow;    // the window that just made its Net Budget row

    private static void PaddedLabelPrefix(UiController __instance, string stringToPad)
    {
        if (stringToPad != null && stringToPad.StartsWith(NetBudgetRow, StringComparison.Ordinal))
        {
            pendingWindow = __instance;
        }
    }

    // Stands in for list2.Add(row) on the Net Budget row
    public static void AddRowWithZoo(List<DialogGUIBase> list, DialogGUIBase row)
    {
        list.Add(row);
        UiController window = pendingWindow;
        pendingWindow = null;
        if (window == null)
        {
            return;
        }
        try
        {
            if (!Active() || Bootstrap())
            {
                return;
            }
            list.Add(new DialogGUISpace(15f));      // one blank line, as Bureaucracy's report window draws one
            foreach (string line in ZooStatement())
            {
                DialogGUIBase[] label = (DialogGUIBase[])uiPaddedLabel.Invoke(window, new object[] { line, false });
                list.Add(new DialogGUIHorizontalLayout(label));
            }
        }
        catch (Exception e)
        {
            ReportOnce("The Xenozoo statement in Bureaucracy's budget window", e);
        }
    }

    // Swaps the List<DialogGUIBase>.Add right after the "Net Budget: " text for AddRowWithZoo (same stack: list, row)
    private static IEnumerable<CodeInstruction> MainUiTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo add = typeof(List<DialogGUIBase>).GetMethod("Add", new[] { typeof(DialogGUIBase) });
        MethodInfo replacement = typeof(XenozooBudgetBridge).GetMethod(nameof(AddRowWithZoo), BindingFlags.Static | BindingFlags.Public);
        bool seenText = false;
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldstr && instruction.operand as string == NetBudgetRow)
            {
                seenText = true;
            }
            else if (seenText && replaced == 0 && (instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call)
                && instruction.operand is MethodInfo called && called.Name == add.Name && called.DeclaringType == add.DeclaringType)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                replaced++;
            }
            yield return instruction;
        }
        if (replaced != 1)
        {
            Debug.LogWarning(Tag + "Bureaucracy's budget window: Net Budget row not found; no Xenozoo statement in its projection.");
        }
    }

    private static IEnumerable<CodeInstruction> WindowTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        return Replace(instructions, WindowFormat, nameof(ZooWindowFormat), "Zoo window");
    }

    private static IEnumerable<CodeInstruction> DailyReportTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        return Replace(instructions, DailyFormat, nameof(ZooDailyFormat), "Zoo daily message");
    }
}
