// Project KAGURA - EXP-HIFI-IDLE: mask-driven region skinning for a single hi-res sprite.
// Shared by the Shader Graph (Custom Function, File mode) and the HLSL reference shader.
//
// Part mask (RGBA8, linear, point): R = own part id, G = neighbour B id, B = neighbour C id,
// Part weights (RGBA8, linear, point): R = weight of B, G = weight of C, B = neighbour D id, A = weight of D
//   (own weight = 1 - R - G - A),
//   A = distance to the nearest protected part in px (clamped 255).
// Driver data per part id (set from C# every frame, texture pixels, bottom-left origin):
//   _KgDrvA[id] = (base.xy, flex.xy)     rigid offset + offset scaled by the root->tip weight f
//   _KgDrvB[id] = (root.xy, tip.xy)
//   _KgDrvC[id] = (angle rad, micro wave px, mode 0 static / 1 rigid / 2 flex, phase)
// Static parts (feet, umbrella, grip hand) have mode 0 and the mask baker blends every vertex within
// 12 px of them fully to the static part, so triangles that touch a static pixel never move.
#ifndef KAGURA_HIFI_IDLE_DEFORM_INCLUDED
#define KAGURA_HIFI_IDLE_DEFORM_INCLUDED

#define KG_MAX_PARTS 48
#define KG_TAU 6.28318530718

float4 _KgDrvA[KG_MAX_PARTS];
float4 _KgDrvB[KG_MAX_PARTS];
float4 _KgDrvC[KG_MAX_PARTS];
float4 _KgGlobal;      // x = pixels per unit, y = pixel snap (0/1), z = micro wave phase (cycles), w = unused
float4 _KgSway;        // x = body sway px at full height, y = hip line px, z = 1/(top - hip)
// Per renderer (MaterialPropertyBlock):
float _KgIntensity;    // 0 = original sprite, 1 = full effect
float4 _KgClip;        // x = world split x, y = side (+1 keep right, -1 keep left, 0 off)
float _KgDebug;        // 0 off, 1 motion heat map, 2 part regions

// ---- V3 expression layer (local texture replacement at the original F01 UV) -------------------
// _KgExprMask : full-canvas RGB mask of the active set (blink: R left eye, G right eye; spirit v005:
//               R left eye + brow, G right eye, B mouth). Point, linear.
// _KgExprAtlas: crops of every expression frame (F01 RGB, padding 2 px). Uses its own filter, like _MainTex.
// _KgExprRectN: crop rect of channel N in F01 texture px (bottom-left origin): x, y, w, h.
// _KgExprPosN : bottom-left of the current frame's crop for channel N in the atlas (x, y), z = enabled.
TEXTURE2D(_KgExprMask);
TEXTURE2D(_KgExprAtlas);
SAMPLER(sampler_KgExprAtlas);
float _KgExprOn;
float4 _KgExprAtlasTexel;
float4 _KgExprRect0, _KgExprRect1, _KgExprRect2;
float4 _KgExprPos0, _KgExprPos1, _KgExprPos2;

float3 KgExprChannel(float3 c, float2 px, float m, float4 rect, float4 pos)
{
    if (m <= 0.0 || pos.z < 0.5) return c;
    // Same sub-texel position as the base sample, so filtering matches the original exactly.
    float2 a = pos.xy + (px - rect.xy);
    float4 p = SAMPLE_TEXTURE2D_LOD(_KgExprAtlas, sampler_KgExprAtlas, a * _KgExprAtlasTexel.xy, 0);
    return lerp(c, p.rgb, m);
}

// Replaces RGB inside the expression mask; alpha always stays the original F01 alpha.
float4 KgApplyExpression(float4 color, float2 uv)
{
    if (_KgExprOn < 0.5) return color;
    uint w, h;
    _KgExprMask.GetDimensions(w, h);
    float2 px = uv * float2(w, h);
    int2 tc = clamp((int2)floor(px), int2(0, 0), int2(w, h) - 1);
    float4 m = LOAD_TEXTURE2D_LOD(_KgExprMask, tc, 0);
    color.rgb = KgExprChannel(color.rgb, px, m.r, _KgExprRect0, _KgExprPos0);
    color.rgb = KgExprChannel(color.rgb, px, m.g, _KgExprRect1, _KgExprPos1);
    color.rgb = KgExprChannel(color.rgb, px, m.b, _KgExprRect2, _KgExprPos2);
    return color;
}

