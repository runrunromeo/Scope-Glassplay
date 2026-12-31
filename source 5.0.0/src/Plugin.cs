using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace ScopeLensEffects
{
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency("com.sptushonka.core")]
    public sealed class Plugin : BasePlugin
    {
        public const string Guid = "com.runrunromeo.scopeglassplay";
        public const string Name = "Scope Glassplay";
        public const string Version = "1.3.2";

        internal const string DevGuid = "scopeglassplay.dev.spt416";

        internal static new ManualLogSource Log;

        internal static bool On => Settings.Enabled.Value && !DevBuildOn();
        private const string Dev500Guid = "scopeglassplay.dev.spt500";
        private static BepInEx.Configuration.ConfigEntry<bool> devEnabled;
        private static bool devLooked, notedStandAside;

        private static bool DevBuildOn()
        {
            if (!devLooked)
            {
                devLooked = true;
                try
                {
                    if (BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.TryGetValue(Dev500Guid, out PluginInfo info) &&
                        info?.Instance is BasePlugin dev && dev.Config.TryGetEntry("1. General", "Enabled", out BepInEx.Configuration.ConfigEntry<bool> entry))
                        devEnabled = entry;
                }
                catch (Exception) { }
            }
            bool on = devEnabled != null && devEnabled.Value;
            if (on && !notedStandAside)
            {
                notedStandAside = true;
                Log.LogInfo("[ScopeGlassplay] a Scope Glassplay dev build is installed and enabled: this build stands aside");
            }
            return on;
        }

        internal static Plugin Instance;

        public override void Load()
        {
            Log = base.Log;
            Instance = this;
            Settings.Bind(Config);
            try
            {
                Hooks500.Install();
                AddComponent<GlassplayLoop>();
                Log.LogInfo("[ScopeLens] " + Name + " " + Version + " (SPT 5.0) ready: " + Hooks500.Summary);
            }
            catch (Exception error)
            {
                Log.LogError("[ScopeLens] not active, a game method could not be hooked: " + error);
            }
        }
    }

    public sealed class GlassplayLoop : MonoBehaviour
    {
        public GlassplayLoop(IntPtr pointer) : base(pointer)
        {
        }

        private void Update()
        {
            try
            {
                LensEffect.SendLateReads();
                LensEffect.WatchRaid();
                LensEffect.PrepareWhenLoaded();
                LensEffect.Sparks.PrepareWhenLoaded();
                LensEffect.PrepareTargets();
                LensEffect.NoteFirstAimFrames();
            }
            catch (Exception error)
            {
                LensEffect.Fail(error);
            }
        }

        private void OnDestroy()
        {
            LensEffect.Release();
        }
    }
}
