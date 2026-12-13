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

        private enum ReadState { NotReadable, NotRunning, NoMaterial, MaterialGone, PlaceNotSet, Failed, Live, InPicture }
        private static int readFrame = -1;
        private static ReadState readState;
        private static Vector4 readS0, readFrameSize, readParams, readMaskJinv, readTemporal;
        private static Texture readReticleBase;
        private static bool readLive;
        private static Exception readError;

        private static Func<object> instanceGetter;
        private static object boundInstance;
        private static bool fieldsLooked;
        private static Func<Renderer, bool> lockedCall;
        private static Func<bool> liveCall;
        private static readonly object[] lockedArgs = new object[1];

        internal static bool TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out Texture reticleBase)
        {
            if (readFrame != Time.frameCount) Read();
            s0 = readS0;
            frame = readFrameSize;
            parameters = readParams;
            reticleBase = readState == ReadState.Live ? readReticleBase : null;
            return readState == ReadState.Live || readState == ReadState.InPicture;
        }

        private static void Read()
        {
            readFrame = Time.frameCount;
            readState = ReadState.NotReadable;
            readS0 = readFrameSize = readParams = readMaskJinv = readTemporal = Vector4.zero;
            readReticleBase = null;
            readLive = false;
            readError = null;
            if (instanceProperty == null || broken) return;
            try
            {
                object instance = Instance();
                if (instance == null) { readState = ReadState.NotRunning; return; }
                BindTo(instance);
                if (materialField == null) { readState = ReadState.NoMaterial; return; }
                if (!(materialField.GetValue(instance) is Material material) || material == null) { readState = ReadState.MaterialGone; return; }
                readS0 = material.GetVector(S0Id);
                readFrameSize = material.GetVector(FrameId);
                readParams = material.GetVector(ParamsId);
                if (!(readParams.x >= 1f && readFrameSize.z >= 1f && readFrameSize.w >= 1f)) { readState = ReadState.PlaceNotSet; return; }
                readLive = reticleLiveProperty != null && (liveCall != null ? liveCall() : (bool)reticleLiveProperty.GetValue(instance, null));
                readReticleBase = readLive ? ReticleTarget(instance, material) : null;
                readState = readReticleBase != null ? ReadState.Live : ReadState.InPicture;
                readMaskJinv = material.GetVector(MaskJinvId);
                readTemporal = material.GetVector(TemporalId);
            }
            catch (Exception error)
            {
                readState = ReadState.Failed;
                readError = error;
                if (!notedReticle)
                {
                    notedReticle = true;
                    Plugin.Log.LogWarning("[ScopeLens] FuckTheseOptics' reticle could not be read: " + ReticleWhy());
                }
            }
        }

        private static Texture ReticleTarget(object instance, Material material)
        {
            Texture target = reticleBaseField != null ? reticleBaseField.GetValue(instance) as Texture
                : material.HasProperty(ReticleBaseId) ? material.GetTexture(ReticleBaseId) : null;
            if (target == null) return null;
            if (target is RenderTexture rt && !rt.IsCreated()) return null;
            return target;
        }

        internal static string ReticleWhy()
        {
            switch (readState)
            {
                case ReadState.NotReadable: return "FuckTheseOptics not readable";
                case ReadState.NotRunning: return "its optic lock is not running";
                case ReadState.NoMaterial: return "its material was not found (ReticleLive " + (reticleLiveProperty != null) + ")";
                case ReadState.MaterialGone: return "its material is gone";
                case ReadState.PlaceNotSet: return $"its picture place is not set (n {readParams.x:0.#}, internal {readFrameSize.z:0}x{readFrameSize.w:0})";
                case ReadState.Failed: return readError == null ? "reading it failed" : "reading it failed (" + readError.GetType().Name + ": " + Inner(readError).Message + ")";
                case ReadState.Live: return "its reticle target is live";
            }
            try
            {
                object instance = boundInstance;
                Texture target = instance != null && reticleBaseField != null ? reticleBaseField.GetValue(instance) as Texture : null;
                string frames = instance != null && reticleFrameField != null && opticFrameField != null
                    ? $"reticle frame {reticleFrameField.GetValue(instance)}, picture frame {opticFrameField.GetValue(instance)}, now {Time.frameCount}"
                    : "frames unknown";
                return $"its reticle is in its picture (ReticleLive {(reticleLiveProperty == null ? "unknown" : readLive.ToString())}, " +
                    $"reticle target {(target != null ? target.width + "x" + target.height : "none")}, {frames})";
            }
            catch (Exception) { return "its reticle is in its picture"; }
        }

        private static readonly int MaskJinvId = Shader.PropertyToID("_FtoOpticMaskJinv"), TemporalId = Shader.PropertyToID("_FtoOpticTemporal");

        internal static bool TryPictureDisc(out float radiusInternal, out float internalWidth)
        {
            radiusInternal = internalWidth = 0f;
            if (!TryReticle(out _, out Vector4 frame, out Vector4 parameters, out _)) return false;
            if (!DiscRadius(parameters, out float radiusC, out float det)) return false;
            radiusInternal = radiusC / Mathf.Sqrt(det);
            internalWidth = frame.z;
            return true;
        }

        private static bool DiscRadius(Vector4 parameters, out float radiusC, out float det)
        {
            det = Mathf.Abs(readMaskJinv.x * readMaskJinv.w - readMaskJinv.y * readMaskJinv.z);
            radiusC = readTemporal.w > 0f ? readTemporal.w : parameters.y;
            return det > 1e-12f && radiusC > 0f && parameters.z > 0f;
        }

        internal static string PictureDiscWhy()
        {
            if (readState != ReadState.Live && readState != ReadState.InPicture) return ReticleWhy();
            Vector4 jinv = readMaskJinv;
            if (!DiscRadius(readParams, out float radiusC, out float det)) return $"its picture disc is not set (det {det}, radius {radiusC}, fade {readParams.z})";
            return $"mask radius {radiusC:0.###} c ({(readTemporal.w > 0f ? "mask" : "mask + margin")}), Jinv ({jinv.x:0.####}, {jinv.y:0.####}, {jinv.z:0.####}, {jinv.w:0.####}), picture n {readParams.x:0}";
        }

        private static object Instance() => instanceGetter != null ? instanceGetter() : instanceProperty.GetValue(null, null);

        private static void BindTo(object instance)
        {
            if (instance == null || ReferenceEquals(instance, boundInstance)) return;
            boundInstance = instance;
            if (!fieldsLooked)
            {
                fieldsLooked = true;
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                Type type = instance.GetType();
                materialField = type.GetField("_material", any);
                reticleLiveProperty = type.GetProperty("ReticleLive", any);
                reticleFrameField = type.GetField("_reticleFrame", any);
                opticFrameField = type.GetField("_opticFrame", any);
                reticleBaseField = type.GetField("_reticleBase", any);
                opticField = type.GetField("_optic", any);
            }
            lockedCall = MakeDelegate<Func<Renderer, bool>>(instance, lockedMethod);
            liveCall = reticleLiveProperty != null && reticleLiveProperty.PropertyType == typeof(bool)
                ? MakeDelegate<Func<bool>>(instance, reticleLiveProperty.GetGetMethod(true)) : null;
        }

        private static T MakeDelegate<T>(object target, MethodInfo method) where T : class
        {
            if (method == null) return null;
            try
            {
                return (method.IsStatic ? Delegate.CreateDelegate(typeof(T), method, false) : Delegate.CreateDelegate(typeof(T), target, method, false)) as T;
            }
            catch (Exception) { return null; }
        }

        private static FieldInfo opticField;
        private static readonly int OpticJinvId = Shader.PropertyToID("_FtoOpticJinv");

        private static int opticCameraFrame = -1;
        private static Camera opticCamera;

        internal static Camera OpticCamera()
        {
            if (instanceProperty == null || broken) return null;
            if (opticCameraFrame == Time.frameCount) return opticCamera;
            opticCameraFrame = Time.frameCount;
            opticCamera = null;
            try
            {
                object instance = Instance();
                if (instance == null) return null;
                BindTo(instance);
                opticCamera = opticField?.GetValue(instance) as Camera;
            }
            catch (Exception) { opticCamera = null; }
            return opticCamera;
        }

        internal static bool TryOpticDisc(out Vector4 s0, out Vector4 jinv, out Vector4 parameters)
        {
            s0 = jinv = parameters = Vector4.zero;
            if (instanceProperty == null || broken || materialField == null) return false;
            try
            {
                object instance = Instance();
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
            readFrame = -1;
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
                    instance = Instance();
                    BindTo(instance);
                    locked = instance != null && lens != null && (lockedCall != null ? lockedCall(lens) : InvokeLocked(instance, lens));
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

        private static bool InvokeLocked(object instance, Renderer lens)
        {
            lockedArgs[0] = lens;
            try { return (bool)lockedMethod.Invoke(instance, lockedArgs); }
            finally { lockedArgs[0] = null; }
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
            instanceGetter = MakeDelegate<Func<object>>(null, instanceProperty.GetGetMethod(true));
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
                    ", Pixel-locked optics " + (pixelLock != null ? (setting ? "on" : "off") : "unknown") + ", owns '" + Name(lens) + "': " + locked +
                    " (asked through delegates: instance " + (instanceGetter != null) + ", lock " + (lockedCall != null) + ", reticle live " + (liveCall != null) + ")");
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
