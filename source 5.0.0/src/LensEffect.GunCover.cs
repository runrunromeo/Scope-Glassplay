using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private sealed class GunCover
        {
            public Transform Gun;
            public BodyPart[] Parts;
            public int Objects;
            public bool Changed;
            public float FoundAt;
        }

        private const float GunCoverAgain = 5f;
        private static readonly Dictionary<Renderer, GunCover> gunCovers = new Dictionary<Renderer, GunCover>();
        private static bool gunCoverFailed;
        internal static int GunCoverLooks;

        private static void DrawGunParts(CommandBuffer command, Renderer glass, Camera camera, float wide)
        {
            if (gunCoverFailed) return;
            try
            {
                BodyPart[] parts = GunCoverFor(glass).Parts;
                if (parts.Length == 0) return;
                Vector3 eye = camera.transform.position, at = GlassMatrix(glass).MultiplyPoint3x4(dotCenter);
                float grow = HalfSide(glass) * 1.5f * Mathf.Max(wide, 1f);
                foreach (BodyPart piece in parts)
                {
                    Renderer part = piece.Part;
                    if (part == null || !part.enabled || !BetweenEyeAndGlass(part.bounds, eye, at, grow) || !part.gameObject.activeInHierarchy) continue;
                    foreach (int s in piece.SubMeshes) command.DrawRenderer(part, material, s, BodyDepthPass);
                }
            }
            catch (Exception error)
            {
                gunCoverFailed = true;
                Plugin.Log.LogWarning($"[ScopeLens][red dot] the gun's other parts could not be put in front of the red dot effects ({error.GetType().Name}: {error.Message}); " +
                    "the effects show over them again");
            }
        }

        private static GunCover GunCoverFor(Renderer glass)
        {
            float now = Time.unscaledTime;
            if (gunCovers.TryGetValue(glass, out GunCover known))
            {
                bool there = known.Gun != null && glass.transform.IsChildOf(known.Gun);
                if (there)
                {
                    int objects = known.Gun.hierarchyCount;
                    if (objects != known.Objects) { known.Objects = objects; known.Changed = true; }
                }
                if ((there && !known.Changed) || now - known.FoundAt < GunCoverAgain) return known;
            }
            if (gunCovers.Count > 100) gunCovers.Clear();
            GunCoverLooks++;
            WeaponPrefab weapon = glass.GetComponentInParent<WeaponPrefab>();
            Transform gun = weapon != null ? weapon.transform : null;
            var found = new GunCover { Gun = gun, Parts = new BodyPart[0], FoundAt = now, Objects = gun != null ? gun.hierarchyCount : 0 };
            if (gun != null)
            {
                Transform own = BodyRoot(glass, false);
                found.Parts = SolidParts(gun, glass, own, out _, out _).Where(p => p.Part.shadowCastingMode != ShadowCastingMode.ShadowsOnly).ToArray();
            }
            gunCovers[glass] = found;
            if (known == null || known.Parts.Length != found.Parts.Length)
                NoteOnce($"[ScopeLens] {found.Parts.Length} other solid parts of '{(gun != null ? gun.name : "no gun found")}' hide the effects of '{glass.name}' on '{ScopeName(glass)}' where they are in front of it");
            return found;
        }

        private static bool BetweenEyeAndGlass(Bounds box, Vector3 eye, Vector3 at, float grow)
        {
            Vector3 c = box.m_Center, e = box.m_Extents;
            float from = 0f, to = 1f;
            return Slab(eye.x, at.x - eye.x, c.x, e.x + grow, ref from, ref to) && Slab(eye.y, at.y - eye.y, c.y, e.y + grow, ref from, ref to) &&
                Slab(eye.z, at.z - eye.z, c.z, e.z + grow, ref from, ref to);
        }

        private static bool Slab(float start, float way, float centre, float half, ref float from, ref float to)
        {
            float low = centre - half - start, high = centre + half - start;
            if (way < 1e-6f && way > -1e-6f) return low <= 0f && high >= 0f;
            float a = low / way, b = high / way;
            if (a > b) { float keep = a; a = b; b = keep; }
            if (a > from) from = a;
            if (b < to) to = b;
            return from <= to;
        }
    }
}
