using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static class LensHook
    {
        internal static readonly AccessTools.FieldRef<SSAAPropagator, Renderer> Lens =
            AccessTools.FieldRefAccess<SSAAPropagator, Renderer>("_opticLensRenderer");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, RenderTexture[]> HdrTargets =
            AccessTools.FieldRefAccess<SSAAPropagator, RenderTexture[]>("_resampledColorTargetHDR");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, RenderTexture> Depth =
            AccessTools.FieldRefAccess<SSAAPropagator, RenderTexture>("_resampledDepthTarget");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, Camera> Camera =
            AccessTools.FieldRefAccess<SSAAPropagator, Camera>("_camera");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, Material> NativeMaterial =
            AccessTools.FieldRefAccess<SSAAPropagator, Material>("_opticLensMaterial");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, CommandBuffer> OwnBuffer =
            AccessTools.FieldRefAccess<SSAAPropagator, CommandBuffer>("_cmdBuf");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, Renderer> Collimator =
            AccessTools.FieldRefAccess<SSAAPropagator, Renderer>("_collimatorRenderer");
        internal static readonly AccessTools.FieldRef<SSAAPropagator, Material> CollimatorMaterial =
            AccessTools.FieldRefAccess<SSAAPropagator, Material>("_collimatorMaterial");

        internal static readonly AccessTools.FieldRef<EFT.CameraControl.OpticRetrice, Material> RetriceMaterial =
            AccessTools.FieldRefAccess<EFT.CameraControl.OpticRetrice, Material>("_material");
        internal static readonly AccessTools.FieldRef<EFT.CameraControl.OpticRetrice, SkinnedMeshRenderer> RetriceRenderer =
            AccessTools.FieldRefAccess<EFT.CameraControl.OpticRetrice, SkinnedMeshRenderer>("_renderer");
        internal static readonly AccessTools.FieldRef<EFT.CameraControl.OpticRetrice, float> RetriceScale =
            AccessTools.FieldRefAccess<EFT.CameraControl.OpticRetrice, float>("_scale");
        internal static readonly AccessTools.FieldRef<EFT.CameraControl.OpticRetrice, bool> RetriceCanUpdate =
            AccessTools.FieldRefAccess<EFT.CameraControl.OpticRetrice, bool>("_canUpdate");
        internal static readonly AccessTools.FieldRef<EFT.CameraControl.OpticRetrice, Camera> RetriceCamera =
            AccessTools.FieldRefAccess<EFT.CameraControl.OpticRetrice, Camera>("_camera");

        private static readonly FieldInfo LensMaterialField = AccessTools.Field(typeof(SSAAPropagator), "_opticLensMaterial");
        private static readonly FieldInfo CollimatorMaterialField = AccessTools.Field(typeof(SSAAPropagator), "_collimatorMaterial");
        private static readonly FieldInfo CollimatorField = AccessTools.Field(typeof(SSAAPropagator), "_collimatorRenderer");
        private static bool reticleHooked;
        private static readonly FieldInfo NightVisionField = AccessTools.Field(typeof(SSAAPropagator), "_nightVisionMaterial");
        private static int matched, collimatorMatched, stepEndMatched;

        private static bool ftoLensDraw;
        internal static bool FtoLensDraw => ftoLensDraw;

        private static bool reClassicLensDraw;
        internal static bool ReClassicLensDraw => reClassicLensDraw;
        internal static bool LensHooked => matched == 1;
        internal static bool CollimatorHooked => collimatorMatched == 1;
        internal static bool StepEndHooked => stepEndMatched == 1;

        internal static void Install(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(SSAAPropagator), "FillCommandBuffer",
                new[] { typeof(CommandBuffer), typeof(RenderTargetIdentifier), typeof(RenderTargetIdentifier) });
            if (target == null || LensMaterialField == null)
                throw new MissingMemberException("SSAAPropagator.FillCommandBuffer or _opticLensMaterial changed.");
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(LensHook), nameof(Transpiler)) { priority = Priority.Last });

            if (matched != 1)
                Plugin.Log.LogError($"[ScopeLens] optic lens draw matched {matched} times (expected 1): no scope effects" +
                                    (collimatorMatched == 1 ? "; red dot effects still on" : ""));
            if (collimatorMatched != 1)
                Plugin.Log.LogWarning($"[ScopeLens] red dot glass draw matched {collimatorMatched} times (expected 1): no red dot effects");
            if (!reticleHooked)
                Plugin.Log.LogWarning("[ScopeLens] the place before the red dot glass draw was not found: the reticle shows through a rear sight, as the game draws it");
            if (stepEndMatched != 1)
                Plugin.Log.LogWarning($"[ScopeLens] end of the optic step matched {stepEndMatched} times (expected 1): no effects on red dots the game does not mark");
        }

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var draw = AccessTools.Method(typeof(CommandBuffer), nameof(CommandBuffer.DrawRenderer), new[] { typeof(Renderer), typeof(Material) });
            var hook = AccessTools.Method(typeof(LensHook), nameof(AfterNativeLens));
            var collimatorHook = AccessTools.Method(typeof(LensHook), nameof(AfterCollimator));
            var stepEndHook = AccessTools.Method(typeof(LensHook), nameof(AfterOpticStep));
            int found = -1, collimatorFound = -1, stepEnd = -1;
            matched = 0;
            collimatorMatched = 0;
            stepEndMatched = 0;
            ftoLensDraw = false;
            reClassicLensDraw = false;
            for (int i = 1; i < code.Count; i++)
            {
                if (IsFtoLensDraw(code[i]))
                {
                    int arg = i - 1;
                    while (arg >= 3 && IsHookCall(code, arg - 2)) arg -= 3;
                    if (code[arg].LoadsField(LensMaterialField)) { found = i; matched++; ftoLensDraw = true; continue; }
                }
                if (i >= 2 && IsReClassicLensDraw(code[i]) && code[i - 1].opcode == OpCodes.Ldarg_0 && code[i - 2].LoadsField(LensMaterialField))
                {
                    found = i; matched++; reClassicLensDraw = true; continue;
                }
                if ((code[i].opcode != OpCodes.Callvirt && code[i].opcode != OpCodes.Call) || !Equals(code[i].operand, draw)) continue;
                if (code[i - 1].LoadsField(LensMaterialField)) { found = i; matched++; }
                else if (CollimatorMaterialField != null && code[i - 1].LoadsField(CollimatorMaterialField)) { collimatorFound = i; collimatorMatched++; }
            }
            bool lensOk = matched == 1;
            if (!lensOk) found = -1;
            CodeInstruction lensCall = lensOk ? code[found] : null;

            for (int i = found + 1; i + 1 < code.Count && NightVisionField != null; i++)
            {
                if (code[i].opcode != OpCodes.Ldarg_0 || !code[i + 1].LoadsField(NightVisionField)) continue;
                int start = i, length;

                while (code[start].labels.Count == 0 && (length = OtherHookLength(code, start)) > 0) start -= length;
                if (code[start].labels.Count == 0) continue;
                if (stepEndMatched == 0) stepEnd = start;
                stepEndMatched++;
            }
            if (stepEndMatched != 1) stepEnd = -1;
            if (stepEnd >= 0)
            {
                var first = new CodeInstruction(OpCodes.Ldarg_0);
                first.labels.AddRange(code[stepEnd].labels);
                code[stepEnd].labels.Clear();
                code.InsertRange(stepEnd, new[] { first, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, stepEndHook) });
            }

            int reticleLoads = collimatorFound - 5;
            reticleHooked = collimatorMatched == 1 && reticleLoads >= 0 && code[reticleLoads].IsLdloc() && code[reticleLoads + 1].opcode == OpCodes.Ldarg_0 &&
                code[reticleLoads + 2].LoadsField(CollimatorField) && code[reticleLoads + 3].opcode == OpCodes.Ldarg_0;
            CodeInstruction reticleFirst = reticleHooked ? code[reticleLoads] : null;

            var inserts = new List<KeyValuePair<int, MethodInfo>>();
            if (lensOk) inserts.Add(new KeyValuePair<int, MethodInfo>(found, hook));
            if (collimatorMatched == 1) inserts.Add(new KeyValuePair<int, MethodInfo>(collimatorFound, collimatorHook));
            foreach (var insert in inserts.OrderByDescending(p => p.Key))
                code.InsertRange(insert.Key + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Call, insert.Value),
                });
            int reticleAt = reticleFirst != null ? code.IndexOf(reticleFirst) : -1;
            if (reticleAt >= 0)
            {
                var before = new CodeInstruction(OpCodes.Ldarg_0);
                before.labels.AddRange(reticleFirst.labels);
                reticleFirst.labels.Clear();
                code.InsertRange(reticleAt, new[] { before, new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(LensHook), nameof(BeforeCollimator))) });
            }

            if (lensOk && ftoLensDraw)
            {
                int at = code.IndexOf(lensCall);
                if (at > 0)
                    code.InsertRange(at, new[]
                    {
                        new CodeInstruction(OpCodes.Ldarg_0),
                        new CodeInstruction(OpCodes.Ldarg_1),
                        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(LensHook), nameof(BeforeFtoLens))),
                    });
            }
            return code;
        }

        public static void BeforeFtoLens(SSAAPropagator instance, CommandBuffer external)
        {
            if (instance == null || !Plugin.On || LensEffect.Disabled) return;
            if (PiPDisablerCompat.OwnsView(instance)) return;
            LensEffect.BeforeFtoLens(instance, external ?? OwnBuffer(instance));
        }

        private static bool IsFtoLensDraw(CodeInstruction c)
        {
            if (c.opcode != OpCodes.Call || !(c.operand is MethodInfo method) || method.Name != "DrawLens" || !method.IsStatic) return false;
            if (method.DeclaringType == null || method.DeclaringType.FullName != "FuckTheseOptics.OpticLock.OpticLockHooks") return false;
            ParameterInfo[] p = method.GetParameters();
            return p.Length == 3 && p[0].ParameterType == typeof(CommandBuffer) && p[1].ParameterType == typeof(Renderer) &&
                p[2].ParameterType == typeof(Material);
        }

        private static bool IsReClassicLensDraw(CodeInstruction c)
        {
            if (c.opcode != OpCodes.Call || !(c.operand is MethodInfo method) || method.Name != "DrawLensAndGlass" || !method.IsStatic) return false;
            if (method.ReturnType != typeof(void)) return false;
            ParameterInfo[] p = method.GetParameters();
            return p.Length == 4 && p[0].ParameterType == typeof(CommandBuffer) && p[1].ParameterType == typeof(Renderer) &&
                p[2].ParameterType == typeof(Material) && p[3].ParameterType == typeof(SSAAPropagator);
        }

        private static bool IsHookCall(List<CodeInstruction> code, int k)
        {
            if (k < 0 || k + 2 >= code.Count) return false;
            if (code[k].opcode != OpCodes.Ldarg_0 || code[k + 1].opcode != OpCodes.Ldarg_1 || code[k + 2].opcode != OpCodes.Call) return false;
            if (code[k + 1].labels.Count > 0 || code[k + 2].labels.Count > 0) return false;
            if (!(code[k + 2].operand is MethodInfo method) || !method.IsStatic || method.ReturnType != typeof(void)) return false;
            ParameterInfo[] p = method.GetParameters();
            return p.Length == 2 && p[0].ParameterType == typeof(SSAAPropagator) && p[1].ParameterType == typeof(CommandBuffer);
        }

        private static int OtherHookLength(List<CodeInstruction> code, int at)
        {
            int call = at - 1;
            if (call < 1 || code[call].opcode != OpCodes.Call || code[call].labels.Count > 0) return 0;
            if (!(code[call].operand is MethodInfo method) || !method.IsStatic || method.ReturnType != typeof(void)) return 0;
            ParameterInfo[] p = method.GetParameters();
            if (p.Length < 1 || p.Length > 4 || p[0].ParameterType != typeof(SSAAPropagator) || call - p.Length < 0) return 0;
            int first = call - p.Length;
            if (code[first].opcode != OpCodes.Ldarg_0) return 0;
            for (int k = first + 1; k < call; k++)
                if (!IsArgLoad(code[k].opcode) || code[k].labels.Count > 0) return 0;
            return p.Length + 1;
        }

        private static bool IsArgLoad(OpCode op) =>
            op == OpCodes.Ldarg_0 || op == OpCodes.Ldarg_1 || op == OpCodes.Ldarg_2 || op == OpCodes.Ldarg_3 ||
            op == OpCodes.Ldarg_S || op == OpCodes.Ldarg;

        public static void AfterOpticStep(SSAAPropagator instance, CommandBuffer external)
        {
            if (instance != null && Plugin.On && !LensEffect.Disabled && PiPDisablerCompat.OwnsView(instance))
            {
                PiPDisablerCompat.Record(instance, external ?? OwnBuffer(instance));
                return;
            }
            if (instance == null || !Plugin.On || !Settings.RedDotEnabled.Value || LensEffect.Disabled ||
                LensEffect.RedDotDisabled || LensEffect.UnmarkedRedDotDisabled) return;
            try { AfterOpticStepDots(instance, external); }
            finally
            {
                try { LensEffect.RecordOtherSights(instance, external ?? OwnBuffer(instance)); }
                catch (Exception error) { LensEffect.FailOtherSights(error); }
            }
        }

        private static void AfterOpticStepDots(SSAAPropagator instance, CommandBuffer external)
        {
            Renderer held = Collimator(instance);
            if (held != null && (!LensEffect.IsStaleGlass(held) || LensEffect.DotDrawnThisFrame))
            {
                if (Lens(instance) != null && !LensEffect.RedDotDisabled && LensEffect.AimingThroughDot(instance))
                {
                    try { LensEffect.RecordCollimator(instance, external ?? OwnBuffer(instance)); }
                    catch (Exception error) { LensEffect.FailRedDot(error); }
                }
                return;
            }
            if (Lens(instance) != null)
            {
                LensEffect.RecordBesideScope(instance, external ?? OwnBuffer(instance));
                return;
            }
            try
            {
                LensEffect.RecordUnmarkedCollimator(instance, external ?? OwnBuffer(instance));
            }
            catch (Exception error)
            {
                LensEffect.FailUnmarkedRedDot(error);
            }
        }

        public static void BeforeCollimator(SSAAPropagator instance, CommandBuffer external)
        {
            if (instance == null || PiPDisablerCompat.OwnsView(instance)) return;
            LensEffect.BeforeCollimator(instance, external ?? OwnBuffer(instance));
        }

        public static void AfterCollimator(SSAAPropagator instance, CommandBuffer external)
        {
            if (instance != null && PiPDisablerCompat.OwnsView(instance)) return;
            if (instance == null || !Plugin.On || !Settings.RedDotEnabled.Value || LensEffect.Disabled || LensEffect.RedDotDisabled) return;
            try
            {
                LensEffect.RecordCollimator(instance, external ?? OwnBuffer(instance));
            }
            catch (Exception error)
            {
                LensEffect.FailRedDot(error);
            }
        }

        public static void AfterNativeLens(SSAAPropagator instance, CommandBuffer external)
        {
            if (instance != null && PiPDisablerCompat.OwnsView(instance)) return;
            if (instance != null && Lens(instance) != null) LensEffect.MarkFirstAim(Plugin.On && !LensEffect.Disabled);
            if (instance == null || !Plugin.On || LensEffect.Disabled) return;

            try
            {
                if (Collimator(instance) != null && Settings.RedDotEnabled.Value && !LensEffect.RedDotDisabled &&
                    LensEffect.AimingThroughDot(instance))
                {
                    return;
                }
            }
            catch (Exception) { }

            if (FtoCompat.Locked(Lens(instance)) && (FtoCompat.Broken || !FtoCompat.EffectsWhileLocked))
            {
                return;
            }
            try
            {
                LensEffect.Record(instance, external ?? OwnBuffer(instance));
            }
            catch (Exception error)
            {
                LensEffect.Fail(error);
            }
        }
    }
}
