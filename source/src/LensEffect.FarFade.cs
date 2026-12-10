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
#pragma warning disable CS0414
        private static bool farOn;
#pragma warning restore CS0414
        private static readonly HashSet<string> notedFar = new HashSet<string>();

        private static void NoteFar(string kind, string text)
        {
            if (notedFar.Count > 60 || !notedFar.Add(kind)) return;
            Plugin.Log.LogInfo("[ScopeLens][far light fade] " + text);
        }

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
            command.SetGlobalVector(FarFadeId, Vector4.zero);
            if (farFailed || Settings.FarLightFade == null) return;
            try
            {
                bool dot = Settings.RedDotActive;
                float mode;
                string what;
                if (dot)
                {
                    bool depth = (camera.depthTextureMode & DepthTextureMode.Depth) != 0 || camera.actualRenderingPath == RenderingPath.DeferredShading;
                    if (!depth)
                    {
                        NoteFar("dot-nodepth", $"red dots: the camera '{camera.name}' keeps no depth ({camera.actualRenderingPath}, {camera.depthTextureMode}): " +
                            "every light counts fully on red dots");
                        return;
                    }
                    mode = 2f;
                    what = $"red dots: distances from the camera '{camera.name}' depth ({camera.actualRenderingPath})";
                }
                else
                {
                    farWantedFrame = Time.frameCount;
                    EnsureRetrice();
                    EnsureFarHook();
                    bool fresh = scopeDistance != null && scopeDistance.IsCreated() && Time.frameCount - scopeDistanceFrame <= 2;
                    if (!fresh)
                    {
                        NoteFar("scope-wait-" + lens.GetInstanceID(), $"lens '{lens.name}' on '{ScopeName(lens)}': no distance picture from the scope camera yet " +
                            $"(camera {(retriceCamera != null ? "'" + retriceCamera.name + "'" : "not found")}, picture " +
                            $"{(scopeDistance == null ? "none" : (Time.frameCount - scopeDistanceFrame) + " frames old")}): every light counts fully until it comes");
                        return;
                    }
                    if (FtoCompat.LockedThisFrame)
                    {
                        if (!FtoCompat.TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out _, out string why))
                        {
                            NoteFar("fto-none-" + lens.GetInstanceID(), $"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: its picture placement not read ({why}): every light counts fully");
                            return;
                        }
                        if (Mathf.Abs(scopeDistance.width - parameters.x) > 0.5f || Mathf.Abs(scopeDistance.height - parameters.x) > 0.5f || parameters.z <= 0f)
                        {
                            NoteFar("fto-size-" + lens.GetInstanceID(), $"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: distance picture {scopeDistance.width}x{scopeDistance.height}, " +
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
                        command.SetGlobalVector(FtoParamsId, parameters);
                        mode = 1f;
                        what = $"lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: distances from the scope camera '{retriceCamera.name}' " +
                            $"({retriceCamera.actualRenderingPath}), laid like its picture ({parameters.x:0} px)";
                    }
                    else
                    {
                        Texture camTex = Shader.GetGlobalTexture(CamTexId);
                        if (nativeMaterial == null || camTex == null)
                        {
                            NoteFar("native-none-" + lens.GetInstanceID(), $"lens '{lens.name}' on '{ScopeName(lens)}': the game's lens material or scope picture not found: every light counts fully");
                            return;
                        }
                        int passes = Mathf.Min(nativeMaterial.passCount, 4);
                        command.GetTemporaryRT(FarAId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                        command.GetTemporaryRT(FarBId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                        farTempA = farTempB = true;
                        command.SetRenderTarget(new RenderTargetIdentifier(FarAId));
                        command.ClearRenderTarget(false, true, Color.clear);
                        command.SetGlobalTexture(CamTexId, scopeDistance);
                        for (int pass = 0; pass < passes; pass++) command.DrawRenderer(lens, nativeMaterial, 0, pass);
                        command.SetRenderTarget(new RenderTargetIdentifier(FarBId));
                        command.ClearRenderTarget(false, true, Color.clear);
                        command.SetGlobalTexture(CamTexId, Texture2D.whiteTexture);
                        for (int pass = 0; pass < passes; pass++) command.DrawRenderer(lens, nativeMaterial, 0, pass);
                        command.SetGlobalTexture(CamTexId, camTex);
                        command.SetGlobalTexture(FarBId, new RenderTargetIdentifier(FarBId));
                        mode = 0f;
                        what = $"lens '{lens.name}' on '{ScopeName(lens)}': distances from the scope camera '{retriceCamera.name}' ({retriceCamera.actualRenderingPath}, " +
                            $"picture {scopeDistance.width}x{scopeDistance.height}), read through the game's lens ({passes} passes)";
                    }
                    command.SetGlobalTexture(FarAId, new RenderTargetIdentifier(FarAId));
                }
                EnsureFarMap(target);
                float reach = Mathf.Max(2f, LensPixels(lens, camera, target) * FarReach);
                command.SetGlobalVector(FarModeId, new Vector4(mode, reach, 0f, 0f));
                command.SetRenderTarget(farMap);
                command.ClearRenderTarget(false, true, Color.clear);
                command.DrawRenderer(lens, material, 0, FarPass);
                command.SetGlobalTexture(FarId, farMap);
                float start = Mathf.Clamp(Settings.FarLightFade.Value, 0f, 100f);
                command.SetGlobalVector(FarFadeId, new Vector4(1f, start, 0f, 0f));
                farOn = true;
                NoteFar((dot ? "dot-on-" : "scope-on-") + lens.GetInstanceID() + "-" + mode, what +
                    $"; full effect up to {start:0} m, none from {2f * start:0} m");
            }
            catch (Exception error) { FailFar(error); }
        }

        private static void ReleaseFar(CommandBuffer command)
        {
            if (farTempA) command.ReleaseTemporaryRT(FarAId);
            if (farTempB) command.ReleaseTemporaryRT(FarBId);
            farTempA = farTempB = false;
            command.SetGlobalVector(FarFadeId, Vector4.zero);
        }

        private static void EnsureFarMap(RenderTexture target)
        {
            if (farMap != null && farMap.IsCreated() && farMap.width == target.width && farMap.height == target.height) return;
            if (farMap != null) { farMap.Release(); Object.Destroy(farMap); }
            farMap = new RenderTexture(target.width, target.height, 0, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear)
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
            Camera.onPreCull += FarPreCull;
        }

        private static void FarPreCull(Camera camera)
        {
            if (farFailed || camera == null || camera != retriceCamera) return;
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
                if (material == null || !Plugin.On || Disabled || Time.frameCount - farWantedFrame > 2) return;
                if (camera.actualRenderingPath != RenderingPath.DeferredShading && (camera.depthTextureMode & DepthTextureMode.Depth) == 0)
                {
                    camera.depthTextureMode |= DepthTextureMode.Depth;
                    NoteFar("scope-depth-" + camera.GetInstanceID(), $"scope camera '{camera.name}' ({camera.actualRenderingPath}) kept no depth: asked to keep it");
                }
                Texture camTex = Shader.GetGlobalTexture(CamTexId);
                int width = camTex != null ? camTex.width : camera.pixelWidth, height = camTex != null ? camTex.height : camera.pixelHeight;
                if (width <= 0 || height <= 0) return;
                if (scopeDistance == null || scopeDistance.width != width || scopeDistance.height != height || !scopeDistance.IsCreated())
                {
                    if (scopeDistance != null) { scopeDistance.Release(); Object.Destroy(scopeDistance); }
                    scopeDistance = new RenderTexture(width, height, 0, RenderTextureFormat.RHalf, RenderTextureReadWrite.Linear)
                    {
                        name = "Scope Lens Scope Distance",
                        filterMode = FilterMode.Point,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    scopeDistance.Create();
                }
                farBuffer.BeginSample(DistanceSample);
                farBuffer.SetRenderTarget(scopeDistance);
                farBuffer.SetGlobalVector(FarSizeId, new Vector4(1f / width, 1f / height, width, height));
                farBuffer.DrawProcedural(Matrix4x4.identity, material, ScopeDistancePass, MeshTopology.Triangles, 3);
                farBuffer.EndSample(DistanceSample);
                scopeDistanceFrame = Time.frameCount;
            }
            catch (Exception error) { FailFar(error); }
        }

        private static void ReleaseFarHook()
        {
            if (farHooked) { Camera.onPreCull -= FarPreCull; farHooked = false; }
            if (farCamera != null && farBuffer != null) farCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, farBuffer);
            farCamera = null;
            if (farBuffer != null) { farBuffer.Release(); farBuffer = null; }
            if (scopeDistance != null) { scopeDistance.Release(); Object.Destroy(scopeDistance); scopeDistance = null; }
            if (farMap != null) { farMap.Release(); Object.Destroy(farMap); farMap = null; }
        }
    }
}
