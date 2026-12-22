// Per-material inputs + helpers for Kagura/Spikes/HiFiSpriteSway. Included once per pass.
#ifndef KAGURA_HIFI_SWAY_INPUT_INCLUDED
#define KAGURA_HIFI_SWAY_INPUT_INCLUDED

#include "KaguraHiFiSway.hlsl"

TEXTURE2D(_MotionMask);
SAMPLER(sampler_MotionMask);
float4 _MainTex_TexelSize;

// Keep identical in every pass (SRP Batcher layout rule).
CBUFFER_START(UnityPerMaterial)
    half4 _Color;
    float _PixelsPerUnit;
    float _SwayPhase;
    float _WindStrength;
    float _SwayAmplitudePx;
    float _WaveFrequency;
    float _UvDistortPx;
    float _VertexEnabled;
    float _UvEnabled;
    float _PixelSnap;
    float _DebugMask;
CBUFFER_END

float3 KaguraApplyVertexSway(float3 positionOS, float2 uv)
{
    float4 m = SAMPLE_TEXTURE2D_LOD(_MotionMask, sampler_MotionMask, uv, 0);
    float2 d = KaguraSwayOffsetPx(m.r, m.b, positionOS.y, _SwayPhase, _WindStrength,
                                  _SwayAmplitudePx * _VertexEnabled, _WaveFrequency);
    d = KaguraSnapPx(d, _PixelSnap);
    positionOS.xy += d / max(_PixelsPerUnit, 0.0001);
    return positionOS;
}

float2 KaguraDistortUv(float2 uv)
{
    float4 m = SAMPLE_TEXTURE2D(_MotionMask, sampler_MotionMask, uv);
    float2 o = KaguraUvDistortPx(m.g, m.b, uv, _MainTex_TexelSize, _SwayPhase, _WindStrength,
                                 _UvDistortPx * _UvEnabled);
    o = KaguraSnapPx(o, _PixelSnap);
    return uv + o * _MainTex_TexelSize.xy;
}

// Debug view: red = vertex weight, green = UV weight, blue = protected (weight 0).
half4 KaguraDebugMask(half4 color, float2 uv)
{
    float4 m = SAMPLE_TEXTURE2D(_MotionMask, sampler_MotionMask, uv);
    half protectedArea = (m.r + m.g) < 0.002 ? 0.8 : 0.0;
    half3 dbg = half3(m.r, m.g, protectedArea);
    color.rgb = lerp(color.rgb, dbg, 0.8 * saturate(_DebugMask) * step(0.01, color.a));
    return color;
}

#endif
