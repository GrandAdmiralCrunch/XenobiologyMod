// Persists the Xenozoo window's "Live feeding" toggle.
//
// The toggle was a private ZooUI field (default true) that nothing saved, so it was back on after every scene change or
// reload. Now the value lives in this static, is loaded from ZooScenario's node ("liveFeeding = True/False"; a save
// without the key gets the default, true) and saved with it.
using UnityEngine;

namespace Xenobiology
{
    public static class ZooFeeding
    {
        public static bool Live = true;

        public static void Set(bool value)
        {
            if (value != Live) Debug.Log("[Xenobiology] ZooFeeding: live feeding " + (value ? "on" : "off"));
            Live = value;
        }

        public static void Load(ConfigNode node)
        {
            bool v = true;
            string s = node == null ? null : node.GetValue("liveFeeding");
            if (s != null && !bool.TryParse(s, out v)) v = true;
            Live = v;
        }

        public static void Save(ConfigNode node)
        {
            if (node == null) return;
            node.SetValue("liveFeeding", Live ? "True" : "False", true);
        }
    }
}
