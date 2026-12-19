using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const float LightHold = 1f, LightFadeIn = 0.15f, LightRetry = 0.25f, LightBlind = 0.3f;
        private const int LightMaxWaiting = 16;
        private static readonly float[] lightSeenAt = { -100f, -100f };
        private static readonly float[] lightAnsweredAt = { -100f, -100f };
        private static readonly float[] lightAskedAt = { -100f, -100f };
        private static readonly float[] lightFade = { 1f, 1f };
        private static readonly int[] lightFadeFrame = { -1, -1 };
        private static readonly int[] lightWaiting = new int[2];
        private static readonly int LightOffId = Shader.PropertyToID("_LightOff");
        private static float lightNoteNext;

        private static int lightSkipped, lightDraws, lightAsked, lightAnswered;
        private static float lightPeak;

        private const int LightMaxPass = 34;
        private static readonly int LightMaxSrcId = Shader.PropertyToID("_LightMaxSrc");
        private static readonly int LightMaxSizeId = Shader.PropertyToID("_LightMaxSize");
        private static readonly RenderTexture[] lightMax = new RenderTexture[3];

        private static readonly System.Action<AsyncGPUReadbackRequest>[] lightReadbackDone =
            { request => OnLightReadback(request, 0), request => OnLightReadback(request, 1) };

        private static float LightFadeFor(int slot, CommandBuffer command, RenderTargetIdentifier depthId)
        {
            bool test = Settings.SkipLightsWhenDark != null && Settings.SkipLightsWhenDark.Value;
            if (!test)
            {
                lightFade[slot] = 1f;
                command.SetGlobalFloat(LightOffId, 0f);
                return 1f;
            }
            float now = Time.unscaledTime;
            if (now >= lightNoteNext)
            {
                lightNoteNext = now + 1f;
                WriteLightCheck();
            }

            if (lightWaiting[slot] > 0 && now - lightAskedAt[slot] > LightRetry)
            {
                lightWaiting[slot] = 0;
            }
            if (lightWaiting[slot] < LightMaxWaiting && bright != null && SystemInfo.supportsAsyncGPUReadback)
            {
                lightWaiting[slot]++;
                lightAskedAt[slot] = now;
                lightAsked++;
                Texture source = bright;
                int width = bright.width, height = bright.height;
                for (int i = 0; i < lightMax.Length; i++)
                {
                    int w = (width + 7) / 8, h = (height + 7) / 8;
                    if (lightMax[i] == null || !lightMax[i].IsCreated() || lightMax[i].width != w || lightMax[i].height != h)
                        lightMax[i] = NewLightMax(lightMax[i], w, h, "Scope Lens Light Max " + (i + 1));
                    command.SetGlobalVector(LightMaxSizeId, new Vector4(width, height, 0f, 0f));
                    command.SetGlobalTexture(LightMaxSrcId, source);
                    command.SetRenderTarget(new RenderTargetIdentifier(lightMax[i]));
                    command.DrawMesh(StripQuad(), Matrix4x4.identity, material, 0, LightMaxPass);
                    source = lightMax[i];
                    width = w;
                    height = h;
                }
                command.SetRenderTarget(new RenderTargetIdentifier(bright), depthId);
                command.RequestAsyncReadback(lightMax[lightMax.Length - 1], 0, TextureFormat.RGBAFloat, lightReadbackDone[slot]);
            }
            if (lightFadeFrame[slot] != Time.frameCount)
            {
                lightFadeFrame[slot] = Time.frameCount;
                bool lit = now - lightSeenAt[slot] < LightHold || now - lightAnsweredAt[slot] > LightBlind;
                lightFade[slot] = lit ? Mathf.Min(1f, lightFade[slot] + Time.unscaledDeltaTime / LightFadeIn) : 0f;
                lightDraws++;
                if (lightFade[slot] <= 0f) lightSkipped++;
            }
            command.SetGlobalFloat(LightOffId, 1f - lightFade[slot]);
            return lightFade[slot];
        }

        private static RenderTexture NewLightMax(RenderTexture old, int width, int height, string name)
        {
            if (old != null) { old.Release(); Object.Destroy(old); }
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Point,
                useMipMap = false,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        private static void OnLightReadback(AsyncGPUReadbackRequest request, int slot)
        {
            if (lightWaiting[slot] > 0) lightWaiting[slot]--;
            lightAnswered++;
            if (request.hasError) { lightSeenAt[slot] = Time.unscaledTime; return; }
            NativeArray<float> data = request.GetData<float>();
            float peak = 0f;
            for (int i = 0; i + 2 < data.Length; i += 4)
                peak = Mathf.Max(peak, Mathf.Max(data[i], Mathf.Max(data[i + 1], data[i + 2])));
            lightAnsweredAt[slot] = Time.unscaledTime;
            lightPeak = Mathf.Max(lightPeak, peak);
            if (peak > 0f) lightSeenAt[slot] = Time.unscaledTime;
        }

        private static void WriteLightCheck()
        {
            lightSkipped = lightDraws = lightAsked = lightAnswered = 0;
            lightPeak = 0f;
        }
    }
}
