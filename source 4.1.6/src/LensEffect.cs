using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const string Resource = "ScopeLensEffects.ScopeLens.bundle";
        private const string ShaderName = "ScopeLensEffects/LensDistortion";
        private const float SafeRadius = 0.97f, RimWidth = 0.035f;
        private const float BaselineSeconds = 1.5f, BaselineMaxMm = 10f, BaselineGateMm = 1.5f, NewAimGapSeconds = 0.5f;

        private static readonly int CopyId = Shader.PropertyToID("_ScopeLensCopy");
        private static readonly int CenterId = Shader.PropertyToID("_LensCenterOS");
        private static readonly int AxisUId = Shader.PropertyToID("_LensAxisU");
        private static readonly int AxisVId = Shader.PropertyToID("_LensAxisV");
        private static readonly int RadiusId = Shader.PropertyToID("_LensRadiusOS");
        private static readonly int EyeShiftId = Shader.PropertyToID("_EyeShift");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int ShadowId = Shader.PropertyToID("_Shadow");
        private static readonly int GhostId = Shader.PropertyToID("_Ghost");
        private static readonly int Ghost2Id = Shader.PropertyToID("_Ghost2");
        private static readonly int GlareId = Shader.PropertyToID("_Glare");
        private static readonly int TubeId = Shader.PropertyToID("_Tube");
        private static readonly int EdgeId = Shader.PropertyToID("_Edge");
        private static readonly int RimId = Shader.PropertyToID("_Rim");
        private static readonly int DebugId = Shader.PropertyToID("_Debug");
        private static readonly int ArcRimId = Shader.PropertyToID("_ArcRim");
        private static readonly int ArcShapeId = Shader.PropertyToID("_ArcShape");
        private static readonly int CamTexId = Shader.PropertyToID("_CamTex");
        private static readonly int VigWId = Shader.PropertyToID("_VigW");
        private static readonly int VigBId = Shader.PropertyToID("_VigB");
        private static readonly int VigMapId = Shader.PropertyToID("_ScopeLensVig");
        private static readonly int VigAId = Shader.PropertyToID("_ScopeLensVigA");
        private static readonly int VigBlurId = Shader.PropertyToID("_ScopeLensVigB");
        private static readonly int VigId = Shader.PropertyToID("_Vig");
        private static readonly int VigBaseId = Shader.PropertyToID("_VigBase");
        private const int VigBaseBins = 12;
        private const float AlignedShift = 0.12f;
        private const float VigSigma = 0.08f;
        private static readonly int BrightId = Shader.PropertyToID("_ScopeLensBright");
        private static readonly int GhostTexId = Shader.PropertyToID("_ScopeLensGhost");
        private static readonly int LightId = Shader.PropertyToID("_ScopeLensLight");
        private static readonly int LightSrcId = Shader.PropertyToID("_ScopeLensLightSrc");
        private static readonly int LightAId = Shader.PropertyToID("_ScopeLensLightA");
        private static readonly int LightBId = Shader.PropertyToID("_ScopeLensLightB");
        private static readonly int LightLevelId = Shader.PropertyToID("_LightLevel");
        private static readonly int LightWideId = Shader.PropertyToID("_LightWide");
        private static readonly int BlurSigmaId = Shader.PropertyToID("_BlurSigma");
        private static readonly int CoverId = Shader.PropertyToID("_ScopeLensCover");
        private static readonly int CoverAId = Shader.PropertyToID("_ScopeLensCoverA");
        private static readonly int CoverBId = Shader.PropertyToID("_ScopeLensCoverB");
        private static readonly int Stick2Id = Shader.PropertyToID("_Stick2");
        private static readonly int ArcLightId = Shader.PropertyToID("_ScopeLensArcLight");
        private static readonly int ArcAId = Shader.PropertyToID("_ScopeLensArcA");
        private static readonly int ArcBId = Shader.PropertyToID("_ScopeLensArcB");
        private static readonly int ArcSigmaId = Shader.PropertyToID("_ArcSigma");
        private static readonly int LensPullId = Shader.PropertyToID("_LensPull");
        private static readonly int ReadRimId = Shader.PropertyToID("_ReadRim");
        private static readonly int BrightPowId = Shader.PropertyToID("_ScopeLensBrightPow");
        private static readonly int GhostSrcId = Shader.PropertyToID("_ScopeLensGhostSrc");
        private static readonly int GhostLiftId = Shader.PropertyToID("_ScopeLensGhostLift");
        private static readonly int SkyGhostId = Shader.PropertyToID("_SgSkyGhost"), GhostSrcTId = Shader.PropertyToID("_SgGhostSrcT");
        private static float skyNoteSky = -1f, skyNoteOther = -1f;
        private static bool skyNoteFar;
        private static readonly HashSet<int> skyNoted = new HashSet<int>();

        private static void NoteSkyGhosts(Renderer lens)
        {
            float sky = Settings.GhostSkyWeight, other = Settings.GhostOtherWeight;
            if (sky == skyNoteSky && other == skyNoteOther && farOn == skyNoteFar) return;
            skyNoteSky = sky; skyNoteOther = other; skyNoteFar = farOn;
            int key = Mathf.RoundToInt(sky * 100f) * 1000 + Mathf.RoundToInt(other * 100f) * 2 + (farOn ? 1 : 0);
            if (skyNoted.Count >= 30 || !skyNoted.Add(key)) return;
            Plugin.Log.LogInfo($"[ScopeLens][skylight] ghosts of light from the sky at {100f * sky:0} %, of other light at {100f * other:0} % " +
                $"of the ghost strengths used ({Settings.Ghost1Now:0.###} / {Settings.Ghost2Now:0.###} / {Settings.Ghost3Now:0.###}); " +
                (farOn ? "the sky told apart by Far Light Fade's distance picture" : $"no distance picture on '{lens.name}' now: every light counts as not sky"));
        }
        private static readonly int GhostLiftAId = Shader.PropertyToID("_ScopeLensGhostLiftA");
        private static readonly int GhostLiftBId = Shader.PropertyToID("_ScopeLensGhostLiftB");
        private static readonly int PowKId = Shader.PropertyToID("_PowK");
        private static readonly int PowSelectId = Shader.PropertyToID("_PowSelect");
        private static readonly int LiftId = Shader.PropertyToID("_Lift");
        private static readonly int Ghost3Id = Shader.PropertyToID("_Ghost3");
        private static readonly int ArcId = Shader.PropertyToID("_Arc");
        private static readonly int Arc2Id = Shader.PropertyToID("_Arc2");
        private static readonly int StickId = Shader.PropertyToID("_Stick");
        private static readonly int DustId = Shader.PropertyToID("_Dust");
        private static readonly int DustAId = Shader.PropertyToID("_DustA");
        private static readonly int DustBId = Shader.PropertyToID("_DustB");
        private static readonly Vector4[] dustA = new Vector4[Settings.DustLayers], dustB = new Vector4[Settings.DustLayers];

        internal static bool Disabled, RedDotDisabled, UnmarkedRedDotDisabled;
        private static AssetBundle bundle;
        private static Material material;
        private static RenderTexture copy, bright, ghosts;

        private static RenderTexture brightPow, ghostSrc;

        private static RenderTexture vigW, vigB, vigD;
        private static float vigK;
        private static Renderer vigLens;
        private static int nextVigReadback;
        private static bool vigReady;

        private static readonly float[] vigBase = new float[VigBaseBins];

        private static readonly Dictionary<Renderer, float> scopeShown = new Dictionary<Renderer, float>();
        private static readonly Vector4[] vigBaseVectors = new Vector4[VigBaseBins / 4];
        private static bool vigBaseValid;
        private static float lastShift = 99f;

        private static Material nativeMaterial;
        private static bool warnedCopy;

        private static Renderer cachedLens;
        private static bool cachedSkipDigital, cachedDigital, cachedRawDigital;
        private static bool cachedAllowed;
        private static Vector3 center, axisU, axisV, axisN;
        private static float radius;

        private static int stateFrame = -1;
        private static Renderer stateLens;
        private static float lastSeen, zoom = 1f;
        private static Vector2 baseline;

        internal static void Record(SSAAPropagator ssaa, CommandBuffer command)
        {
            Renderer lens = LensHook.Lens(ssaa);
            Camera camera = LensHook.Camera(ssaa);
            RenderTexture[] targets = LensHook.HdrTargets(ssaa);
            RenderTexture depth = LensHook.Depth(ssaa);
            if (command == null || lens == null || camera == null || targets == null || targets.Length == 0) return;
            RenderTexture target = targets[0];
            if (target == null || depth == null || !Describe(lens)) return;
            Step("lens described");
            if (target.antiAliasing > 1 || SystemInfo.copyTextureSupport == CopyTextureSupport.None)
            {
                if (!warnedCopy)
                {
                    warnedCopy = true;
                    Plugin.Log.LogWarning("[ScopeLens] skipped: the lens target cannot be copied (MSAA or no CopyTexture support)");
                }
                return;
            }
            EnsureMaterial();
            EnsureCopy(target);
            nativeMaterial = LensHook.NativeMaterial(ssaa);
            Texture camTex = Shader.GetGlobalTexture(CamTexId);

            bool ghostsUse = Settings.GhostsHiddenInShadow.Value > 0f &&
                (Settings.Ghost1Now > 0f || Settings.Ghost2Now > 0f || Settings.Ghost3Now > 0f);
            vigReady = (Settings.EdgeFollowsShadow.Value > 0f || ghostsUse) && nativeMaterial != null && camTex != null;
            if (lens != vigLens) { vigLens = lens; vigK = 0f; nextVigReadback = 0; vigBaseValid = false; }
            Step("shader and textures checked");
            if (!scopeShown.ContainsKey(lens)) RecallScope(lens);
            Step("saved scope recalled");
            if (!scopeShown.ContainsKey(lens))
                NoteNoSavedData(lens, "scope", knownScopes.ContainsKey(ScopeKey(lens)) ? "its saved data does not fit this glass's shape" : "no saved data");

            if (FtoCompat.LockedThisFrame && !scopeShown.ContainsKey(lens)) return;

            if (!scopeShown.ContainsKey(lens)) return;
            ApplyPictureFit(lens);
            UpdateMaterial(lens, camera);
            Step("settings and eye position");

            command.BeginSample("Scope Lens Effects");
            command.SetGlobalFloat(DotWideId, 1f);
            command.CopyTexture(target, 0, 0, copy, 0, 0);

            command.GenerateMips(copy);
            if (vigReady) RecordGameShadow(command, lens, target, camTex);
            Step("game shadow");

            bool reticle = false;
            scopeUnmarked = false;
            unmarkedIsCopy = false;
            reticleMaxFinal = 0;
            try { reticle = RecordScopeReticle(command, lens, target, camTex); }
            catch (Exception error) { FailScopeReticle(error); }
            bool unmarked = reticle && scopeUnmarked;
            material.SetVector(ReticleInfoId, new Vector4(1f - Mathf.Clamp01(Settings.ScopeReticleLight.Value), reticle ? 1f : 0f, reticle ? 1f : 0f, unmarked ? 1f : 0f));
            material.SetVector(FtoClipId, FtoClipFor(lens, camera, target));
            Step("reticle");

            if (RecordScopeHidden(command, lens, camera, target, depth))
                RecordChain(command, lens, camera, target, ScopeLightDepth(depth), depth, new RenderTargetIdentifier(depth));
            else RecordChain(command, lens, camera, target, new RenderTargetIdentifier(depth), depth);
            ReleaseScopeHidden(command);
            Step("effect chain");
            if (reticle)
            {
                command.ReleaseTemporaryRT(ReticleId);
                command.ReleaseTemporaryRT(ReticleMaxAId);
                command.ReleaseTemporaryRT(ReticleMaxBId);
            }
            if (scopeUnmarked && !unmarkedIsCopy) command.ReleaseTemporaryRT(UnmarkedId);
            scopeUnmarked = unmarkedIsCopy = false;
            if (vigReady)
            {
                command.ReleaseTemporaryRT(VigAId);
                command.ReleaseTemporaryRT(VigBlurId);
            }
            command.EndSample("Scope Lens Effects");
        }

        internal const string ScopeSample = "Scope Lens Effects", DotSample = "Scope Lens Effects (red dot)",
            ReticleSample = "Scope Lens Effects (scope reticle)";
        private static EFT.CameraControl.OpticRetrice retrice;
        private static Camera retriceCamera;
        private static CommandBuffer retriceBuffer;
        private static RenderTexture scopeReticle;
        private static int scopeReticleFrame = -100, scopeRecordFrame = -100;
        private static float nextRetriceSearch;
        private static int retriceSceneSearches;
        private static bool retriceHooked, scopeReticleDisabled;
        private static readonly int RetriceScaleId = Shader.PropertyToID("_Scale");
        private static readonly int RetriceProjId = Shader.PropertyToID("_NonJitteredProj");
        private static readonly HashSet<Renderer> notedScopeReticle = new HashSet<Renderer>();

        private static void FailScopeReticle(Exception error)
        {
            if (scopeReticleDisabled) return;
            scopeReticleDisabled = true;
            Plugin.Log.LogWarning($"[ScopeLens] scope reticle light could not be taken out ({error.GetType().Name}: {error.Message}); " +
                "turned off for this session, the other effects carry on");
        }

        private static Renderer glassLens;
        private static readonly List<Renderer> glassReticles = new List<Renderer>();
        private static readonly List<int> glassSubs = new List<int>();
        private const string CollimatorShaderName = "CW FX/Collimator";

        private static readonly Dictionary<Renderer, List<Renderer>> epicPanels = new Dictionary<Renderer, List<Renderer>>();

        private static List<Renderer> EpicReticlePanels(Renderer glass)
        {
            if (glass == null) return new List<Renderer>();
            if (epicPanels.TryGetValue(glass, out List<Renderer> known) && known != null) return known;
            var found = new List<Renderer>();
            try
            {
                var roots = new List<Transform>();
                Transform own = SightRoot(glass.transform);
                if (own != null) roots.Add(own);

                ScopePrefabCache inner = glass.GetComponentInParent<ScopePrefabCache>();
                Transform above = inner != null ? inner.transform.parent : null;
                ScopePrefabCache outer = above != null ? above.GetComponentInParent<ScopePrefabCache>() : null;
                if (outer != null && GlassBounds(glass).size.magnitude < TinyGlass) roots.Add(outer.transform);
                foreach (Transform root in roots)
                    foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == glass || found.Contains(r)) continue;
                        Material m = r.sharedMaterial;
                        if (m != null && m.shader != null && m.shader.name.IndexOf("Red Dot Sight", StringComparison.OrdinalIgnoreCase) >= 0) found.Add(r);
                    }
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens][red dot] could not look for Epic reticle panels around '{glass.name}': {error.Message}");
            }
            if (epicPanels.Count > 200) epicPanels.Clear();
            epicPanels[glass] = found;
            return found;
        }

        private static bool IsReticleShader(Shader shader)
        {
            if (shader == null) return false;
            string name = shader.name;
            return name == CollimatorShaderName || name.IndexOf("Red Dot Sight", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static readonly HashSet<string> notedLines = new HashSet<string>(StringComparer.Ordinal);
        private static void NoteOnce(string line)
        {
            if (notedLines.Count < 300 && notedLines.Add(line)) Plugin.Log.LogInfo(line);
        }

        private static void FindGlassReticles(Renderer lens)
        {
            if (lens == glassLens) return;
            glassLens = lens;
            glassReticles.Clear();
            glassSubs.Clear();

            Transform root = lens.transform;
            while (root.parent != null && !root.parent.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase)) root = root.parent;
            if (root.parent == null) root = lens.transform.parent != null ? lens.transform.parent : lens.transform;
            var names = new List<string>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r == lens) continue;
                Material[] mats = r.sharedMaterials;
                for (int s = 0; s < mats.Length; s++)
                {
                    if (mats[s] == null || !IsReticleShader(mats[s].shader)) continue;
                    glassReticles.Add(r);
                    glassSubs.Add(s);
                    names.Add(r.name + (mats.Length > 1 ? "#" + s : ""));
                }
            }
            if (names.Count > 0)
                NoteOnce($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': {names.Count} red dot / reflex glass(es) in the same sight " +
                    $"({string.Join(", ", names.ToArray())} under '{root.name.Replace("(Clone)", "")}'): their reticles are taken out with the scope reticle " +
                    "where the scope sees them (a magnifier behind a holo / red dot)");
        }

        private static int ActiveGlassReticles()
        {
            int n = 0;
            for (int i = 0; i < glassReticles.Count; i++)
                if (glassReticles[i] != null && glassReticles[i].gameObject.activeInHierarchy) n++;
            return n;
        }

        private static bool RecordScopeReticle(CommandBuffer command, Renderer lens, RenderTexture target, Texture camTex)
        {
            scopeRecordFrame = Time.frameCount;
            bool fto = FtoCompat.LockedThisFrame;
            if (scopeReticleDisabled || Settings.ScopeReticleLight.Value >= 1f) return false;
            FindGlassReticles(lens);

            if (fto)
            {
                EnsureRetrice();
                return RecordFtoReticle(command, lens, target);
            }
            if (nativeMaterial == null || camTex == null) return false;
            EnsureRetrice();

            bool fresh = scopeReticle != null && scopeReticle.IsCreated() && Time.frameCount - scopeReticleFrame <= 2;

            Texture source = fresh ? scopeReticle : Texture2D.blackTexture;
            command.GetTemporaryRT(ReticleId, target.width, target.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(ReticleId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetGlobalTexture(CamTexId, source);
            command.DrawRenderer(lens, nativeMaterial);
            command.SetGlobalTexture(CamTexId, camTex);

            scopeUnmarked = !fresh && nativeMaterial.passCount == 5;
            if (scopeUnmarked)
            {
                command.GetTemporaryRT(UnmarkedId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                command.SetRenderTarget(new RenderTargetIdentifier(UnmarkedId));
                command.ClearRenderTarget(false, true, Color.clear);
                for (int pass = 0; pass < 4; pass++) command.DrawRenderer(lens, nativeMaterial, 0, pass);
                command.SetGlobalTexture(UnmarkedId, new RenderTargetIdentifier(UnmarkedId));
                if (notedUnmarked.Add(lens))
                    Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': its reticle is the lens's own marks, laid over the picture; " +
                        "lights under them are read from the lens drawn without its marks (game passes 0-3), so a light behind the reticle keeps its ghost");
            }
            else if (!fresh && notedUnmarked.Add(lens))
                Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': marks only, but its lens shader has {nativeMaterial.passCount} passes (not 5): " +
                    "lights under the marks are not read without them");
            RecordReticleMax(command, lens, target);
            NoteScopeReticle(lens, fresh);
            return true;
        }

        private static RenderTexture beforeFtoLens;
        private static int beforeFtoLensFrame = -100;
        private static readonly HashSet<Renderer> notedBeforeFto = new HashSet<Renderer>(), notedNoBeforeFto = new HashSet<Renderer>();

        private static bool unmarkedIsCopy;

        internal static void BeforeFtoLens(SSAAPropagator ssaa, CommandBuffer command)
        {
            try
            {
                Renderer lens = LensHook.Lens(ssaa);
                Material native = LensHook.NativeMaterial(ssaa);
                RenderTexture[] targets = LensHook.HdrTargets(ssaa);
                if (command == null || lens == null || native == null || native.passCount != 5 || targets == null || targets.Length == 0 || targets[0] == null) return;
                if (scopeReticleDisabled || Settings.ScopeReticleLight.Value >= 1f || !FtoCompat.Locked(lens)) return;
                RenderTexture target = targets[0];
                if (target.antiAliasing > 1) return;
                if (beforeFtoLens == null || beforeFtoLens.width != target.width || beforeFtoLens.height != target.height || beforeFtoLens.graphicsFormat != target.graphicsFormat)
                {
                    if (beforeFtoLens != null) { beforeFtoLens.Release(); Object.Destroy(beforeFtoLens); }
                    RenderTextureDescriptor descriptor = target.descriptor;
                    descriptor.depthBufferBits = 0;
                    descriptor.msaaSamples = 1;
                    descriptor.useMipMap = false;
                    descriptor.autoGenerateMips = false;
                    descriptor.enableRandomWrite = false;
                    descriptor.bindMS = false;
                    beforeFtoLens = new RenderTexture(descriptor) { name = "Scope Lens Before FTO Lens", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                    beforeFtoLens.Create();
                }
                command.CopyTexture(target, 0, 0, beforeFtoLens, 0, 0);
                beforeFtoLensFrame = Time.frameCount;
            }
            catch (Exception error) { FailScopeReticle(error); }
        }

        private static readonly int FtoClipId = Shader.PropertyToID("_FtoClip");
        private static readonly int DotLeakId = Shader.PropertyToID("_DotLeak");

        private static Vector4 FtoClipFor(Renderer lens, Camera camera, RenderTexture target)
        {
            if (!FtoCompat.LockedThisFrame) return Vector4.zero;
            if (!FtoCompat.TryPictureDisc(out float radiusInternal, out float internalWidth) || internalWidth < 1f)
            {
                return Vector4.zero;
            }
            float radiusPx = radiusInternal * target.width / internalWidth;
            float mode = Settings.HideFtoLeaks ? 2f : 1f;
            EnsureFtoClear();
            return new Vector4(mode, radiusPx, 0f, 0f);
        }

        private const int FtoClearPass = 39;
        private static readonly int ClearS0Id = Shader.PropertyToID("_SgClearS0"), ClearJinvId = Shader.PropertyToID("_SgClearJinv"),
            ClearParamsId = Shader.PropertyToID("_SgClearParams");
        private static CommandBuffer ftoClearBuffer;
        private static Camera ftoClearCamera;
        private static bool ftoClearHooked, ftoClearFailed;

        private static void EnsureFtoClear()
        {
            if (ftoClearHooked || ftoClearFailed) return;
            ftoClearHooked = true;
            Camera.onPreRender += FtoClearPreRender;
        }

        private static void FtoClearPreRender(Camera camera)
        {
            if (ftoClearFailed || camera == null) return;
            try
            {
                Camera optic = FtoCompat.OpticCamera();
                if (optic == null || camera != optic) return;
                if (ftoClearCamera != optic)
                {
                    if (ftoClearCamera != null && ftoClearBuffer != null) ftoClearCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, ftoClearBuffer);
                    if (ftoClearBuffer == null) ftoClearBuffer = new CommandBuffer { name = "Scope Lens Effects: FTO picture leftovers" };
                    optic.AddCommandBuffer(CameraEvent.AfterEverything, ftoClearBuffer);
                    ftoClearCamera = optic;
                }
                ftoClearBuffer.Clear();
                if (material == null || !Settings.HideFtoLeaks || !Plugin.On || Disabled || !FtoCompat.LockedThisFrame) return;
                if (!FtoCompat.TryOpticDisc(out Vector4 s0, out Vector4 jinv, out Vector4 parameters)) return;

                if (Mathf.Abs(optic.pixelWidth - parameters.x) > 0.5f || Mathf.Abs(optic.pixelHeight - parameters.x) > 0.5f) return;
                ftoClearBuffer.SetGlobalVector(ClearS0Id, s0);
                ftoClearBuffer.SetGlobalVector(ClearJinvId, jinv);
                ftoClearBuffer.SetGlobalVector(ClearParamsId, parameters);
                ftoClearBuffer.DrawProcedural(Matrix4x4.identity, material, FtoClearPass, MeshTopology.Triangles, 3);
            }
            catch (Exception error)
            {
                ftoClearFailed = true;
                if (ftoClearBuffer != null) ftoClearBuffer.Clear();
                Plugin.Log.LogWarning($"[ScopeLens] FuckTheseOptics leftovers not hidden for this session ({error.GetType().Name}: {error.Message})");
            }
        }

        private static bool scopeUnmarked;
        private static readonly int UnmarkedId = Shader.PropertyToID("_ScopeLensUnmarked");
        private static readonly HashSet<Renderer> notedUnmarked = new HashSet<Renderer>();

        private static readonly HashSet<Renderer> notedMarksOnly = new HashSet<Renderer>();

        private static void NoteScopeReticle(Renderer lens, bool drawn)
        {
            if (!drawn)
            {
                if (notedMarksOnly.Add(lens))
                    Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': no separate reticle drawn (" +
                        (retrice == null ? "no scope reticle drawer" : "the scope's reticle mesh is off or missing, no red dot glass on") +
                        "): the lens's own lit marks are taken out of the effects' light " +
                        $"({(1f - Mathf.Clamp01(Settings.ScopeReticleLight.Value)) * 100f:0} %; material '{(nativeMaterial != null ? nativeMaterial.name : "none")}')");
                return;
            }
            if (!notedScopeReticle.Add(lens) || retrice == null) return;
            SkinnedMeshRenderer mesh = LensHook.RetriceRenderer(retrice);
            Material reticleMaterial = LensHook.RetriceMaterial(retrice);
            Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': reticle light taken out of the effects " +
                $"({(1f - Mathf.Clamp01(Settings.ScopeReticleLight.Value)) * 100f:0} %; reticle " +
                $"'{(mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.name : "none")}', material '{(reticleMaterial != null ? reticleMaterial.name : "none")}' " +
                $"shader '{(reticleMaterial != null && reticleMaterial.shader != null ? reticleMaterial.shader.name : "none")}', " +
                $"red dot / reflex glass reticles drawn with it {ActiveGlassReticles()}, scope picture " +
                $"{(scopeReticle != null ? scopeReticle.width + "x" + scopeReticle.height : "none")})");
        }

        private static bool EnsureRetrice()
        {
            if (retrice == null && Time.unscaledTime >= nextRetriceSearch)
            {
                nextRetriceSearch = Time.unscaledTime + 2f;

                foreach (Camera camera in Camera.allCameras)
                {
                    if (camera == null) continue;
                    var found = camera.GetComponent<EFT.CameraControl.OpticRetrice>();
                    if (found != null) { retrice = found; break; }
                }

                if (retrice == null && retriceSceneSearches < 3)
                {
                    retriceSceneSearches++;
                    retrice = Object.FindObjectOfType<EFT.CameraControl.OpticRetrice>();
                }
            }
            if (retrice == null) return false;
            Camera scopeCamera = LensHook.RetriceCamera(retrice);
            if (scopeCamera == null) return false;
            if (scopeCamera != retriceCamera)
            {
                if (retriceCamera != null && retriceBuffer != null) retriceCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, retriceBuffer);
                if (retriceBuffer == null) retriceBuffer = new CommandBuffer { name = "Scope Lens Effects: scope reticle alone" };
                retriceBuffer.Clear();
                scopeCamera.AddCommandBuffer(CameraEvent.AfterEverything, retriceBuffer);
                retriceCamera = scopeCamera;
                Plugin.Log.LogInfo($"[ScopeLens] scope reticle: drawn alone on the scope camera '{scopeCamera.name}' after the game's own reticle draw");
            }
            if (!retriceHooked)
            {
                Camera.onPreRender += RetricePreRender;
                retriceHooked = true;
            }
            return true;
        }

        private static readonly int FtoS0Id = Shader.PropertyToID("_SgFtoS0"), FtoFrameId = Shader.PropertyToID("_SgFtoFrame"),
            FtoParamsId = Shader.PropertyToID("_SgFtoParams"), FtoReticleBaseId = Shader.PropertyToID("_SgFtoReticleBase");
        private const int FtoReticlePass = 38;

        private static readonly int FtoModeId = Shader.PropertyToID("_SgFtoMode");
        private static readonly HashSet<long> notedFtoSource = new HashSet<long>();

        private static bool RecordFtoReticle(CommandBuffer command, Renderer lens, RenderTexture target)
        {
            if (!FtoCompat.TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out Texture reticleBase))
            {
                if (FtoSourceNew(lens, FtoSourceNone)) NoteFtoSource(lens, "no reticle light taken out: " + FtoCompat.ReticleWhy());
                return false;
            }
            bool own = false;
            Texture source = reticleBase;

            if (source != null && ActiveGlassReticles() > 0) source = null;
            if (source == null)
            {
                bool fresh = scopeReticle != null && scopeReticle.IsCreated() && Time.frameCount - scopeReticleFrame <= 2 &&
                    Mathf.Abs(scopeReticle.width - parameters.x) < 0.5f && Mathf.Abs(scopeReticle.height - parameters.x) < 0.5f;
                if (!fresh)
                {
                    if (FtoSourceNew(lens, FtoSourceNoneOwn))
                        NoteFtoSource(lens, "no separate reticle this frame (" + FtoCompat.ReticleWhy() + "; our own reticle picture " +
                            (scopeReticle == null ? "not drawn yet" : scopeReticle.width + "x" + scopeReticle.height + ", " + (Time.frameCount - scopeReticleFrame) + " frames old") +
                            ", FTO picture " + parameters.x.ToString("0") + " px): only the lens's own lit marks taken out");
                }
                else
                {
                    own = true;
                    source = scopeReticle;
                }
            }
            command.GetTemporaryRT(ReticleId, target.width, target.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(ReticleId));
            command.ClearRenderTarget(false, true, Color.clear);
            if (source != null)
            {
                command.SetGlobalVector(FtoS0Id, s0);
                command.SetGlobalVector(FtoFrameId, frame);
                command.SetGlobalVector(FtoParamsId, parameters);
                command.SetGlobalVector(FtoModeId, new Vector4(own ? 1f : 0f, 0f, 0f, 0f));
                command.SetGlobalTexture(FtoReticleBaseId, source);
                command.DrawRenderer(lens, material, 0, FtoReticlePass);
            }

            if (nativeMaterial != null && nativeMaterial.passCount > 4) command.DrawRenderer(lens, nativeMaterial, 0, 4);

            bool marksOnly = source == null && nativeMaterial != null && nativeMaterial.passCount == 5 && beforeFtoLens != null &&
                beforeFtoLensFrame == Time.frameCount;
            if (marksOnly)
            {
                scopeUnmarked = true;
                unmarkedIsCopy = true;
                command.SetGlobalTexture(UnmarkedId, beforeFtoLens);
                if (notedBeforeFto.Add(lens))
                    Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: its reticle is the lens's own marks; " +
                        "lights under them (widened by 2 px) are read from the screen copied before FTO's lens draw");
            }
            else if (source == null && notedNoBeforeFto.Add(lens))
                Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: marks only, but no screen copy before its lens draw " +
                    $"(lens shader passes {(nativeMaterial != null ? nativeMaterial.passCount : 0)}, copy {(beforeFtoLens == null ? "none" : (Time.frameCount - beforeFtoLensFrame) + " frames old")}): " +
                    "lights under the marks are not read without them");
            RecordReticleMax(command, lens, target, marksOnly ? 2 : 1);
            if (source == null) return true;
            if (FtoSourceNew(lens, own ? FtoSourceOwn : FtoSourceFto))
                NoteFtoSource(lens, (own ? "reticle light from our own reticle picture laid like FuckTheseOptics' picture (" + FtoCompat.ReticleWhy() + ")"
                        : "reticle light from FuckTheseOptics' reticle target") +
                    $" ({(1f - Mathf.Clamp01(Settings.ScopeReticleLight.Value)) * 100f:0} %; source {source.width}x{source.height}, " +
                    $"picture {parameters.x:0} px at ({s0.z:0}, {s0.w:0}) of {frame.z:0}x{frame.w:0} internal px, fade {parameters.z:0.00})");
            return true;
        }

        private const int FtoSourceNone = 0, FtoSourceNoneOwn = 1, FtoSourceOwn = 2, FtoSourceFto = 3;

        private static bool FtoSourceNew(Renderer lens, int kind) =>
            notedFtoSource.Count <= 40 && notedFtoSource.Add((long)lens.GetInstanceID() * 4 + kind);

        private static void NoteFtoSource(Renderer lens, string text) =>
            Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}' with FuckTheseOptics: {text}");

        private static void RecordReticleMax(CommandBuffer command, Renderer lens, RenderTexture target, int reach = 1)
        {
            command.SetGlobalTexture(ReticleId, new RenderTargetIdentifier(ReticleId));

            command.GetTemporaryRT(ReticleMaxAId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            command.GetTemporaryRT(ReticleMaxBId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            int source = ReticleId;
            bool toA = true;
            for (int way = 0; way < 2; way++)
                for (int r = 0; r < Mathf.Max(1, reach); r++)
                {
                    int destination = toA ? ReticleMaxAId : ReticleMaxBId;
                    command.SetGlobalTexture(ReticleMaxSrcId, new RenderTargetIdentifier(source));
                    command.SetGlobalVector(ReticleMaxDirId, way == 0 ? new Vector4(1f, 0f, 0f, 0f) : new Vector4(0f, 1f, 0f, 0f));
                    command.SetRenderTarget(new RenderTargetIdentifier(destination));
                    command.ClearRenderTarget(false, true, Color.clear);
                    command.DrawRenderer(lens, material, 0, ReticleMaxPass);
                    source = destination;
                    toA = !toA;
                }
            command.SetGlobalTexture(ReticleMaxId, new RenderTargetIdentifier(source));
            reticleMaxFinal = source;
        }

#pragma warning disable CS0414
        private static int reticleMaxFinal;
#pragma warning restore CS0414

        private static void RetricePreRender(Camera camera)
        {
            if (camera == null || camera != retriceCamera || retriceBuffer == null) return;
            try
            {
                retriceBuffer.Clear();
                if (scopeReticleDisabled || retrice == null || Time.frameCount - scopeRecordFrame > 2 || Settings.ScopeReticleLight.Value >= 1f) return;
                SkinnedMeshRenderer mesh = LensHook.RetriceRenderer(retrice);
                Material reticleMaterial = LensHook.RetriceMaterial(retrice);
                bool own = LensHook.RetriceCanUpdate(retrice) && mesh != null && mesh.sharedMesh != null && reticleMaterial != null && mesh.gameObject.activeInHierarchy;

                if (!own && ActiveGlassReticles() == 0) return;
                Texture camTex = Shader.GetGlobalTexture(CamTexId);
                int width = camTex != null ? camTex.width : camera.pixelWidth, height = camTex != null ? camTex.height : camera.pixelHeight;
                if (width <= 0 || height <= 0) return;
                if (scopeReticle == null || scopeReticle.width != width || scopeReticle.height != height || !scopeReticle.IsCreated())
                {
                    if (scopeReticle != null) { scopeReticle.Release(); Object.Destroy(scopeReticle); }
                    scopeReticle = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                    {
                        name = "Scope Lens Scope Reticle Alone",
                        filterMode = FilterMode.Bilinear,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    scopeReticle.Create();
                }
                retriceBuffer.BeginSample(ReticleSample);
                retriceBuffer.SetRenderTarget(scopeReticle);
                retriceBuffer.ClearRenderTarget(false, true, Color.clear);
                retriceBuffer.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                retriceBuffer.SetGlobalFloat(RetriceScaleId, LensHook.RetriceScale(retrice));

                if (!FtoCompat.LockedThisFrame)
                    retriceBuffer.SetGlobalMatrix(RetriceProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
                if (own) retriceBuffer.DrawRenderer(mesh, reticleMaterial, 0, 0);
                for (int i = 0; i < glassReticles.Count; i++)
                {
                    Renderer glass = glassReticles[i];
                    if (glass == null || !glass.gameObject.activeInHierarchy) continue;
                    Material[] mats = glass.sharedMaterials;
                    int sub = glassSubs[i];
                    if (sub < mats.Length && mats[sub] != null) retriceBuffer.DrawRenderer(glass, mats[sub], sub, -1);
                }
                retriceBuffer.EndSample(ReticleSample);
                scopeReticleFrame = Time.frameCount;
            }
            catch (Exception error)
            {
                FailScopeReticle(error);
            }
        }

        private static void ReleaseScopeReticle()
        {
            if (retriceHooked) { Camera.onPreRender -= RetricePreRender; retriceHooked = false; }
            if (retriceCamera != null && retriceBuffer != null) retriceCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, retriceBuffer);
            retriceCamera = null;
            if (retriceBuffer != null) { retriceBuffer.Release(); retriceBuffer = null; }
            if (scopeReticle != null) { scopeReticle.Release(); Object.Destroy(scopeReticle); scopeReticle = null; }
            retrice = null;
        }

        private static void DrawLensPass(CommandBuffer command, Renderer lens, int pass)
        {
            if (noPipMesh != null)
            {
                command.DrawMesh(noPipMesh, lens.localToWorldMatrix, material, 0, pass);
                return;
            }

            DrawGlass(command, lens, material, pass);
        }

        private static readonly int PowFromAlphaId = Shader.PropertyToID("_SgPowFromAlpha");

        private static void RecordChain(CommandBuffer command, Renderer lens, Camera camera, RenderTexture target,
            RenderTargetIdentifier depthId, RenderTexture depthTexture, RenderTargetIdentifier? displayOverride = null)
        {
            RenderTargetIdentifier displayDepth = displayOverride ?? depthId;
            const bool oldWay = false;

            const bool mips = true, maps = true;

            RecordFar(command, lens, camera, target);

            command.SetGlobalVector(SteadyId, Vector4.zero);
            command.SetRenderTarget(new RenderTargetIdentifier(bright), depthId);
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, 1);
            if (mips) command.GenerateMips(bright);
            float lensPixels = LensPixels(lens, camera, target);
            int slot = Settings.RedDotActive ? 1 : 0;

            bool steady = RecordSteady(slot, command, lens, target, depthId, lensPixels, mips);

            bool lights = LightFadeFor(slot, command, depthId) > 0f;
            material.SetFloat(ReadRimId, scopeShown.TryGetValue(lens, out float eyepieceEdge) ? ReadRimFor(eyepieceEdge, lensPixels) : DefaultReadRim);
            bool arcs = Settings.RimArcNow > 0f || (Settings.GhostRimArcNow > 0f && Settings.Ghost1Now > 0f);
            bool anyGhost = Settings.Ghost1Now > 0f || Settings.Ghost2Now > 0f || Settings.Ghost3Now > 0f;
            float arcBoost = arcs ? Settings.RimArcSmallLightBoost.Value : 0f;
            float ghostBoost = anyGhost ? Settings.GhostSmallLightBoost.Value : 0f;

            bool boostPow = (arcBoost > 0f || ghostBoost > 0f) && lights;
            bool powFromAlpha = boostPow && !oldWay &&
                (arcBoost <= 0f || ArcPower() == DustPower()) && (ghostBoost <= 0f || GhostPower() == DustPower());
            command.SetGlobalFloat(PowFromAlphaId, powFromAlpha ? 1f : 0f);

            if (boostPow && !powFromAlpha)
            {
                EnsureBoostTextures(target, true);
                command.SetGlobalVector(PowKId, new Vector4(arcBoost > 0f ? ArcPower() : 1f, ghostBoost > 0f ? GhostPower() : 1f, 0f, 0f));
                command.SetRenderTarget(new RenderTargetIdentifier(brightPow), depthId);
                command.ClearRenderTarget(false, true, Color.clear);
                DrawLensPass(command, lens, 15);
                if (mips) command.GenerateMips(brightPow);
                command.SetGlobalTexture(BrightPowId, brightPow);
            }
            else
            {
                command.SetGlobalTexture(BrightPowId, bright);
            }

            bool skySplit = anyGhost && maps && lights && Settings.GhostSkySplit;
            command.SetGlobalVector(SkyGhostId, skySplit ? new Vector4(1f, Settings.GhostSkyWeight, Settings.GhostOtherWeight, SunLimit()) : Vector4.zero);
            if (skySplit) NoteSkyGhosts(lens);

            if ((ghostBoost > 0f || skySplit) && maps && lights)
            {
                EnsureBoostTextures(target, false);
                bool lifted = ghostBoost > 0f;
                if (lifted)
                {
                    float k = GhostPower();
                    command.SetGlobalVector(PowSelectId, new Vector4(0f, 1f, 0f, 0f));
                    RecordBlurMap(command, lens, target, lensPixels, 7,
                        new Vector4(GhostLiftSigma, GhostLiftSigma, GhostLiftSigma, GhostLiftSigma / Mathf.Sqrt(k)), GhostLiftAId, GhostLiftBId,
                        RenderTextureFormat.ARGBFloat);
                    RecordLift(command, lens, new Vector4(k, GhostBoostLevel * ghostBoost, GhostLiftSigma, 1f + GhostBoostMaxLift * ghostBoost),
                        GhostLiftAId, GhostLiftBId);
                    command.SetGlobalTexture(GhostLiftId, GhostLiftBId);
                }
                else command.SetGlobalTexture(GhostLiftId, Texture2D.blackTexture);
                command.SetRenderTarget(new RenderTargetIdentifier(ghostSrc), depthId);
                command.ClearRenderTarget(false, true, Color.clear);
                DrawLensPass(command, lens, 17);
                if (mips) command.GenerateMips(ghostSrc);
                if (lifted)
                {
                    command.ReleaseTemporaryRT(GhostLiftAId);
                    command.ReleaseTemporaryRT(GhostLiftBId);
                }
                command.SetGlobalTexture(GhostSrcId, ghostSrc);
                if (skySplit) command.SetGlobalTexture(GhostSrcTId, ghostSrc);
            }
            else
            {
                command.SetGlobalTexture(GhostSrcId, bright);
            }

            command.SetGlobalFloat(LightSrcOnId, 0f);

            if (lights)
            {
                command.SetRenderTarget(new RenderTargetIdentifier(ghosts), displayDepth);
                command.ClearRenderTarget(false, true, Color.clear);
                DrawLensPass(command, lens, 2);
                if (mips) command.GenerateMips(ghosts);
            }
            bool dustLight = DustOn() && maps && lights;
            arcs = arcs && maps && lights;
            if (dustLight)
            {
                float sigma = 0.5f * Mathf.Max(Settings.DustReach.Value, 0.01f);
                bool boost = Settings.DustSmallLightBoost.Value > 0f;
                float sigmaPower = sigma / Mathf.Sqrt(DustPower());
                RecordBlurMap(command, lens, target, lensPixels, 3, new Vector4(sigma, sigma, sigma, sigmaPower), LightAId, LightBId,
                    boost ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf);
                command.SetGlobalTexture(LightId, LightAId);
            }
            if (arcs)
            {
                float sigma = ArcSigma();
                command.SetGlobalFloat(ArcSigmaId, sigma);
                if (arcBoost > 0f)
                {
                    float k = ArcPower();
                    command.SetGlobalVector(PowSelectId, new Vector4(1f, 0f, 0f, 0f));
                    RecordBlurMap(command, lens, target, lensPixels, 7, new Vector4(sigma, sigma, sigma, sigma / Mathf.Sqrt(k)), ArcAId, ArcBId,
                        RenderTextureFormat.ARGBFloat);
                    RecordLift(command, lens, new Vector4(k, ArcBoostLevel * arcBoost, sigma, 1e6f), ArcAId, ArcBId);
                    command.SetGlobalTexture(ArcLightId, ArcBId);
                }
                else
                {
                    command.SetGlobalVector(PowSelectId, Vector4.zero);
                    RecordBlurMap(command, lens, target, lensPixels, 7, new Vector4(sigma, sigma, sigma, sigma), ArcAId, ArcBId);
                    command.SetGlobalTexture(ArcLightId, ArcAId);
                }
            }
            float stickLight = StickLight(), stickGhost = StickGhost();
            bool cover = (stickLight > 0f || stickGhost > 0f) && maps && lights;
            if (cover)
            {
                RecordBlurMap(command, lens, target, lensPixels, 6, new Vector4(StickSigma * stickLight, StickSigma * stickGhost, 0f, 0f), CoverAId, CoverBId);
                command.SetGlobalTexture(CoverId, CoverAId);
            }
            command.SetRenderTarget(new RenderTargetIdentifier(target), displayDepth);
            DrawLensPass(command, lens, 0);
            if (dustLight)
            {
                command.ReleaseTemporaryRT(LightAId);
                command.ReleaseTemporaryRT(LightBId);
            }
            if (cover)
            {
                command.ReleaseTemporaryRT(CoverAId);
                command.ReleaseTemporaryRT(CoverBId);
            }
            if (arcs)
            {
                command.ReleaseTemporaryRT(ArcAId);
                command.ReleaseTemporaryRT(ArcBId);
            }
            if (steady)
            {
                command.ReleaseTemporaryRT(SteadyAId);
                command.ReleaseTemporaryRT(SteadyBId);
            }
            command.SetGlobalVector(SteadyId, Vector4.zero);
            ReleaseFar(command);
        }

        private static readonly Dictionary<string, Vector2[]> dustOffsetsByKey = new Dictionary<string, Vector2[]>();
        private static object dustWorld;
        private static int dustRaid, dustLayoutFor = -1;
        private static bool dustEachRaidFor;
        private static readonly System.Random dustRaidRandom = new System.Random();

        private static uint Fnv(string text)
        {
            uint h = 2166136261;
            foreach (char ch in text) { h ^= ch; h *= 16777619; }
            return h;
        }

        internal static void WatchRaid()
        {
            try
            {
                object world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
                if (world == null) { dustWorld = null; return; }
                if (ReferenceEquals(world, dustWorld)) return;
                dustWorld = world;
                retriceSceneSearches = 0;
                SunNewRaid();
                dustRaid = dustRaidRandom.Next(1, int.MaxValue);
                dustOffsetsByKey.Clear();
                if (DustEachRaid)
                    Plugin.Log.LogInfo($"[ScopeLens] new raid / hideout visit ({world.GetType().Name}): every scope and red dot gets a new dust placement (raid number {dustRaid})");
            }
            catch (Exception) { }
        }

        internal static void PrepareWhenLoaded()
        {
            if (prepared || Disabled) return;
            try
            {
                if (!Singleton<AbstractGame>.Instantiated || !Singleton<GameWorld>.Instantiated) return;
                if (Singleton<AbstractGame>.Instance.Status != GameStatus.Started || Singleton<GameWorld>.Instance.MainPlayer == null) return;
                PrepareEarly();
            }
            catch (Exception) { }
        }

        private static bool prepared;
        private static int firstScopeFrame = -1;
        private static bool PrepareOn
        {
            get
            {
                return true;
            }
        }

        private static void PrepareEarly()
        {
            if (prepared || !PrepareOn || Disabled) return;
            prepared = true;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                EnsureMaterial();
                double shaderMs = clock.Elapsed.TotalMilliseconds;
                LoadKnownScopes();
                LoadKnownDots();
                double filesMs = clock.Elapsed.TotalMilliseconds - shaderMs;

                RenderTexture tiny = RenderTexture.GetTemporary(8, 8, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                var draw = new CommandBuffer { name = "Scope Lens Effects: warm-up" };
                draw.SetRenderTarget(tiny);
                draw.ClearRenderTarget(true, true, Color.clear);
                for (int pass = 0; pass < material.passCount; pass++)
                    draw.DrawMesh(StripQuad(), Matrix4x4.identity, material, 0, pass);
                Graphics.ExecuteCommandBuffer(draw);
                draw.Release();
                RenderTexture.ReleaseTemporary(tiny);
                double passesMs = clock.Elapsed.TotalMilliseconds - shaderMs - filesMs;

                int methods = PrecompileCode();
                double codeMs = clock.Elapsed.TotalMilliseconds - shaderMs - filesMs - passesMs;
                FtoCompat.LookNow();
                Plugin.Log.LogInfo($"[ScopeLens] prepared, the map is loaded: shader {shaderMs:0} ms, saved files {filesMs:0} ms, " +
                    $"shader passes made ready {passesMs:0} ms ({material.passCount} passes, each drawn once), code compiled {codeMs:0} ms " +
                    $"({methods} methods), FuckTheseOptics looked up {clock.Elapsed.TotalMilliseconds - shaderMs - filesMs - passesMs - codeMs:0} ms");
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens] could not prepare after the map was loaded ({error.GetType().Name}: {error.Message}); done at the first aim instead");
            }
        }

        private static System.Text.StringBuilder stepText;

        internal static void StartSteps()
        {
        }

        private static void Step(string name)
        {
        }

        internal static string TakeSteps()
        {
            string text = stepText != null ? stepText.ToString() : "";
            stepText = null;
            return text;
        }

        private static int PrecompileCode()
        {
            int count = 0;
            const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;
            var types = new List<Type> { typeof(LensEffect), typeof(LensHook), typeof(FtoCompat), typeof(Settings) };
            for (int t = 0; t < types.Count; t++)
                foreach (Type nested in types[t].GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (!nested.ContainsGenericParameters) types.Add(nested);
            foreach (Type type in types)
                foreach (System.Reflection.MethodInfo method in type.GetMethods(all))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;

                    try { method.MethodHandle.GetFunctionPointer(); count++; }
                    catch (Exception) { }
                }
            return count;
        }

        private static bool targetsPrepared;
        private static float nextTargetLook;

        internal static void PrepareTargets()
        {
            if (!prepared || targetsPrepared || material == null || Disabled || Time.unscaledTime < nextTargetLook) return;
            nextTargetLook = Time.unscaledTime + 1f;
            try
            {
                Camera main = Camera.main;
                SSAAPropagator ssaa = main != null ? main.GetComponent<SSAAPropagator>() : null;
                RenderTexture[] targets = ssaa != null ? LensHook.HdrTargets(ssaa) : null;
                RenderTexture target = targets != null && targets.Length > 0 ? targets[0] : null;
                if (target == null || !target.IsCreated() || target.antiAliasing > 1) return;
                targetsPrepared = true;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                EnsureCopy(target);
                if (bright != null && (brightRaw == null || brightRaw.width != bright.width || brightRaw.height != bright.height))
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
                EnsureVignette(target);
                Plugin.Log.LogInfo($"[ScopeLens] screen textures made before the first aim: {target.width}x{target.height} {target.graphicsFormat}, " +
                    $"{clock.Elapsed.TotalMilliseconds:0} ms");
            }
            catch (Exception error)
            {
                targetsPrepared = true;
                Plugin.Log.LogWarning($"[ScopeLens] could not make the screen textures early ({error.GetType().Name}: {error.Message}); made at the first aim instead");
            }
        }

        internal static void MarkFirstAim(bool effectsOn)
        {
            if (firstScopeFrame >= 0) return;
            firstScopeFrame = Time.frameCount;
        }

        internal static void NoteFirstAimFrames()
        {
        }

        private static bool DustEachRaid => true;

        private sealed class DustPlace
        {
            internal Vector3 At;
            internal float Size;
            internal string Key;
        }

        private static readonly Dictionary<string, List<DustPlace>> dustPlaces = new Dictionary<string, List<DustPlace>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> dustKeyOf = new Dictionary<string, string>(StringComparer.Ordinal);
        private const float DustSamePlace = 0.0015f, DustSamePlaceShare = 0.1f;
        private static int dustSharedNotes;

        private static string DustKey(Renderer lens)
        {
            string key = ScopeKey(lens);
            if (key.EndsWith("|?", StringComparison.Ordinal)) return key;
            if (dustKeyOf.TryGetValue(key, out string shared)) return shared;
            string result = key;
            try
            {
                Transform root = lens.transform;
                for (int i = 0; i < 4 && root != null && !root.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase); i++) root = root.parent;
                MeshFilter filter = lens.GetComponent<MeshFilter>();
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (root != null && root.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase) && mesh != null)
                {
                    Vector3 world = lens.transform.TransformPoint(mesh.bounds.center);

                    Vector3 extent = Vector3.Scale(mesh.bounds.size, lens.transform.lossyScale);
                    float size = Mathf.Max(Mathf.Abs(extent.x), Mathf.Abs(extent.y), Mathf.Abs(extent.z));
                    var place = new DustPlace { At = root.InverseTransformPoint(world), Size = size, Key = key };
                    string sight = root.name.Replace("(Clone)", "");
                    if (!dustPlaces.TryGetValue(sight, out List<DustPlace> places)) dustPlaces[sight] = places = new List<DustPlace>();
                    DustPlace same = null;
                    float apart = 0f;
                    foreach (DustPlace p in places)
                    {
                        if (p.Key == key) { same = p; break; }
                        float d = root.TransformVector(place.At - p.At).magnitude;
                        bool sizeAlike = place.Size <= p.Size * 1.25f && p.Size <= place.Size * 1.25f;
                        if (sizeAlike && d <= Mathf.Max(DustSamePlace, DustSamePlaceShare * Mathf.Min(place.Size, p.Size))) { same = p; apart = d; break; }
                    }
                    if (same == null) places.Add(place);
                    else if (same.Key != key)
                    {
                        result = same.Key;
                        if (dustSharedNotes++ < 40)
                            Plugin.Log.LogInfo($"[ScopeLens] glass '{lens.name}' on '{sight}' sits where glass '{same.Key.Split('|')[0]}' sits " +
                                $"({apart * 1000f:0.00} mm apart, {place.Size * 1000f:0.0} / {same.Size * 1000f:0.0} mm): same glass, same dirt pattern");
                    }
                }
            }
            catch (Exception error)
            {
                if (dustSharedNotes++ < 40) Plugin.Log.LogWarning($"[ScopeLens] glass '{lens.name}': its place not read ({error.Message}); its dirt follows its own key");
            }
            dustKeyOf[key] = result;
            return result;
        }

        private static readonly Dictionary<string, float> dustGlassScaleOf = new Dictionary<string, float>(StringComparer.Ordinal);

        private static float DustGlassScale(Renderer lens)
        {
            if (lens == null) return 0f;
            string key = DustKey(lens);
            if (dustGlassScaleOf.TryGetValue(key, out float known)) return known;
            float[] window = visibleShapes.TryGetValue(lens, out float[] seen) && seen != null ? seen : shapes.TryGetValue(lens, out float[] whole) ? whole : null;
            if (window == null || window.Length == 0) return 0f;
            double sum = 0;
            int n = 0;
            foreach (float r in window) if (r > 0.05f) { sum += r; n++; }
            if (n == 0) return 0f;
            float scale = (float)(n / sum) * (1f / DotSizeFor(lens));
            dustGlassScaleOf[key] = scale;
            if (dustSharedNotes++ < 40)
                Plugin.Log.LogInfo($"[ScopeLens] red dot dirt of '{key.Split('|')[0]}' fixed to the glass (mean window radius {sum / n:0.000} glass radii" +
                    $"{(DotSizeFor(lens) != 1f ? $", frame size {DotSizeFor(lens):0.00}" : "")}): every mode of this glass shows the same dirt, and it no longer moves with the eye");
            return scale;
        }

        private static readonly Vector4 DustFrameNone = new Vector4(1f, 0f, 0f, 1f);

        private static Vector4 DustFrame(Renderer lens)
        {
            if (lens == null) return DustFrameNone;
            Transform root = lens.transform;
            for (int i = 0; i < 4 && root != null && !root.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase); i++) root = root.parent;
            if (root == null || !root.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase)) return DustFrameNone;
            Vector3 u = root.InverseTransformVector(lens.transform.TransformVector(axisU * radius));
            Vector3 v = root.InverseTransformVector(lens.transform.TransformVector(axisV * radius));
            float len = u.magnitude;
            if (len < 1e-7f || v.magnitude < 1e-7f) return DustFrameNone;
            Vector3 n = Vector3.Cross(u, v).normalized;
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            float big = ax >= ay && ax >= az ? n.x : ay >= az ? n.y : n.z;
            if (big < 0f) n = -n;
            Vector3 a = Vector3.right - n * n.x;
            if (a.sqrMagnitude < 0.05f) a = Vector3.up - n * n.y;
            a.Normalize();
            Vector3 b = Vector3.Cross(n, a);
            return new Vector4(Vector3.Dot(u, a) / len, Vector3.Dot(v, a) / len, Vector3.Dot(u, b) / len, Vector3.Dot(v, b) / len);
        }

        private static Vector2[] DustOffsets(Renderer lens, int layout)
        {
            bool eachRaid = DustEachRaid;
            WatchRaid();
            if (layout != dustLayoutFor || eachRaid != dustEachRaidFor)
            {
                dustLayoutFor = layout;
                dustEachRaidFor = eachRaid;
                dustOffsetsByKey.Clear();
                Plugin.Log.LogInfo($"[ScopeLens] dust layout {layout}" + (eachRaid ? ", new placement per scope each raid" : layout == 0 ? " (original placement)" : ": every layer's specks in new places"));
            }
            string key = eachRaid && lens != null ? DustKey(lens) : "";
            if (dustOffsetsByKey.TryGetValue(key, out Vector2[] known)) return known;
            var offsets = new Vector2[Settings.DustLayers];
            if (eachRaid || layout != 0)
            {
                int seed = eachRaid ? unchecked((int)(Fnv(key) ^ ((uint)dustRaid * 2654435761u)) + layout * 7919 + 17) : unchecked(layout * 7919 + 17);
                var random = new System.Random(seed);
                for (int i = 0; i < Settings.DustLayers; i++)
                    offsets[i] = new Vector2((float)(random.NextDouble() * 64.0), (float)(random.NextDouble() * 64.0));
            }
            dustOffsetsByKey[key] = offsets;
            return offsets;
        }

        private static bool DustOn()
        {
            if (Settings.DustVisibilityNow <= 0f) return false;
            for (int i = 0; i < Settings.DustLayers; i++)
                if (Settings.DustOpacity[i].Value > 0f && Settings.DustAmount[i].Value > 0f) return true;
            return false;
        }

        private static void RecordGameShadow(CommandBuffer command, Renderer lens, RenderTexture target, Texture camTex)
        {
            EnsureVignette(target);
            command.SetGlobalTexture(CamTexId, Texture2D.whiteTexture);
            command.SetRenderTarget(vigW);
            command.ClearRenderTarget(false, true, Color.clear);
            command.DrawRenderer(lens, nativeMaterial);
            command.SetGlobalTexture(CamTexId, Texture2D.blackTexture);
            command.SetRenderTarget(vigB);
            command.ClearRenderTarget(false, true, Color.clear);
            command.DrawRenderer(lens, nativeMaterial);
            command.SetGlobalTexture(CamTexId, camTex);

            command.SetGlobalTexture(VigWId, vigW);
            command.SetGlobalTexture(VigBId, vigB);
            command.SetGlobalVector(LightLevelId, new Vector4(2f, 0f, 1f / vigD.width, 1f / vigD.height));
            command.SetGlobalFloat(LightWideId, 1.25f);
            command.SetRenderTarget(vigD);
            command.ClearRenderTarget(false, true, Color.clear);
            command.DrawRenderer(lens, material, 0, 8);
            command.GenerateMips(vigD);
            if (Time.frameCount >= nextVigReadback)
            {
                nextVigReadback = Time.frameCount + 10;
                bool aligned = lastShift < AlignedShift;
                command.RequestAsyncReadback(vigD, 1, aligned ? shadowReadbackAligned : shadowReadbackOff);
            }

            command.SetGlobalVector(BlurSigmaId, new Vector4(VigSigma, VigSigma, VigSigma, VigSigma));
            command.GetTemporaryRT(VigAId, vigD.width, vigD.height, 0, FilterMode.Bilinear, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            command.GetTemporaryRT(VigBlurId, vigD.width, vigD.height, 0, FilterMode.Bilinear, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            command.SetGlobalTexture(LightSrcId, vigD);
            command.SetRenderTarget(VigAId);
            command.ClearRenderTarget(false, true, Color.clear);
            command.DrawRenderer(lens, material, 0, 4);
            command.SetGlobalTexture(LightSrcId, VigAId);
            command.SetRenderTarget(VigBlurId);
            command.ClearRenderTarget(false, true, Color.clear);
            command.DrawRenderer(lens, material, 0, 5);
            command.SetGlobalTexture(VigMapId, VigBlurId);
        }

        private static readonly Action<AsyncGPUReadbackRequest> shadowReadbackAligned = request => OnShadowReadback(request, true),
            shadowReadbackOff = request => OnShadowReadback(request, false);

        private static void OnShadowReadback(AsyncGPUReadbackRequest request, bool aligned)
        {
            try
            {
                if (request.hasError || request.layerCount < 1) return;
                int width = request.width, height = request.height;

                var data = request.GetData<ushort>();
                if (data.Length < width * height * 2) return;
                float max = 0f, area = 0f, sx = 0f, sy = 0f;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int i = (y * width + x) * 2;
                        float cover = Mathf.HalfToFloat(data[i + 1]);
                        if (!(cover > 0f)) continue;
                        area += cover; sx += cover * (x + 0.5f); sy += cover * (y + 0.5f);
                        if (cover <= 0.6f) continue;
                        float value = Mathf.HalfToFloat(data[i]) / cover;
                        if (!float.IsNaN(value) && value > max) max = value;
                    }
                vigK = Mathf.Max(max, vigK * 0.97f);
                if (!aligned || area < 20f || vigK <= 1e-4f) return;

                float cx = sx / area, cy = sy / area, lensRadius = Mathf.Sqrt(area / Mathf.PI);
                var sum = new float[VigBaseBins];
                var count = new float[VigBaseBins];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int i = (y * width + x) * 2;
                        float cover = Mathf.HalfToFloat(data[i + 1]);
                        if (!(cover > 0.6f)) continue;
                        float rr = new Vector2(x + 0.5f - cx, y + 0.5f - cy).magnitude / lensRadius;
                        int bin = Mathf.Clamp(Mathf.RoundToInt(rr * (VigBaseBins - 1)), 0, VigBaseBins - 1);
                        sum[bin] += Mathf.HalfToFloat(data[i]) / cover / vigK;
                        count[bin] += 1f;
                    }
                float previous = 1f;
                for (int b = 0; b < VigBaseBins; b++)
                {
                    float value = count[b] > 0f ? Mathf.Clamp(sum[b] / count[b], 0.05f, 1f) : previous;
                    vigBase[b] = vigBaseValid ? Mathf.Lerp(vigBase[b], value, 0.5f) : value;
                    previous = value;
                }
                vigBaseValid = true;
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning("[ScopeLens] game shadow readback failed: " + error.Message);
            }
        }

        private static void EnsureVignette(RenderTexture target)
        {
            int halfW = Mathf.Max(1, target.width / 2), halfH = Mathf.Max(1, target.height / 2);
            int quarterW = Mathf.Max(1, target.width / 4), quarterH = Mathf.Max(1, target.height / 4);
            if (vigW != null && vigW.width == halfW && vigW.height == halfH) return;
            ReleaseVignette();
            vigW = NewShadowTexture("Scope Lens Game Shadow White", halfW, halfH, false, RenderTextureFormat.RHalf);
            vigB = NewShadowTexture("Scope Lens Game Shadow Black", halfW, halfH, false, RenderTextureFormat.RHalf);
            vigD = NewShadowTexture("Scope Lens Game Shadow", quarterW, quarterH, true, RenderTextureFormat.RGHalf);
        }

        private static RenderTexture NewShadowTexture(string name, int width, int height, bool mips, RenderTextureFormat format)
        {
            var texture = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = mips,
                autoGenerateMips = false,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        private static void ReleaseVignette()
        {
            foreach (var texture in new[] { vigW, vigB, vigD })
                if (texture != null) { texture.Release(); Object.Destroy(texture); }
            vigW = vigB = vigD = null;
        }

        private static float ArcSigma()
        {
            float half = Mathf.Max(Settings.RimArcLength.Value, Settings.GhostRimArcLength.Value) * 0.5f * Mathf.Deg2Rad;
            return Mathf.Max(0.11f, 0.95f * half / 4f / 1.5f);
        }

        private const float StickSigma = 0.25f;

        private static float StickLight()
        {
            return Settings.RimArcNow > 0f ? Settings.RimArcStick.Value : 0f;
        }

        private static float StickGhost()
        {
            return Settings.GhostRimArcNow > 0f && Settings.Ghost1Now > 0f ? Settings.GhostRimArcStick.Value : 0f;
        }

        private static float DustPower() => 1f + 3f * Settings.DustSmallLightBoost.Value;

        private static float ArcPower() => 1f + 3f * Settings.RimArcSmallLightBoost.Value;
        private static float GhostPower() => 1f + 3f * Settings.GhostSmallLightBoost.Value;

        internal const float ArcBoostLevel = 0.4f, GhostBoostLevel = 1f, GhostBoostMaxLift = 15f;
        private const float GhostLiftSigma = 0.05f;

        private static void RecordLift(CommandBuffer command, Renderer lens, Vector4 lift, int source, int destination)
        {
            command.SetGlobalVector(LiftId, lift);
            command.SetGlobalTexture(LightSrcId, source);
            command.SetRenderTarget(destination);
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, 16);
        }

        internal const float DustBoostLevel = 0.2f;

        private static Vector2Int RecordBlurMap(CommandBuffer command, Renderer lens, RenderTexture target, float lensPixels,
            int downPass, Vector4 sigma, int idA, int idB, RenderTextureFormat format = RenderTextureFormat.ARGBHalf)
        {
            float narrow = float.MaxValue, wide = 0f;
            for (int c = 0; c < 4; c++)
                if (sigma[c] > 0f) { narrow = Mathf.Min(narrow, sigma[c]); wide = Mathf.Max(wide, sigma[c]); }
            if (wide <= 0f) narrow = wide = 0.01f;
            int scale = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(1, Mathf.CeilToInt(narrow * lensPixels / 6f))), 2, 64);
            int width = Mathf.Max(1, (target.width + scale - 1) / scale), height = Mathf.Max(1, (target.height + scale - 1) / scale);
            command.SetGlobalVector(LightLevelId, new Vector4(Mathf.Log(scale, 2f), 0f, 1f / width, 1f / height));
            command.SetGlobalFloat(LightWideId, 1f + 3f * wide + 0.05f);
            command.SetGlobalVector(BlurSigmaId, sigma);
            command.GetTemporaryRT(idA, width, height, 0, FilterMode.Bilinear, format, RenderTextureReadWrite.Linear);
            command.GetTemporaryRT(idB, width, height, 0, FilterMode.Bilinear, format, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(idA);
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, downPass);
            command.SetGlobalTexture(LightSrcId, idA);
            command.SetRenderTarget(idB);
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, 4);
            command.SetGlobalTexture(LightSrcId, idB);
            command.SetRenderTarget(idA);
            command.ClearRenderTarget(false, true, Color.clear);
            DrawLensPass(command, lens, 5);
            return new Vector2Int(width, height);
        }

        private static Material snapNoSmear, snapNoWarp;

        private static float LensPixels(Renderer lens, Camera camera, RenderTexture target)
        {
            Matrix4x4 m = GlassMatrix(lens);
            Vector3 c = camera.WorldToViewportPoint(m.MultiplyPoint3x4(center));
            Vector3 a = camera.WorldToViewportPoint(m.MultiplyPoint3x4(center + axisU * radius));
            Vector3 b = camera.WorldToViewportPoint(m.MultiplyPoint3x4(center + axisV * radius));
            float ra = new Vector2((a.x - c.x) * target.width, (a.y - c.y) * target.height).magnitude;
            float rb = new Vector2((b.x - c.x) * target.width, (b.y - c.y) * target.height).magnitude;
            float pixels = Mathf.Max(ra, rb);
            return float.IsNaN(pixels) || float.IsInfinity(pixels) || pixels < 4f ? target.height * 0.15f : pixels;
        }

        private static bool Describe(Renderer lens)
        {
            bool skipDigital = Settings.SkipDigital.Value;

            bool rawDigital = DigitalNow(lens);
            clipOnNow = rawDigital && (digitalClipOn != null || digitalBorrowed != null);
            bool digital = rawDigital && (clipOnNow ? Settings.SkipDigitalClipOn.Value : skipDigital);
            if (lens == cachedLens && rawDigital != cachedRawDigital)
                NoteOnce($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': night vision / thermal turned {(rawDigital ? "on" : "off")} while in use" +
                    (clipOnNow ? $" by the clip-on in front ('{(digitalClipOn != null ? digitalClipOn.name.Replace("(Clone)", "") : "-")}', " +
                        $"thermal / night vision part {(digitalBorrowed != null ? "'" + digitalBorrowed.name + "' borrowed from outside the scope" : "the scope's own")}; " +
                        $"Skip Night Vision / Thermal Clip-Ons {(Settings.SkipDigitalClipOn.Value ? "on" : "off")})" : "") +
                    $": effects {(digital ? "off" : rawDigital ? "kept on" : "on")}");
            cachedRawDigital = rawDigital;
            if (lens == cachedLens && skipDigital == cachedSkipDigital && digital == cachedDigital) return cachedAllowed;
            cachedLens = lens;
            cachedSkipDigital = skipDigital;
            cachedDigital = digital;
            bool allowed = true;
            string reason = null;
            if (allowed && digital)
            {
                allowed = false;
                reason = clipOnNow ? "night vision / thermal clip-on in front, Skip Night Vision / Thermal Clip-Ons on" : "night vision / thermal scope";
            }
            string scope = lens.name;
            for (Transform t = lens.transform; t != null; t = t.parent)
                if (t.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase)) { scope = t.name; break; }

            MeshFilter filterComponent = lens.GetComponent<MeshFilter>();
            RepairMissingLensMesh(lens, filterComponent);
            Mesh mesh = filterComponent != null ? filterComponent.sharedMesh : null;
            if (mesh == null && lens is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
            if (noPipMesh != null) mesh = noPipMesh;
            Bounds bounds = mesh != null ? mesh.bounds : lens.localBounds;
            Vector3 size = bounds.size;
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            axisN = thin == 0 ? Vector3.right : thin == 1 ? Vector3.up : Vector3.forward;
            axisU = thin == 0 ? Vector3.up : Vector3.right;
            axisV = thin == 2 ? Vector3.up : Vector3.forward;
            radius = 0.5f * Mathf.Min(Vector3.Dot(size, axisU), Vector3.Dot(size, axisV));
            center = bounds.center;
            baseCenter = center;
            baseRadius = radius;
            lensAspect = radius > 1e-5f ? 0.5f * Mathf.Max(Vector3.Dot(size, axisU), Vector3.Dot(size, axisV)) / radius : 1f;
            cachedAllowed = allowed && radius > 1e-5f;

            NoteOnce($"[ScopeLens] lens '{lens.name}' on '{scope}' | effect {(cachedAllowed ? "on" : "off (" + (reason ?? "no lens disc") + ")")} | " +
                $"mesh size {size.x:0.0000} x {size.y:0.0000} x {size.z:0.0000}, radius {radius:0.0000}");
            return cachedAllowed;
        }

        private static readonly HashSet<Renderer> lensRepairTried = new HashSet<Renderer>();

        private static void RepairMissingLensMesh(Renderer lens, MeshFilter filter)
        {
            if (noPipMesh != null) return;
            if (filter == null || filter.sharedMesh != null || !lensRepairTried.Add(lens)) return;
            try
            {
                Transform parent = lens.transform.parent;
                MeshFilter donor = null;
                if (parent != null)
                {
                    foreach (MeshFilter candidate in parent.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (candidate == filter || candidate.sharedMesh == null) continue;
                        string n = candidate.name.Replace(" ", "").ToLowerInvariant();
                        if (n.Contains("backlens")) { donor = candidate; break; }
                    }
                }
                if (donor == null)
                {
                    Plugin.Log.LogWarning($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}' has no mesh (the scope picture cannot show) " +
                        "and no back lens part was found beside it to borrow one from; left as it is");
                    return;
                }
                filter.sharedMesh = donor.sharedMesh;
                lens.transform.localScale = donor.transform.localScale;
                Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}' had no mesh (its scope picture was black): " +
                    $"gave it the mesh '{donor.sharedMesh.name}' and scale {donor.transform.localScale} of '{donor.name}', as the working variants have");
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens] lens '{lens.name}': the missing lens mesh could not be filled in ({error.Message})");
            }
        }

        private const float EdgeFloor = 0.3f;
        private const float ArcEdgeGap = 0.01f;

        private static RenderTexture seenTexture;

        private const float NonRoundAspect = 1.1f;
        private const string FitMethod = "2";

        private static readonly Vector3 NoFit = new Vector3(0f, 0f, 1f);

        private static readonly Dictionary<Renderer, Vector3> pictureFits = new Dictionary<Renderer, Vector3>();
        private static Vector3 baseCenter;
        private static float baseRadius, lensAspect = 1f;

        private static void ApplyPictureFit(Renderer lens)
        {
            Vector3 fit = pictureFits.TryGetValue(lens, out Vector3 f) ? f : NoFit;
            center = baseCenter + (axisU * fit.x + axisV * fit.y) * baseRadius;
            radius = baseRadius * fit.z;
        }

        private static Vector3 CircleThrough(List<Vector2> pts)
        {
            double sxx = 0, sxy = 0, syy = 0, sx = 0, sy = 0, sz = 0, sxz = 0, syz = 0, n = pts.Count;
            foreach (Vector2 p in pts)
            {
                double x = p.x, y = p.y, z = x * x + y * y;
                sxx += x * x; sxy += x * y; syy += y * y; sx += x; sy += y; sz += z; sxz += x * z; syz += y * z;
            }

            double[,] m = { { sxx, sxy, sx, -sxz }, { sxy, syy, sy, -syz }, { sx, sy, n, -sz } };
            for (int c = 0; c < 3; c++)
            {
                int piv = c;
                for (int r = c + 1; r < 3; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
                for (int k = 0; k < 4; k++) { double t = m[c, k]; m[c, k] = m[piv, k]; m[piv, k] = t; }
                if (Math.Abs(m[c, c]) < 1e-12) return NoFit;
                for (int r = 0; r < 3; r++)
                {
                    if (r == c) continue;
                    double f = m[r, c] / m[c, c];
                    for (int k = 0; k < 4; k++) m[r, k] -= f * m[c, k];
                }
            }
            double D = m[0, 3] / m[0, 0], E = m[1, 3] / m[1, 1], F = m[2, 3] / m[2, 2];
            double cx = -D / 2, cy = -E / 2, rr = cx * cx + cy * cy - F;
            return rr > 0 ? new Vector3((float)cx, (float)cy, (float)Math.Sqrt(rr)) : NoFit;
        }

        private const float FittedArcCap = 1.08f, FittedEdgeMax = 1.1f, FittedArcGap = 0.03f;

        private static float ArcRimFor(float lightEnd, bool fitted = false)
        {
            return fitted ? Mathf.Min(FittedArcCap, lightEnd - FittedArcGap) : Mathf.Min(SafeRadius, lightEnd - ArcEdgeGap);
        }

        private static readonly Dictionary<string, float> knownNudges = new Dictionary<string, float>();
        private static readonly Dictionary<Renderer, float> scopeNudges = new Dictionary<Renderer, float>();
        private const string ArcNudgeTag = "arc=";
        private const float MaxArcNudge = 0.3f;

        private static readonly Dictionary<string, Vector4> knownArcFits = new Dictionary<string, Vector4>();
        private static readonly Dictionary<Renderer, Vector4> scopeArcFits = new Dictionary<Renderer, Vector4>();
        private const string ArcFitTag = "arcfit=";
        private const float MaxArcShift = 0.2f, MinArcStretch = 0.8f, MaxArcStretch = 1.25f;
        private static readonly Vector4 NoArcFit = new Vector4(0f, 0f, 1f, 1f);
        private static readonly int ArcFitId = Shader.PropertyToID("_ArcFit");

        private static bool TryParseArcFit(string text, out Vector4 fit)
        {
            fit = NoArcFit;
            string[] v = text.Split(',');
            if (v.Length != 4) return false;
            var f = new float[4];
            for (int i = 0; i < 4; i++)
                if (!float.TryParse(v[i], NumberStyles.Float, CultureInfo.InvariantCulture, out f[i])) return false;
            if (Mathf.Abs(f[0]) > MaxArcShift || Mathf.Abs(f[1]) > MaxArcShift || f[2] < MinArcStretch || f[2] > MaxArcStretch ||
                f[3] < MinArcStretch || f[3] > MaxArcStretch) return false;
            fit = new Vector4(f[0], f[1], f[2], f[3]);
            return true;
        }

        private static bool IsNoArcFit(Vector4 fit) => (fit - NoArcFit).sqrMagnitude < 1e-8f;

        private static float ArcRimForLens(Renderer lens, float lightEnd)
        {
            float rim = ArcRimFor(lightEnd, IsFitted(lens));
            if (lens != null && scopeNudges.TryGetValue(lens, out float nudge)) rim = Mathf.Min(rim + nudge, IsFitted(lens) ? FittedEdgeMax : 1.02f);
            return Mathf.Max(rim, 0.1f);
        }

        private static bool IsFitted(Renderer lens)
        {
            return lens != null && pictureFits.TryGetValue(lens, out Vector3 fit) && fit != NoFit;
        }

        internal const float DefaultReadRim = 0.94f;
        private static float ReadRimFor(float eyepieceEdge, float lensPixels)
        {
            return Mathf.Min(SafeRadius, eyepieceEdge - 0.006f - 2.5f / Mathf.Max(lensPixels, 20f));
        }

        private static readonly float[] LensPulls = { 0.0001f, 0.001f, 0.004f, 0.008f, 0.015f };
        private static readonly Dictionary<Renderer, int> lensPullStep = new Dictionary<Renderer, int>();

        private static readonly HashSet<Renderer> lensPullDone = new HashSet<Renderer>();

        private static float LensPullFor(Renderer lens)
        {
            return lensPullStep.TryGetValue(lens, out int step) && step > 0 ? LensPulls[step] : LensPulls[0];
        }

        private static readonly Dictionary<string, Vector2> knownScopes = new Dictionary<string, Vector2>();

        private static readonly Dictionary<string, Vector3> knownFits = new Dictionary<string, Vector3>();

        private static readonly Dictionary<string, Vector3> knownShapes = new Dictionary<string, Vector3>();
        private static readonly Dictionary<Renderer, Vector3> scopeShapes = new Dictionary<Renderer, Vector3>();
        private const string RimShapeTag = "rim=";

        private static bool TryParseShape(string text, out Vector3 shape)
        {
            shape = Vector3.zero;
            string[] v = text.Split(',');
            if (v.Length != 3 ||
                !float.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float a) ||
                !float.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float b) ||
                !float.TryParse(v[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float c)) return false;
            if (!(a > 0.3f && b > 0.3f && a < 3f && b < 3f && a * b - c * c > 0.1f)) return false;
            shape = new Vector3(a, b, c);
            return true;
        }

        private static readonly Dictionary<Renderer, string> scopeKeys = new Dictionary<Renderer, string>();
        private static readonly SortedDictionary<string, string> savedLines = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private const string ScopeFileName = "scopes.txt";
        private static bool scopesLoaded;

        private static string[] SavedLines(string name, out string from)
        {
            from = "the mod";
            using (Stream stream = typeof(LensEffect).Assembly.GetManifestResourceStream("ScopeGlassplay." + name + ".gz"))
            {
                if (stream == null) return null;
                using (var gz = new System.IO.Compression.GZipStream(stream, System.IO.Compression.CompressionMode.Decompress))
                using (var reader = new StreamReader(gz, System.Text.Encoding.UTF8))
                    return reader.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            }
        }

        private static void LoadKnownScopes()
        {
            if (scopesLoaded) return;
            scopesLoaded = true;
            try
            {
                string[] all = SavedLines(ScopeFileName, out string file);
                if (all == null) return;
                int loaded = 0, skipped = 0, renamed = 0, merged = 0;
                foreach (string raw in all)
                {
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    string line = raw;
                    string[] f = line.Split('\t');

                    string key = NormalizeKey(f[0]);
                    if (key != f[0])
                    {
                        renamed++;
                        line = key + line.Substring(f[0].Length);
                        f[0] = key;
                    }
                    if (savedLines.TryGetValue(key, out string earlier))
                    {
                        merged++;
                        if (!Later(f, earlier, 4)) continue;
                    }
                    if (f.Length >= 3 &&
                        float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float edge) && edge >= EdgeFloor && edge <= FittedEdgeMax &&
                        int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int step) && step >= 0 && step < LensPulls.Length)
                    {
                        knownScopes[f[0]] = new Vector2(edge, step);
                        knownFits.Remove(f[0]);
                        knownShapes.Remove(f[0]);

                        if (f.Length >= 9 && f[8] == FitMethod &&
                            float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float fx) &&
                            float.TryParse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float fy) &&
                            float.TryParse(f[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float fr) && fr > 0.1f)
                            knownFits[f[0]] = new Vector3(fx, fy, fr);
                        knownNudges.Remove(f[0]);
                        knownArcFits.Remove(f[0]);
                        foreach (string column in f)
                        {
                            if (column.StartsWith(ArcFitTag, StringComparison.Ordinal) && TryParseArcFit(column.Substring(ArcFitTag.Length), out Vector4 arcFit) &&
                                !IsNoArcFit(arcFit))
                                knownArcFits[f[0]] = arcFit;
                            if (column.StartsWith(RimShapeTag, StringComparison.Ordinal) && TryParseShape(column.Substring(RimShapeTag.Length), out Vector3 shape))
                                knownShapes[f[0]] = shape;
                            if (column.StartsWith(ArcNudgeTag, StringComparison.Ordinal) &&
                                float.TryParse(column.Substring(ArcNudgeTag.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float nudge) &&
                                Mathf.Abs(nudge) <= MaxArcNudge && Mathf.Abs(nudge) > 1e-4f)
                                knownNudges[f[0]] = nudge;
                        }
                        savedLines[f[0]] = line;
                        loaded++;
                    }
                    else skipped++;
                }
                Plugin.Log.LogInfo($"[ScopeLens] {loaded} saved scope entries read from {file}" + (skipped > 0 ? $" ({skipped} unreadable lines skipped)" : "") +
                    (renamed > 0 ? $"; {renamed} keys now stop at the sight (no weapon slot / gun part)" + (merged > 0 ? $", {merged} met another and the later entry was kept" : "") : ""));
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens] saved scope data could not be read ({error.Message}); scopes get no effect");
            }
        }

        private static string NormalizeKey(string key)
        {
            int bar = key.LastIndexOf('|');
            string path = bar >= 0 ? key.Substring(0, bar) : key, mesh = bar >= 0 ? key.Substring(bar) : "";
            string[] parts = path.Split('/');
            for (int i = 1; i < parts.Length; i++)
                if (parts[i].StartsWith("mod_", StringComparison.OrdinalIgnoreCase))
                    return string.Join("/", parts, 0, i) + mesh;
            return key;
        }

        private static bool Later(string[] candidate, string existingLine, int dateColumn)
        {
            if (existingLine == null) return true;
            string[] e = existingLine.Split('\t');
            string a = candidate.Length > dateColumn ? candidate[dateColumn] : "", b = e.Length > dateColumn ? e[dateColumn] : "";
            return string.CompareOrdinal(a, b) >= 0;
        }

        private static string ScopeKey(Renderer lens)
        {
            if (scopeKeys.TryGetValue(lens, out string key)) return key;
            var names = new List<string>();
            Transform t = lens.transform;
            for (int i = 0; i < 4 && t != null; i++, t = t.parent)
            {
                if (names.Count > 0 && t.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase)) break;
                names.Add(t.name.Replace("(Clone)", ""));
                if (t.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase)) break;
            }
            MeshFilter filter = lens.GetComponent<MeshFilter>();
            string path = string.Join("/", names);

            if (KeyAliases.TryGetValue(path, out string same))
            {
                if (notedAliases.Add(path)) Plugin.Log.LogInfo($"[ScopeLens] '{path}' is the same glass as '{same}': it uses that glass's saved frame and dirt");
                path = same;
            }
            Mesh keyMesh = filter != null ? filter.sharedMesh : null;
            if (filter != null && noPipMesh != null) keyMesh = noPipMesh;

            if (keyMesh != null && keyMesh.vertexCount == 0) return path + "|?";
            key = path + "|" + (keyMesh != null ? keyMesh.name : "?");
            scopeKeys[lens] = key;
            return key;
        }

        private static readonly Dictionary<string, string> KeyAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Reticle/Reticle_Lens_Attachment/Reticle_Lens_Attachment_Green", "Reticle/Reticle_Lens_Attachment/Reticle_Lens_Attachment_Red" },
            { "Reticle_Lens_Attachment/Reticle_Lens_Attachment_Green", "Reticle_Lens_Attachment/Reticle_Lens_Attachment_Red" },
        };
        private static readonly HashSet<string> notedAliases = new HashSet<string>();

        private static void RecallScope(Renderer lens)
        {
            LoadKnownScopes();
            string key = ScopeKey(lens);
            if (!knownScopes.TryGetValue(key, out Vector2 known)) return;

            bool hasFit = knownFits.TryGetValue(key, out Vector3 fit);
            if (lensAspect > NonRoundAspect && !hasFit) return;
            if (hasFit) pictureFits[lens] = fit;
            if (knownShapes.TryGetValue(key, out Vector3 knownShape)) scopeShapes[lens] = knownShape;
            if (knownNudges.TryGetValue(key, out float knownNudge)) scopeNudges[lens] = knownNudge;
            if (knownArcFits.TryGetValue(key, out Vector4 knownArcFit)) scopeArcFits[lens] = knownArcFit;
            int step = Mathf.Clamp((int)known.y, 0, LensPulls.Length - 1);
            scopeShown[lens] = known.x;
            lensPullStep[lens] = step;
            lensPullDone.Add(lens);
            Plugin.Log.LogInfo($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': saved eyepiece edge {known.x:0.00}" +
                (step > 0 ? $", redrawn {LensPulls[step] * 1000f:0.#} mm nearer the eye" : ""));
        }

        private static readonly HashSet<string> notedNoData = new HashSet<string>();

        private static void NoteNoSavedData(Renderer lens, string kind, string why)
        {
            string key = ScopeKey(lens);
            if (notedNoData.Count > 200 || !notedNoData.Add(key)) return;
            Transform root = lens.transform;
            while (root.parent != null && !root.parent.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase)) root = root.parent;
            string item = root.parent != null ? root.name.Replace("(Clone)", "") : ScopeName(lens);
            Plugin.Log.LogInfo($"[ScopeLens] {kind} '{item}' ({ScopeName(lens).Replace("(Clone)", "")}, model path '{key}'): {why}, so no effect on it. " +
                "If this sight should be supported, another mod may have replaced its model.");
        }

        private static string ScopeName(Renderer lens)
        {
            for (Transform t = lens.transform; t != null; t = t.parent)
                if (t.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase)) return t.name;
            return lens.transform.parent != null ? lens.transform.parent.name : lens.name;
        }

        private static Renderer digitalLens;
        private static OpticSight digitalSight;
        private static bool digitalFailed;

        private static Transform digitalClipOn, digitalBorrowed;
        private static bool clipOnNow;

        private static Transform SightRoot(Transform part)
        {
            Transform t = part;
            while (t != null && t.parent != null && !t.parent.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase)) t = t.parent;
            return t != null && t.parent != null ? t : null;
        }

        private static bool IsDigitalDevice(Transform root, Transform skip)
        {
            if (root == null) return false;
            foreach (ScopeThermalVisionData t in root.GetComponentsInChildren<ScopeThermalVisionData>(true))
                if (t != null && t.ThermalVision && (skip == null || !t.transform.IsChildOf(skip)) && SightRoot(t.transform) == root) return true;
            foreach (ScopeNightVisionData n in root.GetComponentsInChildren<ScopeNightVisionData>(true))
                if (n != null && n.NightVision && (skip == null || !n.transform.IsChildOf(skip)) && SightRoot(n.transform) == root) return true;
            return false;
        }

        private static Transform FindClipOn(Renderer lens)
        {
            Transform own = SightRoot(lens.transform);
            Transform holder = own != null ? SightRoot(own.parent.parent) : null;
            bool clipOn = holder != null && IsDigitalDevice(holder, own);
            NoteOnce($"[ScopeLens] lens '{lens.name}' on '{ScopeName(lens)}': sight item '{(own != null ? own.name : "none")}', " +
                $"mounted in '{(holder != null ? holder.name : "nothing (a weapon or mount slot)")}'" +
                (clipOn ? ": that is a night vision / thermal clip-on in front, so Skip Night Vision / Thermal Clip-Ons decides while it is in use" : ""));
            return clipOn ? holder : null;
        }

        private static bool DigitalNow(Renderer lens)
        {
            try
            {
                if (lens != digitalLens)
                {
                    digitalLens = lens;
                    digitalSight = null;
                    foreach (OpticSight sight in lens.GetComponentsInParent<OpticSight>(true))
                        if (sight.LensRenderer == lens) { digitalSight = sight; break; }
                    if (digitalSight == null) digitalSight = lens.GetComponentInParent<OpticSight>();
                    digitalClipOn = FindClipOn(lens);
                }
                digitalBorrowed = null;
                if (digitalSight == null) return false;
                ScopeData data = digitalSight.ScopeData != null ? digitalSight.ScopeData : digitalSight.GetComponent<ScopeData>();
                if (data == null) return false;
                bool night = data.NightVisionData != null && data.NightVisionData.NightVision;
                bool thermal = data.ThermalVisionData != null && data.ThermalVisionData.ThermalVision;

                Transform own = SightRoot(lens.transform);
                if (own != null)
                {
                    if (thermal && !data.ThermalVisionData.transform.IsChildOf(own)) digitalBorrowed = data.ThermalVisionData.transform;
                    else if (night && !data.NightVisionData.transform.IsChildOf(own)) digitalBorrowed = data.NightVisionData.transform;
                }
                return night || thermal;
            }
            catch (Exception error)
            {
                if (!digitalFailed)
                {
                    digitalFailed = true;
                    Plugin.Log.LogWarning("[ScopeLens] could not read the scope's night vision / thermal flags: " + error.Message);
                }
                return false;
            }
        }

        private static void SetLookUniforms(Renderer lens, Vector2 shift, bool dot)
        {
            material.SetTexture(CopyId, copy);
            material.SetVector(FtoClipId, Vector4.zero);

            material.SetVector(DotLeakId, new Vector4(dot && Settings.RedDotLightLeak != null ? Mathf.Clamp(Settings.RedDotLightLeak.Value, 0f, 0.3f) : 0f, 0f, 0f, 0f));
            material.SetVector(CenterId, center);
            material.SetVector(AxisUId, axisU);
            material.SetVector(AxisVId, axisV);
            material.SetFloat(RadiusId, radius);
            material.SetVector(EyeShiftId, new Vector4(shift.x, shift.y, 1f, 0f));

            material.SetVector(LookId, new Vector4(Settings.DistortionNow, Settings.FringeNow, Settings.SmearNow, SafeRadius));
            material.SetVector(ShadowId, new Vector4(Settings.ShadowSoftness.Value, Settings.ShadowDarknessNow, Settings.RimGlow.Value, RimWidth));
            material.SetVector(GhostId, new Vector4(Settings.Ghost1Now, Settings.GhostSize.Value, Settings.GhostFringe.Value, Settings.GhostThreshold.Value));
            material.SetTexture(BrightId, bright);
            material.SetTexture(GhostTexId, ghosts);
            material.SetVector(Ghost2Id, new Vector4(Settings.Ghost2Now, SafeRadius, Settings.Ghost2Size.Value, Settings.Ghost2Blur.Value));
            material.SetVector(Ghost3Id, new Vector4(Settings.Ghost3Now, Settings.Ghost3Size.Value, Settings.Ghost3Blur.Value, Settings.GhostBlur.Value));
            material.SetVector(TubeId, Vector4.zero);
            material.SetVector(GlareId, new Vector4(Settings.VeilStrength.Value, Settings.LightFloor.Value, 0f, 0f));
            material.SetVector(StickId, new Vector4(Settings.RimArcStick.Value, Settings.GhostRimArcStick.Value, Settings.RimArcStickBlur.Value, Settings.GhostRimArcStickBlur.Value));
            material.SetVector(Stick2Id, new Vector4(Settings.RimArcStickStrength.Value, Settings.GhostRimArcStickStrength.Value,
                0.5f * Mathf.Max(Settings.LightFloor.Value, 0.1f), 0f));
            material.SetVector(RimId, new Vector4(Settings.RimDistortion.Value, Settings.RimDistortionWidth.Value, Settings.RimDistortionStrongerOnly.Value ? 1f : 0f, Settings.EdgeDistortionAnchor.Value));
            material.SetVector(EdgeId, new Vector4(Settings.LightEdgeBrightness.Value, Settings.LightEdgeBlur.Value,
                vigReady && vigK > 1e-4f ? 1f : 0f, Settings.GhostsHiddenInShadow.Value));
            float shown = scopeShown.TryGetValue(lens, out float savedShown) ? savedShown : 1f;
            material.SetVector(ArcRimId, new Vector4(ArcRimForLens(lens, shown), shown, 0f, 0f));
            material.SetVector(ArcFitId, scopeArcFits.TryGetValue(lens, out Vector4 arcFit) ? arcFit : NoArcFit);

            material.SetVector(ArcShapeId, scopeShapes.TryGetValue(lens, out Vector3 rimShape) ? new Vector4(rimShape.x, rimShape.y, rimShape.z, 1f) : new Vector4(1f, 1f, 0f, 0f));
            material.SetFloat(LensPullId, LensPullFor(lens));
            material.SetVector(DebugId, Vector4.zero);
            material.SetVector(VigId, new Vector4(vigK > 1e-4f ? 1f / vigK : 0f, vigReady && vigK > 1e-4f ? Settings.EdgeFollowsShadow.Value : 0f, Settings.ShadowPull.Value, vigBaseValid ? 1f : 0f));
            for (int b = 0; b < VigBaseBins / 4; b++)
                vigBaseVectors[b] = new Vector4(vigBase[b * 4], vigBase[b * 4 + 1], vigBase[b * 4 + 2], vigBase[b * 4 + 3]);
            material.SetVectorArray(VigBaseId, vigBaseVectors);
            material.SetVector(Arc2Id, new Vector4(Settings.RimArcWidth.Value, Settings.RimArcReach.Value, Settings.GhostRimArcWidth.Value, Settings.GhostRimArcReach.Value));
            material.SetVector(ArcId, new Vector4(Settings.RimArcNow, ArcHalfAngle(Settings.RimArcLength.Value),
                Settings.GhostRimArcNow, ArcHalfAngle(Settings.GhostRimArcLength.Value)));
            material.SetVector(DustId, new Vector4(Settings.DustReach.Value, Settings.DustVisibilityNow, DustPower(), DustBoostLevel * Settings.DustSmallLightBoost.Value));
            Vector2[] offsets = DustOffsets(lens, 0);
            float dustOnGlass = dot ? DustGlassScale(lens) : 0f;
            Vector4 dustFrame = dustOnGlass > 0f ? DustFrame(lens) : DustFrameNone;
            for (int i = 0; i < Settings.DustLayers; i++)
            {
                dustA[i] = new Vector4(Settings.DustIrregular[i].Value, Settings.DustSize[i].Value, Settings.DustBlur[i].Value, Settings.DustOpacity[i].Value);
                float w = i == 0 ? dustOnGlass : i >= 1 && i <= 4 ? dustFrame[i - 1] : 0f;
                dustB[i] = new Vector4(Settings.DustAmount[i].Value, offsets[i].x, offsets[i].y, w);
            }
            material.SetVectorArray(DustAId, dustA);
            material.SetVectorArray(DustBId, dustB);
            if (dot)
            {
                material.SetVector(ShadowId, new Vector4(Settings.ShadowSoftness.Value, 0f, 0f, RimWidth));
                material.SetVector(TubeId, Vector4.zero);
                material.SetVector(EdgeId, new Vector4(Settings.LightEdgeBrightness.Value, Settings.LightEdgeBlur.Value, 0f, Settings.GhostsHiddenInShadow.Value));
                material.SetVector(VigId, Vector4.zero);
                material.SetVector(ArcRimId, new Vector4(ArcRimFor(1f), 1f, 0f, 0f));
                material.SetVector(ArcShapeId, new Vector4(1f, 1f, 0f, 0f));
                material.SetVector(ArcFitId, NoArcFit);
                material.SetFloat(LensPullId, LensPulls[0]);
            }
            else
            {
                material.SetVector(ShapeInfoId, Vector4.zero);
                material.SetVector(ReticleInfoId, Vector4.zero);
            }
        }

        private static void UpdateMaterial(Renderer lens, Camera camera)
        {
            Matrix4x4 toWorld = lens.localToWorldMatrix;
            Vector3 c = toWorld.MultiplyPoint3x4(center);
            Vector3 u = toWorld.MultiplyVector(axisU), v = toWorld.MultiplyVector(axisV), n = toWorld.MultiplyVector(axisN);
            Vector3 d = camera.transform.position - c;
            Vector2 eyeMm = new Vector2(Vector3.Dot(d, u.normalized), Vector3.Dot(d, v.normalized)) * 1000f;

            if (stateFrame != Time.frameCount)
            {
                float now = Time.unscaledTime;
                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
                if (lens != stateLens || now - lastSeen > NewAimGapSeconds)
                {
                    baseline = Vector2.zero;
                    stateLens = lens;
                    dt = 0f;
                }
                stateFrame = Time.frameCount;
                lastSeen = now;
                zoom = CurrentZoom();

                if (Settings.Compensate.Value)
                {
                    if ((eyeMm - baseline).magnitude < BaselineGateMm)
                        baseline += (eyeMm - baseline) * (1f - Mathf.Exp(-dt / BaselineSeconds));
                    baseline = Vector2.ClampMagnitude(baseline, BaselineMaxMm);
                }
                else baseline = Vector2.zero;
            }

            float pupilMm = Mathf.Clamp(Settings.ObjectiveMm.Value / Mathf.Max(zoom, 1f) * 0.5f, 0.5f, 20f);
            float boxMm = Mathf.Max(0.05f, pupilMm * Settings.EyeBoxScale.Value);
            Vector2 shift = (eyeMm - baseline) / boxMm;
            shift = Vector2.ClampMagnitude(shift, 3f);
            lastShift = shift.magnitude;

            SetLookUniforms(lens, shift, false);
        }

        private static float ArcHalfAngle(float degrees)
        {
            return Mathf.Clamp(degrees, 1f, 360f) * 0.5f * Mathf.Deg2Rad;
        }

        private static float CurrentZoom()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return 1f;
                GameWorld world = Singleton<GameWorld>.Instance;
                Player player = world != null ? world.MainPlayer : null;
                var animation = player != null ? player.ProceduralWeaponAnimation : null;
                var sight = animation?.CurrentAimingMod;
                float value = sight != null ? sight.GetCurrentOpticZoom() : 1f;
                return value > 0.1f && !float.IsNaN(value) && !float.IsInfinity(value) ? value : 1f;
            }
            catch
            {
                return 1f;
            }
        }

        private static void EnsureMaterial()
        {
            if (material != null) return;
            using (var stream = typeof(LensEffect).Assembly.GetManifestResourceStream(Resource))
            {
                if (stream == null) throw new InvalidOperationException("embedded shader bundle is missing");
                using (var bytes = new MemoryStream())
                {
                    stream.CopyTo(bytes);
                    bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                }
            }
            if (bundle == null) throw new InvalidOperationException("shader bundle failed to load");
            Shader shader = null;
            foreach (Shader candidate in bundle.LoadAllAssets<Shader>())
                if (candidate.name == ShaderName) shader = candidate;
            if (shader == null || !shader.isSupported) throw new NotSupportedException("lens shader is unavailable on this GPU");
            material = new Material(shader) { name = "Scope Lens Effects", hideFlags = HideFlags.HideAndDontSave };
            Plugin.Log.LogInfo("[ScopeLens] lens shader loaded");
        }

        private static void EnsureCopy(RenderTexture target)
        {
            if (copy != null && copy.width == target.width && copy.height == target.height &&
                copy.graphicsFormat == target.graphicsFormat) return;
            ReleaseCopy();
            RenderTextureDescriptor descriptor = target.descriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.useMipMap = true;
            descriptor.autoGenerateMips = false;
            descriptor.mipCount = -1;
            descriptor.enableRandomWrite = false;
            descriptor.bindMS = false;
            copy = new RenderTexture(descriptor)
            {
                name = "Scope Lens Copy",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            copy.Create();

            descriptor.colorFormat = RenderTextureFormat.ARGBHalf;
            descriptor.sRGB = false;
            bright = new RenderTexture(descriptor)
            {
                name = "Scope Lens Bright",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            bright.Create();
            ghosts = new RenderTexture(descriptor)
            {
                name = "Scope Lens Ghosts",
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            ghosts.Create();
        }

        internal static void Fail(Exception error)
        {
            if (Disabled) return;
            Disabled = true;
            Plugin.Log.LogError("[ScopeLens] turned off for this session after an error: " + error);
        }

        internal static void FailRedDot(Exception error)
        {
            if (RedDotDisabled) return;
            RedDotDisabled = true;
            Plugin.Log.LogError("[ScopeLens] red dot effects turned off for this session after an error: " + error);
        }

        internal static void FailUnmarkedRedDot(Exception error)
        {
            if (UnmarkedRedDotDisabled) return;
            UnmarkedRedDotDisabled = true;
            Plugin.Log.LogError("[ScopeLens] effects on red dots the game does not mark turned off for this session after an error: " + error);
        }

        private static bool besideDisabled;

        internal static void FailBeside(Exception error)
        {
            if (besideDisabled) return;
            besideDisabled = true;
            Plugin.Log.LogError("[ScopeLens] effects on a 1x sight in magnifier mode turned off for this session after an error: " + error);
        }

        private static readonly int NonJitteredProjId = Shader.PropertyToID("NonJitteredProj");
        private static readonly int ShapeRId = Shader.PropertyToID("_ShapeR");
        private static readonly int ShapeInfoId = Shader.PropertyToID("_ShapeInfo");
        private static readonly int ShapeScaleId = Shader.PropertyToID("_ShapeScale");
        private static readonly int DotDepthId = Shader.PropertyToID("_ScopeLensDotDepth");
        private static readonly int DotDepthArmsId = Shader.PropertyToID("_ScopeLensDotDepthArms");
        private static readonly int FixedFrameId = Shader.PropertyToID("_SgFixedFrame");
        private static bool frameFixed;
        private const int ShapeMaskPass = 10, BodyDepthPass = 11;

        private const int ShapeBins = 128, ShapeSize = 512;
        private static readonly float[] Circle = Enumerable.Repeat(1f, ShapeBins).ToArray();
        private static Renderer dotLens;
        private static bool dotAllowed, dotSkipDigital;
        private static Vector3 dotCenter, dotAxisU, dotAxisV;
        private static float dotRadius, dotExtent, dotHalfU, dotHalfV;

        private static readonly Dictionary<Renderer, float[]> shapes = new Dictionary<Renderer, float[]>();
        private static readonly Dictionary<Renderer, float[]> visibleShapes = new Dictionary<Renderer, float[]>();

        private const float DotWide = 1.3f;
        private static readonly int DotWideId = Shader.PropertyToID("_DotWide");

        private const int GlassDepthPass = 24, ParallaxPass = 25, ParallaxSmoothPass = 29;
        private const int ParallaxHeightsPass = 30, ParallaxDecidePass = 31;
        private static readonly int ShapeCentreId = Shader.PropertyToID("_ScopeLensShapeCentre");
        private static RenderTexture parallaxCentre;
        private static readonly int ParallaxRatioId = Shader.PropertyToID("_ScopeLensParallaxRatio");
        private static readonly int ParallaxHeightsId = Shader.PropertyToID("_ScopeLensParallaxHeights");

        private static readonly int ShapeSrc2Id = Shader.PropertyToID("_ScopeLensShapeSrc2");
        private static readonly int ParallaxModeId = Shader.PropertyToID("_ParallaxMode");

        private static readonly int ParallaxFromId = Shader.PropertyToID("_ParallaxFrom");
        private static readonly int ParallaxToId = Shader.PropertyToID("_ParallaxTo");
        private static readonly int ShapeSrcId = Shader.PropertyToID("_ScopeLensShapeSrc");
        private static readonly Dictionary<Renderer, Vector3> heldEyes = new Dictionary<Renderer, Vector3>();
        private static readonly Dictionary<Renderer, Vector3?> savedEyes = new Dictionary<Renderer, Vector3?>();
        private static readonly HashSet<Renderer> notedParallax = new HashSet<Renderer>();
        private static RenderTexture parallaxShape, parallaxSeen;
        private static MaterialPropertyBlock parallaxShapeProps, parallaxSeenProps;

        private const int VisibleEdgePass = 32;
        private static readonly int DotDepthTexId = Shader.PropertyToID("_ScopeLensDotDepth");
        private static readonly int VisCentreId = Shader.PropertyToID("_VisCentre");
        private static readonly int VisUId = Shader.PropertyToID("_VisU");
        private static readonly int VisVId = Shader.PropertyToID("_VisV");
        private static readonly int VisNId = Shader.PropertyToID("_VisN");
        private static bool parallaxBound;
        private static RenderTexture visibleShape, visibleSeen;
        private static MaterialPropertyBlock visibleShapeProps, visibleSeenProps;

        private const int FrameBlendPass = 33;
        private const float FrameBlendSeconds = 0.2f;
        private static readonly int FrameBlendId = Shader.PropertyToID("_ScopeLensFrameBlend");
        private static readonly int FrameBlendPrevId = Shader.PropertyToID("_ScopeLensFrameBlendPrev");
        private static readonly int FrameBlendStepId = Shader.PropertyToID("_FrameBlendStep");
        private static readonly RenderTexture[] frameBlend = new RenderTexture[2];
        private static int frameBlendCurrent;
        private static Renderer frameBlendLens;
        private static float frameBlendLastTime = -100f;
        private static MaterialPropertyBlock frameBlendProps;

        private static void RecordFrameBlend(CommandBuffer command, Renderer lens, Mesh quad)
        {
            for (int i = 0; i < 2; i++)
                if (frameBlend[i] == null || !frameBlend[i].IsCreated())
                {
                    frameBlend[i] = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                    {
                        name = "Scope Lens Red Dot Frame Slide " + i,
                        filterMode = FilterMode.Point,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    frameBlend[i].Create();
                    frameBlendLens = null;
                }
            float now = Time.unscaledTime;
            float step = lens != frameBlendLens || now - frameBlendLastTime > 0.5f
                ? 1f
                : Mathf.Clamp(Time.unscaledDeltaTime / FrameBlendSeconds, 0f, 0.999f);
            frameBlendLens = lens;
            frameBlendLastTime = now;
            RenderTexture previous = frameBlend[frameBlendCurrent];
            frameBlendCurrent = 1 - frameBlendCurrent;
            RenderTexture current = frameBlend[frameBlendCurrent];
            frameBlendProps = frameBlendProps ?? new MaterialPropertyBlock();
            frameBlendProps.SetTexture(FrameBlendPrevId, previous);
            frameBlendProps.SetFloat(FrameBlendStepId, step);
            command.SetRenderTarget(new RenderTargetIdentifier(current));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, FrameBlendPass, frameBlendProps);
            command.SetGlobalTexture(FrameBlendId, current);
        }

        private static void RecordVisibleEdge(CommandBuffer command, Renderer lens, RenderTexture target)
        {
            if (visibleShape == null || !visibleShape.IsCreated()) visibleShape = NewStrip("Scope Lens Red Dot Frame Seen This View");
            if (visibleSeen == null || !visibleSeen.IsCreated()) visibleSeen = NewStrip("Scope Lens Red Dot Seen Edge This View");
            visibleShapeProps = visibleShapeProps ?? new MaterialPropertyBlock();
            visibleSeenProps = visibleSeenProps ?? new MaterialPropertyBlock();

            Vector3 normalOS = Vector3.Cross(dotAxisU, dotAxisV);
            Matrix4x4 glassToWorld = GlassMatrix(lens);
            float radiusWS = glassToWorld.MultiplyVector(dotAxisU * dotRadius).magnitude;
            foreach (MaterialPropertyBlock props in new[] { visibleShapeProps, visibleSeenProps })
            {
                props.SetVector(VisCentreId, dotCenter + (Vector3)drawShiftOS);
                props.SetVector(VisUId, dotAxisU * dotRadius);
                props.SetVector(VisVId, dotAxisV * dotRadius);
                props.SetVector(VisNId, new Vector4(normalOS.x, normalOS.y, normalOS.z, radiusWS));
            }
            visibleShapeProps.SetTexture(ShapeSrcId, parallaxShape);
            visibleSeenProps.SetTexture(ShapeSrcId, parallaxSeen);
            float follows = IsFollowDot(lens) ? 1f : 0f;
            visibleShapeProps.SetFloat(FrontFollowsId, follows);
            visibleSeenProps.SetFloat(FrontFollowsId, follows);
            command.SetGlobalMatrix(GlassToWorldId, glassToWorld);
            command.SetGlobalTexture(DotDepthTexId, new RenderTargetIdentifier(DotDepthId));
            Mesh quad = StripQuad();
            command.SetRenderTarget(new RenderTargetIdentifier(visibleShape));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, VisibleEdgePass, visibleShapeProps);
            command.SetRenderTarget(new RenderTargetIdentifier(visibleSeen));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, VisibleEdgePass, visibleSeenProps);
            command.SetRenderTarget(new RenderTargetIdentifier(target), new RenderTargetIdentifier(DotDepthId));
            material.SetTexture(ShapeLiveId, visibleShape);
            material.SetTexture(ShapeSeenId, visibleSeen);
        }

        private static Vector3 EyeInLens(Renderer lens, Camera camera)
        {
            Vector3 os = GlassMatrix(lens).inverse.MultiplyPoint3x4(camera.transform.position) - dotCenter;
            Vector3 normal = Vector3.Cross(dotAxisU, dotAxisV);
            float r = Mathf.Max(dotRadius, 1e-6f);
            return new Vector3(Vector3.Dot(os, dotAxisU) / r, Vector3.Dot(os, dotAxisV) / r, Vector3.Dot(os, normal) / r);
        }

        private static void BindFrame(CommandBuffer command, Renderer lens, Texture frame, Texture seen, Vector3? savedFrom, Vector3 eyeNow)
        {
            frameFixed = savedFrom == null || IsOpenDot(lens);

            if (savedFrom != null && knownDotPlanes.Count > 0 && PlaneFor(lens) > 0f) { savedFrom = FromPlane(lens, savedFrom.Value); eyeNow = FromPlane(lens, eyeNow); }
            if (savedFrom == null || !Settings.RedDotFrameDepth.Value)
            {
                material.SetTexture(ShapeLiveId, frame);
                material.SetTexture(ShapeSeenId, seen);
                material.SetTexture(ShapeCentreId, Texture2D.blackTexture);
                return;
            }
            if (parallaxShape == null || !parallaxShape.IsCreated()) parallaxShape = NewStrip("Scope Lens Red Dot Frame For This Eye");
            if (parallaxSeen == null || !parallaxSeen.IsCreated()) parallaxSeen = NewStrip("Scope Lens Red Dot Seen Edge For This Eye");
            parallaxShapeProps = parallaxShapeProps ?? new MaterialPropertyBlock();
            parallaxSeenProps = parallaxSeenProps ?? new MaterialPropertyBlock();
            parallaxShapeProps.SetTexture(ShapeSrcId, frame);
            parallaxShapeProps.SetTexture(ShapeSrc2Id, seen);
            parallaxShapeProps.SetFloat(ParallaxModeId, 0f);
            float follows = IsFollowDot(lens) ? 1f : 0f;
            parallaxShapeProps.SetFloat(FrontFollowsId, follows);
            parallaxSeenProps.SetFloat(FrontFollowsId, follows);
            parallaxSeenProps.SetTexture(ShapeSrcId, frame);
            parallaxSeenProps.SetTexture(ShapeSrc2Id, seen);
            parallaxSeenProps.SetFloat(ParallaxModeId, 1f);
            command.SetGlobalVector(ParallaxFromId, savedFrom.Value);
            command.SetGlobalVector(ParallaxToId, eyeNow);
            Mesh quad = StripQuad();

            command.GetTemporaryRT(ParallaxHeightsId, ShapeBins, 1, 0, FilterMode.Point, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(ParallaxHeightsId));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, ParallaxHeightsPass, parallaxShapeProps);
            command.SetGlobalTexture(ParallaxHeightsId, new RenderTargetIdentifier(ParallaxHeightsId));

            if (parallaxCentre == null || !parallaxCentre.IsCreated())
            {
                parallaxCentre = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                {
                    name = "Scope Lens Red Dot Window Centre",
                    filterMode = FilterMode.Point,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                parallaxCentre.Create();
            }

            command.GetTemporaryRT(ParallaxRatioId, ShapeBins, 1, 0, FilterMode.Point, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            command.SetRenderTarget(new RenderTargetIdentifier(ParallaxRatioId));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, ParallaxPass, parallaxShapeProps);
            command.SetGlobalTexture(ParallaxRatioId, new RenderTargetIdentifier(ParallaxRatioId));
            command.SetRenderTarget(new RenderTargetIdentifier(parallaxCentre));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, ParallaxDecidePass, parallaxShapeProps);
            material.SetTexture(ShapeCentreId, parallaxCentre);
            RecordFrameBlend(command, lens, quad);
            command.SetRenderTarget(new RenderTargetIdentifier(parallaxShape));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, ParallaxSmoothPass, parallaxShapeProps);
            command.SetRenderTarget(new RenderTargetIdentifier(parallaxSeen));
            command.DrawMesh(quad, Matrix4x4.identity, material, 0, ParallaxSmoothPass, parallaxSeenProps);
            command.ReleaseTemporaryRT(ParallaxRatioId);
            command.ReleaseTemporaryRT(ParallaxHeightsId);
            material.SetTexture(ShapeLiveId, parallaxShape);
            material.SetTexture(ShapeSeenId, parallaxSeen);
            parallaxBound = true;
            if (notedParallax.Add(lens))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': saved frame redrawn for where the eye is");
        }

        private const float LiveWide = DotWide;
        private static readonly int ShapeLiveId = Shader.PropertyToID("_ScopeLensShapeLive");
        private static readonly int WholeRId = Shader.PropertyToID("_WholeR");
        private static readonly int GlassToWorldId = Shader.PropertyToID("_GlassToWorld");
        private static RenderTexture liveShape, liveSeen;
        private static readonly int ShapeSeenId = Shader.PropertyToID("_ScopeLensShapeSeen");
        private static Mesh stripQuad;

        private static RenderTexture NewStrip(string name)
        {
            var strip = new RenderTexture(ShapeBins, 1, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave,
            };
            strip.Create();
            return strip;
        }

        private static Mesh StripQuad()
        {
            if (stripQuad != null) return stripQuad;
            stripQuad = new Mesh { name = "Scope Lens Strip", hideFlags = HideFlags.HideAndDontSave };
            stripQuad.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, -1f, 0f) };
            stripQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            stripQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            return stripQuad;
        }

        private static readonly Dictionary<Renderer, RenderTexture[]> heldFrames = new Dictionary<Renderer, RenderTexture[]>();

        private static bool IsAiming()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return false;
                Player player = Singleton<GameWorld>.Instance?.MainPlayer;
                return player != null && player.ProceduralWeaponAnimation != null && player.ProceduralWeaponAnimation.IsAiming;
            }
            catch { return false; }
        }

        private static void ReleaseHeld(RenderTexture[] held)
        {
            foreach (RenderTexture strip in held)
                if (strip != null) { strip.Release(); Object.Destroy(strip); }
        }

        private const string RedDotFileName = "red-dots.txt";
        private static readonly Dictionary<string, float[][]> knownDots = new Dictionary<string, float[][]>();
        private static readonly SortedDictionary<string, string> savedDotLines = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private static bool dotsLoaded;
        private static readonly Dictionary<Renderer, Texture2D[]> savedFrames = new Dictionary<Renderer, Texture2D[]>();
        private static readonly Dictionary<Renderer, float> heldAimTime = new Dictionary<Renderer, float>();
        private static readonly HashSet<Renderer> heldSaving = new HashSet<Renderer>();

        private sealed class PendingDotSave
        {
        }

        private const float MaxHeight = 50f, MaxOpening = 5f;
        private const int SavedWithOpenings = 10;

        private static float[] ParseValues(string text, int count, float min, float max)
        {
            string[] parts = text.Split(',');
            if (parts.Length != count) return null;
            var values = new float[count];
            for (int i = 0; i < count; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !(values[i] >= min && values[i] <= max))
                    return null;
            return values;
        }

        private static float[] ParseStrip(string text) => ParseValues(text, ShapeBins, 0.05f, 3f);

        private static void LoadKnownDots()
        {
            if (dotsLoaded) return;
            dotsLoaded = true;
            try
            {
                string[] all = SavedLines(RedDotFileName, out string file);
                if (all == null) return;
                int loaded = 0, skipped = 0, renamed = 0, merged = 0;
                foreach (string raw in all)
                {
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    string line = raw;
                    string[] f = line.Split('\t');

                    string key = NormalizeKey(f[0]);
                    if (key != f[0])
                    {
                        renamed++;
                        line = key + line.Substring(f[0].Length);
                        f[0] = key;
                    }
                    if (savedDotLines.TryGetValue(key, out string earlier))
                    {
                        merged++;
                        if (!Later(f, earlier, 2)) continue;
                    }
                    float[] frame = f.Length >= 5 ? ParseStrip(f[3]) : null, seen = f.Length >= 5 ? ParseStrip(f[4]) : null;
                    if (frame == null || seen == null) { skipped++; continue; }

                    float[][] data = { frame, seen };
                    if (f.Length >= SavedWithOpenings)
                    {
                        float[] frontEdge = ParseValues(f[5], ShapeBins, 0f, MaxOpening), frontHeight = ParseValues(f[6], ShapeBins, -MaxHeight, MaxHeight);
                        float[] behindEdge = ParseValues(f[7], ShapeBins, 0f, MaxOpening), behindHeight = ParseValues(f[8], ShapeBins, -MaxHeight, MaxHeight);
                        float[] eye = ParseValues(f[9], 3, -1000f, 1000f);
                        if (frontEdge != null && frontHeight != null && behindEdge != null && behindHeight != null && eye != null)
                            data = new[] { frame, seen, frontEdge, frontHeight, behindEdge, behindHeight, eye };
                    }
                    knownDots[f[0]] = data;
                    savedDotLines[f[0]] = line;
                    if (TryParseDotSize(f, out float size)) knownDotSizes[f[0]] = size; else knownDotSizes.Remove(f[0]);
                    bool open = false, follow = false;
                    for (int i = 5; i < f.Length; i++) { if (f[i] == DotOpenTag) open = true; if (f[i] == DotFollowTag) follow = true; }
                    if (open) openDots.Add(f[0]); else openDots.Remove(f[0]);
                    if (follow) followDots.Add(f[0]); else followDots.Remove(f[0]);
                    float plane = 0f;
                    for (int i = 5; i < f.Length; i++)
                        if (f[i].StartsWith(DotPlaneTag, StringComparison.Ordinal) &&
                            float.TryParse(f[i].Substring(DotPlaneTag.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float pv) && pv > 0f && pv < 5f)
                            plane = pv;
                    if (plane > 0f) knownDotPlanes[f[0]] = plane; else knownDotPlanes.Remove(f[0]);
                    loaded++;
                }
                Plugin.Log.LogInfo($"[ScopeLens][red dot] {loaded} saved red dot frames read from {file}" + (skipped > 0 ? $" ({skipped} unreadable lines skipped)" : "") +
                    (renamed > 0 ? $"; {renamed} keys now stop at the sight (no weapon slot / gun part)" + (merged > 0 ? $", {merged} met another and the later entry was kept" : "") : ""));
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens][red dot] saved red dot data could not be read ({error.Message}); red dots get no effect");
            }
        }

        private static Texture2D StripTexture(float[] values, float[] edges, float[] heights, string name)
        {
            var texture = new Texture2D(ShapeBins, 1, TextureFormat.RGBAFloat, false, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var colours = new Color[ShapeBins];
            for (int i = 0; i < ShapeBins; i++)
                colours[i] = new Color(values[i], edges != null ? edges[i] : 0f, heights != null ? heights[i] : 0f, 1f);
            texture.SetPixels(colours);
            texture.Apply(false, false);
            return texture;
        }

        private static void DestroySaved(Texture2D[] textures)
        {
            foreach (Texture2D texture in textures)
                if (texture != null) Object.Destroy(texture);
        }

        private static readonly Dictionary<string, float> knownDotSizes = new Dictionary<string, float>();
        private const string DotSizeTag = "size=";
        private const float MinDotSize = 0.8f, MaxDotSize = 1.1f;

        private static float DotSizeFor(Renderer lens) => lens != null && knownDotSizes.TryGetValue(ScopeKey(lens), out float s) ? s : 1f;

        private static readonly HashSet<string> openDots = new HashSet<string>();
        private const string DotOpenTag = "open";

        private static bool IsOpenDot(Renderer lens) => lens != null && openDots.Count > 0 && openDots.Contains(ScopeKey(lens));

        private static readonly HashSet<string> followDots = new HashSet<string>();
        private const string DotFollowTag = "follow";
        private const float FollowWide = 2.0f;
        private static readonly int FrontFollowsId = Shader.PropertyToID("_FrontFollows");
        private static readonly HashSet<Renderer> notedFollow = new HashSet<Renderer>();

        private static bool IsFollowDot(Renderer lens)
        {
            bool follow = lens != null && followDots.Count > 0 && followDots.Contains(ScopeKey(lens));
            if (follow && notedFollow.Add(lens))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': line marked follow - its window is the opening in front of the glass " +
                    $"(the frame follows it, drawn {FollowWide:0.0} x wider, ends where the glass is seen this view)");
            return follow;
        }

        private static readonly Dictionary<string, float> knownDotPlanes = new Dictionary<string, float>();
        private const string DotPlaneTag = "plane=";
        private static readonly int GlassShiftId = Shader.PropertyToID("_GlassShift");
        private static Vector4 drawShiftOS;
        private static readonly HashSet<Renderer> notedPlane = new HashSet<Renderer>();

        private static float PlaneFor(Renderer lens) => lens != null && knownDotPlanes.Count > 0 && knownDotPlanes.TryGetValue(ScopeKey(lens), out float p) ? p : 0f;

        private static Vector4 PlaneShiftOS(Renderer lens, Camera camera)
        {
            float p = PlaneFor(lens);
            if (p <= 0f || camera == null) return Vector4.zero;
            Vector3 normal = Vector3.Cross(dotAxisU, dotAxisV).normalized;
            float side = EyeInLens(lens, camera).z < 0f ? -1f : 1f;
            Vector3 s = normal * (side * p * dotRadius);
            if (notedPlane.Add(lens))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': line marked plane={p:0.00} - its glass is drawn on the sight's own pane, " +
                    $"{p:0.00} glass radii toward the eye from the red dot glass");
            return new Vector4(s.x, s.y, s.z, 0f);
        }

        private static Vector3 FromPlane(Renderer lens, Vector3 eye)
        {
            float p = PlaneFor(lens);
            if (p <= 0f) return eye;
            return new Vector3(eye.x, eye.y, eye.z - Mathf.Sign(eye.z) * p);
        }

        private static bool TryParseDotSize(string[] f, out float size)
        {
            size = 1f;
            for (int i = 5; i < f.Length; i++)
                if (f[i].StartsWith(DotSizeTag, StringComparison.Ordinal) &&
                    float.TryParse(f[i].Substring(DotSizeTag.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= MinDotSize && v <= MaxDotSize)
                {
                    size = v;
                    return true;
                }
            return false;
        }

        private const float NearCircleTolerance = 0.025f;

        private static Vector4 CircleFit(float[] radii)
        {
            var points = new List<Vector2>(ShapeBins);
            for (int k = 0; k < ShapeBins; k++)
            {
                float ang = k * 2f * Mathf.PI / ShapeBins;
                points.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radii[k]);
            }
            Vector3 circle = CircleThrough(points);
            var c = new Vector2(circle.x, circle.y);
            if (circle == NoFit || circle.z < 0.2f || c.magnitude > 0.5f * circle.z) return new Vector4(0f, 0f, 0f, -1f);
            float worst = points.Max(p => Mathf.Abs((p - c).magnitude - circle.z));
            return new Vector4(c.x, c.y, circle.z, worst / circle.z);
        }

        private static float[] NearCircle(float[] radii, out string note)
        {
            note = null;
            Vector4 fit = CircleFit(radii);
            var c = new Vector2(fit.x, fit.y);
            var circle = new Vector3(fit.x, fit.y, fit.z);
            float worst = fit.w * fit.z;
            if (fit.w < 0f || fit.w > NearCircleTolerance || fit.w < 0.004f) return radii;
            var round = new float[ShapeBins];
            for (int k = 0; k < ShapeBins; k++)
            {
                float ang = k * 2f * Mathf.PI / ShapeBins;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float along = Vector2.Dot(dir, c);
                round[k] = along + Mathf.Sqrt(Mathf.Max(along * along - c.sqrMagnitude + circle.z * circle.z, 0f));
            }
            note = $"{100f * worst / circle.z:0.0} % off a circle, centre ({c.x:0.000}, {c.y:0.000}), radius {circle.z:0.000}";
            return round;
        }

        private const float FrameSpillMax = 0.06f;
        private static readonly int FrameCapId = Shader.PropertyToID("_FrameCap");
        private static readonly Dictionary<Renderer, bool> frameCaps = new Dictionary<Renderer, bool>();

        private static bool CapsAtGlass(Renderer lens, float[] whole)
        {
            if (frameCaps.TryGetValue(lens, out bool known)) return known;
            bool cap = false;
            if (whole != null && whole.Length == ShapeBins && knownDots.TryGetValue(ScopeKey(lens), out float[][] data))
            {
                float[] frame = data[0];
                int past = 0;
                float worst = 0f;
                for (int k = 0; k < ShapeBins; k++)
                {
                    if (whole[k] <= 0f) return frameCaps[lens] = false;
                    float over = frame[k] / whole[k] - 1f;
                    if (over > 0.002f) past++;
                    worst = Mathf.Max(worst, over);
                }

                Vector4 fit = CircleFit(frame);
                bool roundWindow = fit.w >= 0f && fit.w <= NearCircleTolerance;
                bool open = IsOpenDot(lens);
                cap = past > 0 && past < (int)(0.9f * ShapeBins) && worst <= FrameSpillMax && !roundWindow && !open;
                if (past > 0 || open)
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': saved frame past the glass's own edge in {past} of {ShapeBins} directions, " +
                        $"by up to {worst * 100f:0.0} %: {(cap ? "drawn no further out than the glass edge" : open ? "kept, and the frame redrawn for the eye may run past the glass (line marked open)" : roundWindow ? "kept (a round window: the tube seen past the glass)" : "kept (glass smaller than its window)")}");
            }
            frameCaps[lens] = cap;
            return cap;
        }

        private const float FarCoverRadii = 2f, UnderFarCircleFit = 0.03f, UnderFarShort = 0.02f;

        private static float[] RoundUnderFar(float[] frame, float[] frontHeight, float[] behindEdge, out string note)
        {
            note = null;
            if (frame == null || frontHeight == null || frame.Length != ShapeBins || frontHeight.Length != ShapeBins) return frame;
            var near = new List<Vector2>(ShapeBins);
            int far = 0;
            for (int k = 0; k < ShapeBins; k++)
            {
                if (frontHeight[k] < -FarCoverRadii) { far++; continue; }
                float ang = k * 2f * Mathf.PI / ShapeBins;
                near.Add(new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * frame[k]);
            }
            if (far == 0 || near.Count < ShapeBins / 2) return frame;
            Vector3 circle = CircleThrough(near);
            var c = new Vector2(circle.x, circle.y);
            if (circle == NoFit || circle.z < 0.2f || c.magnitude > 0.5f * circle.z) return frame;
            if (near.Max(p => Mathf.Abs((p - c).magnitude - circle.z)) > UnderFarCircleFit * circle.z) return frame;
            float[] round = null;
            int changed = 0;
            float worst = 0f;
            for (int k = 0; k < ShapeBins; k++)
            {
                if (frontHeight[k] >= -FarCoverRadii) continue;
                float ang = k * 2f * Mathf.PI / ShapeBins;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float along = Vector2.Dot(dir, c);
                float r = along + Mathf.Sqrt(Mathf.Max(along * along - c.sqrMagnitude + circle.z * circle.z, 0f));
                if (behindEdge != null && behindEdge.Length == ShapeBins && behindEdge[k] > 0f) r = Mathf.Min(r, behindEdge[k]);
                if (frame[k] >= r * (1f - UnderFarShort)) continue;
                round = round ?? (float[])frame.Clone();
                worst = Mathf.Max(worst, r - frame[k]);
                round[k] = r;
                changed++;
            }
            if (round == null) return frame;
            note = $"{changed} of {ShapeBins} directions continue the round window under it (circle radius {circle.z:0.000}, up to {worst:0.000} further out)";
            return round;
        }

        private static bool SavedFrameFor(Renderer lens, out Texture2D[] saved, out Vector3? eye)
        {
            if (savedFrames.TryGetValue(lens, out saved) && saved[0] != null && saved[1] != null)
            {
                savedEyes.TryGetValue(lens, out eye);
                return true;
            }
            eye = null;
            LoadKnownDots();
            if (!knownDots.TryGetValue(ScopeKey(lens), out float[][] data)) { saved = null; return false; }
            List<Renderer> gone = null;
            foreach (Renderer key in savedFrames.Keys) if (key == null) (gone = gone ?? new List<Renderer>()).Add(key);
            if (gone != null)
                foreach (Renderer key in gone) { DestroySaved(savedFrames[key]); savedFrames.Remove(key); savedEyes.Remove(key); frameCaps.Remove(key); }
            if (savedFrames.TryGetValue(lens, out Texture2D[] broken)) DestroySaved(broken);
            bool openings = data.Length >= 7;
            if (openings) eye = new Vector3(data[6][0], data[6][1], data[6][2]);
            string underFar = null;
            float[] aimed = openings ? RoundUnderFar(data[0], data[3], data[4], out underFar) : data[0];
            float[] frame = NearCircle(aimed, out string frameRound), seenEdge = NearCircle(data[1], out _);
            if (frameRound != null)
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': saved window is a round tube, a little uneven ({frameRound}): drawn as that circle");
            saved = new[]
            {
                StripTexture(frame, openings ? data[2] : null, openings ? data[3] : null, "Scope Lens Red Dot Saved Window"),
                StripTexture(seenEdge, openings ? data[4] : null, openings ? data[5] : null, "Scope Lens Red Dot Saved Seen Edge"),
            };
            savedFrames[lens] = saved;
            savedEyes[lens] = eye;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] '{lens.name}' on '{ScopeName(lens)}': saved frame, edge {data[0].Min():0.000} to {data[0].Max():0.000}");
            return true;
        }

        private static bool RecordLiveFrame(CommandBuffer command, Renderer lens, Camera camera, BodyPart[] body, float[] whole, out bool roundGlass)
        {
            roundGlass = whole.Max() <= 1.05f * whole.Min();
            if (liveShape == null || liveSeen == null)
            {
                liveShape = liveShape ?? NewStrip("Scope Lens Red Dot Live Window");
                liveSeen = liveSeen ?? NewStrip("Scope Lens Red Dot Seen Edge");
            }
            bool keep = Settings.RedDotKeepAimedFrame.Value;
            Vector3 eyeNow = EyeInLens(lens, camera);

            material.SetFloatArray(WholeRId, whole);
            material.SetFloat(FrameCapId, 0f);
            if (keep && SavedFrameFor(lens, out Texture2D[] saved, out Vector3? savedEye))
            {
                material.SetFloat(FrameCapId, CapsAtGlass(lens, whole) ? 1f : 0f);

                BindFrame(command, lens, saved[0], saved[1], savedEye, eyeNow);
                return true;
            }

            return false;
        }

        private static readonly Dictionary<Renderer, float> glassWide = new Dictionary<Renderer, float>();
        private static float GlassWide(Renderer lens) => glassWide.TryGetValue(lens, out float w) ? w : 1f;
        private static Renderer shapePending;
        private static RenderTexture shapeTexture, outlineTexture;

        private struct BodyPart
        {
            public Renderer Part;
            public int[] SubMeshes;
        }
        private static readonly Dictionary<Renderer, BodyPart[]> bodies = new Dictionary<Renderer, BodyPart[]>();

        private static ScopePrefabCache fallbackCache;
        private static int fallbackMode = -1;
        private static Renderer fallbackGlass;

        internal static void RecordCollimator(SSAAPropagator ssaa, CommandBuffer command)
        {
            Camera camera = LensHook.Camera(ssaa);
            Renderer glass = LensHook.Collimator(ssaa);

            bool stale = IsStaleGlass(glass);
            Renderer own = StackedSightGlass(stale ? null : glass);
            if (stale && own == null) return;
            if (own == null && BlankedGlass(glass))
            {
                own = SlotGlassInsteadOf(glass);
                if (own == null) return;
            }
            reticleGlass = own ?? glass;
            reticleMaterial = own == null ? LensHook.CollimatorMaterial(ssaa) : null;
            drawPath = LensHook.Lens(ssaa) != null ? "aiming through it while the game holds a scope lens" : "the game's red dot step (glass handed over)";
            dotDrawnFrame = Time.frameCount;
            RecordDot(WindowGlassFor(own ?? glass, camera), camera, LensHook.HdrTargets(ssaa), command, own != null);
        }

        private static readonly HashSet<int> notedStale = new HashSet<int>();
        private static int dotDrawnFrame = -1;

        private static Renderer SlotGlassInsteadOf(Renderer blanked)
        {
            ScopePrefabCache cache = CurrentScopeCache();
            if (cache == null || blanked == null || !blanked.transform.IsChildOf(cache.transform)) return null;
            int mode = cache.CurrentModeId;
            ScopePrefabCache.ScopeModeInfo info = mode >= 0 && mode < cache.ModesCount ? cache.GetScopeModeInfo(mode) : null;
            if (info == null || info.OpticSight != null) return null;
            return SlotDotGlass(cache, null, mode);
        }

        internal static bool DotDrawnThisFrame => dotDrawnFrame == Time.frameCount;

        private static Renderer staleChecked;
        private static int staleCheckedFrame = -1;
        private static bool staleResult;

        internal static bool IsStaleGlass(Renderer glass)
        {
            if (glass == null) return false;

            if (ReferenceEquals(glass, staleChecked) && staleCheckedFrame == Time.frameCount) return staleResult;
            staleChecked = glass;
            staleCheckedFrame = Time.frameCount;
            staleResult = StaleNow(glass);
            return staleResult;
        }

        private static bool StaleNow(Renderer glass)
        {
            string why = null;
            if (!glass.gameObject.activeInHierarchy) why = "switched off";
            else
            {
                Transform root = glass.transform.root;
                if (root != null && root.name == "POOLS") why = "back in the game's item pool";
            }
            if (why == null) return false;
            if (notedStale.Add(glass.GetInstanceID()))
            {
                Transform t = glass.transform;
                string path = t.name;
                for (int i = 0; i < 5 && t.parent != null; i++) { t = t.parent; path = t.name + "/" + path; }
                Plugin.Log.LogInfo($"[ScopeLens][red dot] the game still holds red dot glass '{path}', {why}, not on the gun in hand: left alone " +
                    "(the current sight's own glass, or the red dot in front of a scope, gets the effects instead)");
            }
            return true;
        }

        private static Renderer reticleGlass;
        private static Material reticleMaterial;
        private static readonly int ReticleId = Shader.PropertyToID("_ScopeLensReticle");

        private const int ReticleMaxPass = 37;
        private static readonly int ReticleMaxId = Shader.PropertyToID("_ScopeLensReticleMax");
        private static readonly int ReticleMaxSrcId = Shader.PropertyToID("_ReticleMaxSrc");
        private static readonly int ReticleMaxDirId = Shader.PropertyToID("_ReticleMaxDir");
        private static readonly int ReticleMaxAId = Shader.PropertyToID("_ScopeLensReticleMaxA");
        private static readonly int ReticleMaxBId = Shader.PropertyToID("_ScopeLensReticleMaxB");
        private static readonly int ReticleInfoId = Shader.PropertyToID("_ReticleInfo");
        private static readonly HashSet<Renderer> notedReticle = new HashSet<Renderer>();

        private static readonly HashSet<string> notedStacked = new HashSet<string>();

        private static Renderer StackedSightGlass(Renderer handed)
        {
            ScopePrefabCache cache = CurrentScopeCache();
            if (cache == null || (handed != null && handed.transform.IsChildOf(cache.transform))) return null;
            Renderer own = FindCurrentGlass();
            if (own == null || own == handed) return null;
            if (notedStacked.Add((handed != null ? handed.name : "-") + "|" + own.name))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] the game handed over '{(handed != null ? handed.name : "none")}' on '{(handed != null ? ScopeName(handed) : "none")}', " +
                    $"but you aim with '{cache.name}': its own glass '{own.name}' gets the effects");
            return own;
        }

        private static ScopePrefabCache CurrentScopeCache()
        {
            if (!Singleton<GameWorld>.Instantiated) return null;
            Player player = Singleton<GameWorld>.Instance?.MainPlayer;
            var animation = player != null ? player.ProceduralWeaponAnimation : null;
            var aims = animation != null ? animation.ScopeAimTransforms : null;
            if (aims == null || aims.Count == 0) return null;
            try { return animation.CurrentScope?.ScopePrefabCache; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private const float TinyGlass = 0.003f;
        private static readonly Dictionary<Renderer, Renderer> windowGlass = new Dictionary<Renderer, Renderer>();

        private static Renderer WindowGlassFor(Renderer glass, Camera camera)
        {
            if (glass == null || camera == null || GlassBounds(glass).size.magnitude >= TinyGlass) return glass;
            if (windowGlass.TryGetValue(glass, out Renderer known)) return known != null ? known : glass;
            Renderer best = null;
            float bestDistance = float.MaxValue;
            foreach (Renderer candidate in WindowCandidates(glass))
            {
                float distance = Vector3.Distance(camera.transform.position, GlassBounds(candidate).center);
                if (distance < bestDistance) { bestDistance = distance; best = candidate; }
            }
            windowGlass[glass] = best;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] glass '{glass.name}' is a tiny stand-in ({GlassBounds(glass).size.magnitude * 1000f:0.000} mm): " +
                (best != null ? $"effects drawn on the sight's own glass '{best.name}' instead" : "no glass found around it, left as it is"));
            return best != null ? best : glass;
        }

        private static List<Renderer> WindowCandidates(Renderer glass)
        {
            var list = new List<Renderer>();
            try
            {
                ScopePrefabCache inner = glass.GetComponentInParent<ScopePrefabCache>();
                Transform above = inner != null ? inner.transform.parent : glass.transform.parent;
                ScopePrefabCache outer = above != null ? above.GetComponentInParent<ScopePrefabCache>() : null;
                Transform root = outer != null ? outer.transform : above;
                if (root == null) return list;
                foreach (MeshRenderer candidate in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (candidate == glass || (inner != null && candidate.transform.IsChildOf(inner.transform))) continue;
                    Material shared = candidate.sharedMaterial;
                    string name = candidate.name.ToLowerInvariant();
                    bool seeThrough = SeeThrough(shared) || ((name.Contains("glass") || name.Contains("lens")) && !name.Contains("housing"));
                    MeshFilter filter = candidate.GetComponent<MeshFilter>();
                    if (!seeThrough || filter == null || filter.sharedMesh == null) continue;
                    Vector3 s = filter.sharedMesh.bounds.size;
                    float[] sides = { s.x, s.y, s.z };
                    Array.Sort(sides);
                    if (sides[0] > 0.25f * sides[1] || GlassBounds(candidate).size.magnitude < 0.008f) continue;
                    list.Add(candidate);
                }
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"[ScopeLens][red dot] could not look for the window glass around '{glass.name}': {error.Message}");
            }
            return list;
        }

        private static float WindowHalfSide(Renderer glass)
        {
            if (glass == null) return 0f;
            if (GlassBounds(glass).size.magnitude >= TinyGlass) return HalfSide(glass);
            float best = 0f;
            foreach (Renderer candidate in WindowCandidates(glass)) best = Mathf.Max(best, HalfSide(candidate));
            return best;
        }

        private static readonly HashSet<Renderer> notedDotOverLens = new HashSet<Renderer>();
        private static readonly HashSet<Renderer> notedDotSeenThrough = new HashSet<Renderer>();

        private static bool SeenThroughLens(Camera camera, Renderer lens, Renderer dot)
        {
            Vector3 eye = camera.transform.position, lensAt = MeshCentre(lens);
            Vector3 ray = MeshCentre(dot) - eye;
            float length = ray.magnitude;
            if (length < 1e-4f) return false;
            ray /= length;
            float along = Vector3.Dot(lensAt - eye, ray);
            if (along <= 0f || along >= length) return false;
            return (lensAt - eye - ray * along).magnitude <= HalfSide(lens);
        }

        internal static bool AimingThroughDot(SSAAPropagator ssaa)
        {
            Camera camera = LensHook.Camera(ssaa);
            Renderer lens = LensHook.Lens(ssaa), dot = LensHook.Collimator(ssaa);
            if (camera == null || lens == null || dot == null || IsStaleGlass(dot)) return false;
            Vector3 d = camera.WorldToViewportPoint(GlassBounds(dot).center), l = camera.WorldToViewportPoint(lens.bounds.center);
            if (d.z <= 0f) return false;
            float dotOff = new Vector2(d.x - 0.5f, d.y - 0.5f).magnitude;
            float lensOff = l.z > 0f ? new Vector2(l.x - 0.5f, l.y - 0.5f).magnitude : float.MaxValue;
            bool through = dotOff < 0.15f && dotOff < lensOff;

            bool otherSight = through && SightRoot(dot.transform) != SightRoot(lens.transform);
            float axisOff = otherSight ? OffLensAxis(lens, MeshCentre(dot)) : float.MaxValue;
            bool onAxis = otherSight && axisOff <= Mathf.Max(HalfSide(dot), 0.012f);
            if (otherSight && (onAxis || SeenThroughLens(camera, lens, dot)))
            {
                if (notedDotSeenThrough.Add(dot))
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] red dot glass '{dot.name}' on '{ScopeName(dot)}' sits in line in front of the scope lens '{lens.name}' " +
                        (onAxis ? $"({axisOff * 1000f:0.0} mm off its axis)" : "(the eye looks at it through the lens)") +
                        ": scope effects drawn, the red dot glass left to the scope");
                return false;
            }
            if (through && notedDotOverLens.Add(dot))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] aiming through '{dot.name}' on '{ScopeName(dot)}' while the game holds the scope lens '{lens.name}': " +
                    "red dot effects drawn, scope effect skipped");
            return through;
        }

        internal static void RecordUnmarkedCollimator(SSAAPropagator ssaa, CommandBuffer command)
        {
            Camera camera = LensHook.Camera(ssaa);
            Renderer glass = FindCurrentGlass();
            if (camera == null) return;
            if (glass == null) { RecordBesideScope(ssaa, command); return; }
            if (BlankedGlass(glass)) return;

            command.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
            reticleGlass = glass;
            reticleMaterial = null;
            drawPath = "not handed over, the glass of the current sight mode";
            RecordDot(WindowGlassFor(glass, camera), camera, LensHook.HdrTargets(ssaa), command, true);
        }

        private static Material besideMaterial;
