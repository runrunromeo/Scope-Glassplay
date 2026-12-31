using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RenderStackStructure.Core;
using RenderStackStructure.ImageEffects.CrosshairEffectStructure;
using RenderStackStructure.ScopeMaskRenderingStructure;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using GameEffects = Il2CppSystems.Effects.Effects;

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

            const string sparksLost = "Bullet Spark Light works less well";
            bool awake = Try(new EffectsAwakePatch(), "the impact effects (Effects.Awake)", "sparks count fully");
            bool starts = Try(new HitStartPatch(), "a hit starting (Effects.Effect.Emit)", sparksLost);
            starts &= Try(new HitPatch(), "a hit (EffectsCommutator.PlayHitEffect)", sparksLost);
            starts &= Try(new GrenadePatch(), "a named effect (Effects.EmitGrenade)", sparksLost);
            starts &= Try(new ShotPatch(), "a shot (MuzzleManager.Shot)", sparksLost);
            bool light = Try(new HitLightPatch(), "a hit's light (LightPool.Add)", sparksLost);
            LensEffect.Sparks.Installed500(awake, starts, light);
        }

        private static bool Try(ModulePatch patch, string what, string lost)
        {
            try
            {
                patch.Enable();
                hooked.Add(what);
                return true;
            }
            catch (Exception error)
            {
                Plugin.Log.LogError("[ScopeLens] " + patch.GetType().Name + " not hooked, " + lost + ": " + error.Message);
                return false;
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

        private sealed class EffectsAwakePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameEffects), "Awake");

            [PatchPostfix, HarmonyPriority(Priority.Last)]
            private static void Postfix(GameEffects __instance) => LensEffect.Sparks.AfterAwake(__instance);
        }

        private sealed class HitStartPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameEffects.Effect), "Emit");

            [PatchPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix() => LensEffect.Sparks.Poke();
        }

        private sealed class HitPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Il2CppSystems.Effects.EffectsCommutator), "PlayHitEffect");

            [PatchPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix() => LensEffect.Sparks.Poke();
        }

        private sealed class GrenadePatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameEffects), "EmitGrenade");

            [PatchPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix() => LensEffect.Sparks.Poke();
        }

        private sealed class ShotPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(MuzzleManager), "Shot");

            [PatchPrefix, HarmonyPriority(Priority.First)]
            private static void Prefix(MuzzleManager __instance)
            {
                LensEffect.Sparks.Poke();
                LensEffect.MuzzleGlow.NoteShot(__instance);
            }
        }

        private sealed class HitLightPatch : ModulePatch
        {
            protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Il2CppSystems.Effects.LightPool), "Add");

            [PatchPostfix]
            private static void Postfix(Vector3 position, float range, float time) => LensEffect.Sparks.AfterLightPoolAdd(position, range, time);
        }
    }
}
