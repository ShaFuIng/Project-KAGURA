// Project KAGURA - High-fidelity Sprite Animation spike (HLSL reference implementation).
// Based on URP 17.3 "Sprite-Lit-Default": same 2D lighting path, plus
//   1) vertex sway weighted by _MotionMask.r (needs a subdivided sprite mesh),
//   2) fragment UV distortion weighted by _MotionMask.g,
//   3) per-part phase from _MotionMask.b.
// Pixels whose mask is 0 are rendered exactly like the original sprite.
Shader "Kagura/Spikes/HiFiSpriteSway"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Light Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _MotionMask("Motion Mask (R vertex, G uv, B phase)", 2D) = "black" {}
        _PixelsPerUnit("Pixels Per Unit", Float) = 100
        _SwayPhase("Sway Phase (cycles)", Float) = 0
        _WindStrength("Wind Strength", Range(-1, 1)) = 0
        _SwayAmplitudePx("Sway Amplitude (px)", Range(0, 24)) = 4
        _WaveFrequency("Wave Frequency (rad per unit)", Float) = 1.5
        _UvDistortPx("UV Distortion (px)", Range(0, 8)) = 1
        [Toggle] _VertexEnabled("Vertex Sway Enabled", Float) = 1
        [Toggle] _UvEnabled("UV Distortion Enabled", Float) = 1
        [Toggle] _PixelSnap("Pixel Snap", Float) = 1
        [Toggle] _DebugMask("Debug Motion Mask", Float) = 0
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex SwayLitVertex
            #pragma fragment SwayLitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color        : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "KaguraHiFiSwayInput.hlsl"

            Varyings SwayLitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                input.positionOS = KaguraApplyVertexSway(input.positionOS, input.uv);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 SwayLitFragment(Varyings input) : SV_Target
            {
                float2 uv = KaguraDistortUv(input.uv);
                const half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 col = CombinedShapeLightShared(surfaceData, inputData);
                return KaguraDebugMask(col, input.uv);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex SwayUnlitVertex
            #pragma fragment SwayUnlitFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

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
            #include "KaguraHiFiSwayInput.hlsl"

            Varyings SwayUnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                input.positionOS = KaguraApplyVertexSway(input.positionOS, input.uv);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 SwayUnlitFragment(Varyings input) : SV_Target
            {
                float2 uv = KaguraDistortUv(input.uv);
                half4 col = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                return KaguraDebugMask(col, input.uv);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/2D/Sprite-Lit-Default"
}
