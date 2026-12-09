Shader "GlobalVolumetricFog/GlobalVolumetricFog"
{
    Properties
    {
        [HideInInspector] _BoundsCenter("雾体中心",Vector) = (0,0,0,0)
        [HideInInspector] _BoundsExtents("雾体半尺寸",Vector) = (0,0,0,0)
        [HideInInspector] _MaxDistanceData("最大距离数据",Vector) = (1000,101,0.1,0)
        [HideInInspector] _RayMarchSettings("光线步进数据",Vector) = (0.1667,0,0,0.1)
        [HideInInspector] _NoiseScale("噪声采样频率",Float) = 0.005
        [HideInInspector] _WindDirection("风偏移",Vector) = (0,0,0,0)
        [HideInInspector] _VerticalOffset("雾层垂直偏移",Float) = 0
        [HideInInspector] _DetailTex("3D细节噪声",3D) = "white" {}
        [HideInInspector] _DetailScale("细节采样频率",Float) = 0.02
        [HideInInspector] _DetailStrength("细节强度",Float) = 0.4
        [HideInInspector] _DetailOffset("细节偏移",Float) = -0.9
        [HideInInspector] _DetailWindDirection("细节风偏移",Vector) = (0,0,0,0)
        [HideInInspector]_NoiseTex("基础噪声",2D) = "white" {}
        [HideInInspector]_Color("雾颜色",Color) = (0.75,0.82,0.9,1)
        [HideInInspector]_Density("雾密度",Range(0,2)) = 0.05
        [HideInInspector] _UseBaseNoise("使用基础噪声",Float) = 1
        
        [HideInInspector] _TurbulenceAmount("湍流相位",Float) = 0
        [HideInInspector] _NoiseStrength("噪声强度",Float) = 1
        [HideInInspector] _NoiseFinalMultiplier("噪声最终倍率",Float) = 1
        [HideInInspector] _NoiseBaseColor("噪声基础颜色",Color) = (1,1,1,1)
        [HideInInspector] _SpecularColor("噪声高光颜色",Color) = (1,1,0.8,1)
        [HideInInspector] _SpecularIntensity("噪声高光强度",Float) = 0
        [HideInInspector] _SpecularThreshold("噪声高光阈值",Float) = 1
        [HideInInspector] _SunDir("太阳方向",Vector) = (0.5,0.5,0.5,0)
        [HideInInspector]_NoiseInputTex("噪声处理输入",2D) = "white" {}
        [HideInInspector] _BoundsBorder("边界淡出数据",Vector) = (0,0,0,0)
        [HideInInspector] _DistanceData("距离与渐变数据",Vector) = (0,0,0,0)
        [HideInInspector] _DepthNearColor("近处雾色倍率",Vector) = (1,1,1,1)
        [HideInInspector] _DepthFarColor("远处雾色倍率",Vector) = (0.59119487,0.59119487,0.59119487,1)
        [HideInInspector] _HeightFadePower("高度衰减指数",Float) = 0.5
        [HideInInspector] _LightColor("雾光照颜色",Color) = (1,1,1,1)
        [HideInInspector] _AmbientLightColor("环境光颜色",Color) = (0,0,0,1)
        [HideInInspector] _DetailColor("细节雾颜色",Color) = (0.5,0.5,0.5,0)
        [HideInInspector] _DeepObscurance("深层遮蔽",Range(0,2)) = 0.5
        [HideInInspector] _LightDiffusionIntensity("迎光扩散强度",Range(0,2)) = 0.4
        [HideInInspector] _LightDiffusionPower("迎光扩散指数",Float) = 32
        [HideInInspector] _ShadowIntensity("阴影强度",Range(0,1)) = 1
        [HideInInspector] _ShadowCancellation("阴影密度抵消",Range(0,1)) = 0
        [HideInInspector] _ShadowMaxDistance("阴影最大距离",Float) = 200
        [HideInInspector] _DistantFogData("远景雾数据",Vector) = (1000,0.5,0,0.5)
        [HideInInspector] _DistantFogColor("远景雾颜色",Color) = (0.358,0.358,0.358,1)
        [HideInInspector] _BlueNoise("蓝噪声纹理",2D) = "black" {}
        [HideInInspector] _PhaseAnisotropy("各向异性", Range(-0.85,0.85)) = 0.5
        [HideInInspector] _MultipleScatteringIntensity("近似多重散射强度",Range(0,1)) = 0.35
        [HideInInspector] _FogProtectionParams("雾遮挡保护参数",Vector) = (1,1,0.55,0.14)
        [HideInInspector] _CloudFogFarDistance("普通云雾渐浓最远距离",Float) = 96000
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent+100"
            "DisableBatching"="True"
            "IgnoreProjector"="True"
            "RenderPipeline"="UniversalPipeline"
        }
        
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl" // sampler_LinearClamp / sampler_PointRepeat
        
        TEXTURE2D_X(_BlitTexture);
        TEXTURE2D_X(_GlobalFogDownsampledDepth);
        TEXTURE2D_X_FLOAT(_GlobalFogTransparentDepth);
        int _GlobalFogUseTransparentDepth;
        TEXTURE2D(_BlueNoise);
        float4 _BlitTexture_TexelSize;
        float4 _GlobalFogDownsampledDepth_TexelSize;
        float4 _BlueNoise_TexelSize;
        float _BlurScale;
        float _BlurEdgeDepthThreshold;
        float _PostDitherStrength;
        float4 _BlitScaleBias; // Blitter传入的UV缩放与偏移，用于正确处理RTHandle有效区域
        
        struct FogPostAttributes
        {
            uint vertexID : SV_VertexID;
        };

        struct FogPostVaryings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };
        
        FogPostVaryings FogPostVert(FogPostAttributes v)
        {
            FogPostVaryings o;
            o.positionCS = GetFullScreenTriangleVertexPosition(v.vertexID);
            o.uv = GetFullScreenTriangleTexCoord(v.vertexID) * _BlitScaleBias.xy + _BlitScaleBias.zw; // 对齐Blit.hlsl，处理RTHandle的UV缩放和偏移
            return o;
        }
        
        float SampleGlobalFogDepth(float2 uv)
        {
            float opaqueDepth = SampleSceneDepth(uv); // 读取 URP 默认不透明场景深度

            if(_GlobalFogUseTransparentDepth == 0)
                return opaqueDepth; // 没启用透明深度时，直接使用原本的不透明深度
                
            float transparentDepth =SAMPLE_TEXTURE2D_X(_GlobalFogTransparentDepth,sampler_PointClamp,uv).r; // 读取透明物体深度

            float opaqueEyeDepth = LinearEyeDepth(opaqueDepth,_ZBufferParams); // 把不透明 Raw Depth 转成相机空间真实距离
            float transparentEyeDepth = LinearEyeDepth(transparentDepth,_ZBufferParams); // 把透明 Raw Depth 转成相机空间真实距离
            // 谁离相机更近就用谁，作为 Fog Ray March 的最终深度
            return transparentEyeDepth < opaqueEyeDepth? transparentDepth: opaqueDepth; 
         }
        
        float SampleFogBlurDepth(float2 uv)
        {
            #if defined(EDGE_PRESERVE_UPSCALING)
                float rawDepth = SAMPLE_TEXTURE2D_X(_GlobalFogDownsampledDepth,sampler_LinearClamp,uv).r;
            #else
                float rawDepth = SampleGlobalFogDepth(uv);
            #endif

            return LinearEyeDepth(rawDepth,_ZBufferParams);
        }
        //BlurFog() 负责把 Fog 平滑掉，ApplyFogPostDither() 再给这个已经平滑的结果加一点极小蓝噪声，专门打散最终合成阶段的色带。
        half4 ApplyFogPostDither(half4 pixel,float2 uv)
        {
            #if defined(DITHER)
            //先把屏幕 UV 转成当前 Blit Texture 的像素坐标，再转成 Blue Noise 的 UV。
                float2 noiseUV = uv * _BlitTexture_TexelSize.zw * _BlueNoise_TexelSize.xy;
                half noise = SAMPLE_TEXTURE2D(_BlueNoise,sampler_PointRepeat,noiseUV).r;
                // 仅抖动 RGB，严禁扣减 Alpha，防止压暗/纯黑雾在后处理合成阶段被抖穿透明
                pixel.rgb = max(0.0h,pixel.rgb - noise * _PostDitherStrength * saturate(pixel.a * 4.0h));
            #endif

            return pixel;
        }

        half4 BlurFog(float2 uv,float2 axis)
        {
            //优化版 9-Tap Gaussian Blur，用 5 次纹理采样完成。
            float2 nearOffset = axis * _BlitTexture_TexelSize.xy * (1.3846153846 * _BlurScale);//_BlurScale 越大，模糊范围越宽。
            float2 farOffset = axis * _BlitTexture_TexelSize.xy * (3.2307692308 * _BlurScale);
            //得到四个邻居 UV
            // uv3        uv1       uv       uv2        uv4
            // ●----------●---------●---------●----------●
            // far       near     center     near        far
            float2 uv1 = uv - nearOffset;
            float2 uv2 = uv + nearOffset;
            float2 uv3 = uv - farOffset;
            float2 uv4 = uv + farOffset;
            //采 Fog Color
            half4 pixel0 = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);//中心uv
            half4 pixel1 = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv1);//左/下近邻fog
            half4 pixel2 = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv2);//右/上近邻 Fog
            half4 pixel3 = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv3);//左/下远邻 Fog
            half4 pixel4 = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv4);//右/上远邻 Fog

            half centerWeight = 0.2270270270;
            half4 weights = half4(0.3162162162,0.3162162162,0.0702702703,0.0702702703);

            #if defined(EDGE_PRESERVE) || defined(EDGE_PRESERVE_UPSCALING)
                //先拿中心深度
                float centerDepth = SampleFogBlurDepth(uv);
                float4 neighbourDepths;
                //然后拿四个邻居
                neighbourDepths.x = SampleFogBlurDepth(uv1);
                neighbourDepths.y = SampleFogBlurDepth(uv2);
                neighbourDepths.z = SampleFogBlurDepth(uv3);
                neighbourDepths.w = SampleFogBlurDepth(uv4);
                //边缘保护核心  
                float4 depthDifferences = 1.0 + abs(neighbourDepths - centerDepth) * _BlurEdgeDepthThreshold;//放大深度差的影响。
                //真正削权重  深度越接近中心 → 权重越接近原 Gaussian Weight  深度差越大 → 权重越接近 0
                weights *= saturate(1.0 / depthDifferences);//如果深度差为0,则weights不变
            
                //重新计算 totalWeight
                half totalWeight = centerWeight + dot(weights,half4(1.0,1.0,1.0,1.0));//得到当前真实总权重。
                //正常加权。
                half4 pixel = pixel0 * centerWeight;
                pixel += pixel1 * weights.x;
                pixel += pixel2 * weights.y;
                pixel += pixel3 * weights.z;
                pixel += pixel4 * weights.w;
            //把剩余有效 Sample 的权重重新归一化到 1
                return pixel / totalWeight;
            #else
                half4 pixel = pixel0 * centerWeight;
                pixel += pixel1 * weights.x;
                pixel += pixel2 * weights.y;
                pixel += pixel3 * weights.z;
                pixel += pixel4 * weights.w;
                return pixel;
            #endif
        }
            
        half4 FogBlurHorizontalFrag(FogPostVaryings i) : SV_Target
        {
            float2 uv = UnityStereoTransformScreenSpaceTex(i.uv);
            return BlurFog(uv,float2(1.0,0.0));// 沿 X 方向采样周围 Fog，只进行横向模糊
        }

        half4 FogBlurVerticalFrag(FogPostVaryings i) : SV_Target
        {
            float2 uv = UnityStereoTransformScreenSpaceTex(i.uv);
            return BlurFog(uv,float2(0.0,1.0));
        }
        //纵向模糊 + 最终dither
        half4 FogBlurVerticalAndBlendFrag(FogPostVaryings i) : SV_Target
        {
            float2 uv = UnityStereoTransformScreenSpaceTex(i.uv);
            half4 pixel = BlurFog(uv,float2(0.0,1.0)); // 最后一次纵向模糊
            pixel = ApplyFogPostDither(pixel,uv); // Renderer Feature 最终合成 Dither
            return pixel;
        }
        //不模糊，直接 LightBuffer + Dither
        half4 FogLightBufferBlendFrag(FogPostVaryings i) : SV_Target
        {
            float2 uv = UnityStereoTransformScreenSpaceTex(i.uv);
            half4 pixel = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
            return ApplyFogPostDither(pixel,uv);
        }
        
        ENDHLSL
        
        
        Pass
        {
            Name "FogVolumeForward"
            Tags { "LightMode"="UniversalForward" }
                Blend One OneMinusSrcAlpha
                ZTest Always
                Cull Front
                ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #pragma fragment Frag
            #pragma shader_feature_local_fragment SHAPE_BOX SHAPE_SPHERE
            #pragma shader_feature_local_fragment _ DETAIL_NOISE
            #pragma shader_feature_local_fragment _ FOG_BORDER
            #pragma shader_feature_local_fragment _ FOG_DISTANCE
            #pragma shader_feature_local_fragment _ DEPTH_GRADIENT
            #pragma shader_feature_local_fragment _ HEIGHT_GRADIENT
            #pragma shader_feature_local_fragment _ FOG_SHADOWS
            #pragma shader_feature_local_fragment _ FOG_COOKIE
            #pragma multi_compile_fragment _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma shader_feature_local_fragment _ NATIVE_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma shader_feature_local _ DISTANT_FOG
            #pragma shader_feature_local_fragment _ FOG_VOIDS
            #pragma multi_compile_local_fragment _ FOG_BLUE_NOISE
            #pragma shader_feature_local_fragment _ FOG_HG_PHASE
            #pragma shader_feature_local_fragment _ FOG_MULTIPLE_SCATTERING
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            TEXTURE2D(_NoiseTex);SAMPLER(sampler_NoiseTex);
            TEXTURE3D(_DetailTex);
            TEXTURE2D(_CloudTex_LSPP);

            CBUFFER_START(UnityPerMaterial)
            float4 _BoundsCenter;
            float4 _BoundsExtents;
            float4 _MaxDistanceData;
            float4 _RayMarchSettings;
            float4 _WindDirection;
            float _NoiseScale;
            float _VerticalOffset;
            half4 _Color;
            half _Density;
            float4 _DetailWindDirection;
            float _DetailScale;
            float _DetailStrength;
            float _DetailOffset;
            float _UseBaseNoise;
            float4 _BoundsBorder; //Box：x、z = 边界淡出宽度，y、w = 开始淡出的位置 
            // Sphere：x = 半径平方空间中的淡出宽度，y = 开始淡出的半径平方
            float4 _DistanceData; // z：近远变色距离的倒数，w：近处淡入距离的倒数
            half4 _DepthNearColor, _DepthFarColor;
            float _HeightFadePower;
            half4 _LightColor;
            half4 _AmbientLightColor;
            half4 _DetailColor;
            float4 _SunDir;
            half _DeepObscurance;
            half _LightDiffusionIntensity;
            float _LightDiffusionPower;
            float _PhaseAnisotropy;
            half _MultipleScatteringIntensity;
            half _ShadowIntensity;
            half _ShadowCancellation;
            float _ShadowMaxDistance;
            float4 _DistantFogData;
            half4 _DistantFogColor;
            float4 _FogProtectionParams; // x:仅作用于天空与远景云(1/0), y:保护近景风暴云强度(0..1), z:风暴外圈吃雾程度(0..1), w:近处普通云最小吃雾(0..1)
            float _CloudFogFarDistance;
            CBUFFER_END
            float _CloudDistanceScale_LSPP;
            float4 _CloudStormFogProtect; // xy:风暴中心XZ, z:风暴外圈保护半径(米), w:风暴激活混合权重
            float4 _FogVoidPositions[8];
            float4 _FogVoidSizes[8];
            int _FogVoidCount;
            int _ForcedInvisible;
            int _GlobalFogDistantCached;
            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
            };

            //给每条 Ray March 射线生成一个 0~1 的随机偏移值。然后这个随机值会拿去扰动第一步采样位置。
            float GetRayJitter(float2 pixelPosition)
            {
                #if defined(FOG_BLUE_NOISE)
                float2 noiseUV = pixelPosition * _BlueNoise_TexelSize.xy;//屏幕上的每个像素，根据自己的像素坐标去蓝噪声纹理里找一个值。
                return SAMPLE_TEXTURE2D_LOD(_BlueNoise,sampler_PointRepeat,noiseUV,0).r;
                #else
                float3 magic = float3(0.06711056,0.00583715,52.9829189);//人为选的一组常数，用来把像素坐标打乱。
                return frac(magic.z * frac(dot(pixelPosition,magic.xy)));
                #endif
            }
            
            //--------------------光照相位函数--------------------
            float GetCompatibilityDiffusionIntensity(float3 viewDir)
            {
                return pow(max(dot(viewDir,_SunDir.xyz),0.0),max(_LightDiffusionPower,0.01)) * max(_LightDiffusionIntensity,0.0); //保留迎光幂函数
            }
            float GetLightDistribution(float3 viewDir)
            {
            #if defined(FOG_HG_PHASE)
                float cosTheta = clamp(dot(viewDir, _SunDir.xyz), -1.0, 1.0);
                float g = clamp(_PhaseAnisotropy, -0.85, 0.85);
                float g2 = g * g;
                float denominator = max(1.0 + g2 - 2.0 * g * cosTheta,0.0001); //下限避免接近正负1时除零
                float phase = (1.0 - g2) * rsqrt(denominator * denominator * denominator); //省略1/(4PI)，使g=0时等于1
                phase = clamp(phase,0.0,64.0); //限制极端HDR峰值
                return max(0.0,lerp(1.0,phase,saturate(_LightDiffusionIntensity)));
            #else
                return 1.0 + GetCompatibilityDiffusionIntensity(viewDir);
            #endif
            }
            
            
            //--------------------射线与雾体求交--------------------
            bool RayBoxIntersection(float3 rayOrigin,float3 rayDir,float3 boxMin,float3 boxMax,out float tEnter,out float tExit)
            {
                float3 t0 = (boxMin - rayOrigin) / rayDir;
                float3 t1 = (boxMax - rayOrigin) / rayDir;
                float3 tNear = min(t0,t1);
                float3 tFar = max(t0,t1);
                tEnter = max(tNear.x,max(tNear.y,tNear.z));
                tExit = min(tFar.x,min(tFar.y,tFar.z));
                bool hit = tExit >= max(tEnter,0.0);
                tEnter = max(tEnter,0.0);
                return hit;
            }

            void SphereIntersection(float3 origin,float3 viewDir,out float t0,out float t1)
            {
                float3 oc = origin - _BoundsCenter.xyz;
                float b = dot(viewDir,oc);
                float c = dot(oc,oc) - _BoundsExtents.x;
                float t = b * b - c;
                if(t > 0.0) t = sqrt(t);
                t0 = -b - t;
                t1 = -b + t;
                if(t1 > t0) t0 = max(t0,0.0);
            }

            //--------------------场景深度截断--------------------
            void ClampRayDepth(float3 rayStart,float4 screenPos,inout float t1)
            {
                float2 uv = screenPos.xy / screenPos.w;
                float rawDepth = SampleGlobalFogDepth(uv);
                #if !UNITY_REVERSED_Z
                    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE,1.0,rawDepth);
                #endif
                float3 scenePositionWS = ComputeWorldSpacePosition(uv,rawDepth,UNITY_MATRIX_I_VP);
                float sceneDistance = distance(rayStart,scenePositionWS);
                t1 = min(t1,sceneDistance);
            }

            //--------------------顶点阶段--------------------
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                #if defined(DISTANT_FOG)
                    if(_GlobalFogDistantCached != 0) o.positionCS.xy = -10000.0; // 本相机已合成远景雾
                #else
                    if(_ForcedInvisible == 1) o.positionCS.xy = -10000.0; // 普通体积雾由 Renderer Feature 绘制
                #endif
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.screenPos = ComputeScreenPos(o.positionCS);

                #if defined(UNITY_REVERSED_Z)
                    o.positionCS.z = o.positionCS.w * UNITY_NEAR_CLIP_VALUE * 0.99995;
                #else
                    o.positionCS.z = o.positionCS.w - 0.000005;
                #endif

                return o;
            }
            
            half GetFogVoidAmount(float3 samplePositionWS)
            {
                float minimumDistance = 10.0;

                [loop]
                for(int voidIndex = 0;voidIndex < _FogVoidCount && voidIndex < 8;voidIndex++)
                {
                    float3 voidDistance = _FogVoidPositions[voidIndex].xyz - samplePositionWS;
                    voidDistance *= voidDistance;
                    voidDistance *= _FogVoidSizes[voidIndex].xyz;

                    float boxDistance = max(voidDistance.x,max(voidDistance.y,voidDistance.z));
                    float sphereDistance = voidDistance.x + voidDistance.y + voidDistance.z;
                    float shapeDistance = lerp(boxDistance,sphereDistance,_FogVoidSizes[voidIndex].w);

                    shapeDistance = lerp(1.0,shapeDistance,_FogVoidPositions[voidIndex].w);
                    minimumDistance = min(minimumDistance,shapeDistance);
                }

                return saturate(1.0 - minimumDistance);
            }
            
            //--------------------高度层与二维噪声--------------------
            half4 SampleDensity(float3 samplePositionWS,float shiftedHeight)
            {
                float noiseScale = _NoiseScale;//纹理缩放
                float3 noisePositionWS = float3(samplePositionWS.x,shiftedHeight,samplePositionWS.z);

                half4 densityData = half4(_DetailColor.rgb,1.0 - step(0.5,_UseBaseNoise)); // 默认返回雾颜色，A通道保存密度

                if(_UseBaseNoise > 0.5)
                {
                    float3 noiseUVW = noisePositionWS * noiseScale - _WindDirection.xyz;
                    half4 noiseXZ = SAMPLE_TEXTURE2D_LOD(_NoiseTex,sampler_NoiseTex,noiseUVW.xz,0.0);
                    half4 noiseXY = SAMPLE_TEXTURE2D_LOD(_NoiseTex,sampler_NoiseTex,noiseUVW.xy + float2(0.37,0.61),0.0);
                    half4 noiseZY = SAMPLE_TEXTURE2D_LOD(_NoiseTex,sampler_NoiseTex,noiseUVW.zy + float2(0.73,0.19),0.0);
                    densityData = noiseXZ * 0.4h + noiseXY * 0.3h + noiseZY * 0.3h;
                }

                #if defined(DETAIL_NOISE)
                float detailScale = _DetailScale;
                float3 detailUV = noisePositionWS * detailScale - _DetailWindDirection.xyz;
                half detailNoise = SAMPLE_TEXTURE3D_LOD(_DetailTex,sampler_LinearRepeat,detailUV,0.0).r;
                half signedDensity = densityData.a + (detailNoise + _DetailOffset) * _DetailStrength;
                half erosionSoftness = 0.1h;
                half transition01 = saturate((signedDensity + erosionSoftness) / (2.0h * erosionSoftness));
                half softenedDensity = erosionSoftness * transition01 * transition01;
                densityData.a = max(lerp(softenedDensity,signedDensity,step(erosionSoftness,signedDensity)),0.0h);
                #endif
                    
                #if defined(FOG_VOIDS)
                    densityData.a -= GetFogVoidAmount(samplePositionWS);
                #endif
                
                // 防止密度出现负值，保证Beer-Lambert计算有效
               #if defined(FOG_BORDER)
                #if defined(SHAPE_SPHERE)
                //计算采样点距离盒子边缘还有多远，然后生成一个 0~1 的边缘衰减权重，乘到密度上。
                float3 centerToSample = samplePositionWS - _BoundsCenter.xyz;
                float radiusSqr = dot(centerToSample,centerToSample);
                float borderAmount = 1.0 - saturate((radiusSqr - _BoundsBorder.y) / max(_BoundsBorder.x,0.0001));
                densityData.a *= borderAmount * borderAmount;
                 #else  
                //计算采样点距离中心的水平距离
                float2 distanceXZ = abs(samplePositionWS.xz - _BoundsCenter.xz);
                float2 borderSize = max(_BoundsBorder.xz,float2(0.0001,0.0001));//获取淡出宽度
                float2 border01 = saturate((distanceXZ - _BoundsBorder.yw) / borderSize);//计算进入淡出的比例
                float borderAmount = 1.0 - max(border01.x,border01.y);//只要碰到 X 或 Z 任意一个方向，就应该开始淡出。
                densityData.a *= borderAmount * borderAmount;
                  #endif
                #endif
                
                densityData.a = max(densityData.a,0.0);

                return densityData;
            }
            
            bool IsFogSkyRawDepth(float rawDepth)
            {
                #if UNITY_REVERSED_Z
                    return rawDepth <= 0.000001;
                #else
                    return rawDepth >= 0.999999;
                #endif
            }

            // 云距雾权重 + 超级风暴外圈柔和吃雾：
            // 1) 风暴中心/内壁保持清澈免雾，风暴中圈至外圈(0.32~1.02)平滑吃进柔和雾气，消除外圈生硬切割感；
            // 2) 外围普通云按真实 3D 云距(18~95km)实现“近淡雾保浓郁实感 → 远浓雾虚化淡出”纵深层次；
            // 3) 纯天空像素保持 100% 远景雾遮盖。
            half GetSuperstormFogMask(float2 screenUV, float3 rayStart, float3 rayDir)
            {
                half protectStrength = saturate((half)_FogProtectionParams.y);
                half stormActiveWeight = saturate((half)_CloudStormFogProtect.w);
                if (protectStrength <= 0.001h || stormActiveWeight <= 0.001h) return 1.0h;
                half4 cloudData = SAMPLE_TEXTURE2D_LOD(_CloudTex_LSPP, sampler_LinearClamp, screenUV, 0.0);
                half cloudAlpha = saturate(cloudData.a);
                if (cloudAlpha <= 0.005h) return 1.0h;
                float cloudDist = max(cloudData.g * max(_CloudDistanceScale_LSPP, 1.0), 1.0);
                half cloudPresence = smoothstep(0.08h, 0.55h, cloudAlpha);

                float nearCloudStart = max(26000.0, _CloudStormFogProtect.z * 0.95);
                float farCloudDist = max(_CloudFogFarDistance > 1000.0 ? _CloudFogFarDistance : 96000.0, nearCloudStart + 5000.0);
                float cloudDist01 = smoothstep(nearCloudStart, farCloudDist, cloudDist);
                float cloudDistCurve = cloudDist01 * cloudDist01;
                half nearCloudFogMin = saturate((half)_FogProtectionParams.w);
                half normalCloudFogFactor = lerp(nearCloudFogMin, 1.0h, (half)cloudDistCurve);
                half distFogMask = lerp(1.0h, normalCloudFogFactor, cloudPresence * protectStrength * stormActiveWeight);

                float3 cloudPosWS = rayStart + rayDir * cloudDist;
                float stormRNorm = length(cloudPosWS.xz - _CloudStormFogProtect.xy) / max(_CloudStormFogProtect.z, 100.0);
                float outerRimFog = saturate(_FogProtectionParams.z);
                float coreStart = lerp(0.68, 0.18, outerRimFog);
                float coreEnd = lerp(0.98, 0.56, outerRimFog);
                float stormCoreProtect = 1.0 - smoothstep(coreStart, coreEnd, stormRNorm);
                float stormOuterProtect = (1.0 - smoothstep(0.58, 1.02, stormRNorm)) * (1.0 - outerRimFog);
                float stormProtect = saturate(max(stormCoreProtect, stormOuterProtect)) * (float)stormActiveWeight;
                half stormFogMask = 1.0h - (half)saturate(stormProtect * cloudPresence * protectStrength);
                return min(distFogMask, stormFogMask);
            }

            half4 GetDistantFogColor(float3 rayStart,float3 rayDir,float rayLength,float4 screenPos,float2 pixelPosition)
{
    float2 uv = screenPos.xy / screenPos.w;
    float rawDepth = SampleGlobalFogDepth(uv);
    bool isSky = IsFogSkyRawDepth(rawDepth);
    if (_FogProtectionParams.x > 0.5 && !isSky) return 0.0h;
    half stormFogMask = isSky ? GetSuperstormFogMask(uv, rayStart, rayDir) : 1.0h;
    if (stormFogMask <= 0.001h) return 0.0h;

    float cameraClip = _ProjectionParams.z; // 当前相机远裁剪面
    float maxDepth = cameraClip * 0.99;
    float t1;
    if (isSky)
    {
        // 天空像素统一采用球面等距（相机远裁剪半径），彻底消除透视远裁剪平面导致的“屏幕中间弱、左右四角强”畸变
        t1 = cameraClip;
    }
    else
    {
        t1 = rayLength; // 这条远景雾射线理论上的最大长度
        ClampRayDepth(rayStart,screenPos,t1); // 截断到当前像素真正可见的场景表面
        t1 = min(t1, cameraClip); // 远端实体表面同步收敛到球面远距，与天空无缝衔接
    }
    float startDistance = min(_DistantFogData.x,maxDepth); // 保证远景雾起点不会超过远裁剪面

    float distanceTerm = max((t1 - startDistance) * _DistantFogData.y,0.0);
    float fogTerm = distanceTerm * (1.0 + _DistantFogData.w); // 所有高度共用同一个密度权重
                
    half fogAlpha = (1.0 - exp2(-fogTerm)) * _DistantFogColor.a * stormFogMask;
    half lightDistribution = (isSky || t1 > maxDepth) ? (half)GetLightDistribution(rayDir) : 1.0h;
    half3 directFogRGB = _DistantFogColor.rgb * _LightColor.rgb * lightDistribution;
    half3 ambientFogRGB = _DistantFogColor.rgb * _AmbientLightColor.rgb;
    half3 fogRGB = directFogRGB + ambientFogRGB;
    float dither = (InterleavedGradientNoise(pixelPosition,0) - 0.5) * saturate(fogAlpha * 4.0); // 固定在屏幕像素上，弱雾处减弱扰动
    float3 ditherStep = float3(1.0 / 128.0,1.0 / 128.0,1.0 / 64.0) * saturate(fogRGB * 2.0); // 近似 R11G11B10 亮部量化步长，暗处降低幅度
    return half4(fogRGB * fogAlpha + dither * ditherStep,fogAlpha);
}          
            

            //--------------------体积雾采样--------------------
            half4 GetFogColor(float3 rayStart,float3 rayDir,float t0,float t1,float2 screenUV,float jitter)
{
                half lightDistribution = (half)GetLightDistribution(rayDir);
              float jittering = saturate(_RayMarchSettings.z);
float stepping = _RayMarchSettings.x;
float minStepping = _RayMarchSettings.w;
float pathLength = max(t1 - t0,0.0);
if(pathLength <= 0.0001) return half4(0.0,0.0,0.0,0.0);

float targetStep = minStepping + max(log(pathLength),0.0) * stepping;
int sampleCount = min(64,max(1,(int)ceil(pathLength / max(targetStep,0.0001))));
float currentStep = pathLength / sampleCount;
float sampleOffset01 = lerp(0.5,jitter,jittering); // 0为区间中点，1为区间内随机位置
half4 finalColor = half4(0.0,0.0,0.0,1.0);

#if defined(DEPTH_GRADIENT)
    float depthGradientScale = length(rayDir.xz) * _DistanceData.z; // 每单位射线距离对应的水平距离比例
#endif
#if defined(HEIGHT_GRADIENT)
    float boundsBottom = _BoundsCenter.y - _BoundsExtents.y;
    float heightGradientScale = rcp(max(_BoundsExtents.y * 2.0,0.0001));
#endif
#if defined(NATIVE_LIGHTS) && (defined(_ADDITIONAL_LIGHTS) || defined(_FORWARD_PLUS))
    uint additionalLightCount = GetAdditionalLightsCount();
#endif

    [loop]
for(int iteration = 0;iteration < 64;iteration++)
{
    if(iteration >= sampleCount) break;

    float sampleDistance = t0 + (iteration + sampleOffset01) * currentStep;
    float3 samplePosition = rayStart + rayDir * sampleDistance;
    float shiftedHeight = samplePosition.y - _VerticalOffset; // 噪声和高度渐变共用偏移后的高度

        // densityData.a → Beer-Lambert光学厚度
        // densityData.rgb → 当前雾段颜色
        half4 densityData = SampleDensity(samplePosition,shiftedHeight);
        //--------------------高度密度衰减--------------------
        half heightFade = 1.0h;
        #if defined(HEIGHT_GRADIENT)
            float heightRemaining = 1.0 - saturate((shiftedHeight - boundsBottom) * heightGradientScale);
            heightFade = pow(heightRemaining,_HeightFadePower); // 指数越小，同一高度保留的密度越多
        #endif

        //--------------------距离淡入--------------------
        half distanceFade = 1.0;

        #if defined(FOG_DISTANCE)
            distanceFade = _DistanceData.w > 0.0 ? saturate(sampleDistance * _DistanceData.w) : 1.0;
        #endif

        //--------------------当前采样点密度--------------------
        half localDensity = densityData.a * heightFade * distanceFade;

        if(localDensity > 0)
        {
            //--------------------基础光照--------------------
            half deepDensity = saturate(localDensity);
            half deepFactor = saturate(1.0 - deepDensity * _DeepObscurance);
            half3 sampleColor = densityData.rgb;
            #if defined(DEPTH_GRADIENT)
                sampleColor *= lerp(_DepthNearColor.rgb,_DepthFarColor.rgb,saturate(sampleDistance * depthGradientScale));
            #endif
            half3 mediumColor = sampleColor * deepFactor;
            half3 directFogRGB = _LightColor.rgb * lightDistribution * mediumColor; // 直射光受到太阳相位函数影响
            half3 ambientFogRGB = _AmbientLightColor.rgb * mediumColor; // 环境光没有固定方向
            //--------------------主光实时阴影--------------------
            half shadow = 1.0;

            #if defined(FOG_SHADOWS) && (defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE))
                if(sampleDistance < _ShadowMaxDistance)
                {
                    float4 shadowCoord = TransformWorldToShadowCoord(samplePosition);
                    shadow = MainLightRealtimeShadow(shadowCoord);
                }
            #endif

            half shadowVisibility = lerp(1.0h,shadow,_ShadowIntensity);
            directFogRGB *= shadowVisibility; // 主光阴影只遮挡太阳直射光
            localDensity *= lerp(1.0h,shadow,_ShadowCancellation);

            //--------------------主光Cookie--------------------
            #if defined(FOG_COOKIE) && defined(_LIGHT_COOKIES)
                directFogRGB *= SampleMainLightCookie(samplePosition);
            #endif

            half3 fogRGB = directFogRGB + ambientFogRGB;

            //--------------------标准附加灯光--------------------
            #if defined(NATIVE_LIGHTS) && (defined(_ADDITIONAL_LIGHTS) || defined(_FORWARD_PLUS))
                InputData inputData = (InputData)0;
                inputData.positionWS = samplePosition;
                inputData.normalizedScreenSpaceUV = screenUV;

                LIGHT_LOOP_BEGIN(additionalLightCount)
                    Light additionalLight = GetAdditionalLight(lightIndex,samplePosition,half4(1.0h,1.0h,1.0h,1.0h));
                    half3 additionalLightRGB = additionalLight.color * additionalLight.distanceAttenuation * additionalLight.shadowAttenuation;
                    fogRGB += additionalLightRGB * mediumColor;
                LIGHT_LOOP_END
            #endif

            //--------------------Beer-Lambert--------------------
            half opticalDepth = localDensity * currentStep;
            half stepTransmission = exp(-opticalDepth * _Density);
            half sampleOpacity = 1.0 - stepTransmission;

            #if defined(FOG_MULTIPLE_SCATTERING)
                half accumulatedOpacity = saturate(1.0h - finalColor.a); //前面路径已经积累的雾量
                half multipleScatteringMask = saturate(accumulatedOpacity + sampleOpacity); //厚雾和当前高密度段获得更多间接光
                half3 mainLightColor = _LightColor.rgb;
                half3 bouncedLight = _AmbientLightColor.rgb + mainLightColor * lerp(0.05h,0.25h,shadowVisibility); //只保留少量主光反弹，避免洗掉阴影
                // 尊重深层遮蔽 mediumColor，避免调暗雾色或拉高深层遮蔽时被多重散射洗回灰白
                fogRGB += bouncedLight * lerp(mediumColor, sampleColor, 0.35h) * multipleScatteringMask * saturate(_MultipleScatteringIntensity);
            #endif

            finalColor.rgb += fogRGB * sampleOpacity * finalColor.a;
            finalColor.a *= stepTransmission;

            if(finalColor.a < 0.03) break; // 保留已经积分出的透射率
        }

    }

    finalColor.a = 1.0 - finalColor.a;
    return finalColor;
}

            //--------------------片元阶段--------------------
            half4 Frag(Varyings i) : SV_Target
            {
#if defined(DEBUG_DISPLAY)
                if(_DebugSceneOverrideMode == DEBUGSCENEOVERRIDEMODE_OVERDRAW) discard; // 体积雾代理网格不参与计数
#endif
                float2 screenUV = i.positionCS.xy / _ScaledScreenParams.xy;
                float maxFogDistance = _MaxDistanceData.x;
                float maxDistanceFadeLength = _MaxDistanceData.y;
                float3 rayStart = _WorldSpaceCameraPos.xyz;
                float3 rayVector = i.positionWS - rayStart;
                float rayLength = length(rayVector);
                float3 rayDir = rayVector / max(rayLength,0.0001);

                #if defined(DISTANT_FOG)
                    return GetDistantFogColor(rayStart,rayDir,rayLength,i.screenPos,i.positionCS.xy);
                #endif

                float2 depthUV = i.screenPos.xy / i.screenPos.w;
                float rawDepth = SampleGlobalFogDepth(depthUV);
                bool isSky = IsFogSkyRawDepth(rawDepth);
                // 仅作用于天空与远景体积云时，直接跳过近景不透明物体与实体陨石（同时节省整段 64 步 Raymarch）
                if (_FogProtectionParams.x > 0.5 && !isSky) return 0.0h;
                // 保护近景超级风暴云：风暴本体像素直接跳过雾步进，仅允许雾遮挡风暴外围远景普通云
                half stormFogMask = isSky ? GetSuperstormFogMask(depthUV, rayStart, rayDir) : 1.0h;
                if (stormFogMask <= 0.001h) return 0.0h;

                float t0,t1;

                #if defined(SHAPE_SPHERE)
                    SphereIntersection(rayStart,rayDir,t0,t1);
                    if(t0 >= t1) return 0.0;
                #else
                    float3 boxMin = _BoundsCenter.xyz - _BoundsExtents.xyz;
                    float3 boxMax = _BoundsCenter.xyz + _BoundsExtents.xyz;
                    if(!RayBoxIntersection(rayStart,rayDir,boxMin,boxMax,t0,t1)) return 0.0;
                #endif

                ClampRayDepth(rayStart,i.screenPos,t1);
                t1 = min(maxFogDistance,t1);
                if(t0 >= t1) return 0.0;

                float maxDistanceFade = saturate((maxFogDistance - t0) / max(maxDistanceFadeLength,0.0001));
                maxDistanceFade *= maxDistanceFade;
                maxDistanceFade *= maxDistanceFade;
                
                float jitter = GetRayJitter(i.positionCS.xy);// 根据当前屏幕像素生成 0~1 随机值，用于错开相邻像素的 Ray March 起始采样位置
                half4 fogColor = GetFogColor(rayStart,rayDir,t0,t1,screenUV,jitter); // 执行体积雾积分，jitter 只负责扰动第一采样点
                float dithering = _RayMarchSettings.y; // Profile Dither 强度，与 Ray March Jitter 本身不是同一个功能
                fogColor.rgb = max(0,fogColor.rgb - jitter * dithering); // 用同一随机值轻微扰动最终雾 RGB，打散颜色量化产生的 Banding
                fogColor *= _LightColor.a; // 在积分完成后应用 Albedo Alpha，整体控制雾的颜色与透明度贡献
                fogColor *= maxDistanceFade * stormFogMask; // 根据最大可视距离与风暴保护域进行整体淡出
                return fogColor; // 返回已经完成积分、Dither 和距离淡出的预乘 Alpha 雾颜色
            }
            ENDHLSL
        }

        Pass
        {
            Name "NoiseTurbulence"
            Tags { "LightMode"="GlobalFogNoiseTurbulence" }
            Blend Off
            ZTest Always
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex NoiseVert
            #pragma fragment NoiseTurbulenceFrag

            TEXTURE2D(_NoiseInputTex);SAMPLER(sampler_NoiseInputTex);

            float _TurbulenceAmount;
            float _NoiseStrength;
            float _NoiseFinalMultiplier;

            struct NoiseAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct NoiseVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            NoiseVaryings NoiseVert(NoiseAttributes v)
            {
                NoiseVaryings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half NoiseTurbulenceFrag(NoiseVaryings i) : SV_Target
            {
                float sinValue,cosValue;
                sinValue = sin(_TurbulenceAmount);
                cosValue = cos(_TurbulenceAmount);
                
                half4 p0 = SAMPLE_TEXTURE2D_LOD(_NoiseInputTex,sampler_NoiseInputTex,i.uv,0.0);
                half4 p1 = SAMPLE_TEXTURE2D_LOD(_NoiseInputTex,sampler_NoiseInputTex,i.uv + 0.25,0.0);
                half4 r0 = lerp(p0,p1,sinValue * 0.5 + 0.5);
                
                half4 p2 = SAMPLE_TEXTURE2D_LOD(_NoiseInputTex,sampler_NoiseInputTex,i.uv + 0.5,0.0);
                half4 p3 = SAMPLE_TEXTURE2D_LOD(_NoiseInputTex,sampler_NoiseInputTex,i.uv + 0.75,0.0);
                half4 r1 = lerp(p2,p3,cosValue * 0.5 + 0.5);
                
                half noise = 1.0h - max(r0.r,r1.r);
                half signedDensity = (1.0h - noise * _NoiseStrength) * _NoiseFinalMultiplier;
                half erosionSoftness = 0.1h;
                half transition01 = saturate((signedDensity + erosionSoftness) / (2.0h * erosionSoftness));
                half softenedDensity = erosionSoftness * transition01 * transition01;
                noise = saturate(lerp(softenedDensity,signedDensity,step(erosionSoftness,signedDensity)));
                return noise;
            }
            ENDHLSL
        }
        Pass
        {
            Name "NoiseLighting"
            Tags { "LightMode"="GlobalFogNoiseLighting" }
            Blend Off
            ZTest Always
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex NoiseLightingVert
            #pragma fragment NoiseLightingFrag

            TEXTURE2D(_NoiseInputTex);SAMPLER(sampler_NoiseInputTex);

            half4 _NoiseBaseColor;
            half4 _SpecularColor;
            half4 _SunDir;
            half _SpecularIntensity;
            float _SpecularThreshold;

            struct NoiseLightingAttributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct NoiseLightingVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            NoiseLightingVaryings NoiseLightingVert(NoiseLightingAttributes v)
            {
                NoiseLightingVaryings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 NoiseLightingFrag(NoiseLightingVaryings i) : SV_Target
            {
                //给已经处理好的噪声加上“雾颜色”和“太阳方向伪高光”，生成最终给 Ray March 用的噪声纹理。
                //非线性增强。低强度：变化小 高强度 : 增长更明显
                half3 specularColor = _SpecularColor.rgb * ((1.0 + _SpecularIntensity) * _SpecularIntensity);
                half3 baseColor = _NoiseBaseColor.rgb * 0.5; //基础雾颜色 乘0.5是因为不希望基础颜色过亮。
                // 高光随基础雾色亮度收敛，避免把雾色拉暗/拉黑时仍被亮白高光顶成灰白
                half baseLumaScale = saturate(dot(max(_NoiseBaseColor.rgb, 0.0h), half3(0.299h, 0.587h, 0.114h)) * 2.0h);
                half3 highlightColor = specularColor * (0.5h * baseLumaScale);//高光颜色减半并随雾底色压暗
                float2 sunXZ = -_SunDir.xz;//取太阳方向在水平面（XZ平面）上的投影，并反转方向，让它指向太阳。
                float sunXZLength = max(length(sunXZ),0.0001);
                //沿太阳方向移动一点距离，去看看附近密度。
                float2 lightOffset = sunXZ / sunXZLength * 0.3;//归一化,*0.3 是为了控制采样距离
                
                half density = SAMPLE_TEXTURE2D(_NoiseInputTex,sampler_NoiseInputTex,i.uv).r;
                //沿太阳方向读取邻居密度
                half neighbourDensity = SAMPLE_TEXTURE2D(_NoiseInputTex,sampler_NoiseInputTex,i.uv + lightOffset).r;
                //根据密度差值决定是云的内部还是云边
                half edgeLight = saturate((density - neighbourDensity) * _SpecularThreshold);
                half3 finalColor = baseColor + highlightColor * edgeLight;
                return half4(finalColor,density);
            }
            ENDHLSL
        }

       Pass
        {
            Name "LightBufferBlend"
            Tags { "LightMode"="GlobalFogLightBufferBlend" }
            ZTest Always
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex FogPostVert
            #pragma fragment FogLightBufferBlendFrag
            #pragma multi_compile_local_fragment _ DITHER
            ENDHLSL
        }

Pass
{
    Name "DownscaleDepth"
    Tags { "LightMode"="GlobalFogDownscaleDepth" }

    Blend Off
    ZTest Always
    ZWrite Off
    Cull Off

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment DownscaleDepthFrag

    float4 DownscaleDepthFrag(FogPostVaryings i) : SV_Target
    {
        float2 uv = UnityStereoTransformScreenSpaceTex(i.uv);
        float rawDepth = SampleGlobalFogDepth(uv); // 从全分辨率Camera Depth采样
        return float4(rawDepth,0.0,0.0,1.0); // 写入低分辨率RFloat深度RT
    }
    ENDHLSL
}
    
Pass
{
    Name "DepthAwareUpscalingBlend"
    Tags { "LightMode"="GlobalFogDepthAwareUpscalingBlend" }

    Blend One OneMinusSrcAlpha
    ZTest Always
    ZWrite Off
    Cull Off

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment DepthAwareUpscalingFrag
    #pragma multi_compile_local_fragment _ DITHER

    float _DownscalingEdgeDepthThreshold;

    half4 DepthAwareUpscalingFrag(FogPostVaryings i) : SV_Target
    {
        float2 centerUV = UnityStereoTransformScreenSpaceTex(i.uv);
        float fullDepth = SampleGlobalFogDepth(centerUV);
        float2 halfTexel = _GlobalFogDownsampledDepth_TexelSize.xy * 0.5; // 低分辨率Depth的半个Texel偏移

        float2 uv00 = centerUV + halfTexel * float2(-1.0,-1.0);
        float2 uv10 = centerUV + halfTexel * float2(1.0,-1.0);
        float2 uv01 = centerUV + halfTexel * float2(-1.0,1.0);
        float2 uv11 = centerUV + halfTexel * float2(1.0,1.0);

        float4 lowDepths;
        // 用围绕centerUV偏移出来的4个UV，采样对应的低分辨率深度。
        lowDepths.x = SAMPLE_TEXTURE2D_X(_GlobalFogDownsampledDepth,sampler_LinearClamp,uv00).r;
        lowDepths.y = SAMPLE_TEXTURE2D_X(_GlobalFogDownsampledDepth,sampler_LinearClamp,uv10).r;
        lowDepths.z = SAMPLE_TEXTURE2D_X(_GlobalFogDownsampledDepth,sampler_LinearClamp,uv01).r;
        lowDepths.w = SAMPLE_TEXTURE2D_X(_GlobalFogDownsampledDepth,sampler_LinearClamp,uv11).r;

        float4 depthDifferences = abs(fullDepth.xxxx - lowDepths);
        float2 fogUV = centerUV;

        if(any(depthDifferences > _DownscalingEdgeDepthThreshold)) // 深度差超过阈值时，改用深度最接近当前像素的Fog样本
        {
            float minimumDifference = depthDifferences.x;
            fogUV = uv00;

            if(depthDifferences.y < minimumDifference)
            {
                minimumDifference = depthDifferences.y;
                fogUV = uv10;
            }

            if(depthDifferences.z < minimumDifference)
            {
                minimumDifference = depthDifferences.z;
                fogUV = uv01;
            }

            if(depthDifferences.w < minimumDifference)
            {
                fogUV = uv11;
            }
        }

        half4 fogColor = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,fogUV); // 深度只负责选择UV，最终采样的是Fog颜色
        return ApplyFogPostDither(fogColor,centerUV);
    }
    ENDHLSL
}
    Pass
{
    Name "BlurHorizontal"
    Tags { "LightMode"="GlobalFogBlurHorizontal" }
    ZTest Always
    Cull Off
    ZWrite Off
    Blend Off

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment FogBlurHorizontalFrag
    #pragma multi_compile_local_fragment _ EDGE_PRESERVE EDGE_PRESERVE_UPSCALING
    ENDHLSL
}

Pass
{
    Name "BlurVertical"
    Tags { "LightMode"="GlobalFogBlurVertical" }
    ZTest Always
    Cull Off
    ZWrite Off
    Blend Off

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment FogBlurVerticalFrag
    #pragma multi_compile_local_fragment _ EDGE_PRESERVE EDGE_PRESERVE_UPSCALING
    ENDHLSL
}

Pass
{
    Name "BlurVerticalAndBlend"
    Tags { "LightMode"="GlobalFogBlurVerticalAndBlend" }
    ZTest Always
    Cull Off
    ZWrite Off
    Blend One OneMinusSrcAlpha

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment FogBlurVerticalAndBlendFrag
    #pragma multi_compile_local_fragment _ EDGE_PRESERVE EDGE_PRESERVE_UPSCALING
    #pragma multi_compile_local_fragment _ DITHER
    ENDHLSL
}

Pass
{
    Name "BlurVerticalFinal"
    Tags { "LightMode"="GlobalFogBlurVerticalFinal" }
    ZTest Always
    Cull Off
    ZWrite Off
    Blend Off

    HLSLPROGRAM
    #pragma target 3.0
    #pragma vertex FogPostVert
    #pragma fragment FogBlurVerticalFrag
    #pragma multi_compile_local_fragment _ EDGE_PRESERVE EDGE_PRESERVE_UPSCALING
    ENDHLSL
}        

    }
}
