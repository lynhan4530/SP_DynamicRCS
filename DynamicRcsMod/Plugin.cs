using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DynamicRcsMod.Bridges;
using DynamicRcsMod.Core;
using DynamicRcsMod.UI;
using HarmonyLib;

namespace DynamicRcsMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class DynamicRcsPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.dynamicrcs.seapower";
        public const string PluginName = "Sea Power Dynamic RCS";
        public const string PluginVersion = "0.1.6";

        internal static ManualLogSource Log;

        internal static bool IsLoaded { get; private set; }

        internal static readonly List<string> PatchErrors = new List<string>();

        private void Awake()
        {
            InitializeCore(Logger, Config);
        }

        internal static void InitializeCore(ManualLogSource logger, ConfigFile config = null)
        {
            if (IsLoaded)
            {
                logger?.LogWarning($"{PluginName} already initialized — skipping duplicate load.");
                return;
            }

            IsLoaded = true;
            Log = logger ?? BepInEx.Logging.Logger.CreateLogSource(PluginName);
            PatchErrors.Clear();

            DynamicRcsConfig.Initialize(config);

            string asmDir = Path.GetDirectoryName(typeof(DynamicRcsPlugin).Assembly.Location);
            RcsTables.Initialize(asmDir);

            var harmony = new Harmony(PluginGuid);
            Type[] types = AccessTools.GetTypesFromAssembly(typeof(DynamicRcsPlugin).Assembly);
            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null || !type.IsDefined(typeof(HarmonyPatch), inherit: true))
                    continue;

                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                }
                catch (Exception ex)
                {
                    PatchErrors.Add($"{type.Name}: {ex.Message}");
                    Log.LogError($"[DynamicRCS] Harmony patch failed for {type.FullName}: {ex}");
                }
            }

            try
            {
                EgBridge.Initialize(harmony);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[DynamicRCS] EgBridge.Initialize failed: {ex}");
            }

            DynamicRcsOverlay.EnsureHostExists();

            Log.LogInfo($"{PluginName} {PluginVersion} loaded — Dynamic RCS active.");
        }
    }
}
