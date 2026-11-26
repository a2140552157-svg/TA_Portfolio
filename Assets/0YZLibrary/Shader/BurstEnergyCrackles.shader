Shader "Custom/URP/BurstEnergyCrackles"
{
    Properties
    {
        [Header(Chaotic Energy Timing)]
        _Progress   ("爆发驱动进度(0未起->中段暴乱->1消散)", Range(0.0, 1.0)) = 0.55
        _FlickerFPS ("日漫作画抽帧频率(Hz, 10~16最有电弧张力)", Range(4.0, 24.0)) = 13.0
        _DutyCycle  ("同时亮起比例(克制数量, 不宜过多)", Range(0.15, 1.0)) = 0.62

        [Space(10)]
        [Header(Arc Placement And Shape)]
        _MinRadius   ("杂线分布内圈半径", Range(0.3, 4.0)) = 1.15
        _MaxRadius   ("杂线分布外圈半径", Range(1.0, 8.0)) = 3.80
        _ArcLength   ("杂线基础长度", Range(0.3, 3.5)) = 1.45
        _ArcWidth    ("杂线折弯活动宽度", Range(0.1, 1.2)) = 0.42
        _LineThick   ("电弧核心线宽", Range(0.015, 0.14)) = 0.048
        _JagAmp      ("暴乱折线尖折幅度", Range(0.1, 0.85)) = 0.48
        _DepthSpread ("3D景深层次", Range(0.0, 5.0)) = 1.6

        [Space(10)]
        [Header(HDR Colors White Pink Core And Crimson Glow)]
        [HDR] _CoreColor ("电弧白粉灼热核心色", Color) = (4.2, 2.7, 3.3, 1)
        [HDR] _GlowColor ("电弧绯红/洋红能量光晕色", Color) = (2.8, 0.14, 0.44, 1)
        _GlowWidth       ("红粉辉光扩散倍率", Range(1.2, 6.0)) = 3.2
        _GlobalIntensity ("整体亮度倍率", Range(0.1, 3.0)) = 1.15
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

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstEnergyCrackles"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BurstParticleCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float4 seed       : TEXCOORD1; // 复用 BurstImplosionParticles 紧凑网格种子
            };

            struct Varyings
            {
                float4 positionHCS              : SV_POSITION;
                half2  localUV                  : TEXCOORD0; // [-1, 1] x: 沿电弧主轴, y: 垂直偏移
                nointerpolation float4 arcShape : TEXCOORD1; // x: bend, y: phase1, z: phase2, w: jagAmp
                nointerpolation half4  coreCol  : TEXCOORD2; // rgb: 预乘核心色, a: lineThick
                nointerpolation half4  glowCol  : TEXCOORD3; // rgb: 预乘光晕色, a: invGlowWidth
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _FlickerFPS;
                float _DutyCycle;

                float _MinRadius;
                float _MaxRadius;
                float _ArcLength;
                float _ArcWidth;
                float _LineThick;
                float _JagAmp;
                float _DepthSpread;

                half4 _CoreColor;
                half4 _GlowColor;
                float _GlowWidth;
                float _GlobalIntensity;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                float4 seed = i.seed;
                float  t    = saturate(_Progress);

                // 两端自然收隐，未进入包络时在哈希计算前立刻早退
                float env = smoothstep(0.0, 0.14, t) * (1.0 - smoothstep(0.84, 1.0, t));
                if (env < 0.01)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.localUV     = 0.0h;
                    o.arcShape    = 0.0;
                    o.coreCol     = 0.0h;
                    o.glowCol     = 0.0h;
                    return o;
                }

                float  stepId = floor(t * (1.4 * _FlickerFPS) + seed.x * 19.37);
                float  k      = stepId * 13.71 + seed.x * 97.3 + seed.y * 41.9;
                float4 hA     = BurstHash41(k); // x: on, y: ang, z: rad, w: tilt

                if (hA.x > _DutyCycle)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.localUV     = 0.0h;
                    o.arcShape    = 0.0;
                    o.coreCol     = 0.0h;
                    o.glowCol     = 0.0h;
                    return o;
                }

                o.localUV = (half2)(i.positionOS.xy * 2.0);
                float4 hB    = BurstHash41(k + 7.13); // x: len, y: bend, z: p1, w: p2
                float  hHero = frac(hA.z * 5.71 + hB.x * 3.19);

                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = distToCam * 0.48;

                // 角度分布（已预烘焙角度转弧度系数）：轻微偏重右半区能量聚集区，同时兼顾四周零星闪现
                float angle = (hA.y < 0.62)
                    ? (-1.30899694 + hA.y * 4.2225708)
                    : (1.39626340 + (hA.y - 0.62) * 9.1859434);

                float sA, cA;
                sincos(angle, sA, cA);

                float  rad   = lerp(_MinRadius, _MaxRadius, pow(max(hA.z, 0.0001), 0.85)) * objScale;
                float  zOff  = min(_DepthSpread * objScale * (seed.z - 0.2), maxSafeZ);
                float3 posVS = float3(cA * rad, sA * rad * 0.84, zOff);

                float tangentAng = angle + 1.5707963 + (hA.w - 0.5) * 1.46607657;
                float sT, cT;
                sincos(tangentAng, sT, cT);
                float2 dirFwd  = float2(cT, sT);
                float2 dirSide = float2(-sT, cT);

                float isHero = step(0.72, hHero);
                float lenMul = lerp(lerp(0.42, 0.95, hB.x), lerp(1.15, 1.85, hB.x), isHero);
                float arcLen = _ArcLength * objScale * lenMul;
                float arcWid = _ArcWidth  * objScale * lerp(0.75, 1.35, hB.x);

                float2 quadOff = dirFwd  * (i.positionOS.x * arcLen)
                               + dirSide * (i.positionOS.y * arcWid);

                o.positionHCS = mul(UNITY_MATRIX_P, float4(centerVS + posVS + float3(quadOff, 0.0), 1.0));

                float bend   = (hB.y - 0.5) * 0.72;
                float jagAmp = _JagAmp * lerp(0.65, 1.25, hA.w);
                o.arcShape   = float4(bend, hB.z, hB.w, jagAmp);

                half amp       = (half)(env * _GlobalIntensity * lerp(0.70, 1.35, hHero));
                half coreBoost = (half)lerp(0.55, 1.25, isHero);
                half lineW     = (half)(_LineThick * lerp(0.72, 1.25, isHero));

                o.coreCol = half4(_CoreColor.rgb * (amp * coreBoost), lineW);
                o.glowCol = half4(_GlowColor.rgb * amp, (half)rcp(max(lineW * _GlowWidth, 0.02)));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = (float2)i.localUV;
                float  x  = uv.x;

                // 1. 解析三角波脊柱与精确导数（省去重复 TriWave 采样）
                float bend   = i.arcShape.x;
                float jagAmp = i.arcShape.w;

                float f1   = frac(x * 1.35 + i.arcShape.y);
                float f2   = frac(x * 3.10 + i.arcShape.z);
                float tri1 = abs(f1 * 2.0 - 1.0) - 0.5;
                float tri2 = abs(f2 * 2.0 - 1.0) - 0.5;

                float endPinch = saturate(1.0 - x * x);
                float curveVal = bend + (tri1 * 0.75 + tri2 * 0.35) * jagAmp;
                float ySpine   = curveVal * endPinch;

                float dTri1 = (f1 >= 0.5) ? 2.025 : -2.025;
                float dTri2 = (f2 >= 0.5) ? 2.17  : -2.17;
                float slope = (dTri1 + dTri2) * jagAmp * endPinch - 2.0 * x * curveVal;

                half dist = (half)(abs(uv.y - ySpine) * rsqrt(1.0 + slope * slope * 0.35));

                // 前置早退：电弧辉光外的 ~80% 空白像素直接剔除，跳过核心抗锯齿与 rcp
                half uGlow = 1.0h - dist * i.glowCol.a;
                clip(uGlow - 0.002h);

                // 无除法 FP16 两端收尖（1 / 0.82 = 1.2195）
                half tTip     = saturate((1.0h - abs(i.localUV.x)) * 1.2195h);
                half tipTaper = tTip * tTip * (3.0h - 2.0h * tTip);

                half glowT = uGlow * uGlow * (3.0h - 2.0h * uGlow);
                half glowM = (glowT * glowT) * tipTaper;

                half coreW = i.coreCol.a * (0.15h + 0.85h * tipTaper);
                half uCore = saturate((coreW * 1.6h - dist) * rcp(max(coreW, 0.01h)));
                half coreM = uCore * uCore * (3.0h - 2.0h * uCore) * tipTaper;

                half3 finalRGB = i.coreCol.rgb * coreM + i.glowCol.rgb * glowM;
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
