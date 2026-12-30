using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private static Light sunLight;
        private static Light sunBufferLight;
        private static CommandBuffer sunBuffer;
        private static RenderTexture sunMain, sunScope;
        private static int sunMainFrame = -100, sunScopeFrame = -100, sunWantedFrame = -100, sunMainCameraId, sunSearches;
        private static float nextSunSearch;
        private static bool sunHooked, sunFailed, notedNoSun;
        private static readonly int SunMainId = Shader.PropertyToID("_SgSunMain"), SunInfoId = Shader.PropertyToID("_SgSunInfo"),
            FarSunId = Shader.PropertyToID("_SgFarSun"), SunSrcId = Shader.PropertyToID("_SgSunSrc"), SunPassId = Shader.PropertyToID("_SgSunPass");

        private static void FailSun(Exception error)
        {
            if (sunFailed) return;
            sunFailed = true;
            if (sunBuffer != null) sunBuffer.Clear();
            Plugin.Log.LogWarning($"[ScopeLens][skylight] sunlit / moonlit light could not be told apart this session ({error.GetType().Name}: {error.Message}); " +
                "only the sky itself follows the Skylight strength");
        }

        internal static void SunNewRaid()
        {
            DetachSunBuffer();
            sunLight = null;
            sunSearches = 0;
            nextSunSearch = 0f;
        }

        private static bool SunWanted(Camera mainCamera)
        {
            if (sunFailed || Settings.SkylightReflections == null || Settings.SkylightReflections.Value <= 0f) return false;
            try
            {
                sunWantedFrame = Time.frameCount;
                if (mainCamera != null) sunMainCameraId = mainCamera.GetInstanceID();
                if (!FindSun()) return false;
                EnsureSunBuffer();
                return true;
            }
            catch (Exception error) { FailSun(error); return false; }
        }

        private static bool FindSun()
        {
            if (sunLight != null && sunLight.isActiveAndEnabled) return true;
            Light found = RenderSettings.sun;
            if (found == null || found.type != LightType.Directional || !found.isActiveAndEnabled)
            {
                found = null;
                if (sunSearches < 3 && Time.unscaledTime >= nextSunSearch)
                {
                    sunSearches++;
                    nextSunSearch = Time.unscaledTime + 10f;
                    float best = -1f;
                    foreach (Light l in Object.FindObjectsOfType<Light>())
                    {
                        if (l == null || l.type != LightType.Directional || !l.isActiveAndEnabled || l.shadows == LightShadows.None) continue;
                        float b = l.intensity * Luma(l.color);
                        if (b > best) { best = b; found = l; }
                    }
                }
            }
            if (found == null)
            {
                if (!notedNoSun) { notedNoSun = true; Plugin.Log.LogInfo("[ScopeLens][skylight] no sun / moon light with shadows found (yet): only the sky itself follows the Skylight strength"); }
                return false;
            }
            sunLight = found;
            Plugin.Log.LogInfo($"[ScopeLens][skylight] sun / moon light '{found.name}' ({(RenderSettings.sun == found ? "the scene's sun" : "found")}): intensity {found.intensity:0.###}, " +
                $"colour ({found.color.r:0.##}, {found.color.g:0.##}, {found.color.b:0.##}), shadows {found.shadows}; daylight now {Daylight():0.##} " +
                $"(light it reaches follows the Skylight strength x {Settings.SkylightReflections.Value:0.##} x daylight)");
            return true;
        }

        private static float Luma(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        private static float Daylight()
        {
            if (sunLight == null || !sunLight.isActiveAndEnabled) return 0f;
            float g = Luma(sunLight.color), t = Mathf.Clamp01((g - 0.15f) / 0.2f);
            return t * t * (3f - 2f * t);
        }

        private static float SunLimit() => farSunUsed && sunLight != null ? Mathf.Clamp01(Settings.SkylightReflections.Value) * Daylight() : 0f;

        private static void EnsureSunBuffer()
        {
            if (sunBuffer == null) sunBuffer = new CommandBuffer { name = "Scope Lens Effects: sun / moon shadow mask" };
            if (sunBufferLight != sunLight)
            {
                DetachSunBuffer();
                sunLight.AddCommandBuffer(LightEvent.AfterScreenspaceMask, sunBuffer);
                sunBufferLight = sunLight;
            }
            if (!sunHooked)
            {
                sunHooked = true;
                CameraEvents500.PreCull += SunPreCull;
            }
        }

        private static void DetachSunBuffer()
        {
            try { if (sunBufferLight != null && sunBuffer != null) sunBufferLight.RemoveCommandBuffer(LightEvent.AfterScreenspaceMask, sunBuffer); }
            catch (Exception) { }
            sunBufferLight = null;
        }

        private static void SunPreCull(Camera camera)
        {
            if (sunFailed || sunBuffer == null || camera == null) return;
            try
            {
                sunBuffer.Clear();
                if (Time.frameCount - sunWantedFrame > 2) return;
                int id = camera.GetInstanceID();
                Camera scope = FarCamera();
                bool main = id == sunMainCameraId, isScope = scope != null && id == scope.GetInstanceID();
                if (!main && !isScope) return;
                int w = Math.Max(camera.pixelWidth, 16), h = Math.Max(camera.pixelHeight, 16);
                if (isScope && camera.targetTexture != null) { w = camera.targetTexture.width; h = camera.targetTexture.height; }
                RenderTexture into = main ? EnsureSunTexture(ref sunMain, w, h, "main") : EnsureSunTexture(ref sunScope, w, h, "scope");
                sunBuffer.Blit(BuiltinRenderTextureType.CurrentActive, new RenderTargetIdentifier(into));
                if (main) sunMainFrame = Time.frameCount; else sunScopeFrame = Time.frameCount;
            }
            catch (Exception error) { FailSun(error); }
        }

        private static RenderTexture EnsureSunTexture(ref RenderTexture t, int w, int h, string what)
        {
            if (t != null && t.IsCreated() && t.width == w && t.height == h) return t;
            if (t != null) { t.Release(); Object.Destroy(t); }
            t = new RenderTexture(w, h, 0, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear)
            {
                name = "Scope Lens Sun Mask (" + what + ")",
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            t.Create();
            return t;
        }

        private static bool SunMainFresh() => sunMain != null && sunMain.IsCreated() && Time.frameCount - sunMainFrame <= 2;
        private static bool SunScopeFresh() => sunScope != null && sunScope.IsCreated() && Time.frameCount - sunScopeFrame <= 2;
    }
}
