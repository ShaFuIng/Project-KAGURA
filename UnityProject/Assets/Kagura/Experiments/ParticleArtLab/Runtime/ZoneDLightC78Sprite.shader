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
Shader "Kagura/ZoneD/LightC78Sprite"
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

            // ---------- C78 ----------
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
                return c;
            }
            ENDHLSL
        }
    }
}
