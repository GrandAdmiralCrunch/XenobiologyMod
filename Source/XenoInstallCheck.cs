using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Xenobiology
{
    /// <summary>
    /// Checks at load that every model, silhouette and portrait the configs ask for is actually installed. A partial copy
    /// (an interrupted unzip, a sync tool that skipped files, a CKAN download cut short) otherwise shows up as creatures
    /// that look wrong or never appear, with nothing in the log that says why (GitHub #1).
    ///
    /// Missing files are listed in KSP.log, grouped by the mod folder they belong to, and the player gets one dialog
    /// per game launch telling them which folder to reinstall.
    /// </summary>
    public static class XenoInstallCheck
    {
        public static readonly List<string> Missing = new List<string>();

        /// <summary>Called at the end of XenoDatabase.Load(), once every definition is parsed.</summary>
        public static void Run()
        {
            if (OldLayout()) return;
            PacksTooNew();
            if (XenoDatabase.Biospheres.Count == 0)
                XenoLog.Info("No life packs installed (XenobiologyKerbin, XenobiologyKerbol or a planet pack): nothing will spawn");
            Missing.Clear();
            var seen = new HashSet<string>();
            int checkedCount = 0;

            Action<string> model = path =>
            {
                if (string.IsNullOrEmpty(path) || !seen.Add("mu:" + path)) return;
                checkedCount++;
                if (!GameDatabase.Instance.ExistsModel(path)) Missing.Add(path + ".mu");
            };
            Action<string> image = url =>
            {
                if (string.IsNullOrEmpty(url) || !seen.Add("img:" + url)) return;
                checkedCount++;
                if (!ImageInstalled(url)) Missing.Add(url + ".png");
            };

            foreach (var l in XenoDatabase.Lifeforms.Values)
            {
                foreach (var v in l.variants) model(v.path);
                image(l.silhouette); image(l.portrait);
            }
            foreach (var f in XenoDatabase.Fossils.Values)
            {
                if (f.model != null) model(f.model.path);
                image(f.silhouette); image(f.portrait);
            }
            foreach (var d in XenoDatabase.Lairs.Values) model(d.model);
            Action<string> sound = path =>
            {
                if (string.IsNullOrEmpty(path) || !seen.Add("snd:" + path)) return;
                checkedCount++;
                if (!XenoSounds.Exists(path)) Missing.Add(path + ".wav");
            };
            foreach (var l in XenoDatabase.Lifeforms.Values)
            {
                var s = l.sounds;
                if (s == null) continue;
                foreach (var path in new[] { s.idle, s.alert, s.attack, s.flee, s.flyby, s.dig, s.roar, s.throwSound, s.impact, s.footstep }) sound(path);
            }
            foreach (var f in XenoDatabase.Features.Values) sound(f.sound);

            if (Missing.Count == 0)
            {
                XenoLog.Info("Install check: all " + checkedCount + " models, field guide images and sounds found");
                return;
            }

            var byFolder = Missing.GroupBy(TopFolder).OrderByDescending(g => g.Count()).ToList();
            XenoLog.Error(string.Format("Install check: {0} of {1} files are missing. Reinstall {2}. Missing:\n  {3}",
                Missing.Count, checkedCount, string.Join(", ", byFolder.Select(g => "GameData/" + g.Key).ToArray()),
                string.Join("\n  ", Missing.ToArray())));
            ShowDialog(byFolder.Select(g => g.Key).ToList());
        }

        /// <summary>
        /// Up to 0.2.x the stock creatures shipped inside GameData/Xenobiology. Installing the split packs over that
        /// folder leaves the old copies behind and every species loads twice, so ask for a clean install.
        /// </summary>
        static bool OldLayout()
        {
            string old = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/Xenobiology/Lifeforms/Stock");
            if (!Directory.Exists(old)) return false;
            XenoLog.Error("Install check: GameData/Xenobiology/Lifeforms/Stock is left over from Xenobiology 0.2. Delete GameData/Xenobiology and reinstall.");
            string msg = "Files from an older Xenobiology are still in GameData/Xenobiology, so creatures will load twice.\n\n" +
                "Delete the GameData/Xenobiology folder, then install Xenobiology again together with the packs you want " +
                "(XenobiologyKerbin, XenobiologyKerbol, planet packs).\n\nYour discoveries are kept in your saves.";
            try
            {
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "XenoInstallCheck",
                    "Xenobiology: old files left over", msg, "OK", false, HighLogic.UISkin);
            }
            catch (Exception e) { XenoLog.Swallowed("XenoInstallCheck.OldLayout", e); }
            return true;
        }

        /// <summary>A pack written for a newer config format than this Core: ask for a Core update rather than let it half-load.</summary>
        static void PacksTooNew()
        {
            var tooNew = XenoDatabase.Packs.Values.Where(p => p.format > XenoDatabase.FormatVersion).ToList();
            foreach (var p in XenoDatabase.Packs.Values)
                XenoLog.Info("Pack: " + p.displayName + (string.IsNullOrEmpty(p.version) ? "" : " " + p.version) + " (format " + p.format + ")");
            if (tooNew.Count == 0) return;
            string list = string.Join("\n", tooNew.Select(p => "  • " + p.displayName + " (format " + p.format + ")").ToArray());
            XenoLog.Error("Install check: packs need a newer Xenobiology (this one reads format " + XenoDatabase.FormatVersion + "): " + string.Join(", ", tooNew.Select(p => p.name).ToArray()));
            try
            {
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "XenoPackFormat",
                    "Xenobiology: update needed",
                    "These packs were made for a newer version of Xenobiology, and may not work:\n\n" + list +
                    "\n\nUpdate Xenobiology (Core) to the latest release.", "OK", false, HighLogic.UISkin);
            }
            catch (Exception e) { XenoLog.Swallowed("XenoInstallCheck.PacksTooNew", e); }
        }

        /// <summary>Same lookup as XenoTextures.Get, without loading the image: GameDatabase first, then PluginData.</summary>
        static bool ImageInstalled(string url)
        {
            if (GameDatabase.Instance.ExistsTexture(url)) return true;
            string rel = url.Replace("/Textures/Silhouettes/", "/PluginData/Silhouettes/").Replace("/Textures/Portraits/", "/PluginData/Portraits/");
            return File.Exists(Path.Combine(KSPUtil.ApplicationRootPath, "GameData/" + rel + ".png"));
        }

        static string TopFolder(string path)
        {
            int i = path.IndexOf('/');
            return i > 0 ? path.Substring(0, i) : path;
        }

        static void ShowDialog(List<string> folders)
        {
            string list = string.Join("\n", folders.Select(f => "  • GameData/" + f).ToArray());
            string msg = string.Format(
                "{0} file(s) that Xenobiology needs are missing, so some creatures, fossils or lairs will look wrong or not appear.\n\n" +
                "This usually means the download or unzip was cut short. Delete these folders and install them again:\n\n{1}\n\n" +
                "Your discoveries are kept in your saves. KSP.log lists every missing file (search for \"Install check\").",
                Missing.Count, list);
            try
            {
                PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), "XenoInstallCheck",
                    "Xenobiology: incomplete install", msg, "OK", false, HighLogic.UISkin);
            }
            catch (Exception e) { XenoLog.Swallowed("XenoInstallCheck.ShowDialog", e); }
        }
    }
}
