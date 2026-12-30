using System;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private static float[] CpuGlassOutline(Renderer lens, out int samples, out string why)
        {
            samples = 0;
            why = null;
            MeshFilter filter = lens.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) { why = "no mesh"; return null; }
            if (!GlassMesh.Read(mesh, out float[] pos, out int[] tri, out why)) return null;
            float[] radii = GlassMesh.Outline(pos, tri, dotCenter, dotAxisU, dotAxisV, dotRadius, ShapeBins, out samples, out double area);

            if (area < 0.007) { why = $"glass area only {area:0.0000} square radii"; return null; }
            return radii;
        }

        private static float[] StoreWholeOutline(Renderer lens, float[] radii, int samples)
        {
            float[] filled = GlassMesh.FillGaps(radii);
            float min = float.MaxValue, max = 0f;
            foreach (float v in filled) { min = Math.Min(min, v); max = Math.Max(max, v); }
            shapes[lens] = filled;
            Plugin.Log.LogInfo($"[ScopeLens][red dot] outline (whole glass) of '{lens.name}': {samples} edge samples (from its mesh), edge {min:0.000} to {max:0.000} " +
                $"(right {filled[0]:0.000}, up {filled[ShapeBins / 4]:0.000}, left {filled[ShapeBins / 2]:0.000}, down {filled[3 * ShapeBins / 4]:0.000}; 1 = round glass)");
            return filled;
        }
    }
}
