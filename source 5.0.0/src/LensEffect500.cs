using System;
using EFT.CameraControl;
using RenderStackStructure;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ScopeMaskRenderingStructure;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const int DepthCopyPass = 43;
        private static readonly int DepthSizeId = Shader.PropertyToID("_SgDepthSize");
        private static RenderTexture depth500;
        private static bool notedLens500, notedDot500;

        internal static void AfterLens500(ScopeOverlayRenderer renderer)
        {
            if (renderer == null) return;
            lensOverlay500 = renderer;
            lensOverlayFrame500 = Time.frameCount;
            try { AfterLens500Scope(renderer); }
            finally
            {
                try { OtherSights500(renderer); }
                catch (Exception error) { FailOtherSights(error); }
            }
        }

        private static void OtherSights500(ScopeOverlayRenderer renderer)
        {
            if (!Plugin.On || Disabled || RedDotDisabled || !Settings.RedDotEnabled.Value) return;
            if (CollectOtherSights() == 0) return;
            FeatureContext context = renderer._featureContext;
            Camera camera = context != null ? context.Camera : null;
            CommandBuffer buffer = renderer._lensCommandBuffer;
            if (camera == null || buffer == null) return;
            RenderTexture target = LensPicture500(renderer, context, buffer);
            if (target == null) return;
            EnsureMaterial();
            RenderTexture depth = DepthAtSize(buffer, target, camera);
            var view = new OpticView { Camera = camera, HdrTargets = new[] { target }, Depth = depth, Buffer = buffer };
            buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.nonJitteredProjectionMatrix);
            buffer.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
            redDotBeforeTone500 = false;
            try { RecordOtherSights(view, buffer); }
            finally
            {
                buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                buffer.SetRenderTarget(new RenderTargetIdentifier(target));
                LensPictureDone500(buffer);
            }
        }

        private static void AfterLens500Scope(ScopeOverlayRenderer renderer)
        {
            Renderer lens;
            ScopeOverlay feature;
            try
            {
                try { FeatureContext sizes = renderer._featureContext; if (sizes != null) cameraDepthSize500 = sizes.GetInputSize(); } catch (Exception) { }
                feature = renderer._feature;
                IOpticSight optic = feature != null ? feature.OpticSight : null;
                OpticSight sight = optic != null ? optic.TryCast<OpticSight>() : null;
                lens = sight != null ? sight.Renderer : null;

                if (lens == null || !lens.enabled || !lens.gameObject.activeInHierarchy) return;
                gameLensMaterial500 = renderer._lensMaterial;
            }
            catch (Exception error)
            {
                Fail(error);
                return;
            }
            MarkFirstAim(Plugin.On && !Disabled);
            if (!Plugin.On || Disabled) return;
            try
            {
                FeatureContext context = renderer._featureContext;
                Camera camera = context != null ? context.Camera : null;
                CommandBuffer buffer = renderer._lensCommandBuffer;
                if (camera == null || buffer == null) return;
                RenderTexture target = LensPicture500(renderer, context, buffer);
                if (target == null) return;
                if (!notedLens500)
                {
                    notedLens500 = true;
                    RenderTargetIdentifier lensTarget = context.GetCameraTarget(feature.Profile.LensInjectionPoint);
                    Plugin.Log.LogInfo($"[ScopeLens][5.0] first scope draw: lens '{lens.name}' on '{ScopeName(lens)}', camera '{camera.name}', picture " +
                        $"{target.width}x{target.height} {target.graphicsFormat} ({(plainOpen500 ? "a copy of the camera's own picture, no DLSS / FSR / supersampling" : "the game's lens target is it: " + (lensTarget == new RenderTargetIdentifier(target) ? "yes" : "NO"))}), " +
                        $"depth from _CameraDepthTexture");
                }
                try { DrawScope500(lens, camera, target, buffer); }
                finally { LensPictureDone500(buffer); }
            }
            catch (Exception error)
            {
                Fail(error);
            }
        }

        private static readonly int SoftClipId = Shader.PropertyToID("_SgSoftClip"), SoftJitterId = Shader.PropertyToID("_SgSoftJitter"),
            NoClipDepthId = Shader.PropertyToID("_SgNoClipDepth");
        private static bool softClip500;
        private static bool notedSoft500;

        private static bool SoftClipWanted500(RenderTexture target)
        {
            if (!softClip500 || (Settings.SmoothPictureEdge != null && !Settings.SmoothPictureEdge.Value)) return false;
            if (cameraDepthSize500.x <= 0 || cameraDepthSize500.y <= 0) return false;
            if (!notedSoft500)
            {
                notedSoft500 = true;
                Plugin.Log.LogInfo($"[ScopeLens][5.0] scope effects end at the sight body along a soft edge (the camera's {cameraDepthSize500.x}x{cameraDepthSize500.y} depth, " +
                    $"4 nearest pixels per pixel of the {target.width}x{target.height} picture), not on the depth copy's steps");
            }
            return true;
        }

        private static void SoftClipOn500(CommandBuffer command) =>
            command.SetGlobalVector(SoftClipId, new Vector4(1f, cameraDepthSize500.x, cameraDepthSize500.y, 0f));

        private static void SoftClipOff500(CommandBuffer command) => command.SetGlobalVector(SoftClipId, Vector4.zero);

        private const int MaskSmoothPass = 46;
        private static readonly int GameMaskId = Shader.PropertyToID("_SgGameMask"), GameMaskInfoId = Shader.PropertyToID("_SgGameMaskInfo");
        private static Material gameLensMaterial500;
        private static bool gameMaskOn500, notedGameMask500;

        private const string EdgeTag500 = "e=5.0b", EdgeTagOld500 = "e=5.0";
        private const float Edge500Gap = 0.008f;
        private static readonly System.Collections.Generic.HashSet<string> edgeKeys500 = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        private static readonly System.Collections.Generic.HashSet<string> edgeKeysOld500 = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

        private static float KnownEdge500Gap(Renderer lens)
        {
            if (lens == null || !scopeKeys.TryGetValue(lens, out string key)) return 0f;
            if (edgeKeys500.Contains(key)) return Edge500Gap;
            return edgeKeysOld500.Contains(key) ? ArcEdgeGap : 0f;
        }

        private static void GameMaskBegin500(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target)
        {
            gameMaskOn500 = false;
            Material game = gameLensMaterial500;
            if (game == null || material == null || material.passCount <= MaskSmoothPass) return;
            command.GetTemporaryRT(GameMaskId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(GameMaskId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            command.DrawRenderer(lens, game, 0, 0);
            command.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.nonJitteredProjectionMatrix);
            command.SetGlobalTexture(GameMaskId, new RenderTargetIdentifier(GameMaskId));

            command.SetGlobalVector(GameMaskInfoId, new Vector4(1f, target.width / 2, target.height / 2, 0f));
            gameMaskOn500 = true;
            if (!notedGameMask500)
            {
                notedGameMask500 = true;
                Plugin.Log.LogInfo($"[ScopeLens][5.0] scope effects cut and smoothed along the game's own picture outline ('{(game.shader != null ? game.shader.name : game.name)}' pass 0)");
            }
        }

        private static void GameMaskSmooth500(CommandBuffer command, RenderTexture target)
        {
            RenderTextureDescriptor d = target.descriptor;
            d.depthBufferBits = 0;
            d.msaaSamples = 1;
            d.useMipMap = false;
            d.autoGenerateMips = false;
            d.enableRandomWrite = false;
            command.GetTemporaryRT(EdgeCopyId, d, FilterMode.Point);
            command.CopyTexture(new RenderTargetIdentifier(target), new RenderTargetIdentifier(EdgeCopyId));
            command.SetGlobalTexture(EdgeCopyId, new RenderTargetIdentifier(EdgeCopyId));
            command.SetRenderTarget(new RenderTargetIdentifier(target));
            command.DrawProcedural(Matrix4x4.identity, material, MaskSmoothPass, MeshTopology.Triangles, 3);
            command.ReleaseTemporaryRT(EdgeCopyId);
        }

        private static void GameMaskEnd500(CommandBuffer command)
        {
            if (!gameMaskOn500) return;
            command.SetGlobalVector(GameMaskInfoId, Vector4.zero);
            command.ReleaseTemporaryRT(GameMaskId);
            gameMaskOn500 = false;
        }

        private const int SeenMapPass = 44, EdgeSmoothPass = 45;
        private static readonly int EdgeSeenId = Shader.PropertyToID("_SgEdgeSeen"), EdgeCopyId = Shader.PropertyToID("_SgEdgeCopy");
        private static bool notedEdgeSmooth500;

        private static void SmoothPictureEdge500(CommandBuffer command, Renderer lens, RenderTexture target)
        {
            if (material == null || material.passCount <= EdgeSmoothPass) return;
            command.GetTemporaryRT(EdgeSeenId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(EdgeSeenId));
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, SeenMapPass);
            RenderTextureDescriptor d = target.descriptor;
            d.depthBufferBits = 0;
            d.msaaSamples = 1;
            d.useMipMap = false;
            d.autoGenerateMips = false;
            d.enableRandomWrite = false;
            command.GetTemporaryRT(EdgeCopyId, d, FilterMode.Point);
            command.CopyTexture(new RenderTargetIdentifier(target), new RenderTargetIdentifier(EdgeCopyId));
            command.SetGlobalTexture(EdgeSeenId, new RenderTargetIdentifier(EdgeSeenId));
            command.SetGlobalTexture(EdgeCopyId, new RenderTargetIdentifier(EdgeCopyId));
            command.SetRenderTarget(new RenderTargetIdentifier(target));
            command.DrawProcedural(Matrix4x4.identity, material, EdgeSmoothPass, MeshTopology.Triangles, 3);
            command.ReleaseTemporaryRT(EdgeCopyId);
            command.ReleaseTemporaryRT(EdgeSeenId);
            if (!notedEdgeSmooth500)
            {
                notedEdgeSmooth500 = true;
                Plugin.Log.LogInfo("[ScopeLens][5.0] scope picture edge smoothed along the sight body's true outline (game picture and effects alike)");
            }
        }

        internal static void DrawScope500(Renderer lens, Camera camera, RenderTexture target, CommandBuffer buffer)
        {
            EnsureMaterial();
            RenderTexture depth = DepthAtSize(buffer, target, camera);
            var view = new OpticView { Lens = lens, Camera = camera, HdrTargets = new[] { target }, Depth = depth, Buffer = buffer };
            buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.nonJitteredProjectionMatrix);

            buffer.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
            try
            {
                softClip500 = true;
                Record(view, buffer);
            }
            finally
            {
                softClip500 = false;
                buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                buffer.SetRenderTarget(new RenderTargetIdentifier(target));
            }
        }

        private const int CrosshairCollimatorPass = 2;

        private static ScopeOverlayRenderer lensOverlay500;
        private static int lensOverlayFrame500 = -1;

        internal static bool redDotBeforeTone500;
        private static bool notedDotPoint500, notedDotLate500;
        private static Renderer gameReticleGlass;
        private static Mesh gameReticleMesh;
        private static Material gameReticleMaterial;
        private static MaterialPropertyBlock gameReticleBlock;
        private static bool notedGameReticle, notedNoGameReticle;

        private static bool DrawGameReticle500(CommandBuffer command, Renderer glass)
        {
            if (gameReticleGlass == null || glass == null || glass != gameReticleGlass || gameReticleMesh == null || gameReticleMaterial == null)
            {
                if (!notedNoGameReticle)
                {
                    notedNoGameReticle = true;
                    Plugin.Log.LogInfo($"[ScopeLens][5.0][red dot] reticle of '{(glass != null ? glass.name : "none")}': the game's own reticle draw is not at hand " +
                        "(not this draw's glass): drawn with the glass's own material instead (as in 4.1.6)");
                }
                return false;
            }
            Matrix4x4 at = glass.transform.localToWorldMatrix;
            if (gameReticleBlock != null) command.DrawMesh(gameReticleMesh, at, gameReticleMaterial, 0, CrosshairCollimatorPass, gameReticleBlock);
            else command.DrawMesh(gameReticleMesh, at, gameReticleMaterial, 0, CrosshairCollimatorPass);
            if (!notedGameReticle)
            {
                notedGameReticle = true;
                Plugin.Log.LogInfo($"[ScopeLens][5.0][red dot] reticle of '{glass.name}' drawn as the game draws it (mesh '{gameReticleMesh.name}', material " +
                    $"'{gameReticleMaterial.name}' / '{(gameReticleMaterial.shader != null ? gameReticleMaterial.shader.name : "none")}' pass {CrosshairCollimatorPass}, " +
                    $"{(gameReticleBlock != null ? "the game's values" : "no values block")}) to take its light out");
            }
            return true;
        }

        internal static void AfterRedDot500(RenderStackStructure.Core.ImageEffectContext context, Renderer glass, Material glassMaterial,
            CrosshairEffect crosshair = null, Mesh reticleMesh = null)
        {
            if (context == null || glass == null) return;
            if (!Plugin.On || Disabled || RedDotDisabled || !Settings.RedDotEnabled.Value) return;
            try
            {
                gameReticleGlass = glass;
                gameReticleMesh = reticleMesh;
                gameReticleMaterial = null;
                gameReticleBlock = null;
                if (crosshair != null)
                {
                    try { gameReticleMaterial = crosshair._material; gameReticleBlock = crosshair._propertyBlock; }
                    catch (Exception error)
                    {
                        if (!notedNoGameReticle) { notedNoGameReticle = true; Plugin.Log.LogWarning("[ScopeLens][5.0][red dot] the game's reticle draw not read: " + error.Message); }
                    }
                }
                Camera camera = context.Camera;
                CommandBuffer buffer = context.CommandBuffer;
                RenderTexture target = context.Destination;
                if (camera == null || buffer == null || target == null) return;

                RenderTexture toneTarget = target;
                bool early = false;
                if (lensOverlay500 != null && lensOverlayFrame500 == Time.frameCount)
                {
                    try
                    {
                        FeatureContext overlayContext = lensOverlay500._featureContext;
                        CommandBuffer lensBuffer = lensOverlay500._lensCommandBuffer;
                        RenderTexture lensTarget = overlayContext != null && lensBuffer != null ? LensPicture500(lensOverlay500, overlayContext, lensBuffer) : null;
                        if (lensBuffer != null && lensTarget != null) { target = lensTarget; buffer = lensBuffer; early = true; }
                    }
                    catch (Exception error)
                    {
                        if (!notedDotPoint500) { notedDotPoint500 = true; Plugin.Log.LogWarning("[ScopeLens][5.0][red dot] the lens point not reached: " + error.Message); }
                    }
                }
                if (!notedDot500)
                {
                    notedDot500 = true;
                    Plugin.Log.LogInfo($"[ScopeLens][5.0] first red dot draw: glass '{glass.name}' on '{ScopeName(glass)}', camera '{camera.name}', " +
                        (early ? $"drawn at the lens point before tone mapping (as 4.1.6) into {target.width}x{target.height} {target.graphicsFormat}"
                               : $"drawn after tone mapping into the image effect's picture {target.width}x{target.height} (the scope overlay was not recorded first this frame)") +
                        $" (image effect source {(context.Source != null ? context.Source.name + " " + context.Source.width + "x" + context.Source.height : "none")}, destination '{toneTarget.name}')");
                }
                else if (!early && !notedDotLate500)
                {
                    notedDotLate500 = true;
                    Plugin.Log.LogInfo("[ScopeLens][5.0][red dot] a red dot drawn after tone mapping (the scope overlay was not recorded first in that frame)");
                }
                redDotBeforeTone500 = early;
                try { DrawRedDot500(glass, glassMaterial, camera, target, buffer); }
                finally { redDotBeforeTone500 = false; if (early) LensPictureDone500(buffer); }
            }
            catch (Exception error)
            {
                FailRedDot(error);
            }
            finally
            {
                gameReticleGlass = null;
                gameReticleMesh = null;
                gameReticleMaterial = null;
                gameReticleBlock = null;
            }
        }

        internal static void DrawRedDot500(Renderer glass, Material glassMaterial, Camera camera, RenderTexture target, CommandBuffer buffer)
        {
            EnsureMaterial();
            RenderTexture depth = DepthAtSize(buffer, target, camera);
            var view = new OpticView { Camera = camera, HdrTargets = new[] { target }, Depth = depth, Collimator = glass, CollimatorMaterial = glassMaterial, Buffer = buffer };
            buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.nonJitteredProjectionMatrix);
            buffer.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
            try
            {
                RecordCollimator(view, buffer);
            }
            finally
            {
                buffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                buffer.SetRenderTarget(new RenderTargetIdentifier(target));
            }
        }

        private static RenderTexture TargetAfterUpscaler(FeatureContext context)
        {
            IUpscaler upscaler = context._upscaler;
            if (upscaler == null || upscaler.IsEmpty()) return null;
            DynamicRenderTarget high = upscaler.HighResTarget;
            RenderTexture texture = high != null ? high._renderTexture : null;
            return texture != null && texture.IsCreated() ? texture : null;
        }

        private static RenderTexture plain500;
        private static RenderTargetIdentifier plainTarget500;
        private static bool plainOpen500, notedPlain500;

        private static RenderTexture LensPicture500(ScopeOverlayRenderer renderer, FeatureContext context, CommandBuffer buffer)
        {
            plainOpen500 = false;
            RenderTexture up = TargetAfterUpscaler(context);
            if (up != null) return up;
            IUpscaler upscaler = context._upscaler;
            if (upscaler != null && !upscaler.IsEmpty()) return null;
            ScopeOverlay feature = renderer._feature;
            ScopeOverlayProfile profile = feature != null ? feature.Profile : null;
            InjectionPoint point = profile != null ? profile.LensInjectionPoint : null;
            if (point == null) return null;
            Vector2Int size = context.GetOutputSize(point);
            if (size.x < 16 || size.y < 16) return null;
            if (plain500 == null || !plain500.IsCreated() || plain500.width != size.x || plain500.height != size.y)
            {
                if (plain500 != null) { plain500.Release(); UnityEngine.Object.Destroy(plain500); }
                plain500 = new RenderTexture(size.x, size.y, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                {
                    name = "Scope Lens Picture (5.0, no upscaler)",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                plain500.Create();
            }
            plainTarget500 = context.GetCameraTarget(point);
            buffer.Blit(plainTarget500, new RenderTargetIdentifier(plain500));
            plainOpen500 = true;
            if (!notedPlain500)
            {
                notedPlain500 = true;
                Plugin.Log.LogInfo($"[ScopeLens][5.0] no DLSS / FSR / supersampling: the effects are drawn on a copy of the camera's picture ({size.x}x{size.y}) and put back");
            }
            return plain500;
        }

        private static void LensPictureDone500(CommandBuffer buffer)
        {
            if (!plainOpen500) return;
            plainOpen500 = false;
            buffer.Blit(new RenderTargetIdentifier(plain500), plainTarget500);
            buffer.SetRenderTarget(plainTarget500);
        }

        private const int depthMode500 = 1;
        private const float depthJitterX500 = 1f, depthJitterY500 = 1f;
        private static readonly int DepthSrcId = Shader.PropertyToID("_SgDepthSrc");

        internal static Vector2Int cameraDepthSize500;
        private static bool notedDepthSize;

        private static RenderTexture DepthAtSize(CommandBuffer buffer, RenderTexture target, Camera camera = null)
        {
            int width = target.width, height = target.height;
            if (depth500 == null || !depth500.IsCreated() || depth500.width != width || depth500.height != height)
            {
                if (depth500 != null) { depth500.Release(); UnityEngine.Object.Destroy(depth500); }
                depth500 = new RenderTexture(width, height, 24, RenderTextureFormat.Depth)
                {
                    name = "Scope Lens Depth (5.0)",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                depth500.Create();
            }
            buffer.SetRenderTarget(new RenderTargetIdentifier(depth500));

            float jx = 0f, jy = 0f;
            Vector4 src = Vector4.zero;
            if (camera != null && depthMode500 >= 1)
            {
                Matrix4x4 jittered = camera.projectionMatrix, steady = camera.nonJitteredProjectionMatrix;
                jx = -0.5f * (jittered.m02 - steady.m02) * depthJitterX500;
                jy = -0.5f * (jittered.m12 - steady.m12) * depthJitterY500;
                if (depthMode500 >= 2)
                {
                    if (cameraDepthSize500.x > 0 && cameraDepthSize500.y > 0)
                        src = new Vector4(cameraDepthSize500.x, cameraDepthSize500.y, 1f / cameraDepthSize500.x, 1f / cameraDepthSize500.y);
                }
                if (!notedDepthSize)
                {
                    notedDepthSize = true;
                    Plugin.Log.LogInfo($"[ScopeLens][5.0] depth for the sight body: the camera renders at {cameraDepthSize500.x}x{cameraDepthSize500.y} " +
                        $"(0x0 = not known yet), read at the picture's {width}x{height}, shifted by this frame's jitter ({jx * width:0.00}, {jy * height:0.00} px now)" +
                        (src.x > 0f ? ", 4 nearest blended" : ""));
                }
            }
            buffer.SetGlobalVector(DepthSizeId, new Vector4(1f / width, 1f / height, jx, jy));
            buffer.SetGlobalVector(DepthSrcId, src);
            buffer.SetGlobalVector(SoftJitterId, new Vector4(jx, jy, 0f, 0f));
            buffer.DrawProcedural(Matrix4x4.identity, material, DepthCopyPass, MeshTopology.Triangles, 3);
            return depth500;
        }
    }
}
