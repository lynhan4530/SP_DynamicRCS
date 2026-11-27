using System;
using System.IO;
using System.Reflection;
using AnchorChain;
using BepInEx.Bootstrap;
using SeaPower;
using UnityEngine;

namespace DynamicRcsMod
{
    /// <summary>
    /// Entry point invoked by Anchor Chain (<c>io.github.seapower_modders.anchorchain</c>,
    /// Workshop ID 3380210757) when the mod is installed via Steam Workshop or
    /// <c>StreamingAssets</c>. Kept separate from <see cref="DynamicRcsPlugin"/> so
    /// standalone <c>BepInEx/plugins</c> installations work even without Anchor Chain.
    /// </summary>
    [ACPlugin(DynamicRcsPlugin.PluginGuid, DynamicRcsPlugin.PluginName, DynamicRcsPlugin.PluginVersion)]
    public sealed class AnchorChainEntry : IAnchorChainMod
    {
        public void TriggerEntryPoint()
        {
            if (!IsEnabledInModMenu())
            {
                Debug.Log($"[{DynamicRcsPlugin.PluginName}] Disabled in the Sea Power Mod Manager — skipping load.");
                return;
            }

            Assembly self = typeof(DynamicRcsPlugin).Assembly;
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
                new AssemblyName(args.Name).Name == self.GetName().Name ? self : null;

            GameObject managerObject = Chainloader.ManagerObject;
            if (managerObject == null)
            {
                DynamicRcsPlugin.InitializeCore(BepInEx.Logging.Logger.CreateLogSource(DynamicRcsPlugin.PluginName));
                return;
            }

            if (DynamicRcsPlugin.IsLoaded
                || Chainloader.PluginInfos.ContainsKey(DynamicRcsPlugin.PluginGuid)
                || managerObject.GetComponent<DynamicRcsPlugin>() != null)
            {
                Debug.LogWarning(
                    $"[{DynamicRcsPlugin.PluginName}] Already loaded (remove duplicate copy in BepInEx/plugins if using Workshop); skipping duplicate load.");
                return;
            }

            managerObject.AddComponent<DynamicRcsPlugin>();
        }

        private static bool IsEnabledInModMenu()
        {
            try
            {
                FileManager fm = Singleton<FileManager>.Instance;
                var dirs = fm != null ? fm.Directories : null;
                if (dirs == null)
                    return true;

                string asmLocation = typeof(DynamicRcsPlugin).Assembly.Location;
                string asmDir = string.IsNullOrEmpty(asmLocation)
                    ? string.Empty
                    : Path.GetFullPath(Path.GetDirectoryName(asmLocation) ?? string.Empty)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                bool matchedAnyModDir = false;
                foreach (SearchDirectory item in dirs)
                {
                    DirectoryInfo di = item != null ? item.DirectoryInfo : null;
                    if (di == null)
                        continue;

                    string modRoot = Path.GetFullPath(di.FullName)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                    bool isThisDir = asmDir.Length > 0 &&
                        (asmDir.Equals(modRoot, StringComparison.OrdinalIgnoreCase)
                         || asmDir.StartsWith(modRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

                    if (isThisDir)
                    {
                        matchedAnyModDir = true;
                        if (item.IsChecked)
                            return true;
                    }
                }

                if (!matchedAnyModDir)
                    return true;

                string dllFileName = Path.GetFileName(asmLocation);
                if (!string.IsNullOrEmpty(dllFileName))
                {
                    foreach (SearchDirectory item in dirs)
                    {
                        if (item != null && item.IsChecked && item.DirectoryInfo != null && item.DirectoryInfo.Exists)
                        {
                            if (Directory.GetFiles(item.DirectoryInfo.FullName, dllFileName, SearchOption.AllDirectories).Length > 0)
                                return true;
                        }
                    }
                }

                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[{DynamicRcsPlugin.PluginName}] Could not inspect Mod Manager state ({ex.Message}); loading anyway.");
                return true;
            }
        }
    }
}
