using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using HarmonyLib;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private static class LineSparks
        {
            private sealed class Line
            {
                internal SimpleSparksRenderer Source;
                internal Renderer Shown;
                internal Material Cover;
                internal int Last;
                internal float Until;
            }

            private const float Bright = 3000f, Wider = 2.5f, LongestLife = 10f;
            private static readonly List<Line> lines = new List<Line>();
            private static readonly int TintId = Shader.PropertyToID("_TintColor"), SizeId = Shader.PropertyToID("_Size"),
                TimeId = Shader.PropertyToID("_MainTime"), LastTimeId = Shader.PropertyToID("_LastMainTime");
            private static bool failed;

            private static AccessTools.FieldRef<SimpleSparksRenderer, int> next;
            private static AccessTools.FieldRef<SimpleSparksRenderer, Vector4[]> born;
            private static int Next(SimpleSparksRenderer s) => next(s);

            internal static void Scan(Transform root)
            {
                if (failed) return;
                try
                {
                    if (next == null)
                    {
                        next = AccessTools.FieldRefAccess<SimpleSparksRenderer, int>("_lastPos");
                        born = AccessTools.FieldRefAccess<SimpleSparksRenderer, Vector4[]>("_tangents");
                    }
                    foreach (SimpleSparksRenderer s in root.GetComponentsInChildren<SimpleSparksRenderer>(true))
                    {
                        if (s == null || Has(s)) continue;
                        Renderer shown = s.GetComponent<Renderer>();
                        Material own = shown != null ? shown.sharedMaterial : null;
                        if (own == null || !own.HasProperty(TintId))
                        {
                            Plugin.Log.LogInfo($"[ScopeLens][sparks] line sparks '{s.name}' ({(own == null ? "no material" : own.shader.name)}): not known, not followed");
                            continue;
                        }
                        var cover = new Material(own) { name = "Scope Lens Line Spark Cover", hideFlags = HideFlags.HideAndDontSave };
                        cover.SetColor(TintId, new Color(Bright, Bright, Bright, 1f));
                        if (cover.HasProperty(SizeId)) cover.SetFloat(SizeId, Wider * own.GetFloat(SizeId));
                        lines.Add(new Line { Source = s, Shown = shown, Cover = cover, Last = Next(s) });
                        Plugin.Log.LogInfo($"[ScopeLens][sparks] the game's flying line sparks '{s.name}' ('{own.shader.name}', up to {s.Count}) follow Bullet Spark Light too");
                    }
                }
                catch (Exception error) { Fail(error); }
            }

            private static bool Has(SimpleSparksRenderer s)
            {
                foreach (Line line in lines) if (line.Source == s) return true;
                return false;
            }

            internal static void Clear()
            {
                foreach (Line line in lines) if (line.Cover != null) Object.Destroy(line.Cover);
                lines.Clear();
            }

            internal static int Alive()
            {
                if (failed || lines.Count == 0) return 0;
                try
                {
                    float now = Time.time;
                    int alive = 0;
                    for (int i = lines.Count - 1; i >= 0; i--)
                    {
                        Line line = lines[i];
                        if (line.Source == null || line.Shown == null)
                        {
                            if (line.Cover != null) Object.Destroy(line.Cover);
                            lines.RemoveAt(i);
                            continue;
                        }
                        int at = Next(line.Source);
                        if (at != line.Last) NoteNew(line, at, now);
                        if (now < line.Until && line.Shown.enabled) alive++;
                    }
                    return alive;
                }
                catch (Exception error) { Fail(error); return 0; }
            }

            private static void NoteNew(Line line, int at, float now)
            {
                Vector4[] data = born(line.Source);
                int count = Mathf.Max(line.Source.Count, 1), corners = 2 * (line.Source.Segments + 1);
                if (data != null)
                    for (int s = line.Last, k = 0; s != at && k < count; k++)
                    {
                        int v = s * corners;
                        if (v < data.Length)
                        {
                            Vector4 one = data[v];
                            line.Until = Mathf.Max(line.Until, Mathf.Min(one.x + one.y, now + LongestLife));
                        }
                        if (++s >= count) s = 0;
                    }
                line.Last = at;
            }

            internal static void Draw(CommandBuffer command)
            {
                if (failed) return;
                try
                {
                    float now = Time.time;
                    foreach (Line line in lines)
                    {
                        if (now >= line.Until || line.Source == null || line.Shown == null || !line.Shown.enabled) continue;

                        line.Cover.SetFloat(TimeId, now);
                        line.Cover.SetFloat(LastTimeId, now - Time.deltaTime);
                        command.DrawRenderer(line.Shown, line.Cover, 0, 0);
                    }
                }
                catch (Exception error) { Fail(error); }
            }

            private static void Fail(Exception error)
            {
                if (failed) return;
                failed = true;
                Plugin.Log.LogWarning($"[ScopeLens][sparks] the game's flying line sparks are not followed this session ({error.GetType().Name}: {error.Message}); the rest carries on");
            }
        }
    }
}
