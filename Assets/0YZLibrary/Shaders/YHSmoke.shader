Shader "Practice/SmokeSilhouette"
{
    Properties
    {
        [HideInInspector] _Stage3RainAfterPost("第三镜雨后绘制", Float) = 0
        [HideInInspector]_PooledTrail("共享烟尾",Float) = 0
        [HideInInspector]_ImpactTrailFade("砸地烟尾渐隐",Float) = 1
        [HideInInspector]_RainBrightness("陨石雨亮度总系数",Float) = 1
        _SmokeMask("烟雾遮罩",2D) = "white" {}
        _SmokeColor("调试颜色",Color) = (0.65,0.65,0.65,1)
        [Space(30)]
        _NormalMap("烟雾法线",2D) = "bump" {}
        [Toggle(_SMOKE_SPECULAR)]_SmokeSpecular("PBR 镜面与环境反射",Float) = 1
        _Roughness("感知粗糙度",Range(0,1)) = 1
        _Metallic("金属度",Range(0,1)) = 0
        [NoScaleOffset]_BRDFLut("UE4 环境反射近似表",2D) = "black" {}
        _DetailFadeStart("远景细节淡出开始",Float) = 35
        _DetailFadeEnd("远景细节淡出结束",Float) = 55
        [HDR]_Emission_Color("火光颜色",Color) = (135.58704,0,0,0)
        [Space(15)]
        [HideInInspector]_RainTint("陨石雨空气透视",Vector) = (1,1,1,1)
        [HideInInspector]_MidTrail("中景连续火尾",Float) = 0
        [HideInInspector]_FireAgeScale("火光年龄系数",Float) = 3
        [Header(Tail Softening Over Age)]
        _TailSoftenStart("烟尾柔散起始寿命",Range(0,0.9)) = 0.25
        _TailMipBlur("烟尾序列帧柔焦模糊",Range(0,2.5)) = 1.15
        _TailNormalFlatten("烟尾法线展平(去硬块感)",Range(0,1)) = 0.78
        _TailAlphaSoften("烟尾边缘羽化柔度",Range(0,1)) = 0.72

    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        HLSLINCLUDE
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_SmokeMask);SAMPLER(sampler_SmokeMask);
            TEXTURE2D(_NormalMap);SAMPLER(sampler_NormalMap);
            #if defined(_SMOKE_SPECULAR)
            TEXTURE2D(_BRDFLut);SAMPLER(sampler_BRDFLut);
            #endif
            TEXTURE2D(WIND_SETTINGS_TexGust);SAMPLER(samplerWIND_SETTINGS_TexGust);
            TEXTURE2D(WIND_SETTINGS_TexNoise);SAMPLER(samplerWIND_SETTINGS_TexNoise);
            
            float _BurstDeferStage3Rain;
            CBUFFER_START(UnityPerMaterial)
                float _Stage3RainAfterPost;
                float _RainBrightness, _ImpactTrailFade, _PooledTrail;
            half4 _SmokeColor;
            float4 _Emission_Color;
            float4 _RainTint;
            float _Roughness, _Metallic, _FireAgeScale, _MidTrail;
            float _DetailFadeStart, _DetailFadeEnd;
            float _TailSoftenStart, _TailMipBlur, _TailNormalFlatten, _TailAlphaSoften;
            CBUFFER_END
            
            float4 WIND_SETTINGS_WorldDirectionAndSpeed;
            float WIND_SETTINGS_GustSpeed, WIND_SETTINGS_GustScale, WIND_SETTINGS_GustWorldScale;
            float WIND_SETTINGS_ShiverNoiseScale, WIND_SETTINGS_Turbulence;
            
            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0; // xy 是图集 UV，z 是 AgePercent
                float4 uv1 : TEXCOORD1;
                float2 trail : TEXCOORD2; // Custom1.xy 为落地渐隐和中景连续度
                half4 color : COLOR;
                float3 normalOS :NORMAL;
                float4 tangentOS : TANGENT;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 tangentWS : TEXCOORD3; // w 已预乘 GetOddNegativeScale()
                float4 positionWS : TEXCOORD4; // w 保存位移后的眼深
                float3 fade : TEXCOORD5; // x 是近淡出，y 是风和软交界权重
                float3 fireRGB : TEXCOORD6;
                #if !defined(_SMOKE_SPECULAR)
                half3 ambientSH : TEXCOORD7;
                #endif
                nointerpolation float4 tailPrecompA : TEXCOORD8; // x: mipBias, y: gradScale(exp2), z: normalFlat, w: lightContrast
                nointerpolation half4 tailPrecompB : TEXCOORD9; // x: softPow, y: tailDensity*_SmokeColor.a, z: roughness, w: metallic
                nointerpolation float4 pbrPrecomp : TEXCOORD10; // x: 1-metallic, y: 1-roughness, z: roughness2, w: brdfLutUvY
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS.xyz = TransformObjectToWorld(v.positionOS);
               //--------------------顶点风--------------------
                float age = v.uv.z;
                float3 cameraWS = GetCameraPositionWS();
                float distanceBeforeWind = distance(o.positionWS.xyz,cameraWS);
                float detailRange = max(_DetailFadeEnd - _DetailFadeStart,0.01);
                o.fade.y = saturate((_DetailFadeEnd - distanceBeforeWind) / detailRange);
                float cameraDistance = distanceBeforeWind;
                [branch] if (o.fade.y > 0.0)
                {
                    float windWeight = age * age * sqrt(v.uv1.w);
                    float4 wind = WIND_SETTINGS_WorldDirectionAndSpeed;
                    float time = _TimeParameters.x;

                    float3 gustOriginWS = TransformObjectToWorld(float3(v.uv.w,v.uv1.xy));
                    float2 gustUV = gustOriginWS.xz - float2(WIND_SETTINGS_GustSpeed * time,0.0);
                    gustUV *= WIND_SETTINGS_GustWorldScale;
                    float gust = 0.0;
                    if (WIND_SETTINGS_GustSpeed > 0.0)
                        gust = SAMPLE_TEXTURE2D_LOD(WIND_SETTINGS_TexGust,samplerWIND_SETTINGS_TexGust,gustUV,3).r;
                    float gustAmount = gust * gust * WIND_SETTINGS_GustScale * 2.0;
                    float3 gustOffset = float3(wind.x,0.0,wind.z) * (gustAmount * windWeight);

                    float2 shiverUV = o.positionWS.xz - float2(wind.w * time,0.0);
                    shiverUV *= WIND_SETTINGS_ShiverNoiseScale;
                    float shiver = SAMPLE_TEXTURE2D_LOD(WIND_SETTINGS_TexNoise,samplerWIND_SETTINGS_TexNoise,shiverUV,3).g;
                    float shiverOffset = (shiver - 0.5) * WIND_SETTINGS_Turbulence * 0.01 * windWeight;

                    o.positionWS.xyz += (gustOffset + shiverOffset.xxx) * o.fade.y;
                    cameraDistance = distance(o.positionWS.xyz,cameraWS); // 仅发生位移时重算相机距离
                }
                o.positionCS = TransformWorldToHClip(o.positionWS.xyz);
                o.positionWS.w = -TransformWorldToView(o.positionWS.xyz).z;
                o.uv = v.uv.xy;
                o.color = v.color;
                VertexNormalInputs normal_inputs = GetVertexNormalInputs(v.normalOS.xyz,v.tangentOS);
                o.normalWS = normal_inputs.normalWS.xyz;
                float tangentSign = (v.tangentOS.w > 0.0 ? 1.0 : -1.0) * GetOddNegativeScale();
                o.tangentWS = float4(normal_inputs.tangentWS,tangentSign);
                o.fade.x = saturate((cameraDistance - 1.0) / 2.0);
                float fireAge = 1.0 - age * _FireAgeScale; // 只控制红光衰减，烟雾仍使用原始粒子年龄
                float fireWeight = saturate(fireAge * fireAge * fireAge);
                float3 fireColor = _Emission_Color.rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                fireColor = LinearToSRGB(fireColor);
                #endif
                float midTrail = _PooledTrail > 0.5 ? v.trail.y : _MidTrail;
                float4 rainTint = _RainTint;
                if (_PooledTrail > 0.5 && midTrail > 0.0) rainTint = midTrail < 1.0 ? float4(0.90,0.82,0.76,0.90) : float4(0.65,0.49,0.31,0.72);
                float impactFade = saturate(_PooledTrail > 0.5 ? v.trail.x : _ImpactTrailFade);
                float wipeEdge = impactFade * 1.35 - 0.35;
                float tailWipe = 1.0 - smoothstep(wipeEdge,wipeEdge + 0.35,age);
                float fadeMul = impactFade * tailWipe;
                o.fade.x *= fadeMul;
                o.fireRGB = fireColor * fireWeight * (fadeMul * fadeMul * fadeMul);
                if (rainTint.a < 1.0)
                {
                    float screenY = 0.5 + 0.5 * _ProjectionParams.x * o.positionCS.y / max(o.positionCS.w,0.001);
                    o.fade.x *= rainTint.a * (1.0 - smoothstep(0.67,1.0,screenY));
                    o.fireRGB *= rainTint.rgb / rainTint.a;
                    o.color.rgb *= rainTint.rgb;
                }
                #if !defined(_SMOKE_SPECULAR)
                o.ambientSH = SampleSH(normalize(o.normalWS));
                #endif

                // 广告牌粒子同片四顶点共享 AgePercent，连同纯 uniform PBR 参数整体迁至顶点（nointerpolation）
                half tailT = smoothstep((half)_TailSoftenStart, 1.0h, saturate((half)age + (1.0h - (half)impactFade) * 0.55h));
                o.fade.z = 0.65 * midTrail * (midTrail < 1.0 ? 1.0 - (float)tailT : 1.0); // 普通中景保留原补齐强度
                float mipBias = (float)tailT * _TailMipBlur;
                float tailFlatten = (float)tailT * _TailNormalFlatten;
                o.tailPrecompA = float4(mipBias, exp2(mipBias), 1.0 - tailFlatten, lerp(0.6, 0.24, tailFlatten));

                half softPow = lerp(1.0h, 1.0h + (half)_TailAlphaSoften * 1.45h, tailT);
                half tailDensity = lerp(1.0h, 1.0h - (half)_TailAlphaSoften * 0.28h, tailT);
                float roughness = saturate(_Roughness);
                float metallic = saturate(_Metallic);
                o.tailPrecompB = half4(softPow, tailDensity * _SmokeColor.a, (half)roughness, (half)metallic);

                float ggxRoughness = max(roughness * roughness, 0.002);
                float roughness2 = ggxRoughness * ggxRoughness;
                o.pbrPrecomp = float4(1.0 - metallic, 1.0 - roughness, roughness2, (roughness * 255.0 + 0.5) * (1.0 / 256.0));
                return o;
            }

            float Pow5Smoke(float x)
            {
                float x2 = x * x;
                return x2 * x2 * x;
            }

            //--------------------主光漫反射和镜面--------------------
            float DiffuseBurley(float NdotL,float viewGrazing,float LdotH,float roughness)
            {
                float fd90 = 0.5 + 2.0 * roughness * LdotH * LdotH;
                float scatterWeight = fd90 - 1.0;
                float lightScatter = 1.0 + scatterWeight * Pow5Smoke(1.0 - NdotL);
                float viewScatter = 1.0 + scatterWeight * viewGrazing;
                return lightScatter * viewScatter * INV_PI;
            }

            #if defined(_SMOKE_SPECULAR)
            float3 DirectSpecular(float NdotL,float NdotV,float NdotH,float roughness2,float3 fresnel)
            {
                float NdotH2 = NdotH * NdotH;
                float denominator = (1.0 - NdotH2) + roughness2 * NdotH2;
                float D = roughness2 * INV_PI / (denominator * denominator);
                float smoothWeight = 1.0 - roughness2;
                float viewMask = NdotL * sqrt(NdotV * NdotV * smoothWeight + roughness2);
                float lightMask = NdotV * sqrt(NdotL * NdotL * smoothWeight + roughness2);
                float visibility = 0.5 / max(viewMask + lightMask,1e-5); // Vis 已包含 G / (4 * NdotV * NdotL)
                return D * visibility * fresnel;
            }

            #endif

            float3 EvaluateSmokeDirect(float3 diffuseColor,float3 F0,float NdotL,float NdotV,
                float NdotH,float LdotH,float viewGrazing,float roughness,float roughness2,Light light)
            {
                float3 F = F0 + (1.0 - F0) * Pow5Smoke(1.0 - LdotH);//LdotH 越小，菲涅尔反射越强；LdotH 越大，反射越接近 F0。
                float burley = DiffuseBurley(NdotL,viewGrazing,LdotH,roughness);//考虑了光方向和视线方向的漫反射
                float3 diffuse = diffuseColor * (1.0 - F) * burley;//根据菲涅尔反射比例，减少漫反射的能量贡献。
                #if defined(_SMOKE_SPECULAR)
                diffuse += DirectSpecular(NdotL,NdotV,NdotH,roughness2,F);
                #endif
                return diffuse * NdotL * light.color * light.distanceAttenuation;
            }

            //--------------------SH 和 UE4 环境反射--------------------
            #if defined(_SMOKE_SPECULAR)
            float2 SampleEnvBRDFApprox(float brdfLutUvY,float NdotV)
            {
                float2 uv = float2((NdotV * 255.0 + 0.5) * (1.0 / 256.0), brdfLutUvY); // 复用顶点预计算的 roughness LUT V 坐标
                float2 encoded = SAMPLE_TEXTURE2D(_BRDFLut,sampler_BRDFLut,uv).rg;
                return encoded * 1.1 - 0.05; // 还原 UE4 拟合系数的编码范围
            }

            float3 EvaluateSmokeIndirect(float3 diffuseColor,float3 F0,float3 N,float3 V,
                float NdotV,float viewGrazing,float roughness,float oneMinusRoughness,float brdfLutUvY,float3 positionWS,float2 screenUV)
            {
                float3 Fenv = F0 + (max(oneMinusRoughness,F0) - F0) * viewGrazing;
                float3 diffuse = SampleSH(N) * diffuseColor * (1.0 - Fenv) * 2; // 小幅增加环境补光
                float3 reflectionDir = reflect(-V,N);
                float3 prefiltered = GlossyEnvironmentReflection(
                    reflectionDir,positionWS,roughness,1.0,screenUV);
                float2 envBRDF = SampleEnvBRDFApprox(brdfLutUvY,NdotV);
                return diffuse + prefiltered * (Fenv * envBRDF.x + envBRDF.y);
            }

            #endif

            half4 Frag(Varyings i) : SV_Target
            {
                // 直接复用顶点预计算的粒子寿命柔化与 PBR 常量（零片元 smoothstep/exp2）
                float mipBias = i.tailPrecompA.x;
                half4 mask = SAMPLE_TEXTURE2D_BIAS(_SmokeMask,sampler_SmokeMask,i.uv,mipBias);
                half4 color = saturate(i.color);
                float gradScale = i.tailPrecompA.y;
                float2 uvDx = ddx(i.uv) * gradScale, uvDy = ddy(i.uv) * gradScale; // 提前取梯度，供 clip 后的法线采样

                half softMaskA = pow(max(mask.a, 1e-4h), i.tailPrecompB.x);
                half alpha = softMaskA * i.tailPrecompB.y * color.a * i.fade.x;
                clip(alpha - 0.015h);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                [branch] if (i.fade.y > 0.0)
                {
                    float rawSceneDepth = SampleSceneDepth(screenUV);
                    float sceneEyeDepth = LinearEyeDepth(rawSceneDepth,_ZBufferParams);
                    float softFade = saturate((sceneEyeDepth - i.positionWS.w) * 0.2);
                    alpha *= lerp(1.0,softFade,i.fade.y);
                    clip(alpha - 0.015h);
                }
                float4 normalSample = SAMPLE_TEXTURE2D_GRAD(
                    _NormalMap,sampler_NormalMap,i.uv,uvDx,uvDy);
                float3 normalTS = UnpackNormal(normalSample);
                // 尾部法线逐渐展平，消除高空烟尾的“硬雕塑团块”感
                float normalFlat = i.tailPrecompA.z;
                normalTS = normalize(float3(normalTS.xy * normalFlat, lerp(1.0, normalTS.z, normalFlat)));
                //--------------------世界空间法线（利用线性变换性质，单次矩阵乘求得 pixelNormalWS 与柔化 N）--------------------
                float3 normalWS = normalize(i.normalWS), tangentWS = normalize(i.tangentWS.xyz);
                float3 bitangentWS = normalize(cross(normalWS,tangentWS) * i.tangentWS.w);
                float3x3 tbnWS = float3x3(tangentWS,bitangentWS,normalWS);
                float3 rawPixelNormalWS = mul(normalTS,tbnWS);
                float3 pixelNormalWS = normalize(rawPixelNormalWS);
                float3 N = normalize(rawPixelNormalWS + normalWS); // 严格等价于 normalize(mul(float3(normalTS.xy*0.5, lerp(1,normalTS.z,0.5)), tbnWS))
                float3 V = GetWorldSpaceNormalizeViewDir(i.positionWS.xyz);
                
                float NdotV = max(saturate(dot(N,V)),1e-4);
                float roughness = (float)i.tailPrecompB.z, metallic = (float)i.tailPrecompB.w;
                Light light = GetMainLight();
                //--------------------烟团底色--------------------
                float smokeLight = (dot(light.direction,pixelNormalWS) + 1.0) * 0.5 * 1.1;
                float midpoint = 0.218;
                smokeLight = (smokeLight - midpoint) * i.tailPrecompA.w + midpoint;
                float3 smokeColor = lerp(mask.rrr,_SmokeColor.rgb,0.73) * color.rgb;
                smokeColor *= (float3(0.822,0.838,0.867) + float3(1.0,0.995,0.948) * smokeLight);

                //-------------------- PBR--------------------
                float3 F0 = lerp(float3(0.04,0.04,0.04),smokeColor,metallic);
                float3 diffuseColor = smokeColor * i.pbrPrecomp.x;
                float3 H = normalize(light.direction + V);
                
                float NdotL = saturate(dot(N,light.direction));
                float NdotH = saturate(dot(N,H)),
                            LdotH = saturate(dot(light.direction,H));
                
                float viewGrazing = Pow5Smoke(1.0 - NdotV);
                //直接光
                float3 direct = EvaluateSmokeDirect(diffuseColor,F0,NdotL,NdotV,
                    NdotH,LdotH,viewGrazing,roughness,i.pbrPrecomp.z,light);
                
                //间接光
                #if defined(_SMOKE_SPECULAR)
                float3 indirect = EvaluateSmokeIndirect(diffuseColor,F0,N,V,
                    NdotV,viewGrazing,roughness,i.pbrPrecomp.y,i.pbrPrecomp.w,i.positionWS.xyz,screenUV);
                #else
                float3 Fenv = F0 + (max(i.pbrPrecomp.y,F0) - F0) * viewGrazing;
                float3 indirect = i.ambientSH * diffuseColor * (1.0 - Fenv) * 2;
                #endif
                half fireMask = lerp(mask.b,mask.a,(half)i.fade.z); // 中景用烟雾轮廓补齐序列帧的暗斑，保留原来的年龄衰减。
                float3 emission = i.fireRGB * fireMask;
                return half4((direct + indirect + emission) * _RainBrightness,alpha);
            }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex ForwardVert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma shader_feature_local _ _SMOKE_SPECULAR
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            Varyings ForwardVert(Attributes v)
            {
                if (_BurstDeferStage3Rain > 0.5 && _Stage3RainAfterPost > 0.5) return (Varyings)0;
                return Vert(v);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Stage3RainAfterPost"
            Tags { "LightMode"="Stage3RainAfterPost" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex LateRainVert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma shader_feature_local _ _SMOKE_SPECULAR
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            Varyings LateRainVert(Attributes v)
            {
                if (_Stage3RainAfterPost < 0.5) return (Varyings)0;
                return Vert(v);
            }
            ENDHLSL
        }
    }
}