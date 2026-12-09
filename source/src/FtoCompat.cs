using System;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static class FtoCompat
    {
        private const string FtoGuid = "com.rootdarkarchon.fucktheseoptics";
        private const int MaxStateLogs = 40;

        private static bool looked, broken;
        private static PropertyInfo instanceProperty;
        private static MethodInfo lockedMethod;
        private static ConfigEntry<bool> pixelLock;
        private static bool lastLocked, lastPixelLock, lastInstance;
        private static Renderer lastLens;
        private static int stateLogs, locks;

        internal static bool LockedThisFrame { get; private set; }

        internal static bool Broken => broken;
        internal static bool EffectsWhileLocked
        {
            get
            {
                return true;
            }
        }

        private static FieldInfo materialField;
        private static PropertyInfo reticleLiveProperty;
        private static readonly int S0Id = Shader.PropertyToID("_FtoOpticS0"), FrameId = Shader.PropertyToID("_FtoOpticFrame"),
            ParamsId = Shader.PropertyToID("_FtoOpticParams"), ReticleBaseId = Shader.PropertyToID("_FtoReticleBase");
        private static bool notedReticle;

        private static FieldInfo reticleFrameField, opticFrameField, reticleBaseField;

        internal static bool TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out Texture reticleBase, out string why)
        {
            s0 = frame = parameters = Vector4.zero;
            reticleBase = null;
            why = "";
            if (instanceProperty == null || broken) { why = "FuckTheseOptics not readable"; return false; }
            try
            {
                object instance = instanceProperty.GetValue(null, null);
                if (instance == null) { why = "its optic lock is not running"; return false; }
                if (materialField == null)
                {
                    const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    Type type = instance.GetType();
                    materialField = type.GetField("_material", any);
                    reticleLiveProperty = type.GetProperty("ReticleLive", any);
                    reticleFrameField = type.GetField("_reticleFrame", any);
                    opticFrameField = type.GetField("_opticFrame", any);
                    reticleBaseField = type.GetField("_reticleBase", any);
                    if (materialField == null)
                    {
                        why = "its material was not found (ReticleLive " + (reticleLiveProperty != null) + ")";
                        return false;
                    }
                }
                if (!(materialField.GetValue(instance) is Material material) || material == null) { why = "its material is gone"; return false; }
                s0 = material.GetVector(S0Id);
                frame = material.GetVector(FrameId);
                parameters = material.GetVector(ParamsId);
                if (!(parameters.x >= 1f && frame.z >= 1f && frame.w >= 1f))
                {
                    why = $"its picture place is not set (n {parameters.x:0.#}, internal {frame.z:0}x{frame.w:0})";
                    return false;
                }
                bool live = reticleLiveProperty != null && (bool)reticleLiveProperty.GetValue(instance, null);

                Texture target = (reticleBaseField != null ? reticleBaseField.GetValue(instance) as Texture : null) ?? material.GetTexture(ReticleBaseId);
                if (target is RenderTexture rt && !rt.IsCreated()) target = null;
                if (live && target != null)
                {
                    reticleBase = target;
                    why = "its reticle target is live";
                }
                else
                {
                    string frames = reticleFrameField != null && opticFrameField != null
                        ? $"reticle frame {reticleFrameField.GetValue(instance)}, picture frame {opticFrameField.GetValue(instance)}, now {Time.frameCount}"
                        : "frames unknown";
                    why = $"its reticle is in its picture (ReticleLive {(reticleLiveProperty == null ? "unknown" : live.ToString())}, " +
                        $"reticle target {(target != null ? target.width + "x" + target.height : "none")}, {frames})";
                }
                return true;
            }
            catch (Exception error)
            {
                why = "reading it failed (" + error.GetType().Name + ": " + Inner(error).Message + ")";
                if (!notedReticle)
                {
                    notedReticle = true;
                    Plugin.Log.LogWarning("[ScopeLens] FuckTheseOptics' reticle could not be read: " + why);
                }
                return false;
            }
        }

        private static readonly int MaskJinvId = Shader.PropertyToID("_FtoOpticMaskJinv"), TemporalId = Shader.PropertyToID("_FtoOpticTemporal");

        internal static bool TryPictureDisc(out float radiusInternal, out float internalWidth, out string why)
        {
            radiusInternal = internalWidth = 0f;
            if (!TryReticle(out _, out Vector4 frame, out Vector4 parameters, out _, out why)) return false;
            try
            {
                object instance = instanceProperty.GetValue(null, null);
                if (!(materialField.GetValue(instance) is Material material) || material == null) { why = "its material is gone"; return false; }
                Vector4 jinv = material.GetVector(MaskJinvId), temporal = material.GetVector(TemporalId);
                float det = Mathf.Abs(jinv.x * jinv.w - jinv.y * jinv.z);
                float radiusC = temporal.w > 0f ? temporal.w : parameters.y;
                if (!(det > 1e-12f) || !(radiusC > 0f) || parameters.z <= 0f) { why = $"its picture disc is not set (det {det}, radius {radiusC}, fade {parameters.z})"; return false; }
                radiusInternal = radiusC / Mathf.Sqrt(det);
                internalWidth = frame.z;
                why = $"mask radius {radiusC:0.###} c ({(temporal.w > 0f ? "mask" : "mask + margin")}), Jinv ({jinv.x:0.####}, {jinv.y:0.####}, {jinv.z:0.####}, {jinv.w:0.####}), picture n {parameters.x:0}";
                return true;
            }
            catch (Exception error)
            {
                why = "reading it failed (" + error.GetType().Name + ": " + Inner(error).Message + ")";
                return false;
            }
        }

        private static FieldInfo opticField;
        private static readonly int OpticJinvId = Shader.PropertyToID("_FtoOpticJinv");

        internal static Camera OpticCamera()
        {
            if (instanceProperty == null || broken) return null;
            try
            {
                object instance = instanceProperty.GetValue(null, null);
                if (instance == null) return null;
                if (opticField == null) opticField = instance.GetType().GetField("_optic", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                return opticField?.GetValue(instance) as Camera;
            }
            catch (Exception) { return null; }
        }

        internal static bool TryOpticDisc(out Vector4 s0, out Vector4 jinv, out Vector4 parameters)
        {
            s0 = jinv = parameters = Vector4.zero;
            if (instanceProperty == null || broken || materialField == null) return false;
            try
            {
                object instance = instanceProperty.GetValue(null, null);
                if (instance == null || !(materialField.GetValue(instance) is Material material) || material == null) return false;
                s0 = material.GetVector(S0Id);
                jinv = material.GetVector(OpticJinvId);
                parameters = material.GetVector(ParamsId);
                return parameters.x >= 1f && parameters.y > 0f && parameters.z > 0f && Mathf.Abs(jinv.x * jinv.w - jinv.y * jinv.z) > 1e-12f;
            }
            catch (Exception) { return false; }
        }

        internal static void LookNow()
        {
            if (!looked) Look();
        }

        internal static bool Locked(Renderer lens)
        {
            LockedThisFrame = LockedNow(lens);
            return LockedThisFrame;
        }

        private static bool LockedNow(Renderer lens)
        {
            if (!looked) Look();
            if (instanceProperty == null && !broken) return false;
            bool locked;
            object instance = null;
            if (broken)
            {
                locked = true;
            }
            else
            {
                try
                {
                    instance = instanceProperty.GetValue(null, null);
                    locked = instance != null && lens != null && (bool)lockedMethod.Invoke(instance, new object[] { lens });
                }
                catch (Exception error)
                {
                    broken = true;
                    locked = true;
                    Plugin.Log.LogWarning("[ScopeLens] FuckTheseOptics could not be asked whether it owns the scope picture (" +
                        error.GetType().Name + ": " + Inner(error).Message + "): scope effects off while it is installed, red dots carry on");
                }
            }
            Note(lens, locked, instance != null);
            return locked;
        }

        private static void Look()
        {
            looked = true;
            Type integration = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "FuckTheseOptics") continue;
                integration = assembly.GetType("FuckTheseOptics.OpticLock.OpticLockIntegration", false);
                Type settings = assembly.GetType("FuckTheseOptics.Settings", false);
                object entry = settings?.GetField("OpticLockEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)
                    ?? settings?.GetProperty("OpticLockEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null, null);
                pixelLock = entry as ConfigEntry<bool>;
                break;
            }
            string version = BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(FtoGuid, out BepInEx.PluginInfo info) ? info.Metadata.Version.ToString() : "not loaded";
            if (integration == null)
            {
                if (LensHook.FtoLensDraw)
                {
                    broken = true;
                    Plugin.Log.LogWarning("[ScopeLens] FuckTheseOptics' lens draw is hooked but its optic lock was not found (plugin " + version +
                        "): scope effects off, red dots carry on");
                }
                else Plugin.Log.LogInfo("[ScopeLens] FuckTheseOptics: not installed");
                return;
            }
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;
            instanceProperty = integration.GetProperty("Instance", any | BindingFlags.Static);
            lockedMethod = integration.GetMethod("OutputOpticLocked", any | BindingFlags.Instance, null, new[] { typeof(Renderer) }, null);
            if (instanceProperty == null || lockedMethod == null || lockedMethod.ReturnType != typeof(bool))
            {
                broken = true;
                Plugin.Log.LogWarning("[ScopeLens] FuckTheseOptics " + version + ": its optic lock changed (Instance " + (instanceProperty != null) +
                    ", OutputOpticLocked " + (lockedMethod != null) + "): scope effects off while it is installed, red dots carry on");
                instanceProperty = null;
                return;
            }
            Plugin.Log.LogInfo("[ScopeLens] FuckTheseOptics " + version + " found: lens draw hooked through it " + LensHook.FtoLensDraw +
                ", Pixel-locked optics setting " + (pixelLock != null ? (pixelLock.Value ? "on" : "off") : "unknown") +
                ". While it owns a scope's picture the scope effects are drawn over it (4. Debug / Scope Effects With FuckTheseOptics: " +
                (EffectsWhileLocked ? "on" : "off, they stand aside") + "); red dots are not affected");
        }

        private static void Note(Renderer lens, bool locked, bool instance)
        {
            bool setting = pixelLock != null && pixelLock.Value;
            if (stateLogs == 0)
            {
                stateLogs++;
                lastLocked = locked; lastPixelLock = setting; lastInstance = instance; lastLens = lens;
                Plugin.Log.LogInfo("[ScopeLens] FuckTheseOptics at the first scope frame: optic lock " + (instance ? "running" : "not running (failed or skipped at start-up)") +
                    ", Pixel-locked optics " + (pixelLock != null ? (setting ? "on" : "off") : "unknown") + ", owns '" + Name(lens) + "': " + locked);
                if (locked) locks++;
                return;
            }
            if (locked == lastLocked && setting == lastPixelLock && instance == lastInstance && lens == lastLens) return;
            if (locked && !lastLocked) locks++;
            if (stateLogs < MaxStateLogs)
            {
                stateLogs++;
                string what = locked != lastLocked
                    ? (locked ? "took over '" + Name(lens) + "'" + (EffectsWhileLocked && !broken ? ": scope effects drawn over its picture" : ": scope effects off")
                        : "gave back '" + Name(lens) + "': scope effects as usual")
                    : lens != lastLens ? "scope changed to '" + Name(lens) + "' (owned: " + locked + ")"
                    : "state changed";
                Plugin.Log.LogInfo("[ScopeLens] FuckTheseOptics " + what + " (lock no. " + locks + ", Pixel-locked optics " +
                    (pixelLock != null ? (setting ? "on" : "off") : "unknown") + ", optic lock " + (instance ? "running" : "not running") + ")" +
                    (stateLogs == MaxStateLogs ? "; no more of these lines this session" : ""));
            }
            lastLocked = locked; lastPixelLock = setting; lastInstance = instance; lastLens = lens;
        }

        private static string Name(Renderer lens)
        {
            if (lens == null) return "none";
            Transform t = lens.transform;
            while (t.parent != null && !t.name.StartsWith("scope_", StringComparison.OrdinalIgnoreCase)) t = t.parent;
            return lens.name + "' on '" + t.name.Replace("(Clone)", "");
        }

        private static Exception Inner(Exception error) => error is TargetInvocationException && error.InnerException != null ? error.InnerException : error;
    }
}
