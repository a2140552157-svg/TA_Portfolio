Shader "Custom/URP/HollowStarImplosion"
{
    Properties
    {
        [Header(Implosion Progress And Nonlinear Easing)]
        _Progress             ("收束进度(0大斜镂空->1闭合归正)", Range(0.0, 1.0)) = 0.0
        _EaseCurve            ("非线性缓动(-1急刹 0线性 +1猛吸)", Range(-1.0, 1.0)) = -0.65
        _EasePower            ("缓动曲率强度", Range(1.0, 5.0)) = 2.8
        _HoleCloseSpeed       ("镂空提前闭合倍率", Range(0.8, 1.8)) = 1.12
        _EndFadeOut           ("闭合末段淡出区间(0常亮)", Range(0.0, 0.5)) = 0.0

        [Space(10)]
        [Header(Preview And Particle Drive)]
        [Toggle] _AutoPlay       ("开启自动循环预览", Float) = 0
        _CycleSpeed              ("预览循环速度", Range(0.2, 4.0)) = 1.2
        [Toggle] _UseParticleAge ("粒子年龄驱动(需CustomStream UV.z)", Float) = 0

        [Space(10)]
        [Header(Billboard)]
        [Toggle] _EnableBillboard ("开启广告牌", Float) = 1

        [Space(10)]
        [Header(Rotation Scale And Skew)]
        _StartAngle   ("起始旋转角(负值->0为逆时针回正)", Range(-90.0, 90.0)) = -18.0
        _EndAngle     ("结束归正角", Range(-90.0, 90.0)) = 0.0
        _StartSkew    ("起始错切斜劈(收束时归0)", Range(-0.5, 0.5)) = 0.16
        _StartScale   ("起始缩放(大)", Range(0.3, 1.5)) = 0.92
        _EndScale     ("结束缩放(小)", Range(0.2, 1.5)) = 0.78
        _WidthScale   ("横向臂宽比例", Range(0.4, 1.6)) = 1.08
        _HeightScale  ("纵向臂高比例", Range(0.4, 1.6)) = 0.96
        _BottomExtend ("下臂拉长比例(还原星铁不对称)", Range(0.7, 1.6)) = 1.0

        [Space(10)]
        [Header(Hollow Star SDF Shape)]
        _StartOuterConcavity ("起始外凹度(越大越厚实)", Range(0.28, 0.75)) = 0.50
        _EndOuterConcavity   ("回正外凹度(越小越尖锐细刃)", Range(0.24, 0.65)) = 0.38
        _StartHoleRadius     ("起始中空镂空大小", Range(0.0, 0.85)) = 0.70
        _EndHoleRadius       ("回正后镂空大小(保持中空)", Range(0.0, 0.85)) = 0.58
        _EdgeSoftness        ("抗锯齿边缘柔度", Range(0.5, 3.0)) = 1.25

        [Space(10)]
        [Header(HDR Colors And Rim Glow)]
        [HDR] _CoreColor ("纯白星框核心色", Color) = (3.6, 3.8, 4.6, 1)
        [HDR] _RimColor  ("冷蓝紫霓虹描边色", Color) = (0.72, 0.20, 2.95, 1)
        [HDR] _GlowColor ("外扩散洋红紫微光", Color) = (1.15, 0.12, 1.85, 1)
        _RimWidth        ("蓝紫描边宽度", Range(0.01, 0.25)) = 0.08
        _GlowWidth       ("外扩散微光范围", Range(0.05, 0.5)) = 0.22
        _GlowIntensity   ("外扩散微光强度", Range(0.0, 1.5)) = 0.48
        _QuadEdgeFade    ("面片四边防切边柔化", Range(0.02, 0.25)) = 0.08
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // 纯加法混合：直接叠加在 ChargeFlash 与 OuterPurpleMist 之上，不压黑底层白核
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "HollowStarImplosion"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv         : TEXCOORD0; // xy: Quad UV, z: 可选粒子生命周期 AgePercent
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localPos    : TEXCOORD0; // [-1, 1] 归一化面片坐标
                half4  color       : COLOR;     // 预乘顶点色、Alpha 与末段淡出

                // 所有非线性缓动、旋转三角函数、倒数与凹度全在顶点预计算
                nointerpolation float4 rotSkewScale : TEXCOORD1; // x: cos, y: sin, z: skew, w: invScale
                nointerpolation float4 shapeA       : TEXCOORD2; // x: outerC, y: invOuterC, z: innerC, w: invInnerC
                nointerpolation float4 shapeB       : TEXCOORD3; // x: outerR, y: innerR, z: invWidth, w: invHeight
                nointerpolation float2 miscParams   : TEXCOORD4; // x: invBottomExt, y: quadFadeStart
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _EaseCurve;
                float _EasePower;
                float _HoleCloseSpeed;
                float _EndFadeOut;

                float _AutoPlay;
                float _CycleSpeed;
                float _UseParticleAge;

                float _EnableBillboard;

                float _StartAngle;
                float _EndAngle;
                float _StartSkew;
                float _StartScale;
                float _EndScale;
                float _WidthScale;
                float _HeightScale;
                float _BottomExtend;

                float _StartOuterConcavity;
                float _EndOuterConcavity;
                float _StartHoleRadius;
                float _EndHoleRadius;
                float _EdgeSoftness;

                half4 _CoreColor;
                half4 _RimColor;
                half4 _GlowColor;
                float _RimWidth;
                float _GlowWidth;
                float _GlowIntensity;
                float _QuadEdgeFade;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localPos = i.positionOS.xy * 2.0;

                // 广告牌朝向相机（兼容 Unity Quad 与 SmokeTightOctagon.obj）
                if (_EnableBillboard > 0.5)
                {
                    float4x4 objToWorld = GetObjectToWorldMatrix();
                    float3 objScale = float3(
                        length(objToWorld._m00_m10_m20),
                        length(objToWorld._m01_m11_m21),
                        length(objToWorld._m02_m12_m22)
                    );
                    float3 scaledOS = i.positionOS.xyz * objScale;
                    float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                    float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                    o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));
                }
                else
                {
                    o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                }

                // ==========================================================
                // 1. 解析进度 t ∈ [0, 1] 与非线性缓动（零片元开销）
                // ==========================================================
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

                // 连续非线性缓动：-1 = 先快急刹(Ease-Out)，0 = 线性，+1 = 蓄力猛吸(Ease-In)
                float easeIn  = pow(max(t, 0.0001), _EasePower);
                float easeOut = 1.0 - pow(max(1.0 - t, 0.0001), _EasePower);
                float ease    = lerp(easeOut, easeIn, saturate(_EaseCurve * 0.5 + 0.5));

                float holeEase = saturate(ease * _HoleCloseSpeed);

                // 可选末段淡出（用于无缝交接给其他光效层）
                float endAlpha = 1.0;
                if (_EndFadeOut > 0.001)
                {
                    endAlpha = 1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t);
                }
                o.color = half4(i.color.rgb * (i.color.a * (half)endAlpha), i.color.a);

                // ==========================================================
                // 2. 预计算：逆时针回正旋转 + 错切归正 + 从大到小缩放 + 全程保持中空镂空
                // ==========================================================
                float visualAngle = radians(lerp(_StartAngle, _EndAngle, ease));
                float s, c;
                sincos(visualAngle, s, c);

                float skew  = lerp(_StartSkew, 0.0, ease);
                float scale = max(lerp(_StartScale, _EndScale, ease), 0.05);

                o.rotSkewScale = float4(c, s, skew, 1.0 / scale);

                float outerC = clamp(lerp(_StartOuterConcavity, _EndOuterConcavity, ease), 0.22, 0.85);
                // 内镂空凹度比外廓略缓，使星框在腰部厚实、四角自然收成极锐刀锋
                float innerC = clamp(outerC + lerp(0.06, 0.03, ease), 0.24, 0.90);

                o.shapeA = float4(outerC, 1.0 / outerC, innerC, 1.0 / innerC);

                float outerR = 0.92;
                float innerR = lerp(_StartHoleRadius, _EndHoleRadius, holeEase);

                o.shapeB = float4(
                    outerR,
                    innerR,
                    1.0 / max(_WidthScale, 0.05),
                    1.0 / max(_HeightScale, 0.05)
                );

                o.miscParams = float2(
                    1.0 / max(_BottomExtend, 0.1),
                    1.0 - _QuadEdgeFade
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.localPos;

                // 1. 面片四边保护遮罩（防止旋转/拉长时碰到 Quad 边缘切硬边）
                float2 edgeFade = smoothstep(1.0, i.miscParams.y, abs(p));
                half quadMask   = (half)(edgeFade.x * edgeFade.y);
                clip(quadMask - 0.0001h);

                // 2. 逆向旋转 + 错切归正 + 四臂缩放（视觉旋转 +angle 等价于采样点反旋 -angle）
                float c = i.rotSkewScale.x;
                float s = i.rotSkewScale.y;
                float2 q = float2(p.x * c + p.y * s, -p.x * s + p.y * c);
                q.x -= q.y * i.rotSkewScale.z;

                float yArmInv = q.y < 0.0 ? (i.shapeB.w * i.miscParams.x) : i.shapeB.w;
                q *= float2(i.shapeB.z, yArmInv) * i.rotSkewScale.w;

                // 3. 纯数学超椭圆内凹四角星 SDF（零贴图采样，无限锐利）
                float2 aq = max(abs(q), 1e-5);
                float outerField = pow(pow(aq.x, i.shapeA.x) + pow(aq.y, i.shapeA.x), i.shapeA.y);
                float innerField = pow(pow(aq.x, i.shapeA.z) + pow(aq.y, i.shapeA.z), i.shapeA.w);

                // 屏幕空间自适应抗锯齿（杜绝极细星尖出现虚线噪点）
                float outerR  = i.shapeB.x;
                float innerR  = i.shapeB.y;
                float aaOuter = max(fwidth(outerField) * _EdgeSoftness, 0.004);
                float aaInner = max(fwidth(innerField) * _EdgeSoftness, 0.004);

                half outerMask = (half)(1.0 - smoothstep(outerR - aaOuter, outerR + aaOuter, outerField));

                // 中空镂空洞 + 内沿蓝紫描边（仅当 _EndHoleRadius 主动设为 0 且完全闭合时跳过）
                half innerHole = 1.0h;
                half inEdgeRim = 0.0h;
                [branch]
                if (innerR > 0.002)
                {
                    innerHole = (half)smoothstep(innerR - aaInner, innerR + aaInner, innerField);
                    half inRimBand = (half)smoothstep(innerR - _RimWidth * 0.85, innerR, innerField);
                    inEdgeRim = inRimBand * (1.0h - innerHole);
                }

                // 4. 分层着色：纯白锐利星框 + 外/内电光蓝紫描边 + 仅向外扩散的洋红紫微光（镂空中心保持彻底透亮）
                half coreStar = outerMask * innerHole;

                half rimOuter   = (half)(1.0 - smoothstep(outerR, outerR + max(_RimWidth, aaOuter), outerField));
                half outEdgeRim = saturate(rimOuter - outerMask) * innerHole;
                half rimMask    = saturate(outEdgeRim + inEdgeRim * 0.75h);

                half haloOuter = (half)(1.0 - smoothstep(outerR * 0.85, outerR + max(_GlowWidth, 0.01), outerField));
                half haloMask  = haloOuter * haloOuter * innerHole * (half)_GlowIntensity;

                half3 finalRGB = (_CoreColor.rgb * coreStar
                                + _RimColor.rgb  * rimMask
                                + _GlowColor.rgb * haloMask) * quadMask * i.color.rgb;

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