float KgFlexWeight(float mode, float4 rootTip, float2 px)
{
    if (mode < 1.5) return 1.0;
    float2 ax = rootTip.zw - rootTip.xy;
    float t = saturate(dot(px - rootTip.xy, ax) / max(dot(ax, ax), 1e-4));
    return pow(t, 1.3);
}

float2 KgDriverDisplacePx(int id, float2 px)
{
    float4 A = _KgDrvA[id];
    float4 B = _KgDrvB[id];
    float4 C = _KgDrvC[id];
    if (C.z < 0.5) return float2(0.0, 0.0);
    float f = KgFlexWeight(C.z, B, px);
    float2 d = A.xy + A.zw * f;
    // Slow weight shift: feet fixed, sway grows from the hips to the head (static parts returned above).
    // Rigid parts (head, neck...) take the sway of their root height so they translate without shear.
    float swayY = C.z < 1.5 ? 0.5 * (B.y + B.w) : px.y;
    d.x += _KgSway.x * saturate((swayY - _KgSway.y) * _KgSway.z);
    float ang = C.x * f;
    float2 r = px - B.xy;
    float s = sin(ang), c = cos(ang);
    d += float2(c * r.x - s * r.y, s * r.x + c * r.y) - r;
    // Fine travelling wave root -> tip (air flow), only on flexible parts with micro amplitude.
    float w = sin((_KgGlobal.z + C.w) * KG_TAU - f * 3.0);
    float k = C.y * f * f;
    d += float2(k * w, -0.25 * abs(k * w));
    return d;
}

// mask: raw texel (0..1). Returns displacement in texture pixels.
float2 KgDisplacePx(float2 px, float4 mask, float4 wts)
{
    int a = (int)round(mask.r * 255.0);
    int b = (int)round(mask.g * 255.0);
    int c = (int)round(mask.b * 255.0);
    int e = (int)round(wts.b * 255.0);
    float wb = wts.r, wc = wts.g, we = wts.a;
    float2 d = KgDriverDisplacePx(a, px) * (1.0 - wb - wc - we);
    if (wb > 0.0) d += KgDriverDisplacePx(b, px) * wb;
    if (wc > 0.0) d += KgDriverDisplacePx(c, px) * wc;
    if (we > 0.0) d += KgDriverDisplacePx(e, px) * we;
    // Displacement budget: a vertex may never travel farther than 90 % of its distance beyond the
    // 13 px pinned zone, so moving parts can never fold over the feet / umbrella / grip hand even at
    // extreme slider settings.
    float budget = max(0.0, mask.a * 255.0 - 13.0) * 0.9;
    float len = length(d);
    return len > budget ? d * (budget / max(len, 1e-5)) : d;
}

// ---- W01 fox ears (autonomous micro-turn / flick; a future wind input adds to the same angles) -------
// _KgEarMask (global, RGBA8, point, linear, same canvas as the sprite): R = left-ear weight, G = right-ear
//   weight (1 on the ear and its transparent margin, 0 on every other opaque pixel), B = axial t (0 at the
//   visible ear base line, 1 at the tip).
// _KgEarL / _KgEarR = (pivot.xy px bottom-left, body angle rad, tip angle rad). The ear turns about its
//   pivot; the angle ramps in over the furry base (t < _KgEarShape.x) so the root never slides, and the
//   tip takes the extra (spring-lagged) tip angle from t = _KgEarShape.y.
// _KgEarShape = (base ramp end t, tip ramp start t, on 0/1, unused). Off / unset / other canvas = no-op.
TEXTURE2D(_KgEarMask);
float4 _KgEarL, _KgEarR, _KgEarShape;

float2 KgRotateAbout(float2 px, float2 pivot, float ang)
{
    float2 r = px - pivot;
    float s = sin(ang), c = cos(ang);
    return float2(c * r.x - s * r.y, s * r.x + c * r.y) - r;
}

