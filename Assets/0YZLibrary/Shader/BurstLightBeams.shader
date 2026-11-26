Shader "Custom/URP/BurstLightBeams"
{
    Properties
    {
        [Header(Stage Progression FadeIn Then Boost)]
        _Progress                  ("爆发进度(0淡入->中段增束增强->1满爆)", Range(0.0, 1.0)) = 0.75
        _FadeInEnd                 ("初段淡入完成点", Range(0.05, 0.6)) = 0.30
        _BoostStart                ("中后段增强起始点", Range(0.1, 0.7)) = 0.30
        _BoostPower                ("增强爆发曲率", Range(0.5, 4.0)) = 1.6
        _BaseIntensity             ("初段淡入后亮度", Range(0.05, 1.5)) = 0.22
        _PeakIntensity             ("满爆最终亮度", Range(0.1, 2.5)) = 0.62
        _EndFadeOut                ("末段淡出区间(0保持常亮)", Range(0.0, 0.5)) = 0.0

        [Space(10)]
        [Header(Preview And Particle Drive)]
        [ToggleUI] _AutoPlay       ("开启自动循环预览", Float) = 0
        _CycleSpeed                ("预览循环速度", Range(0.2, 4.0)) = 0.85
        [ToggleUI] _UseParticleAge ("粒子年龄驱动(需CustomStream UV.z)", Float) = 0

        [Space(10)]
        [Header(Beams Layout 6 To 8)]
        _BeamCount     ("最终光束数量(6~8束)", Range(6.0, 8.0)) = 7.0
        _RotateOffset  ("整体角度微调(度)", Range(-180.0, 180.0)) = 0.0
        _BeamReach     ("光束延伸半径(覆盖全屏)", Range(1.5, 25.0)) = 12.0
        _WidthScale    ("光束整体宽度倍率", Range(0.3, 2.5)) = 1.05
        _BeamSoftness  ("光束侧边羽化柔度(小更锐/大更柔)", Range(0.15, 1.0)) = 0.72
        _InnerRecess   ("爆心避让柔化(防中间过曝与接缝)", Range(0.0, 1.5)) = 0.32
        _RadialFalloff ("远端渐隐衰减曲率", Range(0.3, 3.0)) = 1.25

        [Space(10)]
        [Header(Inner Hot Pink To Outer Purple)]
        [HDR] _InnerPinkColor   ("内侧亮粉色(靠近爆发点)", Color) = (1.45, 0.36, 1.05, 1)
        [HDR] _OuterPurpleColor ("外侧冷紫色(向外延伸)", Color) = (0.36, 0.25, 1.28, 1)
        _PinkRadius             ("内侧亮粉起始过渡半径", Range(0.0, 3.0)) = 0.35
        _PurpleRadius           ("外侧纯紫完成过渡半径", Range(0.3, 8.0)) = 2.10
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

        // 纯加法混合：与白星、冲击波圆环、外层紫雾自然叠亮
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstLightBeams"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv         : TEXCOORD0; // z: 可选粒子生命周期 AgePercent
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS               : SV_POSITION;
                float2 localP                    : TEXCOORD0;
                // 8 束不对称动画光束的方向、宽度与阶段权重全在顶点预计算（零 atan2、零循环、零贴图）
                nointerpolation float4 dirX0     : TEXCOORD1;
                nointerpolation float4 dirY0     : TEXCOORD2;
                nointerpolation float4 dirX1     : TEXCOORD3;
                nointerpolation float4 dirY1     : TEXCOORD4;
                nointerpolation float4 sinW0     : TEXCOORD5;
                nointerpolation float4 sinW1     : TEXCOORD6;
                nointerpolation float4 weight0   : TEXCOORD7;
                nointerpolation float4 weight1   : TEXCOORD8;
                nointerpolation float4 radialCfg : TEXCOORD9; // x: invReach, y: colorStart, z: invColorSpan, w: softFactor
                half3  color                     : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _FadeInEnd;
                float _BoostStart;
                float _BoostPower;
                float _BaseIntensity;
                float _PeakIntensity;
                float _EndFadeOut;

                float _AutoPlay;
                float _CycleSpeed;
                float _UseParticleAge;

                float _BeamCount;
                float _RotateOffset;
                float _BeamReach;
                float _WidthScale;
                float _BeamSoftness;
                float _InnerRecess;
                float _RadialFalloff;

                half4 _InnerPinkColor;
                half4 _OuterPurpleColor;
                float _PinkRadius;
                float _PurpleRadius;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;

                // =========================================================================
                // 1. 阶段解析：先淡入(4~5束主光束) -> 再大幅增强并陆续新增至 6~8 束
                // =========================================================================
                float t = _Progress;
                if (_UseParticleAge > 0.5)
                {
                    t = i.uv.z;
                }
                else if (_AutoPlay > 0.5)
                {
                    t = frac(_Time.y * _CycleSpeed);
                }
                t = saturate(t);

                float fadeIn  = smoothstep(0.0, max(_FadeInEnd, 0.001), t);
                float boostT  = smoothstep(_BoostStart, 1.0, t);
                float boostP  = pow(max(boostT, 0.0001), _BoostPower) * step(0.0001, boostT);
                float endFade = (_EndFadeOut > 0.001) ? (1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t)) : 1.0;

                float stageIntensity = lerp(_BaseIntensity, _PeakIntensity, boostP) * fadeIn * endFade;
                float widthGrow      = lerp(0.80, 1.18, boostP) * _WidthScale;

                o.color = i.color.rgb * i.color.a;

                // =========================================================================
                // 2. 8 束星铁式非对称构图：
                //    组0(前4束先淡入)：右上主束(+14°)、右下副束(-9°)、左上主束(+169°)、正上束(+93°)
                //    组1(第5束早段跟进 + 第6~8束中后段陆续新增)：左下斜束(-106°)、左上新增(+146°)、右下新增(-34°)、右上新增(+44°)
                // =========================================================================
                float rotRad = radians(_RotateOffset);
                float4 ang0  = radians(float4(14.0, -9.0, 169.0, 93.0))   + rotRad;
                float4 ang1  = radians(float4(-106.0, 146.0, -34.0, 44.0)) + rotRad;

                sincos(ang0, o.dirY0, o.dirX0);
                sincos(ang1, o.dirY1, o.dirX1);

                // 每束独立的扇形半角宽度（主束宽而有张力，次束细而锐利）
                o.sinW0 = clamp(sin(radians(float4(6.0, 3.3, 5.4, 3.6))) * widthGrow, 0.012, 0.35);
                o.sinW1 = clamp(sin(radians(float4(5.0, 3.4, 3.8, 3.0))) * widthGrow, 0.012, 0.35);

                // 前 4 束随主进度淡入增强；第 5 束稍晚淡入；第 6~8 束在中后段陆续新增并受 _BeamCount(6~8) 控制
                float4 emerge0 = float4(
                    1.0,
                    1.0,
                    1.0,
                    smoothstep(0.03, 0.28, t)
                );
                float4 emerge1 = float4(
                    smoothstep(0.10, 0.38, t),
                    smoothstep(0.32, 0.58, t) * saturate(_BeamCount - 5.0),
                    smoothstep(0.45, 0.72, t) * saturate(_BeamCount - 6.0),
                    smoothstep(0.58, 0.86, t) * saturate(_BeamCount - 7.0)
                );

                // 各束固有亮度权重（主光束略亮，新增辅助光束略有层次）
                o.weight0 = float4(1.00, 0.86, 0.96, 0.80) * emerge0 * stageIntensity;
                o.weight1 = float4(0.92, 0.78, 0.74, 0.70) * emerge1 * stageIntensity;

                float reach     = max(_BeamReach, 0.5);
                float colorSpan = max(_PurpleRadius - _PinkRadius, 0.05);
                o.radialCfg     = float4(rcp(reach), _PinkRadius, rcp(colorSpan), max(_BeamSoftness, 0.05));

                // =========================================================================
                // 3. 顶点自适应扩边 + 相机广告牌（同 HollowStarImplosion / BurstShockwaveRing 坐标标准）
                // =========================================================================
                float quadRad = reach * 1.05;
                o.localP      = i.positionOS.xy * (2.0 * quadRad);

                float3 paddedOS = float3(i.positionOS.xy * quadRad, i.positionOS.z);
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float3 scaledOS = paddedOS * objScale;
                float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p  = i.localP;
                float  aa = max(fwidth(p.x), fwidth(p.y));

                // 仅 1 次 rsqrt 同时拿到半径 r、单位方向 dir 与抗锯齿角宽度 aaAngle
                float r2   = dot(p, p);
                float invR = rsqrt(max(r2, 1e-6));
                float r    = r2 * invR;

                float rNorm = r * i.radialCfg.x;
                // 超出外接圆直接剔除，减少四角透明空白区域开销
                clip(1.0 - rNorm);

                float2 dir        = p * invR;
                float  aaAngle    = min(aa * invR, 0.25);
                float  softFactor = i.radialCfg.w;

                // 8 束光束分两组 4 路 SIMD 并行计算（用 |sin(Δθ)| 保证线性角羽化与高精度，零 atan2）
                float4 perp0 = abs(dir.x * i.dirY0 - dir.y * i.dirX0);
                float4 fwd0  = saturate((dir.x * i.dirX0 + dir.y * i.dirY0) * 6.0);
                float4 u0    = saturate((i.sinW0 - perp0) * rcp(max(i.sinW0 * softFactor, aaAngle)));
                float4 m0    = u0 * u0 * (3.0 - 2.0 * u0) * fwd0;

                float4 perp1 = abs(dir.x * i.dirY1 - dir.y * i.dirX1);
                float4 fwd1  = saturate((dir.x * i.dirX1 + dir.y * i.dirY1) * 6.0);
                float4 u1    = saturate((i.sinW1 - perp1) * rcp(max(i.sinW1 * softFactor, aaAngle)));
                float4 m1    = u1 * u1 * (3.0 - 2.0 * u1) * fwd1;

                half beamSum = (half)(dot(m0, i.weight0) + dot(m1, i.weight1));

                // 爆心柔化避让（防中间汇聚点过曝发白与接缝）+ 远端自然渐隐
                half innerFade  = (_InnerRecess > 0.001) ? (half)smoothstep(0.0, _InnerRecess, r) : 1.0h;
                half radialFade = pow(max(1.0h - (half)rNorm, 0.0001h), (half)_RadialFalloff) * innerFade;

                // 颜色按真实半径 r 渐变：内侧亮粉(_PinkRadius) -> 屏幕中段迅速过渡为通透冷紫(_PurpleRadius)
                half  tCol    = (half)saturate((r - i.radialCfg.y) * i.radialCfg.z);
                half  colorT  = tCol * tCol * (3.0h - 2.0h * tCol);
                half3 beamCol = lerp(_InnerPinkColor.rgb, _OuterPurpleColor.rgb, colorT);

                half3 finalRGB = beamCol * (beamSum * radialFade) * i.color;

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
