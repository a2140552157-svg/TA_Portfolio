Shader "Custom/URP/MeteorBowShock"
{
    Properties
    {
        [HideInInspector] _Stage3RainAfterPost("第三镜雨后绘制", Float) = 0
        [Header(Textures)]
        _StreakTex("气浪拉丝噪声 (Streak Noise)", 2D) = "white" {}
        _TurbulenceTex("空气扰动与边缘撕裂噪声 (RGBA Noise)", 2D) = "gray" {}

        [Header(Colors HDR Premultiplied)]
        [HDR]_NoseColor("头部激波高压锋面颜色 (HDR)", Color) = (2.8, 1.95, 0.92, 1)
        [HDR]_MidColor("中段热浪气罩颜色 (HDR)", Color) = (1.55, 0.68, 0.22, 1)
        _TailColor("外围与尾缘空气气浪色", Color) = (0.98, 0.62, 0.38, 1)
        [HDR]_OuterArcColor("外层脱体激波弧光色 (HDR)", Color) = (1.65, 1.18, 0.78, 1)

        [Header(Aerodynamic Flow)]
        _FlowSpeed("基础流速 (向尾部喷射)", Range(0.2, 8.0)) = 2.65
        _FlowTileU("周向流线密度 (自动取整防接缝)", Range(1, 16)) = 5
        _FlowTileV("轴向流线拉伸疏密", Range(0.2, 6.0)) = 1.45
        _TurbTileU("周向扰动频率", Range(1, 10)) = 3
        _TurbTileV("轴向扰动频率", Range(0.2, 4.0)) = 1.15
        _DistortStrength("流线扭曲扰动强度", Range(0, 0.6)) = 0.22
        _StreakContrast("流线锐度对比", Range(0.5, 4.0)) = 1.55
        _StreakFill("气浪底膜连贯度 (防过碎)", Range(0, 1)) = 0.34

        [Header(Shock Silhouette and Fresnel)]
        _Opacity("整体不透明度", Range(0, 2.5)) = 0.92
        _AdditiveMix("自发光叠色比例 (0=纯遮罩, 1=纯加法)", Range(0, 1)) = 0.48
        _FresnelPower("边缘气浪菲涅尔锐度", Range(0.6, 5.0)) = 1.95
        _CenterOpacity("正面中心透出度 (保留内部火球)", Range(0, 0.8)) = 0.08
        _BackfaceOpacity("主壳内壁可见度 (0=顶点级剔除零Overdraw)", Range(0, 1)) = 0.42
        _NoseArcStrength("头部高压激波弧增强", Range(0, 3.0)) = 1.45
        _NoseArcSharpness("头部激波弧收束锐度", Range(1.5, 16.0)) = 6.2
        _TailFadePower("尾部消散起始曲线", Range(0.4, 3.0)) = 1.15
        _TailSoftness("尾部拉丝破边柔度", Range(0.05, 0.6)) = 0.24

        [Header(Vertex Aerodynamic Flutter)]
        _FlutterAmp("高速气浪拍打摆幅", Range(0, 0.45)) = 0.11
        _FlutterFreq("气浪拍打波频", Range(2, 24)) = 9.5
        [Toggle(_SOFT_DEPTH_FADE)]_SoftDepthFade("地面软接触深度淡出 (关闭省1次深度带宽)", Float) = 1
        _SoftFadeDistance("地面与物体软接触距离", Range(0.1, 6.0)) = 1.6

        [Header(Runtime Speed Linkage)]
        _DynamicStrength("动态速度冲击强度 (脚本驱动)", Range(0, 2.5)) = 1.0
        _DynamicStretch("动态尾流拉长系数 (脚本驱动)", Range(0.6, 1.8)) = 1.0
        [HideInInspector]_FlowPhase("积分相位 (防调速跳变)", Float) = 0
        [HideInInspector]_UseExternalPhase("启用外部相位", Float) = 0
        [HideInInspector]_ImpactFade("砸地渐隐",Float) = 1
        [HideInInspector]_RainTint("陨石雨空气透视", Vector) = (1,1,1,1)
        [HideInInspector]_LodParams("LOD 参数 (脚本同步)", Vector) = (35, 70, 160, -1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+15"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #if defined(_SOFT_DEPTH_FADE)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #endif

            TEXTURE2D(_StreakTex);
            SAMPLER(sampler_StreakTex);
            TEXTURE2D(_TurbulenceTex);
            SAMPLER(sampler_TurbulenceTex);

            float _BurstDeferStage3Rain;
            CBUFFER_START(UnityPerMaterial)
                float _Stage3RainAfterPost;
                half4 _NoseColor;
                half4 _MidColor;
                half4 _TailColor;
                half4 _OuterArcColor;

                float _FlowSpeed;
                float _FlowTileU;
                float _FlowTileV;
                float _TurbTileU;
                float _TurbTileV;
                float _DistortStrength;
                float _StreakContrast;
                float _StreakFill;

                float _Opacity;
                float _AdditiveMix;
                float _FresnelPower;
                float _CenterOpacity;
                float _BackfaceOpacity;
                float _NoseArcStrength;
                float _NoseArcSharpness;
                float _TailFadePower;
                float _TailSoftness;

                float _FlutterAmp;
                float _FlutterFreq;
                float _SoftDepthFade;
                float _SoftFadeDistance;
            CBUFFER_END

            // 每颗陨石独立的动态参数走 Instancing 缓冲，多颗同屏可合批为单次 Instanced Draw Call
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _DynamicStrength)
                UNITY_DEFINE_INSTANCED_PROP(float, _DynamicStretch)
                UNITY_DEFINE_INSTANCED_PROP(float, _FlowPhase)
                UNITY_DEFINE_INSTANCED_PROP(float, _UseExternalPhase)
                UNITY_DEFINE_INSTANCED_PROP(float4, _LodParams)
                UNITY_DEFINE_INSTANCED_PROP(float4, _RainTint)
                UNITY_DEFINE_INSTANCED_PROP(float, _ImpactFade)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float4 uvPacked    : TEXCOORD0;
                half4  maskCfg     : TEXCOORD1;
                half4  flowCfg     : TEXCOORD2;
                half4  colorAlpha  : TEXCOORD3;
                float4 depthAndArc : TEXCOORD4;
                nointerpolation half4 lodData : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            void ComputeWaveUniformLod(float4 lodParams, out float lodTier, out half fade01, out half fade12, out half cullMul)
            {
                float lod1Dist = max(lodParams.x, 5.0);
                float lod2Dist = max(lodParams.y, lod1Dist + 5.0);
                float cullDist = lodParams.z;
                float forced   = lodParams.w;

                if (forced >= -0.5)
                {
                    lodTier = floor(clamp(forced, 0.0, 2.0) + 0.5);
                    fade01  = (lodTier >= 1.0) ? 1.0h : 0.0h;
                    fade12  = (lodTier >= 2.0) ? 1.0h : 0.0h;
                    cullMul = 1.0h;
                    return;
                }

                float3 objCenterWS = GetObjectToWorldMatrix()._m03_m13_m23;
                float  objDist     = length(GetCameraPositionWS() - objCenterWS);

                fade01 = (half)smoothstep(lod1Dist * 0.72, lod1Dist, objDist);
                fade12 = (half)smoothstep(lod2Dist * 0.78, lod2Dist, objDist);
                lodTier = (objDist >= lod2Dist) ? 2.0 : ((objDist >= lod1Dist) ? 1.0 : 0.0);

                cullMul = 1.0h;
                if (cullDist > lod2Dist + 5.0)
                {
                    cullMul = 1.0h - (half)smoothstep(cullDist * 0.84, cullDist, objDist);
                }
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float4 lodParams  = UNITY_ACCESS_INSTANCED_PROP(Props, _LodParams);
                float  dynStrProp = UNITY_ACCESS_INSTANCED_PROP(Props, _DynamicStrength);
                float  dynStProp  = UNITY_ACCESS_INSTANCED_PROP(Props, _DynamicStretch);
                float  phaseProp  = UNITY_ACCESS_INSTANCED_PROP(Props, _FlowPhase);
                float  useExtProp = UNITY_ACCESS_INSTANCED_PROP(Props, _UseExternalPhase);

                float lodTier;
                half fade01, fade12, cullMul;
                ComputeWaveUniformLod(lodParams, lodTier, fade01, fade12, cullMul);

                float shellId = (float)v.color.r;
                half  isFront = v.color.a;
                half  isInner = saturate(1.0h - (half)shellId * 2.5h);
                half  isOuter = saturate(((half)shellId - 0.65h) * 3.0h);
                half  isMain  = saturate(1.0h - isInner - isOuter);

                half backFade    = 1.0h - fade01;
                half faceMul     = lerp((half)_BackfaceOpacity * backFade, 1.0h, isFront);
                half layerLodMul = lerp(1.0h, backFade, isInner) * lerp(1.0h, 1.0h - fade12, isOuter);
                half energyComp  = 1.0h + isMain * isFront * (fade01 * 0.16h + fade12 * 0.14h);
                float axialT = (float)v.color.g; // 鼻尖 0，尾端 1
                half aliveWeight = v.color.b * faceMul * layerLodMul * cullMul;
                half impactFade = saturate((half)UNITY_ACCESS_INSTANCED_PROP(Props, _ImpactFade));
                if (impactFade < 0.999h)
                {
                    half wipe = (1.0h - impactFade) * 1.25h;
                    half headToTail = smoothstep(wipe - 0.25h,wipe + 0.15h,(half)axialT);
                    aliveWeight *= impactFade * lerp(headToTail,1.0h,0.2h);
                }

                if (aliveWeight <= 0.001h)
                {
                    o.positionCS  = float4(0.0, 0.0, 0.0, 0.0);
                    o.uvPacked    = 0.0;
                    o.maskCfg     = 0.0h;
                    o.flowCfg     = 0.0h;
                    o.colorAlpha  = 0.0h;
                    o.depthAndArc = 0.0;
                    o.lodData     = 0.0h;
                    return o;
                }

                float dynStr = max(dynStrProp, 0.0);
                float phase  = (useExtProp > 0.5) ? phaseProp : (_Time.y * _FlowSpeed);

                float3 posOS = v.positionOS;
                posOS.z += max(posOS.z, 0.0) * (max(dynStProp, 0.5) - 1.0);

                [branch] if (lodTier < 0.5)
                {
                    float flutterFade = 1.0 - (float)fade01;
                    float flutterMask = smoothstep(0.05, 0.45, axialT) * (0.35 + 0.65 * axialT) * flutterFade;
                    float angleRad    = v.uv.x * TWO_PI;
                    float axialFreq   = axialT * _FlutterFreq;
                    float phaseWave   = phase * 4.2;
                    float wave1       = sin(axialFreq - phaseWave + angleRad * 3.0 + shellId * 2.1);
                    float wave2       = cos(axialFreq * 1.65 - phaseWave * 1.5238095 - angleRad * 5.0 + shellId * 4.3);
                    float disp        = (wave1 * 0.62 + wave2 * 0.38) * _FlutterAmp * flutterMask * (0.55 + 0.45 * dynStr);
                    posOS += v.normalOS * disp;
                }

                float3 posWS  = TransformObjectToWorld(posOS);
                float3 normWS = TransformObjectToWorldNormal(v.normalOS);
                float3 viewWS = GetWorldSpaceNormalizeViewDir(posWS);
                half   signedNdotV = (half)dot(normWS, viewWS);

                o.positionCS = TransformWorldToHClip(posWS);

                half  axialH  = (half)axialT;
                float tileU   = max(round(_FlowTileU), 1.0);
                float turbU   = max(round(_TurbTileU), 1.0);
                float pScroll = phase * lerp(1.18, 0.85, shellId);

                float2 turbUV = float2(
                    v.uv.x * turbU + shellId * 0.27,
                    v.uv.y * _TurbTileV - pScroll * 0.52 + shellId * 0.41
                );
                float2 baseStreakUV = float2(
                    v.uv.y * _FlowTileV - pScroll,
                    v.uv.x * tileU + shellId * 0.37
                );

                half noseCompression = (half)exp(-axialT * _NoseArcSharpness);
                half noseSmooth      = smoothstep(0.0h, 0.16h, axialH);
                half shearMask       = smoothstep(0.02h, 0.24h, axialH);
                half tailEndTaper    = smoothstep(1.0h, 0.84h, axialH);
                half speedBoost      = (half)max(0.25 + 0.75 * dynStr, 0.0);

                half erodeCut  = (half)(pow(max(axialT, 1e-4), _TailFadePower) * 0.96);
                half softHalf  = max((half)_TailSoftness, 0.04h);
                half invSoft2  = rcp(softHalf * 2.0h);
                half erodeBias = ((1.0h - axialH) * 0.38h - erodeCut + softHalf) * invSoft2;

                half fresnelPow   = (half)_FresnelPower * lerp(0.95h, 1.25h, isOuter);
                half fresnelV     = pow(max(1.0h - abs(signedNdotV), 1e-4h), fresnelPow);
                half nosePresence = (half)_CenterOpacity + noseCompression * lerp(0.45h, 0.65h, isOuter);
                half vertWeight   = tailEndTaper * aliveWeight * energyComp * (half)_Opacity * speedBoost;

                half heatBand = saturate(noseCompression * 1.15h + isInner * 0.25h * (1.0h - axialH));
                half3 baseCol = lerp(_TailColor.rgb, _MidColor.rgb, smoothstep(0.88h, 0.18h, axialH));
                baseCol       = lerp(baseCol, _NoseColor.rgb, saturate(heatBand * (0.65h + 0.35h * fresnelV)));
                half outerTintMix = max(isOuter * (0.55h + 0.45h * noseCompression), isMain * fade12 * 0.28h);
                baseCol       = lerp(baseCol, _OuterArcColor.rgb, outerTintMix);

                half noseArcTerm   = noseCompression * (half)_NoseArcStrength * speedBoost;
                half localAdditive = saturate((half)_AdditiveMix + noseCompression * 0.38h + isInner * 0.16h);
                half alphaScale    = 1.0h - localAdditive;

                float eyeDepth = 0, invSoftFade = 0;
                #if defined(_SOFT_DEPTH_FADE)
                    if (lodTier < 1.5)
                    {
                        eyeDepth = -TransformWorldToView(posWS).z;
                        invSoftFade = rcp(max(_SoftFadeDistance, 0.05));
                    }
                #endif
                half  effectiveDistort = (half)_DistortStrength * shearMask * (1.0h - fade01);

                o.uvPacked    = float4(turbUV, baseStreakUV);
                o.maskCfg     = half4(signedNdotV, fresnelPow, erodeBias, vertWeight);
                o.flowCfg     = half4(noseSmooth, effectiveDistort, nosePresence, invSoft2);
                half4 rainTint = UNITY_ACCESS_INSTANCED_PROP(Props, _RainTint);
                if (rainTint.a < 1.0h)
                {
                    float screenY = 0.5 + 0.5 * _ProjectionParams.x * o.positionCS.y / max(o.positionCS.w,0.001);
                    rainTint *= 1.0 - smoothstep(0.76,1.02,screenY); // 尾端已由 tailEndTaper 收束
                }
                o.colorAlpha = half4(baseCol,alphaScale) * rainTint;
                o.depthAndArc = float4(eyeDepth, (float)(1.0h + noseArcTerm * 0.45h), (float)(noseArcTerm * 0.55h), invSoftFade);
                o.lodData     = half4((half)lodTier, fade01, fade12, 0.0h);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                half vertWeight = i.maskCfg.w;
                clip(vertWeight - 0.004h);

                half fresnel      = pow(max(1.0h - abs(i.maskCfg.x), 1e-4h), i.maskCfg.y);
                half rimMask      = saturate(lerp(i.flowCfg.z, 1.0h, fresnel));
                half preTexWeight = rimMask * vertWeight;
                clip(preTexWeight - 0.004h);

                half lodTier    = i.lodData.x;
                half fade01     = i.lodData.y;
                half fade12     = i.lodData.z;
                half streakFill = (half)_StreakFill;

                half flowPattern;
                half tailMask;
                half streakShaped;

                [branch] if (lodTier >= 1.5h)
                {
                    half aluWave  = 0.5h + 0.5h * (half)sin(frac(i.uvPacked.w) * TWO_PI);
                    half aluField = 0.58h + 0.08h * aluWave;
                    half erodeU   = saturate(aluField * i.flowCfg.w + i.maskCfg.z);
                    tailMask      = erodeU * erodeU * (3.0h - 2.0h * erodeU);

                    streakShaped  = 0.16h + 0.14h * aluWave;
                    flowPattern   = lerp(0.76h, saturate(streakFill + streakShaped * (1.15h - streakFill * 0.6h)), i.flowCfg.x);
                }
                else
                {
                    half  turbG   = 0.52h;
                    half  turbMod = 1.0h;
                    float2 streakUV = i.uvPacked.zw;

                    [branch] if (lodTier < 0.5h)
                    {
                        half3 turb = SAMPLE_TEXTURE2D(_TurbulenceTex, sampler_TurbulenceTex, i.uvPacked.xy).rgb;
                        float distort = (float)i.flowCfg.y;
                        streakUV += float2(
                            ((float)turb.r - 0.5) * distort,
                            ((float)turb.g - 0.5) * (distort * 0.35)
                        );
                        turbG   = lerp(turb.g, 0.52h, fade01);
                        turbMod = lerp(lerp(0.78h, 1.18h, turb.b), 1.0h, fade01);
                    }

                    half rawStreak = SAMPLE_TEXTURE2D(_StreakTex, sampler_StreakTex, streakUV).r;
                    half sampledShaped = pow(max(rawStreak, 1e-4h), (half)_StreakContrast);

                    half wispField = turbG * 0.55h + rawStreak * 0.45h;
                    streakShaped    = sampledShaped;
                    // fade12 为逐物体常量：近景 LOD0 与 LOD1 前 78% 区间统一分支跳过无意义的 sin 与 lerp
                    [branch] if (fade12 > 0.0001h)
                    {
                        half aluWave = 0.5h + 0.5h * (half)sin(frac(i.uvPacked.w) * TWO_PI);
                        wispField    = lerp(wispField, 0.58h + 0.08h * aluWave, fade12);
                        streakShaped = lerp(sampledShaped, 0.16h + 0.14h * aluWave, fade12);
                    }

                    half erodeU    = saturate(wispField * i.flowCfg.w + i.maskCfg.z);
                    tailMask       = erodeU * erodeU * (3.0h - 2.0h * erodeU);

                    flowPattern  = lerp(0.76h, saturate(streakFill + streakShaped * (1.15h - streakFill * 0.6h)), i.flowCfg.x);
                    flowPattern *= turbMod;
                }

                half finalMask = flowPattern * tailMask * preTexWeight;
                clip(finalMask - 0.004h);

                #if defined(_SOFT_DEPTH_FADE)
                [branch] if (lodTier < 1.5h)
                {
                    float2 screenUV  = GetNormalizedScreenSpaceUV(i.positionCS);
                    float  rawDepth  = SampleSceneDepth(screenUV);
                    float  sceneEyeZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                    half   softFade  = saturate((half)((sceneEyeZ - i.depthAndArc.x) * i.depthAndArc.w));
                    finalMask *= softFade;
                    clip(finalMask - 0.004h);
                }
                #endif

                half  arcBoost  = (half)i.depthAndArc.y + (half)i.depthAndArc.z * fresnel;
                half  streakHi  = 0.88h + 0.32h * streakShaped;
                half3 premulRGB = i.colorAlpha.rgb * (finalMask * arcBoost * streakHi);
                half  outAlpha  = saturate(finalMask * i.colorAlpha.a);

                return half4(premulRGB, outAlpha);
            }
        ENDHLSL
        Pass
        {
            Name "MeteorBowShockForward"
            Tags { "LightMode" = "UniversalForward" }

            // 预乘混合 + 硬件背面剔除 + GPU Instancing：多颗同屏自动按 LOD 合批成 1~3 个 Draw Call
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex ForwardVert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma shader_feature_local _SOFT_DEPTH_FADE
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
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex LateRainVert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma shader_feature_local _SOFT_DEPTH_FADE
            Varyings LateRainVert(Attributes v)
            {
                if (_Stage3RainAfterPost < 0.5) return (Varyings)0;
                return Vert(v);
            }
            ENDHLSL
        }
    }
}
