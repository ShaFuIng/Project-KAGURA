// DEPLOYED 2026-12-21 for the KAGURA final showcase (user approved the F01 C / F02 / F03 C / F04 C k .25 / F05 B peak .04 look; S3 f585
// blend residue = Accepted Known Issue - User Accepted). Maths unchanged from the full3 TEMP copy; only the shader name changed
// (was Kagura/Experiments/ZoneDFogStackSprite). Older "TEMP COPY ONLY" notes below describe the history of this file.
// Project KAGURA zone D fog stack F01 + F02 + F03 on the back layer (TEMP COPY ONLY, test only, NOT deployed, NOT approved).
// = the F01 fog shader (Kagura/Experiments/ZoneDFogF01Sprite, itself the formal C78 shader + F01 as the last step) plus, after F01:
//   F02 ground mist (two drifting layers: walkway rear-edge band + root mist), blended in display sRGB like F01:  c = c + (col02 - c) * a02
//   F03 light scattering in the fog: cool forest shafts (same direction as the C78 rays) + the three lanterns' warm halo, each scaled by the
//       fog alpha already at the pixel (F01 + F02: no fog -> no scattering), added in display sRGB with a soft roll-off c += add * (1 - c / 255)
//   masks: _F23Mask R = F02 weight, G = F03 weight, B 255 = protected (walkway rows >= 710, lantern / shrine / basin silhouettes)
//   all maths = tools/fogstack_model.py; every term is 0 when its strength is 0 (then the F01 shader result is returned unchanged).
// ------------------------------------------------------------------------------------------------------------------------------------
// Project KAGURA zone D F01 forest depth fog A / B / C / D (TEMP COPY ONLY, test only, NOT deployed, NOT approved).
// = the formal ZoneDLightC78Sprite shader (copied unchanged) plus ONE final step, the F01 depth fog, after C78 on the back layer only:
//   mask = _FogMask point at the art texel (R far weight, G mid weight, B 255 = protected: near cedars, lanterns, shrine, character band)
//   bank_d = .62 N((x + t vx)/sx, y/sy) + .38 N((x - t ux)/(.47 sx), (y + t uy)/(.55 sy))  (uint32 hash value noise, = tools/f01_fog_model.py)
//   a = min(T * aMax * sat(far (haze + (1-haze) ss(lo,hi,bank_far)) env_far(y) + kMid mid (mhaze + (1-mhaze) ss(bank_mid)) env_mid(y)), cap)
//   applied in display sRGB 0..255: f' = f + (fogColor - f) a ; T = 0 -> pixel untouched (bit-identical to C78).
//   t = fog clock (C# = C78 forest clock, holds while the wind is calm). Debug _FogB.z 1 = alpha grey, 2 = depth layers (R far G mid B protected).
//   _FogTintAll > 0 = COUNTER-EXAMPLE only: uniform alpha over the whole layer (the "grey wash" to avoid).
// --- formal C78 header ---
// Project KAGURA zone D approved light C78 (user approved 2026-12-20: forest C 100 %, added lantern warm light 78 %).
// = the L02 ABCD v002 shader (night D v003 + L01 lantern breathing + L02 D forest light / canopy cast, maths unchanged) plus ONE final
// step, C78, on the back layer only (character, tails, rain, leaves and the front layer are other renderers and are never touched):
//   art = continuous art px of the pixel (x right, y down, 1632x918); t = _C78Clock.x (forest clock, holds while calm), a = _C78Clock.y
//   (2 n_probe - 1, 0 while calm). _C78Field = the approved Codex render.py fields baked to float RGBA 816x459 (R n, G m, B receiver
//   mask, A preview cut-out weight), bilinear at uv = art / (1632, 918); n is shifted by 19 a grid px with mirror borders (cv2 reflect).
//   forest : shade = mask (gap .58 - .29), two cool rays; lantern j: halo / stone / wet / core terms of p = sat(.53 + .63 s_j),
//            g, h x lanternK (0.78). RGB order (the preview is BGR): forest light (.88, 1, 1.09) shade, glow (11, 23, 31) ray;
//            lantern + (1, .55, .17), lantern - (.29, .49, .64).
//   applied in DISPLAY sRGB 0..255 exactly as the preview: d = k (light f + glow); d /= 1 + max(d, 0) / max(255 - f, 1); f' = sat(f + d)
//   (f = sRGB of the linear colour; converted back to linear, so no double gamma). light = glow = 0 -> the pixel is returned untouched.
// Debug 6 = C78 fields (R .5 + forest shade, G ray glow / 40, B lantern glow / 80).
// D zone L02 ABCD v002 (TEMP COPY ONLY, not deployed, not approved). = EnvLightL02Sprite (run1, unchanged maths when the canopy
// cast is off) plus a canopy cast shadow with moving light gaps:
//   cp = _CastTex at the pixel (point): b receiver weight, a branch-group lag (0..1 -> 0.._CastDir.z s)
//   disp = _CastDir.xy * _CastAmp.z * (2n - 1) art px, n = the L02 wind gust phase at (wind time + lag, art x) (or _CastForce.x if >= 0);
//          0 when motion is off or the wind is calm (_CastWind.x < 0.5)
//   o, h = manual 4-tap bilinear of _CastTex r (occluder) and g (light gap) at (art px - disp)
//   shade (run1) -> cast: rgb *= lerp(1, clamp(1 - S*o*r, floor / shadeFactor, 1), smoothstep(0.0006, 0.004, max rgb)) -> cool (run1, x (1 - o*r) when the cast is on: the canopy
//   blocks the skylight) -> dapple: rgb = min(rgb*(1 + P*h*r*coolTint), max(rgb, cap)) -> wind flicker (run1) -> L01 gain.
// Debug 5 = cast (o, h, r) at the current displacement.
// D zone L02 forest light (TEMP COPY ONLY, not deployed, not approved). Base = the APPROVED D path (EnvLightNightSprite, run2,
// unchanged maths). L02 adds three switchable steps on the back layer, AFTER the night darkening and BEFORE the L01 lantern gain:
//   m = _L02Mask (linear, point, sprite UV): R cool sky-light weight, G canopy shade weight, B wind-flicker weight
//   1 shade : rgb *= 1 - on.y*amp.y*G
//   2 cool  : rgb = min(rgb * (1 + on.x*amp.x*R*coolTint), max(rgb, cap))
//   3 wind  : n = WindField gust phase (same noise / lag / period as LeafField.GustAt at this art x, time _L02Wind.x = LeafField.SimTime)
//             k = on.z*amp.z*B*(2n-1);  rgb = min(rgb*(1+k), max(rgb, cap))   (no moving UV, no per-frame noise)
// With all three off, or where R = G = B = 0, the pixel is bit-identical to EnvLightNightSprite. Debug 4 = L02 weights.
// D zone night A/B/C/D v003 (TEMP COPY ONLY, not deployed, not approved).
// = the L01 run3 shader (EnvLightL01Sprite, unchanged maths) plus ONE environment darkening step before the lantern gain:
//   e = night weight (linear, point-sampled R of _NightMask, painted-art aligned; 0 on lantern windows, warm light, wet cores,
//       basin water, rows >= 776 and dark pixels), rgb_env = rgb * (1 - _NightOn * e * (1 - _NightK))   (linear multiply)
//   then the L01 gain exactly as run3 on rgb_env. When e == 0 (or night off) the pixel is bit-identical to the L01 shader.
// --- original L01 header ---
// D zone environment light L01.
// = URP 17.3 "Universal Render Pipeline/2D/Sprite-Unlit-Default" (same blend, same vertex path, same CommonUnlitFragment)
// plus a per-pixel warm gain read from a point-sampled LINEAR weight mask in the sprite's own UV:
//   R window glow, G surround (lantern stone / roots / bark / pillar / steps), B wet-stone reflection, A lantern id (1/3, 2/3, 1).
//   g = (on.x*amp.x*R + on.y*amp.y*G + on.z*amp.z*B) * signal[id]      (signal in -1..1, replayable, set from C# each frame)
//   rgb' = min(rgb * (1 + g * tint), max(rgb, cap))                     (linear; never pushes a channel to a new clip)
// When g == 0 the fragment returns the unlit colour untouched (bit-identical to Sprite-Unlit-Default).
Shader "Kagura/ZoneD/FogStackSprite"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _L01Mask ("L01 weight mask (linear, point)", 2D) = "black" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        _L01Signal ("signal per lantern (x,y,z)", Vector) = (0,0,0,0)
        _L01Amp ("amplitude window / surround / wet (linear)", Vector) = (0,0,0,0)
        _L01On ("on window / surround / wet", Vector) = (0,0,0,0)
        _L01Tint ("warm tint", Color) = (1,0.74,0.46,1)
        _L01Cap ("no-new-clip cap (linear)", Float) = 0.98
        _L01Debug ("debug 0 off, 1 weights, 2 lantern id", Float) = 0
        _L01MaskShift ("TEST ONLY mask uv shift in art px", Vector) = (0,0,0,0)
        _NightMask ("night environment weight (linear, point, R)", 2D) = "black" {}
        _NightK ("night linear multiplier at weight 1", Float) = 1
        _NightOn ("night on", Float) = 0
        _L02Mask ("L02 forest weight mask (linear, point): R cool, G shade, B wind", 2D) = "black" {}
        _L02Amp ("L02 amplitude cool / shade / wind", Vector) = (0,0,0,0)
        _L02On ("L02 on cool / shade / wind", Vector) = (0,0,0,0)
        _L02CoolTint ("L02 cool tint", Color) = (0.70,0.86,1,1)
        _L02Wind ("L02 wind: x sim time, y gust period, z -sign(speed), w art width", Vector) = (0,5,1,1632)
        _L02MaskShift ("TEST ONLY L02 mask uv shift in art px", Vector) = (0,0,0,0)
        _CastTex ("canopy cast (linear, point): r occluder, g light gap, b receiver, a group lag", 2D) = "black" {}
        _CastAmp ("cast: x shadow depth, y dapple gain, z sway amplitude art px, w total-darkness floor", Vector) = (0,0,0,0)
        _CastOn ("cast on: x shadow, y dapple, z motion", Vector) = (0,0,0,0)
        _CastDir ("cast: xy sway direction (art px, y down), z max group lag s", Vector) = (-0.944,0.330,2.5,0)
        _CastWind ("cast: x 1 = wind blowing (speed != 0 and gust > 0)", Vector) = (1,0,0,0)
        _CastForce ("TEST ONLY: x forced gust phase n (< 0 = live); yz shift of the cast texture in art px", Vector) = (-1,0,0,0)
        _C78Field ("C78 forest fields (float RGBA 816x459: n, m, receiver mask, preview cut-out)", 2D) = "black" {}
        _C78On ("C78 on: x forest, y added lantern warm light", Vector) = (0,0,0,0)
        _C78K ("C78: x overall k (1 = C), y lantern k (0.78), z 1 = preview cut-outs", Vector) = (1,0.78,0,0)
        _C78Clock ("C78: x forest clock s, y a = 2 n_probe - 1", Vector) = (0,0,0,0)
        _FogMask ("F01 depth mask (linear, point): R far, G mid, B protected", 2D) = "black" {}
        _FogColor ("F01 fog colour, DISPLAY sRGB 0..1 (Vector: no linear conversion)", Vector) = (0.298,0.4,0.502,1)
        _FogA ("F01: x thickness T, y aMax, z far haze, w mid haze", Vector) = (0,0.92,0.22,0.18)
        _FogB ("F01: x kMid, y fog clock s, z debug, w cap", Vector) = (0.62,0,0,0.95)
        _FogFar1 ("F01 far: sx sy vx seed", Vector) = (340,90,6,11)
        _FogFar2 ("F01 far: ux uy lo hi", Vector) = (3.2,0.9,0.4,0.68)
        _FogMid1 ("F01 mid: sx sy vx seed", Vector) = (260,70,10,29)
        _FogMid2 ("F01 mid: ux uy lo hi", Vector) = (4.6,-1.1,0.42,0.72)
        _FogEnvF ("F01 far height envelope y0 y1 y2 y3", Vector) = (120,330,640,705)
        _FogEnvM ("F01 mid height envelope y0 y1 y2 y3", Vector) = (160,360,600,690)
        _FogTintAll ("F01 COUNTER-EXAMPLE uniform alpha (0 = off)", Float) = 0
        _F23Mask ("F02 / F03 mask (linear, point): R F02, G F03, B protected", 2D) = "black" {}
        _F02A ("F02: x strength, y cap, z debug (1 alpha, 2 F03 add), w unused", Vector) = (0,0.42,0,0)
        _F02Color ("F02 ground mist colour, DISPLAY sRGB 0..1", Vector) = (0.392,0.494,0.588,1)
        _F03A ("F03: x strength, y unused", Vector) = (0,0,0,0)
        _F03Cool ("F03 cool shaft sRGB levels at fog alpha 1", Vector) = (40,60,80,0)
        _F03Warm ("F03 lantern warm sRGB levels at fog alpha 1", Vector) = (150,95,45,0)
        _FSSignal ("lantern signals (x,y,z) for F03 (= _L01Signal)", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment L01Fragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            TEXTURE2D(_L01Mask);
            TEXTURE2D(_NightMask);
            TEXTURE2D(_L02Mask);
            TEXTURE2D(_CastTex);
            TEXTURE2D(_C78Field);
            TEXTURE2D(_FogMask);
            TEXTURE2D(_F23Mask);
            SamplerState c78_linear_mirror_sampler;
            SamplerState c78_linear_clamp_sampler;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _L01Signal;
                float4 _L01Amp;
                float4 _L01On;
                float4 _L01Tint;
                float _L01Cap;
                float _L01Debug;
                float4 _L01MaskShift;
                float4 _L01Mask_TexelSize;
                float _NightK;
                float _NightOn;
                float4 _L02Amp;
                float4 _L02On;
                float4 _L02CoolTint;
                float4 _L02Wind;
                float4 _L02MaskShift;
                float4 _L02Mask_TexelSize;
                float4 _CastAmp;
                float4 _CastOn;
                float4 _CastDir;
                float4 _CastWind;
                float4 _CastForce;
                float4 _CastTex_TexelSize;
                float4 _C78On;
                float4 _C78K;
                float4 _C78Clock;
                float4 _FogColor;
                float4 _FogA;
                float4 _FogB;
                float4 _FogFar1;
                float4 _FogFar2;
                float4 _FogMid1;
                float4 _FogMid2;
                float4 _FogEnvF;
                float4 _FogEnvM;
                float _FogTintAll;
                float4 _F02A;
                float4 _F02Color;
                float4 _F03A;
                float4 _F03Cool;
                float4 _F03Warm;
                float4 _FSSignal;
            CBUFFER_END

            // = WindField.GustExcess noise before the excess clamp (ParticleArtLab SakuraLabSettings.cs), 0..1
            float L02GustPhaseT(float t, float artX)
            {
                float lag = (artX / _L02Wind.w) * _L02Wind.y * 0.5 * _L02Wind.z;
                float u = (t + lag) / _L02Wind.y;
                float n = 0.5 + 0.5 * (0.65 * sin(6.28318530718 * u) + 0.35 * sin(6.28318530718 * u / 0.37 + 1.9));
                return n * n * (3.0 - 2.0 * n);
            }
            // art px (top-left origin, pixel centres at +0.5) -> texel of _CastTex, point fetch
            float4 CastTexel(float2 ij)
            {
                ij = clamp(ij, float2(0, 0), _CastTex_TexelSize.zw - 1.0);
                float2 uv = float2((ij.x + 0.5) * _CastTex_TexelSize.x, 1.0 - (ij.y + 0.5) * _CastTex_TexelSize.y);
                return SAMPLE_TEXTURE2D_LOD(_CastTex, sampler_PointClamp, uv, 0);
            }
            float2 CastBilinear(float2 p)
            {
                float2 q = p - 0.5; float2 i = floor(q); float2 f = q - i;
                float2 a = CastTexel(i).rg, b = CastTexel(i + float2(1, 0)).rg, c = CastTexel(i + float2(0, 1)).rg, d = CastTexel(i + float2(1, 1)).rg;
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }


            // ---------- F01 fog (= tools/f01_fog_model.py) ----------
            float F01Hash(float fi, float fj, float seed)
            {
                uint i = (uint)(int)fi, j = (uint)(int)fj, sd = (uint)(int)seed;
                uint h = i * 374761393u + j * 668265263u + sd * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h = h ^ (h >> 16);
                return (float)(h & 0xFFFFFFu) / 16777215.0;
            }
            float F01Noise(float u, float v, float seed)
            {
                float i0 = floor(u), j0 = floor(v); float fu = u - i0, fv = v - j0;
                fu = fu * fu * (3.0 - 2.0 * fu); fv = fv * fv * (3.0 - 2.0 * fv);
                float a = F01Hash(i0, j0, seed), b = F01Hash(i0 + 1, j0, seed), c = F01Hash(i0, j0 + 1, seed), d = F01Hash(i0 + 1, j0 + 1, seed);
                float ab = a + (b - a) * fu, cd = c + (d - c) * fu;
                return ab + (cd - ab) * fv;
            }
            float F01SS(float a, float b, float x) { float t = saturate((x - a) / (b - a)); return t * t * (3.0 - 2.0 * t); }
            float F01Env(float y, float4 e) { return F01SS(e.x, e.y, y) * (1.0 - F01SS(e.z, e.w, y)); }
            float F01Bank(float x, float y, float t, float4 p1, float4 p2)
            {
                float n1 = F01Noise((x + t * p1.z) / p1.x, y / p1.y, p1.w);
                float n2 = F01Noise((x - t * p2.x) / (0.47 * p1.x), (y + t * p2.y) / (0.55 * p1.y), p1.w + 7.0);
                return 0.62 * n1 + 0.38 * n2;
            }
            // returns fog alpha at the art texel centre; m = mask
            float F01Alpha(float2 px, float4 m)
            {
                if (m.b > 0.5) return 0.0;
                float t = _FogB.y, a = 0.0;
                if (m.r > 0) a += m.r * (_FogA.z + (1.0 - _FogA.z) * F01SS(_FogFar2.z, _FogFar2.w, F01Bank(px.x, px.y, t, _FogFar1, _FogFar2))) * F01Env(px.y, _FogEnvF);
                if (m.g > 0) a += _FogB.x * m.g * (_FogA.w + (1.0 - _FogA.w) * F01SS(_FogMid2.z, _FogMid2.w, F01Bank(px.x, px.y, t, _FogMid1, _FogMid2))) * F01Env(px.y, _FogEnvM);
                return min(saturate(a) * _FogA.y * _FogA.x, _FogB.w);
            }
            // ---------- C78 ----------
            // ---------- F02 / F03 (= tools/fogstack_model.py) ----------
            float FSBell(float z) { return exp(-z * z); }
            float FSFbm(float u, float v, float seed)
            {
                return 0.58 * F01Noise(u, v, seed) + 0.29 * F01Noise(2.03 * u + 1.7, 2.03 * v + 9.2, seed + 1.0) + 0.13 * F01Noise(4.07 * u + 5.3, 4.07 * v + 2.1, seed + 2.0);
            }
            float F02Alpha(float2 px, float w, float t)
            {
                float x = px.x, y = px.y;
                float n1 = FSFbm((x + 10.0 * t) / 180.0, y / 40.0, 41.0);
                float ye = 699.0 + 6.0 * sin(x * 0.009 + 0.46 * t) + 10.0 * (n1 - 0.5);
                float d1 = FSBell((y - ye) / 24.0) * F01SS(0.30, 0.70, n1);
                float n2 = FSFbm((x + 4.0 * t) / 260.0, y / 60.0 + 0.05 * t, 43.0);
                float yc = 652.0 + 16.0 * sin(x * 0.006 - 0.30 * t);
                float d2 = FSBell((y - yc) / 46.0) * F01SS(0.42, 0.78, n2);
                return min(w * (0.50 * d1 + 0.36 * d2) * _F02A.x, _F02A.y);
            }
            float3 F03Add(float2 px, float fogA, float w, float t)
            {
                float x = px.x, y = px.y;
                float u = x + 0.56 * y;
                float v = F01Noise((x - 3.0 * t) / 300.0, y / 300.0, 47.0);
                float r1 = (u - 927.0 - 14.0 * sin(0.31 * t)) / 78.0, r2 = (u - 530.0 - 9.0 * sin(0.23 * t + 1.0)) / 52.0, r3 = (u - 1262.0) / 70.0;
                float ray = FSBell(r1) + 0.70 * FSBell(r2) + 0.55 * FSBell(r3);
                ray *= F01SS(30.0, 110.0, y) * (1.0 - F01SS(560.0, 705.0, y)) * (0.65 + 0.45 * v);
                float warm = 0.0;
                [unroll] for (int j = 0; j < 3; j++)
                {
                    float cx = j == 0 ? 62.0 : (j == 1 ? 1012.0 : 1594.0);
                    float sg = j == 0 ? _FSSignal.x : (j == 1 ? _FSSignal.y : _FSSignal.z);
                    float p = saturate(0.53 + 0.63 * sg);
                    float ex = (x - cx) / (120.0 + 55.0 * p), ey = (y - 560.0) / 125.0;
                    warm += exp(-(ex * ex + ey * ey)) * (0.20 + 0.80 * p);
                }
                float k = _F03A.x * w * fogA;
                return k * (ray * _F03Cool.rgb + warm * _F03Warm.rgb);
            }
            float3 C78ToSRGB(float3 c) { c = max(c, 0.0); float3 lo = c * 12.92; float3 hi = 1.055 * pow(c, 1.0 / 2.4) - 0.055; return (c <= 0.0031308) ? lo : hi; }
            float3 C78ToLinear(float3 c) { float3 lo = c / 12.92; float3 hi = pow((c + 0.055) / 1.055, 2.4); return (c <= 0.04045) ? lo : hi; }
            void C78Terms(float2 art, out float3 light, out float3 glow, out float3 lglow)
            {
                float x = art.x, y = art.y, t = _C78Clock.x, a = _C78Clock.y;
                light = 0; glow = 0; lglow = 0;
                if (_C78On.x > 0.5)
                {
                    float2 uv = float2(x / 1632.0, 1.0 - y / 918.0);
                    float n = SAMPLE_TEXTURE2D_LOD(_C78Field, c78_linear_mirror_sampler, uv - float2(19.0 * a / 816.0, 0.0), 0).r;
                    float4 fm = SAMPLE_TEXTURE2D_LOD(_C78Field, c78_linear_clamp_sampler, uv, 0);
                    float mask = fm.b * (_C78K.z > 0.5 ? fm.a : 1.0);
                    float u = x + 0.56 * y + a * 55.0 + 16.0 * sin(y * 0.016 + t * 1.7);
                    float v = n + 0.22 * fm.g * sin(2.7 * t);
                    float gap = saturate((cos((u + v * 55.0) * 0.0155) + 0.38 + v * 0.51) * 1.45);
                    float shade = mask * (gap * 0.58 - 0.29);
                    float r1 = (u - 927.0 + v * 14.0) / 69.0, r2 = (u - 530.0 + v * 20.0) / 45.0;
                    float ray = (exp(-r1 * r1) + 0.73 * exp(-r2 * r2)) * saturate((505.0 - y) / 300.0) * saturate((y + 12.0) / 80.0) * (0.65 + 0.28 * v + 0.12 * a);
                    ray *= saturate((1000.0 - x) / 60.0);
                    light = float3(shade * 0.88, shade, shade * 1.09);
                    glow = float3(ray * 11.0, ray * 23.0, ray * 31.0);
                }
                if (_C78On.y > 0.5)
                {
                    float3 pos = float3(1.0, 0.55, 0.17), neg = float3(0.29, 0.49, 0.64);
                    [unroll] for (int j = 0; j < 3; j++)
                    {
                        float cx = j == 0 ? 62.0 : (j == 1 ? 1012.0 : 1594.0);
                        float sg = j == 0 ? _L01Signal.x : (j == 1 ? _L01Signal.y : _L01Signal.z);
                        float p = saturate(0.53 + 0.63 * sg);
                        float dx = x - cx, dy = y - 555.0;
                        float guard = (_C78K.z > 0.5 && j == 1) ? saturate((x - 906.0) / 41.0) : 1.0;
                        float hx = dx / (51.0 + 119.0 * p), hy = dy / (47.0 + 86.0 * p);
                        float halo = saturate(1.0 - hx * hx - hy * hy); halo = halo * halo * guard;
                        float sx = dx / (53.0 + 54.0 * p), sy = (dy - 63.0) / 115.0;
                        float stone = saturate(1.0 - sx * sx - sy * sy) * guard;
                        float wx = dx / (51.0 + 102.0 * p);
                        float wet = saturate(1.0 - wx * wx) * saturate((dy - 157.0) / 10.0) * saturate((234.0 - dy) / 9.0) * guard;
                        float mx = dx / 36.0, my = dy / 32.0; mx *= mx; my *= my;
                        float core = saturate(1.0 - mx * mx - my * my);
                        float g = (halo * 0.37 + stone * 0.48 + wet * 0.56 + core * 0.23) * sg * _C78K.y;
                        float h = (halo * (9.0 + 62.0 * p * p) + wet * (26.0 * p * p) + stone * 13.0 * p * p) * _C78K.y;
                        light += max(g, 0.0) * pos + min(g, 0.0) * neg;
                        lglow += h * pos;
                    }
                }
                light *= _C78K.x; glow *= _C78K.x; lglow *= _C78K.x;
            }
            float3 C78Apply(float3 lin, float2 art)
            {
                float3 light, glow, lglow;
                C78Terms(art, light, glow, lglow);
                glow += lglow;
                if (all(light == 0.0) && all(glow == 0.0)) return lin;
                float3 f = C78ToSRGB(lin) * 255.0;
                float3 d = light * f + glow;
                float3 room = max(255.0 - f, 1.0);
                d = d / (1.0 + max(d, 0.0) / room);
                return C78ToLinear(clamp(f + d, 0.0, 255.0) / 255.0);
            }
            float L02GustPhase(float artX)
            {
                float lag = (artX / _L02Wind.w) * _L02Wind.y * 0.5 * _L02Wind.z;
                float u = (_L02Wind.x + lag) / _L02Wind.y;
                float n = 0.5 + 0.5 * (0.65 * sin(6.28318530718 * u) + 0.35 * sin(6.28318530718 * u / 0.37 + 1.9));
                return n * n * (3.0 - 2.0 * n);
            }

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color *_Color * unity_SpriteColor;
                return o;
            }

            half4 L01Fragment(Varyings input) : SV_Target
            {
                half4 c = CommonUnlitFragment(input, input.color);
                float e = SAMPLE_TEXTURE2D(_NightMask, sampler_PointClamp, input.uv).r;
                if (_L01Debug > 2.5 && _L01Debug < 3.5) return half4(e > 0 ? 1 : 0, e, 0, 1);
                if (_NightOn > 0.5 && e > 0) c.rgb = (half3)((float3)c.rgb * (1.0 - e * (1.0 - _NightK)));
                float4 f2 = SAMPLE_TEXTURE2D(_L02Mask, sampler_PointClamp, input.uv + _L02MaskShift.xy * _L02Mask_TexelSize.xy);
                if (_L01Debug > 3.5 && _L01Debug < 4.5) return half4(f2.r, f2.g, f2.b, 1);
                // ---- canopy cast: receiver + lag at the pixel, occluder / light gap at the wind-displaced position ----
                bool castOn = _CastOn.x > 0.5 || _CastOn.y > 0.5;
                float o = 0, hd = 0, rcv = 0;
                float2 art = float2(input.uv.x * _CastTex_TexelSize.z, (1.0 - input.uv.y) * _CastTex_TexelSize.w);
                if (castOn)
                {
                    float4 cp = CastTexel(floor(art));
                    rcv = cp.b;
                    float2 disp = float2(0, 0);
                    if (_CastOn.z > 0.5 && _CastWind.x > 0.5)
                    {
                        float n = _CastForce.x >= 0 ? _CastForce.x : L02GustPhaseT(_L02Wind.x + cp.a * _CastDir.z, art.x);
                        disp = _CastDir.xy * _CastAmp.z * (2.0 * n - 1.0);
                    }
                    if (rcv > 0) { float2 oh = CastBilinear(art - disp - _CastForce.yz); o = oh.x; hd = oh.y; }
                    if (_L01Debug > 4.5 && _L01Debug < 5.5) return half4(o, hd, rcv, 1);
                }
                float shf = 1.0;
                if (_L02On.y > 0.5 && f2.g > 0) { c.rgb = (half3)((float3)c.rgb * (1.0 - _L02Amp.y * f2.g)); shf = 1.0 - _L02Amp.y * f2.g; }
                if (_CastOn.x > 0.5 && o * rcv > 0)
                {
                    float cm = min(max(1.0 - _CastAmp.x * o * rcv, _CastAmp.w / max(shf, 1e-4)), 1.0);
                    // run2 near-black guard (run1 T1: 1-2 bark-crevice px of sRGB 1-2 went to pure black under the cast):
                    // fade the cast out on pixels whose brightest channel is below linear 0.004 (sRGB ~12); no effect above it
                    float pk = max((float)c.r, max((float)c.g, (float)c.b));
                    cm = lerp(1.0, cm, smoothstep(0.0006, 0.004, pk));
                    c.rgb = (half3)((float3)c.rgb * cm);
                }
                if (_L02On.x > 0.5 && f2.r > 0)
                {
                    if (_CastOn.x > 0.5)
                    {
                        float3 cl = (float3)c.rgb * (1.0 + _L02Amp.x * f2.r * (1.0 - o * rcv) * _L02CoolTint.rgb);
                        c.rgb = (half3)min(cl, max((float3)c.rgb, _L01Cap.xxx));
                    }
                    else
                    {
                        float3 cl = (float3)c.rgb * (1.0 + _L02Amp.x * f2.r * _L02CoolTint.rgb);
                        c.rgb = (half3)min(cl, max((float3)c.rgb, _L01Cap.xxx));
                    }
                }
                if (_CastOn.y > 0.5 && hd * rcv > 0)
                {
                    float3 cd = (float3)c.rgb * (1.0 + _CastAmp.y * hd * rcv * _L02CoolTint.rgb);
                    c.rgb = (half3)min(cd, max((float3)c.rgb, _L01Cap.xxx));
                }
                if (_L02On.z > 0.5 && f2.b > 0 && _CastWind.x > 0.5)
                {
                    float k = _L02Amp.z * f2.b * (2.0 * L02GustPhase(input.uv.x * _L02Wind.w) - 1.0);
                    float3 cw = (float3)c.rgb * (1.0 + k);
                    c.rgb = (half3)min(cw, max((float3)c.rgb, _L01Cap.xxx));
                }
                float2 muv = input.uv + _L01MaskShift.xy * _L01Mask_TexelSize.xy;
                float4 m = SAMPLE_TEXTURE2D(_L01Mask, sampler_PointClamp, muv);
                int id = (int)round(m.a * 3.0);
                if (_L01Debug > 0.5 && _L01Debug < 2.5)
                {
                    if (_L01Debug < 1.5) return half4(m.r > 0 ? 1 : 0, m.g > 0 ? 1 : 0, m.b > 0 ? 1 : 0, 1);
                    return half4(id == 1 ? 1 : 0, id == 2 ? 1 : 0, id == 3 ? 1 : 0, 1);
                }
                if (_L01Debug > 5.5)
                {
                    float3 dl, dg, dlg; C78Terms(art, dl, dg, dlg);
                    return half4(saturate(0.5 + dl.g), saturate(dg.b / 40.0), saturate(dlg.r / 80.0), 1);
                }
                if (id >= 1)
                {
                    float s = id == 1 ? _L01Signal.x : (id == 2 ? _L01Signal.y : _L01Signal.z);
                    float g = (_L01On.x * _L01Amp.x * m.r + _L01On.y * _L01Amp.y * m.g + _L01On.z * _L01Amp.z * m.b) * s;
                    if (g != 0)
                    {
                        float3 lit = c.rgb * (1.0 + g * _L01Tint.rgb);
                        c.rgb = (half3)min(lit, max((float3)c.rgb, _L01Cap.xxx));
                    }
                }
                if (_C78On.x > 0.5 || _C78On.y > 0.5) c.rgb = (half3)C78Apply((float3)c.rgb, art);
                // ---- F01 depth fog, then F02 ground mist and F03 scattering (after C78); all strengths 0 and no debug -> untouched ----
                if (_FogA.x > 0 || _FogB.z > 0.5 || _FogTintAll > 0 || _F02A.x > 0 || _F03A.x > 0 || _F02A.z > 0.5)
                {
                    float2 fpx = floor(float2(input.uv.x * 1632.0, (1.0 - input.uv.y) * 918.0)) + 0.5;
                    float2 fuv = float2(fpx.x / 1632.0, 1.0 - fpx.y / 918.0);
                    float4 fm = SAMPLE_TEXTURE2D_LOD(_FogMask, sampler_PointClamp, fuv, 0);
                    if (_FogB.z > 1.5) return half4(fm.r, fm.g, fm.b > 0.5 ? 1 : 0, 1);
                    float fa = _FogTintAll > 0 ? _FogTintAll : (_FogA.x > 0 || _FogB.z > 0.5 || _F03A.x > 0 ? F01Alpha(fpx, fm) : 0.0);
                    if (_FogB.z > 0.5) return half4(fa, fa, fa, 1);
                    float4 m23 = SAMPLE_TEXTURE2D_LOD(_F23Mask, sampler_PointClamp, fuv, 0);
                    float a2 = (_F02A.x > 0 && m23.r > 0) ? F02Alpha(fpx, m23.r, _FogB.y) : 0.0;
                    float3 add = (_F03A.x > 0 && m23.g > 0 && fa + a2 > 0) ? F03Add(fpx, fa + a2, m23.g, _FogB.y) : float3(0, 0, 0);
                    if (_F02A.z > 0.5 && _F02A.z < 1.5) return half4(a2, a2, a2, 1);
                    if (_F02A.z > 1.5) return half4(saturate(add / 255.0), 1);
                    if (fa > 0 || a2 > 0 || any(add > 0))
                    {
                        float3 fs = C78ToSRGB((float3)c.rgb) * 255.0;
                        if (fa > 0) fs = fs + (_FogColor.rgb * 255.0 - fs) * fa;
                        if (a2 > 0) fs = fs + (_F02Color.rgb * 255.0 - fs) * a2;
                        if (any(add > 0)) fs = fs + add * saturate(1.0 - fs / 255.0);
                        c.rgb = (half3)C78ToLinear(saturate(fs / 255.0));
                    }
                }
                return c;
            }
            ENDHLSL
        }
    }
}
