using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace ScopeLensEffects
{
    [BepInPlugin(Guid, Name, Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.runrunromeo.scopeglassplay";
        public const string Name = "Scope Glassplay";
        public const string Version = "1.0.0";
        internal const string DevGuid = "scopeglassplay.dev.spt416";

        internal static ManualLogSource Log;
        private Harmony harmony;

        internal static bool On => Settings.Enabled.Value && !DevBuildOn();

        private static ConfigEntry<bool> devEnabled;
        private static bool devLooked, notedStandAside;

        private static bool DevBuildOn()
        {
            if (!devLooked)
            {
                devLooked = true;
                try
                {
                    if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(DevGuid, out PluginInfo info) && info.Instance != null)
                        info.Instance.Config.TryGetEntry("1. General", "Enabled", out devEnabled);
                }
                catch (Exception) { devEnabled = null; }
            }
            bool on = devEnabled != null && devEnabled.Value;
            if (on && !notedStandAside)
            {
                notedStandAside = true;
                Log.LogInfo("[ScopeGlassplay] Scope Glassplay Dev is installed and enabled: this build stands aside");
            }
            return on;
        }

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            harmony = new Harmony(Guid);
            try
            {
                LensHook.Install(harmony);
                Log.LogInfo("[ScopeLens] hooked after the optic lens draw" + (LensHook.CollimatorHooked ? " and after the red dot glass draw" : "") + (LensHook.StepEndHooked ? " and at the end of the optic step" : ""));
            }
            catch (Exception error)
            {
                Log.LogError("[ScopeLens] not active, the optic lens draw could not be hooked: " + error.Message);
            }
        }

        private void Update()
        {
            LensEffect.WatchRaid();
        }

        private void OnDestroy()
        {
            LensEffect.Release();
        }
    }
}
