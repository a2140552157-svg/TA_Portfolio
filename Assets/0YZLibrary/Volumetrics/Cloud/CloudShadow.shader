Shader "Hidden/CloudShadow"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "CloudShadow"
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ ENVIRO_VARIABLE_BOTTOM
            #pragma multi_compile_local _ SUPERSTORM_ENABLED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE3D(_Noise); SAMPLER(sampler_Noise);
            TEXTURE3D(_DetailNoise); SAMPLER(sampler_DetailNoise);
            TEXTURE2D(_CurlNoise); SAMPLER(sampler_CurlNoise);
            TEXTURE2D(_BottomsOffsetNoise); SAMPLER(sampler_BottomsOffsetNoise);
            TEXTURE2D(_WeatherMap); SAMPLER(sampler_WeatherMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _CloudShadowRegion,_CloudSphereCenter,_CloudsParameter,_CloudsNoiseSettings;
                float4 _CloudsErosionIntensity,_CloudsShape1,_CloudsCoverageSettings,_CloudsWindDirection;
                float4 _CloudsAnimation,_CloudsLightingExtended,_CloudDensityScale,_CloudsTowerSettings;
                float4 _SuperstormParams0,_SuperstormParams1,_SuperstormParams2,_SuperstormRingSpeedsA,_SuperstormRingSpeedsB;
                float3 _WorldOffset,_CameraPosition,_LightDir;
                float _WindShearStrength,_Extinction;
                int _CloudShadowSteps;
                float _CloudShadowResolution;
            CBUFFER_END
            #include "CloudDensity.hlsl"
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                nointerpolation float3 lightDir : TEXCOORD0; // 整帧常量迁至顶点
                nointerpolation float4 radii : TEXCOORD1; // x: innerRadius, y: outerRadius, z: shadowInnerRadius, w: shadowOuterRadius
                nointerpolation float4 sampleParams : TEXCOORD2; // xy 普通云风向，z 云厚倒数，w 密度指数
                #if defined(SUPERSTORM_ENABLED)
                nointerpolation float4 stormParams : TEXCOORD3; // 半径、半径倒数、混合权重、外缘
                nointerpolation float4 stormFlow : TEXCOORD4; // xy 风向，z 向心偏移，w 噪声缩放
                #endif
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy,0.0,1.0);
                o.lightDir = normalize(_LightDir);
                float innerRadius = _CloudsParameter.w + _CloudsParameter.x;
                float outerRadius = _CloudsParameter.w + _CloudsParameter.y;
                o.sampleParams = float4(ComputeNormalWindDir2D(),rcp(max(outerRadius - innerRadius,1.0)),max(_CloudDensityScale.z,0.0001));
                float shadowInnerRadius = innerRadius;
                float shadowOuterRadius = outerRadius;
                #if defined(SUPERSTORM_ENABLED)
                float stormRadius = max(_SuperstormParams0.z,100.0);
                float invStormRadius = rcp(stormRadius);
                o.stormParams = float4(stormRadius,invStormRadius,saturate(_SuperstormParams0.w),max(_SuperstormOuterSkirt.z,1.25));
                o.stormFlow = float4(ComputeStormWindDir2D(),_SuperstormFlow.x * invStormRadius,max(1.0,22000.0 * invStormRadius));
                float stormInnerRadius = _SuperstormHeightParams.w > 0.5 ? (_CloudsParameter.w + _SuperstormHeightParams.x) : innerRadius;
                float stormOuterRadius = _SuperstormHeightParams.w > 0.5 ? (_CloudsParameter.w + _SuperstormHeightParams.y) : outerRadius;
                float stormDroopBottomR = max(_CloudsParameter.w + 100.0, stormInnerRadius - max(_SuperstormParams1.y, 0.0) * saturate(_SuperstormParams0.w));
                shadowInnerRadius = min(innerRadius, stormDroopBottomR);
                shadowOuterRadius = max(outerRadius, stormOuterRadius);
                #endif
                o.radii = float4(innerRadius, outerRadius, shadowInnerRadius, shadowOuterRadius);
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                //以目标像素坐标构造UV，接收端以相同纹理坐标采样，避免全屏网格UV翻转。
                //分辨率由C#传入；不依赖相机窗口大小。
                float2 uv = i.positionCS.xy / _CloudShadowResolution;
                float2 worldXZ = _CloudShadowRegion.xy + (uv - 0.5) * _CloudShadowRegion.z;
                float3 origin = float3(worldXZ.x,_CloudShadowRegion.w,worldXZ.y) - _WorldOffset;
                float3 offset = origin - _CloudSphereCenter.xyz;
                float radius = length(offset);
                float innerRadius = i.radii.x;
                float outerRadius = i.radii.y;
                float shadowInnerRadius = i.radii.z;
                float shadowOuterRadius = i.radii.w;
                if(radius < 1.0 || shadowInnerRadius <= 0.0 || shadowOuterRadius <= shadowInnerRadius || radius >= shadowInnerRadius) return 1.0;
                float3 direction = i.lightDir;
                float b = dot(offset,direction);
                if(b <= 0.0) return 1.0; //低于当地地平线时不额外施加云影
                //以(R-r)(R+r)避免直接对两个巨大的平方相减；有理化求正向出口距离。
                float innerGap = (shadowInnerRadius - radius) * (shadowInnerRadius + radius);
                float outerGap = (shadowOuterRadius - radius) * (shadowOuterRadius + radius);
                float startDistance = innerGap / (sqrt(b * b + innerGap) + b);
                float endDistance = outerGap / (sqrt(b * b + outerGap) + b);
                endDistance = min(endDistance,max(_CloudsCoverageSettings.y,0.0)); //与天空云的最大绘制距离保持一致，避免不可见远云继续遮光
                if(endDistance <= startDistance) return 1.0;
                int steps = clamp(_CloudShadowSteps,16,128);
                float stepLength = (endDistance - startDistance) / steps;
                float opticalDepth = 0.0;
                [loop]
                for(int index = 0; index < steps; index++)
                {
                    float t = startDistance + (index + 0.5) * stepLength;
                    float3 samplePositionWS = origin + direction * t;
                    float density = SampleCloudDensityFastPrecomp(samplePositionWS,_CloudSphereCenter.xyz,innerRadius,outerRadius,i.sampleParams.z,i.sampleParams.xy,
                        #if defined(SUPERSTORM_ENABLED)
                        i.stormFlow.xy,i.stormParams.x,i.stormParams.y,i.stormParams.z,i.stormParams.w,i.stormFlow.z,i.stormFlow.w,true,
                        #endif
                        0.5,1.5);
                    float opticalDensity = pow(max(density * _CloudDensityScale.x,0.0),i.sampleParams.w);
                    opticalDepth += opticalDensity * stepLength * max(_Extinction,0.0);
                    if(opticalDepth > 9.21) break; //透射率小于约0.0001，停止后续采样
                }
                return exp(-opticalDepth);
            }
            ENDHLSL
        }
    }
}