#pragma warning disable CS0414
        private static bool drawingBeside;
#pragma warning restore CS0414
        private static ScopePrefabCache besideCache;
        private static int besideMode = -1;
        private static Renderer besideGlass;
        private static readonly List<Renderer> besideLenses = new List<Renderer>();
        private static readonly List<Renderer> extraBody = new List<Renderer>();
        private static readonly Dictionary<Renderer, Renderer> standIns = new Dictionary<Renderer, Renderer>();

        private static readonly Dictionary<Renderer, int> standInWay = new Dictionary<Renderer, int>();

        private static bool standInHooked;
        private static int standInResets;
        private static readonly List<Renderer> standInDead = new List<Renderer>();

        private static Material standInMaterial;
        private static bool standInMaterialTried;

        private static Material StandInMaterial()
        {
            if (standInMaterialTried) return standInMaterial;
            standInMaterialTried = true;
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                Plugin.Log.LogWarning("[ScopeLens][red dot] Unity's 'Hidden/Internal-Colored' shader not found: stand-ins keep no material (hidden only by switching them off)");
                return null;
            }
            standInMaterial = new Material(shader) { name = "Scope Lens Effects (stand-in, draws nothing)", hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 };
            standInMaterial.SetInt("_SrcBlend", (int)BlendMode.Zero);
            standInMaterial.SetInt("_DstBlend", (int)BlendMode.One);
            standInMaterial.SetInt("_ZWrite", 0);
            standInMaterial.SetInt("_Cull", (int)CullMode.Off);
            standInMaterial.SetColor("_Color", new Color(0f, 0f, 0f, 0f));
            Plugin.Log.LogInfo("[ScopeLens][red dot] stand-in material made (Unity's 'Hidden/Internal-Colored', blend zero/one, no depth: draws nothing if a camera draws it)");
            return standInMaterial;
        }

        private static bool IsStandIn(Renderer r)
        {
            return r != null && standInWay.ContainsKey(r);
        }

        private static void StandInPreCull(Camera camera)
        {
            if (standInWay.Count == 0) return;
            foreach (KeyValuePair<Renderer, int> pair in standInWay)
            {
                Renderer r = pair.Key;
                if (r == null) { standInDead.Add(r); continue; }
                bool reset = pair.Value == 0 ? !r.forceRenderingOff : r.enabled;
                if (!reset) continue;
                if (pair.Value == 0) r.forceRenderingOff = true; else r.enabled = false;
                if (standInResets++ < 3)
                    Plugin.Log.LogWarning($"[ScopeLens][red dot] stand-in for '{r.name}' was switched back on by something else (game or another mod; it would show bright purple): hidden again");
            }
            if (standInDead.Count == 0) return;
            foreach (Renderer dead in standInDead) standInWay.Remove(dead);
            standInDead.Clear();
        }

        private const float BesideMinDistance = 0.015f;

        internal static void RecordBesideScope(SSAAPropagator ssaa, CommandBuffer command)
        {
            try { RecordDotBesideScope(ssaa, command); }
            catch (Exception error) { FailBeside(error); }
        }

        private static void RecordDotBesideScope(SSAAPropagator ssaa, CommandBuffer command)
        {
            if (besideDisabled) return;
            Camera camera = LensHook.Camera(ssaa);
            if (camera == null || command == null || !Singleton<GameWorld>.Instantiated) return;
            if (RecordDotBehindClipOn(ssaa, command, camera)) return;
            if (Settings.RedDotBesideScope == null || !Settings.RedDotBesideScope.Value) return;
            Player player = Singleton<GameWorld>.Instance?.MainPlayer;
            var animation = player != null ? player.ProceduralWeaponAnimation : null;
            if (animation == null || animation.IsAiming) return;
            ScopePrefabCache cache = CurrentScopeCache();
            if (cache == null) return;
            int mode = cache.CurrentModeId;
            if (mode < 0 || mode >= cache.ModesCount) return;
            ScopePrefabCache.ScopeModeInfo info = cache.GetScopeModeInfo(mode);
            if (info == null || info.OpticSight == null) return;
            if (cache != besideCache || mode != besideMode)
            {
                besideCache = cache;
                besideMode = mode;
                besideGlass = FindBesideGlass(cache, mode, info);
            }
            Renderer glass = besideGlass;
            if (glass == null || BlankedGlass(glass)) return;
            bool shown = glass.enabled && glass.gameObject.activeInHierarchy;

            if (!shown && SightRoot(glass.transform) != cache.transform) return;

            Renderer drawn = shown ? WindowGlassFor(glass, camera) : StandIn(glass, cache);
            if (drawn == null) return;

            EnsureMaterial();
            if (besideMaterial == null) besideMaterial = new Material(material) { name = "Scope Lens Effects (1x beside scope)", hideFlags = HideFlags.HideAndDontSave };
            Material keep = material;
            material = besideMaterial;
            drawingBeside = true;
            extraBody.Clear();
            extraBody.AddRange(besideLenses);
            drawPath = "9. Red Dot / Reflex / 1x Sight Effect In Magnifier Mode (not aiming)";
            try
            {
                command.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));

                reticleGlass = shown ? glass : null;
                reticleMaterial = null;
                RecordDot(drawn, camera, LensHook.HdrTargets(ssaa), command, true);
            }
            finally
            {
                material = keep;
                drawingBeside = false;
                extraBody.Clear();
            }
        }

        private static ScopePrefabCache clipOnDotCache, clipOnDotNotedCache;
        private static Renderer clipOnDotGlass, clipOnDotNotedGlass;
        private static bool clipOnDotLogged, clipOnDotNoted;

        private static Transform clipOnDotRoot;
        private static readonly List<ScopeThermalVisionData> clipOnDotThermals = new List<ScopeThermalVisionData>();
        private static readonly List<ScopeNightVisionData> clipOnDotNights = new List<ScopeNightVisionData>();

        private static bool ClipOnDotIsDigital(Renderer dot)
        {
            Transform root = SightRoot(dot.transform);
            if (root == null) return false;
            if (root != clipOnDotRoot)
            {
                clipOnDotRoot = root;
                clipOnDotThermals.Clear();
                clipOnDotNights.Clear();
                foreach (ScopeThermalVisionData t in root.GetComponentsInChildren<ScopeThermalVisionData>(true))
                    if (t != null && SightRoot(t.transform) == root) clipOnDotThermals.Add(t);
                foreach (ScopeNightVisionData n in root.GetComponentsInChildren<ScopeNightVisionData>(true))
                    if (n != null && SightRoot(n.transform) == root) clipOnDotNights.Add(n);
            }
            foreach (ScopeThermalVisionData t in clipOnDotThermals) if (t != null && t.ThermalVision) return true;
            foreach (ScopeNightVisionData n in clipOnDotNights) if (n != null && n.NightVision) return true;
            return false;
        }

        private static bool RecordDotBehindClipOn(SSAAPropagator ssaa, CommandBuffer command, Camera camera)
        {
            ScopePrefabCache cache = CurrentScopeCache();
            if (cache == null) { clipOnDotLogged = false; return false; }
            int mode = cache.CurrentModeId;
            if (mode < 0 || mode >= cache.ModesCount) return false;
            ScopePrefabCache.ScopeModeInfo info = cache.GetScopeModeInfo(mode);
            if (info == null || info.OpticSight == null) return false;
            ScopeData data = info.OpticSight.ScopeData != null ? info.OpticSight.ScopeData : info.OpticSight.GetComponent<ScopeData>();
            bool digitalMode = data != null && ((data.ThermalVisionData != null && data.ThermalVisionData.ThermalVision) ||
                                                (data.NightVisionData != null && data.NightVisionData.NightVision));
            if (!digitalMode) { clipOnDotLogged = false; return false; }

            if (cache != clipOnDotCache || (ReferenceEquals(clipOnDotGlass, null) == false && clipOnDotGlass == null) ||
                (clipOnDotGlass == null && Time.frameCount % 60 == 0))
            {
                clipOnDotCache = cache;
                clipOnDotGlass = null;
                Transform root = cache.transform;
                foreach (CollimatorSight sight in root.GetComponentsInChildren<CollimatorSight>(true))
                {
                    if (sight == null) continue;
                    Transform own = SightRoot(sight.transform);

                    if (own == null || own == root || !own.IsChildOf(root)) continue;
                    Renderer glass = sight.CollimatorMeshRenderer != null ? sight.CollimatorMeshRenderer : sight.GetComponent<Renderer>();
                    if (glass == null) continue;
                    if (clipOnDotGlass == null || (glass.gameObject.activeInHierarchy && !clipOnDotGlass.gameObject.activeInHierarchy)) clipOnDotGlass = glass;
                }

                if (cache != clipOnDotNotedCache || clipOnDotGlass != clipOnDotNotedGlass || !clipOnDotNoted)
                {
                    clipOnDotNoted = true;
                    clipOnDotNotedCache = cache;
                    clipOnDotNotedGlass = clipOnDotGlass;
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] '{cache.name}' is a night vision / thermal device: red dot / reflex glass in its slots: " +
                        (clipOnDotGlass != null ? $"'{clipOnDotGlass.name}' on '{ScopeName(clipOnDotGlass)}'" : "none"));
                }
            }
            Renderer dot = clipOnDotGlass;
            if (dot == null || !dot.enabled || !dot.gameObject.activeInHierarchy || ClipOnDotIsDigital(dot)) return false;
            bool skip = Settings.SkipDigitalClipOn != null && Settings.SkipDigitalClipOn.Value;
            if (!clipOnDotLogged)
            {
                clipOnDotLogged = true;
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{cache.name}' night vision / thermal in line in front of '{ScopeName(dot)}': its glass '{dot.name}' " +
                    (skip ? "left alone (Skip Night Vision / Thermal Clip-Ons on)" : "keeps the red dot effects, aiming or not (Skip Night Vision / Thermal Clip-Ons off)"));
            }
            if (skip) return true;

            EnsureMaterial();
            if (besideMaterial == null) besideMaterial = new Material(material) { name = "Scope Lens Effects (1x beside scope)", hideFlags = HideFlags.HideAndDontSave };
            Material keep = material;
            material = besideMaterial;
            drawingBeside = true;
            extraBody.Clear();
            try
            {
                command.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
                reticleGlass = dot;
                reticleMaterial = null;
                drawPath = "behind a night vision / thermal clip-on";
                if (!BlankedGlass(dot))
                    RecordDot(WindowGlassFor(dot, camera), camera, LensHook.HdrTargets(ssaa), command, true);
            }
            finally
            {
                material = keep;
                drawingBeside = false;
            }
            return true;
        }

        private static Renderer FindBesideGlass(ScopePrefabCache cache, int mode, ScopePrefabCache.ScopeModeInfo info)
        {
            besideLenses.Clear();
            if (info.ModeGameObject != null)
                foreach (Renderer r in info.ModeGameObject.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.name.ToLowerInvariant();
                    if ((n.Contains("lens") || n.Contains("linza") || n.Contains("glass")) &&
                        !n.Contains("housing") && !n.Contains("cover") && !n.Contains("cap")) besideLenses.Add(r);
                }
            Renderer slotDot = SlotDotGlass(cache, info.OpticSight != null ? info.OpticSight.LensRenderer : null, mode);
            if (slotDot != null) return slotDot;
            Renderer found = null;
            int foundMode = -1;
            for (int m = 0; m < cache.ModesCount && found == null; m++)
            {
                if (m == mode) continue;
                ScopePrefabCache.ScopeModeInfo other = cache.GetScopeModeInfo(m);
                if (other == null || other.OpticSight != null) continue;
                if (other.CollimatorSight != null)
                    found = other.CollimatorSight.CollimatorMeshRenderer != null
                        ? other.CollimatorSight.CollimatorMeshRenderer
                        : other.CollimatorSight.GetComponent<Renderer>();
                else if (other.ModeGameObject != null)
                    foreach (Renderer r in other.ModeGameObject.GetComponentsInChildren<Renderer>(true))
                    {
                        Material shared = r.sharedMaterial;
                        if (shared != null && shared.shader != null && shared.shader.name.IndexOf("Collimator", StringComparison.OrdinalIgnoreCase) >= 0) { found = r; break; }
                    }
                if (found != null) foundMode = m;
            }
            if (found == null)
            {
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{cache.name}' mode {mode} (scope): no red dot / reflex glass in its other modes, nothing beside it gets effects");
                return null;
            }
            Vector3 at = MeshCentre(found);
            float nearest = float.MaxValue;
            foreach (Renderer lens in besideLenses) nearest = Mathf.Min(nearest, Vector3.Distance(at, MeshCentre(lens)));
            bool beside = nearest >= BesideMinDistance;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] '{cache.name}' mode {mode} (scope): mode {foundMode} has red dot glass '{found.name}' " +
                $"({(found.gameObject.activeInHierarchy ? "shown" : "switched off with its mode")}), " +
                $"{(nearest < float.MaxValue ? (nearest * 1000f).ToString("0.0") + " mm from this mode's nearest lens" : "this mode has no lens")}" +
                $" ({besideLenses.Count} lenses: {string.Join(", ", besideLenses.Select(l => l.name).ToArray())}): " +
                (beside ? "it gets the red dot effects while not aiming (9. Red Dot / Reflex / 1x Sight Effect In Magnifier Mode)" : "too close, the same optic: left alone"));
            return beside ? found : null;
        }

        private static Vector3 MeshCentre(Renderer r)
        {
            MeshFilter filter = r.GetComponent<MeshFilter>();
            Vector3 local = filter != null && filter.sharedMesh != null ? filter.sharedMesh.bounds.center : Vector3.zero;
            return GlassMatrix(r).MultiplyPoint3x4(local);
        }

        private static readonly HashSet<string> notedSlotDot = new HashSet<string>();

        private static Renderer SlotDotGlass(ScopePrefabCache cache, Renderer lens, int mode)
        {
            Transform root = cache.transform;
            Renderer best = null;
            float bestOff = float.MaxValue;
            foreach (CollimatorSight sight in root.GetComponentsInChildren<CollimatorSight>(true))
            {
                if (sight == null) continue;
                Transform own = SightRoot(sight.transform);

                if (own == null || own == root || !own.IsChildOf(root) || IsDigitalDevice(own, null)) continue;
                Renderer glass = sight.CollimatorMeshRenderer != null ? sight.CollimatorMeshRenderer : sight.GetComponent<Renderer>();

                if (glass == null || !glass.gameObject.activeInHierarchy) continue;
                float off = lens != null ? OffLensAxis(lens, MeshCentre(glass)) : 0f;

                float reach = Mathf.Max(WindowHalfSide(glass), 0.012f);
                bool inLine = lens == null || off <= reach;
                if (notedSlotDot.Add($"{cache.name}|{mode}|{own.name}|{glass.name}|{inLine}"))
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] '{cache.name}' mode {mode}: red dot sight '{own.name}' hangs in its slot, glass '{glass.name}'" +
                        (lens == null ? ": this mode has no scope lens, its glass is the one aimed through"
                            : $", {off * 1000f:0.0} mm off the axis of the scope lens '{lens.name}' (its glass reaches {reach * 1000f:0.0} mm): " +
                              (inLine ? "in front of the scope, it gets the red dot effects while not aiming (9. Red Dot / Reflex / 1x Sight Effect In Magnifier Mode)"
                                      : "not in line with the scope, left alone")));
                if (!inLine || off >= bestOff) continue;
                bestOff = off;
                best = glass;
            }
            return best;
        }

        private static float OffLensAxis(Renderer lens, Vector3 point)
        {
            MeshFilter filter = lens.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return float.MaxValue;
            Vector3 size = filter.sharedMesh.bounds.size;
            Vector3 local = size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
            Vector3 axis = lens.transform.TransformDirection(local).normalized;
            Vector3 d = point - MeshCentre(lens);
            return (d - axis * Vector3.Dot(d, axis)).magnitude;
        }

        private static float HalfSide(Renderer glass)
        {
            MeshFilter filter = glass.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return 0f;
            Vector3 e = Vector3.Scale(filter.sharedMesh.bounds.extents, GlassLossyScale(glass));
            return Mathf.Max(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
        }

        private static string drawPath = "?";
        private static readonly Dictionary<Renderer, BodyPart[]> hostCovers = new Dictionary<Renderer, BodyPart[]>();
        private static readonly Dictionary<Renderer, BodyPart[]> withHost = new Dictionary<Renderer, BodyPart[]>();
        private static readonly HashSet<string> notedHostPath = new HashSet<string>();

        private static BodyPart[] WithHost(BodyPart[] body, Renderer glass)
        {
            BodyPart[] host = HostCover(glass, out string hostName);
            if (host == null || host.Length == 0) return body;
            bool aiming = Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance.MainPlayer?.ProceduralWeaponAnimation != null &&
                          Singleton<GameWorld>.Instance.MainPlayer.ProceduralWeaponAnimation.IsAiming;
            if (notedHostPath.Add($"{glass.GetInstanceID()}|{drawPath}|{aiming}"))
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{glass.name}' on '{ScopeName(glass)}' drawn by: {drawPath}, {(aiming ? "aiming" : "not aiming")}; " +
                    $"'{hostName}' it hangs in covers it ({host.Length} parts)");
            if (withHost.TryGetValue(glass, out BodyPart[] both) && both != null && both.Length == body.Length + host.Length) return both;
            if (withHost.Count > 200) withHost.Clear();
            both = body.Concat(host).ToArray();
            withHost[glass] = both;
            return both;
        }

        private static Transform TopSlotSight(Transform part, Transform host)
        {
            Transform own = SightRoot(part);
            while (own != null && own.parent != null)
            {
                Transform up = SightRoot(own.parent);
                if (up == null || up == host || !up.IsChildOf(host)) break;
                own = up;
            }
            return own;
        }

        private static BodyPart[] HostCover(Renderer glass, out string hostName)
        {
            hostName = null;
            if (glass == null) return null;
            ScopePrefabCache cache = CurrentScopeCache();
            if (cache == null) return ParentSightCover(glass, out hostName);
            Transform root = cache.transform, own = TopSlotSight(glass.transform, root);
            if (own == null || own == root || !own.IsChildOf(root)) return ParentSightCover(glass, out hostName);
            hostName = cache.name;
            if (hostCovers.TryGetValue(glass, out BodyPart[] known) && known != null) return known;
            var parts = new List<BodyPart>(SolidParts(root, glass, own, out _, out _));
            int solid = parts.Count;
            var lenses = new List<string>();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.IsChildOf(own)) continue;
                string n = r.name.ToLowerInvariant();
                if (!(n.Contains("lens") || n.Contains("linza") || n.Contains("glass")) || n.Contains("housing") || n.Contains("cover") || n.Contains("cap")) continue;
                Material shared = r.sharedMaterial;
                if (shared != null && shared.shader != null && shared.shader.name.IndexOf("Collimator", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                MeshFilter filter = r.GetComponent<MeshFilter>();
                int subMeshes = filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : r.sharedMaterials.Length;
                parts.Add(new BodyPart { Part = r, SubMeshes = Enumerable.Range(0, subMeshes).ToArray() });
                lenses.Add(r.name);
            }
            known = parts.ToArray();
            if (hostCovers.Count > 200) hostCovers.Clear();
            hostCovers[glass] = known;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] red dot glass '{glass.name}' on '{own.name}' hangs in a slot of the sight you hold, '{cache.name}': " +
                $"its {solid} solid parts ({string.Join(", ", known.Take(Math.Min(solid, 10)).Select(p => p.Part.name).ToArray())}) and {lenses.Count} lenses " +
                $"({string.Join(", ", lenses.ToArray())}) hide the glass where they are nearer the eye");
            return known;
        }

        private static readonly Dictionary<Renderer, BodyPart[]> parentCovers = new Dictionary<Renderer, BodyPart[]>();
        private static readonly Dictionary<Renderer, string> parentCoverNames = new Dictionary<Renderer, string>();

        private static BodyPart[] ParentSightCover(Renderer glass, out string hostName)
        {
            hostName = null;
            if (parentCovers.TryGetValue(glass, out BodyPart[] known))
            {
                parentCoverNames.TryGetValue(glass, out hostName);
                return known != null && known.Length > 0 ? known : null;
            }
            BodyPart[] found = null;
            Transform own = SightRoot(glass.transform), top = own;
            Transform host = top != null && top.parent != null ? SightRoot(top.parent) : null;
            for (int climb = 0; host != null && host.GetComponent<ScopePrefabCache>() == null && climb < 6; climb++)
            {
                top = host;
                host = top.parent != null ? SightRoot(top.parent) : null;
            }
            if (host != null && host.GetComponent<ScopePrefabCache>() != null)
            {
                found = SolidParts(host, glass, top, out _, out _);
                hostName = host.name;
                Plugin.Log.LogInfo($"[ScopeLens][red dot] red dot glass '{glass.name}' on '{(own != null ? own.name : "?")}' hangs in '{host.name}': its {found.Length} solid parts " +
                    $"({string.Join(", ", found.Take(10).Select(p => p.Part.name).ToArray())}) hide the glass where they are nearer the eye, whichever sight you hold");
            }
            if (parentCovers.Count > 200) { parentCovers.Clear(); parentCoverNames.Clear(); }
            parentCovers[glass] = found ?? new BodyPart[0];
            parentCoverNames[glass] = hostName;
            return found != null && found.Length > 0 ? found : null;
        }

        private static readonly Dictionary<Renderer, Material> otherMaterials = new Dictionary<Renderer, Material>();
        private static readonly HashSet<Renderer> dotsDrawn = new HashSet<Renderer>();
        private static int dotsDrawnFrame = -1;
        private static readonly List<Renderer> otherGlasses = new List<Renderer>();
        private static readonly HashSet<ScopePrefabCache> otherCaches = new HashSet<ScopePrefabCache>();
        private static readonly HashSet<Renderer> notedOther = new HashSet<Renderer>();

        private static void NoteDotDrawn(Renderer lens)
        {
            if (dotsDrawnFrame != Time.frameCount) { dotsDrawnFrame = Time.frameCount; dotsDrawn.Clear(); }
            dotsDrawn.Add(lens);
        }

        private static bool otherSightsFailed;

        internal static void FailOtherSights(Exception error)
        {
            if (otherSightsFailed) return;
            otherSightsFailed = true;
            Plugin.Log.LogWarning($"[ScopeLens][red dot] the gun's other red dot / reflex sights could not get their effects ({error.GetType().Name}: {error.Message}); " +
                "only the sight you aim with keeps them this session");
        }

        private static int otherCollectedFrame = -1;

        internal static int CollectOtherSights()
        {
            if (otherCollectedFrame == Time.frameCount) return otherGlasses.Count;
            otherCollectedFrame = Time.frameCount;
            otherGlasses.Clear();
            if (otherSightsFailed || Settings.RedDotOtherSights == null || !Settings.RedDotOtherSights.Value || !Singleton<GameWorld>.Instantiated) return 0;
            Player player = Singleton<GameWorld>.Instance?.MainPlayer;
            var animation = player != null ? player.ProceduralWeaponAnimation : null;
            var aims = animation != null ? animation.ScopeAimTransforms : null;
            if (aims == null || aims.Count < 2) return 0;
            ScopePrefabCache current = null;
            try { current = animation.CurrentScope?.ScopePrefabCache; } catch (ArgumentOutOfRangeException) { return 0; }
            otherCaches.Clear();
            foreach (var sight in aims)
            {
                ScopePrefabCache cache = sight?.ScopePrefabCache;
                if (cache == null || cache == current || !otherCaches.Add(cache)) continue;
                int mode = cache.CurrentModeId;
                if (mode < 0 || mode >= cache.ModesCount) continue;
                ScopePrefabCache.ScopeModeInfo info = cache.GetScopeModeInfo(mode);
                if (info == null || info.OpticSight != null || info.CollimatorSight == null) continue;
                Renderer glass = info.CollimatorSight.CollimatorMeshRenderer != null ? info.CollimatorSight.CollimatorMeshRenderer : info.CollimatorSight.GetComponent<Renderer>();

                if (glass == null || !glass.gameObject.activeInHierarchy || IsStaleGlass(glass) || BlankedGlass(glass)) continue;
                otherGlasses.Add(glass);
            }
            return otherGlasses.Count;
        }

        internal static void RecordOtherSights(SSAAPropagator ssaa, CommandBuffer command)
        {
            if (otherSightsFailed || Settings.RedDotOtherSights == null || !Settings.RedDotOtherSights.Value) return;
            Camera camera = LensHook.Camera(ssaa);
            if (camera == null || command == null || !Singleton<GameWorld>.Instantiated) return;
            if (CollectOtherSights() == 0) return;
            EnsureMaterial();
            Material keep = material;
            command.SetGlobalMatrix(NonJitteredProjId, GL.GetGPUProjectionMatrix(camera.nonJitteredProjectionMatrix, true));
            foreach (Renderer glass in otherGlasses)
            {
                Renderer drawn = WindowGlassFor(glass, camera);
                if (drawn == null || (dotsDrawnFrame == Time.frameCount && dotsDrawn.Contains(drawn))) continue;
                if (!otherMaterials.TryGetValue(glass, out Material own) || own == null)
                {
                    if (otherMaterials.Count > 16)
                    {
                        foreach (Material old in otherMaterials.Values) if (old != null) UnityEngine.Object.Destroy(old);
                        otherMaterials.Clear();
                    }
                    own = new Material(material) { name = $"Scope Lens Effects (other sight: {glass.name})", hideFlags = HideFlags.HideAndDontSave };
                    otherMaterials[glass] = own;
                }
                if (notedOther.Add(glass))
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] '{glass.name}' on '{ScopeName(glass)}': another red dot / reflex sight on the gun (not the one you hold): gets the red dot effects too");
                material = own;
                drawingBeside = true;
                extraBody.Clear();
                drawPath = "another red dot / reflex sight on the gun (not the one you hold)";
                try
                {
                    reticleGlass = glass.enabled ? glass : null;
                    reticleMaterial = null;
                    RecordDot(drawn, camera, LensHook.HdrTargets(ssaa), command, true);
                }
                finally
                {
                    material = keep;
                    drawingBeside = false;
                }
            }
        }

        private static Renderer StandIn(Renderer glass, ScopePrefabCache cache)
        {
            if (standIns.TryGetValue(glass, out Renderer standIn) && standIn != null)
            {
                int way = standInWay.TryGetValue(standIn, out int w) ? w : 0;
                if (way >= 2) return null;

                if (shapes.TryGetValue(standIn, out float[] whole) && whole == null && shapePending != standIn)
                {
                    way++;
                    standInWay[standIn] = way;
                    if (way == 1)
                    {
                        standIn.forceRenderingOff = false;
                        standIn.enabled = false;
                        shapes.Remove(standIn);
                        Plugin.Log.LogWarning($"[ScopeLens][red dot] stand-in for '{glass.name}' drew nothing while hidden from the cameras; trying it with its renderer switched off");
                    }
                    else
                    {
                        Plugin.Log.LogWarning($"[ScopeLens][red dot] stand-in for '{glass.name}' drew nothing either way: no effect on it in this mode");
                        return null;
                    }
                }
                FollowGlass(standIn, glass);
                return standIn;
            }
            MeshFilter source = glass.GetComponent<MeshFilter>();
            if (source == null || source.sharedMesh == null)
            {
                standIns[glass] = null;
                Plugin.Log.LogInfo($"[ScopeLens][red dot] '{glass.name}' has no plain mesh: no stand-in, no effect on it in this mode");
                return null;
            }
            var go = new GameObject(glass.name) { layer = glass.gameObject.layer };
            go.transform.SetParent(cache.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();

            renderer.sharedMaterial = StandInMaterial();
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.forceRenderingOff = true;
            standIns[glass] = renderer;
            standInWay[renderer] = 0;
            if (!standInHooked) { Camera.onPreCull += StandInPreCull; standInHooked = true; }

            scopeKeys[renderer] = ScopeKey(glass);
            FollowGlass(renderer, glass);
            Plugin.Log.LogInfo($"[ScopeLens][red dot] stand-in made for '{glass.name}' (switched off with its sight mode) under '{cache.name}', key '{scopeKeys[renderer]}'");
            return renderer;
        }

        private static void FollowGlass(Renderer standIn, Renderer glass)
        {
            Transform t = standIn.transform, g = glass.transform;

            t.SetPositionAndRotation(GlassMatrix(glass).MultiplyPoint3x4(Vector3.zero), g.rotation);
            Vector3 s = GlassLossyScale(glass), p = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(Mathf.Abs(p.x) > 1e-6f ? s.x / p.x : s.x, Mathf.Abs(p.y) > 1e-6f ? s.y / p.y : s.y, Mathf.Abs(p.z) > 1e-6f ? s.z / p.z : s.z);
        }

        private static readonly HashSet<string> notedBlankedGlass = new HashSet<string>();
        private static readonly Dictionary<Renderer, CollimatorSight> glassSights = new Dictionary<Renderer, CollimatorSight>();

        private static bool BlankedGlass(Renderer glass)
        {
            return false;
        }

        private static void RecordDot(Renderer lens, Camera camera, RenderTexture[] targets, CommandBuffer command, bool fallback)
        {
            if (command == null || lens == null || camera == null || targets == null || targets.Length == 0) return;
            if (BlankedGlass(lens)) return;
            RenderTexture target = targets[0];
            if (target == null) return;
            if (target.antiAliasing > 1 || SystemInfo.copyTextureSupport == CopyTextureSupport.None) return;
            if (!DescribeCollimator(lens, target, fallback, camera)) return;
            NoteDotDrawn(lens);
            EnsureMaterial();
            EnsureCopy(target);
            BodyPart[] body = Body(lens);

            BodyPart[] cover = WithHost(body, lens);

            material.SetTexture(CopyId, copy);
            material.SetVector(CenterId, dotCenter);
            material.SetVector(AxisUId, dotAxisU);
            material.SetVector(AxisVId, dotAxisV);
            material.SetFloat(RadiusId, dotRadius);
            material.SetFloat(ShapeScaleId, 1f / dotExtent);
            material.SetFloat(LensPullId, LensPulls[0]);
            bool known = shapes.TryGetValue(lens, out float[] shape);
            if (visibleShapes.TryGetValue(lens, out float[] visible) && visible != null) shape = visible;
            material.SetFloatArray(ShapeRId, shape ?? Circle);
            material.SetVector(ShapeInfoId, new Vector4(shape != null ? 1f : 0f, 0f, 0f, 0f));

            material.SetTexture(ShapeCentreId, Texture2D.blackTexture);

            command.BeginSample("Scope Lens Effects (red dot)");
            command.SetGlobalFloat(DotWideId, 1f);
            if (!known && shapePending == null)
            {
                EnsureShapeTexture();
                shapePending = lens;
                Renderer glass = lens;
                command.SetRenderTarget(shapeTexture);
                command.ClearRenderTarget(false, true, Color.clear);
                DrawGlass(command, lens, material, ShapeMaskPass);
                command.RequestAsyncReadback(shapeTexture, 0, TextureFormat.RGBAFloat, request => OnShapeReadback(request, glass, false));
            }

            bool live = false, liveRound = false;
            parallaxBound = false;
            frameFixed = false;
            if (Settings.RedDotLiveFrame.Value && shapes.TryGetValue(lens, out float[] whole) && whole != null)
                live = RecordLiveFrame(command, lens, camera, cover, whole, out liveRound);

            material.SetVector(ShapeInfoId, new Vector4(shape != null ? 1f : 0f, live ? 1f : 0f, live && liveRound ? 1f : 0f, DotSizeFor(lens)));
            material.SetFloat(FixedFrameId, live && frameFixed ? 1f : 0f);

            if (!live)
            {
                if (known)
                {
                    LoadKnownDots();
                    if (!knownDots.ContainsKey(ScopeKey(lens))) NoteNoSavedData(lens, "red dot / reflex sight", "no saved data");
                }
                command.SetGlobalFloat(DotWideId, 1f);
                command.EndSample("Scope Lens Effects (red dot)");
                return;
            }
            float drawWide = live ? LiveWide : GlassWide(lens);
            if (live && IsFollowDot(lens)) drawWide = Mathf.Max(drawWide, FollowWide);

            drawShiftOS = live && drawWide > 1.001f && knownDotPlanes.Count > 0 ? PlaneShiftOS(lens, camera) : Vector4.zero;
            command.SetGlobalVector(GlassShiftId, drawShiftOS);
            command.CopyTexture(target, 0, 0, copy, 0, 0);

            bool reticle = false;
            float reticleKept = Mathf.Clamp01(Settings.RedDotReticleLight.Value);
            Material reticleDraw = reticleMaterial != null ? reticleMaterial : reticleGlass != null ? reticleGlass.sharedMaterial : null;
            if (reticleKept < 1f && reticleGlass != null && reticleDraw != null)
            {
                reticle = true;

                command.GetTemporaryRT(ReticleId, target.width, target.height, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                command.SetRenderTarget(new RenderTargetIdentifier(ReticleId));
                command.ClearRenderTarget(false, true, Color.clear);
                command.DrawRenderer(reticleGlass, reticleDraw);

                List<Renderer> panels = EpicReticlePanels(reticleGlass);
                int drawnPanels = 0;
                foreach (Renderer panel in panels)
                {
                    if (panel == null || panel == reticleGlass || !panel.enabled || !panel.gameObject.activeInHierarchy) continue;
                    Material[] mats = panel.sharedMaterials;
                    for (int s = 0; s < mats.Length; s++)
                        if (mats[s] != null && IsReticleShader(mats[s].shader)) { command.DrawRenderer(panel, mats[s], s, -1); drawnPanels++; }
                }
                command.SetGlobalTexture(ReticleId, new RenderTargetIdentifier(ReticleId));
                if (notedReticle.Add(reticleGlass))
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] reticle of '{reticleGlass.name}' (material '{reticleDraw.name}', shader '{(reticleDraw.shader != null ? reticleDraw.shader.name : "none")}') " +
                        (panels.Count > 0 ? $"and its sight's {panels.Count} reticle panel(s) ({string.Join(", ", panels.Select(p => p.name + " '" + (p.sharedMaterial != null ? p.sharedMaterial.name : "none") + "'").ToArray())}; {drawnPanels} drawn now) " : "") +
                        $"left out of the effects' light ({(1f - reticleKept) * 100f:0} %)");
            }
            material.SetVector(ReticleInfoId, new Vector4(1f - reticleKept, reticle ? 1f : 0f, 0f, 0f));
            command.GetTemporaryRT(DotDepthId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
            command.SetRenderTarget(new RenderTargetIdentifier(target), new RenderTargetIdentifier(DotDepthId));
            command.ClearRenderTarget(true, false, Color.clear);
            DrawBody(command, cover, BodyDepthPass);
            if (live && parallaxBound) RecordVisibleEdge(command, lens, target);

            command.SetGlobalFloat(DotWideId, drawWide);

            DrawGlass(command, lens, material, GlassDepthPass);

            command.GetTemporaryRT(DotDepthArmsId, target.width, target.height, 24, FilterMode.Point, RenderTextureFormat.Depth);
            command.SetRenderTarget(new RenderTargetIdentifier(target), new RenderTargetIdentifier(DotDepthArmsId));
            command.ClearRenderTarget(true, false, Color.clear);
            command.SetGlobalFloat(DotWideId, 1f);
            DrawBody(command, cover, BodyDepthPass);
            DrawArms(command);
            DrawGunParts(command, lens, camera, drawWide);
            command.SetGlobalFloat(DotWideId, drawWide);
            DrawGlass(command, lens, material, GlassDepthPass);
            {
                command.GenerateMips(copy);
                Vector3 keepCenter = center, keepU = axisU, keepV = axisV;
                float keepRadius = radius;
                center = dotCenter; axisU = dotAxisU; axisV = dotAxisV; radius = dotRadius;
                try
                {
                    Settings.UseRedDot(true);
                    SetLookUniforms(lens, Vector2.zero, true);
                    RecordArmMemory(command, lens, camera, target, drawWide, new RenderTargetIdentifier(DotDepthId));
                    RecordChain(command, lens, camera, target, new RenderTargetIdentifier(DotDepthId), null, new RenderTargetIdentifier(DotDepthArmsId));
                }
                finally
                {
                    command.SetGlobalFloat(LightSrcOnId, 0f);
                    Settings.UseRedDot(false);
                    center = keepCenter; axisU = keepU; axisV = keepV; radius = keepRadius;
                }
            }
            command.SetGlobalFloat(DotWideId, 1f);
            command.SetGlobalVector(GlassShiftId, Vector4.zero);
            drawShiftOS = Vector4.zero;
            command.ReleaseTemporaryRT(DotDepthArmsId);
            command.ReleaseTemporaryRT(DotDepthId);
            if (reticle) command.ReleaseTemporaryRT(ReticleId);
            command.SetRenderTarget(new RenderTargetIdentifier(target));
            command.EndSample("Scope Lens Effects (red dot)");
        }

        private static readonly EBodyModelPart[] ArmParts = { EBodyModelPart.Hands, EBodyModelPart.Body };
        private static readonly List<SkinnedMeshRenderer> armRenderers = new List<SkinnedMeshRenderer>();
        private static Player armsOf;
        private static float armsFoundAt = -100f;
        private static bool armsFailed;

        private static void DrawArms(CommandBuffer command)
        {
            if (armsFailed) return;
            try
            {
                if (!ArmsNow()) return;
                foreach (SkinnedMeshRenderer r in armRenderers)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r.sharedMesh == null) continue;
                    for (int s = 0; s < r.sharedMesh.subMeshCount; s++) command.DrawRenderer(r, material, s, BodyDepthPass);
                }
            }
            catch (Exception error)
            {
                armsFailed = true;
                Plugin.Log.LogWarning($"[ScopeLens][red dot] the arms could not be put in front of the red dot effects ({error.GetType().Name}: {error.Message}); " +
                    "the effects show over a hand again (only the sight's body hides them)");
            }
        }

        private static bool ArmsNow()
        {
            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            if (player == null) return false;
            if (!ReferenceEquals(player, armsOf) || Time.unscaledTime - armsFoundAt > 5f || armRenderers.Exists(r => r == null)) FindArms(player);
            return true;
        }

        private static void FindArms(Player player)
        {
            armsOf = player;
            armsFoundAt = Time.unscaledTime;
            var before = new List<SkinnedMeshRenderer>(armRenderers);
            armRenderers.Clear();
            var skins = player.PlayerBody != null ? player.PlayerBody.BodySkins : null;
            if (skins == null) return;
            var names = new List<string>();
            foreach (EBodyModelPart part in ArmParts)
            {
                SkinnedMeshRenderer r = null;
                if (skins.TryGetValue(part, out EFT.Visual.LoddedSkin skin) && skin != null)
                    foreach (Renderer one in skin.GetRenderers())
                        if (one is SkinnedMeshRenderer nearest) { r = nearest; break; }
                if (r == null || r.sharedMesh == null || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                armRenderers.Add(r);
                names.Add($"{part} '{r.name}' ({r.sharedMesh.subMeshCount} parts)");
            }
            bool changed = before.Count != armRenderers.Count || before.Where((r, i) => !ReferenceEquals(r, armRenderers[i])).Any();
            if (changed)
                Plugin.Log.LogInfo($"[ScopeLens][red dot] arms that hide the red dot effects: {(names.Count > 0 ? string.Join(", ", names) : "none found")}");
        }

        private static void DrawBody(CommandBuffer command, BodyPart[] body, int pass)
        {
            foreach (BodyPart piece in body)
            {
                Renderer part = piece.Part;
                if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                foreach (int s in piece.SubMeshes) command.DrawRenderer(part, material, s, pass);
            }

            foreach (Renderer part in extraBody)
            {
                if (part == null || !part.enabled || !part.gameObject.activeInHierarchy) continue;
                MeshFilter filter = part.GetComponent<MeshFilter>();
                int subMeshes = filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : part.sharedMaterials.Length;
                for (int s = 0; s < subMeshes; s++) command.DrawRenderer(part, material, s, pass);
            }
        }

        private static bool SeeThrough(Material m)
        {
            return m == null || m.renderQueue >= 2500 ||
                (m.shader != null && m.shader.name.IndexOf("Collimator", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool GlassByName(Renderer r)
        {
            string name = r.name.ToLowerInvariant();
            return (name.Contains("lens") || name.Contains("glass") || name.Contains("linza")) &&
                !name.Contains("housing") && !name.Contains("cover") && !name.Contains("cap");
        }

        private static BodyPart[] Body(Renderer glass)
        {
            if (bodies.TryGetValue(glass, out BodyPart[] known) && known != null) return known;
            Transform root = BodyRoot(glass, true);
            BodyPart[] list = SolidParts(root, glass, null, out int skipped, out int skippedLayers);
            bodies[glass] = list;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] body of '{root.name}' around '{glass.name}': {list.Length} parts hide the glass under them " +
                $"({string.Join(", ", list.Take(12).Select(p => p.Part.name + (p.SubMeshes.Length > 1 ? $" x{p.SubMeshes.Length}" : "")))}{(list.Length > 12 ? ", ..." : "")}); " +
                $"{skipped} parts and {skippedLayers} see-through layers left out (glass, see-through, low detail)");
            return list;
        }

        private static Transform BodyRoot(Renderer glass, bool tell)
        {
            ScopePrefabCache owner = glass.GetComponentInParent<ScopePrefabCache>();

            if (owner != null && owner.transform.parent != null)
            {
                ScopePrefabCache around = owner.transform.parent.GetComponentInParent<ScopePrefabCache>();
                if (around != null && !HasSolidMesh(owner.transform, glass))
                {
                    if (tell) Plugin.Log.LogInfo($"[ScopeLens][red dot] '{owner.name}' has no body of its own: using the body of '{around.name}' around it");
                    owner = around;
                }
            }
            return owner != null ? owner.transform : glass.transform.parent != null ? glass.transform.parent : glass.transform;
        }

        private static BodyPart[] SolidParts(Transform root, Renderer glass, Transform skip, out int skipped, out int skippedLayers)
        {
            var lowDetail = new HashSet<Renderer>();
            foreach (LODGroup group in root.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (Renderer r in lods[i].renderers) if (r != null) lowDetail.Add(r);
                if (lods.Length > 0)
                    foreach (Renderer r in lods[0].renderers) if (r != null) lowDetail.Remove(r);
            }
            var keep = new List<BodyPart>();
            skipped = 0;
            skippedLayers = 0;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == glass || !(r is MeshRenderer) || lowDetail.Contains(r) || (skip != null && r.transform.IsChildOf(skip))) { skipped++; continue; }

                if (GlassByName(r)) { skipped++; continue; }
                Material[] materials = r.sharedMaterials;
                MeshFilter filter = r.GetComponent<MeshFilter>();
                int subMeshes = filter != null && filter.sharedMesh != null ? filter.sharedMesh.subMeshCount : materials.Length;
                var solid = new List<int>();
                for (int s = 0; s < subMeshes; s++)
                {
                    if (!SeeThrough(s < materials.Length ? materials[s] : null)) solid.Add(s);
                    else skippedLayers++;
                }
                if (solid.Count == 0) { skipped++; continue; }
                keep.Add(new BodyPart { Part = r, SubMeshes = solid.ToArray() });
            }
            return keep.ToArray();
        }

        private static bool HasSolidMesh(Transform root, Renderer glass)
        {
            foreach (MeshRenderer part in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (part == glass) continue;
                foreach (Material m in part.sharedMaterials) if (!SeeThrough(m)) return true;
            }
            return false;
        }

        private struct DotShape
        {
            internal Vector3 AxisU, AxisV, Center;
            internal float HalfU, HalfV, Radius, Extent;
            internal bool Allowed, SkipDigital;
        }
        private static readonly Dictionary<Renderer, DotShape> dotShapes = new Dictionary<Renderer, DotShape>();

        private static bool DescribeCollimator(Renderer lens, RenderTexture target, bool fallback, Camera camera)
        {
            bool skipDigital = Settings.SkipDigital.Value;
            if (lens == dotLens && skipDigital == dotSkipDigital) return dotAllowed;
            dotLens = lens;
            dotSkipDigital = skipDigital;
            if (dotShapes.TryGetValue(lens, out DotShape kept) && kept.SkipDigital == skipDigital)
            {
                dotAxisU = kept.AxisU; dotAxisV = kept.AxisV; dotCenter = kept.Center;
                dotHalfU = kept.HalfU; dotHalfV = kept.HalfV; dotRadius = kept.Radius; dotExtent = kept.Extent; dotAllowed = kept.Allowed;
                return dotAllowed;
            }
            MeshFilter filterComponent = lens.GetComponent<MeshFilter>();
            Mesh mesh = filterComponent != null ? filterComponent.sharedMesh : null;
            Bounds bounds = mesh != null ? mesh.bounds : lens.localBounds;
            Vector3 size = bounds.size;
            int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;

            float[] sides = { size.x, size.y, size.z };
            Array.Sort(sides);
            Vector3 centre = bounds.center;
            if (sides[0] > 0.6f * sides[1] && camera != null)
            {
                Vector3 toEye = lens.transform.InverseTransformDirection((camera.transform.position - GlassBounds(lens).center).normalized);
                Vector3 a = new Vector3(Mathf.Abs(toEye.x), Mathf.Abs(toEye.y), Mathf.Abs(toEye.z));
                int facing = a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
                if (facing != thin)
                {
                    float toward = toEye[facing] >= 0f ? 1f : -1f;
                    centre[facing] += toward * 0.5f * size[facing];
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] glass '{lens.name}' on '{ScopeName(lens)}' is not flat " +
                        $"({size.x * 1000f:0.0} x {size.y * 1000f:0.0} x {size.z * 1000f:0.0} mm): it faces the eye along axis {"xyz"[facing]}, not its thinnest side {"xyz"[thin]}; " +
                        $"glass plane on its side nearer the eye");
                }
                thin = facing;
            }
            dotAxisU = thin == 0 ? Vector3.up : Vector3.right;
            dotAxisV = thin == 2 ? Vector3.up : Vector3.forward;
            dotHalfU = 0.5f * Vector3.Dot(size, dotAxisU);
            dotHalfV = 0.5f * Vector3.Dot(size, dotAxisV);
            dotRadius = Mathf.Min(dotHalfU, dotHalfV);
            dotCenter = centre;
            dotAllowed = dotRadius > 1e-5f;

            bool digitalDevice = false;
            try { digitalDevice = IsDigitalDevice(SightRoot(lens.transform), null); }
            catch (Exception error) { Plugin.Log.LogWarning("[ScopeLens][red dot] could not check for a night vision / thermal device: " + error.Message); }
            if (skipDigital && digitalDevice) dotAllowed = false;

            dotExtent = dotAllowed ? 1.08f * Mathf.Sqrt(dotHalfU * dotHalfU + dotHalfV * dotHalfV) / dotRadius : 1f;

            string path = lens.name;
            int depth = 0;
            for (Transform t = lens.transform.parent; t != null && depth < 5; t = t.parent, depth++) path = t.name + "/" + path;
            Material shared = IsStandIn(lens) ? null : lens.sharedMaterial;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] glass '{path}' ({(fallback ? "not handed over by the game, found on the current sight mode" : "handed over by the game")}) | " +
                $"effect {(dotAllowed ? "on" : digitalDevice && skipDigital ? "off (part of a night vision / thermal device)" : "off (no glass disc)")} | " +
                $"mesh {(mesh != null ? mesh.name : "none")} size {size.x:0.0000} x {size.y:0.0000} x {size.z:0.0000}, half sides {dotHalfU:0.0000} / {dotHalfV:0.0000} | " +
                $"material '{(shared != null ? shared.name : "none")}' shader '{(shared != null && shared.shader != null ? shared.shader.name : "none")}' | " +
                $"target {target.width}x{target.height} {target.graphicsFormat}");
            if (dotShapes.Count > 200) dotShapes.Clear();
            dotShapes[lens] = new DotShape
            {
                AxisU = dotAxisU, AxisV = dotAxisV, Center = dotCenter, HalfU = dotHalfU, HalfV = dotHalfV, Radius = dotRadius,
                Extent = dotExtent, Allowed = dotAllowed, SkipDigital = skipDigital,
            };
            return dotAllowed;
        }

        private static void EnsureShapeTexture()
        {
            if (shapeTexture != null) return;
            shapeTexture = new RenderTexture(ShapeSize, ShapeSize, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            {
                name = "Scope Lens Red Dot Outline",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave,
            };
            shapeTexture.Create();
        }

        private static void OnShapeReadback(AsyncGPUReadbackRequest request, Renderer lens, bool visible)
        {
            if (shapePending == lens) shapePending = null;
            if (lens == null) return;
            var store = visible ? visibleShapes : shapes;
            string what = visible ? "window seen past the sight's body" : "whole glass";
            if (request.hasError)
            {
                Plugin.Log.LogWarning($"[ScopeLens][red dot] could not read the {what} of '{lens.name}'");
                store[lens] = null;
                return;
            }
            float[] radii = OutlineRadii(request, out int covered);
            if (radii == null)
            {
                Plugin.Log.LogWarning($"[ScopeLens][red dot] {what} of '{lens.name}' covered only {covered} texels: not used");
                store[lens] = null;
                return;
            }

            var filled = (float[])radii.Clone();
            for (int k = 0; k < ShapeBins; k++)
            {
                if (radii[k] > 0f) continue;
                for (int step = 1; step < ShapeBins / 2; step++)
                {
                    float a = radii[(k + step) % ShapeBins], b = radii[(k - step + ShapeBins) % ShapeBins];
                    if (a > 0f || b > 0f) { filled[k] = Mathf.Max(a, b); break; }
                }
            }
            store[lens] = filled;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] outline ({what}) of '{lens.name}': {covered} texels, edge {filled.Min():0.000} to {filled.Max():0.000} " +
                $"(right {filled[0]:0.000}, up {filled[ShapeBins / 4]:0.000}, left {filled[ShapeBins / 2]:0.000}, down {filled[3 * ShapeBins / 4]:0.000}; 1 = round glass)");
        }

        private static float[] OutlineRadii(AsyncGPUReadbackRequest request, out int covered)
        {
            var data = request.GetData<float>();
            var radii = new float[ShapeBins];
            covered = 0;
            for (int i = 0; i + 3 < data.Length; i += 4)
            {
                if (data[i + 2] < 0.5f) continue;
                float x = data[i], y = data[i + 1];
                float a = Mathf.Atan2(y, x) / (2f * Mathf.PI);
                if (a < 0f) a += 1f;
                int k = (int)(a * ShapeBins + 0.5f) % ShapeBins;
                float d = Mathf.Sqrt(x * x + y * y);
                if (d > radii[k]) radii[k] = d;
                covered++;
            }
            return covered < 200 ? null : radii;
        }

        private static Transform bareBone;
        private static Renderer bareGlass;
        private static readonly HashSet<string> notedBare = new HashSet<string>();

        private static Renderer BareSightGlass(Transform bone)
        {
            if (bone == null) return null;
            if (bone != bareBone)
            {
                bareBone = bone;
                bareGlass = null;
                Transform sight = bone.parent;
                if (sight != null)
                {
                    for (int i = 0; i < sight.childCount && bareGlass == null; i++)
                    {
                        Transform child = sight.GetChild(i);
                        CollimatorSight marked = child.GetComponent<CollimatorSight>();
                        if (marked != null)
                            bareGlass = marked.CollimatorMeshRenderer != null ? marked.CollimatorMeshRenderer : child.GetComponent<Renderer>();
                    }
                    for (int i = 0; i < sight.childCount && bareGlass == null; i++)
                    {
                        Renderer candidate = sight.GetChild(i).GetComponent<MeshRenderer>();
                        Material shared = candidate != null ? candidate.sharedMaterial : null;
                        if (shared != null && shared.shader != null && shared.shader.name.IndexOf("Collimator", StringComparison.OrdinalIgnoreCase) >= 0)
                            bareGlass = candidate;
                    }
                    if (bareGlass != null && notedBare.Add(sight.name + "|" + bareGlass.name))
                        Plugin.Log.LogInfo($"[ScopeLens][red dot] sight '{sight.name}' has no sight modes (no ScopePrefabCache), so the game does not hand its glass over; " +
                            $"using its red dot glass '{bareGlass.name}' next to the aim point '{bone.name}'");
                }
            }
            return bareGlass != null && bareGlass.enabled && bareGlass.gameObject.activeInHierarchy ? bareGlass : null;
        }

        private static Renderer FindCurrentGlass()
        {
            if (!Singleton<GameWorld>.Instantiated) return null;
            GameWorld world = Singleton<GameWorld>.Instance;
            Player player = world != null ? world.MainPlayer : null;
            var animation = player != null ? player.ProceduralWeaponAnimation : null;

            var aims = animation != null ? animation.ScopeAimTransforms : null;
            if (aims == null || aims.Count == 0) return null;
            EFT.Animations.ProceduralWeaponAnimation.SightNBone scope;
            try { scope = animation.CurrentScope; }
            catch (ArgumentOutOfRangeException) { return null; }
            ScopePrefabCache cache = scope?.ScopePrefabCache;
            if (cache == null) return BareSightGlass(scope?.Bone);
            int mode = cache.CurrentModeId;
            if (cache == fallbackCache && mode == fallbackMode)
                return fallbackGlass != null && fallbackGlass.enabled && fallbackGlass.gameObject.activeInHierarchy ? fallbackGlass : null;
            fallbackCache = cache;
            fallbackMode = mode;
            fallbackGlass = null;
            ScopePrefabCache.ScopeModeInfo info = mode >= 0 && mode < cache.ModesCount ? cache.GetScopeModeInfo(mode) : null;
            if (info == null || info.OpticSight != null) return null;
            string how;
            var found = new System.Text.StringBuilder();
            if (info.CollimatorSight != null)
            {
                fallbackGlass = info.CollimatorSight.CollimatorMeshRenderer != null
                    ? info.CollimatorSight.CollimatorMeshRenderer
                    : info.CollimatorSight.GetComponent<Renderer>();
                how = "marked as a red dot, but the game did not hand it over (mode changed after aiming started?)";

                Renderer slot = BlankedGlass(fallbackGlass) ? SlotDotGlass(cache, null, mode) : null;
                if (slot != null)
                {
                    fallbackGlass = slot;
                    how += $"; its own glass is blanked out, red dot sight '{ScopeName(slot)}' hangs in its slot and is used instead";
                }
            }
            else if ((fallbackGlass = SlotDotGlass(cache, null, mode)) != null)
                how = $"not marked as a red dot by the game; red dot sight '{ScopeName(fallbackGlass)}' hangs in its slot, its glass comes first";
            else
            {
                GameObject root = info.ModeGameObject != null ? info.ModeGameObject : cache.gameObject;
                foreach (Renderer candidate in root.GetComponentsInChildren<Renderer>(true))
                {
                    Material shared = candidate.sharedMaterial;
                    string shader = shared != null && shared.shader != null ? shared.shader.name : "none";
                    bool glass = shader.IndexOf("Collimator", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (glass && fallbackGlass == null) fallbackGlass = candidate;
                    if (found.Length < 600) found.Append($" '{candidate.name}' ({shader}{(glass ? ", glass" : "")});");
                }
                how = "not marked as a red dot by the game";
            }
            Plugin.Log.LogInfo($"[ScopeLens][red dot] sight '{cache.name}' mode {mode}: {how}; " +
                $"{(fallbackGlass != null ? "using '" + fallbackGlass.name + "'" : "no red dot glass found")}{(found.Length > 0 ? " | renderers:" + found : "")}");
            return fallbackGlass != null && fallbackGlass.enabled && fallbackGlass.gameObject.activeInHierarchy ? fallbackGlass : null;
        }        private static void ReleaseCopy()
        {
            if (copy == null) return;
            copy.Release();
            Object.Destroy(copy);
            copy = null;
            if (bright != null)
            {
                bright.Release();
                Object.Destroy(bright);
                bright = null;
            }
            ReleaseSteady();
            ReleaseBoostTextures();
            if (ghosts == null) return;
            ghosts.Release();
            Object.Destroy(ghosts);
            ghosts = null;
        }

        private static void ReleaseBoostTextures()
        {
            foreach (var texture in new[] { brightPow, ghostSrc })
                if (texture != null) { texture.Release(); Object.Destroy(texture); }
            brightPow = ghostSrc = null;
        }

        private static void EnsureBoostTextures(RenderTexture target, bool pow)
        {
            if (pow && !(brightPow != null && brightPow.width == target.width && brightPow.height == target.height))
            {
                if (brightPow != null) { brightPow.Release(); Object.Destroy(brightPow); }
                brightPow = NewBoostTexture("Scope Lens Bright Power", target, RenderTextureFormat.RGHalf);
            }
            if (!(ghostSrc != null && ghostSrc.width == target.width && ghostSrc.height == target.height))
            {
                if (ghostSrc != null) { ghostSrc.Release(); Object.Destroy(ghostSrc); }
                ghostSrc = NewBoostTexture("Scope Lens Ghost Source", target, RenderTextureFormat.ARGBHalf);
            }
        }

        private static RenderTexture NewBoostTexture(string name, RenderTexture target, RenderTextureFormat format)
        {
            var texture = new RenderTexture(target.width, target.height, 0, format, RenderTextureReadWrite.Linear)
            {
                name = name,
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        internal static void Release()
        {
            ReleaseCopy();
            ReleaseVignette();
            if (shapeTexture != null) { shapeTexture.Release(); Object.Destroy(shapeTexture); shapeTexture = null; }
            if (outlineTexture != null) { outlineTexture.Release(); Object.Destroy(outlineTexture); outlineTexture = null; }
            if (liveShape != null) { liveShape.Release(); Object.Destroy(liveShape); liveShape = null; }
            if (liveSeen != null) { liveSeen.Release(); Object.Destroy(liveSeen); liveSeen = null; }
            foreach (RenderTexture[] held in heldFrames.Values) ReleaseHeld(held);
            heldFrames.Clear();
            foreach (Texture2D[] saved in savedFrames.Values) DestroySaved(saved);
            savedFrames.Clear();
            savedEyes.Clear();
            heldEyes.Clear();
            ReleaseScopeReticle();
            ReleaseFarHook();
            if (parallaxShape != null) { parallaxShape.Release(); Object.Destroy(parallaxShape); parallaxShape = null; }
            if (parallaxSeen != null) { parallaxSeen.Release(); Object.Destroy(parallaxSeen); parallaxSeen = null; }
            if (parallaxCentre != null) { parallaxCentre.Release(); Object.Destroy(parallaxCentre); parallaxCentre = null; }
            heldAimTime.Clear();
            heldSaving.Clear();
            if (stripQuad != null) { Object.Destroy(stripQuad); stripQuad = null; }
            if (reticleCoverMaterial != null) { Object.Destroy(reticleCoverMaterial); reticleCoverMaterial = null; }
            if (seenTexture != null) { seenTexture.Release(); Object.Destroy(seenTexture); seenTexture = null; }
            if (snapNoSmear != null) Object.Destroy(snapNoSmear);
            if (snapNoWarp != null) Object.Destroy(snapNoWarp);
            snapNoSmear = snapNoWarp = null;
            if (material != null) Object.Destroy(material);
            material = null;
            if (besideMaterial != null) Object.Destroy(besideMaterial);
            besideMaterial = null;
            if (beforeFtoLens != null) { beforeFtoLens.Release(); Object.Destroy(beforeFtoLens); beforeFtoLens = null; }
            if (ftoClearCamera != null && ftoClearBuffer != null) ftoClearCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, ftoClearBuffer);
            ftoClearCamera = null;
            if (ftoClearHooked) { Camera.onPreRender -= FtoClearPreRender; ftoClearHooked = false; }
            if (bundle != null) bundle.Unload(true);
            bundle = null;
        }
    }
}
