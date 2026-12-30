using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private static readonly Dictionary<CollimatorSight, Vector3> sightOwnScale = new Dictionary<CollimatorSight, Vector3>();
        private static readonly Dictionary<Renderer, CollimatorSight> glassScaleSight = new Dictionary<Renderer, CollimatorSight>();
        private static readonly List<CollimatorSight> goneSights = new List<CollimatorSight>();

        private static readonly Dictionary<CollimatorSight, Vector3> notedSightScale = new Dictionary<CollimatorSight, Vector3>();

        internal static void InstallGlassScale(Harmony harmony)
        {
            MethodInfo awake = AccessTools.DeclaredMethod(typeof(CollimatorSight), "Awake");
            if (awake == null) throw new MissingMethodException("CollimatorSight.Awake not found");
            harmony.Patch(awake, prefix: new HarmonyMethod(typeof(LensEffect), nameof(NoteOwnScale)));
        }

        private static void NoteOwnScale(CollimatorSight __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (sightOwnScale.Count >= 2048) ForgetGoneSights();
                if (!sightOwnScale.ContainsKey(__instance)) sightOwnScale[__instance] = __instance.transform.localScale;
            }
            catch (Exception) { }
        }

        private static void ForgetGoneSights()
        {
            goneSights.Clear();
            foreach (CollimatorSight sight in sightOwnScale.Keys) if (sight == null) goneSights.Add(sight);
            foreach (CollimatorSight sight in goneSights) sightOwnScale.Remove(sight);
            goneSights.Clear();
            if (sightOwnScale.Count >= 16384) sightOwnScale.Clear();
        }

        private const int MaxScaleLines = 40;
        private static bool glassScaleOff;
        private static int scaleLines;
        private static Renderer frameGlass;
        private static int frameGlassAt = -1;
        private static bool frameResized;
        private static Matrix4x4 frameFix = Matrix4x4.identity;
        private static Vector3 frameBack = Vector3.one;

        private static bool GlassResize(Renderer glass, out Matrix4x4 fix, out Vector3 back)
        {
            fix = Matrix4x4.identity;
            back = Vector3.one;
            if (glassScaleOff || ReferenceEquals(glass, null)) return false;
            int frame = Time.frameCount;
            if (frame == frameGlassAt && ReferenceEquals(glass, frameGlass))
            {
                fix = frameFix;
                back = frameBack;
                return frameResized;
            }
            bool resized;
            try { resized = CheckGlassScale(glass, out fix, out back); }
            catch (Exception error)
            {
                glassScaleOff = true;
                Plugin.Log.LogWarning("[ScopeLens][red dot] the red dot sight size check stopped after an error (" + error.Message +
                    "): red dot glass is used as it is from now on");
                fix = Matrix4x4.identity;
                back = Vector3.one;
                return false;
            }
            frameGlass = glass;
            frameGlassAt = frame;
            frameResized = resized;
            frameFix = fix;
            frameBack = back;
            return resized;
        }

        private static bool CheckGlassScale(Renderer glass, out Matrix4x4 fix, out Vector3 back)
        {
            fix = Matrix4x4.identity;
            back = Vector3.one;
            if (glass == null) return false;
            if (!glassScaleSight.TryGetValue(glass, out CollimatorSight sight))
            {
                sight = glass.GetComponentInParent<CollimatorSight>(true);
                if (glassScaleSight.Count > 500) glassScaleSight.Clear();
                glassScaleSight[glass] = sight;
            }
            if (sight == null) return false;
            Transform t = sight.transform;
            Vector3 now = t.localScale;
            bool known = sightOwnScale.TryGetValue(sight, out Vector3 own);
            bool same = known && Mathf.Abs(now.x - own.x) < 1e-6f && Mathf.Abs(now.y - own.y) < 1e-6f && Mathf.Abs(now.z - own.z) < 1e-6f;
            if (!same && scaleLines < MaxScaleLines && (!notedSightScale.TryGetValue(sight, out Vector3 noted) || (noted - now).sqrMagnitude > 1e-8f))
            {
                if (notedSightScale.Count > 500) notedSightScale.Clear();
                notedSightScale[sight] = now;
                if (++scaleLines == MaxScaleLines)
                    Plugin.Log.LogInfo("[ScopeLens][red dot] red dot sight size lines: " + MaxScaleLines + " written, no more this session");
                else if (!known)
                {
                    if ((now - Vector3.one).sqrMagnitude > 1e-8f)
                        Plugin.Log.LogInfo($"[ScopeLens][red dot] glass '{glass.name}' on '{ScopeName(glass)}': its red dot sight is scaled {Show(now)} " +
                            "and its size when the game made it is not known (made before this mod started): the effects follow the glass as it is");
                }
                else
                    Plugin.Log.LogInfo($"[ScopeLens][red dot] glass '{glass.name}' on '{ScopeName(glass)}': its red dot sight is scaled {Show(now)} by another mod " +
                        $"(the game made it {Show(own)}; e.g. Red Dot Tweaker's Dot Scale): the effects use the glass at its own size, the dot stays as that mod sets it");
            }
            if (!known || same) return false;
            if (Mathf.Abs(now.x) < 1e-6f || Mathf.Abs(now.y) < 1e-6f || Mathf.Abs(now.z) < 1e-6f) return false;
            back = new Vector3(own.x / now.x, own.y / now.y, own.z / now.z);
            Matrix4x4 w = t.localToWorldMatrix;
            fix = w * Matrix4x4.Scale(back) * w.inverse;
            return true;
        }

        private static string Show(Vector3 s) =>
            Mathf.Abs(s.x - s.y) < 1e-4f && Mathf.Abs(s.x - s.z) < 1e-4f ? s.x.ToString("0.###") + "x" : s.ToString("0.###");

        private static Matrix4x4 GlassMatrix(Renderer glass) =>
            GlassResize(glass, out Matrix4x4 fix, out _) ? fix * glass.localToWorldMatrix : glass.localToWorldMatrix;

        private static void DrawGlass(CommandBuffer command, Renderer glass, Material mat, int pass)
        {
            if (GlassResize(glass, out Matrix4x4 fix, out _))
            {
                MeshFilter filter = glass.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    command.DrawMesh(filter.sharedMesh, fix * glass.localToWorldMatrix, mat, 0, pass);
                    return;
                }
            }
            command.DrawRenderer(glass, mat, 0, pass);
        }

        private static Bounds GlassBounds(Renderer glass)
        {
            Bounds box = glass.bounds;
            if (!GlassResize(glass, out Matrix4x4 fix, out _)) return box;
            Vector3 min = box.min, max = box.max;
            Bounds result = new Bounds(fix.MultiplyPoint3x4(min), Vector3.zero);
            for (int c = 1; c < 8; c++)
                result.Encapsulate(fix.MultiplyPoint3x4(new Vector3((c & 1) != 0 ? max.x : min.x, (c & 2) != 0 ? max.y : min.y, (c & 4) != 0 ? max.z : min.z)));
            return result;
        }

        private static Vector3 GlassLossyScale(Renderer glass)
        {
            Vector3 lossy = glass.transform.lossyScale;
            return GlassResize(glass, out _, out Vector3 back) ? Vector3.Scale(lossy, back) : lossy;
        }
    }
}
