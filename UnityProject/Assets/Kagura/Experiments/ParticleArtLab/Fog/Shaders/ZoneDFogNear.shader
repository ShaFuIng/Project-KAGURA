// DEPLOYED 2026-12-21 for the KAGURA final showcase (user approved the F01 C / F02 / F03 C / F04 C k .25 / F05 B peak .04 look; S3 f585
// blend residue = Accepted Known Issue - User Accepted). Maths unchanged from the full3 TEMP copy; only the shader name changed
// (was Kagura/Experiments/ZoneDFogNear). Older "TEMP COPY ONLY" notes below describe the history of this file.
// Project KAGURA zone D near fog F04 (fog flowing in front of the cedars, lanterns, character, tails and walkway) and F05 (thin camera
// mist) - TEMP COPY ONLY, test only, NOT deployed, NOT approved.
// Drawn on a sprite that uses the zone D back-layer art sprite only for its bounds / uv (uv -> art px, top-left origin, the same mapping
// as the back layer); the texture colour is never used. Sorted in FRONT of the scene renderers (F04) / of everything (F05).
// Output = fog colour (display sRGB -> linear) with alpha a, blended SrcAlpha / OneMinusSrcAlpha by the pipeline: nothing else in the
// picture is scaled, blurred or masked. The fog density is a function of (art x, art y, fog clock) only: it never reads the character.
//   F04 (_NearMode 4): low fog (rolls along the walkway / feet / hem / tail tips, gathers and disperses, clear stretches) + intermittent
//       higher wisps (waist, trunk faces). a = min(k * density, cap); colour = cool grey warmed near each lantern by its breathing signal.
//   F05 (_NearMode 5): three soft mist events per 45 s cycle crossing right -> left (with the wind), with clear gaps between them.
//       a = peak * shape; colour = lighter cool grey, warm near the lanterns, cooler toward the upper right (forest light).
//   _NearA: x strength (F04 k / F05 peak), y cap, z fog clock s, w debug (1 = alpha grey opaque, 2 = premultiplied colour opaque)
// All maths = tools/fogstack_model.py.
Shader "Kagura/ZoneD/FogNear"
{
    Properties
    {
        [HideInInspector] _MainTex ("Sprite (bounds / uv only)", 2D) = "white" {}
        _NearMode ("4 = F04 near fog, 5 = F05 camera mist", Float) = 4
        _NearA ("x strength, y cap, z fog clock, w debug", Vector) = (0,0.6,0,0)
        _NearRgb ("base colour, DISPLAY sRGB 0..1", Vector) = (0.345,0.424,0.502,1)
        _NearWarm ("lantern warm colour, DISPLAY sRGB 0..1", Vector) = (1,0.69,0.408,1)
        _NearSig ("lantern signals x,y,z", Vector) = (0,0,0,0)
        _NearTintAll ("COUNTER-EXAMPLE uniform alpha (0 = off)", Float) = 0
    }
    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex NearVertex
            #pragma fragment NearFragment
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

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _NearMode;
                float4 _NearA;
                float4 _NearRgb;
                float4 _NearWarm;
                float4 _NearSig;
                float _NearTintAll;
            CBUFFER_END

            float NHash(float fi, float fj, float seed)
            {
                uint i = (uint)(int)fi, j = (uint)(int)fj, sd = (uint)(int)seed;
                uint h = i * 374761393u + j * 668265263u + sd * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h = h ^ (h >> 16);
                return (float)(h & 0xFFFFFFu) / 16777215.0;
            }
            float NNoise(float u, float v, float seed)
            {
                float i0 = floor(u), j0 = floor(v); float fu = u - i0, fv = v - j0;
                fu = fu * fu * (3.0 - 2.0 * fu); fv = fv * fv * (3.0 - 2.0 * fv);
                float a = NHash(i0, j0, seed), b = NHash(i0 + 1, j0, seed), c = NHash(i0, j0 + 1, seed), d = NHash(i0 + 1, j0 + 1, seed);
                float ab = a + (b - a) * fu, cd = c + (d - c) * fu;
                return ab + (cd - ab) * fv;
            }
            float NSS(float a, float b, float x) { float t = saturate((x - a) / (b - a)); return t * t * (3.0 - 2.0 * t); }
            float NBell(float z) { return exp(-z * z); }
            float NFbm(float u, float v, float seed)
            {
                return 0.58 * NNoise(u, v, seed) + 0.29 * NNoise(2.03 * u + 1.7, 2.03 * v + 9.2, seed + 1.0) + 0.13 * NNoise(4.07 * u + 5.3, 4.07 * v + 2.1, seed + 2.0);
            }
            float3 NToLinear(float3 c) { float3 lo = c / 12.92; float3 hi = pow((c + 0.055) / 1.055, 2.4); return (c <= 0.04045) ? lo : hi; }
            float LanternP(int j) { float sg = j == 0 ? _NearSig.x : (j == 1 ? _NearSig.y : _NearSig.z); return saturate(0.53 + 0.63 * sg); }

            // ---------- F04 ----------
            float F04HL(float y) { float up = pow(NSS(490.0, 750.0, y), 1.8); return up * (1.0 - 0.5 * NSS(790.0, 900.0, y)); }
            float2 NRot(float x, float y, float a) { float c = cos(a), sn = sin(a); return float2(c * x - sn * y, sn * x + c * y); }   // breaks the value-noise grid axes
            float F04Density(float x, float y, float t)
            {
                float wx = 70.0 * (NNoise(x / 320.0 + 0.05 * t, y / 140.0, 61.0) - 0.5);
                float wy = 22.0 * (NNoise(x / 200.0 + 0.07 * t, y / 90.0, 66.0) - 0.5);                 // vertical warp: local curling
                float bank = NSS(0.28, 0.66, NNoise((x + 26.0 * t) / 560.0, 0.035 * t, 69.0));      // gathers / disperses: clear stretches
                float2 q = NRot(x + wx + 24.0 * t, y - 3.0 * t + wy, 0.18);
                float nl = NFbm(q.x / 170.0, q.y / 56.0, 63.0);
                float dl = NSS(0.44, 0.66, nl) * (0.12 + 0.88 * bank) * F04HL(y);
                float gate = NSS(0.30, 0.54, NNoise((x + 34.0 * t) / 480.0, t * 0.05, 65.0));        // intermittent higher wisps
                float yc = 620.0 + 45.0 * sin(x / 260.0 + 0.21 * t);
                float2 q2 = NRot(x + 1.6 * wx + 34.0 * t, y + 4.0 * t + 1.5 * wy, -0.22);
                float nh = NFbm(q2.x / 150.0, q2.y / 52.0, 67.0);
                float dh = 0.90 * NBell((y - yc) / 70.0) * NSS(0.38, 0.70, nh) * gate;
                return max(dl, dh) + 0.25 * min(dl, dh);
            }
            float3 F04Rgb(float x, float y)
            {
                float w = 0.0;
                [unroll] for (int j = 0; j < 3; j++)
                {
                    float cx = j == 0 ? 62.0 : (j == 1 ? 1012.0 : 1594.0);
                    float ex = (x - cx) / 150.0, ey = (y - 600.0) / 140.0;
                    w += exp(-(ex * ex + ey * ey)) * (0.25 + 0.75 * LanternP(j));
                }
                w = clamp(w * 0.55, 0.0, 0.6);
                return _NearRgb.rgb * (1.0 - w) + _NearWarm.rgb * w;
            }
            // ---------- F05 ----------
            float F05Event(float x, float y, float t, float tc, float t0, float dur, float cy, float ry, float rx, float seed)
            {
                float s = (tc - t0) / dur;
                if (s < -0.05 || s > 1.05) return 0.0;
                float cx = (1632.0 + rx) - s * (1632.0 + 2.0 * rx);
                float n = NFbm((x + 40.0 * t) / 380.0, y / 220.0, seed);
                float ex = (x - cx) / rx, ey = (y - cy + 40.0 * (n - 0.5)) / ry;
                float r = sqrt(ex * ex + ey * ey);
                return NSS(1.0, 0.25, r + 0.35 * (n - 0.5)) * (0.55 + 0.45 * n);
            }
            float F05Shape(float x, float y, float t)
            {
                float tc = t - 45.0 * floor(t / 45.0);
                float a = F05Event(x, y, t, tc, 2.0, 13.0, 640.0, 230.0, 430.0, 71.0);
                a = max(a, F05Event(x, y, t, tc, 17.5, 12.0, 300.0, 200.0, 470.0, 74.0));
                a = max(a, F05Event(x, y, t, tc, 32.0, 11.0, 500.0, 210.0, 400.0, 77.0));
                return a;
            }
            float3 F05Rgb(float x, float y)
            {
                float w = 0.0;
                [unroll] for (int j = 0; j < 3; j++)
                {
                    float cx = j == 0 ? 62.0 : (j == 1 ? 1012.0 : 1594.0);
                    float ex = (x - cx) / 230.0, ey = (y - 580.0) / 200.0;
                    w += exp(-(ex * ex + ey * ey)) * (0.25 + 0.75 * LanternP(j));
                }
                w = clamp(w * 0.45, 0.0, 0.5);
                float c = NSS(500.0, 80.0, y) * NSS(500.0, 1300.0, x) * 0.35;
                float3 cool = float3(150.0, 178.0, 205.0) / 255.0;
                return _NearRgb.rgb * (1.0 - w - c) + _NearWarm.rgb * w + cool * c;
            }

            Varyings NearVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }
            half4 NearFragment(Varyings input) : SV_Target
            {
                float2 px = floor(float2(input.uv.x * 1632.0, (1.0 - input.uv.y) * 918.0)) + 0.5;   // art texel centre (pixel-art grid)
                float t = _NearA.z, a = 0.0; float3 rgb;
                if (_NearMode < 4.5) { a = min(_NearA.x * F04Density(px.x, px.y, t), _NearA.y); rgb = F04Rgb(px.x, px.y); }
                else { a = min(_NearA.x * F05Shape(px.x, px.y, t), _NearA.y); rgb = F05Rgb(px.x, px.y); }
                if (_NearTintAll > 0) a = _NearTintAll;
                float3 lin = NToLinear(saturate(rgb));
                if (_NearA.w > 0.5 && _NearA.w < 1.5) return half4(a, a, a, 1);
                if (_NearA.w > 1.5) return half4(lin * a, 1);
                return half4(lin, a);
            }
            ENDHLSL
        }
    }
}
