using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const int FarPass = 40, ScopeDistancePass = 41;
        private static readonly int FarId = Shader.PropertyToID("_ScopeLensFar"), FarAId = Shader.PropertyToID("_SgFarA"),
            FarBId = Shader.PropertyToID("_SgFarB"), FarModeId = Shader.PropertyToID("_SgFarMode"),
            FarFadeId = Shader.PropertyToID("_FarFade"), FarSizeId = Shader.PropertyToID("_SgFarSize");
        private const string DistanceSample = "Scope Lens Effects (distance)";

        private const float FarReach = 0.06f;
        private static RenderTexture farMap, scopeDistance;
        private static CommandBuffer farBuffer;
        private static Camera farCamera;
        private static int farWantedFrame = -100, scopeDistanceFrame = -100;
        private static bool farHooked, farFailed, farTempA, farTempB;
        private static bool farSunUsed;
#pragma warning disable CS0414
        private static bool farOn;
#pragma warning restore CS0414

        private enum FarNote { NoDepth, NoDepthPip, ScopeWait, FtoNone, FtoSize, NativeNone, ScopeDepth, OnMain, OnFto, OnScope, OnRaw, RawNone }

        private static readonly int RawId = Shader.PropertyToID("_SgRaw"), RawInfoId = Shader.PropertyToID("_SgRawInfo"),
            RawTempId = Shader.PropertyToID("_SgRawTemp");
        private static RenderTexture scopeRaw;
        private static int scopeRawFrame = -100;
        private static bool farTempRaw;

        private static bool RawWanted() =>
            (Settings.LightBeforeDlss == null || Settings.LightBeforeDlss.Value) && FtoCompat.LockedThisFrame;

        private static void RecordRawFto(CommandBuffer command, Renderer lens, RenderTexture target, int id)
        {
            if (!RawWanted()) return;
            bool fresh = scopeRaw != null && scopeRaw.IsCreated() && Time.frameCount - scopeRawFrame <= 1 &&
                scopeDistance != null && scopeRaw.width == scopeDistance.width && scopeRaw.height == scopeDistance.height;
            if (!fresh)
            {
                if (FarNew(FarNote.RawNone, id))
                    NoteFar($"lens '{lens.name}' with FuckTheseOptics: the scope camera's own picture not copied yet " +
                        $"({(scopeRaw == null ? "none" : (Time.frameCount - scopeRawFrame) + " frames old")}): lights not checked against it this frame");
                return;
            }

            var desc = new RenderTextureDescriptor(target.width, target.height, RenderTextureFormat.ARGBHalf, 0)
            {
                useMipMap = true,
                autoGenerateMips = false,
                sRGB = false,
            };
            command.GetTemporaryRT(RawTempId, desc, FilterMode.Trilinear);
            farTempRaw = true;
            command.SetRenderTarget(new RenderTargetIdentifier(RawTempId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetGlobalTexture(FtoReticleBaseId, scopeRaw);
            command.DrawRenderer(lens, material, 0, FtoReticlePass);
            command.GenerateMips(new RenderTargetIdentifier(RawTempId));
            command.SetGlobalTexture(RawId, new RenderTargetIdentifier(RawTempId));
            command.SetGlobalVector(RawInfoId, new Vector4(1f, 0f, 0f, 0f));
            if (FarNew(FarNote.OnRaw, id))
                NoteFar($"lens '{lens.name}' with FuckTheseOptics: lights checked against the scope camera's own picture before TAA / DLSS " +
                    $"({scopeRaw.width}x{scopeRaw.height}, laid like its picture): only light that is in it counts");
        }
        private static readonly HashSet<long> notedFar = new HashSet<long>();

        private static bool FarNew(FarNote kind, int id) => notedFar.Count <= 60 && notedFar.Add((long)id * 16 + (int)kind);

        private static void NoteFar(string text) => Plugin.Log.LogInfo("[ScopeLens][far light fade] " + text);

        private static void FailFar(Exception error)
        {
            if (farFailed) return;
            farFailed = true;
            if (farBuffer != null) farBuffer.Clear();
            Plugin.Log.LogWarning($"[ScopeLens] Far Light Fade turned off for this session ({error.GetType().Name}: {error.Message}); " +
                "the other effects carry on, every light counts fully");
        }

        private static void RecordFar(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target)
        {
            farOn = false;
            farSunUsed = false;
            command.SetGlobalVector(FarFadeId, Vector4.zero);
            command.SetGlobalVector(RawInfoId, Vector4.zero);
            command.SetGlobalVector(SunInfoId, Vector4.zero);

            ClearSparks(command);
            if (farFailed || Settings.FarLightFade == null) return;
            try
            {
                bool mainDepth = Settings.RedDotActive;
                string source = "red dots";

                Vector4 sunInfo = Vector4.zero;
                bool sunUse = Settings.GhostSkySplit && (Settings.Ghost1Now > 0f || Settings.Ghost2Now > 0f || Settings.Ghost3Now > 0f) && SunWanted(camera);
                FarNote noDepth = FarNote.NoDepth;
                if (noPipMesh != null) { mainDepth = true; source = "PiP Disabler"; noDepth = FarNote.NoDepthPip; }
                float mode;

                string what = null;
                int id = lens.GetInstanceID();
                if (mainDepth)
                {
                    bool depth = (camera.depthTextureMode & DepthTextureMode.Depth) != 0 || camera.actualRenderingPath == RenderingPath.DeferredShading;
                    if (!depth)
                    {
                        if (FarNew(noDepth, 0))
                            NoteFar($"{source}: the camera '{camera.name}' keeps no depth ({camera.actualRenderingPath}, {camera.depthTextureMode}): " +
                                "every light counts fully on red dots");
                        return;
                    }
                    mode = 2f;
                    if (FarNew(FarNote.OnMain, id)) what = $"{source}: distances from the camera '{camera.name}' depth ({camera.actualRenderingPath})";
                    if (sunUse && SunMainFresh()) { command.SetGlobalTexture(SunMainId, sunMain); sunInfo.x = 1f; }
                    RecordSparksOnScreen(command, camera, target, noPipMesh != null ? "PiP Disabler view" : "red dot");
                }
                else
                {
                    farWantedFrame = Time.frameCount;
                    EnsureRetrice();
                    EnsureFarHook();
                    if (scopeCamera500 == null) FindScopeCamera500(lens);
                    bool fresh = scopeDistance != null && scopeDistance.IsCreated() && Time.frameCount - scopeDistanceFrame <= 2;
                    if (!fresh)
                    {
                        if (FarNew(FarNote.ScopeWait, id))
                            NoteFar($"lens '{lens.name}' on '{ScopeName(lens)}': no distance picture from the scope camera yet " +
                                $"(camera {(FarCamera() != null ? "'" + FarCamera().name + "'" : "not found")}, picture " +
                                $"{(scopeDistance == null ? "none" : (Time.frameCount - scopeDistanceFrame) + " frames old")}): every light counts fully until it comes");
                        return;
                    }
                    if (FtoCompat.LockedThisFrame)
                    {
                        if (!FtoCompat.TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out _))
                        {
                            if (FarNew(FarNote.FtoNone, id))
                                NoteFar($"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: its picture placement not read ({FtoCompat.ReticleWhy()}): every light counts fully");
                            return;
                        }
                        if (Mathf.Abs(scopeDistance.width - parameters.x) > 0.5f || Mathf.Abs(scopeDistance.height - parameters.x) > 0.5f || parameters.z <= 0f)
                        {
                            if (FarNew(FarNote.FtoSize, id))
                                NoteFar($"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: distance picture {scopeDistance.width}x{scopeDistance.height}, " +
                                    $"its picture {parameters.x:0} px, fade {parameters.z:0.00}: not the same, every light counts fully");
                            return;
                        }
                        command.GetTemporaryRT(FarAId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear);
                        farTempA = true;
                        command.SetRenderTarget(new RenderTargetIdentifier(FarAId));
                        command.ClearRenderTarget(false, true, Color.clear);
                        command.SetGlobalVector(FtoS0Id, s0);
                        command.SetGlobalVector(FtoFrameId, frame);
                        command.SetGlobalVector(FtoParamsId, new Vector4(parameters.x, parameters.y, 1f, parameters.w));
                        command.SetGlobalVector(FtoModeId, new Vector4(1f, 0f, 0f, 0f));
                        command.SetGlobalTexture(FtoReticleBaseId, scopeDistance);
                        command.DrawRenderer(lens, material, 0, FtoReticlePass);

                        RecordSparksFto(command, lens, target);

                        RecordRawFto(command, lens, target, id);
                        command.SetGlobalVector(FtoParamsId, parameters);
                        mode = 1f;
                        if (FarNew(FarNote.OnFto, id))
                            what = $"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: distances from the scope camera '{retriceCamera.name}' " +
                                $"({retriceCamera.actualRenderingPath}), laid like its picture ({parameters.x:0} px)";
                    }
                    else
                    {
                        if (!ScopeFar500(command, lens, camera, target, id, sunUse, ref sunInfo, out string farWhat)) return;
                        mode = 0f;
                        what = farWhat;
                    }
                    command.SetGlobalTexture(FarAId, new RenderTargetIdentifier(FarAId));
                }
                EnsureFarMap(target);
                float reach = Mathf.Max(2f, LensPixels(lens, camera, target) * FarReach);
                command.SetGlobalVector(FarModeId, new Vector4(mode, reach, mode == 0f && farUseBlack ? 1f : 0f, 0f));
                command.SetRenderTarget(farMap);
                command.ClearRenderTarget(false, true, Color.clear);
                command.SetGlobalVector(SunInfoId, sunInfo);
                farSunUsed = sunInfo.x > 0.5f || sunInfo.y > 0.5f;
                DrawLensPass(command, lens, FarPass);
                command.SetGlobalTexture(FarId, farMap);
                float start = Mathf.Clamp(Settings.FarLightFade.Value, 0f, 100f);
                command.SetGlobalVector(FarFadeId, new Vector4(1f, start, 0f, 0f));
                farOn = true;
                if (what != null) NoteFar(what + $"; full effect up to {start:0} m, none from {2f * start:0} m");
            }
            catch (Exception error) { FailFar(error); }
        }

        private static void ReleaseFar(CommandBuffer command)
        {
            if (farTempA) command.ReleaseTemporaryRT(FarAId);
            if (farTempB) command.ReleaseTemporaryRT(FarBId);
            if (farTempRaw) command.ReleaseTemporaryRT(RawTempId);
            if (farUseBlack) command.ReleaseTemporaryRT(FarBlackId);
            farUseBlack = false;
            if (farTempSun) command.ReleaseTemporaryRT(FarSunId);
            farTempSun = false;
            farTempA = farTempB = farTempRaw = false;
            command.SetGlobalVector(FarFadeId, Vector4.zero);
            command.SetGlobalVector(RawInfoId, Vector4.zero);
            ReleaseSparks(command);
        }

        private static void EnsureFarMap(RenderTexture target)
        {
            if (farMap != null && farMap.IsCreated() && farMap.width == target.width && farMap.height == target.height) return;
            if (farMap != null) { farMap.Release(); Object.Destroy(farMap); }
            farMap = new RenderTexture(target.width, target.height, 0, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear)
            {
                name = "Scope Lens Far Light Distance",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave,
            };
            farMap.Create();
        }

        private static void EnsureFarHook()
        {
            if (farHooked) return;
            farHooked = true;
            CameraEvents500.PreCull += FarPreCull;
            CameraEvents500.PreRender += FarPreRender;
            CameraEvents500.PostRender += MuzzleGlow.AfterRender;
        }

        private static bool sparkPending;
        private static int sparkPendingW, sparkPendingH;

        private static void FarPreRender(Camera camera)
        {
            if (!sparkPending || farFailed || camera == null || !IsFarCamera(camera) || farBuffer == null) return;
            sparkPending = false;
            try
            {
                RecordScopeSparks(camera, sparkPendingW, sparkPendingH);
            }
            catch (Exception error) { Sparks.Fail(error); }
        }

        private static void FarPreCull(Camera camera)
        {
            if (farFailed || camera == null || !IsFarCamera(camera)) return;
            try
            {
                if (farCamera != camera)
                {
                    if (farCamera != null && farBuffer != null) farCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, farBuffer);
                    if (farBuffer == null) farBuffer = new CommandBuffer { name = "Scope Lens Effects: scope distance picture" };
                    farBuffer.Clear();
                    camera.AddCommandBuffer(CameraEvent.AfterEverything, farBuffer);
                    farCamera = camera;
                }
                farBuffer.Clear();
                sparkPending = false;
                if (material == null || !Plugin.On || Disabled || Time.frameCount - farWantedFrame > 2) return;

                try
                {
                    if (Sparks.Wanted()) MuzzleGlow.Dim(camera, Sparks.Lever);
                    else MuzzleGlow.Restore();
                }
                catch (Exception error) { MuzzleGlow.Restore(); Sparks.Fail(error); }
                if (camera.actualRenderingPath != RenderingPath.DeferredShading && (camera.depthTextureMode & DepthTextureMode.Depth) == 0)
                {
                    camera.depthTextureMode |= DepthTextureMode.Depth;
                    if (FarNew(FarNote.ScopeDepth, camera.GetInstanceID()))
                        NoteFar($"scope camera '{camera.name}' ({camera.actualRenderingPath}) kept no depth: asked to keep it");
                }

                Texture camTex = camera.targetTexture;
                const RenderTextureFormat distanceFormat = RenderTextureFormat.ARGBHalf;
                int width = camTex != null ? camTex.width : camera.pixelWidth, height = camTex != null ? camTex.height : camera.pixelHeight;
                if (width <= 0 || height <= 0) return;
                if (scopeDistance == null || scopeDistance.width != width || scopeDistance.height != height || !scopeDistance.IsCreated())
                {
                    if (scopeDistance != null) { scopeDistance.Release(); Object.Destroy(scopeDistance); }
                    scopeDistance = new RenderTexture(width, height, 0, distanceFormat, RenderTextureReadWrite.Linear)
                    {
                        name = "Scope Lens Scope Distance",
                        filterMode = FilterMode.Point,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    scopeDistance.Create();
                }
                farBuffer.BeginSample(DistanceSample);

                if (RawWanted())
                {
                    if (scopeRaw == null || scopeRaw.width != width || scopeRaw.height != height || !scopeRaw.IsCreated())
                    {
                        if (scopeRaw != null) { scopeRaw.Release(); Object.Destroy(scopeRaw); }
                        scopeRaw = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                        {
                            name = "Scope Lens Scope Picture Before Upscaler",
                            filterMode = FilterMode.Point,
                            hideFlags = HideFlags.HideAndDontSave,
                        };
                        scopeRaw.Create();
                    }
                    farBuffer.Blit(BuiltinRenderTextureType.CameraTarget, scopeRaw);
                    scopeRawFrame = Time.frameCount;
                }
                farBuffer.SetRenderTarget(scopeDistance);
                farBuffer.SetGlobalVector(FarSizeId, new Vector4(1f / width, 1f / height, width, height));
                farBuffer.DrawProcedural(Matrix4x4.identity, material, ScopeDistancePass, MeshTopology.Triangles, 3);

                if (Time.frameCount - sunWantedFrame <= 2 && sunScope != null && sunScope.IsCreated())
                {
                    if (scopeSunGrey == null || scopeSunGrey.width != width || scopeSunGrey.height != height || !scopeSunGrey.IsCreated())
                    {
                        if (scopeSunGrey != null) { scopeSunGrey.Release(); Object.Destroy(scopeSunGrey); }
                        scopeSunGrey = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                        {
                            name = "Scope Lens Scope Sun Mask (grey)",
                            filterMode = FilterMode.Point,
                            hideFlags = HideFlags.HideAndDontSave,
                        };
                        scopeSunGrey.Create();
                    }
                    farBuffer.SetRenderTarget(scopeSunGrey);
                    farBuffer.SetGlobalTexture(SunSrcId, sunScope);
                    farBuffer.SetGlobalVector(SunPassId, new Vector4(1f, 0f, 0f, 0f));
                    farBuffer.DrawProcedural(Matrix4x4.identity, material, ScopeDistancePass, MeshTopology.Triangles, 3);
                    farBuffer.SetGlobalVector(SunPassId, Vector4.zero);
                    scopeSunGreyFrame = Time.frameCount;
                }

                sparkScopeCount = 0;
                sparkScopeAlive = 0;
                sparkPending = Sparks.Wanted();
                sparkPendingW = width;
                sparkPendingH = height;
                farBuffer.EndSample(DistanceSample);
                scopeDistanceFrame = Time.frameCount;
            }
            catch (Exception error) { FailFar(error); }
        }

        private static Camera FarCamera()
        {
            return scopeCamera500;
        }

        private static bool IsFarCamera(Camera camera)
        {
            return IsScopeCamera500(camera);
        }

        private static Camera scopeCamera500;
        private static int scopeCameraId500;
        private static float nextScopeCameraSearch500;
        private static bool notedScopeSearch500, farUseBlack;
        private static readonly int FarBlackId = Shader.PropertyToID("_SgFarBlack");

        private static bool IsScopeCamera500(Camera camera) => scopeCamera500 != null && camera.GetInstanceID() == scopeCameraId500;
        private static RenderTexture scopeSunGrey;
        private static int scopeSunGreyFrame = -100;
        private static bool farTempSun;

        private static void FindScopeCamera500(Renderer lens)
        {
            if (Time.unscaledTime < nextScopeCameraSearch500) return;
            nextScopeCameraSearch500 = Time.unscaledTime + 2f;
            Texture picture = Shader.GetGlobalTexture(CamTexId);
            var seen = new System.Text.StringBuilder();
            foreach (Camera c in Camera.allCameras)
            {
                if (c == null) continue;
                RenderTexture rt = c.targetTexture;
                if (seen.Length < 700) seen.Append($" '{c.name}' {(rt != null ? "-> '" + rt.name + "' " + rt.width + "x" + rt.height : "-> screen")};");
                if (rt == null || picture == null || rt.GetInstanceID() != picture.GetInstanceID()) continue;
                scopeCamera500 = c;
                scopeCameraId500 = c.GetInstanceID();
                NoteFar($"5.0 scope camera '{c.name}' ({c.actualRenderingPath}, depth texture {c.depthTextureMode}): its picture '{rt.name}' {rt.width}x{rt.height} " +
                    "is the lens's _CamTex; its depth becomes the scope distance picture");
                return;
            }
            if (!notedScopeSearch500)
            {
                notedScopeSearch500 = true;
                NoteFar($"5.0: no camera draws the lens's picture _CamTex ({(picture != null ? "'" + picture.name + "' " + picture.width + "x" + picture.height : "not set")}) " +
                    $"while aiming '{lens.name}' (looked again every 2 s); cameras that are on:{(seen.Length > 0 ? seen.ToString() : " none")}");
            }
        }

        private static bool ScopeFar500(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target, int id, bool sunUse, ref Vector4 sunInfo, out string what)
        {
            what = null;
            farUseBlack = false;
            Material game = gameLensMaterial500;
            Texture camTex = Shader.GetGlobalTexture(CamTexId);
            if (game == null || camTex == null || game.passCount < 2)
            {
                if (FarNew(FarNote.NativeNone, id))
                    NoteFar($"lens '{lens.name}' on '{ScopeName(lens)}': the game's lens material {(game == null ? "not found" : game.passCount + " passes")}, its picture _CamTex " +
                        $"{(camTex == null ? "not set" : "set")}: every light counts fully");
                return false;
            }
            int last = Mathf.Min(game.passCount - 1, 3);
            command.GetTemporaryRT(FarAId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            command.GetTemporaryRT(FarBId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            command.GetTemporaryRT(FarBlackId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            farTempA = farTempB = farUseBlack = true;
            command.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.nonJitteredProjectionMatrix);
            DrawLensWith500(command, lens, game, last, FarAId, scopeDistance);
            DrawLensWith500(command, lens, game, last, FarBId, Texture2D.whiteTexture);
            DrawLensWith500(command, lens, game, last, FarBlackId, Texture2D.blackTexture);

            if (sunUse && scopeSunGrey != null && scopeSunGrey.IsCreated() && Time.frameCount - scopeSunGreyFrame <= 2)
            {
                command.GetTemporaryRT(FarSunId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                farTempSun = true;
                DrawLensWith500(command, lens, game, last, FarSunId, scopeSunGrey);
                command.SetGlobalTexture(FarSunId, new RenderTargetIdentifier(FarSunId));
                sunInfo.y = 1f;
            }

            RecordSparksThroughLens(command, lens, target, game, last);
            command.SetGlobalTexture(CamTexId, camTex);
            command.SetGlobalTexture(FarBId, new RenderTargetIdentifier(FarBId));
            command.SetGlobalTexture(FarBlackId, new RenderTargetIdentifier(FarBlackId));
            if (FarNew(FarNote.OnScope, id))
                what = $"lens '{lens.name}' on '{ScopeName(lens)}': distances from the 5.0 scope camera '{(scopeCamera500 != null ? scopeCamera500.name : "?")}' " +
                    $"(picture {scopeDistance.width}x{scopeDistance.height}), read through the game's lens ('{(game.shader != null ? game.shader.name : game.name)}' passes 1-{last}, " +
                    "on the distance picture, white and black)";
            return true;
        }

        private static readonly int LensCoverageId = Shader.PropertyToID("_ScopeLensCoverage");

        private static void DrawLensWith500(CommandBuffer command, Renderer lens, Material game, int last, int targetId, Texture picture)
        {
            command.SetGlobalTexture(LensCoverageId, Texture2D.whiteTexture);
            command.SetRenderTarget(new RenderTargetIdentifier(targetId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetGlobalTexture(CamTexId, picture);
            for (int pass = 1; pass <= last; pass++) command.DrawRenderer(lens, game, 0, pass);
        }

        private static void ReleaseFarHook()
        {
            if (farHooked) { CameraEvents500.PreCull -= FarPreCull; CameraEvents500.PreRender -= FarPreRender; CameraEvents500.PostRender -= MuzzleGlow.AfterRender; farHooked = false; }
            MuzzleGlow.Clear();
            sparkPending = false;
            if (farCamera != null && farBuffer != null) farCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, farBuffer);
            farCamera = null;
            scopeCamera500 = null;
            if (farBuffer != null) { farBuffer.Release(); farBuffer = null; }
            if (scopeDistance != null) { scopeDistance.Release(); Object.Destroy(scopeDistance); scopeDistance = null; }
            if (scopeRaw != null) { scopeRaw.Release(); Object.Destroy(scopeRaw); scopeRaw = null; }
            ReleaseScopeSparks();
            if (farMap != null) { farMap.Release(); Object.Destroy(farMap); farMap = null; }
        }
    }
}
