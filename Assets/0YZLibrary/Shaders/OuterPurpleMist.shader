Shader "Custom/URP/OuterPurpleMist"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(复用T_SmokeNoise或sdCloud)", 2D) = "gray" {}

        [Space(10)]
        [Header(Burst Stage Progression)]
        _BurstProgress   ("爆发阶段进度(0淡紫-1满爆)", Range(0.0, 1.0)) = 1.0
        _MinBrightness   ("初段明暗(进度=0)", Range(0.0, 1.0)) = 0.15
        _MaxBrightness   ("满爆明暗(进度=1)", Range(0.2, 4.0)) = 1.65
        _BrightnessCurve ("明暗爬升曲线(越高后段越亮)", Range(0.5, 3.0)) = 1.60

        [Space(10)]
        [Header(Burst Magenta And Purple Palette)]
        [HDR] _SoftPurpleColor   ("初段淡淡紫雾色", Color) = (0.36, 0.09, 0.98, 1)
        [HDR] _PurpleMistColor   ("爆发紫罗兰星云色", Color) = (0.40, 0.06, 1.70, 1)
        [HDR] _MagentaBurstColor ("迸发洋红亮色", Color) = (2.55, 0.02, 0.42, 1)
        [HDR] _OuterCrimsonColor ("外缘猩红洋红色", Color) = (1.50, 0.01, 0.16, 1)
        _DarkVeilColor           ("暗紫压底雾色(亮天空下防发飘)", Color) = (0.07, 0.01, 0.14, 1)
        _VeilOpacity             ("暗底实度(暗背景可设0变纯加法)", Range(0.0, 0.8)) = 0.28

        [Space(10)]
        [Header(Dual Color Balance)]
        _MagentaWeight     ("迸发洋红强度占比", Range(0.0, 2.0)) = 1.22
        _PurpleWeight      ("紫罗兰星云强度占比", Range(0.0, 2.0)) = 1.08
        _ColorSeparation   ("双色分区清晰度(越高越分明)", Range(0.0, 1.0)) = 0.48
        _MagentaRadialBias ("外圈偏向洋红程度", Range(-0.6, 0.8)) = 0.16

        [Space(10)]
        [Header(Fullscreen Reach And Outer Softness)]
        _MistScale      ("雾效整体范围倍率(调大铺满全屏)", Range(0.5, 8.0)) = 3.2
        _AspectStretch  ("横向屏幕宽高比铺展(0正圆->1宽屏铺满)", Range(0.0, 1.0)) = 0.72
        _OuterSoftness  ("外围柔化羽化度(越高外圈越丝滑无硬边)", Range(0.0, 1.0)) = 0.78
        _OuterHazeBoost ("外围宽幅氛围霞光强度(填满全屏氛围)", Range(0.0, 1.0)) = 0.42

        [Space(10)]
        [Header(Radial Burst Shape)]
        _MistThreshold    ("雾团疏密阈值(越高越散)", Range(0.0, 0.65)) = 0.24
        _MistSoftness     ("雾边羽化柔度", Range(0.15, 1.0)) = 0.56
        _FalloffTightness ("外圈收束紧度(0更宽广 1更聚拢)", Range(0.0, 1.0)) = 0.32
        _InnerRecess      ("中心轻微避让(防叠加过曝)", Range(0.0, 1.0)) = 0.20
        _MistSoftLod      ("Mip柔和模糊级别(越高越糊越省带宽)", Range(0.0, 4.0)) = 1.25
        _BurstStretch     ("放射状往外窜力度", Range(0.0, 1.0)) = 0.72
        _RadialDensity    ("放射流束环向密度", Range(0.25, 1.4)) = 0.62
        _RadialElongation ("放射流束径向细腻度", Range(0.15, 0.9)) = 0.42

        [Space(10)]
        [Header(Low Cost Subtle Motion)]
        _NoiseScale        ("星云团块缩放", Range(0.4, 2.5)) = 1.05
        _OutwardPulseSpeed ("微弱外窜脉冲速度(0可完全静止省开销)", Range(0.0, 2.0)) = 0.35
        _OutwardPulseAmp   ("微弱外窜脉冲幅度", Range(0.0, 0.5)) = 0.20
        _DriftSpeed        ("星云极慢漂移速度", Range(0.0, 0.3)) = 0.03
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // 预乘透明混合：_VeilOpacity > 0 时压出深紫氛围，为 0 时自动退化为纯加法
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "OuterPurpleMist"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localPos    : TEXCOORD0;
                float2 uvCloud     : TEXCOORD1; // 顶点预计算柔云UV（与放射采样完全并行，零依赖读取）
                half4  color       : COLOR;     // rgb 已预乘 alpha 与随爆发阶段变化的整体明暗

                nointerpolation float4 radialCfg : TEXCOORD2; // x: radialBase, y: radialElong, z: invReach, w: pulsePhase
                nointerpolation half4  stageA    : TEXCOORD3; // x: magEmerge, y: frontStart, z: fullCombine, w: rayAmt
                nointerpolation half4  stageB    : TEXCOORD4; // x: invSoftness, y: domainContrast, z: veilOpacityScaled, w: purpleLerpT
                nointerpolation half2  lodCfg    : TEXCOORD5; // x: cloudLod, y: radialLod
            };

            // 内联三线性重复采样器：确保360°放射采样与高Mip柔云始终丝滑无马赛克
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_OuterMist_Trilinear_Repeat);

            CBUFFER_START(UnityPerMaterial)
                float _BurstProgress;
                float _MinBrightness;
                float _MaxBrightness;
                float _BrightnessCurve;

                half4 _SoftPurpleColor;
                half4 _PurpleMistColor;
                half4 _MagentaBurstColor;
                half4 _OuterCrimsonColor;
                half4 _DarkVeilColor;
                float _VeilOpacity;

                float _MagentaWeight;
                float _PurpleWeight;
                float _ColorSeparation;
                float _MagentaRadialBias;

                float _MistScale;
                float _AspectStretch;
                float _OuterSoftness;
                float _OuterHazeBoost;

                float _MistThreshold;
                float _MistSoftness;
                float _FalloffTightness;
                float _InnerRecess;
                float _MistSoftLod;
                float _BurstStretch;
                float _RadialDensity;
                float _RadialElongation;

                float _NoiseScale;
                float _OutwardPulseSpeed;
                float _OutwardPulseAmp;
                float _DriftSpeed;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;

                float2 p   = i.positionOS.xy * 2.0;
                o.localPos = p;

                // 固定广告牌朝向相机 + 支持全屏范围放大与屏幕宽高比横向铺展（兼容 Unity Quad 与 SmokeTightOctagon.obj）
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float screenAspect = clamp(abs(UNITY_MATRIX_P._m11) * rcp(max(abs(UNITY_MATRIX_P._m00), 0.1)), 0.5, 2.6);
                float aspectX      = lerp(1.0, screenAspect, _AspectStretch);
                float3 mistMul     = float3(_MistScale * aspectX, _MistScale, 1.0);
                float3 scaledOS    = i.positionOS.xyz * (objScale * mistMul);
                float3 centerVS    = TransformWorldToView(objToWorld._m03_m13_m23);
                float3 posVS       = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS      = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                // ==========================================================
                // 三阶段爆发曲线全前置到顶点（片元零阶段计算开销）
                // 整体明暗直接随爆发阶段递增：0(淡紫微光) -> 0.5(洋红迸发提亮) -> 1(大范围满爆高亮)
                // ==========================================================
                float prog        = saturate(_BurstProgress);
                float brightT     = pow(max(prog, 0.0001), _BrightnessCurve);
                float stageBright = lerp(_MinBrightness, _MaxBrightness, brightT);
                float reach       = lerp(0.64, 1.0,  smoothstep(0.05, 0.92, prog));
                float magEmerge   = smoothstep(0.12, 0.68, prog);
                float magFront    = lerp(0.22, 1.18, smoothstep(0.12, 0.92, prog));
                float fullCombine = smoothstep(0.55, 1.00, prog);
                float rayAmt      = smoothstep(0.10, 0.72, prog) * _BurstStretch;
                float purpleLerpT = smoothstep(0.15, 0.85, prog);

                o.color = half4(i.color.rgb * (i.color.a * (half)stageBright), i.color.a);

                // 柔云 UV：随爆发进度轻微向外撑开 + 极慢漂移（零 sin/cos 旋转）
                float  cloudScale = _NoiseScale * lerp(0.54, 0.42, prog);
                float2 drift      = frac(float2(_Time.y * _DriftSpeed, -_Time.y * _DriftSpeed * 0.63));
                o.uvCloud         = p * cloudScale + 0.5 + drift;

                // 放射采样参数：随进度把采样半径微微外推，产生“中间往外窜”的扩张感
                float radialBase = _RadialDensity + (1.0 - prog) * 0.14;
                float pulsePhase = frac(_Time.y * _OutwardPulseSpeed);
                o.radialCfg      = float4(radialBase, _RadialElongation, 1.0 / reach, pulsePhase);

                o.stageA = half4(
                    (half)magEmerge,
                    (half)(magFront - 0.40),
                    (half)fullCombine,
                    (half)rayAmt
                );

                o.stageB = half4(
                    (half)(1.0 / max(0.15, _MistSoftness)),
                    (half)lerp(1.0, 3.6, saturate(_ColorSeparation)),
                    (half)(_VeilOpacity * lerp(0.35, 1.0, prog)),
                    (half)purpleLerpT
                );

                o.lodCfg = half2(
                    (half)_MistSoftLod,
                    (half)max(0.0, _MistSoftLod - 0.85)
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 外接圆前置剔除 + 仅 1 次 rsqrt（零 atan2、零 sin/cos、零除法）
                float2 p  = i.localPos;
                float  r2 = dot(p, p);
                clip(0.98 - r2);

                float invR = rsqrt(max(r2, 1e-6));
                float r    = r2 * invR;
                half  rH   = (half)r;
                half  r2H  = (half)r2;
                half  rn   = (half)(r * i.radialCfg.z);
                clip(1.0h - rn);

                // 2. 两次 100% 完全并行的贴图采样（越靠外圈自动拉高 Mip LOD，外围更柔润且更省纹理带宽）
                half outerSoft = (half)_OuterSoftness;
                half cloudLod  = i.lodCfg.x + r2H * outerSoft * 2.0h;
                half radialLod = i.lodCfg.y + r2H * outerSoft * 1.4h;

                // 采样A：笛卡尔大尺度柔云 + 色域底场
                half4 nCloud = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, i.uvCloud, cloudLod);

                // 采样B：单位方向向量无 atan2 放射投影（360° 天然无缝，中间往外窜的放射状粒子雾束）
                float2 dir      = p * invR;
                float2 radialUV = dir * i.radialCfg.x + p * i.radialCfg.y + 0.5;
                half4  nRad     = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, radialUV, radialLod);

                // 3. 放射状破圆轮廓 + 外围超柔和宽幅羽化（消除外圈锯齿硬边）
                half polarBlend  = smoothstep(0.05h, 0.24h, rH);
                half rayAmt      = i.stageA.w;
                half edgeNoise   = lerp(nCloud.b, nRad.b, polarBlend * saturate(rayAmt * 1.4h));
                half edgeScale   = lerp(1.32h, 1.06h, outerSoft);
                half jagAmp      = lerp(0.34h, 0.16h, outerSoft);
                half rnJagged    = saturate(rn * (edgeScale - jagAmp * edgeNoise - 0.14h * nCloud.g));
                half rn2         = rnJagged * rnJagged;

                half f           = saturate(1.0h - rn2);
                half outerVelvet = saturate(1.0h - r2H);
                half outerSafety = outerVelvet * outerVelvet * lerp(1.0h, outerVelvet, outerSoft);
                half radialFade  = (f * f) * lerp(1.0h, f, (half)_FalloffTightness) * lerp(saturate(outerVelvet * 4.0h), outerSafety, outerSoft);
                half innerMask   = lerp(1.0h, saturate(r2H * 3.2h), (half)_InnerRecess);

                // 外圈逐渐弱化锐利放射细丝，只保留丝滑弥漫的大气雾光，过渡无硬边
                half outerRayDamp = lerp(1.0h, saturate(1.0h - r2H * 1.15h), outerSoft);

                // 4. 极低成本微弱外窜脉冲（纯三角波，零 sin/cos，运动不抢戏且几乎零开销）
                half pWave        = frac(rH * 1.35h - (half)i.radialCfg.w);
                half tri          = 1.0h - abs(pWave * 2.0h - 1.0h);
                half outwardSurge = 1.0h + (tri * tri - 0.35h) * ((half)_OutwardPulseAmp * rayAmt);

                // 5. 柔云底雾 + 中间往外窜的放射流束 + 外围丝滑全屏氛围霞光
                half softCloud = nCloud.g * 0.50h + nCloud.b * 0.50h;
                half radPlume  = lerp(softCloud, nRad.r * 0.50h + nRad.b * 0.50h, polarBlend);
                half baseField = lerp(softCloud, softCloud * 0.48h + radPlume * 0.52h, rayAmt * outerRayDamp);

                half tMist     = saturate((baseField - (half)_MistThreshold) * i.stageB.x);
                half coreMist  = tMist * tMist * (3.0h - 2.0h * tMist) * radialFade;
                // 宽幅丝绒底雾：从中心丝滑漫开到屏幕四角，避免外围突兀截断
                half wideHaze  = outerSafety * (0.55h + 0.45h * softCloud) * (half)_OuterHazeBoost;
                half mistMask  = saturate(coreMist + wideHaze) * innerMask;

                half streakSrc = saturate((nRad.r * 0.55h + nRad.a * 0.45h) * 1.60h - 0.48h) * polarBlend;
                half rayMask   = (streakSrc * streakSrc) * (0.35h + 0.65h * softCloud) * radialFade * innerMask * rayAmt * outwardSurge * outerRayDamp;

                // 6. 三阶段双色演进：淡紫 -> 中心放射迸发洋红 -> 大范围洋红+紫罗兰交错结合
                half domNoise = nCloud.b * 0.62h + lerp(nCloud.a, nRad.a, polarBlend) * 0.38h;
                half domVal   = saturate(domNoise + (rnJagged - 0.42h) * (half)_MagentaRadialBias);
                half magShare = saturate((domVal - 0.5h) * i.stageB.y + 0.5h);
                magShare      = magShare * magShare * (3.0h - 2.0h * magShare);
                half purShare = 1.0h - magShare;

                // 洋红由中心沿放射流束往外窜出的前沿遮罩（无除法 smoothstep）
                half tFront       = saturate((rH - (nRad.b - 0.5h) * 0.28h - i.stageA.y) * 2.0833h);
                half magFrontMask = 1.0h - tFront * tFront * (3.0h - 2.0h * tFront);
                half magStage     = i.stageA.x * magFrontMask;
                half fullCombine  = i.stageA.z;

                half purPresence = lerp(1.0h, 0.12h + 0.88h * purShare, magStage * lerp(0.85h, 0.72h, fullCombine));
                half purDensity  = (mistMask * purPresence + rayMask * (0.25h + 0.55h * purShare) * fullCombine) * (half)_PurpleWeight;
                half magDensity  = (mistMask * (0.06h + 0.94h * magShare) + rayMask * (0.50h + 0.50h * magShare)) * magStage * (half)_MagentaWeight;

                half3 purCol     = lerp(_SoftPurpleColor.rgb, _PurpleMistColor.rgb, i.stageB.w) * lerp(1.10h, 0.72h, rn2);
                half  crimBlend  = saturate(rn2 * 0.95h + (nCloud.a - 0.5h) * 0.35h) * lerp(0.35h, 1.0h, fullCombine);
                half3 magCol     = lerp(_MagentaBurstColor.rgb, _OuterCrimsonColor.rgb, crimBlend);

                half3 glowRGB = magCol * magDensity + purCol * purDensity;

                // 7. 预乘透明输出
                half  totalDensity = saturate(mistMask + rayMask * 0.35h);
                half  veilAlpha    = saturate(totalDensity * i.stageB.z);
                half3 finalRGB     = (_DarkVeilColor.rgb * veilAlpha + glowRGB) * i.color.rgb;

                return half4(finalRGB, veilAlpha * i.color.a);
            }
            ENDHLSL
        }
    }
}
