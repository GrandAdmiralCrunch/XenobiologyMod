// Makes appointed Xenozoo keepers "Assigned" in the crew roster, shown in the
// Astronaut Complex's Assigned tab as crew of a (fake) vessel named "Xenozoo".
//
// Originally Xenobiology keeps its keepers as a plain list of names (ZooScenario.Keepers) and leaves them Available, so they can
// be flown, sacked or picked by auto-crew. Here:
//   * Sync(): keepers that are Available become Assigned; dismissed keepers we assigned become Available again. Keepers on a
//     real mission (Assigned, in a real vessel) are left alone and taken back when recovered.
//   * Status(): what the mod's own checks see. A zoo-assigned keeper reads as Available to the mod, so service days,
//     experience and the "away on a mission" label behave exactly as before.
//
// SAFETY. Stock KerbalRoster.ValidateAssignments (run by Game.Updated on every save) marks an Assigned kerbal that no vessel
// holds as Missing, and with "Missing crew respawn" off Missing crew are dead. Two independent guards (Harmony patches,
// installed through SoftHarmony; without Harmony nothing here is active and keepers stay Available):
//   1. ValidatePrefix / ValidateFinalizer: keepers that are Assigned with no vessel are set to Available (field write, no
//      events) for the duration of the check and restored after it, even if it throws.
//   2. SavePostfix: a zoo-assigned keeper is always written to the save file as "Available". The save never contains an
//      Assigned kerbal without a vessel, so a game without this code (an older version of the mod, or the mod removed) just loads
//      them as Available kerbals. Sync(loading) re-assigns them silently after ZooScenario.OnLoad.
//
using System;
using System.Collections.Generic;
using System.Reflection;
using KSP.Localization;
using KSP.UI;
using KSP.UI.Screens;
using UnityEngine;

namespace Xenobiology
{
    public static class ZooRoster
    {
        public static string VesselName = "Xenozoo";
        public static string SeatName = "Zookeeper";
        public static string PartName = "KSC Xenozoo";

        private static readonly HashSet<string> held = new HashSet<string>();
        private static Game heldGame;
        private static bool hooked;
        private static FieldInfo statusField;      // ProtoCrewMember._rosterStatus
        private static MethodInfo addAssigned;     // AstronautComplex.AddItem_Assigned
        private static HashSet<string> crewedCache;

        // ---- setup ---------------------------------------------------------------------------------------------------

