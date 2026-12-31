
Shader "ScopeLensEffects/LensDistortion"
{
    Properties
    {
        _ScopeLensCopy ("Lens frame copy", 2D) = "black" {}
        _ScopeLensBright ("Bright lights of the lens frame", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }

        CGINCLUDE
        #pragma target 3.0
        #include "UnityCG.cginc"

        sampler2D _ScopeLensCopy;
        sampler2D _ScopeLensBright;
        sampler2D _ScopeLensGhost;
        sampler2D _ScopeLensLight;
        sampler2D _ScopeLensLightSrc;
        sampler2D _ScopeLensArcLight;
        float _ArcSigma;

        sampler2D _ScopeLensBrightPow;
        sampler2D _ScopeLensGhostSrc;
        sampler2D _ScopeLensGhostLift;
        float4 _PowK;
        float4 _PowSelect;
        float _SgPowFromAlpha;
        float4 _Lift;
        sampler2D _ScopeLensCover;
        float4 _BlurSigma;
        float4 _Stick2;
        float4 _LightLevel;
        float _LightWide;
        float4 _ScopeLensCopy_TexelSize;

        UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
        float4 _SgSoftClip;
        float4 _SgSoftJitter;

        float SoftSeen500(float z, float2 c)
        {
            float d = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(c, 0, 0));

            #if UNITY_REVERSED_Z
            return z * 1.004 >= d ? 1.0 : 0.0;
            #else
            return z <= d * 1.004 ? 1.0 : 0.0;
            #endif
        }

        float SoftVisible500(float4 pos)
        {
            if (_SgSoftClip.x < 0.5) return 1.0;
            float2 uv = pos.xy * _ScopeLensCopy_TexelSize.xy + _SgSoftJitter.xy;
            float2 texel = 1.0 / max(_SgSoftClip.yz, 1.0);
            float2 t = uv * _SgSoftClip.yz - 0.5;
            float2 p0 = floor(t);
            float2 f = t - p0;
            float2 c = (p0 + 0.5) * texel;
            float v00 = SoftSeen500(pos.z, c);
            float v10 = SoftSeen500(pos.z, c + float2(texel.x, 0.0));
            float v01 = SoftSeen500(pos.z, c + float2(0.0, texel.y));
            float v11 = SoftSeen500(pos.z, c + texel);
            return lerp(lerp(v00, v10, f.x), lerp(v01, v11, f.x), f.y);
        }

        Texture2D<float4> _SgGameMask;
        float4 _SgGameMaskInfo;

        float GameMaskSeen(float4 pos)
        {
            float m = _SgGameMask.Load(int3(int2(pos.xy), 0)).r;
            float inside = _SgGameMaskInfo.w > 0.5 ? _SgGameMask.Load(int3(int2(_SgGameMaskInfo.yz), 0)).r : 1.0;
            return inside >= 0.5 ? m : 1.0 - m;
        }

        float ScopeSeen500(float4 pos)
        {
            return _SgGameMaskInfo.x > 0.5 ? GameMaskSeen(pos) : SoftVisible500(pos);
        }

        float4x4 NonJitteredProj;

        float4 _LensCenterOS;
        float4 _LensAxisU;
        float4 _LensAxisV;
        float _LensRadiusOS;
        float4 _EyeShift;
        float4 _Look;
        float4 _Shadow;
        float4 _Ghost;
        float4 _Ghost2;
        float4 _Ghost3;
        float4 _Glare;
        float4 _Arc2;
        float4 _Stick;
        float4 _Arc;
        float4 _Dust;
        float4 _DustA[7];
        float4 _DustB[7];

        float4 _Tube;
        float4 _Edge;

        float _LightOff;

        sampler2D _ScopeLensBrightRaw;
        sampler2D _ScopeLensSteadyNow;
        sampler2D _ScopeLensSteadyHeld;
        float4 _Steady;
        float4 _SteadyUv;
        sampler2D _ScopeLensVig;
        sampler2D _VigW;
        sampler2D _VigB;
        float4 _Vig;
        float4 _VigBase[3];

        static float2 gVigMove;

        static float gFollow;
        float4 _Debug;
        float4 _Rim;

        float4 _ArcRim;
        float ArcRim() { return _ArcRim.x > 0.05 ? _ArcRim.x : _Look.w; }

        float4 _ArcShape;

        float4 _ArcFit;
        void ArcRing(float2 p, float gr, float2 gdir, float2x2 toPixel, out float gra, out float2 adir)
        {
            gra = gr;
            adir = gdir;
            if (all(abs(_ArcFit - float4(0, 0, 1, 1)) < 1e-4)) return;
            float lp = sqrt(abs(toPixel[0][0] * toPixel[1][1] - toPixel[0][1] * toPixel[1][0]));
            if (lp < 1e-6) return;
            float2 sp = mul(toPixel, p) / lp;
            float2 qa = (sp - _ArcFit.xy) / max(_ArcFit.zw, 0.2);
            gra = length(qa);
            float2 back = qa * lp;
            float a = toPixel[0][0], b = toPixel[0][1], c = toPixel[1][0], d = toPixel[1][1];
            float dt = a * d - b * c;
            float2 lv = float2(d * back.x - b * back.y, -c * back.x + a * back.y) / (abs(dt) > 1e-12 ? dt : 1e-12);
            float l = length(lv);
            adir = l > 1e-6 ? lv / l : gdir;
        }
        float ArcRimAt(float2 d)
        {
            float r = ArcRim();
            if (_ArcShape.w < 0.5) return r;
            float q = _ArcShape.x * d.x * d.x + _ArcShape.y * d.y * d.y + 2.0 * _ArcShape.z * d.x * d.y;
            return r * rsqrt(clamp(q, 0.4, 2.5));
        }

        float GameShadowSeen(float2 pixel)
        {
            float2 v = tex2Dlod(_ScopeLensVig, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).rg;
            return saturate(v.r / max(v.g, 0.05) * _Vig.x);
        }

        float _ShapeR[128];
        float4 _ShapeInfo;
        float _SgFixedFrame;
        float4 _DotLeak;
        sampler2D _ScopeLensReticle;
        float4 _ReticleInfo;
        sampler2D _ScopeLensReticleMax;

        sampler2D _ScopeLensUnmarked;

        float4 _FtoClip;

        float FtoInside(float2 p, float2x2 toPixel)
        {
            if (_FtoClip.x < 0.5) return 1.0;
            return saturate((_FtoClip.y - length(mul(toPixel, p))) / 1.5);
        }

        float4 _FarFade;
        sampler2D _ScopeLensFar;

        float FarFadeAt(float2 pixel)
        {
            if (_FarFade.x < 0.5) return 1.0;

            float d = abs(tex2Dlod(_ScopeLensFar, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).r);
            if (!(d > 0.0)) return 1.0;
            return 1.0 - saturate((d - _FarFade.y) / max(_FarFade.y, 0.01));
        }

        float4 _SgSkyGhost;
        float SkyGhostWeight(float2 pixel)
        {
            if (_FarFade.x < 0.5) return _SgSkyGhost.z;
            float2 f = tex2Dlod(_ScopeLensFar, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).rg;
            float sky = f.r > 0.0 ? 0.0 : 1.0;
            if (_SgSkyGhost.w > 0.0) sky = max(sky, saturate(f.g) * saturate(_SgSkyGhost.w));
            return lerp(_SgSkyGhost.z, _SgSkyGhost.y, sky);
        }

        float4 _SgSparkInfo;
        sampler2D _SgSparkMap, _SgFarB;
        float4 _SgFarMode;

        sampler2D _SgRaw;
        float4 _SgRawInfo;

        float2 CoverLive(float2 pixel)
        {
            if (_SgSparkInfo.x < 0.5 || _SgSparkInfo.z < 0.5) return float2(0.0, 0.0);
            float2 uv = pixel * _ScopeLensCopy_TexelSize.xy;
            float2 c = tex2Dlod(_SgSparkMap, float4(uv, 0, 0)).rg;
            if (_SgSparkInfo.z < 1.5)
            {
                float2 b = tex2Dlod(_SgFarB, float4(uv, 0, 0)).rg;
                c = float2(b.x > 1e-3 ? c.x / b.x : 0.0, b.y > 1e-3 ? c.y / b.y : 0.0);
            }
            if (_SgSparkInfo.w < 0.5) c.y = 0.0;

            return saturate(c / (_SgFarMode.z > 0.5 && _SgSparkInfo.z < 1.5 ? 48.0 : 64.0));
        }
        float DebrisAt(float2 pixel) { return CoverLive(pixel).y; }

        float EyeMetres(float2 uv)
        {
            float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
            #if UNITY_REVERSED_Z
            if (raw <= 1e-7) return 0.0;
            #else
            if (raw >= 0.9999999) return 0.0;
            #endif
            return LinearEyeDepth(raw);
        }

        sampler2D _ScopeLensShapeLive;

        float FrameSize() { return _ShapeInfo.w > 0.01 ? _ShapeInfo.w : 1.0; }
        float ShapeRadius(float2 p)
        {
            if (_ShapeInfo.x < 0.5) return 1.0;

            float2 d = dot(p, p) > 1e-16 ? p : float2(1.0, 0.0);
            float a = atan2(d.y, d.x) * 0.15915494;
            float t = frac(a + 1.0) * 128.0;
            if (_ShapeInfo.y > 0.5)
                return max(tex2Dlod(_ScopeLensShapeLive, float4((t + 0.5) / 128.0, 0.5, 0, 0)).r * FrameSize(), 1e-3);
            float i0 = floor(t);
            int k0 = (int)i0 & 127;
            int k1 = (k0 + 1) & 127;
            return max(lerp(_ShapeR[k0], _ShapeR[k1], t - i0) * FrameSize(), 1e-3);
        }

        float _WholeR[128];
        float WholeRadius(float2 p)
        {
            float a = atan2(p.y, p.x) * 0.15915494;
            float t = frac(a + 1.0) * 128.0;
            float i0 = floor(t);
            int k0 = (int)i0 & 127;
            int k1 = (k0 + 1) & 127;
            return max(lerp(_WholeR[k0], _WholeR[k1], t - i0), 1e-3);
        }

        sampler2D _ScopeLensShapeCentre;
        float2 ShapeCentre() { return _ShapeInfo.y > 0.5 ? tex2Dlod(_ScopeLensShapeCentre, float4(0.5, 0.5, 0, 0)).xy : 0.0; }
        float2 ToQ(float2 p)
        {
            if (_ShapeInfo.x < 0.5) return p;
            float2 d = p - ShapeCentre();
            return d / ShapeRadius(d);
        }
        float2 ToP(float2 q) { return _ShapeInfo.x < 0.5 ? q : ShapeCentre() + q * ShapeRadius(q); }

        float2 LensToPixel(float2 pixel, float2 here, float2 there, float2x2 toPixel)
        {
            return pixel + mul(toPixel, ToP(there) - ToP(here));
        }
        #define DustGain 1.05
        #define ArcGain 0.68

        struct appdata { float4 vertex : POSITION; };
        struct v2f
        {
            float4 pos : SV_POSITION;
            float2 lens : TEXCOORD0;
        };

        float _LensPull;

        float _DotWide;

        float4 _GlassShift;
        float3 Widened(float3 vtx) { return _LensCenterOS.xyz + (vtx - _LensCenterOS.xyz) * max(_DotWide, 1.0) + (_DotWide > 1.001 ? _GlassShift.xyz : 0.0); }
        v2f vert(appdata v)
        {
            v2f o;
            float3 vtx = Widened(v.vertex.xyz);
            float4 world = mul(unity_ObjectToWorld, float4(vtx, 1.0));
            float4 view = mul(UNITY_MATRIX_V, world);
            view.xyz *= 1.0 - max(_LensPull, 0.0) / max(length(view.xyz), 1e-3);
            o.pos = mul(NonJitteredProj, view);
            float3 d = vtx - _LensCenterOS.xyz;
            o.lens = float2(dot(d, _LensAxisU.xyz), dot(d, _LensAxisV.xyz)) / max(_LensRadiusOS, 1e-6);
            return o;
        }

        float _ReadRim;
        float ReadLimit() { return _ReadRim > 0.05 ? min(_ReadRim, _Look.w) : _Look.w; }

        sampler2D _ScopeLensShapeSeen;
        float SeenShare(float2 q)
        {
            if (_ShapeInfo.z < 0.5) return 1.0;
            float a = atan2(q.y, q.x) * 0.15915494;
            float u = (frac(a + 1.0) * 128.0 + 0.5) / 128.0;
            float seen = tex2Dlod(_ScopeLensShapeSeen, float4(u, 0.5, 0, 0)).r;
            float frame = tex2Dlod(_ScopeLensShapeLive, float4(u, 0.5, 0, 0)).r;
            return saturate(seen / max(frame, 1e-3));
        }
        float ReadLimitAt(float2 q) { return ReadLimit() * SeenShare(q); }
        float2 ClampRadius(float2 p, float limit)
        {
            float l = length(p);
            return l > limit ? p * (limit / l) : p;
        }

        float2 Safe(float2 p)
        {
            return ClampRadius(p, ReadLimitAt(p));
        }

        float _SgLightSrcOn;
        sampler2D _SgLightSrc;
        float4 CopyLod(float4 uvl) { return _SgLightSrcOn > 0.5 ? tex2Dlod(_SgLightSrc, uvl) : tex2Dlod(_ScopeLensCopy, uvl); }

        float4 Fetch(float2 pixel, float2 here, float2 there, float2x2 toPixel)
        {
            float2 px = LensToPixel(pixel, here, there, toPixel);
            float4 v = CopyLod(float4(px * _ScopeLensCopy_TexelSize.xy, 0, 0));
            if (_FtoClip.x > 1.5) v.rgb *= FtoInside(ToP(there), toPixel);
            return v;
        }

        float4 FetchLod(float2 pixel, float2 here, float2 there, float2x2 toPixel, float lod)
        {
            float2 px = LensToPixel(pixel, here, there, toPixel);
            float4 v = CopyLod(float4(px * _ScopeLensCopy_TexelSize.xy, 0, lod));
            if (_FtoClip.x > 1.5) v.rgb *= FtoInside(ToP(there), toPixel);
            return v;
        }

        float3 LitFrom(sampler2D lights, float2 pixel, float2 here, float2 there, float2x2 toPixel, float lod)
        {
            float2 px = LensToPixel(pixel, here, there, toPixel);
            float spread = 0.35 * exp2(lod) * saturate(lod);
            float l = max(lod - 1.0, 0.0);
            float2 t = _ScopeLensCopy_TexelSize.xy;
            float2 a = float2(spread, spread), b = float2(-spread, spread);
            return (tex2Dlod(lights, float4((px + a) * t, 0, l)).rgb
                  + tex2Dlod(lights, float4((px - a) * t, 0, l)).rgb
                  + tex2Dlod(lights, float4((px + b) * t, 0, l)).rgb
                  + tex2Dlod(lights, float4((px - b) * t, 0, l)).rgb) * 0.25;
        }

        float3 Lit(float2 pixel, float2 here, float2 there, float2x2 toPixel, float lod)
        {
            return LitFrom(_ScopeLensBrightRaw, pixel, here, there, toPixel, lod);
        }

        float3 GhostLit(float2 pixel, float2 here, float2 there, float2x2 toPixel, float lod)
        {
            return LitFrom(_ScopeLensGhostSrc, pixel, here, there, toPixel, lod);
        }

        Texture2D<float4> _SgGhostSrcT;
        float SkyArcWeight(float2 px, float lod)
        {
            int m = (int)ceil(max(lod, 0.0));
            float scale = exp2((float)m);
            int2 hi = (int2)max(floor(_ScopeLensCopy_TexelSize.zw / scale), 1.0) - 1;
            float2 t = px / scale - 0.5;
            float2 f = frac(t);
            int2 b = (int2)floor(t);
            float4 g00 = _SgGhostSrcT.Load(int3(clamp(b, int2(0, 0), hi), m));
            float4 g10 = _SgGhostSrcT.Load(int3(clamp(b + int2(1, 0), int2(0, 0), hi), m));
            float4 g01 = _SgGhostSrcT.Load(int3(clamp(b + int2(0, 1), int2(0, 0), hi), m));
            float4 g11 = _SgGhostSrcT.Load(int3(clamp(b + int2(1, 1), int2(0, 0), hi), m));
            float4 g = lerp(lerp(g00, g10, f.x), lerp(g01, g11, f.x), f.y);
            return g.a > 1e-6 ? saturate(dot(g.rgb, float3(0.2126, 0.7152, 0.0722)) / g.a) : _SgSkyGhost.z;
        }

        float Average(float2 pixel, float2 p, float2x2 toPixel, float coarse)
        {
            float lod = max(coarse - 0.5, 0.0);
            float3 mean = 0;
            [unroll] for (int i = 0; i < 13; i++)
            {
                float r = sqrt((i + 0.5) / 13.0) * 0.75;
                float a = i * 2.3999632;
                mean += FetchLod(pixel, p, float2(cos(a), sin(a)) * r, toPixel, lod).rgb;
            }
            return max(dot(mean / 13.0, float3(0.2126, 0.7152, 0.0722)), 0.004);
        }

        float AverageRaw(float2 pixel, float2 p, float2x2 toPixel, float coarse)
        {
            float lod = max(coarse - 0.5, 0.0);
            float3 mean = 0;
            [unroll] for (int i = 0; i < 13; i++)
            {
                float r = sqrt((i + 0.5) / 13.0) * 0.75;
                float a = i * 2.3999632;
                float2 there = float2(cos(a), sin(a)) * r;
                float2 px = LensToPixel(pixel, p, there, toPixel);
                float3 v = tex2Dlod(_SgRaw, float4(px * _ScopeLensCopy_TexelSize.xy, 0, lod)).rgb;
                if (_FtoClip.x > 1.5) v *= FtoInside(ToP(there), toPixel);
                mean += v;
            }
            return max(dot(mean / 13.0, float3(0.2126, 0.7152, 0.0722)), 0.004);
        }

        float2 Hash22(float2 p)
        {
            p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
            return frac(sin(p) * 43758.5453);
        }

        float Smudge(float2 p)
        {
            float2 c = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash22(c).x, b = Hash22(c + float2(1, 0)).x;
            float d = Hash22(c + float2(0, 1)).x, e = Hash22(c + float2(1, 1)).x;
            return lerp(lerp(a, b, f.x), lerp(d, e, f.x), f.y);
        }

        float DustLayer(float2 p, float4 a, float amount, float seed, float pixelSize, float2 shift)
        {
            float irregular = saturate(a.x);
            float extent = max(a.y, 1e-4) * (1.0 + saturate(a.z)) * (1.0 + 0.6 * irregular);
            float grid = min(16.0, 1.0 / extent);
            float2 g = p * grid + seed * 13.7 + shift;
            float2 cell = floor(g);
            float2 f = g - cell;
            float2 salt = float2(seed * 31.1, seed * 17.9);
            float result = 0;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                float2 c = cell + float2(x, y);
                float2 h = Hash22(c + salt);
                float2 k = Hash22(c + salt + 17.3);
                if (k.y < amount)
                {
                    float2 m = Hash22(c + salt + 41.7);
                    float2 n = Hash22(c + salt + 91.3) * 6.2831853;
                    float2 d = (float2(x, y) + h - f) / grid;

                    float sn, cs;
                    sincos(m.x * 6.2831853, sn, cs);
                    d = float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs);
                    d.x *= 1.0 + irregular * 1.5 * m.y;
                    float len = length(d);
                    float2 u = d / max(len, 1e-6);
                    float wobble = (u.x * u.x - u.y * u.y) * cos(n.x) + 2.0 * u.x * u.y * sin(n.x)
                        + 0.6 * ((4.0 * u.x * u.x - 3.0) * u.x * cos(n.y) + (3.0 - 4.0 * u.y * u.y) * u.y * sin(n.y));
                    float radius = a.y * (0.55 + 0.45 * k.x) * (1.0 + irregular * 0.28 * wobble);
                    float soft = clamp(max(a.z, pixelSize / max(radius, 1e-5)), 0.02, 1.0);
                    float alpha = 1.0 - smoothstep(radius * (1.0 - soft), radius * (1.0 + soft), len);
                    result = max(result, alpha * (0.45 + 0.55 * h.y));
                }
            }
            return result * a.w;
        }

        float3 RimArc(float2 pixel, float2 p, float2x2 toPixel, float2 dir, float halfAngle, float reach,
            float lensPixels, bool ghostSide)
        {
            float rim = max(ArcRimAt(dir), 0.1);
            float span = rim / 0.97;
            float spacing = halfAngle / 4.0;
            float floorGap = max(_ArcSigma, 0.02) / 4.4;
            float arcLod = log2(max(2.0 * _ArcSigma * lensPixels, 1.0));
            float3 sum = 0;
            [unroll] for (int k = -4; k <= 4; k++)
            {
                float sn, cs;
                sincos(k * spacing, sn, cs);
                float2 d = float2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
                if (ghostSide) d = -d;
                float t = 1.0 - abs(k) / 4.5;
                float fall = t * t;
                [unroll] for (int j = 0; j < 6; j++)
                {
                    float rho = (0.15 + j * 0.16) * span;
                    float closeness = rho / rim;
                    if (ghostSide) closeness = rho * _Ghost.y / rim;
                    float nearW = saturate(1.0 - (1.0 - saturate(closeness)) / max(reach, 1e-3));
                    float2 px = LensToPixel(pixel, p, d * rho, toPixel);

                    float3 c = tex2Dlod(_ScopeLensArcLight, float4(px * _ScopeLensCopy_TexelSize.xy, 0, 0)).rgb;

                    if (ghostSide && _SgSkyGhost.x > 0.5) c *= SkyArcWeight(px, arcLod);
                    sum += c * (nearW * fall * max(rho * spacing, floorGap) / (0.16 * span));
                }
            }
            return sum * ArcGain;
        }

        float StickMask(float cover, float gr, float width, float reach, float blur, float gain, float rim)
        {
            float Lf = saturate((pow(saturate(cover), 0.25) - 0.2) / 0.8);
            float d = max(rim - 0.5 * width - gr, 0.0);
            float Af = exp(-3.0 * d / max(reach, 1e-3));
            float F = Lf + Af + gain * Lf * Af;
            float aa = fwidth(F) * 0.75 + blur * 0.3 + 1e-4;
            return smoothstep(1.0 - aa, 1.0 + aa, F) * step(gr, rim);
        }

        #define PowerScale 16.0
        float PowLumaK(float3 c, float k)
        {
            if (k < 1.001) return 0;
            return pow(min(max(dot(c, float3(0.2126, 0.7152, 0.0722)), 0.0), 7.0), k) * PowerScale;
        }
        float PowerLuma(float3 c) { return PowLumaK(c, _Dust.z); }

        float SafeTanh(float x) { return 1.0 - 2.0 / (exp(2.0 * min(x, 20.0)) + 1.0); }

        float LinedUpOpen(float r)
        {
            if (_Vig.w < 0.5) return 1.0;
            float f = saturate(r) * 11.0;
            int i = min((int)floor(f), 10);
            float t = f - i;
            float4 lo = _VigBase[i >> 2], hi = _VigBase[(i + 1) >> 2];
            int a = i & 3, b = (i + 1) & 3;
            float va = a == 0 ? lo.x : a == 1 ? lo.y : a == 2 ? lo.z : lo.w;
            float vb = b == 0 ? hi.x : b == 1 ? hi.y : b == 2 ? hi.z : hi.w;
            return lerp(va, vb, t);
        }

        float GameShadowOpen(float2 pixel, float2 p, float2 there, float2x2 toPixel)
        {
            float far = length(there);
            if (far > 1.0) { there /= far; far = 1.0; }
            float2 px = LensToPixel(pixel, p, there, toPixel);
            float2 v = tex2Dlod(_ScopeLensVig, float4(px * _ScopeLensCopy_TexelSize.xy, 0, 0)).rg;
            return saturate(v.r / max(v.g, 0.05) * _Vig.x / max(LinedUpOpen(far), 0.05));
        }

        float2 ShadowSlope(float2 pixel, float2 p, float2x2 toPixel, float h)
        {
            return float2(GameShadowOpen(pixel, p, p + float2(h, 0), toPixel) - GameShadowOpen(pixel, p, p - float2(h, 0), toPixel),
                          GameShadowOpen(pixel, p, p + float2(0, h), toPixel) - GameShadowOpen(pixel, p, p - float2(0, h), toPixel)) / (2.0 * h);
        }

        float2 GameShadowMove(float2 pixel, float2 p, float2x2 toPixel)
        {
            if (_Vig.y <= 0.0 || _Vig.x <= 0.0) return 0;
            float open = GameShadowOpen(pixel, p, p, toPixel);
            float2 grad = ShadowSlope(pixel, p, toPixel, 0.08) + ShadowSlope(pixel, p, toPixel, 0.25) + ShadowSlope(pixel, p, toPixel, 0.6);
            float g = length(grad);
            if (g < 1e-4) return 0;

            float shut = saturate((1.0 - open - 0.1) / 0.9);
            return -grad / g * (_Look.x * _Vig.z * shut * saturate(g / 0.1));
        }

        float2 Bend(float2 p, float2 target)
        {
            float2 d = target - p;
            float room = max(ReadLimitAt(p) - length(p), 0.0);
            return p + d * (room / max(room + length(d), 1e-5));
        }

        float2 RimShift(float2 p)
        {
            float gr = length(p);
            float width = max(_Rim.y, 0.01);
            float u = gr - (_Look.w - width);
            if (u <= 0.0 || _Rim.x <= 0.0) return 0;
            float sk = sqrt(3.0 * _Rim.x);
            float shown = width / sk * atan(sk * u / width);
            return p / max(gr, 1e-5) * (shown - u);
        }

        float2 Warped(float2 p, float tapK, float channel)
        {

            float2 s = _EyeShift.xy * (1.0 - saturate(_Rim.w));
            float rho = max(_EyeShift.z, 0.05);
            float2 dRim = RimShift(p);
            if (_Rim.z > 0.5)
            {
                float2 q0 = (p - s) / rho;
                float e2 = dot(q0, q0);
                dRim *= 1.0 - saturate(e2 * e2) * saturate(_Look.x * 4.0);
            }
            float2 x = p + dRim;
            float2 q = (x - s) / rho;
            float r2 = dot(q, q);
            float w = 1.0 + (_Look.x + tapK * _Look.z) * r2 * r2 + channel * _Look.y * r2 * sqrt(r2);
            float2 eyeMove = Bend(x, s + q * w * rho) - x;

            float2 shadowWant = gVigMove * (1.0 + tapK * _Look.z * 4.0 + channel * _Look.y * 4.0);
            float want = length(shadowWant);
            float2 shadowMove = 0;
            if (want > 1e-6)
            {
                float2 dir = shadowWant / max(want, 1e-6);
                float along = dot(x, dir);
                float limit = ReadLimit();
                float room = max(-along + sqrt(max(along * along - (dot(x, x) - limit * limit), 0.0)), 0.0);
                shadowMove = dir * (want * room / max(want + room, 1e-5));
            }

            float2 read = x + lerp(eyeMove, shadowMove, saturate(gFollow));
            return ClampRadius(read, max(ReadLimitAt(read), length(p)));
        }

        float2 PictureAt(float2 p)
        {
            return Warped(p, 0.0, 0.0);
        }

        float EdgeBlur(float gr)
        {
            return saturate(_Edge.y) * 4.0 * smoothstep(0.5, _Look.w, gr);
        }

        float3 GhostColour(float2 pixel, float2 p, float2x2 toPixel, float coarse)
        {
            float usable = ReadLimit();
            float gr = length(p);
            float2 gdir = gr > 1e-5 ? p / gr : float2(1, 0);
            float3 ghost = 0;
            float blurEdge = EdgeBlur(gr);
            if (_Ghost.x > 0.0)
            {

                float2 pw = PictureAt(p);
                float3 scale = max(_Ghost.y * float3(1.0 + _Ghost.z * 0.6, 1.0 + _Ghost.z, 1.0 - _Ghost.z), 0.05);
                float lod = _Ghost3.w * coarse + blurEdge;
                float2 sr = -pw / scale.r, sg = -pw / scale.g, sb = -pw / scale.b;
                float3 main;
                main.r = GhostLit(pixel, p, Safe(sr), toPixel, lod).r * (1.0 - smoothstep(usable * 0.9, usable, length(sr)));
                main.g = GhostLit(pixel, p, Safe(sg), toPixel, lod).g * (1.0 - smoothstep(usable * 0.9, usable, length(sg)));
                main.b = GhostLit(pixel, p, Safe(sb), toPixel, lod).b * (1.0 - smoothstep(usable * 0.9, usable, length(sb)));
                ghost += main * _Ghost.x;
            }
            float2 at2 = p / -max(_Ghost2.z, 0.02);
            float2 at3 = p / max(_Ghost3.y, 0.02);
            if (_Ghost2.x > 0.0)
                ghost += GhostLit(pixel, p, Safe(at2), toPixel, max(-log2(max(_Ghost2.z, 0.02)), 0.0) + _Ghost2.w * coarse + blurEdge)
                    * (1.0 - smoothstep(usable * 0.9, usable, length(at2))) * _Ghost2.x;
            if (_Ghost3.x > 0.0)
                ghost += GhostLit(pixel, p, Safe(at3), toPixel, max(-log2(max(_Ghost3.y, 0.02)), 0.0) + _Ghost3.z * coarse + blurEdge)
                    * (1.0 - smoothstep(usable * 0.9, usable, length(at3))) * _Ghost3.x;
            return ghost;
        }

        float SteadyGain(float2 pixel)
        {
            float2 uv = pixel * _SteadyUv.xy;
            float now = dot(tex2Dlod(_ScopeLensSteadyNow, float4(uv, 0, 0)).rgb, float3(0.2126, 0.7152, 0.0722));
            float held = tex2Dlod(_ScopeLensSteadyHeld, float4(uv, 0, 0)).r;
            float gain = now > 1e-9 ? clamp(held / now, 0.0, _Steady.w) : 1.0;

            if (_SgSparkInfo.w > 1.5) gain = lerp(gain, min(gain, 1.0), DebrisAt(pixel));
            if (_Steady.z > 0.0)
            {
                float t = saturate(log2(max(held, 1e-12) / _Steady.y) / max(log2(_Steady.z / _Steady.y), 1e-3));
                gain *= t * t * (3.0 - 2.0 * t);
            }
            return gain;
        }

        float3 BrightLights(v2f i)
        {
            float2 pixel = i.pos.xy;
            float2 p = i.lens;
            float2 dx = ddx(p);
            float2 dy = ddy(p);
            float det = dx.x * dy.y - dy.x * dx.y;
            if (abs(det) < 1e-14) return 0;
            float2x2 toPixel = float2x2(dy.y, -dy.x, -dx.y, dx.x) / det;
            float coarse = max(log2(1.0 / max(length(dx), 1e-6)) - 1.0, 0.0);
            p = ToQ(i.lens);
            float average = Average(pixel, p, toPixel, coarse);
            float3 c = max(CopyLod(float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).rgb, 0.0);

            if (_ReticleInfo.w > 0.5)
            {
                float2 uv = pixel * _ScopeLensCopy_TexelSize.xy;
                float marks = dot(tex2Dlod(_ScopeLensReticleMax, float4(uv, 0, 0)).rgb, float3(0.2126, 0.7152, 0.0722));
                float3 unmarked = max(tex2Dlod(_ScopeLensUnmarked, float4(uv, 0, 0)).rgb, 0.0);
                c = lerp(c, unmarked, saturate(marks / 0.02) * saturate(_ReticleInfo.x));
            }
            else if (_ReticleInfo.y > 0.5)
            {
                float2 uv = pixel * _ScopeLensCopy_TexelSize.xy;
                float2 t1 = _ScopeLensCopy_TexelSize.xy;
                float3 ret = 0;
                float k = 4.0;

                if (_ReticleInfo.z > 0.5)
                {
                    ret = tex2Dlod(_ScopeLensReticleMax, float4(uv, 0, 0)).rgb;
                    k = 1.0;
                }
                else
                {
                    [unroll] for (int ry = -2; ry <= 2; ry++)
                        [unroll] for (int rx = -2; rx <= 2; rx++)
                            ret = max(ret, tex2Dlod(_ScopeLensReticle, float4(uv + (float2(rx, ry) * 2.0 - 0.5) * t1, 0, 0)).rgb);
                }

                float3 left = max(c - k * ret * saturate(_ReticleInfo.x), 0.0);
                const float3 retLuma = float3(0.2126, 0.7152, 0.0722);
                float before = dot(c, retLuma);
                c *= before > 1e-6 ? saturate(dot(left, retLuma) / before) : 0.0;
            }
            float t = max(max(_Ghost.w * average, _Glare.y), 1e-3);

            float inside = _ShapeInfo.x > 0.5 ? 1.0 - smoothstep(0.98, 1.0 + max(_DotLeak.x, 0.02), length(p)) : 1.0;
            float3 lights = c * saturate((dot(c, float3(0.2126, 0.7152, 0.0722)) - t) / t) * inside;

            lights *= FtoInside(i.lens, toPixel);

            if (_SgRawInfo.x > 0.5)
            {
                float tRaw = max(_Ghost.w * AverageRaw(pixel, p, toPixel, coarse), 1e-3);
                float2 ruv = pixel * _ScopeLensCopy_TexelSize.xy, rt = _ScopeLensCopy_TexelSize.xy;
                float rawLum = 0.0;
                [unroll] for (int k = 0; k < 5; k++)
                {
                    float2 o = k == 0 ? float2(0, 0) : k == 1 ? float2(1, 0) : k == 2 ? float2(-1, 0) : k == 3 ? float2(0, 1) : float2(0, -1);
                    rawLum = max(rawLum, dot(tex2Dlod(_SgRaw, float4(ruv + o * rt, 0, 0)).rgb, float3(0.2126, 0.7152, 0.0722)));
                }
                lights *= smoothstep(0.5, 1.0, rawLum / tRaw);
            }

            lights *= FarFadeAt(pixel);

            if (_SgSparkInfo.x > 0.5)
            {

                float2 cover = CoverLive(pixel);
                float wipe = _SgSparkInfo.w > 0.5 && _SgSparkInfo.w < 1.5 ? max(cover.x, cover.y) : cover.x;
                lights *= lerp(1.0, saturate(_SgSparkInfo.y), wipe);
            }

            if (_Steady.x > 0.5) lights *= SteadyGain(i.pos.xy);
            return lights;
        }

        v2f vertWide(appdata v)
        {
            v2f o;
            float3 vtx = _LensCenterOS.xyz + (v.vertex.xyz - _LensCenterOS.xyz) * _LightWide * max(_DotWide, 1.0)
                       + (_DotWide > 1.001 ? _GlassShift.xyz : 0.0);
            float4 world = mul(unity_ObjectToWorld, float4(vtx, 1.0));
            o.pos = mul(NonJitteredProj, mul(UNITY_MATRIX_V, world));
            float3 d = vtx - _LensCenterOS.xyz;
            o.lens = float2(dot(d, _LensAxisU.xyz), dot(d, _LensAxisV.xyz)) / max(_LensRadiusOS, 1e-6);
            return o;
        }

        half4 BlurLight(v2f i, float2 axis)
        {
            float2 uv = i.pos.xy * _LightLevel.zw;
            float texels = 1.0 / max(length(ddx(i.lens)), 1e-6);
            float4 sigma = max(_BlurSigma * texels, 0.3);
            float k = min(ceil(3.0 * max(max(sigma.x, sigma.y), max(sigma.z, sigma.w))), 40.0);
            float2 stepUv = axis * _LightLevel.zw;
            float4 sum = tex2Dlod(_ScopeLensLightSrc, float4(uv, 0, 0));
            float4 total = 1.0;
            [loop] for (float n = 1.0; n <= k; n += 1.0)
            {
                float4 w = exp(-n * n / (2.0 * sigma * sigma));
                sum += (tex2Dlod(_ScopeLensLightSrc, float4(uv + stepUv * n, 0, 0))
                      + tex2Dlod(_ScopeLensLightSrc, float4(uv - stepUv * n, 0, 0))) * w;
                total += 2.0 * w;
            }
            return half4((sum / total).rgb, (sum / total).a);
        }

        sampler2D _ScopeLensShapeSrc, _ScopeLensShapeSrc2, _ScopeLensParallaxHeights, _ScopeLensParallaxRatio;
        float4 _ParallaxFrom, _ParallaxTo;
        float _ParallaxMode;
        #define BehindEyeCap 0.4
        float2 PxDir(int j) { float a = j * (6.2831853 / 128.0); return float2(cos(a), sin(a)); }
        float3 PxSrcA(int j) { return tex2Dlod(_ScopeLensShapeSrc, float4(((j & 127) + 0.5) / 128.0, 0.5, 0, 0)).rgb; }
        float3 PxSrcB(int j) { return tex2Dlod(_ScopeLensShapeSrc2, float4(((j & 127) + 0.5) / 128.0, 0.5, 0, 0)).rgb; }
        float PxFrontEdge(int j) { float3 a = PxSrcA(j); return max(a.g, a.r); }
        float PxBehindEdge(int j) { return max(PxSrcB(j).g, PxSrcA(j).r); }
        float2 PxMoved(float r, float h, int j, float3 to3)
        {
            float2 f = PxDir(j) * r;
            float from = _ParallaxFrom.z, to = to3.z;
            if (abs(h) < 1e-4 || abs(from) < 1e-3) return f;
            float back = 1.0 - h / from;
            float k = to / (to - h);
            if (!(back > 0.05) || !(k > 0.2 && k < 5.0)) return f;
            float2 b = _ParallaxFrom.xy + (f - _ParallaxFrom.xy) * back;
            return to3.xy + (b - to3.xy) * k;
        }

        #define BehindShiftCap 0.15
        #define BehindEyeMax 6.0
        float3 PxBehindEye(float h)
        {
            float2 d = _ParallaxTo.xy - _ParallaxFrom.xy;
            float len = length(d);
            float cap = abs(h) < 1e-4 ? BehindEyeCap : clamp(BehindShiftCap * abs(_ParallaxFrom.z) / abs(h), BehindEyeCap, BehindEyeMax);
            return float3(_ParallaxFrom.xy + d * (len > cap ? cap / len : 1.0), _ParallaxTo.z);
        }

        float3 PxBehindEyeOld()
        {
            float2 d = _ParallaxTo.xy - _ParallaxFrom.xy;
            float len = length(d);
            return float3(_ParallaxFrom.xy + d * (len > BehindEyeCap ? BehindEyeCap / len : 1.0), _ParallaxTo.z);
        }
        float2 PxOpeningPoint(int j, int which)
        {
            float frame = PxSrcA(j).r;
            float3 h = tex2Dlod(_ScopeLensParallaxHeights, float4(((j & 127) + 0.5) / 128.0, 0.5, 0, 0)).rgb;
            if (which == 1) return PxMoved(max(PxSrcB(j).g, frame), h.g, j, PxBehindEye(h.g));
            if (which == 2) return PxMoved(max(PxSrcB(j).g, frame), h.b, j, PxBehindEyeOld());
            return PxMoved(max(PxSrcA(j).g, frame), h.r, j, _ParallaxTo.xyz);
        }

        float PxRebin(int k, int which, float2 c)
        {
            float2 d = PxDir(k);
            float best = -1.0;
            float2 prev = PxOpeningPoint(127, which) - c;
            [loop] for (int j = 0; j < 128; j++)
            {
                float2 cur = PxOpeningPoint(j, which) - c;
                float2 e = cur - prev;
                float den = d.x * e.y - d.y * e.x;
                if (abs(den) > 1e-7)
                {
                    float u = (prev.x * e.y - prev.y * e.x) / den;
                    float v = (prev.x * d.y - prev.y * d.x) / den;
                    if (v >= -1e-4 && v <= 1.0 + 1e-4 && u > 0.0) best = max(best, u);
                }
                prev = cur;
            }

            if (best <= 0.0 && all(c == 0.0)) best = dot(PxOpeningPoint(k, which), d);
            return best;
        }
        ENDCG

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            half4 frag(v2f i) : SV_Target
            {
                float2 pixel = i.pos.xy;
                float2 p = i.lens;
                float4 original = tex2Dlod(_ScopeLensCopy, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0));

                float2 dx = ddx(p);
                float2 dy = ddy(p);
                float det = dx.x * dy.y - dy.x * dx.y;
                if (abs(det) < 1e-14) return original;
                float2x2 toPixel = float2x2(dy.y, -dy.x, -dx.y, dx.x) / det;

                float pixelSize = max(length(dx), 1e-6);
                float lensPixels = 1.0 / pixelSize;
                float coarse = max(log2(lensPixels) - 1.0, 0.0);
                p = ToQ(i.lens);

                float outsideFrame = 0.0;
                if (_ShapeInfo.x > 0.5)
                {
                    float edgeAa = 1.5 * pixelSize / max(ShapeRadius(i.lens - ShapeCentre()), 1e-3);
                    outsideFrame = smoothstep(1.0 - edgeAa, 1.0 + edgeAa, length(p));

                    if (_ShapeInfo.y > 0.5 && _SgFixedFrame < 0.5)
                    {
                        float whole = WholeRadius(i.lens);
                        outsideFrame = max(outsideFrame, smoothstep(whole - pixelSize, whole + pixelSize, length(i.lens)));
                    }
                    if (outsideFrame >= 1.0) return original;
                }
                float average = Average(pixel, p, toPixel, coarse);
                const float3 luma = float3(0.2126, 0.7152, 0.0722);

                float gr = length(p);
                float2 gdir = gr > 1e-5 ? p / gr : float2(1, 0);
                float usable = _Look.w;
                gVigMove = GameShadowMove(pixel, p, toPixel);
                gFollow = _Vig.y;

                float lightOn = 1.0 - saturate(_LightOff);
                float3 glare = 0;
                if (_Glare.x > 0.0 && lightOn > 0.0)
                {

                    float blurred = max(coarse - 0.9, 0.0);
                    float3 sum = 0;
                    float2 where = 0;
                    float weight = 0;
                    [unroll] for (int n = 0; n < 13; n++)
                    {
                        float ang = n * 1.0471976 + (n > 6 ? 0.5235988 : 0.0);
                        float rad = n == 0 ? 0.0 : (n > 6 ? 0.72 : 0.36);
                        float2 at = float2(cos(ang), sin(ang)) * rad;

                        float2 bpx = LensToPixel(pixel, p, at, toPixel);
                        float3 extra = tex2Dlod(_ScopeLensBright, float4(bpx * _ScopeLensCopy_TexelSize.xy, 0, blurred)).rgb;
                        float w = dot(extra, luma);
                        sum += extra;
                        where += at * w;
                        weight += w;
                    }
                    float3 excess = sum / 13.0 * 1.6;
                    float2 toLight = p - where / max(weight, 1e-5);
                    float near = exp(-dot(toLight, toLight) * 1.2);

                    glare += excess * _Glare.x * 2.0 * (0.35 + 0.65 * near) * (0.55 + 0.45 * Smudge(p * 2.7 + 3.1));
                }

                float gra;
                float2 adir;
                ArcRing(p, gr, gdir, toPixel, gra, adir);
                if (lightOn > 0.0)
                {
                    float w1 = max(_Arc2.x, 1e-3), w2 = max(_Arc2.z, 1e-3);
                    float arcRim = ArcRimAt(adir);
                    float b1 = (gra - (arcRim - 0.5 * w1)) / w1;
                    float b2 = (gra - (arcRim - 0.5 * w2)) / w2;
                    float m1 = abs(b1) < 3.0 ? exp(-b1 * b1) : 0.0;
                    float m2 = abs(b2) < 3.0 ? exp(-b2 * b2) : 0.0;
                    bool arc1 = _Arc.x > 0.0;
                    bool arc2 = _Arc.z > 0.0 && _Ghost.x > 0.0;
                    bool stick1 = arc1 && _Stick.x > 0.0;
                    bool stick2 = arc2 && _Stick.y > 0.0;
                    if (stick1 || stick2)
                    {

                        float2 cover = tex2Dlod(_ScopeLensCover, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).rg;
                        float s1 = StickMask(cover.r, gra, w1, _Stick.x, _Stick.z, _Stick2.x, arcRim);
                        float s2 = StickMask(cover.g, gra, w2, _Stick.y, _Stick.w, _Stick2.y, arcRim);
                        if (stick1) m1 = max(m1, s1);
                        if (stick2) m2 = max(m2, s2);
                    }
                    if (arc1 && m1 > 1e-3)
                        glare += RimArc(pixel, p, toPixel, adir, _Arc.y, _Arc2.y, lensPixels, false) * (_Arc.x * m1);
                    if (arc2 && m2 > 1e-3)
                        glare += RimArc(pixel, p, toPixel, adir, _Arc.w, _Arc2.w, lensPixels, true) * (_Arc.z * _Ghost.x * m2);
                }

                float3 ghost = 0;
                if (lightOn > 0.0) ghost = tex2Dlod(_ScopeLensGhost, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0)).rgb * lightOn;

                float4 lightMap = 0;
                bool dustLit = false;
                if (_Dust.y > 0.0 && lightOn > 0.0)
                {
                    lightMap = tex2Dlod(_ScopeLensLight, float4(pixel * _ScopeLensCopy_TexelSize.xy, 0, 0));
                    dustLit = any(lightMap.rgb != 0.0);
                }
                if (dustLit)
                {
                    float dust = 0;

                    float dustScale = _DustB[0].w;

                    float2 bodyLens = float2(dot(float2(_DustB[1].w, _DustB[2].w), i.lens), dot(float2(_DustB[3].w, _DustB[4].w), i.lens));
                    float2 dustP = dustScale > 0.0 ? bodyLens * dustScale : p;
                    float dustPixel = dustScale > 0.0 ? pixelSize * dustScale : pixelSize;
                    [loop] for (int layer = 0; layer < 7; layer++)
                    {
                        float4 a = _DustA[layer];
                        float amount = _DustB[layer].x;
                        if (a.w > 0.0 && amount > 0.0)
                            dust += DustLayer(dustP, a, amount, layer + 1.0, dustPixel, _DustB[layer].yz);
                    }
                    if (dust > 0.0)
                    {

                        float reach = max(_Dust.x, 0.01);
                        float3 light = lightMap.rgb;

                        if (_Dust.w > 0.0)
                        {
                            float lin = dot(light, luma);
                            float power = pow(max(lightMap.a, 0.0) / PowerScale, 1.0 / _Dust.z);
                            float sig = 0.5 * reach * lensPixels;
                            float peak = lin;
                            [unroll] for (int j = 0; j < 16; j++)
                            {
                                float ring = j < 8 ? 1.0 : 2.0;
                                float ang = ((float)(j & 7) + (ring - 1.0) * 0.5) * 0.785398;
                                float2 o = float2(cos(ang), sin(ang)) * (ring * sig);
                                peak = max(peak, dot(tex2Dlod(_ScopeLensLight, float4((pixel + o) * _ScopeLensCopy_TexelSize.xy, 0, 0)).rgb, luma));
                            }
                            if (lin > 1e-7)
                            {
                                float top = _Dust.w * tanh(power / lin * peak / _Dust.w);
                                light *= max(top / peak, 1.0);
                            }
                        }

                        float spread = clamp(log2(max(reach * lensPixels, 1.0)), 0.0, coarse + 1.0);
                        glare += light * exp2(spread * 0.5) * 0.12 * DustGain * _Dust.y * dust;
                    }
                }

                glare *= lightOn;

                float2 s = _EyeShift.xy;
                float rho = max(_EyeShift.z, 0.05);
                float2 q = (p - s) / rho;
                float r = length(q);
                float r2 = r * r;
                float edge = r2 * r2;

                float warp = 1.0 + _Look.x * edge;
                float fringe = _Look.y * r2 * r;
                float smear = _Look.z * edge;

                float3 colour = 0;
                [unroll] for (int tap = 0; tap < 5; tap++)
                {
                    float k = tap * 0.25 - 0.5;
                    colour.r += Fetch(pixel, p, Warped(p, k, 1.0), toPixel).r;
                    colour.g += Fetch(pixel, p, Warped(p, k, 0.0), toPixel).g;
                    colour.b += Fetch(pixel, p, Warped(p, k, -1.0), toPixel).b;
                }
                colour *= 0.2;

                float edgeBlur = EdgeBlur(gr);
                float2 atR = Warped(p, 0.0, 1.0);
                float2 atG = Warped(p, 0.0, 0.0);
                float2 atB = Warped(p, 0.0, -1.0);
                float3 lightSharp = float3(Lit(pixel, p, atR, toPixel, 0.0).r, Lit(pixel, p, atG, toPixel, 0.0).g, Lit(pixel, p, atB, toPixel, 0.0).b);
                float3 lightSoft = lightSharp;
                if (edgeBlur > 0.01)
                    lightSoft = float3(Lit(pixel, p, atR, toPixel, edgeBlur).r, Lit(pixel, p, atG, toPixel, edgeBlur).g, Lit(pixel, p, atB, toPixel, edgeBlur).b);
                float3 scene = max(colour - lightSharp, 0.0);

                float soft = max(_Shadow.x, 1e-3);
                float lit = 1.0 - smoothstep(1.0 - soft, 1.0, r);
                float shadowMul = lerp(1.0 - saturate(_Shadow.y), 1.0, lit);
                float lightMul = lerp(shadowMul, 1.0, saturate(_Edge.x));

                float ghostMul = lightMul;
                if (_Edge.w > 0.0)
                {
                    float seen = shadowMul;
                    if (_Edge.z > 0.5) seen *= GameShadowSeen(pixel);
                    ghostMul = lerp(lightMul, seen, saturate(_Edge.w));
                }
                colour = (scene + glare) * shadowMul + lightSoft * lightMul + ghost * ghostMul;

                float shade = 1.0 - lit;
                float offAxis = length(s);
                if (_Tube.x > 0.0 && lightOn > 0.0 && shade > 0.002 && offAxis > 1e-3)
                {
                    float2 along = s / offAxis;
                    float2 sideways = float2(-along.y, along.x);
                    float2 t = _ScopeLensCopy_TexelSize.xy;
                    float3 streak = 0;
                    [unroll] for (int k = 0; k < 7; k++)
                    {
                        float2 there = Safe(p + along * ((k / 6.0 - 0.5) * 0.35));
                        streak += tex2Dlod(_ScopeLensBright, float4(LensToPixel(pixel, p, there, toPixel) * t, 0, 1.5)).rgb;
                    }
                    streak /= 7.0;
                    float u = dot(p, along) * _Tube.y;

                    float column = floor(dot(p, sideways) * 7.0);
                    float jitter = Hash22(float2(column, 7.0)).x * 0.35;
                    float row = floor(u + jitter);
                    float dash = step(frac(u + jitter), 0.5) * step(0.12, Hash22(float2(column, row)).y);
                    colour += streak * dash * shade * _Tube.x * 3.0 * lightOn;
                }

                bool rimGlow = _Shadow.z != 0.0;
                if (rimGlow)
                {
                    float ringAt = 1.0 - soft * 0.5;
                    float ringD = (r - ringAt) / max(_Shadow.w, 1e-3);
                    float ring = exp(-ringD * ringD);
                    float2 dir = r > 1e-4 ? q / r : float2(1, 0);
                    float angle = atan2(dir.y, dir.x);
                    float3 tint = lerp(float3(0.35, 1.0, 0.55), float3(1.0, 0.35, 0.85), 0.5 + 0.5 * sin(angle + 1.2));
                    float3 inside = Fetch(pixel, p, Safe(s + dir * (ringAt - 0.15) * rho), toPixel).rgb;
                    float3 centre = Fetch(pixel, p, Safe(s), toPixel).rgb;
                    float3 opposite = Fetch(pixel, p, Safe(s - dir * (ringAt - 0.15) * rho), toPixel).rgb;
                    float glow = dot(inside * 0.5 + centre * 0.25 + opposite * 0.25, luma);
                    colour += tint * ring * _Shadow.z * (glow + 0.02);
                }

                if (_Debug.x > 0.5)
                {
                    float stroke = 2.0 * pixelSize;
                    float eyeR = length(p - _EyeShift.xy) / max(_EyeShift.z, 0.05);
                    float2 centreAt = _EyeShift.xy * (1.0 - saturate(_Rim.w));
                    colour = lerp(colour, float3(0.0, 4.0, 4.0), 1.0 - smoothstep(0.0, stroke, abs(eyeR - 1.0) * max(_EyeShift.z, 0.05)));
                    colour = lerp(colour, float3(0.0, 4.0, 4.0), 1.0 - smoothstep(0.018, 0.018 + stroke, length(p - _EyeShift.xy)));
                    colour = lerp(colour, float3(4.0, 0.0, 4.0), 1.0 - smoothstep(0.03, 0.03 + stroke, length(p - centreAt)));
                    colour = lerp(colour, float3(4.0, 4.0, 0.0), 1.0 - smoothstep(0.012, 0.012 + stroke, length(p)));

                    colour = lerp(colour, float3(4.0, 4.0, 4.0), 1.0 - smoothstep(0.0, stroke, abs(gra - ArcRimAt(adir))));

                    if (_Vig.x > 0.0 && _Vig.y > 0.0)
                    {
                        float open = GameShadowOpen(pixel, p, p, toPixel);
                        float fw = max(fwidth(open), 1e-4);
                        colour = lerp(colour, float3(0.0, 4.0, 0.0), 1.0 - smoothstep(0.0, 1.5 * fw, abs(open - 0.5)));
                    }
                }

                colour = lerp(colour, original.rgb, outsideFrame);

                colour = lerp(original.rgb, colour, ScopeSeen500(i.pos));
                return half4(colour, original.a);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBright

            half4 fragBright(v2f i) : SV_Target
            {
                float3 b = BrightLights(i);
                return half4(b, PowerLuma(b));
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragGhost

            half4 fragGhost(v2f i) : SV_Target
            {
                float2 pixel = i.pos.xy;
                float2 p = i.lens;
                float2 dx = ddx(p);
                float2 dy = ddy(p);
                float det = dx.x * dy.y - dy.x * dx.y;
                if (abs(det) < 1e-14) return half4(0, 0, 0, 1);
                float2x2 toPixel = float2x2(dy.y, -dy.x, -dx.y, dx.x) / det;
                float coarse = max(log2(1.0 / max(length(dx), 1e-6)) - 1.0, 0.0);
                gVigMove = 0;
                gFollow = 0;
                p = ToQ(i.lens);
                float3 g = GhostColour(pixel, p, toPixel, coarse);
                return half4(g, PowerLuma(g));
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragDown

            half4 fragDown(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _LightLevel.zw;
                float lod = max(_LightLevel.x - 1.0, 0.0);
                float2 q = 0.5 * _LightLevel.zw;

                float4 c = 0;
                c += tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, q.y), 0, lod)) + tex2Dlod(_ScopeLensGhost, float4(uv + float2(q.x, q.y), 0, lod));
                c += tex2Dlod(_ScopeLensBright, float4(uv + float2(-q.x, q.y), 0, lod)) + tex2Dlod(_ScopeLensGhost, float4(uv + float2(-q.x, q.y), 0, lod));
                c += tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, -q.y), 0, lod)) + tex2Dlod(_ScopeLensGhost, float4(uv + float2(q.x, -q.y), 0, lod));
                c += tex2Dlod(_ScopeLensBright, float4(uv - q, 0, lod)) + tex2Dlod(_ScopeLensGhost, float4(uv - q, 0, lod));
                return half4(c * 0.25);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragBlurX
            half4 fragBlurX(v2f i) : SV_Target { return BlurLight(i, float2(1, 0)); }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragBlurY
            half4 fragBlurY(v2f i) : SV_Target { return BlurLight(i, float2(0, 1)); }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragDownCover

            half4 fragDownCover(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _LightLevel.zw;
                float lod = max(_LightLevel.x - 1.0, 0.0);
                float2 q = 0.5 * _LightLevel.zw;
                const float3 luma = float3(0.2126, 0.7152, 0.0722);
                float2 c = 0;
                [unroll] for (int n = 0; n < 4; n++)
                {
                    float2 at = uv + float2(n & 1 ? q.x : -q.x, n & 2 ? q.y : -q.y);
                    float2 lum = float2(dot(tex2Dlod(_ScopeLensBright, float4(at, 0, lod)).rgb, luma),
                                        dot(tex2Dlod(_ScopeLensGhost, float4(at, 0, lod)).rgb, luma));

                    c += 1.0 - exp(-lum / max(_Stick2.z, 0.02));
                }
                return half4(c * 0.25, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragDownArc

            half4 fragDownArc(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _LightLevel.zw;
                float lod = max(_LightLevel.x - 1.0, 0.0);
                float2 q = 0.5 * _LightLevel.zw;
                float3 c = tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, q.y), 0, lod)).rgb
                         + tex2Dlod(_ScopeLensBright, float4(uv + float2(-q.x, q.y), 0, lod)).rgb
                         + tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, -q.y), 0, lod)).rgb
                         + tex2Dlod(_ScopeLensBright, float4(uv - q, 0, lod)).rgb;
                float a = 0;

                if (dot(_PowSelect.xy, 1.0) > 0.0 && _SgPowFromAlpha > 0.5)
                    a = (tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, q.y), 0, lod)).a
                       + tex2Dlod(_ScopeLensBright, float4(uv + float2(-q.x, q.y), 0, lod)).a
                       + tex2Dlod(_ScopeLensBright, float4(uv + float2(q.x, -q.y), 0, lod)).a
                       + tex2Dlod(_ScopeLensBright, float4(uv - q, 0, lod)).a) * dot(_PowSelect.xy, 1.0);
                else if (dot(_PowSelect.xy, 1.0) > 0.0)
                    a = dot(tex2Dlod(_ScopeLensBrightPow, float4(uv + float2(q.x, q.y), 0, lod)).rg
                          + tex2Dlod(_ScopeLensBrightPow, float4(uv + float2(-q.x, q.y), 0, lod)).rg
                          + tex2Dlod(_ScopeLensBrightPow, float4(uv + float2(q.x, -q.y), 0, lod)).rg
                          + tex2Dlod(_ScopeLensBrightPow, float4(uv - q, 0, lod)).rg, _PowSelect.xy);
                return half4(c * 0.25, a * 0.25);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragShadow

            half4 fragShadow(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _LightLevel.zw;
                float2 q = 0.25 * _LightLevel.zw;
                float v = 0;
                v += tex2Dlod(_VigW, float4(uv + float2(q.x, q.y), 0, 0)).r - tex2Dlod(_VigB, float4(uv + float2(q.x, q.y), 0, 0)).r;
                v += tex2Dlod(_VigW, float4(uv + float2(-q.x, q.y), 0, 0)).r - tex2Dlod(_VigB, float4(uv + float2(-q.x, q.y), 0, 0)).r;
                v += tex2Dlod(_VigW, float4(uv + float2(q.x, -q.y), 0, 0)).r - tex2Dlod(_VigB, float4(uv + float2(q.x, -q.y), 0, 0)).r;
                v += tex2Dlod(_VigW, float4(uv - q, 0, 0)).r - tex2Dlod(_VigB, float4(uv - q, 0, 0)).r;

                float texel = length(ddx(i.lens));
                float inside = 1.0 - smoothstep(1.0 - texel, 1.0 + texel, length(i.lens));
                return half4(max(v * 0.25, 0.0), inside, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertShape
            #pragma fragment fragShape

            float _ShapeScale;

            v2f vertShape(appdata v)
            {
                v2f o;
                float3 d = v.vertex.xyz - _LensCenterOS.xyz;
                o.lens = float2(dot(d, _LensAxisU.xyz), dot(d, _LensAxisV.xyz)) / max(_LensRadiusOS, 1e-6);
                o.pos = float4(o.lens * _ShapeScale, 0.5, 1.0);
                return o;
            }

            float4 fragShape(v2f i) : SV_Target
            {
                return float4(i.lens, 1.0, 1.0);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepthOnly
            half4 fragDepthOnly(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragBrightPow
            half4 fragBrightPow(v2f i) : SV_Target
            {

                float3 b = _Steady.x > 0.5 ? tex2Dlod(_ScopeLensBright, float4(i.pos.xy * _ScopeLensCopy_TexelSize.xy, 0, 0)).rgb : BrightLights(i);
                return half4(PowLumaK(b, _PowK.x), PowLumaK(b, _PowK.y), 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertWide
            #pragma fragment fragLift
            half4 fragLift(v2f i) : SV_Target
            {
                const float3 luma = float3(0.2126, 0.7152, 0.0722);
                float2 uv = i.pos.xy * _LightLevel.zw;
                float4 here = tex2Dlod(_ScopeLensLightSrc, float4(uv, 0, 0));
                float lin = dot(here.rgb, luma);
                float texels = 1.0 / max(length(ddx(i.lens)), 1e-6);
                float sig = _Lift.z * texels;
                float peak = lin;
                [unroll] for (int j = 0; j < 16; j++)
                {
                    float ring = j < 8 ? 1.0 : 2.0;
                    float ang = ((float)(j & 7) + (ring - 1.0) * 0.5) * 0.785398;
                    float2 o = float2(cos(ang), sin(ang)) * (ring * sig);
                    peak = max(peak, dot(tex2Dlod(_ScopeLensLightSrc, float4(uv + o * _LightLevel.zw, 0, 0)).rgb, luma));
                }
                float lift = 1.0;
                if (lin > 1e-7 && peak > 1e-7 && _Lift.y > 0.0)
                {
                    float power = pow(max(here.a, 0.0) / PowerScale, 1.0 / max(_Lift.x, 1.0));
                    float top = _Lift.y * SafeTanh(power / lin * peak / _Lift.y);
                    lift = clamp(top / peak, 1.0, max(_Lift.w, 1.0));
                }
                return half4(here.rgb * lift, lift);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragGhostSrc
            half4 fragGhostSrc(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _ScopeLensCopy_TexelSize.xy;
                float3 b = tex2Dlod(_ScopeLensBright, float4(uv, 0, 0)).rgb;
                float lift = tex2Dlod(_ScopeLensGhostLift, float4(uv, 0, 0)).a;
                lift = lift >= 1.0 ? lift : 1.0;
                lift = 1.0 + (lift - 1.0) * saturate(dot(b, float3(0.2126, 0.7152, 0.0722)) / 0.5);
                float3 lifted = b * lift;

                if (_SgSkyGhost.x > 0.5) return half4(lifted * SkyGhostWeight(i.pos.xy), dot(lifted, float3(0.2126, 0.7152, 0.0722)));
                return half4(lifted, 0);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            CGPROGRAM
            #pragma vertex vertGlassDepth
            #pragma fragment fragGlassDepth
            v2f vertGlassDepth(appdata v)
            {
                v2f o;
                float3 vtx = Widened(v.vertex.xyz);
                float4 world = mul(unity_ObjectToWorld, float4(vtx, 1.0));
                float4 view = mul(UNITY_MATRIX_V, world);
                view.xyz *= 1.0 + 0.0001 / max(length(view.xyz), 1e-3);
                o.pos = mul(NonJitteredProj, view);
                o.lens = 0;
                return o;
            }
            half4 fragGlassDepth(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragParallax
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            float4 fragParallax(v2f i) : SV_Target
            {
                int k = (int)floor(i.pos.x) & 127;
                float3 a = PxSrcA(k), b = PxSrcB(k);
                if (a.g <= 0.0 || b.g <= 0.0) return float4(1, a.r, 1, 1);
                float ratio = 0.0, grown = 0.0;

                float front = PxRebin(k, 0, 0.0), behindOld = PxRebin(k, 2, 0.0), behindEdge = PxRebin(k, 1, 0.0);
                if (front > 0.0 && behindOld > 0.0 && behindEdge > 0.0)
                {
                    float aimed = min(PxFrontEdge(k), PxBehindEdge(k));
                    ratio = (a.r + min(front, behindOld) - aimed) / max(a.r, 1e-3);

                    float window = PxBehindEdge(k) <= PxFrontEdge(k) ? behindEdge : min(max(front, PxFrontEdge(k)), behindEdge);
                    grown = (a.r + window - aimed) / max(a.r, 1e-3);
                }
                return float4(ratio, max(behindOld, 0.0), grown, 1);
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragParallaxSmooth
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            float3 Px(int j) { return tex2Dlod(_ScopeLensParallaxRatio, float4(((j & 127) + 0.5) / 128.0, 0.5, 0, 0)).rgb; }

            float _FrameCap;

            float _FrontFollows;

            float4 fragParallaxSmooth(v2f i) : SV_Target
            {
                int k = (int)floor(i.pos.x) & 127;
                float mode = tex2Dlod(_ScopeLensShapeCentre, float4(0.5, 0.5, 0, 0)).z;
                float sum = 0.0, sumNear = 0.0, weights = 0.0;
                [unroll] for (int s = -6; s <= 6; s++)
                {
                    float w = 7.0 - abs(s);
                    float3 v = Px(k + s + 128);
                    sum += w * (mode > 0.5 ? v.g : v.b);
                    sumNear += w * (_FrontFollows > 0.5 ? v.r : v.b);
                    weights += w;
                }
                float smoothed = sum / weights;

                float2 uvNear = float2((k + 0.5) / 128.0, 0.5);
                float plainNear = _ParallaxMode < 0.5 ? tex2Dlod(_ScopeLensShapeSrc, float4(uvNear, 0, 0)).r : tex2Dlod(_ScopeLensShapeSrc2, float4(uvNear, 0, 0)).r;
                float nearAim = plainNear * (sumNear / weights);
                if (_FrameCap > 0.5)
                    nearAim -= saturate(1.5 - length(_ParallaxTo.xy - _ParallaxFrom.xy)) * max(plainNear - _WholeR[k], 0.0);
                nearAim = max(nearAim, 0.02);
                if (mode > 1.5) return float4(0.02, nearAim, 0, 1);

                if (mode > 0.5) return float4(max(max(smoothed, _WholeR[k]), 0.02), nearAim, 0, 1);

                return float4(nearAim, nearAim, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragParallaxHeights
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            bool FrontEnds(int j) { float3 a = PxSrcA(j); return a.g >= 0.97 * a.r && a.g <= 1.03 * a.r; }
            bool BehindEnds(int j) { return PxSrcB(j).g <= 1.03 * PxSrcA(j).r; }

            float4 fragParallaxHeights(v2f i) : SV_Target
            {
                int k = (int)floor(i.pos.x) & 127;
                float fs = 0.0, bs = 0.0, bOld = 0.0, total = 0.0;
                [loop] for (int s = -8; s <= 8; s++)
                {
                    int j = k + s + 128;
                    float w = 9.0 - abs(s);
                    total += w;
                    if (FrontEnds(j)) fs += w * PxSrcA(j).b;
                    bs += w * PxSrcB(j).b;
                    if (BehindEnds(j)) bOld += w * PxSrcB(j).b;
                }

                return float4(fs / total, bs / total, bOld / total, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragParallaxDecide
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            float4 fragParallaxDecide(v2f i) : SV_Target
            {
                float lo = 1e9, loBehind = 1e9;
                [loop] for (int j = 0; j < 128; j++)
                {
                    float2 v = tex2Dlod(_ScopeLensParallaxRatio, float4((j + 0.5) / 128.0, 0.5, 0, 0)).rg;
                    lo = min(lo, v.r);
                    loBehind = min(loBehind, v.g);
                }
                if (lo >= 0.35) return float4(0, 0, 0, 1);
                return float4(0, 0, loBehind > 0.0 ? 1 : 2, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragVisibleEdge
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            sampler2D _ScopeLensDotDepth;
            float4x4 _GlassToWorld;
            float4 _VisCentre, _VisU, _VisV;
            float4 _VisN;

            #define FarCover 2.0

            float2 GlassView(float2 p)
            {
                float3 os = _VisCentre.xyz + _VisU.xyz * p.x + _VisV.xyz * p.y;
                float4 view = mul(UNITY_MATRIX_V, mul(_GlassToWorld, float4(os, 1.0)));
                view.xyz *= 1.0 - max(_LensPull, 0.0) / max(length(view.xyz), 1e-3);
                float4 clip = mul(NonJitteredProj, view);
                if (clip.w <= 1e-5) return float2(0, 0);
                float3 ndc = clip.xyz / clip.w;
                float2 uv = float2(0.5 + 0.5 * ndc.x, 0.5 - 0.5 * ndc.y);
                if (any(uv < 0.0) || any(uv > 1.0)) return float2(0, 0);
                float body = tex2Dlod(_ScopeLensDotDepth, float4(uv, 0, 0)).r;
            #if defined(UNITY_REVERSED_Z)
                if (ndc.z >= body) return float2(1, 0);
            #else
                if (ndc.z <= body) return float2(1, 0);
            #endif

                float den = body * NonJitteredProj[3][2] - NonJitteredProj[2][2];
                if (abs(den) < 1e-9 || abs(view.z) < 1e-6) return float2(0, 0);
                float zBody = (NonJitteredProj[2][3] - body * NonJitteredProj[3][3]) / den;
                float along = length(view.xyz) * saturate(1.0 - zBody / view.z);
                float3 normalV = normalize(mul((float3x3)UNITY_MATRIX_V, mul((float3x3)_GlassToWorld, _VisN.xyz)));
                float h = along * abs(dot(normalize(view.xyz), normalV)) / max(_VisN.w, 1e-6);
                return float2(0, h);
            }

            sampler2D _ScopeLensFrameBlend;

            float _FrontFollows;

            float SeenEdgeFrom(int k, float unseen, float start)
            {
                float whole = max(start, 0.05);
                float2 d = PxDir(k);
                float step = whole / 64.0;
                float lo = -1.0;
                bool underFar = false;
                [loop] for (int s = 0; s < 64; s++)
                {
                    float r = whole - s * step;
                    float2 g = GlassView(d * r);
                    if (g.x > 0.5) { lo = r; break; }

                    if (g.y > FarCover && _FrontFollows < 0.5) { lo = r; underFar = true; break; }
                }
                if (lo <= 0.0) return unseen;
                float hi = min(lo + step, whole);
                if (!underFar && lo < whole)
                {
                    [unroll] for (int b = 0; b < 5; b++)
                    {
                        float m = 0.5 * (lo + hi);
                        if (GlassView(d * m).x > 0.5) lo = m; else hi = m;
                    }
                }
                return lo;
            }
            float SeenEdge(int k, float unseen) { return SeenEdgeFrom(k, unseen, _WholeR[k]); }

            float SideSeen(int j0, float2 axis)
            {
                float v[5];
                [unroll] for (int s = 0; s < 5; s++)
                {
                    int j = (j0 + s - 2 + 128) & 127;
                    float nearJ = tex2Dlod(_ScopeLensShapeSrc, float4((j + 0.5) / 128.0, 0.5, 0, 0)).g;
                    v[s] = dot(PxDir(j), axis) * SeenEdgeFrom(j, nearJ, nearJ);
                }

                [unroll] for (int a = 0; a < 5; a++)
                    [unroll] for (int b = a + 1; b < 5; b++)
                        if (v[b] < v[a]) { float t = v[a]; v[a] = v[b]; v[b] = t; }
                return v[2];
            }

            float4 fragVisibleEdge(v2f i) : SV_Target
            {
                int k = (int)floor(i.pos.x) & 127;
                float2 strip = tex2Dlod(_ScopeLensShapeSrc, float4((k + 0.5) / 128.0, 0.5, 0, 0)).rg;
                float input = strip.r, nearAim = strip.g;
                float mode = tex2Dlod(_ScopeLensShapeCentre, float4(0.5, 0.5, 0, 0)).z;
                float blend = saturate(tex2Dlod(_ScopeLensFrameBlend, float4(0.5, 0.5, 0, 0)).r);
                if (mode > 1.5) return float4(input, 0, 0, 1);

                if (_FrontFollows > 0.5)
                {
                    float2 d = PxDir(k);
                    float rk = nearAim;
                    float right = SideSeen(0, float2(1, 0)), top = SideSeen(32, float2(0, 1)), left = SideSeen(64, float2(-1, 0)), bottom = SideSeen(96, float2(0, -1));

                    float rim = clamp(ArcRim(), 0.9, 1.0);
                    right /= rim; top /= rim; left /= rim; bottom /= rim;
                    if (d.x > 1e-3) rk = min(rk, right / d.x);
                    if (d.x < -1e-3) rk = min(rk, left / -d.x);
                    if (d.y > 1e-3) rk = min(rk, top / d.y);
                    if (d.y < -1e-3) rk = min(rk, bottom / -d.y);
                    return float4(max(rk, 0.02), 0, 0, 1);
                }
                if (blend <= 0.0) return float4(nearAim, 0, 0, 1);

                float unseen = mode > 0.5 ? input : max(_WholeR[k], nearAim);
                float edge = SeenEdge(k, unseen);
                return float4(max(lerp(nearAim, edge, blend), 0.02), 0, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertStrip
            #pragma fragment fragFrameBlend
            #pragma target 3.5

            v2f vertStrip(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            sampler2D _ScopeLensFrameBlendPrev;
            float _FrameBlendStep;

            float4 fragFrameBlend(v2f i) : SV_Target
            {
                float mode = tex2Dlod(_ScopeLensShapeCentre, float4(0.5, 0.5, 0, 0)).z;
                float target = mode > 0.5 && mode < 1.5 ? 1.0 : 0.0;
                if (mode > 1.5) target = 0.0;
                if (_FrameBlendStep >= 1.0) return float4(target, 0, 0, 1);
                float prev = saturate(tex2Dlod(_ScopeLensFrameBlendPrev, float4(0.5, 0.5, 0, 0)).r);
                return float4(prev + clamp(target - prev, -_FrameBlendStep, _FrameBlendStep), 0, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertMax
            #pragma fragment fragLightMax
            #pragma target 4.5

            Texture2D<float4> _LightMaxSrc;
            float4 _LightMaxSize;

            v2f vertMax(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            float4 fragLightMax(v2f i) : SV_Target
            {
                int2 start = int2(floor(i.pos.xy)) * 8;
                int2 last = int2(_LightMaxSize.xy) - 1;
                float peak = 0.0;
                [unroll] for (int y = 0; y < 8; y++)
                    [unroll] for (int x = 0; x < 8; x++)
                    {
                        float3 c = _LightMaxSrc.Load(int3(min(start + int2(x, y), last), 0)).rgb;
                        peak = max(peak, max(c.r, max(c.g, c.b)));
                    }
                return float4(peak, 0, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertHold
            #pragma fragment fragSteadyHold

            sampler2D _ScopeLensSteadyPrev;
            float _SteadyBlend;

            v2f vertHold(appdata v)
            {
                v2f o;
                o.pos = float4(v.vertex.xy, 0.5, 1.0);
                o.lens = 0;
                return o;
            }

            float4 fragSteadyHold(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _LightLevel.zw;
                float now = dot(tex2Dlod(_ScopeLensSteadyNow, float4(uv, 0, 0)).rgb, float3(0.2126, 0.7152, 0.0722));
                float prev = tex2Dlod(_ScopeLensSteadyPrev, float4(uv, 0, 0)).r;
                float blend = saturate(_SteadyBlend);

                if (_SgSparkInfo.x > 0.5 && blend < 0.999)
                {
                    float covered = 0.0;
                    [unroll] for (int y = 0; y < 4; y++)
                        [unroll] for (int x = 0; x < 4; x++)
                        {
                            float2 at = (i.pos.xy + (float2(x, y) - 1.5) * 0.25) * _LightLevel.zw;
                            float2 c = CoverLive(at / _ScopeLensCopy_TexelSize.xy);
                            covered = max(covered, max(c.x, _SgSparkInfo.w > 1.5 ? c.y : 0.0));
                        }
                    blend *= 1.0 - covered;
                }
                return float4(lerp(prev, now, blend), 0, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragSteadyApply

            half4 fragSteadyApply(v2f i) : SV_Target
            {
                float2 t = _ScopeLensCopy_TexelSize.xy;
                float2 uv = i.pos.xy * t;
                float3 b = tex2Dlod(_ScopeLensBrightRaw, float4(uv, 0, 0)).rgb;
                const float2 dirs[4] = { float2(1, 0), float2(0, 1), float2(1, 1), float2(1, -1) };
                [unroll] for (int k = 0; k < 4; k++)
                    [unroll] for (int d = 1; d <= 3; d++)
                    {
                        float3 a = tex2Dlod(_ScopeLensBrightRaw, float4(uv + dirs[k] * d * t, 0, 0)).rgb;
                        float3 c = tex2Dlod(_ScopeLensBrightRaw, float4(uv - dirs[k] * d * t, 0, 0)).rgb;
                        b = max(b, min(a, c));
                    }
                if (_Steady.x > 0.5) b *= SteadyGain(i.pos.xy);
                return half4(b, PowerLuma(b));
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragReticleMax
            #pragma target 4.5

            Texture2D<float4> _ReticleMaxSrc;
            float4 _ReticleMaxDir;

            float4 fragReticleMax(v2f i) : SV_Target
            {
                int2 at = int2(floor(i.pos.xy));
                int2 step = int2(_ReticleMaxDir.xy);
                int2 last = int2(_ScopeLensCopy_TexelSize.zw) - 1;
                float3 top = 0;

                [unroll] for (int n = -1; n <= 1; n++)
                    top = max(top, _ReticleMaxSrc.Load(int3(clamp(at + step * n, int2(0, 0), last), 0)).rgb);
                return float4(top, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertFto
            #pragma fragment fragFtoReticle
            #pragma target 4.5

            Texture2D<float4> _SgFtoReticleBase;
            SamplerState sampler_linear_clamp;
            float4 _SgFtoS0;
            float4 _SgFtoFrame;
            float4 _SgFtoParams;
            float4 _SgFtoMode;

            struct v2fFto { float4 pos : SV_POSITION; float3 clip : TEXCOORD0; };

            v2fFto vertFto(appdata v)
            {
                v2fFto o;
                float3 vtx = Widened(v.vertex.xyz);
                float4 view = mul(UNITY_MATRIX_V, mul(unity_ObjectToWorld, float4(vtx, 1.0)));
                view.xyz *= 1.0 - max(_LensPull, 0.0) / max(length(view.xyz), 1e-3);
                o.pos = mul(NonJitteredProj, view);
                #if UNITY_UV_STARTS_AT_TOP
                o.clip = float3(o.pos.x, -o.pos.y, o.pos.w);
                #else
                o.clip = o.pos.xyw;
                #endif
                return o;
            }

            float4 fragFtoReticle(v2fFto i) : SV_Target
            {
                if (_SgFtoParams.z <= 0.0 || _SgFtoParams.x < 1.0) return float4(0, 0, 0, 1);
                float2 s = (i.clip.xy / i.clip.z * 0.5 + 0.5) * _SgFtoFrame.zw;

                float2 r = _SgFtoMode.x > 0.5 ? (floor(s) - _SgFtoS0.zw + 0.5) / _SgFtoParams.x : (s - _SgFtoS0.zw) / _SgFtoParams.x;
                if (any(r < 0.0) || any(r > 1.0)) return float4(0, 0, 0, 1);
                float3 a = _SgFtoReticleBase.SampleLevel(sampler_linear_clamp, r, 0).rgb;
                return float4(a * saturate(_SgFtoParams.z), 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off
            ColorMask RGB

            CGPROGRAM
            #pragma vertex vertFtoClear
            #pragma fragment fragFtoClear
            #pragma target 4.5

            float4 _SgClearS0;
            float4 _SgClearJinv;
            float4 _SgClearParams;

            struct v2fClear { float4 pos : SV_POSITION; };

            v2fClear vertFtoClear(uint id : SV_VertexID)
            {
                v2fClear o;
                float2 uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float4 fragFtoClear(v2fClear i) : SV_Target
            {
                float2 t = float2(i.pos.x, _ProjectionParams.x < 0 ? i.pos.y : _ScreenParams.y - i.pos.y);
                float2 d = t + _SgClearS0.zw - _SgClearS0.xy;
                float2 c = float2(dot(_SgClearJinv.xy, d), dot(_SgClearJinv.zw, d));
                if (dot(c, c) <= _SgClearParams.y * _SgClearParams.y) discard;
                return float4(0, 0, 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragFar

            sampler2D _SgFarA;
            sampler2D _SgFarBlack;
            sampler2D _SgLightDist;

            sampler2D _SgSunMain, _SgFarSun;
            float4 _SgSunInfo;

            float SunRaw(float2 uv)
            {
                float share = 0.0;
                if (_SgFarMode.x > 1.5)
                {

                    if (_SgSunInfo.x > 0.5) share = _SgLightSrcOn > 0.5 ? tex2Dlod(_SgLightDist, float4(uv, 0, 0)).g : tex2Dlod(_SgSunMain, float4(uv, 0, 0)).r;
                }
                else if (_SgFarMode.x < 0.5 && _SgSunInfo.y > 0.5)
                {
                    float s = tex2Dlod(_SgFarSun, float4(uv, 0, 0)).r;
                    float b = tex2Dlod(_SgFarB, float4(uv, 0, 0)).r;
                    float c = _SgFarMode.z > 0.5 ? tex2Dlod(_SgFarBlack, float4(uv, 0, 0)).r : 0.0;
                    if (b - c > 1e-3) share = (s - c) / max(b - c, 1e-3);
                }
                return share;
            }

            float FarRaw(float2 uv)
            {
                float distance = 0.0;
                if (_SgFarMode.x > 1.5) distance = _SgLightSrcOn > 0.5 ? tex2Dlod(_SgLightDist, float4(uv, 0, 0)).r : EyeMetres(uv);
                else
                {
                    float a = tex2Dlod(_SgFarA, float4(uv, 0, 0)).r;
                    if (_SgFarMode.x > 0.5) distance = max(a, 0.0);
                    else
                    {
                        float b = tex2Dlod(_SgFarB, float4(uv, 0, 0)).r;

                        float c = _SgFarMode.z > 0.5 ? tex2Dlod(_SgFarBlack, float4(uv, 0, 0)).r : 0.0;
                        if (b - c > 1e-3) distance = max((a - c) / max(b - c, 1e-3), 0.0);
                    }
                }
                return distance;
            }

            float4 fragFar(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * _ScopeLensCopy_TexelSize.xy;
                float d = FarRaw(uv);
                if (!(d > 0.0) && _SgFarMode.y > 0.5)
                {
                    float nearest = 0.0;
                    [unroll] for (int k = 0; k < 12; k++)
                    {
                        float angle = k * (6.2831853 / 12.0);
                        float2 dir = float2(cos(angle), sin(angle)) * _ScopeLensCopy_TexelSize.xy;
                        [unroll] for (int r = 1; r <= 3; r++)
                        {
                            float n = FarRaw(uv + dir * (_SgFarMode.y * r / 3.0));
                            if (n > 0.0) nearest = nearest > 0.0 ? min(nearest, n) : n;
                        }
                    }

                    d = -nearest;
                }

                return float4(d, saturate(SunRaw(uv)), 0, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertScopeDistance
            #pragma fragment fragScopeDistance
            #pragma target 4.5

            float4 _SgFarSize;

            float4 _SgSunPass;
            sampler2D _SgSunSrc;

            struct v2fDistance { float4 pos : SV_POSITION; };

            v2fDistance vertScopeDistance(uint id : SV_VertexID)
            {
                v2fDistance o;
                float2 uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float4 fragScopeDistance(v2fDistance i) : SV_Target
            {
                if (_SgSunPass.x > 0.5)
                {
                    float s = saturate(tex2Dlod(_SgSunSrc, float4(i.pos.xy * _SgFarSize.xy, 0, 0)).r);
                    return float4(s, s, s, 1);
                }
                float d = EyeMetres(i.pos.xy * _SgFarSize.xy);
                return float4(d, d, d, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            BlendOp Max
            Blend One One

            CGPROGRAM
            #pragma vertex vertSpark
            #pragma fragment fragSpark

            float4 _SgSparkSize;

            struct appSpark { float4 vertex : POSITION; float4 shape : TEXCOORD0; float4 depth : TEXCOORD1; };
            struct v2fSpark { float4 pos : SV_POSITION; float4 shape : TEXCOORD0; float4 depth : TEXCOORD1; };

            v2fSpark vertSpark(appSpark v)
            {
                v2fSpark o;
                float2 c = v.vertex.xy;

                #if UNITY_UV_STARTS_AT_TOP
                c.y = -c.y;
                #endif
                o.pos = float4(c, 0.5, 1.0);
                o.shape = v.shape;
                o.depth = v.depth;
                return o;
            }

            float4 _CameraDepthTexture_TexelSize;
            float2 Around(int t)
            {
                static const float2 at[13] = { float2(0, 0), float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(2, 0), float2(-2, 0),
                    float2(0, 2), float2(0, -2), float2(1.5, 1.5), float2(-1.5, 1.5), float2(1.5, -1.5), float2(-1.5, -1.5) };
                return at[t] * max(_SgSparkSize.xy, _CameraDepthTexture_TexelSize.xy);
            }

            float SeenFar(float2 uv)
            {
                float far = 0.0;
                [unroll] for (int t = 0; t < 13; t++)
                {
                    float m = EyeMetres(uv + Around(t));
                    far = max(far, m > 0.0 ? m : 1e6);
                }
                return far;
            }

            float4 fragSpark(v2fSpark i) : SV_Target
            {
                if (i.shape.w < 0.0)
                {

                    float near = 1e6;
                    [unroll] for (int t = 0; t < 13; t++)
                    {
                        float at = EyeMetres(i.pos.xy * _SgSparkSize.xy + Around(t));
                        if (at > 0.0) near = min(near, length(float3(i.shape.xy * at, at) - float3(i.depth.zw, i.depth.x)));
                    }

                    float lit = (1.0 - smoothstep(0.9, 1.0, near / max(i.shape.z, 1e-3))) * 64.0 * saturate(i.depth.y);
                    return float4(lit, lit, lit, lit);
                }
                float d = length(float2(max(abs(i.shape.x) - i.shape.z, 0.0), i.shape.y));
                float m = 1.0 - smoothstep(i.shape.w, 1.0, d);
                if (SeenFar(i.pos.xy * _SgSparkSize.xy) < i.depth.x - i.depth.y) m = 0.0;

                m *= 64.0 * saturate(i.depth.z);

                return i.depth.w > 0.5 ? float4(0, m, m, m) : float4(m, m, m, m);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest Always
            ColorMask 0

            CGPROGRAM
            #pragma vertex vertDepthCopy
            #pragma fragment fragDepthCopy
            #pragma target 4.5

            float4 _SgDepthSize;
            float4 _SgDepthSrc;

            struct v2fDepthCopy { float4 pos : SV_POSITION; };

            v2fDepthCopy vertDepthCopy(uint id : SV_VertexID)
            {
                v2fDepthCopy o;
                float2 uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float fragDepthCopy(v2fDepthCopy i) : SV_Depth
            {
                float2 uv = i.pos.xy * _SgDepthSize.xy + _SgDepthSize.zw;
                if (_SgDepthSrc.x < 0.5) return SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
                float2 t = uv * _SgDepthSrc.xy - 0.5;
                float2 p0 = floor(t);
                float2 f = t - p0;
                float2 c = (p0 + 0.5) * _SgDepthSrc.zw;
                float d00 = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(c, 0, 0));
                float d10 = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(c + float2(_SgDepthSrc.z, 0.0), 0, 0));
                float d01 = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(c + float2(0.0, _SgDepthSrc.w), 0, 0));
                float d11 = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(c + _SgDepthSrc.zw, 0, 0));
                return lerp(lerp(d00, d10, f.x), lerp(d01, d11, f.x), f.y);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragSeenMap
            #pragma target 4.5

            float4 fragSeenMap(v2f i) : SV_Target
            {
                float s = SoftVisible500(i.pos);
                return float4(s, s, s, 1.0);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertEdgeAA
            #pragma fragment fragEdgeAA
            #pragma target 4.5

            Texture2D<float4> _SgEdgeCopy;
            Texture2D<float4> _SgEdgeSeen;

            struct v2fEdge { float4 pos : SV_POSITION; };

            v2fEdge vertEdgeAA(uint id : SV_VertexID)
            {
                v2fEdge o;
                float2 uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float4 fragEdgeAA(v2fEdge i) : SV_Target
            {
                int2 p = int2(i.pos.xy);
                float4 own = _SgEdgeCopy.Load(int3(p, 0));
                float s = _SgEdgeSeen.Load(int3(p, 0)).r;
                bool partly = s > 0.002 && s < 0.998;
                if (!partly)
                {
                    float n = _SgEdgeSeen.Load(int3(p + int2(1, 0), 0)).r + _SgEdgeSeen.Load(int3(p + int2(-1, 0), 0)).r +
                              _SgEdgeSeen.Load(int3(p + int2(0, 1), 0)).r + _SgEdgeSeen.Load(int3(p + int2(0, -1), 0)).r;
                    if ((s >= 0.998 && n >= 3.992) || (s <= 0.002 && n <= 0.008)) return own;
                }
                float4 seen = 0.0, hidden = 0.0;
                float ws = 0.0, wh = 0.0;
                [unroll] for (int y = -3; y <= 3; y++)
                    [unroll] for (int x = -3; x <= 3; x++)
                    {
                        int d2 = x * x + y * y;
                        if (d2 > 10) continue;
                        int2 q = p + int2(x, y);
                        float sq = _SgEdgeSeen.Load(int3(q, 0)).r;
                        float w = 1.0 / (1.0 + d2);
                        float4 c = _SgEdgeCopy.Load(int3(q, 0));
                        if (sq >= 0.998) { seen += c * w; ws += w; }
                        else if (sq <= 0.002) { hidden += c * w; wh += w; }
                    }
                if (ws <= 0.0 || wh <= 0.0) return own;
                return lerp(hidden / wh, seen / ws, saturate(s));
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertMaskAA
            #pragma fragment fragMaskAA
            #pragma target 4.5

            Texture2D<float4> _SgEdgeCopy;

            struct v2fMaskAA { float4 pos : SV_POSITION; };

            v2fMaskAA vertMaskAA(uint id : SV_VertexID)
            {
                v2fMaskAA o;
                float2 uv = float2((id << 1) & 2, id & 2);
                o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                return o;
            }

            float4 fragMaskAA(v2fMaskAA i) : SV_Target
            {
                int2 p = int2(i.pos.xy);
                float4 own = _SgEdgeCopy.Load(int3(p, 0));
                float self = step(0.5, _SgGameMask.Load(int3(p, 0)).r);
                float covered = 0.0, total = 0.0, nIn = 0.0, nOut = 0.0;
                float4 cIn = 0.0, cOut = 0.0;
                [unroll] for (int y = -2; y <= 2; y++)
                    [unroll] for (int x = -2; x <= 2; x++)
                    {
                        int d = abs(x) + abs(y);
                        if (d > 2) continue;
                        float w = d == 0 ? 4.0 : (d == 1 ? 2.0 : 1.0);
                        int2 q = p + int2(x, y);
                        float m = step(0.5, _SgGameMask.Load(int3(q, 0)).r);
                        float4 c = _SgEdgeCopy.Load(int3(q, 0));
                        covered += m * w;
                        total += w;
                        cIn += c * m * w;
                        nIn += m * w;
                        cOut += c * (1.0 - m) * w;
                        nOut += (1.0 - m) * w;
                    }
                if (nIn < 0.5 || nOut < 0.5) return own;
                float a = covered / total;
                float4 inside = cIn / nIn, outside = cOut / nOut;
                return self > 0.5 ? lerp(outside, own, a) : lerp(own, inside, a);
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragArmMask

            half4 fragArmMask(v2f i) : SV_Target { return 1; }
            ENDCG
        }

        CGINCLUDE
        sampler2D _SgArmMask, _SgMemColor;
        sampler2D_float _SgMemData, _SgMemDotDepth;
        sampler2D _SgMemSunMask;

        float4x4 _SgNowRays, _SgNowPlace, _SgMemRays, _SgMemPlace;
        float4 _SgMemInfo;
        float4 _SgMemHold;
        float4 _SgMemSize;
        #define MEM_FAR 2000.0
        #define MEM_NEAR 1.0

        struct v2fArmFuse { float4 pos : SV_POSITION; };
        struct MemOut { float4 colour : SV_Target0; float4 data : SV_Target1; };

        v2fArmFuse vertArmFuse(uint id : SV_VertexID)
        {
            v2fArmFuse o;
            float2 uv = float2((id << 1) & 2, id & 2);
            o.pos = float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
            return o;
        }

        float3 MemRay(float4x4 rays, float2 uv) { return rays[0].xyz + uv.x * rays[1].xyz + uv.y * rays[2].xyz; }

        bool MemPlaceOf(float4x4 rays, float4x4 place, float3 at, out float2 uv)
        {
            float3 d = at - rays[3].xyz;
            float deep = dot(d, place[2].xyz);
            uv = float2(0.0, 0.0);
            if (deep < 1e-4) return false;
            uv = float2(dot(d, place[0].xyz), dot(d, place[1].xyz)) / deep + float2(place[0].w, place[1].w);
            return uv.x >= 0.0 && uv.y >= 0.0 && uv.x <= 1.0 && uv.y <= 1.0;
        }

        bool MemSame(float2 a, float2 b) { return all(abs(a - b) < _SgMemSize.zw * 1.5); }

        bool MemLook(float3 ray, float2 uv, float deep, out float2 at, out float4 data, out float metres)
        {
            data = float4(0.0, -1.0, 0.0, 0.0);
            metres = 0.0;
            if (!MemPlaceOf(_SgMemRays, _SgMemPlace, ray * deep, at)) return false;
            data = tex2Dlod(_SgMemData, float4(at, 0, 0));
            if (data.y < 0.0) return false;
            float3 p = _SgMemRays[3].xyz + MemRay(_SgMemRays, at) * (data.x > 0.0 ? data.x : MEM_FAR);
            metres = dot(p, _SgNowPlace[2].xyz);
            float2 back;
            MemPlaceOf(_SgNowRays, _SgNowPlace, p, back);
            return metres > 0.05 && MemSame(back, uv);
        }

        bool MemFind(float2 uv, out float2 at, out float4 data, out float metres)
        {
            float3 ray = MemRay(_SgNowRays, uv);
            float2 nearest, farthest;
            MemPlaceOf(_SgMemRays, _SgMemPlace, ray * 0.9, nearest);
            MemPlaceOf(_SgMemRays, _SgMemPlace, ray * MEM_FAR, farthest);
            int steps = (int)clamp(ceil(length((nearest - farthest) / _SgMemSize.zw) / 3.0), 1.0, 40.0);
            at = float2(0.0, 0.0);
            data = float4(0.0, -1.0, 0.0, 0.0);
            metres = 0.0;
            bool found = false;
            [loop] for (int i = 0; i <= steps && !found; i++)
            {
                float deep = 1.0 / max((1.0 - (float)i / (float)steps) / 0.9, 1.0 / MEM_FAR), there;
                MemLook(ray, uv, deep, at, data, there);
                if (data.y >= 0.0 && there > 0.05) found = MemLook(ray, uv, there, at, data, metres);
            }
            if (data.x <= 0.0) metres = 0.0;
            return found;
        }

        float MemLuma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
        float MemSun(float2 uv) { return _SgMemInfo.w > 0.5 ? saturate(tex2Dlod(_SgMemSunMask, float4(uv, 0, 0)).r) : 0.0; }

        bool MemWorldAt(float2 uv, float metres)
        {
            if (metres > 0.0 && metres < MEM_NEAR) return false;
            float2 t = _ScopeLensCopy_TexelSize.xy * 3.0;
            [unroll] for (int k = 0; k < 4; k++)
            {
                float m = EyeMetres(uv + float2(k & 1 ? t.x : -t.x, k & 2 ? t.y : -t.y));
                if (m > 0.0 && m < MEM_NEAR) return false;
            }
            if (_ReticleInfo.y > 0.5)
            {
                float3 r = tex2Dlod(_ScopeLensReticle, float4(uv, 0, 0)).rgb;
                if (max(r.r, max(r.g, r.b)) > 0.01) return false;
            }
            return true;
        }

        float MemGlassMetres(float2 uv)
        {
            float raw = tex2Dlod(_SgMemDotDepth, float4(uv, 0, 0)).r;
            #if UNITY_REVERSED_Z
            if (raw <= 1e-7) return 0.0;
            #else
            if (raw >= 0.9999999) return 0.0;
            #endif
            return LinearEyeDepth(raw);
        }
        ENDCG

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertArmFuse
            #pragma fragment fragMemKeep
            #pragma target 4.5

            MemOut fragMemKeep(v2fArmFuse i)
            {
                float2 here = i.pos.xy * _SgMemSize.zw, uv = here;
                float4 old = float4(0.0, 0.0, 0.0, 0.0), data = float4(0.0, -1.0, 0.0, 0.0);
                bool seen = true;
                if (_SgMemInfo.z > 0.5)
                {

                    float2 at;
                    float metresOld, metresNow = EyeMetres(here);
                    float4 found;
                    bool known = false;
                    if (_SgMemInfo.z < 1.5)
                    {
                        [branch] if (MemWorldAt(here, metresNow))
                        {
                            known = MemLook(MemRay(_SgNowRays, here), here, metresNow > 0.0 ? metresNow : MEM_FAR, at, found, metresOld);
                            if (found.x <= 0.0) metresOld = 0.0;
                        }
                        else known = MemFind(here, at, found, metresOld);
                    }
                    if (known)
                    {
                        old = tex2Dlod(_SgMemColor, float4(at, 0, 0));
                        data = float4(metresOld, found.yzw);
                    }
                }
                else
                {
                    old = tex2Dlod(_SgMemColor, float4(here, 0, 0));
                    data = tex2Dlod(_SgMemData, float4(here, 0, 0));
                    float3 ray = MemRay(_SgMemRays, here);
                    float deep = data.y >= 0.0 && data.x > 0.0 ? data.x : MEM_FAR;
                    seen = MemPlaceOf(_SgNowRays, _SgNowPlace, _SgMemRays[3].xyz + ray * deep, uv);

                    if (seen && data.y >= 0.0)
                    {
                        float cover = EyeMetres(uv);
                        if (cover > 0.0 && cover < MEM_NEAR) seen = false;
                    }
                    [unroll] for (int n = 0; n < 2; n++)
                    {
                        if (!seen) continue;
                        float m = EyeMetres(uv);
                        float3 p = MemRay(_SgNowRays, uv) * (m > 0.0 ? m : MEM_FAR);
                        deep = max(dot(p - _SgMemRays[3].xyz, _SgMemPlace[2].xyz), 0.05);
                        seen = MemPlaceOf(_SgNowRays, _SgNowPlace, _SgMemRays[3].xyz + ray * deep, uv);
                    }
                }
                float metres = seen ? EyeMetres(uv) : 0.0;
                if (seen && _SgMemInfo.z < 0.5)
                {

                    float2 back;
                    seen = MemPlaceOf(_SgMemRays, _SgMemPlace, MemRay(_SgNowRays, uv) * (metres > 0.0 ? metres : MEM_FAR), back) && MemSame(back, here);
                }
                if (seen && MemWorldAt(uv, metres))
                {
                    float3 now = min(max(tex2Dlod(_ScopeLensCopy, float4(uv, 0, 1)).rgb, 0.0), 60000.0);
                    float brighter = 0.0;
                    if (data.y >= 0.0)
                    {
                        bool much = MemLuma(now) > MemLuma(old.rgb) * 1.5 + 0.1;
                        brighter = much ? data.w + _SgMemInfo.y : 0.0;
                        now = much && brighter < 0.15 ? old.rgb : lerp(old.rgb, now, 1.0 - exp(-_SgMemInfo.y / 0.05));
                    }
                    float deepOld = 0.0;
                    if (metres > 0.0)
                    {
                        float3 p = MemRay(_SgNowRays, uv) * metres;
                        deepOld = _SgMemInfo.z > 0.5 ? metres : max(dot(p - _SgMemRays[3].xyz, _SgMemPlace[2].xyz), 0.05);
                    }
                    old = float4(now, 0.0);
                    data = float4(deepOld, _SgMemInfo.x, MemSun(uv), brighter);
                }
                MemOut o;
                o.colour = old;
                o.data = data;
                return o;
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertArmFuse
            #pragma fragment fragMemFuse
            #pragma target 4.5

            MemOut fragMemFuse(v2fArmFuse i)
            {
                float2 uv = i.pos.xy * _ScopeLensCopy_TexelSize.xy, t = _ScopeLensCopy_TexelSize.xy * 3.0;
                MemOut o;
                o.colour = float4(tex2Dlod(_ScopeLensCopy, float4(uv, 0, 0)).rgb, 0.0);
                o.data = float4(EyeMetres(uv), MemSun(uv), 0.0, 1.0);

                float arm = 0.0, front = 0.0, pane = 0.0;
                [unroll] for (int y = -1; y <= 1; y++)
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 at = uv + float2(x, y) * t;
                        float a = tex2Dlod(_SgArmMask, float4(at, 0, 0)).r;
                        arm = max(arm, a);
                        if ((x + y) % 2 != 0) continue;
                        float glass = MemGlassMetres(at);
                        if (glass <= 0.0) continue;
                        pane = 1.0;
                        float there = EyeMetres(at);

                        if (there > 0.0 && there < glass + (a > 0.5 ? 0.005 : -0.015)) front = 1.0;
                    }
                [branch] if (pane > 0.5 && (front > 0.5 || arm > 0.5))
                {
                    float2 place;
                    float4 data;
                    float metres;
                    if (MemFind(uv, place, data, metres))
                    {
                        float2 hold = front > 0.5 ? _SgMemHold.xy : _SgMemHold.zw;
                        float w = 1.0 - saturate((_SgMemInfo.x - data.y - hold.x) / max(hold.y, 1e-3));
                        if (w > 0.0)
                        {
                            o.colour.rgb = lerp(o.colour.rgb, tex2Dlod(_SgMemColor, float4(place, 0, 0)).rgb, w);
                            o.data.xy = lerp(o.data.xy, float2(metres, data.z), w);
                        }
                    }
                }
                return o;
            }
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragUnused
            half4 fragUnused(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma vertex vertArmFuse
            #pragma fragment fragScopeHidden
            #pragma target 4.5

            sampler2D_float _SgSceneDepth;
            sampler2D _SgLensAlone;
            float _SgSceneIsCamera;

            struct HiddenOut { float4 colour : SV_Target0; float depth : SV_Depth; };

            HiddenOut fragScopeHidden(v2fArmFuse i)
            {
                float2 uv = i.pos.xy * _ScopeLensCopy_TexelSize.xy, t = _ScopeLensCopy_TexelSize.xy * 2.0;
                HiddenOut o;
                o.colour = float4(tex2Dlod(_ScopeLensCopy, float4(uv, 0, 0)).rgb, 0.0);
                if (_SgSceneIsCamera > 0.5)
                {
                    o.depth = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
                    return o;
                }
                o.depth = tex2Dlod(_SgSceneDepth, float4(uv, 0, 0)).r;
                float front = 0.0;
                [unroll] for (int k = 0; k < 5; k++)
                {
                    float2 at = uv + (k == 4 ? float2(0.0, 0.0) : float2(k & 1 ? t.x : -t.x, k & 2 ? t.y : -t.y));
                    float own = MemGlassMetres(at), raw = tex2Dlod(_SgSceneDepth, float4(at, 0, 0)).r;
                    #if UNITY_REVERSED_Z
                    bool some = raw > 1e-7;
                    #else
                    bool some = raw < 0.9999999;
                    #endif
                    if (own > 0.0 && some && LinearEyeDepth(raw) < own - 0.006) front = 1.0;
                }
                if (front > 0.5 && MemGlassMetres(uv) > 0.0)
                {
                    o.colour.rgb = tex2Dlod(_SgLensAlone, float4(uv, 0, 0)).rgb;
                    o.depth = tex2Dlod(_SgMemDotDepth, float4(uv, 0, 0)).r;
                }
                return o;
            }
            ENDCG
        }

        Pass
        {
            Cull Off
            ZWrite On
            ZTest Always
            ColorMask 0

            CGPROGRAM
            #pragma vertex vertReticleScene
            #pragma fragment fragReticleScene
            #pragma target 4.5

            float4 _SgReticleScene;

            float4 vertReticleScene(uint id : SV_VertexID) : SV_POSITION
            {
                float2 uv = float2((id << 1) & 2, id & 2);
                return float4(uv * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
            }

            float fragReticleScene(float4 pos : SV_POSITION) : SV_Depth
            {
                float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(pos.xy * _SgReticleScene.xy, 0, 0));
                float away = LinearEyeDepth(raw) + _SgReticleScene.z;
                return saturate((1.0 / away - _ZBufferParams.w) / _ZBufferParams.z);
            }
            ENDCG
        }
    }
    Fallback Off
}
