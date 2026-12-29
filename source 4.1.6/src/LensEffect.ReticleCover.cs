using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private static readonly List<KeyValuePair<Renderer, int>> reticleCover = new List<KeyValuePair<Renderer, int>>();
        private static Material reticleCoverMaterial;
        private static bool reticleCoverFailed;

        private static bool ReticleCoverOn => Plugin.On && !Disabled && !reticleCoverFailed && Settings.ReticleCover.Value;

        private static bool FindReticleCover(Renderer glass, Camera camera)
        {
            reticleCover.Clear();
            Bounds box = glass.bounds;
            Vector3 at = box.center, half = box.extents;
            float grow = Mathf.Max(half.x, Mathf.Max(half.y, half.z));
            Vector3 eye = camera.transform.position;
            foreach (BodyPart piece in GunCoverFor(glass).Parts)
            {
                Renderer part = piece.Part;
                if (part == null || !part.enabled || !BetweenEyeAndGlass(part.bounds, eye, at, grow) || !part.gameObject.activeInHierarchy) continue;
                foreach (int s in piece.SubMeshes) reticleCover.Add(new KeyValuePair<Renderer, int>(part, s));
            }
            if (!armsFailed && ArmsNow())
                foreach (SkinnedMeshRenderer r in armRenderers)
                {
                    if (r == null || !r.enabled || r.sharedMesh == null || !r.gameObject.activeInHierarchy) continue;
                    for (int s = 0; s < r.sharedMesh.subMeshCount; s++) reticleCover.Add(new KeyValuePair<Renderer, int>(r, s));
                }
            return reticleCover.Count > 0;
        }

        private static bool ReticleCoverReady()
        {
            if (reticleCoverMaterial != null) return true;
            Shader plain = Shader.Find("Hidden/Internal-Colored");
            if (plain == null) return false;
            reticleCoverMaterial = new Material(plain) { hideFlags = HideFlags.HideAndDontSave };
            reticleCoverMaterial.SetInt("_SrcBlend", (int)BlendMode.Zero);
            reticleCoverMaterial.SetInt("_DstBlend", (int)BlendMode.One);
            reticleCoverMaterial.SetInt("_ZWrite", 1);
            reticleCoverMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            reticleCoverMaterial.SetInt("_Cull", (int)CullMode.Off);
            return true;
        }

        private static void DrawReticleCover(CommandBuffer command)
        {
            foreach (KeyValuePair<Renderer, int> piece in reticleCover) command.DrawRenderer(piece.Key, reticleCoverMaterial, piece.Value, 0);
        }

        private static void FailReticleCover(Exception error)
        {
            reticleCoverFailed = true;
            Plugin.Log.LogWarning($"[ScopeLens][red dot] the reticle can not be hidden behind what stands in front of the glass ({error.GetType().Name}: {error.Message}); " +
                "it is drawn as the game does");
        }

        internal static void BeforeCollimator(SSAAPropagator ssaa, CommandBuffer buffer)
        {
            if (!ReticleCoverOn || buffer == null) return;
            try
            {
                Renderer glass = LensHook.Collimator(ssaa);
                Camera camera = LensHook.Camera(ssaa);
                if (glass == null || camera == null || !FindReticleCover(glass, camera) || !ReticleCoverReady()) return;
                Matrix4x4 view = camera.worldToCameraMatrix;
                buffer.SetViewProjectionMatrices(view, camera.nonJitteredProjectionMatrix);
                try { DrawReticleCover(buffer); }
                finally { buffer.SetViewProjectionMatrices(view, camera.projectionMatrix); }
            }
            catch (Exception error)
            {
                FailReticleCover(error);
            }
        }
    }
}
