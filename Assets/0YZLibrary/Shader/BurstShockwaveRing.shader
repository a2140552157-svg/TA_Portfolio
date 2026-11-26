Shader "Custom/URP/BurstShockwaveRing"
{
    Properties
    {
        [Header(Expansion Animation)]
        _Progress   ("扩散进度(0爆发点->1扩出全屏)", Range(0.0, 1.0)) = 0.35
        _EaseCurve  ("非线性缓动(-1先快急刹 0线性 +1加速冲出)", Range(-1.0, 1.0)) = -0.35
        _EasePower  ("缓动曲率强度", Range(1.0, 5.0)) = 2.2
        _FadeInEnd  ("爆发初段淡入区间", Range(0.0, 0.3)) = 0.05
        _EndFadeOut ("扩散末段淡出区间(0直冲出屏)", Range(0.0, 0.5)) = 0.15

        [Space(10)]
        [Header(Asymmetric Ring Shape)]
        _StartRadius    ("起始半径(爆发点)", Range(0.0, 1.0)) = 0.02
        _EndRadius      ("最大扩散半径(超出全屏)", Range(1.0, 25.0)) = 10.0
        _AsymAngle      ("大环径方向角(-135=左下)", Range(-180.0, 180.0)) = -135.0
        _AsymOffset     ("环径偏心比例(左下大/右上小)", Range(0.0, 0.85)) = 0.30
        _StartWidth     ("起始环线粗细", Range(0.002, 0.25)) = 0.018
        _EndWidth       ("扩出时环线粗细", Range(0.002, 0.5)) = 0.11
        _ThicknessAsym  ("粗细不对称(左下更粗/右上更细)", Range(0.0, 0.85)) = 0.52
        _BrightnessAsym ("亮度不对称(右上略收细暗化)", Range(0.0, 0.8)) = 0.32
        _EdgeSoftness   ("抗锯齿边缘柔度", Range(0.5, 3.0)) = 1.0

        [Space(10)]
        [Header(HDR Colors And Shockwave Glow)]
        [HDR] _CoreColor ("纯白圆环核心色", Color) = (3.8, 3.9, 4.5, 1)
        [HDR] _RimColor  ("冷蓝紫紧致描边色", Color) = (0.95, 0.30, 3.20, 1)
        [HDR] _GlowColor ("洋红紫扩散辉光色", Color) = (1.35, 0.14, 2.05, 1)
        _RimWidth        ("蓝紫描边宽度倍率", Range(0.1, 4.0)) = 1.2
        _GlowWidth       ("扩散辉光宽度倍率", Range(0.5, 10.0)) = 3.8
        _InnerTrailScale ("内侧冲击拖尾倍率", Range(1.0, 4.0)) = 1.75
        _GlowIntensity   ("扩散辉光强度", Range(0.0, 1.5)) = 0.65
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+2"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // 纯加法混合：叠加在星芒与爆发光晕之上
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstShockwaveRing"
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
                float4 positionHCS            : SV_POSITION;
                float2 localP                 : TEXCOORD0; // 以圆环几何中心为原点的局部坐标
                nointerpolation float4 ringA  : TEXCOORD1; // x: radius, y: baseHalfWidth, z: maxReach, w: hwAsym(halfWidth*_ThicknessAsym)
                nointerpolation float4 ringB  : TEXCOORD2; // xy: biasDir(左下单位向量), z: invRimMul, w: invGlowOut
                nointerpolation half4 asymCfg : TEXCOORD3; // x: invGlowIn, y: brightBase, z: brightHalf, w: glowIntensity
                half3  color                  : COLOR;     // 预乘顶点色、Alpha、淡入与淡出
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _EaseCurve;
                float _EasePower;
                float _FadeInEnd;
                float _EndFadeOut;

                float _StartRadius;
                float _EndRadius;
                float _AsymAngle;
                float _AsymOffset;
                float _StartWidth;
                float _EndWidth;
                float _ThicknessAsym;
                float _BrightnessAsym;
                float _EdgeSoftness;

                half4 _CoreColor;
                half4 _RimColor;
                half4 _GlowColor;
                float _RimWidth;
                float _GlowWidth;
                float _InnerTrailScale;
                float _GlowIntensity;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;

                // 1. 进度由时间轴脚本直接驱动；淡入/淡出归零时在顶点直接坍缩面片跳过全部全屏片元
                float t       = saturate(_Progress);
                float fadeIn  = (_FadeInEnd  > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                float fadeOut = (_EndFadeOut > 0.001) ? (1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t)) : 1.0;
                float fade    = fadeIn * fadeOut;

                if (fade <= 0.0001)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.localP      = 0.0;
                    o.ringA       = 0.0;
                    o.ringB       = 0.0;
                    o.asymCfg     = 0.0h;
                    o.color       = 0.0h;
                    return o;
                }

                float easeIn  = pow(max(t, 0.0001), _EasePower);
                float easeOut = 1.0 - pow(max(1.0 - t, 0.0001), _EasePower);
                float ease    = lerp(easeOut, easeIn, saturate(_EaseCurve * 0.5 + 0.5));
                o.color       = i.color.rgb * (i.color.a * (half)fade);

                // 2. 圆环半径、偏心位移（左下环径大、右上环径小）与线宽、不对称项全在顶点预计算
                float radius    = lerp(_StartRadius, _EndRadius, ease);
                float halfWidth = max(lerp(_StartWidth, _EndWidth, ease) * 0.5, 0.001);
                float hwAsym    = halfWidth * _ThicknessAsym;

                float s, c;
                sincos(radians(_AsymAngle), s, c);
                float2 biasDir      = float2(c, s); // 默认 -135° = (-0.707, -0.707) 指向左下
                float2 centerOffset = biasDir * (radius * _AsymOffset);

                // 最大覆盖半径（含粗端线宽与内侧拖尾辉光），确保面片始终包住圆环且不切边
                float maxHalfW  = halfWidth + hwAsym;
                float maxGlow   = maxHalfW * max(_GlowWidth * _InnerTrailScale, _RimWidth);
                float maxReach  = maxHalfW + maxGlow + 0.06;
                float quadRad   = radius + maxReach + 0.06;

                float invGlowOut = rcp(max(_GlowWidth, 0.05));
                float invGlowIn  = invGlowOut * rcp(max(_InnerTrailScale, 1.0));
                half  brightHalf = (half)(_BrightnessAsym * 0.5);

                o.localP  = i.positionOS.xy * (2.0 * quadRad);
                o.ringA   = float4(radius, halfWidth, maxReach, hwAsym);
                o.ringB   = float4(biasDir, rcp(max(_RimWidth, 0.05)), invGlowOut);
                o.asymCfg = half4((half)invGlowIn, 1.0h - brightHalf, brightHalf, (half)_GlowIntensity);

                // 3. 顶点自适应扩边 + 偏心平移 + 相机广告牌（同 HollowStarImplosion 尺寸标准，且永不穿近裁剪面）
                // Unity Quad positionOS.xy ∈ [-0.5, 0.5]，乘 quadRad 后半宽为 0.5 * quadRad，与 localP = 2 * quadRad * positionOS.xy 对齐
                float3 paddedOS = float3(i.positionOS.xy * quadRad + centerOffset * 0.5, i.positionOS.z);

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
                float2 p = i.localP;

                // 在 clip 之前计算屏幕像素步长（广告牌平面内全局均匀，彻底无衍生警告且精准抗锯齿）
                float aa = clamp(max(fwidth(p.x), fwidth(p.y)) * _EdgeSoftness, 0.0008, 0.08);

                // 仅 1 次 rsqrt 同时拿到半径 r 与方向点积 dirDot（零 atan2、零 sin/cos）
                float r2   = dot(p, p);
                float invR = rsqrt(max(r2, 1e-8));
                float r    = r2 * invR;

                float d    = r - i.ringA.x; // >0 在环外侧，<0 在环内侧
                float absD = abs(d);
                // 扩散到全屏时，直接剔除圆环内外空白区域，大幅节省片元着色开销
                clip(i.ringA.z - absD);

                // 1. 方向性粗细与亮度调制（代数化简为单次 MAD，省去 lerp 与向量缩放）
                float dirDot  = dot(p, i.ringB.xy) * invR;
                float localHW = i.ringA.y + dirDot * i.ringA.w;
                half  bright  = i.asymCfg.y + (half)dirDot * i.asymCfg.z;

                // 2. 锐利纯白圆环核心（矢量级抗锯齿）
                float coreDist = absD - localHW;
                half  uCore    = (half)saturate(0.5 - coreDist * (0.5 * rcp(aa)));
                half  coreMask = uCore * uCore * (3.0h - 2.0h * uCore);

                // 3. 紧致蓝紫描边 + 外扩散/内拖尾洋红紫辉光（复用单次 coreNorm 归一化距离）
                half coreNorm = (half)(coreDist * rcp(max(localHW, aa)));
                half invGlow  = (d < 0.0) ? i.asymCfg.x : (half)i.ringB.w;

                half uRim    = saturate(1.0h - coreNorm * (half)i.ringB.z);
                half rimBand = uRim * uRim * (3.0h - 2.0h * uRim);
                half rimMask = rimBand * (1.0h - coreMask);

                half uGlow    = saturate(1.0h - coreNorm * invGlow);
                half glowT    = uGlow * uGlow * (3.0h - 2.0h * uGlow);
                half glowMask = (glowT * glowT) * i.asymCfg.w;

                half3 finalRGB = (_CoreColor.rgb * coreMask
                                + _RimColor.rgb  * rimMask
                                + _GlowColor.rgb * glowMask) * (bright * i.color);

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
