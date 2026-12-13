using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Soft dependency on BDArmory (checked against BDArmory 1.13.0, BrettRyland fork) so its weapons hurt
    /// creatures that have a HEALTH block. Uses Harmony (000_Harmony) through reflection only: Xenobiology
    /// has no compile-time reference to either, and without them this does nothing.
    ///
    /// How BDArmory sees creatures: hitboxes sit on layer 15, which BDArmory's bullet raycasts include
    /// (Parts|EVA|Wheels|Scenery). With no Part on the collider, BDArmory treats the hit as terrain: the
    /// bullet stops (or ricochets) and HE rounds detonate. We add:
    ///  - a prefix on PooledBullet.BulletHitAnalysis(BulletHit, float): if the collider is a creature
    ///    hitbox, apply kinetic damage (bullet energy, armour penetration), detonate HE, kill the bullet;
    ///  - a postfix on ExplosionFx.CreateExplosion(...) (bullets, rockets, missiles, bombs): blast damage
    ///    to every creature in range.
    /// If BDArmory renames these, the patch fails once with a log warning and creatures stay
    /// collision-damage-only.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class BDArmoryCompat : MonoBehaviour
    {
        public static bool Active { get; private set; }
        /// <summary>True when the sensor patches for creature target proxies (XenoBDATargets) are in place.</summary>
        public static bool TargetingActive { get; private set; }
        internal static Assembly BDA;

        static FieldInfo fVel, fMass, fCal, fDmg, fBDmg, fAP, fHE, fSrc, fRay, fPen, fRic, fDet;
        static PropertyInfo pHit;
        static MethodInfo mKill, mDetonate, mPenetration;

        void Start()
        {
            try { Patch(); }
            catch (Exception e) { XenoLog.Warn("BDArmory compatibility not enabled: " + e.Message); }
        }

        static Assembly Loaded(string name)
        {
            var la = AssemblyLoader.loadedAssemblies.FirstOrDefault(a => a.name == name);
            return la != null ? la.assembly : null;
        }

        static void Patch()
        {
            Assembly bda = Loaded("BDArmory");
            if (bda == null) return;                                         // no BDArmory: nothing to do
            Assembly harmonyAsm = Loaded("0Harmony") ?? AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "0Harmony");
            if (harmonyAsm == null) { XenoLog.Warn("BDArmory found but Harmony (000_Harmony) is not installed: BDArmory weapons will not hurt creatures."); return; }

            const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type tBullet = bda.GetType("BDArmory.Bullets.PooledBullet", true);
            Type tHit = bda.GetType("BDArmory.Bullets.BulletHit", true);
            Type tFx = bda.GetType("BDArmory.FX.ExplosionFx", true);
            Type tPU = bda.GetType("BDArmory.Utils.ProjectileUtils", true);

            fVel = Req(tBullet.GetField("currentVelocity", I)); fMass = Req(tBullet.GetField("bulletMass", I));
            fCal = Req(tBullet.GetField("caliber", I)); fDmg = Req(tBullet.GetField("dmgMult", I));
            fBDmg = Req(tBullet.GetField("bulletDmgMult", I)); fAP = Req(tBullet.GetField("apBulletMod", I));
            fHE = Req(tBullet.GetField("HEType", I)); fSrc = Req(tBullet.GetField("sourceVessel", I));
            fRay = Req(tBullet.GetField("bulletRay", I));
            fPen = Req(tBullet.GetField("hasPenetrated", I)); fRic = Req(tBullet.GetField("hasRicocheted", I)); fDet = Req(tBullet.GetField("hasDetonated", I));
            pHit = Req(tHit.GetProperty("hit", I));
            mKill = Req(tBullet.GetMethod("KillBullet", I, null, Type.EmptyTypes, null));
            mDetonate = Req(tBullet.GetMethod("ExplosiveDetonation", I, null, new[] { typeof(Part), typeof(RaycastHit), typeof(Ray), typeof(bool) }, null));
            mPenetration = tPU.GetMethod("CalculatePenetration", S, null, new[] { typeof(float), typeof(float), typeof(float), typeof(float) }, null);   // (caliber, projMass, impactVel, apMod); optional

            MethodInfo hitAnalysis = Req(tBullet.GetMethod("BulletHitAnalysis", I, null, new[] { tHit, typeof(float) }, null));
            MethodInfo createExplosion = Req(tFx.GetMethods(S).FirstOrDefault(m => m.Name == "CreateExplosion" &&
                m.GetParameters().Any(p => p.Name == "tntMassEquivalent") && m.GetParameters().Any(p => p.Name == "isfx")));

            Type tHarmony = harmonyAsm.GetType("HarmonyLib.Harmony", true);
            Type tHM = harmonyAsm.GetType("HarmonyLib.HarmonyMethod", true);
            object harmony = Activator.CreateInstance(tHarmony, "Xenobiology.BDArmoryCompat");
            MethodInfo patch = tHarmony.GetMethod("Patch", new[] { typeof(MethodBase), tHM, tHM, tHM, tHM });
            Func<string, object> hm = n => Activator.CreateInstance(tHM, typeof(BDArmoryCompat).GetMethod(n, S));
            patch.Invoke(harmony, new object[] { hitAnalysis, hm("BulletPrefix"), null, null, null });
            patch.Invoke(harmony, new object[] { createExplosion, null, hm("ExplosionPostfix"), null, null });
            Active = true;
            BDA = bda;
            XenoLog.Info("BDArmory compatibility enabled (" + bda.GetName().Version + "): bullets and explosions damage creatures with HEALTH.");
            PatchTargeting(bda, harmony, patch, hm);
        }

        /// <summary>
        /// Sensor patches for the stand-in target vessels (XenoBDATargets.cs). BDArmory reads radar cross-section from a
        /// render of the vessel, heat from part skin temperature and landed/flying from the vessel; a stand-in is an
        /// invisible one-part vessel, so these postfixes report the creature's values instead. Each one is optional:
        /// a missing method only costs that sensor.
        /// </summary>
        static void PatchTargeting(Assembly bda, object harmony, MethodInfo patch, Func<string, object> hm)
        {
            const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            int ok = 0, tried = 0;
            Action<Type, string, bool, string> post = (t, name, inst, mine) =>
            {
                tried++;
                try
                {
                    MethodInfo m = t == null ? null : t.GetMethods(inst ? I : S).FirstOrDefault(x => x.Name == name);
                    if (m == null) { XenoLog.Warn("BDArmory targeting: " + (t != null ? t.Name : "?") + "." + name + " not found; that sensor ignores creatures."); return; }
                    patch.Invoke(harmony, new object[] { m, null, hm(mine), null, null });
                    ok++;
                }
                catch (Exception e) { XenoLog.Warn("BDArmory targeting patch " + name + ": " + (e.InnerException ?? e).Message); }
            };
            Type tRadar = bda.GetType("BDArmory.Radar.RadarUtils"), tTM = bda.GetType("BDArmory.UI.BDATargetManager");
            Type tTI = bda.GetType("BDArmory.Targeting.TargetInfo");
            post(tRadar, "GetVesselRadarSignatureAtAspect", false, "RadarAspectPostfix");
            post(tRadar, "GetVesselRadarCrossSection", false, "RadarCrossSectionPostfix");
            post(tTM, "GetVesselHeatSignature", false, "HeatSignaturePostfix");
            post(tTM, "GetVesselHeatTarget", false, "HeatTargetPostfix");
            post(tTI, "get_isLandedOrSurfaceSplashed", true, "LandedPostfix");
            post(tTI, "get_isFlying", true, "FlyingPostfix");
            post(tTI, "get_isSplashed", true, "SplashedPostfix");
            post(tTI, "get_isUnderwater", true, "UnderwaterPostfix");
            // never let the game (or BDArmory's vessel switcher) make a stand-in the active vessel
            foreach (MethodInfo m in typeof(FlightGlobals).GetMethods(S).Where(x => (x.Name == "SetActiveVessel" || x.Name == "ForceSetActiveVessel") && x.ReturnType == typeof(bool)))
            {
                tried++;
                try { patch.Invoke(harmony, new object[] { m, hm("NoProxySwitchPrefix"), null, null, null }); ok++; }
                catch (Exception e) { XenoLog.Warn("BDArmory targeting: vessel-switch guard " + m.Name + ": " + (e.InnerException ?? e).Message); }
            }
            try
            {
                tTIVessel = tTI.GetProperty("Vessel", I);
                fRadarBase = tTI.GetField("radarBaseSignature", I); fRadarMod = tTI.GetField("radarModifiedSignature", I);
                fRadarRed = tTI.GetField("radarRCSReducedSignature", I); fRadarMatrix = tTI.GetField("radarSignatureMatrix", I);
                fRadarBaseNU = tTI.GetField("radarBaseSignatureNeedsUpdate", I); fRadarMatrixNU = tTI.GetField("radarSignatureMatrixNeedsUpdate", I);
                fLockbreak = tTI.GetField("radarLockbreakFactor", I);
            }
            catch (Exception e) { XenoLog.Warn("BDArmory targeting fields: " + e.Message); }
            TargetingActive = ok > 0;
            XenoLog.Info("BDArmory targeting: " + ok + "/" + tried + " sensor patches applied; creatures can be locked through stand-in target vessels.");
        }

        static PropertyInfo tTIVessel;
        static FieldInfo fRadarBase, fRadarMod, fRadarRed, fRadarMatrix, fRadarBaseNU, fRadarMatrixNU, fLockbreak;

        /// <summary>Write a stand-in's radar cross-section into its BDArmory TargetInfo (radarSignatureMatrix = null makes
        /// GetVesselRadarSignatureAtAspect fall back to the base signature).</summary>
        internal static void ApplyRCS(object ti, float rcs)
        {
            if (ti == null) return;
            try
            {
                if (fRadarMatrix != null) fRadarMatrix.SetValue(ti, null);
                if (fRadarMatrixNU != null) fRadarMatrixNU.SetValue(ti, false);
                if (fRadarBaseNU != null) fRadarBaseNU.SetValue(ti, false);
                if (fRadarBase != null) fRadarBase.SetValue(ti, rcs);
                if (fRadarMod != null) fRadarMod.SetValue(ti, rcs);
                if (fRadarRed != null) fRadarRed.SetValue(ti, rcs);
                if (fLockbreak != null) fLockbreak.SetValue(ti, 1f);
            }
            catch (Exception swallowedEx) { XenoLog.Swallowed("BDArmoryCompat:161", swallowedEx); }
        }

        static Vessel TIVessel(object ti)
        {
            var c = ti as Component;
            if (c == null) return null;
            Vessel v = tTIVessel != null ? tTIVessel.GetValue(ti, null) as Vessel : null;
            return v ?? c.GetComponent<Vessel>();
        }

        static bool NoProxySwitchPrefix(Vessel v, ref bool __result)
        {
            if (v != null && XenoBDATargets.IsProxy(v)) { __result = false; return false; }
            return true;
        }

        static void RadarAspectPostfix(object ti, ref float __result)
        {
            XenoBDATargets.Proxy p = XenoBDATargets.Find(TIVessel(ti));
            if (p != null) __result = p.rcs;
        }
        static void RadarCrossSectionPostfix(Vessel v, object __result)
        {
            XenoBDATargets.Proxy p = XenoBDATargets.Find(v);
            if (p != null) ApplyRCS(__result, p.rcs);
        }
        static void HeatSignaturePostfix(Vessel v, ref Tuple<float, Part> __result)
        {
            XenoBDATargets.Proxy p = XenoBDATargets.Find(v);
            if (p != null) __result = Tuple.Create(p.heat, v.rootPart);
        }
        static void HeatTargetPostfix(Vessel v, ref float __result)
        {
            XenoBDATargets.Proxy p = XenoBDATargets.Find(v);
            if (p != null) __result = p.heat;
        }
        static void LandedPostfix(Component __instance, ref bool __result) { var p = XenoBDATargets.Find(TIVessel(__instance)); if (p != null) __result = !p.Airborne || p.Splashed; }
        static void FlyingPostfix(Component __instance, ref bool __result) { var p = XenoBDATargets.Find(TIVessel(__instance)); if (p != null) __result = p.Airborne; }
        static void SplashedPostfix(Component __instance, ref bool __result) { var p = XenoBDATargets.Find(TIVessel(__instance)); if (p != null) __result = p.Splashed; }
        static void UnderwaterPostfix(Component __instance, ref bool __result) { var p = XenoBDATargets.Find(TIVessel(__instance)); if (p != null) __result = p.Underwater; }

        // ------------------------------------------------------------------ teams and GPS (reflection; no BDArmory reference)

        static PropertyInfo pWMTeam; static MethodInfo mSetTeamByName; static FieldInfo fTeamName, fGuard;
        static FieldInfo fGPSTargets; static ConstructorInfo cGPS; static FieldInfo fGPSName; static Type tGPSInfo;
        static bool gpsResolved;

        internal static object TeamOf(PartModule wm)
        {
            try
            {
                if (pWMTeam == null) pWMTeam = wm.GetType().GetProperty("Team", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return pWMTeam != null ? pWMTeam.GetValue(wm, null) : null;
            }
            catch { return null; }
        }

        /// <summary>Put a stand-in's weapon manager on team <paramref name="team"/> with guard mode off.</summary>
        internal static void EnsureTeam(PartModule wm, string team)
        {
            try
            {
                const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type t = wm.GetType();
                if (mSetTeamByName == null) mSetTeamByName = t.GetMethod("SetTeamByName", I, null, new[] { typeof(string) }, null);
                if (fGuard == null) fGuard = t.GetField("guardMode", I);
                object cur = TeamOf(wm);
                if (cur != null && fTeamName == null) fTeamName = cur.GetType().GetField("Name", I);
                string name = cur != null && fTeamName != null ? fTeamName.GetValue(cur) as string : null;
                if (name != team && mSetTeamByName != null) mSetTeamByName.Invoke(wm, new object[] { team });
                if (fGuard != null && (bool)fGuard.GetValue(wm)) fGuard.SetValue(wm, false);
            }
            catch (Exception e) { XenoLog.Dbg("BDArmory team: " + e.Message); }
        }

        internal static bool GpsAvailable
        {
            get
            {
                if (!gpsResolved && BDA != null)
                {
                    gpsResolved = true;
                    try
                    {
                        const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                        fGPSTargets = BDA.GetType("BDArmory.UI.BDATargetManager").GetField("GPSTargets", S);
                        tGPSInfo = BDA.GetType("BDArmory.Targeting.GPSTargetInfo");
                        cGPS = tGPSInfo.GetConstructor(new[] { typeof(Vector3d), typeof(string), typeof(Vessel) });
                        fGPSName = tGPSInfo.GetField("name", I);
                        if (fGPSTargets == null || cGPS == null || fGPSName == null) { fGPSTargets = null; XenoLog.Warn("BDArmory GPS targets: API not found; giants are not published as GPS targets."); }
                    }
                    catch (Exception e) { fGPSTargets = null; XenoLog.Warn("BDArmory GPS targets: " + e.Message); }
                }
                return fGPSTargets != null;
            }
        }

        /// <summary>Replace every GPS target whose name starts with <paramref name="prefix"/> by <paramref name="targets"/>
        /// (name, lat/lon/alt), in the lists of every team that has one plus <paramref name="teams"/>.</summary>
        internal static void SetGpsTargets(string prefix, List<KeyValuePair<string, Vector3d>> targets, List<object> teams)
        {
            if (!GpsAvailable) return;
            try
            {
                var dict = fGPSTargets.GetValue(null) as System.Collections.IDictionary;
                if (dict == null) return;
                if (teams != null && targets.Count > 0)
                    foreach (object t in teams)
                        if (t != null && !dict.Contains(t)) dict[t] = Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(tGPSInfo));
                foreach (object key in dict.Keys.Cast<object>().ToList())
                {
                    var list = dict[key] as System.Collections.IList;
                    if (list == null) continue;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        string n = fGPSName.GetValue(list[i]) as string;
                        if (n != null && n.StartsWith(prefix)) list.RemoveAt(i);
                    }
                    foreach (var kv in targets) list.Add(cGPS.Invoke(new object[] { kv.Value, kv.Key, null }));
                }
            }
            catch (Exception e) { XenoLog.Dbg("BDArmory GPS targets: " + e.Message); }
        }

        static T Req<T>(T member) where T : class
        {
            if (member == null) throw new MissingMemberException("BDArmory member not found (renamed in this BDArmory version?)");
            return member;
        }

        // ------------------------------------------------------------------ patches (names must match BDArmory's parameters)

        /// <summary>Prefix on PooledBullet.BulletHitAnalysis. false = skip BDArmory's own handling.</summary>
        static bool BulletPrefix(Component __instance, object bulletHit, ref bool __result)
        {
            try
            {
                if ((bool)fDet.GetValue(__instance) || (bool)fRic.GetValue(__instance) || !(bool)fPen.GetValue(__instance)) return true;
                RaycastHit hit = (RaycastHit)pHit.GetValue(bulletHit, null);
                if (hit.collider == null) return true;
                var hb = hit.collider.GetComponent<CreatureHitbox>();
                if (hb == null || hb.target == null || hb.target.Dead) return true;

                Vector3 vel = (Vector3)fVel.GetValue(__instance);
                float mass = (float)fMass.GetValue(__instance), cal = (float)fCal.GetValue(__instance);
                float dmgMult = (float)fDmg.GetValue(__instance), bDmg = (float)fBDmg.GetValue(__instance), ap = (float)fAP.GetValue(__instance);
                Vessel src = fSrc.GetValue(__instance) as Vessel;
                float v = vel.magnitude;
                float kj = 0.5f * mass * v * v / 1000f;
                float dmg = kj * Mathf.Max(0f, dmgMult) * Mathf.Max(0.01f, bDmg) * XenoCombat.BulletDamageScale;
                float armorMM = hb.target.ArmorMM;
                if (armorMM > 0f && mPenetration != null)
                {
                    float pen = (float)mPenetration.Invoke(null, new object[] { cal, mass, v, ap });
                    if (pen < armorMM) dmg *= 0.1f;                       // glances off the carapace
                }
                hb.target.TakeDamage(dmg, hit.point, src, true, "bullet " + cal.ToString("F0") + " mm");
                if (Convert.ToInt32(fHE.GetValue(__instance)) != 0)               // not a slug: HE / shaped -> BDArmory's own detonation (-> our explosion postfix)
                    mDetonate.Invoke(__instance, new object[] { null, hit, (Ray)fRay.GetValue(__instance), false });
                mKill.Invoke(__instance, null);
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                XenoLog.Warn("BDArmory bullet hook: " + e.Message);
                return true;
            }
        }

        /// <summary>Postfix on ExplosionFx.CreateExplosion: blast damage to creatures in range.</summary>
        static void ExplosionPostfix(Vector3 position, float tntMassEquivalent, string sourceVesselName, bool isfx)
        {
            try
            {
                if (isfx || tntMassEquivalent <= 0f) return;
                Vessel src = null;
                if (!string.IsNullOrEmpty(sourceVesselName))
                    foreach (var v in FlightGlobals.VesselsLoaded) if (v != null && v.vesselName == sourceVesselName) { src = v; break; }
                XenoCombat.ApplyBlast(position, tntMassEquivalent, src);
            }
            catch (Exception e) { XenoLog.Warn("BDArmory explosion hook: " + e.Message); }
        }
    }
}
