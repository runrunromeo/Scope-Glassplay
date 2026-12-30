using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const int ScopeHiddenPass = 46;
        private const float HandNear = 0.11f;
        private static readonly int ScopeOwnDepthId = Shader.PropertyToID("_SgScopeOwnDepth"), ScopeLightDepthId = Shader.PropertyToID("_SgScopeLightDepth"),
            SceneDepthId = Shader.PropertyToID("_SgSceneDepth"), LensAloneId = Shader.PropertyToID("_SgLensAlone");
        private static readonly Dictionary<Renderer, BodyPart[]> scopeBodies = new Dictionary<Renderer, BodyPart[]>();
        private static string scopeHiddenBy = "something";
        private static bool scopeHiddenFailed, notedScopeHidden, scopeOwnTemp, scopeLightTemp;
#pragma warning disable CS0649
        internal static bool ScopeHiddenAlways;
#pragma warning restore CS0649

        private static bool RecordScopeHidden(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target, RenderTexture depth)
        {
            command.SetGlobalFloat(LightSrcOnId, 0f);
            scopeOwnTemp = scopeLightTemp = false;
            if (scopeHiddenFailed || copy == null || material == null || material.passCount <= ScopeHiddenPass || FtoCompat.LockedThisFrame) return false;
            try
            {
                if (!ScopeHiddenAlways && !SomethingBeforeLens(lens, camera)) return false;
                Texture picture = Shader.GetGlobalTexture(CamTexId);
                if (nativeMaterial == null || picture == null) return false;
                command.GetTemporaryRT(ScopeOwnDepthId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
                scopeOwnTemp = true;
                command.SetRenderTarget(new RenderTargetIdentifier(target), new RenderTargetIdentifier(ScopeOwnDepthId));
                command.ClearRenderTarget(true, false, Color.clear);
                command.SetGlobalFloat(DotWideId, 1f);
                foreach (BodyPart piece in ScopeBody(lens))
                {
                    Renderer part = piece.Part;
                    if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                    foreach (int s in piece.SubMeshes) command.DrawRenderer(part, material, s, BodyDepthPass);
                }
                DrawLensPass(command, lens, GlassDepthPass);
                EnsureFused(target);
                command.GetTemporaryRT(LensAloneId, target.width, target.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                command.SetRenderTarget(new RenderTargetIdentifier(LensAloneId));
                command.ClearRenderTarget(false, true, Color.clear);
                command.DrawRenderer(lens, nativeMaterial);
                command.GetTemporaryRT(ScopeLightDepthId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
                scopeLightTemp = true;
                command.SetGlobalTexture(LensAloneId, new RenderTargetIdentifier(LensAloneId));
                command.SetGlobalTexture(SceneDepthId, new RenderTargetIdentifier(depth));
                command.SetGlobalTexture(MemDotDepthId, new RenderTargetIdentifier(ScopeOwnDepthId));
                command.SetRenderTarget(new RenderTargetIdentifier(armFused), new RenderTargetIdentifier(ScopeLightDepthId));
                command.DrawProcedural(Matrix4x4.identity, material, ScopeHiddenPass, MeshTopology.Triangles, 3);
                command.GenerateMips(armFused);
                command.ReleaseTemporaryRT(LensAloneId);
                command.SetRenderTarget(new RenderTargetIdentifier(target));
                command.SetGlobalTexture(ArmLightSrcId, armFused);
                command.SetGlobalFloat(LightSrcOnId, 1f);
                NoteScopeHidden(lens, target, depth);
                return true;
            }
            catch (Exception error)
            {
                scopeHiddenFailed = true;
                command.SetGlobalFloat(LightSrcOnId, 0f);
                command.SetRenderTarget(new RenderTargetIdentifier(target));
                Plugin.Log.LogWarning($"[ScopeLens] lights hidden behind a hand or the gun could not be read from the scope's own picture ({error.GetType().Name}: {error.Message}); " +
                    "they no longer count for the scope effects");
                return false;
            }
        }

        private static RenderTargetIdentifier ScopeLightDepth(RenderTexture depth) =>
            scopeLightTemp ? new RenderTargetIdentifier(ScopeLightDepthId) : new RenderTargetIdentifier(depth);

        private static void ReleaseScopeHidden(CommandBuffer command)
        {
            if (scopeOwnTemp) command.ReleaseTemporaryRT(ScopeOwnDepthId);
            if (scopeLightTemp) command.ReleaseTemporaryRT(ScopeLightDepthId);
            scopeOwnTemp = scopeLightTemp = false;
        }

        private static void NoteScopeHidden(Renderer lens, RenderTexture target, RenderTexture depth)
        {
            if (notedScopeHidden) return;
            notedScopeHidden = true;
            Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': {scopeHiddenBy} is near the way from the eye to the lens: lights hidden there keep counting for the effects, " +
                $"read from the scope's own picture ({target.width}x{target.height}, scene depth {depth.width}x{depth.height} {depth.format})");
        }

        private static BodyPart[] ScopeBody(Renderer lens)
        {
            if (scopeBodies.TryGetValue(lens, out BodyPart[] known)) return known;
            if (scopeBodies.Count > 60) scopeBodies.Clear();
            BodyPart[] found = SolidParts(BodyRoot(lens, false), lens, null, out _, out _);
            scopeBodies[lens] = found;
            return found;
        }

        private static bool SomethingBeforeLens(Renderer lens, Camera camera)
        {
            Matrix4x4 m = GlassMatrix(lens);
            Vector3 eye = camera.transform.position, at = m.MultiplyPoint3x4(center), side = m.MultiplyVector(axisU);
            float r = radius * Mathf.Sqrt(side.x * side.x + side.y * side.y + side.z * side.z);
            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            if (player != null && player.PlayerBones != null)
            {
                if (NearWay(player.PlayerBones.LeftPalm, eye, at, r)) { scopeHiddenBy = "the left hand"; return true; }
                if (NearWay(player.PlayerBones.RightPalm, eye, at, r)) { scopeHiddenBy = "the right hand"; return true; }
            }
            foreach (BodyPart piece in GunCoverFor(lens).Parts)
            {
                Renderer part = piece.Part;
                if (part == null || !part.enabled || !BetweenEyeAndGlass(part.bounds, eye, at, r) || !part.gameObject.activeInHierarchy) continue;
                if (!notedScopeHidden) scopeHiddenBy = part.name;
                return true;
            }
            return false;
        }

        private static bool NearWay(Transform palm, Vector3 eye, Vector3 at, float r)
        {
            if (palm == null) return false;
            Vector3 p = palm.position;
            float wx = at.x - eye.x, wy = at.y - eye.y, wz = at.z - eye.z, px = p.x - eye.x, py = p.y - eye.y, pz = p.z - eye.z;
            float long2 = wx * wx + wy * wy + wz * wz, along = long2 > 1e-8f ? Mathf.Clamp01((px * wx + py * wy + pz * wz) / long2) : 0f;
            float dx = px - wx * along, dy = py - wy * along, dz = pz - wz * along, near = HandNear + r;
            return dx * dx + dy * dy + dz * dz < near * near;
        }
    }
}
