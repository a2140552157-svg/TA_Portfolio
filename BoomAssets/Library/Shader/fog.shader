Shader "Custom/URP/fog"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(R烟丝 G云团 BA扭曲)", 2D) = "gray" {}

        [Space(10)]
        [Header(Billboard)]
        [Toggle] _EnableBillboard ("开启广告牌", Float) = 1
        _BillboardRoll           ("广告牌平面旋转", Range(-180, 180)) = 0

        [Space(10)]
        [Header(Magenta Mist Palette)]
        [HDR] _InnerGlowColor ("内核吸入亮粉紫色", Color) = (1.65, 0.48, 1.55, 1)
        [HDR] _MidMagentaColor("中段洋红烟雾色", Color) = (1.35, 0.06, 0.62, 1)
        _OuterMistColor       ("外围暗紫红薄雾色", Color) = (0.52, 0.03, 0.30, 1)
        _MistIntensity        ("整体烟雾亮度", Range(0.2, 2.5)) = 1.05
        _OuterOpacity         ("外围雾气实体感(越低越像薄雾)", Range(0.0, 0.85)) = 0.28
        _OuterSoftness        ("外围烟雾羽化柔度", Range(0.8, 3.2)) = 1.85
        _CoreRecess           ("中心防过曝留白(让给十字光)", Range(0.0, 0.35)) = 0.14

        [Space(10)]
        [Header(Silhouette And Flow Density)]
        _OuterReach               ("烟雾扩散范围", Range(0.45, 0.96)) = 0.88
        [IntRange] _Petals        ("花瓣轮廓数量", Range(3, 10)) = 5
        _PetalAmp                 ("外围花瓣柔和起伏", Range(0.0, 0.25)) = 0.12
        _RadialTiling             ("径向烟丝拉伸密度", Range(0.3, 2.5)) = 0.95
        [IntRange] _AngularTiling ("外层柔雾环向密度", Range(1, 4)) = 2
        [IntRange] _StreamDensity ("内吸丝缕环向密度", Range(2, 6)) = 4

        [Space(10)]
        [Header(Rotation And 360 Suction)]
        _RotSpeed         ("单向旋转速度(负顺正逆)", Range(-3.0, 3.0)) = -0.32
        _InwardSpeed      ("全方向向内吸入速度", Range(0.1, 4.0)) = 1.25
        _SwirlTwist       ("向心卷曲力度(越小越直吸)", Range(-1.8, 1.8)) = -0.35
        _AsyncSuction     ("无秩序异步吸入(局部先吸)", Range(0.0, 1.5)) = 0.80
        _NoiseScale       ("扭曲流动尺度", Range(0.4, 2.5)) = 1.0
        _DistortStrength  ("烟雾柔和扭曲力度", Range(0.0, 0.35)) = 0.16
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // 预乘透明混合：外围低 Alpha 呈半透明薄雾，中内段洋红丝缕自然发光
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ChaoticPetalVortex"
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
                half4  color       : COLOR;

                nointerpolation float4 animData  : TEXCOORD1; // x: rotAngle, y: outerFlow, z: fastStreamFlow, w: asyncTime
                nointerpolation float4 polarData : TEXCOORD2; // x: outerAngScale, y: streamAngScale, z: petalCount, w: safeFlowMod
                nointerpolation float2 shapeData : TEXCOORD3; // x: invOuterReach, y: warpRadScale
            };

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _EnableBillboard;
                float _BillboardRoll;

                half4 _InnerGlowColor;
                half4 _MidMagentaColor;
                half4 _OuterMistColor;
                float _MistIntensity;
                float _OuterOpacity;
                float _OuterSoftness;
                float _CoreRecess;

                float _OuterReach;
                float _Petals;
                float _PetalAmp;
                float _RadialTiling;
                float _AngularTiling;
                float _StreamDensity;

                float _RotSpeed;
                float _InwardSpeed;
                float _SwirlTwist;
                float _AsyncSuction;
                float _NoiseScale;
                float _DistortStrength;
            CBUFFER_END

            #define INV_TWO_PI 0.15915494309

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localPos = i.positionOS.xy * 2.0;
                o.color    = i.color;

                // 广告牌朝向
                if (_EnableBillboard > 0.5)
                {
                    float4x4 objToWorld = GetObjectToWorldMatrix();
                    float3 objScale = float3(
                        length(objToWorld._m00_m10_m20),
                        length(objToWorld._m01_m11_m21),
                        length(objToWorld._m02_m12_m22)
                    );

                    float3 scaledOS = i.positionOS.xyz * objScale;
                    float s, c;
                    sincos(radians(_BillboardRoll), s, c);
                    float2 rotatedXY = float2(
                        scaledOS.x * c - scaledOS.y * s,
                        scaledOS.x * s + scaledOS.y * c
                    );

                    float3 centerWS = objToWorld._m03_m13_m23;
                    float3 centerVS = TransformWorldToView(centerWS);
                    float3 posVS    = centerVS + float3(rotatedXY.x, rotatedXY.y, -scaledOS.z);
                    o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));
                }
                else
                {
                    o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                }

                float t          = _Time.y;
                float rotAngle   = t * _RotSpeed;
                float outerRate  = _InwardSpeed * 0.36;
                float outerFlow  = t * outerRate;
                float streamFlow = t * (_InwardSpeed * 0.62);
                float asyncSpeed = 1.15;

                o.animData = float4(rotAngle, outerFlow, streamFlow, t * asyncSpeed);

                // 限制异步振幅，保证全 360° 导数恒为正（各方向快慢交替吸入，绝不倒吐）
                float safeFlowMod = min(0.28, (outerRate * 0.85) / (asyncSpeed * 1.85)) * saturate(_AsyncSuction);

                float outerTiles  = max(1.0, round(_AngularTiling));
                float streamTiles = max(2.0, round(_StreamDensity));

                o.polarData = float4(
                    outerTiles * INV_TWO_PI,
                    streamTiles * INV_TWO_PI,
                    round(_Petals),
                    safeFlowMod
                );

                o.shapeData = float2(
                    1.0 / max(0.25, _OuterReach),
                    _NoiseScale * 0.55
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p  = i.localPos;
                float  r2 = dot(p, p);

                // 外接圆前置剔除，省掉四角无效像素
                clip(0.995 - r2);

                float r     = sqrt(r2);
                float theta = atan2(p.y, p.x + 1e-6);

                // 引力吸入径向映射：外圈柔和成团，越靠近中心流速越快、烟丝拉得越细长
                float radialAccel = r * (0.55 + 0.45 * r);

                // 无秩序异步吸入波（整数倍角频无缝拼接 + 非整数倍时频制造各方向此起彼伏的吸力）
                float at = i.animData.w;
                float asyncWave =
                    sin(theta - at * 1.13) * 0.48 +
                    sin(2.0 * theta + at * 1.87 + 1.6) * 0.32 +
                    cos(3.0 * theta - at * 2.63 + 0.8) * 0.25;
                float localPull = saturate(asyncWave * 0.55 + 0.5);
                localPull = localPull * localPull;

                // 1. 第 1 次采样：极坐标低频扭曲场（也跟着向中心吸入，彻底消除外围原地不动感）
                float warpAng  = (theta + i.animData.x * 0.55) * INV_TWO_PI;
                float warpRad  = radialAccel * i.shapeData.y + i.animData.y * 0.65;
                half4 texWarp  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(warpAng, warpRad), 0);
                // 中心奇点附近柔化扭曲，避免极点捏死
                half warpFade  = smoothstep(0.04h, 0.26h, (half)r);
                half2 warpVec  = (texWarp.ba - 0.5h) * (2.0h * warpFade);

                // 2. 第 2 次采样：外围及中段蓬松柔雾（全 360° 连续吸入，G 柔云 + R 烟丝）
                float swirl      = _SwirlTwist * saturate(1.0 - r * 0.75);
                float angOuter   = (theta + i.animData.x + swirl) * i.polarData.x;
                float radOuter   = radialAccel * _RadialTiling + i.animData.y + asyncWave * i.polarData.w;
                float2 uvOuter   = float2(angOuter, radOuter) + (float2)warpVec * _DistortStrength;
                half2 texOuter   = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uvOuter, 0).rg;

                // 3. 第 3 次采样：更细长、流速更快的向心拉丝薄雾（加强从外到里的径向抽吸趋势）
                float angStream  = (theta + i.animData.x * 1.15 + swirl * 0.65) * i.polarData.y;
                float radStream  = radialAccel * (_RadialTiling * 0.55) + i.animData.z + asyncWave * i.polarData.w * 0.75;
                float2 uvStream  = float2(angStream, radStream) - (float2)warpVec.yx * (_DistortStrength * 0.75);
                half2 texStream  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uvStream, 0).rg;

                // ==========================================================
                // 4. 柔和的羽化外轮廓（去掉硬切镂空，外围像真实薄雾一样渐隐扩散）
                // ==========================================================
                float petalTheta = theta + i.animData.x + (float)warpVec.x * 0.45;
                float petalWave  = cos(i.polarData.z * petalTheta);

                // 用柔和云团和花瓣波微调雾气边界，同时保留四面八方不规则的飘散感
                float reachMod = 1.0 + _PetalAmp * petalWave
                               + ((float)texWarp.y - 0.5) * 0.28
                               - localPull * 0.10 * _AsyncSuction;
                half normR = (half)(r * i.shapeData.x / max(0.45, reachMod));

                // 宽范围平滑径向包络：外圈自然渐隐为 0，绝不切硬边
                half radialEnv  = saturate(1.0h - normR);
                half softFalloff = (half)pow(max(0.0001, (float)radialEnv), _OuterSoftness);
                half quadSafety = (half)smoothstep(0.99, 0.74, r);

                // ==========================================================
                // 5. 合成蓬松薄雾 + 向心烟丝
                // ==========================================================
                // 外层偏柔和云团，越往中心烟丝丝缕越清晰
                half softCloud   = smoothstep(0.08h, 0.96h, texOuter.y * 0.56h + texStream.y * 0.26h + texWarp.y * 0.18h);
                half wispyStreak = smoothstep(0.12h, 0.94h, texOuter.x * 0.48h + texStream.x * 0.52h);

                // 外圈雾气极柔（云团主导），中内圈带清晰向心抽吸丝缕
                half innerRatio  = smoothstep(0.15h, 0.85h, radialEnv);
                half mistShape   = lerp(softCloud * (0.45h + 0.55h * wispyStreak), wispyStreak * 0.72h + softCloud * 0.42h, innerRatio);

                // 中心轻微留白，避免叠在你的 ChargeFlash 白核上糊成一大坨死白
                half coreEase    = smoothstep(0.0h, max(0.02h, (half)_CoreRecess), (half)r);
                half suctionLift = 1.0h + (half)(localPull * 0.22 * saturate(_AsyncSuction));

                // 总雾气浓度
                half mistMask = softFalloff * mistShape * quadSafety * suctionLift;

                // ==========================================================
                // 6. 色彩分层与预乘输出（外围暗紫薄雾 -> 中段洋红烟雾 -> 内核亮粉紫丝）
                // ==========================================================
                half3 mistCol = lerp(_OuterMistColor.rgb, _MidMagentaColor.rgb, smoothstep(0.06h, 0.52h, radialEnv));
                mistCol       = lerp(mistCol, _InnerGlowColor.rgb, smoothstep(0.42h, 0.92h, radialEnv) * (0.45h + 0.55h * wispyStreak));

                // 压低中心最内部亮度，保留外围与中段饱满的洋红雾感
                half glowWeight = mistMask * lerp(0.55h, 1.0h, coreEase) * (half)_MistIntensity;
                half3 glowRGB   = mistCol * glowWeight;

                // 外围只给很轻的 Alpha 保持“薄雾通透感”，不发死不结块
                half mistAlpha  = saturate(softFalloff * softCloud * quadSafety * (half)_OuterOpacity);
                half3 baseRGB   = _OuterMistColor.rgb * (mistAlpha * 0.65h);

                half3 finalRGB   = (baseRGB + glowRGB) * i.color.rgb * i.color.a;
                half  finalAlpha = saturate(mistAlpha + glowWeight * 0.18h) * i.color.a;

                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}