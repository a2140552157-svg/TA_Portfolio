Shader "0YZLibrary/Rock_PBR"
{
    Properties
    {
        [Header(Base Surface)]
        [MainTexture] _BaseMap ("BaseColor (sRGB)", 2D) = "white" {}
        [MainColor]   _BaseColor ("Base Color Tint", Color) = (1, 1, 1, 1)

        [Header(Normal)]
        [Normal] _NormalMap ("Normal Map (Linear)", 2D) = "bump" {}
        _NormalScale ("Normal Scale", Range(0.0, 2.0)) = 1.0

        [Header(Packed PBR Mask Map)]
        _MaskMap ("Mask Map (R:Metal G:AO B:Height A:Rough)", 2D) = "white" {}
        _DisplacementStrength ("Vertex Displacement (B:Height)", Range(0.0, 0.5)) = 0.08
        _DisplacementMidLevel ("Displacement Mid Level", Range(0.0, 1.0)) = 0.5
        _ParallaxStrength ("Parallax Strength (B:Height)", Range(0.0, 0.08)) = 0.0
        _Roughness ("Roughness Scale (A)", Range(0.04, 1.0)) = 1.0
        _Metallic ("Metallic Scale (R)", Range(0.0, 1.0)) = 1.0
        _AOStrength ("AO Strength (G)", Range(0.0, 1.0)) = 1.0

        [Header(Emission)]
        _EmissionMap ("Emissive Map (sRGB)", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color (HDR)", Color) = (1, 1, 1, 1)
        _EmissionIntensity ("Emission Intensity", Range(0.0, 20.0)) = 2.0

        [Header(Giant Meteor Bottom)]
        [HideInInspector] _Stage2MeteorScreen ("第二镜屏幕范围", Vector) = (0,0,0,0)
        [HideInInspector] _Stage2MeteorHeight ("第二镜高度参数", Vector) = (0,0,0,0)
        [HideInInspector] _Stage3BottomGlow ("第三镜底部金光", Vector) = (0,-1,0,0)
        [HDR] _BottomTint ("整颗陨石环境色", Color) = (1,0.46,0.21,1)
        _BottomTintStrength ("环境染色强度", Range(0,2)) = 0.32
        _TintAddStrength ("加法强度", Range(0,2)) = 0.1
        _TintCoverage ("全身基础染色强度占比", Range(0,1)) = 0.65
        _BottomEmissionScale ("底部自发光倍率", Range(0,2)) = 0.8
        _EmissionFadeStart ("自发光边缘柔和宽度", Range(0,1)) = 0.05
        _EmissionFadeEnd ("自发光从顶部消隐进度", Range(0,1)) = 0.62

        _OverlayStrength ("SP叠加烧红强度",Range(0,1)) = 0.92
        _OverlayExposure ("叠加前基底明暗拉伸",Range(0.2,6)) = 2.2
        _OverlayContrast ("岩石块面对比度",Range(0.5,3)) = 1.45
        _OverlayDarkColor ("暗部压深血红色",Color) = (0.28,0.012,0.004,1)
        _OverlayMidTint ("SP Overlay 叠加主色",Color) = (0.98,0.24,0.04,1)
        [HDR] _OverlayBrightColor ("亮部炽橙红色",Color) = (1.65,0.36,0.05,1)
        _OverlayBrightness ("叠加后整体亮度倍率",Range(0.2,4)) = 1.35

        [Header(Stage2 Ablation Fire Ring)]
        [NoScaleOffset] _FireRingNoiseMap ("烧蚀火环噪声 (R大瓣 G火舌 B焦烟)",2D) = "gray" {}
        _FireRingIntensity ("火环总强度",Range(0,3)) = 1.0
        _FireRingHeight ("火环基准高度 (0底~1顶)",Range(0,0.95)) = 0.62
        _FireRingMacroTilingU ("大云瓣周向数量",Range(1,16)) = 4
        _FireRingMacroAmp ("大云瓣起伏幅度",Range(0,0.25)) = 0.085
        _FireRingMacroSpeed ("大云瓣翻滚速度",Range(-2,2)) = 0.22
        _FireRingSpikeTilingU ("火舌周向密度",Range(2,40)) = 14
        _FireRingSpikeTilingV ("火舌纵向拉伸",Range(0.2,6)) = 1.6
        _FireRingSpikeAmp ("火舌锯齿冲高幅度",Range(0,0.25)) = 0.075
        _FireRingSpikeSpeed ("火舌上窜速度",Range(0,6)) = 1.85
        _FireRingRockDistort ("岩石凹凸咬合度",Range(0,0.1)) = 0.025
        _FireRingCoreWidth ("核心金白火线宽度",Range(0.005,0.12)) = 0.024
        _FireRingOuterWidth ("外沿炽橙火舌宽度",Range(0.01,0.25)) = 0.085
        _FireRingCharWidth ("火线下方焦暗云瓣宽度",Range(0.02,0.45)) = 0.22
        _FireRingCharStrength ("焦暗云瓣压暗强度",Range(0,1)) = 0.82
        _FireRingCharColor ("焦暗云瓣底色",Color) = (0.06,0.018,0.01,1)
        [HDR] _FireRingCoreColor ("火线核心金白色 (HDR)",Color) = (5.5,4.0,1.8,1)
        [HDR] _FireRingMidColor ("火舌中段炽橙色 (HDR)",Color) = (3.6,1.15,0.18,1)
        [HDR] _FireRingOuterColor ("火尾深红辉光色 (HDR)",Color) = (1.8,0.22,0.04,1)
        _FireRingRimBoost ("边缘轮廓火光增强",Range(0,2)) = 0.65

        [Header(Stage2 Fixed Fire Collar)]
        _CollarIntensity ("固定火环强度",Range(0,4)) = 1.6
        _CollarStartDeg ("火环固定位置 (底端0°~赤道90°)",Range(0,110)) = 56
        _CollarBandDeg ("毛刷火线宽度 (度)",Range(1,15)) = 6.5
        _CollarMacroTilingU ("大云瓣数量",Range(2,16)) = 7
        _CollarMacroAmpDeg ("大云瓣起伏幅度 (度)",Range(0,20)) = 11.5
        _CollarLobeRollSpeed ("云瓣蠕动速度",Range(-1,1)) = 0.14
        _CollarBackOffsetDeg ("后层云瓣上错角度 (度)",Range(0,20)) = 7.5
        _CollarBackIntensity ("后层云瓣火光倍率",Range(0,1.2)) = 0.62
        _CollarCharDeg ("下方焦暗浓烟云瓣厚度 (度)",Range(0,40)) = 24
        _CollarCharStrength ("焦暗浓烟压暗强度",Range(0,1)) = 0.88
        _CollarCharColor ("焦暗浓烟底色",Color) = (0.045,0.010,0.005,1)
        _CollarSpikeTilingU ("毛刷火丝周向密度",Range(4,48)) = 44
        _CollarSpikeSpeed ("火丝上窜速度",Range(0,6)) = 2.2
        [HDR] _CollarCoreColor ("火环核心金黄色 (HDR)",Color) = (4.8,2.85,0.65,1)
        [HDR] _CollarEdgeColor ("火环外沿炽橙色 (HDR)",Color) = (3.2,0.72,0.08,1)
        _CollarEdgeIntensity ("橙色外沿强度",Range(0,4)) = 1.0
        _CollarEdgeRange ("橙色外沿范围 (度)",Range(0,8)) = 0.8

        [Header(IBL and BRDF LUT)]
        [NoScaleOffset] _BRDFLUT ("BRDF LUT (Linear Clamp Uncompressed)", 2D) = "gray" {}
        [Toggle(_USE_CUSTOM_CUBEMAP)] _UseCustomCubeMap ("Use Custom Env CubeMap", Float) = 0
        [NoScaleOffset] _EnvCubeMap ("Custom Env CubeMap", Cube) = "" {}
        _IndirectDiffuseIntensity ("Indirect Diffuse (SH) Intensity", Range(0.0, 2.0)) = 1.0
        _IndirectSpecIntensity ("Indirect Specular (IBL) Intensity", Range(0.0, 2.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half4  _EmissionColor;
            half   _NormalScale;
            half   _DisplacementStrength;
            half   _DisplacementMidLevel;
            half   _ParallaxStrength;
            half   _Roughness;
            half   _Metallic;
            half   _AOStrength;
            half   _EmissionIntensity;
            half   _IndirectDiffuseIntensity;
            half   _IndirectSpecIntensity;
            half4 _BottomTint;
            float4 _Stage2MeteorHeight, _Stage2MeteorScreen;
            float4 _Stage3BottomGlow;
            half _BottomTintStrength, _TintCoverage, _BottomEmissionScale, _TintAddStrength;
            float _EmissionFadeStart, _EmissionFadeEnd;
            half _OverlayStrength, _OverlayExposure, _OverlayContrast, _OverlayBrightness;
            half4 _OverlayDarkColor, _OverlayMidTint, _OverlayBrightColor;
            float _FireRingIntensity, _FireRingHeight, _FireRingMacroTilingU, _FireRingMacroAmp;
            float _FireRingMacroSpeed, _FireRingSpikeTilingU, _FireRingSpikeTilingV, _FireRingSpikeAmp;
            float _FireRingSpikeSpeed, _FireRingRockDistort, _FireRingCoreWidth, _FireRingOuterWidth;
            float _FireRingCharWidth, _FireRingCharStrength, _FireRingRimBoost;
            half4 _FireRingCharColor, _FireRingCoreColor, _FireRingMidColor, _FireRingOuterColor;
            float _CollarIntensity, _CollarStartDeg, _CollarBandDeg;
            float _CollarMacroTilingU, _CollarMacroAmpDeg, _CollarSpikeTilingU, _CollarSpikeSpeed;
            float _CollarLobeRollSpeed, _CollarBackOffsetDeg, _CollarBackIntensity;
            float _CollarCharDeg, _CollarCharStrength, _CollarEdgeIntensity, _CollarEdgeRange;
            half4 _CollarCoreColor, _CollarEdgeColor, _CollarCharColor;
        CBUFFER_END

        TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap); // R:Metallic, G:AO, B:Height, A:Roughness
        float4 _Stage3MeteorStretchCenter, _Stage3MeteorStretchAxis;
        float4 _Stage4BottomGlowRange; // 底腹幂次、底核幂次、描边起点、终点，x 为零时沿用第三镜

        float3 ApplyStage3MeteorStretch(float3 ws)
        {
            if (_Stage2MeteorHeight.z > 0.5 && _Stage2MeteorScreen.z > 0.5 && abs(_Stage3MeteorStretchAxis.w) > 0.0001)
            {
                float3 rel = ws - _Stage3MeteorStretchCenter.xyz;
                ws += _Stage3MeteorStretchAxis.xyz * (dot(rel, _Stage3MeteorStretchAxis.xyz) * _Stage3MeteorStretchAxis.w);
            }
            return ws;
        }

        // 公共顶点高度置换：供 ForwardLit 与 DepthOnly 共享，保证颜色与深度轮廓严丝合缝
        float3 ApplyRockVertexDisplacement(float3 positionOS, float3 normalOS, float2 uv)
        {
            if (_DisplacementStrength > 0.0001)
            {
                float height = SAMPLE_TEXTURE2D_LOD(_MaskMap, sampler_MaskMap, uv, 0).b;
                positionOS += normalize(normalOS) * ((height - _DisplacementMidLevel) * _DisplacementStrength);
            }
            return positionOS;
        }
        ENDHLSL

        // ====================================================================
        // Pass 1: ForwardLit（手写 PBR + 顶点高度置换）
        // ====================================================================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _USE_CUSTOM_CUBEMAP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_EmissionMap);  SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_FireRingNoiseMap); SAMPLER(sampler_FireRingNoiseMap);
            TEXTURE2D(_BRDFLUT);      SAMPLER(sampler_BRDFLUT);
            TEXTURECUBE(_EnvCubeMap); SAMPLER(sampler_EnvCubeMap);
            half4 _EnvCubeMap_HDR;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3  normalWS   : TEXCOORD2;
                half4  tangentWS  : TEXCOORD3; // xyz: 世界切线, w: 副切线符号
                half   fogFactor  : TEXCOORD4;
                float2 screenYW : TEXCOORD6;
                nointerpolation float4 collarLimits : TEXCOORD7; // 下界距离、上界距离、云瓣与火毛周向重复数
                nointerpolation float4 fireLimits : TEXCOORD8; // 底焰高度范围、云瓣与主火舌周向重复数
                nointerpolation float fireFineTiling : TEXCOORD9;
                nointerpolation half3 emissionMul : TEXCOORD5; // 顶点预乘自发光颜色与强度
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // ----------------------------------------------------------------
            // 手写 PBR 核心数学函数
            // ----------------------------------------------------------------

            //--------------------第二境固定窄火环--------------------
            float BillowArch(float x)
            {
                float d = abs(frac(x) * 2.0 - 1.0);
                return 1.0 - d * d;
            }

            void EvaluateFireCollarLayer(float collarU,float polarDeg,float rockOffset,float baseCenterDeg,float phaseOffset,float layerFireScale,float layerCharScale,float4 limits,inout half3 finalColor,inout half3 emission)
            {
                float delta = polarDeg - baseCenterDeg - rockOffset;
                UNITY_BRANCH
                if (delta < -limits.x || delta > limits.y) return;
                //--------------------主瓣与副瓣取外轮廓--------------------
                float2 uvMacro = float2(collarU * limits.z + phaseOffset,polarDeg * 0.012 - _Time.y * _CollarLobeRollSpeed);
                float3 nMacro = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uvMacro,0).rgb;
                float rCentered = nMacro.r - 0.5;
                float uWarp = collarU + rCentered * 0.075 + phaseOffset;
                float archMain = BillowArch(uWarp * limits.z);
                float archSub = BillowArch(uWarp * (limits.z * 2.0) + 0.37);
                float lobe = max(archMain * (0.68 + nMacro.r * 0.42),archSub * (0.46 + nMacro.b * 0.36));
                float d = delta - lobe * _CollarMacroAmpDeg;
                //--------------------浓烟压暗弱发光，保留高亮裂纹--------------------
                if (_CollarCharDeg > 0.0 && layerCharScale > 0.001 && _CollarCharStrength > 0.0)
                {
                    float smokeUpper = 1.0 - smoothstep(-1.0,0.9,d);
                    float smokeLower = smoothstep(-_CollarCharDeg,-_CollarCharDeg * 0.22,d + (nMacro.b - 0.5) * _CollarCharDeg * 0.65);
                    half smokeMask = saturate(smokeUpper * smokeLower * lerp(0.62,1.22,nMacro.b) * _CollarCharStrength * layerCharScale);
                    finalColor = lerp(finalColor,_CollarCharColor.rgb * lerp(0.5h,1.35h,(half)nMacro.b),smokeMask);
                    half crackKeep = smoothstep(0.9h,2.6h,max(emission.r,max(emission.g,emission.b)));
                    emission *= lerp(1.0h - 0.70h * smokeMask,1.0h,crackKeep);
                }
                //--------------------错速毛刷火丝与橙色光晕--------------------
                float haloRange = max(_CollarEdgeRange,0.5);
                float lobeScale = lerp(0.45,1.15,lobe);
                UNITY_BRANCH
                if (d < -max(_CollarBandDeg * 0.50,haloRange) || d > max(_CollarBandDeg * 2.3 * lobeScale,haloRange)) return;
                float2 uv1 = float2(collarU * limits.w + phaseOffset + rCentered * 0.03,polarDeg * 0.045 - _Time.y * _CollarSpikeSpeed);
                float2 uv2 = float2(collarU * round(limits.w * 1.65) + phaseOffset + 0.29,polarDeg * 0.068 - _Time.y * (_CollarSpikeSpeed * 1.45));
                float g1 = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uv1,0).g;
                float g2 = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uv2,0).g;
                float bristle = pow(saturate(g1 * 0.72 + g2 * 0.56),1.35);
                float crestRhythm = smoothstep(0.14,0.82,lobe);
                float flameReach = _CollarBandDeg * (0.35 + bristle * 1.95) * lobeScale;
                float bristleMask = smoothstep(-_CollarBandDeg * 0.50,0.0,d) * (1.0 - smoothstep(0.0,flameReach,d));
                bristleMask *= lerp(0.14,1.35,bristle) * lerp(0.42,1.15,crestRhythm);
                float coreReach = _CollarBandDeg * (0.20 + bristle * 0.65);
                float coreMask = smoothstep(-_CollarBandDeg * 0.30,0.0,d) * (1.0 - smoothstep(0.0,coreReach,d));
                coreMask *= bristle * crestRhythm;
                float haloMask = (1.0 - smoothstep(0.0,haloRange,abs(d))) * lerp(0.28,1.0,crestRhythm) * lerp(0.55,1.15,nMacro.b);
                half3 fire = _CollarEdgeColor.rgb * (bristleMask + haloMask * _CollarEdgeIntensity * 0.55h) + _CollarCoreColor.rgb * (coreMask * 1.15h);
                emission += fire * (_CollarIntensity * layerFireScale);
            }

            void ApplyFireCollar(float collarU,float polarDeg,float rockOffset,float4 limits,inout half3 finalColor,inout half3 emission)
            {
                UNITY_BRANCH
                if (_CollarBackIntensity > 0.001) EvaluateFireCollarLayer(collarU,polarDeg,rockOffset,_CollarStartDeg + _CollarBackOffsetDeg,0.41,_CollarBackIntensity,0.55,limits,finalColor,emission);
                EvaluateFireCollarLayer(collarU,polarDeg,rockOffset,_CollarStartDeg,0.0,1.0,1.0,limits,finalColor,emission);
            }

            half3 BlendOverlay(half3 baseCol,half3 blendCol)
            {
                half3 darkBranch = 2.0h * baseCol * blendCol;
                half3 lightBranch = 1.0h - 2.0h * (1.0h - baseCol) * (1.0h - blendCol);
                return lerp(darkBranch,lightBranch,step(0.5h,baseCol));
            }

            half Pow5_Custom(half x)
            {
                half x2 = x * x;
                return x2 * x2 * x;
            }

            // 1. 直接漫反射：Disney Burley（省略 1/π，与直接光 radiance 中的 π 精确抵消）
            half Fd_Burley_NoInvPi(half NdotL, half LdotH, half perceptualRoughness, half fresnelNdotV)
            {
                half f90 = 0.5h + 2.0h * perceptualRoughness * LdotH * LdotH;
                half lightScatter = 1.0h + (f90 - 1.0h) * Pow5_Custom(1.0h - NdotL);
                half viewScatter  = 1.0h + (f90 - 1.0h) * fresnelNdotV;
                return lightScatter * viewScatter;
            }

            // 2. 直接镜面反射 D 项：GGX（省略 1/π，与直接光 radiance 中的 π 精确抵消，复用预计算的 a2 / a2-1）
            half D_GGX_NoInvPi(half NdotH, half a2, half a2Minus1)
            {
                half denom = (NdotH * NdotH) * a2Minus1 + 1.0h;
                return a2 / max(denom * denom, 1e-6h);
            }

            // 3. 直接镜面反射 V 项（复用循环外预计算的 nvGeo = sqrt(NdotV²*(1-a2)+a2)）
            half V_SmithGGXCorrelated_Precomp(half NdotV, half NdotL, half a2, half oneMinusA2, half nvGeo)
            {
                half lambdaV = NdotL * nvGeo;
                half lambdaL = NdotV * sqrt(NdotL * NdotL * oneMinusA2 + a2);
                return 0.5h / max(lambdaV + lambdaL, 1e-5h);
            }

            // 4. 直接光菲涅耳项 F：Schlick 公式
            half3 F_Schlick_Custom(half LdotH, half3 F0)
            {
                return F0 + (1.0h - F0) * Pow5_Custom(saturate(1.0h - LdotH));
            }

            // 5. 间接镜面反射：感性菲涅耳公式（复用已计算的 fresnelNdotV）
            half3 F_SchlickRoughness_Precomp(half fresnelNdotV, half3 F0, half perceptualRoughness)
            {
                half3 maxReflect = max((half3)(1.0h - perceptualRoughness), F0);
                return F0 + (maxReflect - F0) * fresnelNdotV;
            }

            // 6. 间接镜面反射预过滤环境积分：根据反射向量 R 与粗糙度采样 CubeMap
            half3 SamplePrefilteredEnvironment(half3 R, half perceptualRoughness)
            {
                half mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;
                #if defined(_USE_CUSTOM_CUBEMAP)
                    half4 encodedCube = SAMPLE_TEXTURECUBE_LOD(_EnvCubeMap, sampler_EnvCubeMap, R, mip);
                    return DecodeHDREnvironment(encodedCube, _EnvCubeMap_HDR);
                #else
                    half4 encodedCube = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, R, mip);
                    return DecodeHDREnvironment(encodedCube, unity_SpecCube0_HDR);
                #endif
            }

            // 单盏直接光着色：复用循环外预计算的视角/粗糙度项，LdotH 与 VdotH 严格等价复用，1/π 与 π 代数抵消
            half3 EvaluateDirectLight(
                half3 N, half3 V, half3 L,
                half3 lightColor, half atten,
                half3 albedo, half oneMinusMetallic, half perceptualRoughness,
                half NdotV, half a2, half oneMinusA2, half a2Minus1, half nvGeo, half fresnelNdotV, half3 F0)
            {
                half NdotL = saturate(dot(N, L));
                if (NdotL <= 0.0h) return 0.0h;

                half3 H     = SafeNormalize(L + V);
                half  NdotH = saturate(dot(N, H));
                half  LdotH = saturate(dot(L, H)); // L/V 单位向量，LdotH === VdotH

                // 直接镜面反射：D * V * F（D 已与 radiance 的 PI 抵消 INV_PI）
                half  D = D_GGX_NoInvPi(NdotH, a2, a2Minus1);
                half  V_term = V_SmithGGXCorrelated_Precomp(NdotV, NdotL, a2, oneMinusA2, nvGeo);
                half3 F = F_Schlick_Custom(LdotH, F0);
                half3 directSpecular = D * V_term * F;

                // 直接漫反射：Burley 漫反射 + 金属度能量守恒
                half3 kD = (1.0h - F) * oneMinusMetallic;
                half3 directDiffuse = kD * albedo * Fd_Burley_NoInvPi(NdotL, LdotH, perceptualRoughness, fresnelNdotV);

                half3 radiance = lightColor * (atten * NdotL);
                return (directDiffuse + directSpecular) * radiance;
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float2 uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 displacedPosOS = ApplyRockVertexDisplacement(v.positionOS.xyz, v.normalOS, uv);

                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedPosOS);
                VertexNormalInputs   nrmInputs = GetVertexNormalInputs(v.normalOS, v.tangentOS);

                if (_Stage2MeteorHeight.z > 0.5 && _Stage2MeteorScreen.z > 0.5 && abs(_Stage3MeteorStretchAxis.w) > 0.0001)
                {
                    float4 cs = TransformWorldToHClip(ApplyStage3MeteorStretch(posInputs.positionWS));
                    o.positionCS = cs;
                    o.screenYW = float2(cs.y * 0.5 * _ProjectionParams.x + cs.w * 0.5, cs.w);
                }
                else
                {
                    o.positionCS = posInputs.positionCS;
                    o.screenYW = posInputs.positionNDC.yw;
                }
                o.positionWS  = posInputs.positionWS;
                o.uv          = uv;
                o.normalWS    = nrmInputs.normalWS;
                o.tangentWS   = half4(nrmInputs.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                o.emissionMul = _EmissionColor.rgb * _EmissionIntensity;
                if (_Stage2MeteorHeight.z > 0.5 && _Stage2MeteorScreen.z > 0.5)
                {
                    if (_FireRingIntensity > 0.001)
                    {
                        float shift = _FireRingMacroAmp + 0.5 * _FireRingRockDistort;
                        float minH = _FireRingHeight - shift - max(_FireRingCharWidth * 1.28,_FireRingCoreWidth * 1.4);
                        float flameReach = _FireRingSpikeAmp + max(_FireRingCoreWidth * 2.1,_FireRingOuterWidth * 1.35);
                        float maxH = _FireRingHeight + shift + max(0.02,flameReach); // 焦暗带上沿也会越过基准线
                        o.fireLimits = float4(minH,maxH,round(_FireRingMacroTilingU),round(_FireRingSpikeTilingU));
                        o.fireFineTiling = round(_FireRingSpikeTilingU * 1.65);
                    }
                    if (_CollarIntensity > 0.001)
                    {
                        float haloRange = max(_CollarEdgeRange,0.5);
                        float below = max(_CollarCharDeg * 1.35,max(_CollarBandDeg * 0.5,haloRange));
                        float above = _CollarMacroAmpDeg * 1.15 + max(_CollarBandDeg * 2.81,haloRange); // 最长火丝为 2.3 × 1.22 倍宽度
                        o.collarLimits = float4(below,above,max(1.0,round(_CollarMacroTilingU)),max(2.0,round(_CollarSpikeTilingU)));
                    }
                }
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                // 构建世界空间 TBN 基底
                half3 N_geo = normalize(i.normalWS);
                half3 T_ws  = normalize(i.tangentWS.xyz);
                half3 B_ws  = normalize(cross(N_geo, T_ws) * i.tangentWS.w);
                half3 V     = normalize(GetWorldSpaceViewDir(i.positionWS));

                // 可选微视差偏移（_ParallaxStrength = 0 时仅采 1 次 _MaskMap）
                float2 uv = i.uv;
                half4 maskSample;
                if (_ParallaxStrength > 0.0001)
                {
                    half3 viewTS = half3(dot(V, T_ws), dot(V, B_ws), dot(V, N_geo));
                    half height = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv).b;
                    uv += (viewTS.xy / max(viewTS.z + 0.42, 0.1)) * ((height - _DisplacementMidLevel) * _ParallaxStrength);
                    maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                }
                else
                {
                    maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                }

                // 采样 PBR 纹理（R:Metallic, G:AO, B:Height, A:Roughness）
                half3 albedo              = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb;
                half3 normalTS            = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), _NormalScale);
                half  metallic            = saturate(maskSample.r * _Metallic);
                half  ao                  = lerp(1.0, maskSample.g, _AOStrength);
                half  perceptualRoughness = clamp(maskSample.a * _Roughness, 0.045, 1.0);
                half3 emission = 0;
                [branch] if (any(i.emissionMul != 0)) emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * i.emissionMul;

                half3 N                = normalize(normalTS.x * T_ws + normalTS.y * B_ws + normalTS.z * N_geo);
                half  NdotV            = max(dot(N, V), 1e-4h);
                half  alpha            = perceptualRoughness * perceptualRoughness;
                half  a2               = alpha * alpha;
                half  oneMinusA2       = 1.0h - a2;
                half  a2Minus1         = a2 - 1.0h;
                half  nvGeo            = sqrt(NdotV * NdotV * oneMinusA2 + a2);
                half  fresnelNdotV     = Pow5_Custom(saturate(1.0h - NdotV));
                half  oneMinusMetallic = 1.0h - metallic;
                half3 F0               = lerp(half3(0.04, 0.04, 0.04), albedo, metallic);

                // -------------------- 直接光照（主光 + 额外光源） --------------------
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 directLighting = EvaluateDirectLight(
                    N, V, mainLight.direction,
                    mainLight.color, mainLight.distanceAttenuation * mainLight.shadowAttenuation,
                    albedo, oneMinusMetallic, perceptualRoughness,
                    NdotV, a2, oneMinusA2, a2Minus1, nvGeo, fresnelNdotV, F0);

                #ifdef _ADDITIONAL_LIGHTS
                uint pixelLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < pixelLightCount; ++lightIndex)
                {
                    Light addLight = GetAdditionalLight(lightIndex, i.positionWS);
                    directLighting += EvaluateDirectLight(
                        N, V, addLight.direction,
                        addLight.color, addLight.distanceAttenuation * addLight.shadowAttenuation,
                        albedo, oneMinusMetallic, perceptualRoughness,
                        NdotV, a2, oneMinusA2, a2Minus1, nvGeo, fresnelNdotV, F0);
                }
                #endif

                // -------------------- 间接光照（SH + 感性菲涅耳 + CubeMap + BRDF LUT） --------------------
                half3 F_Indirect = F_SchlickRoughness_Precomp(fresnelNdotV, F0, perceptualRoughness);

                // 间接漫反射：采样球谐函数 SH
                half3 shIrradiance = SampleSH(N);
                half3 kD_Indirect = (1.0h - F_Indirect) * oneMinusMetallic;
                half3 indirectDiffuse = shIrradiance * albedo * kD_Indirect * ao * _IndirectDiffuseIntensity;

                // 间接镜面反射：预过滤 CubeMap × BRDF 查找表（Split-Sum 近似）
                half3 indirectSpecular = 0;
                [branch] if (_IndirectSpecIntensity != 0)
                {
                    half3 R = reflect(-V, N);
                    half3 prefilteredColor = SamplePrefilteredEnvironment(R, perceptualRoughness);
                    half2 envBRDF = SAMPLE_TEXTURE2D(_BRDFLUT, sampler_BRDFLUT, saturate(half2(NdotV, perceptualRoughness))).rg;
                    // 镜面环境遮蔽（防止暗部岩石缝隙透出过亮天空反射）
                    half  specAO = saturate(pow(max(NdotV + ao, 1e-4), exp2(-16.0 * perceptualRoughness - 1.0)) - 1.0 + ao);
                    indirectSpecular = prefilteredColor * (F_Indirect * envBRDF.x + envBRDF.y) * specAO * _IndirectSpecIntensity;
                }

                //--------------------第二镜大陨石整体染色与裂纹发光--------------------
                half3 finalColor = directLighting + indirectDiffuse + indirectSpecular;
                UNITY_BRANCH
                if (_Stage2MeteorHeight.z > 0.5)
                {
                    float fromTop = saturate((_Stage2MeteorScreen.x - i.screenYW.x / i.screenYW.y) * _Stage2MeteorScreen.y);
                    half strength = _BottomTintStrength * _TintCoverage;
                    float progress = saturate(_EmissionFadeEnd);
                    float feather = min(0.5 * _EmissionFadeStart,min(progress,1.0 - progress));
                    float keep = feather > 0.0 ? smoothstep(progress - feather,progress + feather,fromTop) : step(progress,fromTop);
                    emission *= progress >= 1.0 ? 0.0 : _BottomEmissionScale * keep;
                    //--------------------第二境岩石表面叠加染色--------------------
                    half overlayWeight = saturate(_OverlayStrength * strength);
                    UNITY_BRANCH
                    if (overlayWeight > 0)
                    {
                        half3 hdrExcess = max(finalColor - 1.0h,0.0h);
                        half3 baseSrgb = pow(saturate(finalColor * _OverlayExposure),(half)(1.0 / 2.2));
                        half rockDetail = (maskSample.b - 0.5h) * 0.35h + (ao - 0.5h) * 0.45h;
                        baseSrgb = saturate((baseSrgb - 0.5h) * _OverlayContrast + 0.5h + rockDetail * 0.35h);
                        half3 overlaidSrgb = BlendOverlay(baseSrgb,_OverlayMidTint.rgb);
                        half tone = saturate(dot(baseSrgb,half3(0.299h,0.587h,0.114h)));
                        half3 thermalTint = lerp(_OverlayDarkColor.rgb,_OverlayBrightColor.rgb,smoothstep(0.18h,0.85h,tone));
                        half3 overlaidLinear = pow(max(overlaidSrgb,0.0h),2.2h) * _OverlayBrightness;
                        overlaidLinear = overlaidLinear * lerp(1.0h,thermalTint * 1.6h,0.55h) + hdrExcess;
                        finalColor = lerp(finalColor,overlaidLinear,overlayWeight);
                    }
                    //--------------------第二境烧蚀火环--------------------
                    float ringH = saturate((i.positionWS.y - _Stage2MeteorHeight.x) * _Stage2MeteorHeight.y);
                    bool enableFireVfx = _Stage2MeteorScreen.z > 0.5;
                    bool drawFire = enableFireVfx && _FireRingIntensity > 0.001 && ringH >= i.fireLimits.x && ringH <= i.fireLimits.y;
                    bool drawCollar = enableFireVfx && _CollarIntensity > 0.001;
                    float3 radialWS = 0;
                    float ringU = 0;
                    UNITY_BRANCH
                    if (drawFire || drawCollar)
                    {
                        float3 objCenterWS = GetObjectToWorldMatrix()._m03_m13_m23;
                        radialWS = normalize(i.positionWS - objCenterWS);
                        ringU = atan2(radialWS.z,radialWS.x) * (1.0 / TWO_PI) + 0.5;
                    }
                    UNITY_BRANCH
                    if (drawFire)
                    {
                        float t = _Time.y;
                        // 整圈重复，固定 LOD 避免 atan2 跨缝导数导致竖线。
                        float2 uvMacro = float2(ringU * i.fireLimits.z,ringH * 1.2 - t * _FireRingMacroSpeed);
                        float3 nMacro = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uvMacro,0).rgb;
                        float rCentered = nMacro.r - 0.5;
                        float macroWave = rCentered * 2.0 * _FireRingMacroAmp;
                        float2 uvSpike1 = float2(ringU * i.fireLimits.w + rCentered * 0.08,ringH * _FireRingSpikeTilingV - t * _FireRingSpikeSpeed);
                        float gSpike1 = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uvSpike1,0).g;
                        float2 uvSpike2 = float2(ringU * i.fireFineTiling + 0.37,ringH * (_FireRingSpikeTilingV * 1.35) - t * (_FireRingSpikeSpeed * 1.45));
                        float2 nSpike2 = SAMPLE_TEXTURE2D_LOD(_FireRingNoiseMap,sampler_FireRingNoiseMap,uvSpike2,0).gb;
                        float spike = saturate(gSpike1 * 0.72 + nSpike2.x * 0.55);
                        float charCloud = lerp(nMacro.b,nSpike2.y,0.35);
                        float rockBump = (maskSample.b - 0.5) * _FireRingRockDistort;
                        float baseEdge = _FireRingHeight + macroWave + rockBump;
                        float dBase = ringH - baseEdge, dFlame = dBase - spike * _FireRingSpikeAmp;

                        //--------------------下沿焦暗云瓣--------------------
                        float charUpper = 1.0 - smoothstep(-0.015,0.02,dBase);
                        float charLower = smoothstep(-_FireRingCharWidth,-_FireRingCharWidth * 0.25,dBase + (charCloud - 0.5) * _FireRingCharWidth * 0.55);
                        float charMask = saturate(charUpper * charLower * lerp(0.55,1.15,charCloud) * _FireRingCharStrength * saturate(_FireRingIntensity));
                        finalColor = lerp(finalColor,_FireRingCharColor.rgb * lerp(0.6,1.3,charCloud),charMask);
                        emission *= 1.0 - 0.65 * charMask;

                        //--------------------金白核心与炽橙火舌--------------------
                        float coreLower = smoothstep(-_FireRingCoreWidth * 0.8,0.0,dBase);
                        float coreUpper = 1.0 - smoothstep(0.0,_FireRingCoreWidth * (0.7 + spike * 1.4),dFlame);
                        float fireCore = coreLower * coreUpper;
                        float outerLower = smoothstep(-_FireRingCoreWidth * 1.4,0.0,dBase);
                        float outerUpper = 1.0 - smoothstep(0.0,_FireRingOuterWidth * lerp(0.45,1.35,spike),dFlame);
                        float fireTongue = outerLower * outerUpper * smoothstep(0.18,0.85,spike + (1.0 - saturate(dBase / max(_FireRingOuterWidth,0.001))) * 0.45);
                        float rimFactor = 1.0 + fresnelNdotV * _FireRingRimBoost;
                        half3 fireCol = lerp(_FireRingOuterColor.rgb,_FireRingMidColor.rgb,saturate(fireTongue * 1.35)) * fireTongue;
                        fireCol += _FireRingCoreColor.rgb * (fireCore * lerp(0.75,1.35,spike));
                        emission += fireCol * (_FireRingIntensity * rimFactor);
                    }
                    //--------------------固定火环独立于底部火焰--------------------
                    UNITY_BRANCH
                    if (drawCollar)
                    {
                        float polarDeg = acos(clamp(-radialWS.y,-1.0,1.0)) * 57.29578;
                        float rockOffset = (maskSample.b - 0.5) * 2.5;
                        ApplyFireCollar(ringU,polarDeg,rockOffset,i.collarLimits,finalColor,emission);
                    }
                    //--------------------第三镜底部金白日冕自发光--------------------
                    UNITY_BRANCH
                    if (_Stage3BottomGlow.w > 0.001)
                    {
                        float3 centerWS = GetObjectToWorldMatrix()._m03_m13_m23;
                        float3 dirWS = normalize(i.positionWS - centerWS);
                        float alignRaw = dot(dirWS,_Stage3BottomGlow.xyz);
                        float align = saturate(alignRaw);
                        float safeAlign = max(align,1e-4);
                        float4 glowRange = _Stage4BottomGlowRange.x > 0.001 ? _Stage4BottomGlowRange : float4(6.5, 20.0, -0.35, 0.25);
                        float rimEnd = max(glowRange.w, glowRange.z + 0.05);
                        float coreGlow = align > 0.0 ? pow(safeAlign, glowRange.y) : 0.0;
                        float bellyGlow = align > 0.0 ? pow(safeAlign, glowRange.x) : 0.0;
                        float rim = saturate(1.0 - saturate(dot(dirWS,(float3)V)));
                        float rimGlow = (rim > 0.0 ? pow(max(rim,1e-4),3.0) : 0.0) * smoothstep(glowRange.z, rimEnd, alignRaw);
                        half3 goldCol = half3(9.5h,3.0h,0.12h);
                        half3 rimCol = half3(7.0h,1.45h,0.02h);
                        half3 coreCol = half3(11.0h,5.5h,1.1h);
                        emission += (goldCol * (half)(bellyGlow * 0.28) + rimCol * (half)(rimGlow * 1.15) + coreCol * (half)coreGlow) * (half)_Stage3BottomGlow.w;
                    }
                }
                finalColor += emission;
                finalColor = MixFog(finalColor, i.fogFactor);
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 2: DepthOnly（深度预处理，写入 _CameraDepthTexture 防云/雾遮挡穿模）
        // ====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthVert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float2 uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 displacedPosOS = ApplyRockVertexDisplacement(v.positionOS.xyz, v.normalOS, uv);
                o.positionCS = TransformWorldToHClip(ApplyStage3MeteorStretch(TransformObjectToWorld(displacedPosOS)));
                return o;
            }

            half DepthFrag(Varyings i) : SV_Target
            {
                return i.positionCS.z;
            }
            ENDHLSL
        }

        // ====================================================================
        // Pass 3: DepthNormals（URP 开启 SSAO + Depth Priming 时强制依赖此 Pass 预写深度）
        // ====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float2 uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 displacedPosOS = ApplyRockVertexDisplacement(v.positionOS.xyz, v.normalOS, uv);
                o.positionCS = TransformWorldToHClip(ApplyStage3MeteorStretch(TransformObjectToWorld(displacedPosOS)));
                o.normalWS   = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 DepthNormalsFrag(Varyings i) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(i.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
