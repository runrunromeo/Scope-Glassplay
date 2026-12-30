using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const int ArmMaskPass = 47, ArmKeepPass = 48, ArmFusePass = 49;

        private const float FrontHold = 120f, FrontFade = 5f, ArmMemoryHold = 2f, ArmMemoryFade = 1f;

        private const float MemTurn = 0.1f, MemRoll = 0.1f, MemZoom = 0.04f, MemWalk = 0.2f;

        private const float MemPause = 2f;

        private static readonly int ArmMaskTexId = Shader.PropertyToID("_SgArmMask"), MemColorId = Shader.PropertyToID("_SgMemColor"),
            MemDataId = Shader.PropertyToID("_SgMemData"), MemDotDepthId = Shader.PropertyToID("_SgMemDotDepth"), MemSunMaskId = Shader.PropertyToID("_SgMemSunMask"),
            NowRaysId = Shader.PropertyToID("_SgNowRays"), NowPlaceId = Shader.PropertyToID("_SgNowPlace"),
            MemRaysId = Shader.PropertyToID("_SgMemRays"), MemPlaceId = Shader.PropertyToID("_SgMemPlace"),
            MemInfoId = Shader.PropertyToID("_SgMemInfo"), MemHoldId = Shader.PropertyToID("_SgMemHold"), MemSizeId = Shader.PropertyToID("_SgMemSize"),
            LightSrcOnId = Shader.PropertyToID("_SgLightSrcOn"), ArmLightSrcId = Shader.PropertyToID("_SgLightSrc"), ArmLightDistId = Shader.PropertyToID("_SgLightDist");

        private static RenderTexture armMask, armFused, armFusedData;
        private static readonly RenderTexture[] armMemColour = new RenderTexture[2], armMemData = new RenderTexture[2];
        private static readonly Il2CppStructArray<RenderTargetIdentifier>[] armMemTargets = new Il2CppStructArray<RenderTargetIdentifier>[2];
        private static Il2CppStructArray<RenderTargetIdentifier> armFusedTargets;
        private static int armMemCurrent, armMemFrame = -10;
        private static float armMemClock, armMemTime;
        private static MemView armMemView;
        private static bool armMemFailed, notedArmMemory, notedArmMemoryDepth;

        private struct MemView
        {
            public float Ex, Ey, Ez, Rx, Ry, Rz, Ux, Uy, Uz, Fx, Fy, Fz, M00, M02, M11, M12;

            public static MemView Of(Camera camera)
            {
                Matrix4x4 w = camera.worldToCameraMatrix, p = GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true);
                Vector3 eye = camera.transform.position;
                return new MemView
                {
                    Ex = eye.x, Ey = eye.y, Ez = eye.z, Rx = w.m00, Ry = w.m01, Rz = w.m02, Ux = w.m10, Uy = w.m11, Uz = w.m12,
                    Fx = -w.m20, Fy = -w.m21, Fz = -w.m22, M00 = p.m00, M02 = p.m02, M11 = p.m11, M12 = p.m12,
                };
            }

            public Matrix4x4 Rays(in MemView from)
            {
                float a = (M02 - 1f) / M00, b = (1f + M12) / M11, x = 2f / M00, y = -2f / M11;
                var m = new Matrix4x4();
                m.m00 = Fx + Rx * a + Ux * b; m.m01 = Fy + Ry * a + Uy * b; m.m02 = Fz + Rz * a + Uz * b;
                m.m10 = Rx * x; m.m11 = Ry * x; m.m12 = Rz * x;
                m.m20 = Ux * y; m.m21 = Uy * y; m.m22 = Uz * y;
                m.m30 = Ex - from.Ex; m.m31 = Ey - from.Ey; m.m32 = Ez - from.Ez;
                return m;
            }

            public Matrix4x4 Place()
            {
                float x = M00 * 0.5f, y = -M11 * 0.5f;
                var m = new Matrix4x4();
                m.m00 = Rx * x; m.m01 = Ry * x; m.m02 = Rz * x; m.m03 = (1f - M02) * 0.5f;
                m.m10 = Ux * y; m.m11 = Uy * y; m.m12 = Uz * y; m.m13 = (1f + M12) * 0.5f;
                m.m20 = Fx; m.m21 = Fy; m.m22 = Fz;
                return m;
            }

            public bool FarFrom(in MemView other)
            {
                float deep = Fx * other.Fx + Fy * other.Fy + Fz * other.Fz;
                if (deep <= 0.1f) return true;
                float across = (Fx * other.Rx + Fy * other.Ry + Fz * other.Rz) / deep * other.M00 * 0.5f;
                float down = (Fx * other.Ux + Fy * other.Uy + Fz * other.Uz) / deep * other.M11 * 0.5f;
                float roll = Rx * other.Ux + Ry * other.Uy + Rz * other.Uz, zoom = M00 / other.M00 - 1f;
                float x = Ex - other.Ex, y = Ey - other.Ey, z = Ez - other.Ez;
                return Math.Abs(across) > MemTurn || Math.Abs(down) > MemTurn || Math.Abs(roll) > MemRoll || Math.Abs(zoom) > MemZoom ||
                    x * x + y * y + z * z > MemWalk * MemWalk;
            }
        }

        private static void RecordArmMemory(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target, float drawWide, RenderTargetIdentifier glassDepth)
        {
            command.SetGlobalFloat(LightSrcOnId, 0f);
            if (armMemFailed || copy == null || material == null || material.passCount <= ArmFusePass) return;
            try
            {
                if (camera.actualRenderingPath != RenderingPath.DeferredShading && (camera.depthTextureMode & DepthTextureMode.Depth) == 0)
                {
                    if (!notedArmMemoryDepth)
                    {
                        notedArmMemoryDepth = true;
                        Plugin.Log.LogInfo($"[ScopeLens][red dot] the camera '{camera.name}' keeps no distances: a light hidden behind the gun or a hand stops counting for the red dot effects");
                    }
                    return;
                }
                EnsureArmMemory(target);
                MemView now = MemView.Of(camera);
                command.SetGlobalMatrix(NowRaysId, now.Rays(now));
                command.SetGlobalMatrix(NowPlaceId, now.Place());
                command.SetGlobalVector(MemHoldId, new Vector4(FrontHold, FrontFade, ArmMemoryHold, ArmMemoryFade));
                command.SetGlobalVector(MemSizeId, new Vector4(armMemColour[0].width, armMemColour[0].height, 1f / armMemColour[0].width, 1f / armMemColour[0].height));
                bool sun = SunMainFresh();
                if (sun) command.SetGlobalTexture(MemSunMaskId, sunMain);

                if (armMemFrame != Time.frameCount)
                {
                    command.SetRenderTarget(new RenderTargetIdentifier(armMask));
                    command.ClearRenderTarget(false, true, Color.clear);
                    if (!armsFailed && armRenderers.Count > 0)
                    {
                        command.SetGlobalFloat(DotWideId, 1f);
                        foreach (SkinnedMeshRenderer r in armRenderers)
                        {
                            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sharedMesh == null) continue;
                            for (int s = 0; s < r.sharedMesh.subMeshCount; s++) command.DrawRenderer(r, material, s, ArmMaskPass);
                        }
                        command.SetGlobalFloat(DotWideId, drawWide);
                    }
                    float pause = Time.unscaledTime - armMemTime, passed = Mathf.Clamp(pause, 0f, 0.25f);
                    armMemTime = Time.unscaledTime;
                    armMemClock += Mathf.Clamp(pause, 0f, MemPause);
                    int read = armMemCurrent, write = 1 - armMemCurrent;
                    float how = armMemFrame < 0 || pause > MemPause ? 2f : now.FarFrom(armMemView) ? 1f : 0f;
                    command.SetGlobalVector(MemInfoId, new Vector4(armMemClock, passed, how, sun ? 1f : 0f));
                    MemView kept = how > 1.5f ? now : armMemView;
                    command.SetGlobalMatrix(MemRaysId, kept.Rays(now));
                    command.SetGlobalMatrix(MemPlaceId, kept.Place());
                    command.SetGlobalTexture(MemColorId, armMemColour[read]);
                    command.SetGlobalTexture(MemDataId, armMemData[read]);
                    command.SetRenderTarget(armMemTargets[write], new RenderTargetIdentifier(armMemColour[write]));
                    command.DrawProcedural(Matrix4x4.identity, material, ArmKeepPass, MeshTopology.Triangles, 3);
                    if (how > 0.5f) armMemView = now;
                    armMemCurrent = write;
                    armMemFrame = Time.frameCount;
                }

                command.SetGlobalVector(MemInfoId, new Vector4(armMemClock, 0f, 0f, sun ? 1f : 0f));
                command.SetGlobalMatrix(MemRaysId, armMemView.Rays(now));
                command.SetGlobalMatrix(MemPlaceId, armMemView.Place());
                command.SetGlobalTexture(ArmMaskTexId, armMask);
                command.SetGlobalTexture(MemColorId, armMemColour[armMemCurrent]);
                command.SetGlobalTexture(MemDataId, armMemData[armMemCurrent]);
                command.SetGlobalTexture(MemDotDepthId, glassDepth);
                command.SetRenderTarget(armFusedTargets, new RenderTargetIdentifier(armFused));
                command.DrawProcedural(Matrix4x4.identity, material, ArmFusePass, MeshTopology.Triangles, 3);
                command.GenerateMips(armFused);
                command.SetRenderTarget(new RenderTargetIdentifier(target));
                command.SetGlobalTexture(ArmLightSrcId, armFused);
                command.SetGlobalTexture(ArmLightDistId, armFusedData);
                command.SetGlobalFloat(LightSrcOnId, 1f);
                if (!notedArmMemory)
                {
                    notedArmMemory = true;
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] lights hidden behind the gun or a hand keep counting for the red dot effects while they stay inside the glass " +
                        $"(kept up to {FrontHold:0} s; behind a hand beyond the glass {ArmMemoryHold:0} s); picture {target.width}x{target.height}, memory {armMemColour[0].width}x{armMemColour[0].height}");
                }
            }
            catch (Exception error)
            {
                armMemFailed = true;
                command.SetGlobalFloat(LightSrcOnId, 0f);
                command.SetRenderTarget(new RenderTargetIdentifier(target));
                Plugin.Log.LogWarning($"[ScopeLens][red dot] the picture behind the gun and the arms is not kept ({error.GetType().Name}: {error.Message}); " +
                    "a light they hide no longer counts for the red dot effects");
            }
        }

        private static void EnsureArmMemory(RenderTexture target)
        {
            EnsureFused(target);
            if (armMask != null && armMask.width == target.width && armMask.height == target.height && armFusedData.IsCreated() && armMask.IsCreated() &&
                armMemColour[0].IsCreated() && armMemColour[1].IsCreated() && armMemData[0].IsCreated() && armMemData[1].IsCreated()) return;
            ReleaseArmMemory();
            int w = target.width, h = target.height, halfW = Math.Max((w + 1) / 2, 1), halfH = Math.Max((h + 1) / 2, 1);
            armMask = MemTexture("Scope Lens Arm Mask", w, h, RenderTextureFormat.R8, FilterMode.Point, false);
            armFusedData = MemTexture("Scope Lens Distances With The Hidden Ones", w, h, RenderTextureFormat.RGHalf, FilterMode.Point, false);
            for (int i = 0; i < 2; i++)
            {
                armMemColour[i] = MemTexture("Scope Lens Memory " + i, halfW, halfH, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear, false);
                armMemData[i] = MemTexture("Scope Lens Memory Data " + i, halfW, halfH, RenderTextureFormat.ARGBFloat, FilterMode.Point, false);
                armMemTargets[i] = new[] { new RenderTargetIdentifier(armMemColour[i]), new RenderTargetIdentifier(armMemData[i]) };
            }
            armFusedTargets = new[] { new RenderTargetIdentifier(armFused), new RenderTargetIdentifier(armFusedData) };
            armMemFrame = -10;
        }

        private static void EnsureFused(RenderTexture target)
        {
            if (armFused != null && armFused.width == target.width && armFused.height == target.height && armFused.IsCreated()) return;
            DropMemory(ref armFused);
            armFused = MemTexture("Scope Lens Lights With The Hidden Ones", target.width, target.height, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, true);
            DropMemory(ref armMask);
        }

        private static RenderTexture MemTexture(string name, int width, int height, RenderTextureFormat format, FilterMode filter, bool mips)
        {
            var like = new RenderTextureDescriptor(width, height, format, 0) { useMipMap = mips, autoGenerateMips = false, msaaSamples = 1, sRGB = false };
            if (mips) like.mipCount = -1;
            var t = new RenderTexture(like) { name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.Create();
            return t;
        }

        private static void ReleaseArmMemory()
        {
            DropMemory(ref armMask);
            DropMemory(ref armFusedData);
            for (int i = 0; i < 2; i++)
            {
                DropMemory(ref armMemColour[i]);
                DropMemory(ref armMemData[i]);
            }
        }

        private static void DropMemory(ref RenderTexture t)
        {
            if (t == null) return;
            t.Release();
            Object.Destroy(t);
            t = null;
        }
    }
}
