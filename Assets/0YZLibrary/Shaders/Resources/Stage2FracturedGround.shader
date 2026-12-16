Shader "Hidden/YZ/Stage2FracturedGround"
{
    Properties
    {
        [MainTexture] _BaseMap("地表漫反射",2D) = "white" {}
        [MainColor] _BaseColor("地表色调",Color) = (1,1,1,1)
        [Normal][NoScaleOffset] _NormalMap("切线空间法线",2D) = "bump" {}
        [NoScaleOffset] _PackedMap("R 遮蔽 G 粗糙度 B 金属度 A 高度",2D) = "white" {}
        _NormalScale("法线强度",Range(0,2)) = 1
        _AO("环境遮蔽强度",Range(0,1)) = 1
        _Roughness("感知粗糙度倍率",Range(0,2)) = 1
        _Metallic("金属度倍率",Range(0,1)) = 1
        _Parallax("高度视差",Range(0,0.06)) = 0.012
        [NoScaleOffset] _BRDFLUT("环境 BRDF 查找表",2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back
        ZWrite On
        HLSLINCLUDE
        #define FRACTURED_GROUND 1
        #include "../GroundPBRCore.hlsl"
        ENDHLSL
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            half DepthFrag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment NormalFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 NormalFrag(Varyings i) : SV_Target
            {
                float2 uv;
                float3 N = GroundNormal(i,GetWorldSpaceNormalizeViewDir(i.positionWS),uv);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(N);
                    return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)),0);
                #else
                    return half4(N,0);
                #endif
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            float4 ShadowVert(Attributes v) : SV_POSITION
            {
                float2 state;
                EvalSlabVertex(v,state);
                float3 pos = TransformObjectToWorld(v.positionOS.xyz);
                float3 normal = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDir = SafeNormalize(_LightPosition - pos);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 clipPos = TransformWorldToHClip(ApplyShadowBias(pos,normal,lightDir));
                #if UNITY_REVERSED_Z
                    clipPos.z = min(clipPos.z,UNITY_NEAR_CLIP_VALUE * clipPos.w);
                #else
                    clipPos.z = max(clipPos.z,UNITY_NEAR_CLIP_VALUE * clipPos.w);
                #endif
                return clipPos;
            }
            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
