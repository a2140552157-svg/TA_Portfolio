Shader "Hidden/CloudExerDepth"
{
    SubShader
    {
        Tags{"RenderPipeline"="UniversalPipeline"}
        Cull Off //不剔除
        ZWrite Off//防止污染正常渲染环境
        ZTest Always//永远通过深度测试
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D_X_FLOAT(_CameraDepthTexture);
        SAMPLER(sampler_CameraDepthTexture);
        float4 _CameraDepthTexture_TexelSize;
        struct Attributes
        {
            float4 positionOS:POSITION;
            float2 uv:TEXCOORD0;
        };
        struct Varyings
        {
            float4 positionHCS:SV_POSITION;
            float2 uv:TEXCOORD0;
            float4 uv0010:TEXCOORD1; // 顶点预平移四邻域坐标，消除片元偏移计算并避免依赖纹理采样
            float4 uv0111:TEXCOORD2;
        };
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.positionHCS=float4(v.positionOS.xyz,1.0);
            #if UNITY_UV_STARTS_AT_TOP
            o.positionHCS.y*=-1.0;
            #endif
            o.uv=v.uv;
            float2 halfTexel=_CameraDepthTexture_TexelSize.xy*0.5;
            o.uv0010=float4(v.uv+float2(-halfTexel.x,-halfTexel.y),v.uv+float2(halfTexel.x,-halfTexel.y));
            o.uv0111=float4(v.uv+float2(-halfTexel.x,halfTexel.y),v.uv+float2(halfTexel.x,halfTexel.y));
            return o;
        }
        float SampleRawDepth(float2 uv)
        {
            return SAMPLE_TEXTURE2D_X(_CameraDepthTexture,sampler_CameraDepthTexture,uv).r;
        }
        float FragDownsample(Varyings i):SV_Target
        {
            //直接复用顶点插值好的四个邻域采样坐标
            float depth00=SampleRawDepth(i.uv0010.xy);
            float depth10=SampleRawDepth(i.uv0010.zw);
            float depth01=SampleRawDepth(i.uv0111.xy);
            float depth11=SampleRawDepth(i.uv0111.zw);
            //无论当前平台是不是Reversed Z，
            //最终目的都是：选择离相机最近的那个场景深度
            #if UNITY_REVERSED_Z
            return max(max(depth00,depth10),max(depth01,depth11));
            #else
            return min(min(depth00,depth10),min(depth01,depth11));
            #endif
        }
        float FragCopy(Varyings i):SV_Target
        {
            return SampleRawDepth(i.uv);
        }
        ENDHLSL
        Pass
        {
            Name "DownsampleDepth"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDownsample
            ENDHLSL
        }
        Pass
        {
            Name "CopyDepth"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragCopy
            ENDHLSL
        }
    }
    Fallback Off
}