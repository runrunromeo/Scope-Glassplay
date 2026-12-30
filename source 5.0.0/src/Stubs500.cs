using UnityEngine;

namespace ScopeLensEffects
{
    internal enum WttSightChoice
    {
        AllWTT,
        Original7Unsaved,
        OriginalAllReplaced,
    }

    internal enum EpicSightChoice
    {
        Epic,
        GameAcog,
        GameAimpoint,
        GameAll
    }

    internal enum ClipOnTestPart
    {
        Full,
        NoReticleRead,
        NoShadowRead,
        NoFarFade,
        CopyOnly,
    }

    internal static partial class LensEffect
    {
        private static bool IsMsaa(RenderTexture target) => target.antiAliasing > 1;
        private static Bounds NoMeshBounds(Renderer lens) => lens.localBounds;

        private static bool ClipOnTesting(ClipOnTestPart part) => false;
        private static void NoteClipOnState(Renderer lens, Camera camera, RenderTexture target, Texture camTex) { }

        private static float nextDirtLog = float.MaxValue;
        private static void RequestDirtLog(UnityEngine.Rendering.CommandBuffer command, Renderer lens, Camera camera, RenderTexture target,
            UnityEngine.Rendering.RenderTargetIdentifier depthId) { }
        private static void ReleaseDirtLog() { }

#pragma warning disable CS0649
        private static Mesh noPipMesh;
#pragma warning restore CS0649
    }

    internal static class FtoCompat
    {
        internal static bool LockedThisFrame => false;
        internal static bool Locked(Renderer lens) => false;
        internal static void LookNow() { }
        internal static Camera OpticCamera() => null;
        internal static string ReticleWhy() => "not in SPT 5.0";
        internal static string PictureDiscWhy() => "not in SPT 5.0";
        internal static string LensPoseDifference(Renderer lens, Camera camera, Vector3 centre, Vector3 axisU, float radius, int width, int height) => "";

        internal static bool TryReticle(out Vector4 s0, out Vector4 frame, out Vector4 parameters, out Texture reticleBase)
        {
            s0 = frame = parameters = Vector4.zero;
            reticleBase = null;
            return false;
        }

        internal static bool TryPictureDisc(out float radiusInternal, out float internalWidth)
        {
            radiusInternal = internalWidth = 0f;
            return false;
        }

        internal static bool TryOpticDisc(out Vector4 s0, out Vector4 jinv, out Vector4 parameters)
        {
            s0 = jinv = parameters = Vector4.zero;
            return false;
        }
    }

    internal static class WttModels
    {
        internal static void ReportPaths() { }
    }
}
