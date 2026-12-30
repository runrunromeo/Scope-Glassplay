using System;
using System.Collections.Generic;
using System.Reflection;
using EFT.CameraControl;
using HarmonyLib;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static class ReClassicCompat
    {
        private const string ScopesType = "mizmii.ReClassic.Patches.Scopes";
        private const string ReClassicGuid = "com.mizmii.reclassic";
        private static bool installed, gaveUp;
        private static float firstTry = -1f, nextTry;
        private static readonly Dictionary<List<KeyValuePair<Renderer, int>>, List<KeyValuePair<Renderer, int>>> filtered =
            new Dictionary<List<KeyValuePair<Renderer, int>>, List<KeyValuePair<Renderer, int>>>();
        private static readonly HashSet<string> noted = new HashSet<string>();

        private static bool FixOn => Plugin.On;

        internal static void TryInstall(Harmony harmony)
        {
            if (installed || gaveUp) return;
            float now = Time.realtimeSinceStartup;
            if (firstTry < 0f) firstTry = now;
            if (now < nextTry) return;
            nextTry = now + 1f;
            Type scopes = null;
            try
            {
                if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(ReClassicGuid, out BepInEx.PluginInfo info))
                {
                    gaveUp = true;
                    return;
                }
                if (info.Instance != null) scopes = info.Instance.GetType().Assembly.GetType(ScopesType, false);
            }
            catch (Exception error)
            {
                gaveUp = true;
                Plugin.Log.LogWarning("[ScopeLens][Re-Classic] could not look it up: " + error.Message);
                return;
            }
            if (scopes == null)
            {
                if (now - firstTry > 60f)
                {
                    gaveUp = true;
                    Plugin.Log.LogInfo("[ScopeLens][Re-Classic] installed, but its scope glass list was not found: its glass shine is left as it is");
                }
                return;
            }
            installed = true;
            try
            {
                MethodInfo sightGlass = AccessTools.Method(scopes, "SightGlass");
                if (sightGlass == null || sightGlass.ReturnType != typeof(List<KeyValuePair<Renderer, int>>) || sightGlass.GetParameters().Length != 1)
                {
                    Plugin.Log.LogWarning("[ScopeLens][Re-Classic] its scope glass list changed: its glass shine is left as it is");
                    return;
                }
                harmony.Patch(sightGlass, postfix: new HarmonyMethod(typeof(ReClassicCompat), nameof(AfterSightGlass)));
                Plugin.Log.LogInfo("[ScopeLens][Re-Classic] found: its Alpha Scope Glass shine skips the red dot / 1x glass of sights that carry one (seen only through the magnifier)");
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning("[ScopeLens][Re-Classic] glass list not hooked: " + error.Message);
            }
        }

        private static void AfterSightGlass(object[] __args, ref List<KeyValuePair<Renderer, int>> __result)
        {
            try
            {
                if (__result == null || __result.Count == 0 || !FixOn) return;
                if (filtered.TryGetValue(__result, out List<KeyValuePair<Renderer, int>> known)) { __result = known; return; }
                var sight = __args != null && __args.Length > 0 ? __args[0] as OpticSight : null;
                Renderer lens = sight != null ? sight.LensRenderer : null;
                if (lens == null) return;

                Transform root = sight.transform;
                while (root.parent != null && !root.parent.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase)) root = root.parent;
                var dots = new List<Vector3>();
                foreach (CollimatorSight dot in root.GetComponentsInChildren<CollimatorSight>(true))
                {
                    Renderer glass = dot.CollimatorMeshRenderer != null ? dot.CollimatorMeshRenderer : dot.GetComponent<Renderer>();
                    if (glass != null) dots.Add(Centre(glass, -1));
                }
                List<KeyValuePair<Renderer, int>> result = __result;
                if (dots.Count > 0)
                {
                    Vector3 lensAt = Centre(lens, -1);
                    var kept = new List<KeyValuePair<Renderer, int>>(__result.Count);
                    var dropped = new List<string>();
                    foreach (KeyValuePair<Renderer, int> pair in __result)
                    {
                        if (pair.Key == null) { kept.Add(pair); continue; }
                        Vector3 at = Centre(pair.Key, pair.Value);
                        float toLens = Vector3.Distance(at, lensAt), toDot = float.MaxValue;
                        foreach (Vector3 d in dots) toDot = Mathf.Min(toDot, Vector3.Distance(at, d));
                        if (toDot < toLens) dropped.Add(pair.Key.name + "#" + pair.Value + " (" + (toDot * 1000f).ToString("0") + " mm from a red dot glass, " + (toLens * 1000f).ToString("0") + " mm from the lens)");
                        else kept.Add(pair);
                    }
                    if (dropped.Count > 0)
                    {
                        result = kept;
                        string key = root.name + "|" + lens.name;
                        if (noted.Add(key))
                            Plugin.Log.LogInfo($"[ScopeLens][Re-Classic] '{root.name.Replace("(Clone)", "")}' through '{lens.name}': its glass shine leaves out " +
                                               $"{dropped.Count} red dot / 1x glass layer(s): {string.Join(", ", dropped.ToArray())}");
                    }
                }
                if (filtered.Count > 200) filtered.Clear();
                filtered[__result] = result;
                __result = result;
            }
            catch (Exception)
            {
            }
        }

        private static Vector3 Centre(Renderer renderer, int subMesh)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh != null)
            {
                Bounds b = subMesh >= 0 && subMesh < mesh.subMeshCount ? mesh.GetSubMesh(subMesh).bounds : mesh.bounds;
                return renderer.transform.TransformPoint(b.center);
            }
            return renderer.bounds.center;
        }
    }
}
