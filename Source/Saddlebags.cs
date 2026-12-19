using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Pack-beast saddlebags. A creature whose MOUNT has `bags = N` carries panniers a kerbal can load: N kinds of goods,
    /// up to `bagStack` of each. Creatures are not parts and cannot hold a KSP inventory, so the bags are kept per
    /// kerbal in the trade state ("bags:&lt;kerbal&gt;:&lt;part&gt;" = count): your pack beast's panniers are yours, whichever
    /// velanth you load them onto. Open them while riding (button on the riding HUD) or standing beside a beast
    /// ("Open saddlebags" on the kerbal). Only trade goods (XENO_GOOD parts) go in: they carry no resources or state.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Saddlebags : MonoBehaviour
    {
        public static Saddlebags Instance;
        Vessel kerbal; CreatureController beast;
        Rect win = new Rect(700, 120, 470, 480);
        Vector2 sc1, sc2;
        string note = "";
        static GUIStyle rich, small, btn;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public static CreatureController BagBeastNear(Vessel k, float range = 5f)
        {
            if (MountController.IsRiding(k) && MountController.Instance.Mount != null && MountController.Instance.Mount.def.mount.bags > 0) return MountController.Instance.Mount;
            var sp = XenoSpawner.Instance; if (sp == null || k == null) return null;
            Vector3d me = k.GetWorldPos3D(); CreatureController best = null; double bd = range;
            foreach (var c in sp.Creatures)
            {
                if (c == null || c.def.mount == null || c.def.mount.bags <= 0) continue;
                double d = (c.WorldPos - me).magnitude - c.def.size * 0.25;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        public void Open(Vessel k, CreatureController c) { kerbal = k; beast = c; note = ""; }
        public bool IsOpen { get { return kerbal != null; } }

        static string Who(Vessel k) { var cr = k.GetVesselCrew(); return cr.Count > 0 ? cr[0].name : k.vesselName; }
        static string Key(Vessel k, string part) { return "bags:" + Who(k) + ":" + part; }

        public static Dictionary<string, int> Contents(Vessel k)
        {
            var d = new Dictionary<string, int>();
            var st = XenoTradeState.Instance; if (st == null || k == null) return d;
            string pre = "bags:" + Who(k) + ":";
            foreach (var kv in st.Num) if (kv.Key.StartsWith(pre) && kv.Value > 0.5) d[kv.Key.Substring(pre.Length)] = (int)Math.Round(kv.Value);
            return d;
        }

        void Update()
        {
            if (kerbal == null) return;
            if (kerbal != FlightGlobals.ActiveVessel || beast == null || (!MountController.IsRiding(kerbal) && (beast.WorldPos - kerbal.GetWorldPos3D()).magnitude > 8)) { kerbal = null; beast = null; }
        }

        float uiScaleApplied;

        void OnGUI()
        {
            if (UiScale.Sync(ref uiScaleApplied, ref win)) rich = null;      // the game's UI scale changed: rebuild the styles
            if (kerbal == null || !HighLogic.LoadedSceneIsFlight) return;
            GUI.skin = UiScale.Skin;
            win = GUILayout.Window(GetInstanceID(), win, Draw, beast.def.displayName + "'s saddlebags", GUILayout.Width(UiScale.Px(470)));
        }

        void Draw(int id)
        {
            if (rich == null)
            {
                rich = new GUIStyle(UiScale.Skin.label) { richText = true, wordWrap = true, fontSize = UiScale.Font(13) };
                small = new GUIStyle(rich) { fontSize = UiScale.Font(11) };
                btn = new GUIStyle(UiScale.Skin.button) { fontSize = UiScale.Font(12), fontStyle = FontStyle.Bold };
            }
            var m = beast.def.mount; var st = XenoTradeState.Instance; var inv = KerbalInv(kerbal);
            var bags = Contents(kerbal);
            GUILayout.Label(string.Format("<b>Panniers</b>: {0} of {1} kinds, up to {2} of each", bags.Count, m.bags, m.bagStack), rich);
            if (!string.IsNullOrEmpty(note)) GUILayout.Label("<i>" + note + "</i>", small);
            sc1 = GUILayout.BeginScrollView(sc1, GUILayout.Height(UiScale.Px(170)));
            if (bags.Count == 0) GUILayout.Label("<color=#A0A0A0>Empty. The beast looks relieved.</color>", small);
            foreach (var kv in bags.OrderBy(x => x.Key))
            {
                GUILayout.BeginHorizontal(UiScale.Skin.box);
                GUILayout.Label(string.Format("<b>{0}</b>  x{1}", Name(kv.Key), kv.Value), rich, GUILayout.Width(UiScale.Px(250)));
                if (GUILayout.Button("Take 1", btn)) Take(inv, kv.Key, 1);
                if (GUILayout.Button("Take all", btn)) Take(inv, kv.Key, kv.Value);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.Label("<b>" + Who(kerbal) + "'s pack</b> (trade goods only)", rich);
            sc2 = GUILayout.BeginScrollView(sc2, GUILayout.Height(UiScale.Px(170)));
            var carried = new Dictionary<string, int>();
            foreach (var sp in XenoTrade.Slots(inv)) if (XenoTrade.Good(sp.partName) != null) { int q; carried.TryGetValue(sp.partName, out q); carried[sp.partName] = q + Math.Max(1, sp.quantity); }
            if (carried.Count == 0) GUILayout.Label("<color=#A0A0A0>Nothing to stow: coins and goods only.</color>", small);
            foreach (var kv in carried.OrderBy(x => x.Key))
            {
                int inBag; bags.TryGetValue(kv.Key, out inBag);
                bool room = (inBag > 0 || bags.Count < m.bags) && inBag < m.bagStack;
                GUILayout.BeginHorizontal(UiScale.Skin.box);
                GUILayout.Label(string.Format("<b>{0}</b>  x{1}", Name(kv.Key), kv.Value), rich, GUILayout.Width(UiScale.Px(250)));
                GUI.enabled = room;
                if (GUILayout.Button("Stow 1", btn)) Stow(inv, kv.Key, 1, inBag);
                if (GUILayout.Button("Stow all", btn)) Stow(inv, kv.Key, Math.Min(kv.Value, m.bagStack - inBag), inBag);
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close", btn)) kerbal = null;
            GUI.DragWindow();
        }

        static ModuleInventoryPart KerbalInv(Vessel k) { return k != null && k.rootPart != null ? XenoTrade.Inventory(k.rootPart) : null; }
        static string Name(string part) { var g = XenoTrade.Good(part); return g != null ? g.displayName : part; }

        void Stow(ModuleInventoryPart inv, string part, int n, int inBag)
        {
            var st = XenoTradeState.Instance; if (st == null || n <= 0) return;
            if (!XenoTrade.Remove(inv, part, n)) { note = "It won't come out of your pack."; return; }
            st.Set(Key(kerbal, part), inBag + n);
            note = string.Format("You lash {0} x {1} into the panniers.", n, Name(part));
        }

        void Take(ModuleInventoryPart inv, string part, int n)
        {
            var st = XenoTradeState.Instance; if (st == null || n <= 0) return;
            int got = XenoTrade.Add(inv, part, n);
            if (got <= 0) { note = "Your pack is full."; return; }
            st.Set(Key(kerbal, part), Math.Max(0, st.Get(Key(kerbal, part)) - got));
            if (st.Get(Key(kerbal, part)) <= 0.5) st.Num.Remove(Key(kerbal, part));
            note = string.Format("You take {0} x {1} from the panniers.{2}", got, Name(part), got < n ? " (Your pack could not hold the rest.)" : "");
        }
    }
}
