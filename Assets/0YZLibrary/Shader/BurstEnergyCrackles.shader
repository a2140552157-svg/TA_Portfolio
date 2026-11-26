Shader "Custom/URP/BurstEnergyCrackles"
{
    Properties
    {
        [Header(Chaotic Energy Timing)]
        [ToggleUI] _AutoPlay ("自动暴乱抽帧闪烁(编辑模式实时可见)", Float) = 1
        _Progress            ("爆发驱动进度(0未起->中段暴乱->1消散)", Range(0.0, 1.0)) = 0.55
        _FlickerFPS          ("日漫作画抽帧频率(Hz, 10~16最有电弧张力)", Range(4.0, 24.0)) = 13.0
        _DutyCycle           ("同时亮起比例(克制数量, 不宜过多)", Range(0.15, 1.0)) = 0.62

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

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float2 uv         : TEXCOORD0; // [0, 1]
                float4 seed       : TEXCOORD1; // 复用 BurstImplosionParticles 网格种子
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localUV     : TEXCOORD0; // [-1, 1] x: 沿电弧主轴, y: 垂直偏移
                nointerpolation float4 arcShape : TEXCOORD1; // x: bend, y: phase1, z: phase2, w: jagAmp
                nointerpolation half4  coreCol  : TEXCOORD2; // rgb: 预乘核心色, a: lineThick
                nointerpolation half4  glowCol  : TEXCOORD3; // rgb: 预乘光晕色, a: invGlowWidth
            };

            CBUFFER_START(UnityPerMaterial)
                float _AutoPlay;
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

            float Hash1(float n)
            {
                return frac(sin(n * 127.1 + 311.7) * 43758.5453123);
            }

            // 锐利三角波（用于折线尖折，告别圆滑面条感）
            float TriWave(float x)
            {
                return abs(frac(x) * 2.0 - 1.0) - 0.5;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localUV = i.uv * 2.0 - 1.0;

                float4 seed = i.seed;
                float  t    = saturate(_Progress);

                // 抽帧步进编号：每 1/_FlickerFPS 秒随机切换一次折线姿态与方位，做出日漫二拍暴乱电弧感
                float animClock = (_AutoPlay > 0.5) ? _Time.y : (_Progress * 1.4);
                float stepId    = floor(animClock * _FlickerFPS + seed.x * 19.37);
                float k         = stepId * 13.71 + seed.x * 97.3 + seed.y * 41.9;

                float hOn    = Hash1(k + 1.1);
                float hAng   = Hash1(k + 2.3);
                float hRad   = Hash1(k + 3.7);
                float hTilt  = Hash1(k + 5.1);
                float hLen   = Hash1(k + 6.9);
                float hBend  = Hash1(k + 8.3);
                float hP1    = Hash1(k + 9.7);
                float hP2    = Hash1(k + 11.3);
                float hHero  = Hash1(k + 13.1);

                // 手动进度模式下两端自然收隐，中段爆发期最活跃；同时用 _DutyCycle 克制同屏数量（不宜过多）
                float env = (_AutoPlay > 0.5)
                    ? 1.0
                    : (smoothstep(0.0, 0.14, t) * (1.0 - smoothstep(0.84, 1.0, t)));

                if (hOn > _DutyCycle || env < 0.01)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.arcShape    = 0.0;
                    o.coreCol     = 0.0h;
                    o.glowCol     = 0.0h;
                    return o;
                }

                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = distToCam * 0.48;

                // 角度分布：轻微偏重右侧/右下/右上能量聚集区（贴合图4/图5构图），同时兼顾四周零星闪现
                float angle;
                if (hAng < 0.62)
                {
                    // 右半区 [-75°, +75°]
                    angle = radians(lerp(-75.0, 75.0, hAng * 1.613));
                }
                else
                {
                    // 其余方位零星分布
                    angle = radians(lerp(80.0, 280.0, (hAng - 0.62) * 2.632));
                }

                float sA, cA;
                sincos(angle, sA, cA);

                float rad    = lerp(_MinRadius, _MaxRadius, pow(hRad, 0.85)) * objScale;
                float zFront = min(_DepthSpread * objScale * (seed.z - 0.2), maxSafeZ);
                float3 posVS = float3(cA * rad, sA * rad * 0.84, zFront);

                // 杂线朝向：大致沿旋涡切线方向 ±42° 暴乱斜切（还原图4右上大电弧与图5右下短杂线）
                float tangentAng = angle + 1.5707963 + radians((hTilt - 0.5) * 84.0);
                float sT, cT;
                sincos(tangentAng, sT, cT);
                float2 dirFwd  = float2(cT, sT);
                float2 dirSide = float2(-sT, cT);

                // 少数 1~2 根较长醒目主电弧（如图4）+ 其余短脆碎裂杂线（如图5）
                float isHero  = step(0.72, hHero);
                float lenMul  = lerp(lerp(0.42, 0.95, hLen), lerp(1.15, 1.85, hLen), isHero);
                float arcLen  = _ArcLength * objScale * lenMul;
                float arcWid  = _ArcWidth  * objScale * lerp(0.75, 1.35, hLen);

                float2 quadOff = dirFwd  * (i.positionOS.x * arcLen)
                               + dirSide * (i.positionOS.y * arcWid);

                o.positionHCS = mul(UNITY_MATRIX_P, float4(centerVS + posVS + float3(quadOff, 0.0), 1.0));

                // 折线弯曲度与双频尖折相位
                float bend   = (hBend - 0.5) * 0.72;
                float jagAmp = _JagAmp * lerp(0.65, 1.25, hTilt);
                o.arcShape   = float4(bend, hP1, hP2, jagAmp);

                // 主电弧偏灼热白粉核心，短杂线偏绯红电光，形成图4与图5的层次差
                half amp       = (half)(env * _GlobalIntensity * lerp(0.70, 1.35, hHero));
                half coreBoost = (half)lerp(0.55, 1.25, isHero);
                half lineW     = (half)(_LineThick * lerp(0.72, 1.25, isHero));

                o.coreCol = half4(_CoreColor.rgb * (amp * coreBoost) * i.color.rgb * i.color.a, lineW);
                o.glowCol = half4(_GlowColor.rgb * amp * i.color.rgb * i.color.a, (half)rcp(max(lineW * _GlowWidth, 0.02)));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.localUV; // x ∈ [-1, 1], y ∈ [-1, 1]
                float  x  = uv.x;

                // 1. 折线脊柱：主弧弯曲 + 两段锐利三角波尖折（折角清晰、绝不圆滑发软）
                float bend   = i.arcShape.x;
                float p1     = i.arcShape.y;
                float p2     = i.arcShape.z;
                float jagAmp = i.arcShape.w;

                float endPinch = saturate(1.0 - x * x); // 两端向 y=0 收束，绝不碰到面片上下边界
                float jag      = TriWave(x * 1.35 + p1) * 0.75 + TriWave(x * 3.10 + p2) * 0.35;
                float ySpine   = (bend + jag * jagAmp) * endPinch;

                // 近似切线斜率修正，保证急转折角处线宽依然均匀利落
                float eps      = 0.04;
                float x2       = x + eps;
                float end2     = saturate(1.0 - x2 * x2);
                float jag2     = TriWave(x2 * 1.35 + p1) * 0.75 + TriWave(x2 * 3.10 + p2) * 0.35;
                float slope    = ((bend + jag2 * jagAmp) * end2 - ySpine) * (1.0 / eps);
                float dist     = abs(uv.y - ySpine) * rsqrt(1.0 + slope * slope * 0.35);

                // 两端锋利收尖（针尖状电弧）
                half tipTaper = (half)smoothstep(1.0, 0.18, abs(x));
                half coreW    = i.coreCol.a * (0.15h + 0.85h * tipTaper);

                // 2. 灼热白粉核心 + 绯红洋红电弧光晕
                half uCore = saturate((coreW * 1.6h - (half)dist) * rcp(max(coreW, 0.01h)));
                half coreM = uCore * uCore * (3.0h - 2.0h * uCore) * tipTaper;

                half uGlow = saturate(1.0h - (half)dist * i.glowCol.a);
                half glowT = uGlow * uGlow * (3.0h - 2.0h * uGlow);
                half glowM = (glowT * glowT) * tipTaper;

                clip(glowM - 0.002h);

                half3 finalRGB = i.coreCol.rgb * coreM + i.glowCol.rgb * glowM;
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
