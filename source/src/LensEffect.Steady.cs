using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const float StrengthSigma = 0.12f, SteadyCatchUp = 4f, SteadyGap = 0.5f;
        private const int SteadyHoldPass = 35, SteadyApplyPass = 36, LightsDownPass = 7;
        private static readonly int BrightRawId = Shader.PropertyToID("_ScopeLensBrightRaw");
        private static readonly int SteadyNowId = Shader.PropertyToID("_ScopeLensSteadyNow");
        private static readonly int SteadyHeldId = Shader.PropertyToID("_ScopeLensSteadyHeld");
        private static readonly int SteadyPrevId = Shader.PropertyToID("_ScopeLensSteadyPrev");
        private static readonly int SteadyId = Shader.PropertyToID("_Steady");
        private static readonly int SteadyUvId = Shader.PropertyToID("_SteadyUv");
        private static readonly int SteadyBlendId = Shader.PropertyToID("_SteadyBlend");
        private static readonly int SteadyAId = Shader.PropertyToID("_ScopeLensSteadyA");
        private static readonly int SteadyBId = Shader.PropertyToID("_ScopeLensSteadyB");
        private static RenderTexture brightRaw;
        private static readonly RenderTexture[,] steadyHeld = new RenderTexture[2, 2];
        private static readonly int[] steadyRead = new int[2];
        private static readonly float[] steadyAt = { -100f, -100f };
        private static readonly Renderer[] steadyLens = new Renderer[2];

        internal static float StrengthFor(float needed) => 0.001f * Mathf.Pow(1000f, Mathf.Clamp01(needed));

        private static bool SteadyOn() =>
            Settings.LightSteadyTime.Value > 0f || Settings.LightStrengthNeeded.Value > 0f;

        private static bool RecordSteady(int slot, CommandBuffer command, Renderer lens, RenderTexture target,
            RenderTargetIdentifier depthId, float lensPixels, bool mips)
        {
            if (!SteadyOn())
            {
                command.SetGlobalTexture(BrightRawId, bright);
                return false;
            }
            if (brightRaw == null || brightRaw.width != bright.width || brightRaw.height != bright.height)
            {
                if (brightRaw != null) { brightRaw.Release(); Object.Destroy(brightRaw); }
                brightRaw = new RenderTexture(bright.descriptor)
                {
                    name = "Scope Lens Bright Raw",
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                brightRaw.Create();
            }
            command.CopyTexture(bright, brightRaw);
            command.SetGlobalTexture(BrightRawId, brightRaw);

            command.SetRenderTarget(new RenderTargetIdentifier(bright), depthId);
            command.DrawRenderer(lens, material, 0, SteadyApplyPass);
            if (mips) command.GenerateMips(bright);

            command.SetGlobalVector(PowSelectId, Vector4.zero);
            Vector2Int size = RecordBlurMap(command, lens, target, lensPixels, LightsDownPass,
                new Vector4(StrengthSigma, StrengthSigma, StrengthSigma, StrengthSigma), SteadyAId, SteadyBId, RenderTextureFormat.ARGBFloat);

            float now = Time.unscaledTime;
            bool restart = steadyLens[slot] != lens || now - steadyAt[slot] > SteadyGap;
            for (int k = 0; k < 2; k++)
            {
                RenderTexture held = steadyHeld[slot, k];
                if (held != null && held.IsCreated() && held.width == size.x && held.height == size.y) continue;
                if (held != null) { held.Release(); Object.Destroy(held); }
                held = new RenderTexture(size.x, size.y, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
                {
                    name = "Scope Lens Steady " + slot + "." + k,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                held.Create();
                steadyHeld[slot, k] = held;
                restart = true;
            }
            float tau = Settings.LightSteadyTime.Value / 3f;
            float blend = restart || tau <= 0f ? 1f : 1f - Mathf.Exp(-(now - steadyAt[slot]) / tau);
            steadyAt[slot] = now;
            steadyLens[slot] = lens;
            int read = steadyRead[slot], write = 1 - read;
            if (restart)
            {
                command.SetRenderTarget(steadyHeld[slot, read]);
                command.ClearRenderTarget(false, true, Color.clear);
            }
            command.SetGlobalTexture(SteadyNowId, SteadyAId);
            command.SetGlobalTexture(SteadyPrevId, steadyHeld[slot, read]);
            command.SetGlobalFloat(SteadyBlendId, blend);
            command.SetRenderTarget(steadyHeld[slot, write]);
            command.DrawMesh(StripQuad(), Matrix4x4.identity, material, 0, SteadyHoldPass);
            steadyRead[slot] = write;
            command.SetGlobalTexture(SteadyHeldId, steadyHeld[slot, write]);

            float needed = Settings.LightStrengthNeeded.Value;
            float full = needed > 0f ? StrengthFor(needed) : 0f;
            command.SetGlobalVector(SteadyId, new Vector4(1f, 0.25f * full, full, SteadyCatchUp));

            command.SetGlobalVector(SteadyUvId, new Vector4(1f / target.width, 1f / target.height, 0f, 0f));
            command.SetRenderTarget(new RenderTargetIdentifier(bright), depthId);
            command.DrawRenderer(lens, material, 0, SteadyApplyPass);
            if (mips) command.GenerateMips(bright);
            return true;
        }

        private static void ReleaseSteady()
        {
            if (brightRaw != null) { brightRaw.Release(); Object.Destroy(brightRaw); brightRaw = null; }
            for (int s = 0; s < 2; s++)
                for (int k = 0; k < 2; k++)
                {
                    if (steadyHeld[s, k] != null) { steadyHeld[s, k].Release(); Object.Destroy(steadyHeld[s, k]); steadyHeld[s, k] = null; }
                }
            steadyLens[0] = steadyLens[1] = null;
        }
    }
}
