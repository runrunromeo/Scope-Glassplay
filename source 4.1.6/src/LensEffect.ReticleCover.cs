using System;
using System.Collections.Generic;
using System.Linq;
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

        private static readonly Dictionary<Renderer, BodyPart[]> ownHousings = new Dictionary<Renderer, BodyPart[]>();
        private static readonly BodyPart[] noHousing = new BodyPart[0];

        private static BodyPart[] OwnHousing(Renderer glass)
        {
            if (ownHousings.TryGetValue(glass, out BodyPart[] known)) return known;
            if (ownHousings.Count > 100) ownHousings.Clear();
            LoadKnownDots();

            if (housingNone.TryGetValue(glass, out int then) && then == knownDots.Count) return noHousing;
            if (!HousingChecked(glass, out bool sure))
            {
                if (housingNone.Count > 100) housingNone.Clear();
                if (sure) housingNone[glass] = knownDots.Count;
                return noHousing;
            }
            known = Body(glass).Where(p => p.Part != null && p.Part.shadowCastingMode != ShadowCastingMode.ShadowsOnly).ToArray();
            ownHousings[glass] = known;
            return known;
        }

        private static readonly Dictionary<Renderer, int> housingNone = new Dictionary<Renderer, int>();

        private static readonly HashSet<string> checkedHousings = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "linza/rmr|linza",
            "linza_mode_001/mode_001/scope_eotech_Skeet|linza_mode_001",
            "linza_mode_001/mode_001/scope_eotech_Skeet_working|linza_mode_001",
        };

        private static bool HousingChecked(Renderer glass, out bool sure)
        {
            string key = ScopeKey(glass);
            sure = !key.EndsWith("|?", StringComparison.Ordinal);
            if (knownDots.ContainsKey(key) || checkedHousings.Contains(key)) return true;
            ScopePrefabCache sight = glass.GetComponentInParent<ScopePrefabCache>(true);
            if (sight == null) return false;
            foreach (CollimatorSight other in sight.GetComponentsInChildren<CollimatorSight>(true))
            {
                Renderer pane = other.CollimatorMeshRenderer != null ? other.CollimatorMeshRenderer : other.GetComponent<Renderer>();
                if (pane == null || pane == glass || !knownDots.ContainsKey(ScopeKey(pane))) continue;
                if (other.GetComponentInParent<ScopePrefabCache>(true) == sight) return true;
            }
            return false;
        }

        private static bool FindReticleCover(Renderer glass, Camera camera)
        {
            reticleCover.Clear();
            Bounds box = glass.bounds;
            Vector3 at = box.center, half = box.extents;
            float grow = Mathf.Max(half.x, Mathf.Max(half.y, half.z));
            Vector3 eye = camera.transform.position;
            AddReticleCover(OwnHousing(glass), eye, at, grow);
            AddReticleCover(GunCoverFor(glass).Parts, eye, at, grow);
            if (!armsFailed && ArmsNow())
                foreach (SkinnedMeshRenderer r in armRenderers)
                {
                    if (r == null || !r.enabled || r.sharedMesh == null || !r.gameObject.activeInHierarchy) continue;
                    for (int s = 0; s < r.sharedMesh.subMeshCount; s++) reticleCover.Add(new KeyValuePair<Renderer, int>(r, s));
                }
            return reticleCover.Count > 0;
        }

        private static void AddReticleCover(BodyPart[] parts, Vector3 eye, Vector3 at, float grow)
        {
            foreach (BodyPart piece in parts)
            {
                Renderer part = piece.Part;
                if (part == null || !part.enabled || !BetweenEyeAndGlass(part.bounds, eye, at, grow) || !part.gameObject.activeInHierarchy) continue;
                foreach (int s in piece.SubMeshes) reticleCover.Add(new KeyValuePair<Renderer, int>(part, s));
            }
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