float2 KgEarDisplacePx(float2 px, float4 texelSize)
{
    if (_KgEarShape.z < 0.5) return float2(0.0, 0.0);
    uint w, h;
    _KgEarMask.GetDimensions(w, h);
    if (w != (uint)texelSize.z || h != (uint)texelSize.w) return float2(0.0, 0.0);
    int2 tc = clamp((int2)floor(px), int2(0, 0), int2(w, h) - 1);
    float4 e = LOAD_TEXTURE2D_LOD(_KgEarMask, tc, 0);
    if (e.r + e.g <= 0.0) return float2(0.0, 0.0);
    float s1 = smoothstep(0.0, max(_KgEarShape.x, 1e-3), e.b);
    float s2 = smoothstep(_KgEarShape.y, 1.0, e.b);
    float2 d = float2(0.0, 0.0);
    if (e.r > 0.0) d += KgRotateAbout(px, _KgEarL.xy, e.r * (_KgEarL.z * s1 + (_KgEarL.w - _KgEarL.z) * s2));
    if (e.g > 0.0) d += KgRotateAbout(px, _KgEarR.xy, e.g * (_KgEarR.z * s1 + (_KgEarR.w - _KgEarR.z) * s2));
    return d;
}

float2 KgFinalOffsetPx(float2 px, float4 mask, float4 wts)
{
    float2 d = KgDisplacePx(px, mask, wts) * _KgIntensity;
    return lerp(d, round(d), saturate(_KgGlobal.y));
}

// Body + ears: the ear turn is added in rest-pose texture space on top of the head's own rigid motion.
float2 KgFinalOffsetPxEars(float2 px, float4 mask, float4 wts, float4 texelSize)
{
    float2 d = (KgDisplacePx(px, mask, wts) + KgEarDisplacePx(px, texelSize)) * _KgIntensity;
    return lerp(d, round(d), saturate(_KgGlobal.y));
}

int2 KgTexel(float2 uv, float4 texelSize)
{
    return clamp((int2)floor(uv * texelSize.zw), int2(0, 0), (int2)texelSize.zw - 1);
}

float3 KgDeformPositionOS(float3 positionOS, float2 uv, float4 mask, float4 wts, float4 texelSize)
{
    float2 px = uv * texelSize.zw;
    float2 d = KgFinalOffsetPxEars(px, mask, wts, texelSize);
    positionOS.xy += d / max(_KgGlobal.x, 1e-4);
    return positionOS;
}

float3 KgHue(float h)
{
    float3 k = abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0;
    return saturate(k);
}

// Debug overlays + split-view clipping. color is straight (non premultiplied) RGBA.
float4 KgShade(float4 color, float2 uv, float3 positionWS, float4 mask, float4 wts, float4 texelSize)
{
    if (_KgDebug > 0.5 && color.a > 0.01)
    {
        float3 dbg;
        if (_KgDebug < 1.5)
        {
            // Motion heat map: black = still (pixel identical to the original), blue -> red = 0 -> 4 px.
            float m = length(KgDisplacePx(uv * texelSize.zw, mask, wts) + KgEarDisplacePx(uv * texelSize.zw, texelSize)) * _KgIntensity;
            dbg = m < 0.01 ? float3(0.05, 0.05, 0.05) : lerp(float3(0.1, 0.3, 1.0), float3(1.0, 0.15, 0.1), saturate(m / 4.0));
        }
        else
        {
            // Part regions: hue per part id, darker where blended toward the neighbour.
            int a = (int)round(mask.r * 255.0);
            int mode = (int)round(_KgDrvC[a].z);
            dbg = mode == 0 ? float3(0.15, 0.15, 0.85) : KgHue(frac(a * 0.618034));
            dbg *= lerp(1.0, 0.45, saturate(wts.r + wts.g + wts.a));
        }
        color.rgb = lerp(color.rgb, dbg, 0.75);
    }
    if (abs(_KgClip.y) > 0.5 && _KgClip.y * (positionWS.x - _KgClip.x) < 0.0) color.a = 0.0;
    return color;
}

#endif // KAGURA_HIFI_IDLE_DEFORM_INCLUDED
