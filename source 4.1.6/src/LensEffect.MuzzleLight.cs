using System;
using System.Collections.Generic;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        internal static class MuzzleGlow
        {
            private const float Window = 2f;
            private const int MaxMuzzles = 32;
            private struct Muzzle { public MuzzleManager Manager; public float Shot; public Light[] Particle; }
            private static readonly List<Muzzle> muzzles = new List<Muzzle>();
            private static readonly List<Light> dimmed = new List<Light>();
            private static readonly List<float> saved = new List<float>();
            private static Camera dimCamera;

            internal static void NoteShot(MuzzleManager __instance)
            {
                try
                {
                    if (__instance == null) return;
                    float now = Time.time;
                    for (int i = 0; i < muzzles.Count; i++)
                    {
                        if (!ReferenceEquals(muzzles[i].Manager, __instance)) continue;
                        Muzzle known = muzzles[i];
                        known.Shot = now;
                        muzzles[i] = known;
                        return;
                    }
                    if (muzzles.Count >= MaxMuzzles) muzzles.RemoveAt(0);

                    var particle = new List<Light>();
                    Transform weapon = __instance.Hierarchy != null ? __instance.Hierarchy : __instance.transform;
                    foreach (MuzzleParticleLight light in weapon.GetComponentsInChildren<MuzzleParticleLight>(true))
                        if (light != null && light._light != null) particle.Add(light._light);
                    muzzles.Add(new Muzzle { Manager = __instance, Shot = now, Particle = particle.ToArray() });
                }
                catch (Exception error) { Sparks.Fail(error); }
            }

            internal static void Dim(Camera camera, float lever)
            {
                Restore();
                if (muzzles.Count == 0) return;
                float now = Time.time;
                for (int i = muzzles.Count - 1; i >= 0; i--)
                {
                    Muzzle m = muzzles[i];
                    if (m.Manager == null || now - m.Shot > Window || now < m.Shot) { muzzles.RemoveAt(i); continue; }
                    MuzzleLight main = m.Manager.Light;
                    if (main != null && main.Lights != null)
                        foreach (Light light in main.Lights) DimOne(light, lever);
                    if (m.Particle != null)
                        foreach (Light light in m.Particle) DimOne(light, lever);
                }
                if (dimmed.Count == 0) return;
                dimCamera = camera;
            }

            private static void DimOne(Light light, float lever)
            {
                if (light == null || !light.enabled || !light.gameObject.activeInHierarchy) return;
                float intensity = light.intensity;
                if (!(intensity > 0f)) return;
                dimmed.Add(light);
                saved.Add(intensity);
                light.intensity = intensity * lever;
            }

            internal static void Restore()
            {
                for (int i = dimmed.Count - 1; i >= 0; i--)
                    if (dimmed[i] != null) dimmed[i].intensity = saved[i];
                dimmed.Clear();
                saved.Clear();
                dimCamera = null;
            }

            internal static void AfterRender(Camera camera)
            {
                if (dimCamera != null && camera == dimCamera) Restore();
            }

            internal static void Clear()
            {
                Restore();
                muzzles.Clear();
            }
        }
    }
}
