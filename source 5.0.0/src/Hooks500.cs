using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ScopeMaskRenderingStructure;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static class Hooks500
    {
        private static readonly List<string> hooked = new List<string>();
        internal static string Summary => hooked.Count == 0 ? "NO hooks (no effects)" : "hooked " + string.Join(", ", hooked);

        internal static void Install()
        {
            Try(new LensPatch(), "after the scope lens draw (ScopeOverlayRenderer.RecordLens)", "no scope effects");
            Try(new RedDotPatch(), "after the red dot draw (CrosshairEffect.DrawCollimatorCrosshair)", "no red dot effects");
            Try(new ReticleTolerancePatch(), "the sight's reticle tolerance", "the reticle shows through a rear sight, as the game draws it");
            Try(new ReticleCoverPatch(), "before it (what hides the reticle)", "the reticle shows through a rear sight, as the game draws it");
        }

        private static void Try(ModulePatch patch, string what, string lost)
        {
            try
            {
                patch.Enable();
                hooked.Add(what);
            }
            catch (Exception error)
            {
                Plugin.Log.LogError("[ScopeLens] " + patch.GetType().Name + " not hooked, " + lost + ": " + error.Message);
            }
        }

        private sealed class LensPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ScopeOverlayRenderer), nameof(ScopeOverlayRenderer.RecordLens));

            [PatchPostfix]
            private static void Postfix(ScopeOverlayRenderer __instance) => LensEffect.AfterLens500(__instance);
        }

        private sealed class RedDotPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(CrosshairEffect), nameof(CrosshairEffect.DrawCollimatorCrosshair),
                    new[] { typeof(ImageEffectContext), typeof(Mesh), typeof(Renderer), typeof(Material) });

            [PatchPostfix]
            private static void Postfix(CrosshairEffect __instance, ImageEffectContext context, Mesh mesh, Renderer renderer, Material material) =>
                LensEffect.AfterRedDot500(context, renderer, material, __instance, mesh);
        }

        private sealed class ReticleTolerancePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(CrosshairEffect), nameof(CrosshairEffect.DrawCollimatorCrosshair),
                    new[] { typeof(ImageEffectContext), typeof(Mesh), typeof(Renderer), typeof(Material) });

            [PatchPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix(CrosshairEffect __instance) => LensEffect.NoteReticleTolerance(__instance._propertyBlock);
        }

        private sealed class ReticleCoverPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() =>
                AccessTools.Method(typeof(CrosshairEffect), nameof(CrosshairEffect.DrawCollimatorCrosshair),
                    new[] { typeof(ImageEffectContext), typeof(Mesh), typeof(Renderer), typeof(Material) });

            [PatchPrefix, HarmonyPriority(Priority.Last)]
            private static void Prefix(CrosshairEffect __instance, ImageEffectContext context, Renderer renderer) =>
                LensEffect.BeforeRedDot500(context, renderer, __instance._propertyBlock);
        }
    }
}
