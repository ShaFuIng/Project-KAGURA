// Project KAGURA - EXP-HIFI-IDLE: Shader Graph Custom Function entry points (File mode).
// SG_HiFiIdleSpriteLit calls KgDeformVertex (Vertex Position) and KgShadeFragment (Base Color / Alpha).
#ifndef KAGURA_HIFI_IDLE_DEFORM_SG_INCLUDED
#define KAGURA_HIFI_IDLE_DEFORM_SG_INCLUDED

#include "HiFiIdleDeform.hlsl"

// Texture size from GetDimensions instead of *_TexelSize, so the material has no _TexelSize/_ST
// properties (those make URP's 2D SRP Batcher log a warning and disable batching).
float4 KgMaskTexelSize(UnityTexture2D Mask)
{
    uint w, h;
    Mask.tex.GetDimensions(w, h);
    return float4(1.0 / max(w, 1u), 1.0 / max(h, 1u), w, h);
}

void KgDeformVertex_float(float3 PositionOS, float2 UV, UnityTexture2D Mask, UnityTexture2D Weights, out float3 Out)
{
    float4 ts = KgMaskTexelSize(Mask);
    int2 tc = KgTexel(UV, ts);
    float4 m = LOAD_TEXTURE2D_LOD(Mask.tex, tc, 0);
    float4 wt = LOAD_TEXTURE2D_LOD(Weights.tex, tc, 0);
    Out = KgDeformPositionOS(PositionOS, UV, m, wt, ts);
}

void KgShadeFragment_float(float4 Color, float2 UV, float3 PositionWS, UnityTexture2D Mask, UnityTexture2D Weights, out float3 RGB, out float Alpha)
{
    float4 ts = KgMaskTexelSize(Mask);
    int2 tc = KgTexel(UV, ts);
    float4 m = LOAD_TEXTURE2D_LOD(Mask.tex, tc, 0);
    float4 wt = LOAD_TEXTURE2D_LOD(Weights.tex, tc, 0);
    float4 c = KgShade(KgApplyExpression(Color, UV), UV, PositionWS, m, wt, ts);
    RGB = c.rgb;
    Alpha = c.a;
}

#endif
