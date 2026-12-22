// Project KAGURA - EXP-HIFI-IDLE: HLSL reference version of SG_HiFiIdleSpriteLit.
// Same math (HiFiIdleDeform.hlsl) on top of URP 17.3 Sprite-Lit-Default, used to cross-check the
// Shader Graph output pixel by pixel. With _KgIntensity = 0 it renders exactly like Sprite-Lit-Default.
Shader "Kagura/Experiments/HiFiIdleSpriteLit_HLSL"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Light Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _KgMask("Part Mask (R own id, G id B, B id C, A ground distance)", 2D) = "black" {}
        _KgWeights("Part Weights (R weight B, G weight C)", 2D) = "black" {}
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

            #pragma vertex KgLitVertex
            #pragma fragment KgLitFragment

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
                float3 kgPosWS     : TEXCOORD6;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"
            #include "HiFiIdleDeform.hlsl"

            TEXTURE2D(_KgMask);
            TEXTURE2D(_KgWeights);
            float4 KgMaskTexelSize()
            {
                uint w, h;
                _KgMask.GetDimensions(w, h);
                return float4(1.0 / max(w, 1u), 1.0 / max(h, 1u), w, h);
            }

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            Varyings KgLitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                float4 ts = KgMaskTexelSize();
                int2 tc = KgTexel(input.uv, ts);
                float4 m = LOAD_TEXTURE2D_LOD(_KgMask, tc, 0);
                float4 wt = LOAD_TEXTURE2D_LOD(_KgWeights, tc, 0);
                input.positionOS = KgDeformPositionOS(input.positionOS, input.uv, m, wt, ts);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.kgPosWS = TransformObjectToWorld(input.positionOS);
                return o;
            }

            half4 KgLitFragment(Varyings input) : SV_Target
            {
                const half4 main = input.color * KgApplyExpression(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv), input.uv);
                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;
                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 col = CombinedShapeLightShared(surfaceData, inputData);
                float4 ts = KgMaskTexelSize();
                int2 tc = KgTexel(input.uv, ts);
                float4 km = LOAD_TEXTURE2D_LOD(_KgMask, tc, 0);
                float4 kw = LOAD_TEXTURE2D_LOD(_KgWeights, tc, 0);
                return KgShade(col, input.uv, input.kgPosWS, km, kw, ts);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/2D/Sprite-Lit-Default"
}
