// With Kerbalism installed, the XenoKerbalismPower part module (the optional XenoKerbalism plugin, Bridges\XenoKerbalism)
// reports the continuous power draw of the
// Xenobiology modules to Kerbalism (planner, loaded and unloaded vessels). Kerbalism then takes the ElectricCharge itself,
// so the module must not also take it with Part.RequestResource. The four continuous draws go through this
// gate:
//   ModuleXenoContainment.FixedUpdate  PartUtil.DrawEC(part, ecPerSpecimen * alive, dt)
//   ModuleXenoHydrophone.Update        PartUtil.DrawEC(part, ecPerSecond, scanInterval)
//   ModuleXenoTracker.Update           PartUtil.DrawEC(part, ecPerSecond, 0.5)
//   ModuleXenoAnalysis.FixedUpdate     part.RequestResource("ElectricCharge", ecPerSecond * dt)
// While Kerbalism has reported on the owning module within the last second, the gate takes nothing and answers with the
// power state Kerbalism saw; otherwise (no Kerbalism, debris or another vessel Kerbalism does not simulate, the first
// frames after a scene load) it draws exactly like the original code. One-off draws (cryo freezing, net and dart shots,
// grapple loads) are not gated: Kerbalism already accounts for them as ordinary consumption.
using System.Collections.Generic;
using UnityEngine;

namespace Xenobiology
{
    public static class KerbalismPowerGate
    {
        // Seconds (Time.time) a report stays valid. Kerbalism reports every physics frame on a loaded vessel.
        public static float Window = 1f;

        private static readonly Dictionary<PartModule, float> reported = new Dictionary<PartModule, float>();
        private static readonly Dictionary<PartModule, bool> powerOk = new Dictionary<PartModule, bool>();
        private static readonly List<PartModule> dead = new List<PartModule>();
        private static float lastPrune;

        // Called by XenoKerbalismPower from Kerbalism's ResourceUpdate: Kerbalism is taking this module's ElectricCharge,
        // and 'powered' says whether the vessel had any left.
        public static void Report(PartModule owner, bool powered)
        {
            if (owner == null) return;
            float now = Time.time;
            reported[owner] = now;
            powerOk[owner] = powered;
            if (now - lastPrune > 30f || now < lastPrune) Prune(now);
        }

        public static bool Managed(PartModule owner)
        {
            if (owner == null) return false;
            float t;
            if (!reported.TryGetValue(owner, out t)) return false;
            float age = Time.time - t;
            return age >= 0f && age <= Window;
        }

        // Replaces PartUtil.DrawEC(Part, double, double); the calling module is the last argument.
        public static bool DrawEC(Part p, double perSecond, double dt, PartModule owner)
        {
            if (perSecond <= 0.0) return true;
            if (Managed(owner)) return Powered(owner);
            double want = perSecond * dt;
            double got = p.RequestResource("ElectricCharge", want);
            return got >= want * 0.95;
        }

        // Replaces Part.RequestResource(string, double) in ModuleXenoAnalysis.FixedUpdate.
        public static double RequestResource(Part p, string resourceName, double amount, PartModule owner)
        {
            if (resourceName == "ElectricCharge" && Managed(owner)) return Powered(owner) ? amount : 0.0;
            return p.RequestResource(resourceName, amount);
        }

        private static bool Powered(PartModule owner)
        {
            bool ok;
            return !powerOk.TryGetValue(owner, out ok) || ok;
        }

        private static void Prune(float now)
        {
            lastPrune = now;
            dead.Clear();
            foreach (KeyValuePair<PartModule, float> kv in reported)
                if (kv.Key == null || now - kv.Value > 60f) dead.Add(kv.Key);
            for (int i = 0; i < dead.Count; i++)
            {
                reported.Remove(dead[i]);
                powerOk.Remove(dead[i]);
            }
            dead.Clear();
        }
    }
}
