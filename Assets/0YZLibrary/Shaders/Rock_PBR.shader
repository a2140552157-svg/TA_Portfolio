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
        CBUFFER_END

        TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap); // R:Metallic, G:AO, B:Height, A:Roughness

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

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _USE_CUSTOM_CUBEMAP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_EmissionMap);  SAMPLER(sampler_EmissionMap);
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
                nointerpolation half3 emissionMul : TEXCOORD5; // 顶点预乘自发光颜色与强度
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // ----------------------------------------------------------------
            // 手写 PBR 核心数学函数
            // ----------------------------------------------------------------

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

                o.positionCS  = posInputs.positionCS;
                o.positionWS  = posInputs.positionWS;
                o.uv          = uv;
                o.normalWS    = nrmInputs.normalWS;
                o.tangentWS   = half4(nrmInputs.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                o.emissionMul = _EmissionColor.rgb * _EmissionIntensity;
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
                half3 emission            = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb * i.emissionMul;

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
                half3 R = reflect(-V, N);
                half3 prefilteredColor = SamplePrefilteredEnvironment(R, perceptualRoughness);
                half2 envBRDF = SAMPLE_TEXTURE2D(_BRDFLUT, sampler_BRDFLUT, saturate(half2(NdotV, perceptualRoughness))).rg;
                // 镜面环境遮蔽（防止暗部岩石缝隙透出过亮天空反射）
                half  specAO = saturate(pow(max(NdotV + ao, 1e-4), exp2(-16.0 * perceptualRoughness - 1.0)) - 1.0 + ao);
                half3 indirectSpecular = prefilteredColor * (F_Indirect * envBRDF.x + envBRDF.y) * specAO * _IndirectSpecIntensity;

                // -------------------- 最终合成 + 自发光 + 雾效 --------------------
                half3 finalColor = directLighting + indirectDiffuse + indirectSpecular + emission;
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
                o.positionCS = GetVertexPositionInputs(displacedPosOS).positionCS;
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
                o.positionCS = GetVertexPositionInputs(displacedPosOS).positionCS;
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
