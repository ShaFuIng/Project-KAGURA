// Project KAGURA - High-fidelity Sprite Animation spike.
// Shared sway math (pure functions, no resource declarations) so the same code can be
// called from this HLSL shader and from a Shader Graph Custom Function node.
#ifndef KAGURA_HIFI_SWAY_INCLUDED
#define KAGURA_HIFI_SWAY_INCLUDED

#define KAGURA_TAU 6.28318530718

// Vertex sway offset in texture pixels.
// weight      : motion mask R (0 = protected, 1 = free tip)
// phaseOffset : motion mask B (per-part rhythm, in cycles)
// heightOS    : object-space height, adds a travelling-wave lag from root to tip
// swayPhase   : accumulated phase in cycles (time * speed integrated on the CPU, so
//               changing the speed slider never makes the motion jump)
float2 KaguraSwayOffsetPx(float weight, float phaseOffset, float heightOS, float swayPhase,
                          float wind, float amplitudePx, float waveFrequency)
{
    float p = (swayPhase + phaseOffset) * KAGURA_TAU + heightOS * waveFrequency;
    float sway = sin(p) * 0.65 + sin(p * 2.13 + 1.7) * 0.25;
    float gust = wind * (0.8 + 0.2 * sin((swayPhase * 0.5 + phaseOffset) * KAGURA_TAU));
    float dx = weight * amplitudePx * (sway + gust);
    float dy = -abs(dx) * 0.3 * weight; // tips rise/fall on an arc instead of sliding
    return float2(dx, dy);
}

// Fragment UV offset in texture pixels (fine flutter on strands / tassel threads).
float2 KaguraUvDistortPx(float weight, float phaseOffset, float2 uv, float4 texelSize,
                         float swayPhase, float wind, float distortPx)
{
    float2 px = uv * texelSize.zw;
    float t = (swayPhase * 1.7 + phaseOffset) * KAGURA_TAU;
    float ox = sin(px.y * 0.21 + t) + wind * 0.6;
    float oy = cos(px.x * 0.17 + t * 0.8) * 0.35;
    return float2(ox, oy) * distortPx * weight;
}

// snap = 1 keeps offsets on whole source pixels (pixel-art friendly), 0 = smooth.
float2 KaguraSnapPx(float2 offsetPx, float snap)
{
    return lerp(offsetPx, round(offsetPx), snap);
}

#endif // KAGURA_HIFI_SWAY_INCLUDED
