using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private const int SparkPass = 42;
        private static readonly int SparkInfoId = Shader.PropertyToID("_SgSparkInfo"), SparkMapId = Shader.PropertyToID("_SgSparkMap"),
            SparkSizeId = Shader.PropertyToID("_SgSparkSize"), FarCId = Shader.PropertyToID("_SgFarC");
        private static RenderTexture sparkScope;
        private static Mesh sparkMeshScope, sparkMeshScreen;
        private static int sparkScopeFrame = -100, sparkScopeCount, sparkScopeAlive;
        private static float sparkScopeNearest;
        private static bool farTempC;

        internal static class Sparks
        {
            private const int MaxSpots = 2048;

            private const float HiddenMargin = 0.3f;
            private static bool hooked, failed;
            private static Transform root;
            private static int rootChildren = -1;
            private static float nextScan;
            private static readonly List<ParticleSystem> systems = new List<ParticleSystem>();
            private static readonly List<ParticleSystemRenderer> renderers = new List<ParticleSystemRenderer>();
            private static readonly HashSet<int> known = new HashSet<int>();

            private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ParticleSystem.Particle> particles;
            private static readonly List<Vector3> verts = new List<Vector3>();
            private static readonly List<Vector4> shapes = new List<Vector4>();
            private static readonly List<Vector4> depths = new List<Vector4>();
            private static readonly List<int> tris = new List<int>();

            private static readonly List<bool> sprite = new List<bool>();
            private static readonly List<float> lightReach = new List<float>();
            private static readonly List<bool> lightBySize = new List<bool>();

            private static readonly string[] NotDebrisWords = { "Smoke", "Steam", "Mist", "Fog", "Distort", "Heat", "Shockwave", "Explosion", "Muzzle", "Blood", "Ripple" };
            private static readonly string[] NotDebrisShaders = { "HFX", "Particles/Standard" }, SmokeShaders = { "Smoke", "Distort" };

            private static bool IsDebris(Material m)
            {
                if (m == null) return false;
                foreach (string word in NotDebrisWords) if (Has(m.name, word)) return false;
                string shader = m.shader != null ? m.shader.name : "";
                foreach (string word in NotDebrisShaders) if (Has(shader, word)) return false;

                if (Has(m.name, "Dust")) return true;
                foreach (string word in SmokeShaders) if (Has(shader, word)) return false;
                return true;
            }

            private static readonly List<string> kind = new List<string>();
            private static string KindOf(Material m) => m == null ? "no material" : m.name.Replace(" (Instance)", "");

            private static readonly List<bool> watch = new List<bool>();
            private static Matrix4x4 lookView, lookBack, lookProj;

            private static readonly string[] GlowWords = { "Spark", "Flash", "Tracer", "Glow", "Fire", "Flam", "Burn", "Flare", "Ember" };
            private static readonly string[] DullWords = { "Smoke", "Dust", "Puff", "Blood", "Steam", "Fog", "Mist", "Water", "Mud", "Dirt" };

            private const int PokeFrames = 1, SweepFrames = 30, SweepAtLeast = 16;
            private static readonly List<int> active = new List<int>();
            private static readonly List<bool> isActive = new List<bool>();
            private static bool pokeHooked, lookAll = true, lostSome;
            private static int pokedFrame = -100, lastLookFrame = -100, sweepAt;
            private static Matrix4x4 lookVp;
            private static float lookPy, lookAspect, lookMargin;

            internal static bool Hooked => hooked;

            internal static void Installed500(bool awake, bool starts, bool light)
            {
                hooked = awake;
                pokeHooked = starts;
                hitLightHooked = light;
                Plugin.Log.LogInfo("[ScopeLens][sparks] " + (awake
                    ? "watching the game's impact effects (Effects.Awake): Bullet Spark Light follows their spark and flash particles; " +
                      (starts ? "all looked at only after a hit or a shot starts" : "all looked at every aimed frame (spark start hooks not found)") +
                      (light ? "; the light each hit switches on (LightPool.Add) is followed too" : "; the light each hit switches on is NOT followed")
                    : "the game's impact effects (Effects.Awake) not hooked: Bullet Spark Light does nothing"));
            }

            internal static void Poke()
            {
                pokedFrame = Time.frameCount;
            }

            private struct HitLight { public Vector3 Position; public float Range, Start, Life; }
            private const int MaxHitLights = 64;
            private static readonly List<HitLight> hitLights = new List<HitLight>();
            private static bool hitLightHooked;

            internal static void AfterLightPoolAdd(Vector3 position, float range, float time)
            {
                if (!(range > 0f) || !(time > 0f)) return;
                if (hitLights.Count >= MaxHitLights) hitLights.RemoveAt(0);
                hitLights.Add(new HitLight { Position = position, Range = range, Start = Time.time, Life = time });
            }

            internal static void AfterAwake(Il2CppSystems.Effects.Effects __instance)
            {
                try
                {
                    if (__instance == null || __instance.name.IndexOf("HFX", StringComparison.Ordinal) >= 0) return;
                    root = __instance.transform;
                    rootChildren = -1;
                    nextScan = 0f;
                    systems.Clear();
                    renderers.Clear();
                    known.Clear();
                    LineSparks.Clear();
                    active.Clear();
                    isActive.Clear();
                    sprite.Clear();
                    lightReach.Clear();
                    lightBySize.Clear();
                    kind.Clear();
                    watch.Clear();
                    hitLights.Clear();
                    lookAll = true;
                    sweepAt = 0;

                    taken = HasHollywoodFx() ? root.GetComponentsInChildren<ParticleSystem>(true) : null;
                    scanPending = true;
                }
                catch (Exception error) { Fail(error); }
            }

            private static bool scanPending;
            private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<ParticleSystem> taken;

            private static bool HasHollywoodFx()
            {
                try { return BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey("com.janky.hollywoodfx"); }
                catch (Exception) { return false; }
            }

            private static IEnumerable<ParticleSystem> SystemsNow()
            {
                if (taken != null)
                {
                    Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<ParticleSystem> first = taken;
                    taken = null;
                    foreach (ParticleSystem ps in first) yield return ps;
                }
                foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true)) yield return ps;
            }

            internal static void PrepareWhenLoaded()
            {
                if (!scanPending || !Wanted()) return;
                try
                {
                    if (!Comfort.Common.Singleton<EFT.AbstractGame>.Instantiated || !Comfort.Common.Singleton<EFT.GameWorld>.Instantiated) return;
                    if (Comfort.Common.Singleton<EFT.AbstractGame>.Instance.Status != EFT.GameStatus.Started ||
                        Comfort.Common.Singleton<EFT.GameWorld>.Instance.MainPlayer == null) return;
                    Camera camera = Camera.main;
                    if (camera == null || root == null) return;
                    scanPending = false;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    Scan();
                    double scanMs = clock.Elapsed.TotalMilliseconds;
                    Vector3 at = camera.transform.position + 2f * camera.transform.forward;
                    hitLights.Add(new HitLight { Position = at, Range = 0.5f, Start = Time.time, Life = 1f });
                    lookAll = true;
                    Mesh mesh = NewSparkMesh("warm-up");
                    Build(camera, mesh, 1080f, out _, out _);
                    hitLights.Clear();
                    EmitSpot(at, at + 0.1f * camera.transform.right, 0.1f, 0.05f, 1f, false);
                    if (systems.Count > 0 && systems[0] != null && renderers[0] != null)
                    {
                        ParticleSystem ps = systems[0];
                        if (particles == null) particles = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ParticleSystem.Particle>(256);
                        ps.GetParticles(particles, 1);
                        ParticleSystem.MainModule main = ps.main;
                        float _ = MaxAbs(ps.transform.TransformPoint(particles[0].m_Position)) + MaxAbs(ps.transform.TransformVector(ps.transform.lossyScale)) +
                            (main.simulationSpace == ParticleSystemSimulationSpace.Local ? 1f : 0f) + (main.scalingMode == ParticleSystemScalingMode.Hierarchy ? 1f : 0f) +
                            renderers[0].velocityScale + renderers[0].lengthScale + (float)renderers[0].renderMode;
                    }
                    verts.Clear(); shapes.Clear(); depths.Clear(); tris.Clear();
                    Object.Destroy(mesh);
                    lookAll = true;
                    Plugin.Log.LogInfo($"[ScopeLens][sparks] ready: {systems.Count} spark / flash systems of the impact effects looked over in {scanMs:0} ms, " +
                        $"the rest made ready in {clock.Elapsed.TotalMilliseconds - scanMs:0} ms");
                }
                catch (Exception error) { scanPending = false; Fail(error); }
            }

            internal static bool Wanted() =>
                hooked && !failed && Settings.SparkLight != null && Settings.SparkLight.Value < 0.999f && Plugin.On;

            internal static float Slider => Settings.SparkLight != null ? Mathf.Clamp01(Settings.SparkLight.Value) : 1f;
            internal static float LeverPower =>
                1f + 3f * Mathf.Clamp01(Mathf.Max(Settings.DustSmallLightBoost.Value, Mathf.Max(Settings.RimArcSmallLightBoost.Value, Settings.GhostSmallLightBoost.Value)));
            internal static float Lever => Mathf.Pow(Slider, LeverPower);
            internal static float Margin => Settings.SparkMargin != null ? Mathf.Max(Settings.SparkMargin.Value, 0f) : 0f;

            internal static void Fail(Exception error)
            {
                if (failed) return;
                failed = true;
                Plugin.Log.LogWarning($"[ScopeLens][sparks] Bullet Spark Light turned off for this session ({error.GetType().Name}: {error.Message}); the other effects carry on");
            }

            internal static bool IsGlow(Material m)
            {
                if (m == null) return false;
                string shader = m.shader != null ? m.shader.name : "", name = m.name;

                if (Has(shader, "Lighted") || Has(shader, "Standard Surface")) return false;

                if (Has(shader, "Additive") && !Has(shader, "Lit")) return true;
                bool additive = m.HasProperty("_DstBlend") && Mathf.Approximately(m.GetFloat("_DstBlend"), 1f);
                foreach (string word in DullWords) if (Has(name, word)) return additive;
                foreach (string word in GlowWords) if (Has(name, word)) return true;
                bool emission = m.IsKeywordEnabled("_EMISSION");
                if (m.HasProperty("_DstBlend")) return additive || emission;
                if (shader == "Standard") return emission;
                return emission || Has(shader, "Add") || Has(shader, "Glow") || Has(shader, "Emissi");
            }

            private static bool Has(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

            private static void Scan()
            {
                if (root == null) return;
                int children = root.childCount;
                if (children == rootChildren || Time.unscaledTime < nextScan) return;
                rootChildren = children;
                nextScan = Time.unscaledTime + 2f;
                LineSparks.Scan(root);
                foreach (ParticleSystem ps in SystemsNow())
                {
                    if (ps == null || !known.Add(ps.GetInstanceID())) continue;
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    Material m = r != null ? r.sharedMaterial : null;
                    bool glow = r != null && IsGlow(m);

                    float reach = 0f;
                    bool bySize = false;
                    if ((glow || reach > 0f) && r != null)
                    {
                        systems.Add(ps); renderers.Add(r); isActive.Add(false);
                        sprite.Add(glow); lightReach.Add(reach); lightBySize.Add(bySize); kind.Add(KindOf(m)); watch.Add(false);
                        lookAll = true;
                    }
                }
            }

            internal static int Build(Camera camera, Mesh mesh, float pixelHeight, out float nearest, out int alive)
            {
                nearest = 0f;
                alive = 0;
                verts.Clear(); shapes.Clear(); depths.Clear(); tris.Clear();
                try
                {
                    Scan();
                    if ((systems.Count > 0 || hitLights.Count > 0) && camera != null)
                        Collect(camera, pixelHeight, ref nearest, ref alive);
                }
                catch (Exception error)
                {
                    Fail(error);
                    verts.Clear(); shapes.Clear(); depths.Clear(); tris.Clear();
                }
                mesh.Clear();
                if (verts.Count == 0) return 0;

                mesh.SetVertices(verts.ToArray());
                mesh.SetUVs(0, shapes.ToArray());
                mesh.SetUVs(1, depths.ToArray());
                mesh.SetTriangles(tris.ToArray(), 0, false);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
                return verts.Count / 4;
            }

            private static void Collect(Camera camera, float pixelHeight, ref float nearest, ref int alive)
            {
                Matrix4x4 projection = camera.nonJitteredProjectionMatrix;
                lookView = camera.worldToCameraMatrix;
                lookVp = projection * lookView;
                lookBack = projection.inverse;
                lookProj = projection;
                lookPy = Mathf.Abs(projection.m11);
                lookAspect = Mathf.Max(camera.aspect, 0.01f);
                lookMargin = Margin / Mathf.Max(pixelHeight, 1f);
                int frame = Time.frameCount;

                bool all = lookAll || !pokeHooked || frame - pokedFrame <= PokeFrames || frame - lastLookFrame > 1;
                lastLookFrame = frame;
                lookAll = false;
                if (all)
                {
                    active.Clear();
                    for (int s = 0; s < systems.Count; s++)
                    {
                        bool on = Look(s, ref nearest, ref alive);
                        isActive[s] = on;
                        if (on) active.Add(s);
                    }
                }
                else
                {
                    for (int k = active.Count - 1; k >= 0; k--)
                    {
                        int s = active[k];
                        if (Look(s, ref nearest, ref alive)) continue;
                        isActive[s] = false;
                        active[k] = active[active.Count - 1];
                        active.RemoveAt(active.Count - 1);
                    }

                    int total = systems.Count, step = Mathf.Min(total, Mathf.Max(SweepAtLeast, (total + SweepFrames - 1) / SweepFrames));
                    for (int j = 0; j < step; j++)
                    {
                        if (sweepAt >= total) sweepAt = 0;
                        int s = sweepAt++;
                        if (isActive[s] || !Look(s, ref nearest, ref alive)) continue;
                        isActive[s] = true;
                        active.Add(s);
                    }
                }
                if (lostSome) Compact();

                float now = Time.time;
                for (int k = hitLights.Count - 1; k >= 0; k--)
                {
                    HitLight light = hitLights[k];
                    float age = now - light.Start;
                    if (age > light.Life || now < light.Start - 1f) { hitLights.RemoveAt(k); continue; }
                    AddLight(light.Position, light.Range * Mathf.Clamp01(1f - age / light.Life), true);
                }
            }

            private static void Compact()
            {
                lostSome = false;
                for (int s = systems.Count - 1; s >= 0; s--)
                    if (systems[s] == null || renderers[s] == null)
                    {
                        systems.RemoveAt(s); renderers.RemoveAt(s); isActive.RemoveAt(s);
                        sprite.RemoveAt(s); lightReach.RemoveAt(s); lightBySize.RemoveAt(s); kind.RemoveAt(s); watch.RemoveAt(s);
                    }
                active.Clear();
                for (int s = 0; s < isActive.Count; s++) if (isActive[s]) active.Add(s);
                sweepAt = 0;
            }

            private static bool Look(int s, ref float nearest, ref int alive)
            {
                ParticleSystem ps = systems[s];
                ParticleSystemRenderer r = renderers[s];
                if (ps == null || r == null) { lostSome = true; return false; }
                if (!ps.IsAlive(false)) return false;
                int count = ps.particleCount;
                if (count == 0) return true;

                ParticleSystemRenderMode mode = r.renderMode;
                bool drawn = sprite[s] && r.enabled && mode != ParticleSystemRenderMode.None;
                float lightBase = lightReach[s];
                bool lightSize = lightBySize[s];
                if (!drawn && lightBase <= 0f) return true;
                {
                    if (particles == null || particles.Length < count)
                        particles = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ParticleSystem.Particle>(Mathf.NextPowerOfTwo(Mathf.Max(count, 256)));
                    int n = ps.GetParticles(particles, count);
                    alive += n;
                    if (verts.Count >= 4 * MaxSpots) return true;
                    ParticleSystem.MainModule main = ps.main;
                    ParticleSystemSimulationSpace space = main.simulationSpace;
                    Transform frame = space == ParticleSystemSimulationSpace.Local ? ps.transform
                        : space == ParticleSystemSimulationSpace.Custom ? main.customSimulationSpace : null;
                    bool stretch = drawn && mode == ParticleSystemRenderMode.Stretch;
                    float velocityScale = stretch ? r.velocityScale : 0f, lengthScale = stretch ? Mathf.Max(r.lengthScale, 0f) : 0f;

                    float reachPerSize = 0.7072f;
                    if (mode == ParticleSystemRenderMode.Mesh && r.mesh != null)
                    {
                        Bounds bounds = r.mesh.bounds;
                        reachPerSize = Mathf.Max(bounds.center.magnitude + bounds.extents.magnitude, 0.5f);
                    }
                    else if (stretch) reachPerSize = 0.5f;

                    float scale = main.scalingMode == ParticleSystemScalingMode.Hierarchy ? MaxAbs(ps.transform.lossyScale)
                        : main.scalingMode == ParticleSystemScalingMode.Local ? MaxAbs(ps.transform.localScale) : 1f;
                    for (int i = 0; i < n && verts.Count < 4 * MaxSpots; i++)
                    {
                        ParticleSystem.Particle one = particles[i];
                        Vector3 position = one.m_Position;
                        Vector3 velocity = stretch ? one.m_Velocity + one.m_AnimatedVelocity : Vector3.zero;
                        if (frame != null)
                        {
                            position = frame.TransformPoint(position);
                            velocity = frame.TransformVector(velocity);
                        }
                        float size = MaxAbs(one.GetCurrentSize3D(ps)) * scale;

                        if (lightBase > 0f) AddLight(position, lightSize ? lightBase * size : lightBase, false);
                        if (!drawn) continue;
                        float reach = size * reachPerSize;

                        float half = 0f, speed = velocity.magnitude;
                        Vector3 along = Vector3.zero;
                        if (stretch && speed > 1e-4f)
                        {
                            along = velocity / speed;
                            half = size * lengthScale + speed * velocityScale;
                        }
                        Vector3 ends0 = position - along * half, ends1 = position + along * half;
                        if (!EmitSpot(ends0, ends1, reach, half, 1f, false)) continue;
                        if (nearest <= 0f || spotZ < nearest) nearest = spotZ;
                    }
                }
                return true;
            }

            private static float spotZ;

            private static bool EmitSpot(Vector3 ends0, Vector3 ends1, float reach, float half, float strength, bool dust)
            {
                if (verts.Count >= 4 * MaxSpots) return false;
                Matrix4x4 vp = lookVp;
                float py = lookPy, aspect = lookAspect, margin = lookMargin;
                if (!Project(vp, ends0, out Vector2 a, out float za) || !Project(vp, ends1, out Vector2 b, out float zb)) return false;
                float z = Mathf.Min(za, zb);

                float own = reach * py / (2f * z);
                float radius = own + margin;
                float full = Mathf.Clamp(own / Mathf.Max(radius, 1e-7f), 0.55f, 0.98f);

                a.x *= aspect;
                b.x *= aspect;
                Vector2 centre = 0.5f * (a + b), axis = b - a;
                float length = axis.magnitude, halfLength = 0.5f * length;
                if (centre.x + halfLength + radius < 0f || centre.x - halfLength - radius > aspect ||
                    centre.y + halfLength + radius < 0f || centre.y - halfLength - radius > 1f) return false;
                Vector2 t = length > 1e-7f ? axis / length : new Vector2(1f, 0f), across = new Vector2(-t.y, t.x);
                float k = halfLength / Mathf.Max(radius, 1e-7f);

                var depth = new Vector4(z, HiddenMargin + reach + half, strength, dust ? 1f : 0f);
                int first = verts.Count;
                for (int c = 0; c < 4; c++)
                {
                    float sx = c == 0 || c == 3 ? -1f : 1f, sy = c < 2 ? -1f : 1f;
                    Vector2 p = centre + t * (sx * (halfLength + radius)) + across * (sy * radius);
                    verts.Add(new Vector3(p.x / aspect * 2f - 1f, p.y * 2f - 1f, 0f));
                    shapes.Add(new Vector4(sx * (k + 1f), sy, k, full));
                    depths.Add(depth);
                }
                tris.Add(first); tris.Add(first + 1); tris.Add(first + 2);
                tris.Add(first); tris.Add(first + 2); tris.Add(first + 3);
                spotZ = z;
                return true;
            }

            private static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z)));

            private static void AddLight(Vector3 world, float range, bool hit, float strength = 1f)
            {
                if (range <= 1e-3f || verts.Count >= 4 * MaxSpots) return;
                Vector3 v = lookView.MultiplyPoint3x4(world);
                float z = -v.z;
                if (z + range <= 0.05f) return;
                float x0 = -1f, x1 = 1f, y0 = -1f, y1 = 1f;
                if (z - range > 0.05f)
                {
                    x0 = y0 = float.MaxValue;
                    x1 = y1 = float.MinValue;
                    for (int c = 0; c < 8; c++)
                    {
                        Vector4 corner = new Vector4(v.x + ((c & 1) == 0 ? -range : range), v.y + ((c & 2) == 0 ? -range : range),
                            v.z + ((c & 4) == 0 ? -range : range), 1f);
                        Vector4 clip = lookProj * corner;
                        if (!(clip.w > 1e-5f)) { x0 = y0 = -1f; x1 = y1 = 1f; break; }
                        float nx = clip.x / clip.w, ny = clip.y / clip.w;
                        x0 = Mathf.Min(x0, nx); x1 = Mathf.Max(x1, nx);
                        y0 = Mathf.Min(y0, ny); y1 = Mathf.Max(y1, ny);
                    }
                    if (x1 < -1f || x0 > 1f || y1 < -1f || y0 > 1f) return;
                    x0 = Mathf.Max(x0, -1f); x1 = Mathf.Min(x1, 1f);
                    y0 = Mathf.Max(y0, -1f); y1 = Mathf.Min(y1, 1f);
                }

                var depth = new Vector4(z, strength, v.x, v.y);
                int first = verts.Count;
                for (int c = 0; c < 4; c++)
                {
                    float x = c == 0 || c == 3 ? x0 : x1, y = c < 2 ? y0 : y1;
                    verts.Add(new Vector3(x, y, 0f));

                    Vector4 p = lookBack * new Vector4(x, y, 0.5f, 1f);
                    float pz = Mathf.Abs(p.w) > 1e-9f ? -p.z / p.w : 0f;
                    shapes.Add(pz > 1e-6f ? new Vector4(p.x / p.w / pz, p.y / p.w / pz, range, -1f) : new Vector4(0f, 0f, range, -1f));
                    depths.Add(depth);
                }
                tris.Add(first); tris.Add(first + 1); tris.Add(first + 2);
                tris.Add(first); tris.Add(first + 2); tris.Add(first + 3);
            }

            private static bool Project(Matrix4x4 vp, Vector3 p, out Vector2 uv, out float eye)
            {
                Vector4 c = vp * new Vector4(p.x, p.y, p.z, 1f);
                eye = c.w;
                uv = default;
                if (!(c.w > 0.05f)) return false;
                uv = new Vector2(c.x / c.w * 0.5f + 0.5f, c.y / c.w * 0.5f + 0.5f);
                return true;
            }
        }

        private static Mesh NewSparkMesh(string view)
        {
            var mesh = new Mesh { name = "Scope Lens Sparks (" + view + ")", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        private static void ClearSparks(CommandBuffer command)
        {
            sparkSpotsNow = 0;
            command.SetGlobalVector(SparkInfoId, Vector4.zero);
        }

        internal static int sparkSpotsNow;

        private static void RecordSparksOnScreen(CommandBuffer command, Camera camera, RenderTexture target, string source)
        {
            if (!Sparks.Wanted()) return;
            if (sparkMeshScreen == null) sparkMeshScreen = NewSparkMesh("screen");
            int n = Sparks.Build(camera, sparkMeshScreen, target.height, out float nearest, out int alive);
            int lines = LineSparks.Alive();
            if (n + lines == 0) return;
            command.GetTemporaryRT(FarCId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            farTempC = true;
            command.SetRenderTarget(new RenderTargetIdentifier(FarCId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetGlobalVector(SparkSizeId, new Vector4(1f / target.width, 1f / target.height, 0f, 0f));
            if (n > 0) command.DrawMesh(sparkMeshScreen, Matrix4x4.identity, material, 0, SparkPass);
            if (lines > 0) LineSparks.Draw(command);
            command.SetGlobalTexture(SparkMapId, new RenderTargetIdentifier(FarCId));
            command.SetGlobalVector(SparkInfoId, new Vector4(1f, Sparks.Lever, 2f, 0f));
            sparkSpotsNow = n + lines;
        }

        private static void RecordScopeSparks(Camera camera, int width, int height)
        {
            sparkScopeCount = 0;
            sparkScopeAlive = 0;
            if (!Sparks.Wanted()) return;
            if (sparkMeshScope == null) sparkMeshScope = NewSparkMesh("scope");
            int n = Sparks.Build(camera, sparkMeshScope, height, out sparkScopeNearest, out sparkScopeAlive);
            int lines = LineSparks.Alive();
            if (n + lines == 0) return;
            if (sparkScope == null || sparkScope.width != width || sparkScope.height != height || !sparkScope.IsCreated())
            {
                if (sparkScope != null) { sparkScope.Release(); Object.Destroy(sparkScope); }

                const RenderTextureFormat maskFormat = RenderTextureFormat.ARGBHalf;
                sparkScope = new RenderTexture(width, height, 0, maskFormat, RenderTextureReadWrite.Linear)
                {
                    name = "Scope Lens Spark Mask",
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                sparkScope.Create();
            }
            farBuffer.SetRenderTarget(sparkScope);
            farBuffer.ClearRenderTarget(false, true, Color.clear);
            farBuffer.SetGlobalVector(SparkSizeId, new Vector4(1f / width, 1f / height, 0f, 0f));
            if (n > 0) farBuffer.DrawMesh(sparkMeshScope, Matrix4x4.identity, material, 0, SparkPass);
            if (lines > 0)
            {
                Matrix4x4 view = camera.worldToCameraMatrix;
                farBuffer.SetViewProjectionMatrices(view, camera.nonJitteredProjectionMatrix);
                LineSparks.Draw(farBuffer);
                farBuffer.SetViewProjectionMatrices(view, camera.projectionMatrix);
            }
            sparkScopeCount = n + lines;
            sparkScopeFrame = Time.frameCount;
        }

        private static void RecordSparksThroughLens(CommandBuffer command, Renderer lens, RenderTexture target, Material game, int last)
        {
            if (!Sparks.Wanted()) return;
            bool fresh = sparkScope != null && sparkScope.IsCreated() && Time.frameCount - sparkScopeFrame <= 1;
            int n = fresh ? sparkScopeCount : 0;
            if (n == 0) return;
            command.GetTemporaryRT(FarCId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            farTempC = true;
            DrawLensWith500(command, lens, game, last, FarCId, sparkScope);
            command.SetGlobalTexture(SparkMapId, new RenderTargetIdentifier(FarCId));
            command.SetGlobalVector(SparkInfoId, new Vector4(1f, Sparks.Lever, 1f, 0f));
            sparkSpotsNow = n;
        }

        private static void RecordSparksFto(CommandBuffer command, Renderer lens, RenderTexture target)
        {
            if (!Sparks.Wanted()) return;
            bool fresh = sparkScope != null && sparkScope.IsCreated() && Time.frameCount - sparkScopeFrame <= 1 &&
                scopeDistance != null && sparkScope.width == scopeDistance.width && sparkScope.height == scopeDistance.height;
            int n = fresh ? sparkScopeCount : 0;
            if (n == 0) return;
            command.GetTemporaryRT(FarCId, target.width, target.height, 0, FilterMode.Point, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear);
            farTempC = true;
            command.SetRenderTarget(new RenderTargetIdentifier(FarCId));
            command.ClearRenderTarget(false, true, Color.clear);
            command.SetGlobalTexture(FtoReticleBaseId, sparkScope);
            command.DrawRenderer(lens, material, 0, FtoReticlePass);
            command.SetGlobalTexture(SparkMapId, new RenderTargetIdentifier(FarCId));
            command.SetGlobalVector(SparkInfoId, new Vector4(1f, Sparks.Lever, 2f, 0f));
            sparkSpotsNow = n;
        }

        private static void ReleaseSparks(CommandBuffer command)
        {
            if (farTempC) command.ReleaseTemporaryRT(FarCId);
            farTempC = false;
            command.SetGlobalVector(SparkInfoId, Vector4.zero);
        }

        private static void ReleaseScopeSparks()
        {
            if (sparkScope != null) { sparkScope.Release(); Object.Destroy(sparkScope); sparkScope = null; }
            if (sparkMeshScope != null) { Object.Destroy(sparkMeshScope); sparkMeshScope = null; }
            if (sparkMeshScreen != null) { Object.Destroy(sparkMeshScreen); sparkMeshScreen = null; }
        }
    }
}
