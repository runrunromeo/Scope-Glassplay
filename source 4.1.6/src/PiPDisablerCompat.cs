using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static class PiPDisablerCompat
    {
        internal const string Id = "com.fiodor.pipdisabler";
        private const string Tag = "[ScopeGlassplay][PiP Disabler] ";
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static ConfigEntry<bool> effects, eyeBox;
        private static Api api;
        private static bool failed;
        private static Renderer lastLens;
        private static MeshFilter lastFilter;
        private static Mesh original;
        private static List<Renderer> housing;
        private static string lastStatus;

        internal sealed class Api
        {
            internal readonly Func<bool> Suppressed, Freelook;
            internal readonly Func<OpticSight> Active;
            internal readonly Func<OpticSight, List<Renderer>> CollectHousing;
            private readonly FieldInfo entries, bodies, renderer, mesh;

            internal Api(Assembly assembly)
            {
                Type life = assembly.GetType("PiPDisabler.ScopeLifecycle", true);
                Type reticle = assembly.GetType("PiPDisabler.ReticleRenderer", true);
                Type look = assembly.GetType("PiPDisabler.FreelookTracker", true);
                Suppressed = Getter<bool>(life, "ShouldSuppressVanillaPiPNow");
                Active = Getter<OpticSight>(life, "get_ActiveOptic");
                Freelook = Getter<bool>(look, "get_IsFreelooking");
                Type transparency = assembly.GetType("PiPDisabler.LensTransparency", true);
                CollectHousing = (Func<OpticSight, List<Renderer>>)Delegate.CreateDelegate(
                    typeof(Func<OpticSight, List<Renderer>>), transparency, "CollectHousingRenderers");
                entries = Field(reticle, "_lensMaskEntries", Static, typeof(IList));
                bodies = Field(reticle, "_occluderMaskRenderers", Static, typeof(List<Renderer>));
                Type entry = entries.FieldType.GetGenericArguments()[0];
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public;
                renderer = Field(entry, "Renderer", instance, typeof(Renderer));
                mesh = Field(entry, "Mesh", instance, typeof(Mesh));
            }

            private static Func<T> Getter<T>(Type type, string name)
            {
                MethodInfo method = type.GetMethod(name, Static, null, Type.EmptyTypes, null);
                if (method == null || method.ReturnType != typeof(T)) throw new MissingMethodException(type.FullName, name);
                return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), method);
            }

            private static FieldInfo Field(Type type, string name, BindingFlags flags, Type required)
            {
                FieldInfo field = type.GetField(name, flags);
                if (field == null || !required.IsAssignableFrom(field.FieldType)) throw new MissingFieldException(type.FullName, name);
                return field;
            }

            internal Mesh Find(Renderer lens)
            {
                var masks = (IList)entries.GetValue(null);
                for (int i = 0; i < masks.Count; i++)
                {
                    object entry = masks[i];
                    if ((Renderer)renderer.GetValue(entry) == lens) return (Mesh)mesh.GetValue(entry);
                }
                return null;
            }

            internal List<Renderer> Bodies => (List<Renderer>)bodies.GetValue(null);
        }

        internal static bool CanDraw => true;

        internal static void Initialize(ConfigFile config, Harmony harmony)
        {
            effects = ReleaseMenu.Toggle(config, "01. General", "PiP Disabler Effects", true,
                "Only with PiP Disabler installed: on a scope it draws without the picture-in-picture view, the lens effects are drawn on its picture too. Off: no effects there (PiP Disabler's own zoom, vignette and reticle stay).", true);
            eyeBox = ReleaseMenu.Toggle(config, "01. General", "PiP Disabler Eye Box", false,
                "Only with PiP Disabler installed: also draw this mod's eye box shadow on its picture. Off: PiP Disabler's own vignette alone, so there is no second dark ring.", true);
            if (!Chainloader.PluginInfos.TryGetValue(Id, out PluginInfo info) || info.Instance == null)
            {
                Plugin.Log.LogInfo(Tag + "PiP Disabler absent. Using standard glass.");
                return;
            }
            try
            {
                api = new Api(info.Instance.GetType().Assembly);
                Plugin.Log.LogInfo(Tag + "connected to PiP Disabler " + info.Metadata.Version + ". Waiting for a No-PiP lens.");
            }
            catch (Exception error) { Fail(error); }
        }

        private static void Fail(Exception error)
        {
            if (failed) return;
            failed = true;
            Plugin.Log.LogError(Tag + "No-PiP effects suspended for this session. Standard glass is still available. " + error);
        }

        private static void ResetLens()
        {
            lastLens = null;
            lastFilter = null;
            original = null;
            housing = null;
            lastStatus = null;
        }

        internal static bool OwnsView(SSAAPropagator ssaa)
        {
            if (api == null) return false;
            try
            {
                if (!api.Suppressed())
                {
                    if (lastLens != null) ResetLens();
                    return false;
                }
                return CameraManager.Exist && CameraManager.Instance.Camera != null &&
                    LensHook.Camera(ssaa) == CameraManager.Instance.Camera;
            }
            catch (Exception error) { api = null; Fail(error); return false; }
        }

        private static void Status(string message)
        {
            if (lastStatus == message) return;
            lastStatus = message;
            Plugin.Log.LogInfo(Tag + message);
        }

        internal static void Record(SSAAPropagator ssaa, CommandBuffer command)
        {
            if (failed || command == null || !effects.Value) return;
            try
            {
                var optic = api.Active();
                if (optic == null || !optic.isActiveAndEnabled || api.Freelook()) { ResetLens(); return; }
                Renderer lens = optic.LensRenderer;
                if (lens == null || !lens.gameObject.activeInHierarchy)
                {
                    if (lastLens != null) ResetLens();
                    Status("waiting for the active lens");
                    return;
                }
                if (lastLens != lens)
                {
                    ResetLens();
                    lastLens = lens;
                    lastFilter = lens.GetComponent<MeshFilter>();
                }

                Mesh live = lastFilter != null ? lastFilter.sharedMesh : (lens as SkinnedMeshRenderer)?.sharedMesh;
                if (!lens.forceRenderingOff || live == null || live.vertexCount != 0)
                {
                    original = null;
                    housing = null;
                    Status("live lens restored, waiting for the next mask");
                    return;
                }

                if (original == null)
                {
                    original = api.Find(lens);
                    if (original != null)
                    {
                        housing = api.Bodies;
                        if (housing.Count == 0) housing = api.CollectHousing(optic);
                        LensEffect.NoPipLensChanged(lens);
                    }
                }
                if (original == null || original.vertexCount == 0 || original.subMeshCount == 0)
                {
                    Status("no matching original lens in the PiP mask");
                    return;
                }
                var targets = LensHook.HdrTargets(ssaa);
                var target = targets != null && targets.Length > 0 ? targets[0] : null;
                if (target == null || !target.IsCreated() || target.antiAliasing > 1 ||
                    SystemInfo.copyTextureSupport == CopyTextureSupport.None)
                {
                    Status("waiting for a copyable HDR target");
                    return;
                }
                string result = LensEffect.RecordNoPip(command, lens, original, housing, LensHook.Camera(ssaa), target, eyeBox.Value);
                if (result != lastStatus)
                {
                    lastStatus = result;
                    Plugin.Log.LogInfo($"{Tag}{result} | {optic.name}/{lens.name} | {original.name} | {target.width}x{target.height}");
                }
            }
            catch (Exception error) { Fail(error); }
        }

        internal static void Release()
        {
            ResetLens();
            api = null;
        }
    }

    internal static partial class LensEffect
    {
        private static Mesh noPipMesh;
        private static readonly int NoPipDepthId = Shader.PropertyToID("_GlassplayPipDepth"), NoPipSceneId = Shader.PropertyToID("_GlassplayPipScene"),
            SceneIsCameraId = Shader.PropertyToID("_SgSceneIsCamera");
        private static List<Renderer> noPipHousingOf;
        private static int noPipHousingCount;
        private static BodyPart[] noPipHousing;

        private static BodyPart[] NoPipHousing(List<Renderer> bodies, Renderer lens)
        {
            if (noPipHousing != null && ReferenceEquals(noPipHousingOf, bodies) && noPipHousingCount == bodies.Count) return noPipHousing;
            var keep = new List<BodyPart>();
            foreach (Renderer part in bodies)
            {
                if (part == null || part == lens || part.shadowCastingMode == ShadowCastingMode.ShadowsOnly || GlassByName(part)) continue;
                var materials = part.sharedMaterials;
                var solid = new List<int>();
                for (int s = 0; s < materials.Length; s++) if (!SeeThrough(materials[s])) solid.Add(s);
                if (solid.Count > 0) keep.Add(new BodyPart { Part = part, SubMeshes = solid.ToArray() });
            }
            noPipHousingOf = bodies;
            noPipHousingCount = bodies.Count;
            return noPipHousing = keep.ToArray();
        }

        internal static void NoPipLensChanged(Renderer lens)
        {
            if (cachedLens == lens && !cachedAllowed) cachedLens = null;
            steadyLens[0] = null;
            noPipHousing = null;
        }

        internal static string RecordNoPip(CommandBuffer command, Renderer lens, Mesh original, List<Renderer> bodies,
            Camera camera, RenderTexture target, bool eyeBox)
        {
            noPipMesh = original;
            try
            {
                if (!Describe(lens)) return "lens excluded or invalid";
                if (!scopeShown.ContainsKey(lens)) RecallScope(lens);
                if (!scopeShown.ContainsKey(lens)) return "no saved glass fit";
                EnsureMaterial();
                EnsureCopy(target);
                ApplyPictureFit(lens);

                vigReady = false;
                UpdateMaterial(lens, camera);
                material.SetVector(VigId, Vector4.zero);
                if (!eyeBox)
                {
                    material.SetVector(ShadowId, Vector4.zero);
                    material.SetVector(TubeId, Vector4.zero);
                }

                command.BeginSample("Glassplay No-PiP");
                command.GetTemporaryRT(NoPipDepthId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
                try
                {
                    command.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
                    command.SetGlobalFloat(DotWideId, 1f);
                    command.CopyTexture(target, 0, 0, copy, 0, 0);
                    command.GenerateMips(copy);

                    var depth = new RenderTargetIdentifier(NoPipDepthId);
                    command.SetRenderTarget(new RenderTargetIdentifier(target), depth);
                    command.ClearRenderTarget(true, false, Color.clear);
                    foreach (BodyPart piece in NoPipHousing(bodies, lens))
                    {
                        Renderer part = piece.Part;
                        if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                        var filter = part.GetComponent<MeshFilter>();
                        Mesh mesh = filter != null ? filter.sharedMesh : (part as SkinnedMeshRenderer)?.sharedMesh;
                        if (mesh == null || mesh.vertexCount == 0) continue;
                        foreach (int s in piece.SubMeshes)
                            if (s < mesh.subMeshCount) command.DrawMesh(mesh, part.localToWorldMatrix, material, s, BodyDepthPass);
                    }

                    DrawLensPass(command, lens, GlassDepthPass);
                    RecordArmMemory(command, lens, camera, target, 1f, depth);

                    bool scene = material.passCount > ScopeHiddenPass &&
                        (camera.actualRenderingPath == RenderingPath.DeferredShading || (camera.depthTextureMode & DepthTextureMode.Depth) != 0);
                    if (scene)
                    {
                        command.GetTemporaryRT(NoPipSceneId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
                        command.SetGlobalFloat(SceneIsCameraId, 1f);
                        command.SetRenderTarget(new RenderTargetIdentifier(bright), new RenderTargetIdentifier(NoPipSceneId));
                        command.DrawProcedural(Matrix4x4.identity, material, ScopeHiddenPass, MeshTopology.Triangles, 3);
                        command.SetGlobalFloat(SceneIsCameraId, 0f);
                    }
                    RecordChain(command, lens, camera, target, depth, null, scene ? new RenderTargetIdentifier(NoPipSceneId) : depth);
                    if (scene) command.ReleaseTemporaryRT(NoPipSceneId);
                }
                finally
                {
                    command.SetRenderTarget(new RenderTargetIdentifier(target));
                    command.ReleaseTemporaryRT(NoPipDepthId);
                    command.EndSample("Glassplay No-PiP");
                }
                return "recorded No-PiP glass";
            }
            finally { noPipMesh = null; }
        }
    }
}