        public static void Init()
        {
            if (hooked) return;
            hooked = true;
            BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            statusField = typeof(ProtoCrewMember).GetField("_rosterStatus", all);
            if (statusField == null || statusField.FieldType != typeof(ProtoCrewMember.RosterStatus))
            {
                statusField = null;
                Debug.LogWarning("[Xenobiology] ZooRoster: ProtoCrewMember._rosterStatus not found; status flips will fire events");
            }
            // Harmony by reflection (no compile-time reference). Without it the guards below cannot be installed, so
            // keepers are never made Assigned: 'safe' stays false and the zoo keeps its keepers Available as before.
            object harmony = SoftHarmony.Create("Xenobiology.ZooRoster");
            if (harmony == null)
            {
                Debug.Log("[Xenobiology] ZooRoster: Harmony (000_Harmony) is not installed, Xenozoo keepers stay Available");
                return;
            }
            Type self = typeof(ZooRoster);

            // Safety patches first; if either cannot be installed, keepers are never made Assigned (see Sync).
            try
            {
                MethodInfo validate = typeof(KerbalRoster).GetMethod("ValidateAssignments", all);
                SoftHarmony.Patch(harmony, validate, self.GetMethod("ValidatePrefix", all), null, null, self.GetMethod("ValidateFinalizer", all));
                MethodInfo save = typeof(ProtoCrewMember).GetMethod("Save", all, null, new Type[] { typeof(ConfigNode) }, null);
                SoftHarmony.Patch(harmony, save, null, self.GetMethod("SavePostfix", all), null, null);
                safe = true;
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: could not install the roster guards, keepers stay Available: " + e);
                return;
            }

            try
            {
                addAssigned = typeof(AstronautComplex).GetMethod("AddItem_Assigned", all);
                if (addAssigned == null || addAssigned.GetParameters().Length != 6)
                {
                    addAssigned = null;
                    Debug.LogWarning("[Xenobiology] ZooRoster: AstronautComplex.AddItem_Assigned not found; keepers will not be listed");
                }
                else
                {
                    SoftHarmony.Patch(harmony, typeof(AstronautComplex).GetMethod("CreateAssignedList", all), null, self.GetMethod("AssignedListPostfix", all), null, null);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: Astronaut Complex hook failed: " + e);
            }

            // Bureaucracy (Career) rewrites every crew label in the Astronaut Complex with morale and wage.
            try
            {
                Type over = null;
                foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
                {
                    if (a == null || a.assembly == null || a.assembly.GetName().Name != "Bureaucracy") continue;
                    over = a.assembly.GetType("Bureaucracy.AstronautComplexOverride", false);
                    break;
                }
                MethodInfo gen = over == null ? null : over.GetMethod("GenerateAstronautString", all);
                if (gen != null && gen.ReturnType == typeof(string))
                    SoftHarmony.Patch(harmony, gen, null, self.GetMethod("BureaucracyLabelPostfix", all), null, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Xenobiology] ZooRoster: Bureaucracy label hook failed: " + e.Message);
            }
            Debug.Log("[Xenobiology] ZooRoster installed (Xenozoo keepers are Assigned to \"" + VesselName + "\")");
        }

        private static bool safe;

        // ---- keeper bookkeeping ---------------------------------------------------------------------------------------

        /// <summary>
        /// Brings the roster in line with the keeper list. full: also releases dismissed keepers and drops keepers that are
        /// now in a real vessel (ZooScenario.OnLoad / Changed). Otherwise only Available keepers are taken (ZooScenario tick).
        /// loading: called from OnLoad (or first call for a new Game); the Available -> Assigned restore is silent.
        /// </summary>
        public static void Sync(List<string> keepers, bool full, bool loading)
        {
            if (!safe || keepers == null) return;
            try
            {
                Game g = HighLogic.CurrentGame;
                if (g == null || g.CrewRoster == null) return;
                // A new Game object was read from a save, where keepers are always written as Available: restoring them is
                // not a status change (ZooScenario.OnLoad calls Changed() before our own OnLoad sync gets to run).
                if (g != heldGame)
                {
                    loading = true;
                    held.Clear();
                    heldGame = g;
                }
                crewedCache = null;
                KerbalRoster roster = g.CrewRoster;
                if (full && held.Count > 0)
                {
                    List<string> gone = new List<string>();
                    foreach (string name in held)
                        if (!keepers.Contains(name)) gone.Add(name);
                    for (int i = 0; i < gone.Count; i++)
                    {
                        held.Remove(gone[i]);
                        ProtoCrewMember c = roster[gone[i]];
                        if (c != null && c.rosterStatus == ProtoCrewMember.RosterStatus.Assigned && !InVessel(c, g))
                        {
                            c.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                            Debug.Log("[Xenobiology] ZooRoster: " + c.name + " left the Xenozoo, now Available");
                        }
                    }
                }
                for (int i = 0; i < keepers.Count; i++)
                {
                    ProtoCrewMember c = roster[keepers[i]];
                    if (c == null || c.type != ProtoCrewMember.KerbalType.Crew)
                    {
                        if (c == null) held.Remove(keepers[i]);
                        continue;
                    }
                    ProtoCrewMember.RosterStatus s = c.rosterStatus;
                    if (s == ProtoCrewMember.RosterStatus.Available)
                    {
                        if (loading && statusField != null) statusField.SetValue(c, ProtoCrewMember.RosterStatus.Assigned);
                        else c.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
                        held.Add(c.name);
                        if (!loading) Debug.Log("[Xenobiology] ZooRoster: " + c.name + " assigned to the Xenozoo");
                    }
                    else if (s == ProtoCrewMember.RosterStatus.Assigned)
                    {
                        if (!full) continue;
                        if (InVessel(c, g)) held.Remove(c.name);   // on a real mission: taken back when recovered
                        else held.Add(c.name);
                    }
                    else held.Remove(c.name);                        // dead or missing
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: sync failed: " + e);
            }
        }

        /// <summary>Roster status as the mod's own keeper checks should see it: a zoo-assigned keeper reads Available.</summary>
        public static ProtoCrewMember.RosterStatus Status(ProtoCrewMember c)
        {
            if (IsHeld(c)) return ProtoCrewMember.RosterStatus.Available;
            return c.rosterStatus;
        }

        private static bool IsHeld(ProtoCrewMember c)
        {
            return c != null && heldGame != null && heldGame == HighLogic.CurrentGame && c.rosterStatus == ProtoCrewMember.RosterStatus.Assigned
                && held.Contains(c.name);
        }

        private static bool InVessel(ProtoCrewMember c, Game g)
        {
            if (crewedCache == null) crewedCache = Crewed(g);
            return crewedCache.Contains(c.name);
        }

        // Names of every kerbal in a vessel: the game's saved flight state plus the live vessel list.
        private static HashSet<string> Crewed(Game g)
        {
            HashSet<string> names = new HashSet<string>();
            if (g != null && g.flightState != null && g.flightState.protoVessels != null)
            {
                List<ProtoVessel> pvs = g.flightState.protoVessels;
                for (int i = 0; i < pvs.Count; i++)
                {
                    if (pvs[i] == null) continue;
                    List<ProtoCrewMember> crew = pvs[i].GetVesselCrew();
                    for (int j = 0; j < crew.Count; j++) if (crew[j] != null) names.Add(crew[j].name);
                }
            }
            if (FlightGlobals.fetch != null && FlightGlobals.Vessels != null)
            {
                List<Vessel> vs = FlightGlobals.Vessels;
                for (int i = 0; i < vs.Count; i++)
                {
                    if (vs[i] == null) continue;
                    List<ProtoCrewMember> crew = vs[i].GetVesselCrew();
                    for (int j = 0; j < crew.Count; j++) if (crew[j] != null) names.Add(crew[j].name);
                }
            }
            return names;
        }

        // Keeper names from ZooScenario's saved data in a game (keepers known even where the module is not running).
        private static void SavedKeepers(Game g, HashSet<string> into)
        {
            if (g == null || g.scenarios == null) return;
            for (int i = 0; i < g.scenarios.Count; i++)
            {
                ProtoScenarioModule p = g.scenarios[i];
                if (p == null || p.moduleName != "ZooScenario") continue;
                ConfigNode n = p.GetData();
                if (n == null) continue;
                string[] values = n.GetValues("keeper");
                for (int j = 0; j < values.Length; j++) into.Add(values[j]);
            }
        }

        // ---- guard 1: ValidateAssignments ------------------------------------------------------------------------------

        private static void ValidatePrefix(KerbalRoster __instance, Game st, out List<ProtoCrewMember> __state)
        {
            __state = null;
            try
            {
                if (st == null || st.flightState == null) return;    // stock returns early too
                HashSet<string> keepers = new HashSet<string>(held);
                SavedKeepers(st, keepers);
                SavedKeepers(HighLogic.CurrentGame, keepers);
                if (keepers.Count == 0) return;
                HashSet<string> crewed = Crewed(st);
                foreach (string name in keepers)
                {
                    ProtoCrewMember c = __instance[name];
                    if (c == null || c.type != ProtoCrewMember.KerbalType.Crew || c.rosterStatus != ProtoCrewMember.RosterStatus.Assigned) continue;
                    if (crewed.Contains(name)) continue;
                    SetQuiet(c, ProtoCrewMember.RosterStatus.Available);
                    if (__state == null) __state = new List<ProtoCrewMember>();
                    __state.Add(c);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: ValidateAssignments guard failed: " + e);
            }
        }

        private static Exception ValidateFinalizer(List<ProtoCrewMember> __state, Exception __exception)
        {
            if (__state != null)
            {
                for (int i = 0; i < __state.Count; i++)
                {
                    ProtoCrewMember c = __state[i];
                    if (c != null && c.rosterStatus == ProtoCrewMember.RosterStatus.Available) SetQuiet(c, ProtoCrewMember.RosterStatus.Assigned);
                }
            }
            return __exception;
        }

        private static void SetQuiet(ProtoCrewMember c, ProtoCrewMember.RosterStatus s)
        {
            if (statusField != null) statusField.SetValue(c, s);
            else c.rosterStatus = s;
        }

        // ---- guard 2: the save file never holds a zoo-assigned keeper as Assigned --------------------------------------

        // Written Available: any Assigned crew kerbal that is a keeper (held now, or in ZooScenario's saved list) and that no
        // vessel holds. Does not rely on the in-memory bookkeeping alone.
        private static void SavePostfix(ProtoCrewMember __instance, ConfigNode node)
        {
            try
            {
                if (node == null || __instance == null || __instance.type != ProtoCrewMember.KerbalType.Crew
                    || __instance.rosterStatus != ProtoCrewMember.RosterStatus.Assigned) return;
                Game g = HighLogic.CurrentGame;
                bool keeper = IsHeld(__instance);
                if (!keeper)
                {
                    HashSet<string> names = new HashSet<string>();
                    SavedKeepers(g, names);
                    keeper = names.Contains(__instance.name);
                }
                if (!keeper || Crewed(g).Contains(__instance.name)) return;
                node.SetValue("state", ProtoCrewMember.RosterStatus.Available.ToString());
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: save guard failed: " + e);
            }
        }

        // ---- display ---------------------------------------------------------------------------------------------------

        private static void AssignedListPostfix(AstronautComplex __instance)
        {
            if (addAssigned == null || heldGame == null || heldGame != HighLogic.CurrentGame) return;
            try
            {
                KerbalRoster roster = heldGame.CrewRoster;
                List<string> names = new List<string>(held);
                names.Sort(StringComparer.Ordinal);
                string label = Localizer.Format("#autoLOC_445441", VesselName, SeatName, PartName);
                for (int i = 0; i < names.Count; i++)
                {
                    ProtoCrewMember c = roster[names[i]];
                    if (!IsHeld(c)) continue;
                    CrewListItem.KerbalTypes type = c.veteran ? CrewListItem.KerbalTypes.BADASS : CrewListItem.KerbalTypes.AVAILABLE;
                    addAssigned.Invoke(__instance, new object[] { c.name, c.courage, c.stupidity, type, label, c });
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Xenobiology] ZooRoster: Astronaut Complex listing failed: " + e);
            }
        }

        // Bureaucracy's label for a kerbal: "Morale: x% | Wage: y\n[Retires in ...]". For a keeper it gets the same first line
        // real assigned crew have ("<stock vessel line>\n<this text>"; no vessel is found for a keeper): "Vessel: Xenozoo\nMorale ...\nRetires ...".
        private static void BureaucracyLabelPostfix(string kerbalName, ref string __result)
        {
            try
            {
                if (heldGame == null || kerbalName == null) return;
                if (!IsHeld(heldGame.CrewRoster[kerbalName])) return;
                string line = Localizer.Format("#autoLOC_445441", VesselName, SeatName, PartName);
                int cut = line.IndexOf('\n');
                int literal = line.IndexOf("\\n", StringComparison.Ordinal);
                if (literal >= 0 && (cut < 0 || literal < cut)) cut = literal;
                if (cut >= 0) line = line.Substring(0, cut);
                __result = line.TrimEnd('\r', ' ') + "\n" + (__result ?? "");
            }
            catch (Exception)
            {
            }
        }
    }
}
