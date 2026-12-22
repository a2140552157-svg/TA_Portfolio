Shader "Hidden/YZ/Stage2LavaBed"
{
    Properties
    {
        [NoScaleOffset] _DomeFireTex("熔岩纹理",2D) = "gray" {}
        [NoScaleOffset] _NoiseTex("岩壳噪声",2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+1" "RenderType"="Opaque" }
        ZWrite On
        Cull Back
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        TEXTURE2D(_DomeFireTex); SAMPLER(sampler_DomeFireTex);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
        CBUFFER_START(UnityPerMaterial)
            float4 _FgHoleBounds;
            float4 _Stage4BedParams, _Stage3CoreBounds;
            float _FractureTime, _BedHeat, _GroundGlow;
        CBUFFER_END
        struct Varyings
        {
            float4 pos : SV_POSITION;
            float4 coords : TEXCOORD0;
            half fog : TEXCOORD1;
        };
        Varyings Vert(float3 p : POSITION)
        {
            Varyings o;
            float3 world = TransformObjectToWorld(p);
            o.pos = TransformWorldToHClip(world);
            o.coords = float4(world.xz,p.xz);
            o.fog = ComputeFogFactor(o.pos.z);
            return o;
        }
        float4 DepthVert(float3 p : POSITION) : SV_POSITION { return TransformWorldToHClip(TransformObjectToWorld(p)); }
        ENDHLSL
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment LavaFrag
            half4 LavaFrag(Varyings i) : SV_Target
            {
                float border = min(_FgHoleBounds.x - abs(i.coords.z),min(i.coords.w - _FgHoleBounds.y,_FgHoleBounds.z - i.coords.w));
                float bedHeat = _BedHeat;
                if (_Stage4BedParams.x > 0.0001)
                {
                    bool isExt = abs(i.coords.z) > _Stage3CoreBounds.x || i.coords.w < _Stage3CoreBounds.y || i.coords.w > _Stage3CoreBounds.z;
                    if (isExt) bedHeat = _Stage4BedParams.y;
                    else if (_Stage4BedParams.z > 0.5) bedHeat = lerp(_BedHeat, _Stage4BedParams.y, _Stage4BedParams.x);
                }
                float heat = bedHeat * smoothstep(0, 7, border);
                if (_GroundGlow == 0 || (_BedHeat == 0 && _Stage4BedParams.y == 0)) return half4(MixFog(float3(0.012,0.012,0.012),i.fog),1);
                float2 flow = _FractureTime * float2(0.047,-0.029);
                float ash = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,i.coords.xy * 0.26 + flow).r;
                float fire = SAMPLE_TEXTURE2D(_DomeFireTex,sampler_DomeFireTex,i.coords.xy * 0.13 - flow + ash * 0.09).r;
                float crust = smoothstep(0.24,0.69,fire * 0.64 + ash * 0.52);
                float3 molten = lerp(float3(1.4,0.08,0.003),float3(6.5,1.62,0.065),crust * heat);
                float3 color = 0.012 + molten * (0.08 + crust * crust) * heat * _GroundGlow;
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            float DepthFrag(float4 pos : SV_POSITION) : SV_Target { return pos.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment NormalFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            half4 NormalFrag() : SV_Target
            {
                #if defined(_GBUFFER_NORMALS_OCT)
                    return half4(PackFloat2To888(float2(0.5,1)),0);
                #else
                    return half4(0,1,0,0);
                #endif
            }
            ENDHLSL
        }
    }
}
