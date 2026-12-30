using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal sealed class OpticView
    {
        internal Renderer Lens;
        internal Material NativeMaterial;
        internal Camera Camera;
        internal RenderTexture[] HdrTargets;
        internal RenderTexture Depth;
        internal Renderer Collimator;
        internal Material CollimatorMaterial;
        internal CommandBuffer Buffer;
    }

    internal static class LensHook
    {
        internal static Renderer Lens(OpticView view) => view?.Lens;
        internal static Camera Camera(OpticView view) => view?.Camera;
        internal static RenderTexture[] HdrTargets(OpticView view) => view?.HdrTargets;
        internal static RenderTexture Depth(OpticView view) => view?.Depth;
        internal static Material NativeMaterial(OpticView view) => view?.NativeMaterial;
        internal static Renderer Collimator(OpticView view) => view?.Collimator;
        internal static Material CollimatorMaterial(OpticView view) => view?.CollimatorMaterial;

        internal static Camera RetriceCamera(Component retrice) => null;
        internal static SkinnedMeshRenderer RetriceRenderer(Component retrice) => null;
        internal static Material RetriceMaterial(Component retrice) => null;
        internal static float RetriceScale(Component retrice) => 1f;
        internal static bool RetriceCanUpdate(Component retrice) => false;
    }
}
