using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace ScopeLensEffects
{
    [BepInPlugin(Guid, Name, Version)]

    [BepInDependency("com.fiodor.pipdisabler", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.runrunromeo.scopeglassplay";
        public const string Name = "Scope Glassplay";
        public const string Version = "1.3.1";
        internal const string DevGuid = "scopeglassplay.dev.spt416";

        internal static ManualLogSource Log;
        private Harmony harmony;

        internal static bool On => Settings.Enabled.Value && !DevBuildOn();

        private static readonly string[] DevGuids = { DevGuid, "scopeglassplay.ftodev.spt416", "scopeglassplay.pipdev.spt416" };
        private static readonly List<ConfigEntry<bool>> devEnabled = new List<ConfigEntry<bool>>();
        private static bool devLooked, notedStandAside;

        private static bool DevBuildOn()
        {
            if (!devLooked)
            {
                devLooked = true;
                foreach (string guid in DevGuids)
                {
                    try
                    {
                        if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out PluginInfo info) && info.Instance != null &&
                            info.Instance.Config.TryGetEntry("1. General", "Enabled", out ConfigEntry<bool> entry) && entry != null)
                            devEnabled.Add(entry);
                    }
                    catch (Exception) { }
                }
            }
            bool on = false;
            foreach (ConfigEntry<bool> entry in devEnabled) on |= entry.Value;
            if (on && !notedStandAside)
            {
                notedStandAside = true;
                Log.LogInfo("[ScopeGlassplay] a Scope Glassplay dev build is installed and enabled: this build stands aside");
            }
            return on;
        }

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            harmony = new Harmony(Guid);
            PiPDisablerCompat.Initialize(Config, harmony);

            try { LensEffect.Sparks.Install(new Harmony(Guid + ".sparks")); }
            catch (Exception error) { Log.LogWarning("[ScopeLens][sparks] the impact effects hook failed: " + error.Message + ": Bullet Spark Light does nothing"); }

            try { LensEffect.InstallGlassScale(new Harmony(Guid + ".glassscale")); }
            catch (Exception error) { Log.LogWarning("[ScopeLens][red dot] the red dot sight size hook failed: " + error.Message + ": a red dot scaled by another mod gets its effects at that size"); }
            try
            {
                LensHook.Install(harmony);
                Log.LogInfo("[ScopeLens] hooked " + (LensHook.LensHooked ? "after the optic lens draw" + (LensHook.FtoLensDraw ? " (FuckTheseOptics' lens draw)" : "") +
                    (LensHook.ReClassicLensDraw ? " (Re-Classic's lens and scope glass draw)" : "") : "NOT after the optic lens draw (no scope effects)") +
                    (LensHook.CollimatorHooked ? " and after the red dot glass draw" : "") + (LensHook.StepEndHooked ? " and at the end of the optic step" : ""));
            }
            catch (Exception error)
            {
                Log.LogError("[ScopeLens] not active, the optic lens draw could not be hooked: " + error.Message);
            }
        }

        private void Update()
        {
            ReClassicCompat.TryInstall(harmony);
            LensEffect.WatchRaid();
            LensEffect.PrepareWhenLoaded();
            LensEffect.PrepareTargets();
        }

        private void OnDestroy()
        {
            PiPDisablerCompat.Release();
            LensEffect.Release();
        }
    }
}
