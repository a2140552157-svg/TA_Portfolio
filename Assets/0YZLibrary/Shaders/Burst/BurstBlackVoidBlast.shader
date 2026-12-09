Shader "Custom/URP/BurstBlackVoidBlast"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA流体噪点(RG羽毛流体/B电浆丝/A柔和FBM)", 2D) = "gray" {}
        [NoScaleOffset] _GasRingTexA ("环形冲击气体主图 A (较饱满)", 2D) = "black" {}
        [NoScaleOffset] _GasRingTexB ("环形冲击气体副图 B (较碎裂)", 2D) = "black" {}

        [Space(10)]
        [Header(Explosion Expansion Continuous)]
        _Progress         ("爆炸外扩消散进度(0初现->1持续外扩并消散)", Range(0.0, 1.0)) = 0.35
        _ExpandPower      ("初段爆发冲击曲率(越高初期弹出越猛)", Range(1.0, 4.5)) = 2.4
        _StartRadius      ("起始黑球半径", Range(0.15, 2.5)) = 0.55
        _EndRadius        ("初段爆发基准半径", Range(1.5, 30.0)) = 3.20
        _ContinuousExpand ("全程持续外扩惯性增量(越大后段越不刹停)", Range(0.0, 20.0)) = 3.50
        _FadeInEnd        ("初段淡入区间(0硬切瞬现)", Range(0.0, 0.2)) = 0.02
        _EndFadeOut       ("黑环与紫雾末段碎裂消散区间(0不消散)", Range(0.0, 0.7)) = 0.32

        [Space(10)]
        [Header(Black Smoke Ring Independent)]
        _StartHoleRatio  ("黑环起始内径比例(越小黑环越厚)", Range(0.15, 0.85)) = 0.42
        _EndHoleRatio    ("黑环末段内径比例", Range(0.30, 1.15)) = 0.72
        _InnerNoiseAmp   ("黑环内径噪声扰动幅度", Range(0.0, 0.50)) = 0.21
        _InnerSoftness   ("黑环内缘柔度", Range(0.03, 0.45)) = 0.35
        _OuterSoftness   ("黑环外缘羽化柔度", Range(0.06, 0.50)) = 0.30
        _OuterNoiseAmp   ("黑环外缘烟雾破形幅度", Range(0.0, 0.35)) = 0.25
        _ShellOpacity    ("黑环实度/压暗遮蔽强度", Range(0.3, 1.0)) = 0.96
        _AngularNoiseTile("黑环圆周噪声频率(自动取整)", Range(1.0, 8.0)) = 2.0
        _RadialNoiseScale("黑环径向噪声缩放", Range(0.3, 4.0)) = 1.0
        _SwirlSpeed      ("黑环旋转速度", Range(-3.0, 3.0)) = 1.5
        _GasOutwardSpeed ("黑环径向外推流速", Range(-2.0, 4.0)) = 0.78
        _NoiseSoftLod    ("黑环柔化Mip级别", Range(0.0, 3.0)) = 0.65
        _BlackShellColor ("黑环暗壳底色(纯深黑)", Color) = (0.012, 0.006, 0.020, 1)

        [Space(10)]
        [Header(Dual Ring Gas White To Yellow To Radiant Gold)]
        [Toggle] _UseSecondGasTex ("第二层使用副图 B (关=自动复用主图A旋转错峰)", Float) = 1.0
        _GasIntensity       ("冲击白气整体亮度", Range(0.0, 4.0)) = 1.45
        _GasStartScale      ("白气起始缩放(相对当前黑环)", Range(0.20, 1.20)) = 0.58
        _GasEndScale        ("白气外扩基准倍率(相对当前黑环)", Range(0.50, 3.50)) = 1.45
        _GasExpandBoost     ("白气额外持续外扩冲量(打破外圈上限)", Range(0.0, 3.0)) = 0.55
        _GasCycleSpeed      ("白气向外扩展流速倍率", Range(0.2, 4.0)) = 1.15
        _GasSpinSpeed       ("白气扩张伴随微旋速度", Range(-3.0, 3.0)) = 0.45
        _GasLayer2Weight    ("第二层错峰外冲白气权重(0关闭)", Range(0.0, 1.5)) = 0.85
        _GasLayer3Weight    ("第三层前中段补厚权重(后段自动关省采样)", Range(0.0, 1.5)) = 0.50
        _GasUVDistort       ("RG流体动态UV扭曲幅度(去纸片感)", Range(0.0, 0.25)) = 0.065
        _GasDistortScale    ("RG流体扭曲噪声缩放", Range(0.3, 4.0)) = 1.15
        _GasDistortSpeed    ("RG流体向外冲刷速度", Range(0.0, 4.0)) = 1.35
        _GasDetailMod       ("A通道柔和FBM密度起伏强度", Range(0.0, 1.0)) = 0.35
        _GasContrast        ("白气丝缕锐度曲线", Range(0.5, 2.5)) = 1.15
        _GasDissolve        ("白气末段碎裂消散区间(0不消散)", Range(0.0, 0.75)) = 0.38
        _GasColorShiftStart ("白->黄变色起始进度", Range(0.0, 0.65)) = 0.14
        _GasGoldPeakPos     ("到达璀璨金黄的进度", Range(0.30, 1.0)) = 0.66
        [HDR] _GasCoreColor        ("初段白气纯白亮芯色", Color) = (2.25, 2.18, 2.12, 1)
        [HDR] _GasEdgeColor        ("初段白气丝缕过渡色", Color) = (1.45, 0.96, 0.82, 1)
        [HDR] _GasMidYellowColor   ("中段过渡暖黄色", Color) = (2.75, 2.02, 0.62, 1)
        [HDR] _GasRadiantGoldColor ("后段璀璨金黄色(高光HDR)", Color) = (3.85, 2.38, 0.32, 1)

        [Space(10)]
        [Header(Gas Halo Glow And Ribbon Trails)]
        _GasGlowIntensity      ("白气周围璀璨辉光强度(0关闭)", Range(0.0, 3.0)) = 0.85
        _GasGlowSpread         ("辉光向外柔化扩散范围", Range(0.15, 1.20)) = 0.46
        _GasTrailStretch       ("贴图径向运动拖尾拉伸强度(0关闭省采样)", Range(0.0, 0.55)) = 0.24
        _GasLongTrailIntensity ("长飘带拖尾亮度(中间强两边弱,0关闭)", Range(0.0, 3.0)) = 1.15
        _GasLongTrailLength    ("长飘带拖尾延伸长度倍率", Range(0.20, 1.40)) = 0.82
        _GasLongTrailCount     ("长飘带圆周分布槽数(自动取整无接缝)", Range(6.0, 36.0)) = 18.0
        _GasLongTrailDensity   ("长飘带随机出现比例(部分长拖尾)", Range(0.10, 1.0)) = 0.48
        _GasTrailSway          ("长飘带柔波扭摆幅度(飘带感)", Range(0.0, 0.45)) = 0.14

        [Space(10)]
        [Header(Independent Purple Mist Decoupled)]
        _PurpleRadius      ("紫雾独立半径位置(相对黑环外缘)", Range(0.35, 1.40)) = 0.95
        _PurpleMistWidth   ("紫雾独立带宽", Range(0.05, 0.60)) = 0.18
        _PurpleAngTile     ("紫雾独立圆周频率(自动取整)", Range(1.0, 12.0)) = 3.0
        _PurpleRadScale    ("紫雾独立径向缩放", Range(0.2, 5.0)) = 1.25
        _PurpleSwirlSpeed  ("紫雾独立旋转缠绕速度", Range(-4.0, 4.0)) = -0.55
        _PurpleFlowSpeed   ("紫雾独立径向流速", Range(-3.0, 3.0)) = 0.55
        _PurpleNoiseLod    ("紫雾独立柔化Mip级别", Range(0.0, 3.0)) = 0.90
        _PurpleThreshold   ("紫雾稀疏阈值(越高紫雾越少)", Range(0.25, 0.88)) = 0.52
        _PurpleMistPower   ("紫雾丝缕锐度", Range(0.6, 4.0)) = 1.90
        _PurpleVeinBoost   ("紫雾B通道电浆细丝增亮", Range(0.0, 3.0)) = 0.65
        _PurpleIntensity   ("紫雾发光强度", Range(0.0, 4.0)) = 0.85
        [HDR] _PurpleMistColor ("黑环边缘独立缠绕紫雾色", Color) = (0.52, 0.10, 1.85, 1)

        [Space(10)]
        [Header(Screen Space Distance Compensation)]
        _ScreenSpaceLock ("视距补偿锁定屏幕占比(0纯3D->1锁定满屏)", Range(0.0, 1.0)) = 0.88
        _RefViewDistance ("视距补偿基准距离(米,起爆前初始视距)", Range(0.2, 20.0)) = 0.92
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

        // 预乘透明混合：黑环真压暗背景，白->黄->璀璨金气环、辉光、长飘带拖尾与独立紫雾干净叠亮
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstBlackVoidBlast"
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
                float4 positionHCS                  : SV_POSITION;
                float2 normP                        : TEXCOORD0;  // 以 outerR 归一化的局部坐标（1.0 = 当前黑环外缘）
                nointerpolation float4 blackAnim    : TEXCOORD1;  // x: innerRNorm, y: blackFlow, z: blackSwirl, w: shellDissolve
                nointerpolation float4 blackCfg     : TEXCOORD2;  // x: blackAngTile, y: invInnerSoft, z: invOuterSoft, w: maxVisibleR2
                nointerpolation float4 boundsCfg    : TEXCOORD3;  // x: blackMinR, y: blackMaxR, z: distortFlow, w: minVisibleR2
                nointerpolation float4 gasMat12     : TEXCOORD4;  // xy: cs1*halfInvS1, zw: cs2*halfInvS2（旋转缩放前置顶点）
                nointerpolation float4 purpleCfg    : TEXCOORD5;  // x: purpleAngTile, y: purpleSwirl, z: purpleFlow, w: invPurpleW
                nointerpolation half4  gasMat3W     : TEXCOORD6;  // xy: cs3*halfInvS3, z: w2Env, w: w3Env
                nointerpolation half4  extraCfg     : TEXCOORD7;  // x: shellOpacityScaled, y: gasIntFade, z: invPurpleSpan, w: lodB
                nointerpolation half4  gasFadeCfg   : TEXCOORD8;  // x: gasMinR, y: gasMaxR, z: gasDissolveT, w: gasLod
                nointerpolation half4  gasCoreLive  : TEXCOORD9;  // rgb: 顶点预插值的实时核心色(白->黄->璀璨金), a: ringR(主气环半径)
                nointerpolation half4  gasEdgeLive  : TEXCOORD10; // rgb: 顶点预插值的实时边缘辉光色, a: longTrailCount(整数)
                half4  color                        : COLOR;      // rgb: 预乘顶点色*紫雾强度*淡入淡出, a: 黑/紫总淡入淡出*顶点Alpha
            };

            TEXTURE2D(_NoiseTex);
            TEXTURE2D(_GasRingTexA);
            TEXTURE2D(_GasRingTexB);
            SAMPLER(sampler_VoidBlast_Trilinear_Repeat);
            SAMPLER(sampler_VoidBlast_Trilinear_Clamp);

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _ExpandPower;
                float _StartRadius;
                float _EndRadius;
                float _ContinuousExpand;
                float _FadeInEnd;
                float _EndFadeOut;

                float _StartHoleRatio;
                float _EndHoleRatio;
                float _InnerNoiseAmp;
                float _InnerSoftness;
                float _OuterSoftness;
                float _OuterNoiseAmp;
                float _ShellOpacity;
                float _AngularNoiseTile;
                float _RadialNoiseScale;
                float _SwirlSpeed;
                float _GasOutwardSpeed;
                float _NoiseSoftLod;
                half4 _BlackShellColor;

                float _UseSecondGasTex;
                float _GasIntensity;
                float _GasStartScale;
                float _GasEndScale;
                float _GasExpandBoost;
                float _GasCycleSpeed;
                float _GasSpinSpeed;
                float _GasLayer2Weight;
                float _GasLayer3Weight;
                float _GasUVDistort;
                float _GasDistortScale;
                float _GasDistortSpeed;
                float _GasDetailMod;
                float _GasContrast;
                float _GasDissolve;
                float _GasColorShiftStart;
                float _GasGoldPeakPos;
                half4 _GasCoreColor;
                half4 _GasEdgeColor;
                half4 _GasMidYellowColor;
                half4 _GasRadiantGoldColor;

                float _GasGlowIntensity;
                float _GasGlowSpread;
                float _GasTrailStretch;
                float _GasLongTrailIntensity;
                float _GasLongTrailLength;
                float _GasLongTrailCount;
                float _GasLongTrailDensity;
                float _GasTrailSway;

                float _PurpleRadius;
                float _PurpleMistWidth;
                float _PurpleAngTile;
                float _PurpleRadScale;
                float _PurpleSwirlSpeed;
                float _PurpleFlowSpeed;
                float _PurpleNoiseLod;
                float _PurpleThreshold;
                float _PurpleMistPower;
                float _PurpleVeinBoost;
                float _PurpleIntensity;
                half4 _PurpleMistColor;

                float _ScreenSpaceLock;
                float _RefViewDistance;
            CBUFFER_END

            // 纯 ALU 1D->4D 哈希（零 SFU，用于长飘带拖尾的不均匀长短与角度分布）
            float4 GasHash41(float x)
            {
                float4 p4 = frac(x * float4(0.1031, 0.1030, 0.0973, 0.1099));
                p4 += dot(p4, p4.wzxy + 33.33);
                return frac((p4.xxyz + p4.yzzw) * p4.zywx);
            }

            // 预合并旋转与缩放矩阵 m = (cos, sin) * (0.5 / scale)：
            // 用单次 dot(cUV,cUV) 同时跳过贴图四角空白与中心纯黑洞，并按扩张阶段自适应采样 mip 降低大屏带宽
            half SampleRingTex(float2 p, float2 m, float2 uvDistort, half gasLod, bool useB)
            {
                float2 cUV = float2(p.x * m.x - p.y * m.y, p.x * m.y + p.y * m.x) + uvDistort;
                float  cR2 = dot(cUV, cUV);
                if (cR2 > 0.248 || cR2 < 0.014) return 0.0h;

                float2 ringUV = cUV + 0.5;
                return useB
                    ? SAMPLE_TEXTURE2D_LOD(_GasRingTexB, sampler_VoidBlast_Trilinear_Clamp, ringUV, gasLod).r
                    : SAMPLE_TEXTURE2D_LOD(_GasRingTexA, sampler_VoidBlast_Trilinear_Clamp, ringUV, gasLod).r;
            }

            // 零额外贴图的径向长飘带拖尾：部分角度拖尾拉得非常长，沿半径轻微柔波扭摆，横截面中间强两边弱
            half2 EvaluateLongRibbonTrails(
                float angle01,
                float r,
                float ringR,
                float flow,
                float trailCount,
                half  fbmA)
            {
                float aScaled = angle01 * trailCount;
                float secId   = floor(aScaled);
                float localU  = aScaled - secId;
                secId = (secId >= trailCount) ? (secId - trailCount) : secId;

                float4 h = GasHash41(secId + 17.31);
                if (h.x > _GasLongTrailDensity) return 0.0h;

                // 非均匀长短分布（h.y^2 偏态分布：多数为中短尾，少数爆发拉出极长丝绸拖尾）
                // 绝大多数拖尾在冲击波前沿齐平收住、只朝圆心向内拖曳；仅约 28% 更细的能量飘带刺穿前沿外延
                float longBias    = lerp(0.35, 1.40, h.y * h.y);
                bool  pierceFront = (h.w > 0.72);
                float inEnd       = max(0.05, ringR * (1.0 - _GasLongTrailLength * longBias * 0.86));
                float outEnd      = pierceFront
                    ? ringR * (1.0 + _GasLongTrailLength * longBias * 0.44)
                    : ringR * 1.12;
                if (r <= inEnd || r >= outEnd) return 0.0h;

                // 丝带感柔波扭摆（随半径舒缓弯折）+ 刺穿前沿的飘带更细锐 + 动态安全边距防扇区硬切
                float baseW   = lerp(0.11, 0.24, frac(h.z * 7.13 + h.y * 3.71)) * (pierceFront ? 0.74 : 1.0);
                float halfW   = min(baseW * rsqrt(max(r, 0.28)), 0.36);
                float maxSway = min(_GasTrailSway, max(0.46 - halfW, 0.0));
                float margin  = min(halfW + maxSway + 0.02, 0.48);
                float centerU = lerp(margin, 1.0 - margin, h.z);
                float sway    = sin(r * 4.6 - flow * 1.35 + h.w * 6.2831853) * maxSway;

                float absU = abs((localU - centerU + sway) * rcp(halfW));
                if (absU >= 1.0) return 0.0h;

                // 径向两端柔和收隐：在气环本体处最饱满，向内长拖尾与向外冲出尾平滑淡散
                half vIn  = saturate((half)((r - inEnd) * rcp(max(ringR - inEnd, 0.05))));
                half vOut = saturate((half)((outEnd - r) * rcp(max(outEnd - ringR, 0.05))));
                half radE = (vIn * vIn * (3.0h - 2.0h * vIn)) * (vOut * vOut * (3.0h - 2.0h * vOut));

                // 中间强、两边弱（softWing 为飘带柔翼，spine 为中心亮脊）
                half uSoft = saturate(1.0h - (half)absU);
                half uBell = uSoft * uSoft * (3.0h - 2.0h * uSoft);
                half spine = uBell * uBell * uBell;
                half modA  = (0.68h + 0.64h * fbmA) * (half)lerp(0.65, 1.35, h.w);

                // x: 柔翼整体透明度, y: 中心亮脊占比（用于把中间推向炽亮金白、两边推向柔和金橙）
                return half2((uBell * 0.48h + spine * 0.82h) * radE * modA, spine * radE);
            }

            Varyings vert(Attributes i)
            {
                Varyings o;

                // 1. 时间轴驱动淡入/碎裂消散：所有层均消散完毕时顶点直接坍缩跳过全部片元（零填充率开销）
                float t       = saturate(_Progress);
                float fadeIn  = (_FadeInEnd  > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                float fadeOut = (_EndFadeOut > 0.001) ? (1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t)) : 1.0;
                float fade    = fadeIn * fadeOut;

                float gasDissolveT = (_GasDissolve > 0.001) ? smoothstep(max(0.0, 1.0 - _GasDissolve), 1.0, t) : 0.0;
                float gasFadeOut   = 1.0 - gasDissolveT * gasDissolveT * (3.0 - 2.0 * gasDissolveT);
                float gasFade      = fadeIn * gasFadeOut;

                float vAlpha      = (float)i.color.a;
                bool blackActive  = (fade * _ShellOpacity * vAlpha > 0.001);
                bool purpleActive = (fade * _PurpleIntensity * vAlpha > 0.001);
                bool gasActive    = (gasFade * _GasIntensity * vAlpha > 0.001);

                if (!blackActive && !purpleActive && !gasActive)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.normP       = 0.0;
                    o.blackAnim   = 0.0;
                    o.blackCfg    = 0.0;
                    o.boundsCfg   = 0.0;
                    o.gasMat12    = 0.0;
                    o.purpleCfg   = 1.0;
                    o.gasMat3W    = 0.0h;
                    o.extraCfg    = 0.0h;
                    o.gasFadeCfg  = 0.0h;
                    o.gasCoreLive = 0.0h;
                    o.gasEdgeLive = 0.0h;
                    o.color       = 0.0h;
                    return o;
                }

                // 2. 无刹停持续外扩：初段爆发曲率 + 全程线性外扩惯性，黑雾与白气永不卡死在固定上限
                float burstEase = 1.0 - pow(max(1.0 - t, 0.0001), _ExpandPower);
                float outerR    = lerp(_StartRadius, _EndRadius, burstEase) + _ContinuousExpand * t;

                // 黑环随消散期同步外扩掏空，既显得自然散开又实时放大中心空洞裁剪区
                float shellDissolve = (_EndFadeOut > 0.001) ? smoothstep(max(0.0, 1.0 - _EndFadeOut * 1.45), 1.0, t) : 0.0;
                float holeEase      = pow(max(t, 0.0001), 0.78);
                float innerRNorm    = lerp(_StartHoleRatio, _EndHoleRatio, holeEase) + shellDissolve * 0.24;

                // 3. 三层环形气体单调持续外扩（后段自动关闭第 3 层省大屏采样）
                float gGrow  = lerp(t, pow(max(t, 0.0001), 0.80), 0.42) * _GasCycleSpeed;
                float gDelta = max(_GasEndScale - _GasStartScale, 0.15) + _GasExpandBoost;

                float s1 = max(_GasStartScale        + gDelta * gGrow,        0.05);
                float s2 = max(_GasStartScale * 0.84 + gDelta * gGrow * 1.16, 0.05);
                float s3 = max(_GasStartScale * 0.68 + gDelta * gGrow * 0.92, 0.05);

                half w2Env = (half)(_GasLayer2Weight * smoothstep(0.0, 0.14, t) * (1.0 - smoothstep(0.82, 1.0, t)));
                half w3Env = (half)(_GasLayer3Weight * smoothstep(0.0, 0.10, t) * (1.0 - smoothstep(0.48, 0.82, t)));

                float invS1 = 0.5 * rcp(s1);
                float invS2 = 0.5 * rcp(s2);
                float invS3 = 0.5 * rcp(s3);

                float s1Sin, s1Cos, s2Sin, s2Cos, s3Sin, s3Cos;
                sincos(t * _GasSpinSpeed,                    s1Sin, s1Cos);
                sincos(2.3999632 - t * _GasSpinSpeed * 0.85, s2Sin, s2Cos);
                sincos(4.3109632 + t * _GasSpinSpeed * 0.65, s3Sin, s3Cos);

                // 4. 气体三段颜色演进前置到顶点：初段纯白 -> 中段暖黄 -> 后段璀璨金黄（片元零颜色演进开销）
                float cStart = min(_GasColorShiftStart, _GasGoldPeakPos - 0.05);
                float cMid   = lerp(cStart, _GasGoldPeakPos, 0.48);
                half  wToY   = (half)smoothstep(cStart, max(cMid, cStart + 0.01), t);
                half  yToG   = (half)smoothstep(cMid,   max(_GasGoldPeakPos, cMid + 0.01), t);

                half3 liveCore = lerp(_GasCoreColor.rgb, _GasMidYellowColor.rgb, wToY);
                liveCore       = lerp(liveCore, _GasRadiantGoldColor.rgb, yToG);

                half3 midEdgeCol  = _GasMidYellowColor.rgb * half3(0.96h, 0.72h, 0.36h);
                half3 goldEdgeCol = _GasRadiantGoldColor.rgb * half3(1.06h, 0.60h, 0.20h);
                half3 liveEdge    = lerp(_GasEdgeColor.rgb, midEdgeCol, wToY);
                liveEdge          = lerp(liveEdge, goldEdgeCol, yToG);

                // 5. 精确计算各层动态内外有效半径（完整包住辉光与长拖尾，仍强力剔除空洞与四角）
                float blackMinR  = max(0.0, innerRNorm - _InnerNoiseAmp - 0.5 * _InnerSoftness);
                float blackMaxR  = 1.0 + 1.15 * _OuterNoiseAmp + 0.5 * _OuterSoftness;
                float purpleMinR = max(0.0, _PurpleRadius - _PurpleMistWidth);
                float purpleMaxR = _PurpleRadius + _PurpleMistWidth;

                float minGasScale = s1;
                float maxGasScale = s1;
                if (w2Env > 0.001h) { minGasScale = min(minGasScale, s2); maxGasScale = max(maxGasScale, s2); }
                if (w3Env > 0.001h) { minGasScale = min(minGasScale, s3); maxGasScale = max(maxGasScale, s3); }

                float ringR   = s1 * 0.72;
                float gasMinR = max(0.0, (0.118 - 0.72 * _GasUVDistort) * 2.0 * minGasScale);
                float gasMaxR = maxGasScale * (1.0 + _GasUVDistort * 1.45);

                if (_GasTrailStretch > 0.001)
                {
                    gasMinR *= rcp(1.0 + _GasTrailStretch * 1.15);
                }
                if (_GasGlowIntensity > 0.001)
                {
                    float glowMargin = max(ringR * _GasGlowSpread * 1.45, 0.14);
                    gasMinR = max(0.0, min(gasMinR, ringR - glowMargin));
                    gasMaxR = max(gasMaxR, max(s1 * 1.12, ringR + glowMargin));
                }
                if (_GasLongTrailIntensity > 0.001)
                {
                    float trailInMin  = max(0.05, ringR * (1.0 - _GasLongTrailLength * 1.40 * 0.86));
                    float trailOutMax = ringR * (1.0 + _GasLongTrailLength * 1.40 * 0.44);
                    gasMinR = min(gasMinR, trailInMin);
                    gasMaxR = max(gasMaxR, trailOutMax);
                }

                float minVisibleR = 1e4;
                float maxVisibleR = 0.05;
                if (blackActive)  { minVisibleR = min(minVisibleR, blackMinR);  maxVisibleR = max(maxVisibleR, blackMaxR); }
                if (purpleActive) { minVisibleR = min(minVisibleR, purpleMinR); maxVisibleR = max(maxVisibleR, purpleMaxR); }
                if (gasActive)    { minVisibleR = min(minVisibleR, gasMinR);    maxVisibleR = max(maxVisibleR, gasMaxR); }
                if (minVisibleR > maxVisibleR) minVisibleR = 0.0;

                float blackAngTile   = max(round(_AngularNoiseTile), 1.0);
                float purpleAngTile  = max(round(_PurpleAngTile), 1.0);
                float longTrailCount = max(round(_GasLongTrailCount), 4.0);

                o.blackAnim   = float4(innerRNorm, t * _GasOutwardSpeed, t * _SwirlSpeed, shellDissolve);
                o.blackCfg    = float4(blackAngTile, rcp(max(_InnerSoftness, 0.01)), rcp(max(_OuterSoftness, 0.01)), maxVisibleR * maxVisibleR);
                o.boundsCfg   = float4(blackMinR, blackMaxR, t * _GasDistortSpeed, minVisibleR * minVisibleR);
                o.purpleCfg   = float4(purpleAngTile, t * _PurpleSwirlSpeed, t * _PurpleFlowSpeed, rcp(max(_PurpleMistWidth, 0.03)));
                o.gasMat12    = float4(s1Cos * invS1, s1Sin * invS1, s2Cos * invS2, s2Sin * invS2);
                o.gasMat3W    = half4((half)(s3Cos * invS3), (half)(s3Sin * invS3), w2Env, w3Env);

                half masterFade    = (half)(fade * i.color.a);
                half invPurpleSpan = (half)rcp(max(1.0 - _PurpleThreshold, 0.08));
                o.extraCfg = half4(
                    (half)(_ShellOpacity * fade * i.color.a),
                    (half)(_GasIntensity * gasFade * i.color.a),
                    invPurpleSpan,
                    (half)max(0.0, _NoiseSoftLod - 0.25)
                );
                half gasLod   = (half)(gasDissolveT * 0.95 + saturate((outerR - 3.0) * 0.08) * 0.55);
                o.gasFadeCfg  = half4((half)gasMinR, (half)gasMaxR, (half)gasDissolveT, gasLod);
                o.gasCoreLive = half4(liveCore, (half)ringR);
                o.gasEdgeLive = half4(liveEdge, (half)longTrailCount);
                o.color       = half4(i.color.rgb * (masterFade * (half)_PurpleIntensity), masterFade);

                // 6. 顶点紧贴活跃最大半径扩边 + 相机广告牌
                float maxReach = maxVisibleR + 0.02;
                float quadRad  = outerR * maxReach;
                o.normP        = i.positionOS.xy * (2.0 * maxReach);

                float3   paddedOS   = float3(i.positionOS.xy * quadRad, i.positionOS.z);
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3   objScale   = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                // 视距自适应补偿：相机被猛炸飞时维持满屏压迫构图，同时保留真实 3D 深度与排序（零额外片元开销）
                float  viewDist = max(-centerVS.z, 0.1);
                float  distComp = lerp(1.0, viewDist * rcp(max(_RefViewDistance, 0.1)), saturate(_ScreenSpaceLock));
                float3 scaledOS = paddedOS * (objScale * distComp);
                float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 极致前置裁剪：仅 1 次 dot + 1 次 clip，直接丢弃大中心空洞与外圈四角
                float2 p  = i.normP;
                float  r2 = dot(p, p);
                clip(min(i.blackCfg.w - r2, r2 - i.boundsCfg.w));

                float  invR = rsqrt(max(r2, 1e-6));
                float  r    = r2 * invR;
                float2 dir  = p * invR;

                bool needBlack = (i.extraCfg.x > 0.001h) && (r > i.boundsCfg.x) && (r < i.boundsCfg.y);
                half uPurpleBand = (i.color.a > 0.001h && _PurpleIntensity > 0.001)
                    ? saturate(1.0h - abs((half)(r - _PurpleRadius)) * (half)i.purpleCfg.w)
                    : 0.0h;
                bool needPurple    = (uPurpleBand > 0.001h);
                bool needGas       = (i.extraCfg.y > 0.001h) && (r > (float)i.gasFadeCfg.x) && (r < (float)i.gasFadeCfg.y);
                bool needLongTrail = needGas && (_GasLongTrailIntensity > 0.001);

                // 仅在需要极角的区域计算 atan2
                float angle01 = (needBlack || needPurple || needLongTrail)
                    ? (atan2(dir.y, dir.x) * 0.15915494 + 0.5)
                    : 0.0;

                // =========================================================================
                // 2. 黑环暗壳层（持续外扩 + 末段 FBM 碎裂消散，带宽外零采样）
                // =========================================================================
                half blackAlpha = 0.0h;
                [branch]
                if (needBlack)
                {
                    float blackAngTile = i.blackCfg.x;
                    float blackFlow    = i.blackAnim.y;
                    float blackSwirl   = i.blackAnim.z;

                    float2 uvA = float2(angle01 * blackAngTile + blackSwirl, r * _RadialNoiseScale - blackFlow);
                    half4  nA  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_VoidBlast_Trilinear_Repeat, uvA, (half)_NoiseSoftLod);

                    float2 warpOff = (float2(nA.r, nA.g) - 0.5) * 0.22;
                    float2 uvB     = float2(
                        angle01 * (blackAngTile * 2.0) - blackSwirl * 0.65 + warpOff.x,
                        r * (_RadialNoiseScale * 1.75) - blackFlow * 1.55 + warpOff.y
                    );
                    half4 nB = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_VoidBlast_Trilinear_Repeat, uvB, i.extraCfg.w);

                    float innerDisp = clamp(((float)nA.r * 0.55 + (float)nB.g * 0.45 - 0.5) * 2.4, -1.0, 1.0);
                    float innerEdge = i.blackAnim.x + innerDisp * _InnerNoiseAmp;
                    float outerDisp = ((float)nA.g * 0.58 + (float)nB.a * 0.42 - 0.5) * 2.2;
                    float outerEdge = 1.0 + outerDisp * _OuterNoiseAmp;

                    half uIn       = (half)saturate((r - innerEdge) * i.blackCfg.y + 0.5);
                    half innerCut  = uIn * uIn * (3.0h - 2.0h * uIn);
                    half uOut      = (half)saturate((outerEdge - r) * i.blackCfg.z + 0.5);
                    half outerMask = uOut * uOut * (3.0h - 2.0h * uOut);

                    half dissolveT     = (half)i.blackAnim.w;
                    half dissolveNoise = saturate((nA.a * 0.60h + nB.r * 0.40h - dissolveT * 0.90h) * 2.4h);
                    half shellBreak    = lerp(1.0h, dissolveNoise, dissolveT);

                    blackAlpha = saturate(innerCut * outerMask * shellBreak * i.extraCfg.x);
                }

                // =========================================================================
                // 3. 白->黄->璀璨金气环 + 周围辉光 + 贴图拖尾 + 不均匀长飘带拖尾（带宽外整块跳过）
                // =========================================================================
                half3 gasRGB = 0.0h;
                [branch]
                if (needGas)
                {
                    float2 uvDistort = 0.0;
                    half   detailMod = 1.0h;
                    half   fbmA      = 0.5h;
                    if (_GasUVDistort > 0.0001 || _GasDetailMod > 0.001)
                    {
                        float2 flowUV = p * _GasDistortScale + 0.5 - dir * i.boundsCfg.z;
                        half4  nFlow  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_VoidBlast_Trilinear_Repeat, flowUV, 0.70h);
                        uvDistort     = (float2(nFlow.r, nFlow.g) - 0.5) * _GasUVDistort;
                        fbmA          = nFlow.a;
                        detailMod     = lerp(1.0h, 0.62h + 0.76h * fbmA, (half)_GasDetailMod);
                    }

                    half  gasLod       = i.gasFadeCfg.w;
                    half  gasDissolveT = i.gasFadeCfg.z;
                    half3 liveCoreCol  = i.gasCoreLive.rgb;
                    half3 liveEdgeCol  = i.gasEdgeLive.rgb;
                    float ringR        = (float)i.gasCoreLive.a;

                    // 3.1 主/副/补厚三层环形气体
                    half gSum = SampleRingTex(p, i.gasMat12.xy, uvDistort, gasLod, false);
                    if (i.gasMat3W.z > 0.001h)
                    {
                        gSum += SampleRingTex(p, i.gasMat12.zw, uvDistort * 1.15, gasLod, _UseSecondGasTex > 0.5) * i.gasMat3W.z;
                    }
                    if (i.gasMat3W.w > 0.001h)
                    {
                        gSum += SampleRingTex(p, (float2)i.gasMat3W.xy, uvDistort * 0.9, gasLod, false) * i.gasMat3W.w;
                    }

                    // 3.2 贴图径向运动拖尾（沿径向向后拉出贴合气环轮廓的残影尾焰）
                    if (_GasTrailStretch > 0.001)
                    {
                        float2 pWake1 = p * (1.0 + _GasTrailStretch * 0.55);
                        float2 pWake2 = p * (1.0 + _GasTrailStretch * 1.15);
                        half   wake   = SampleRingTex(pWake1, i.gasMat12.xy, uvDistort * 0.85, gasLod + 0.8h, false) * 0.50h
                                      + SampleRingTex(pWake2, i.gasMat12.xy, uvDistort * 0.65, gasLod + 1.5h, false) * 0.28h;
                        gSum += wake;
                    }

                    // 复用 A 通道柔和 FBM 做边缘丝缕碎裂侵蚀消散（零额外纹理采样）
                    half gRaw = gSum * detailMod;
                    if (gasDissolveT > 0.001h)
                    {
                        gRaw = max(gRaw - gasDissolveT * (0.28h + 0.62h * (1.0h - fbmA)), 0.0h);
                    }

                    half3 whiteGoldCore = liveCoreCol * 0.50h + half3(2.45h, 2.25h, 1.72h);

                    if (gRaw > 0.002h)
                    {
                        half  gShaped = pow(gRaw, (half)_GasContrast);
                        // 同一时刻按局部密度三阶黑体着色：低密度偏橙金 -> 中密度璀璨金 -> 最高密度核心提亮至白金色
                        half  uCol    = saturate((saturate(gShaped) - 0.20h) * 1.60h);
                        half3 gasCol  = lerp(liveEdgeCol, liveCoreCol, uCol * uCol * (3.0h - 2.0h * uCol));
                        half  hotKnot = saturate((gShaped - 0.62h) * 1.35h);
                        gasCol        = lerp(gasCol, whiteGoldCore, hotKnot * hotKnot);
                        gasRGB        = gasCol * gShaped;
                    }

                    // 3.3 周围璀璨辉光（L1 常驻高 Mip 轮廓柔晕 + 紧支集平滑径向环晕，边界严格归零绝无圆环硬边）
                    if (_GasGlowIntensity > 0.001)
                    {
                        half  mipHalo = SampleRingTex(p, i.gasMat12.xy * 0.92, uvDistort * 0.55, gasLod + 2.8h, false);
                        half  uGlow   = saturate(1.0h - (half)(abs(r - ringR) * rcp(max(ringR * _GasGlowSpread * 1.40, 0.12))));
                        half  gSmooth = uGlow * uGlow * (3.0h - 2.0h * uGlow);
                        half  aura    = (gSmooth * gSmooth) * (0.52h + 0.48h * fbmA);
                        half  glowW   = (mipHalo * 0.72h + aura * 0.42h) * (half)_GasGlowIntensity * (1.0h - gasDissolveT * 0.85h);
                        gasRGB       += lerp(liveEdgeCol, liveCoreCol, 0.42h) * glowW;
                    }

                    // 3.4 部分超长飘带拖尾（纯 ALU 零贴图，中间亮脊强、两边柔翼弱）
                    if (needLongTrail)
                    {
                        half2 trailM = EvaluateLongRibbonTrails(
                            angle01, r, ringR, i.boundsCfg.z, (float)i.gasEdgeLive.a, fbmA
                        );
                        if (trailM.x > 0.002h)
                        {
                            half  tFade    = 1.0h - gasDissolveT * 0.90h;
                            half3 trailCol = lerp(liveEdgeCol, liveCoreCol, saturate(trailM.y * 1.25h + 0.18h));
                            half  spineHot = saturate((trailM.y - 0.45h) * 1.8h);
                            trailCol       = lerp(trailCol, whiteGoldCore, spineHot * spineHot);
                            gasRGB        += trailCol * (trailM.x * (half)_GasLongTrailIntensity * tFade);
                        }
                    }

                    gasRGB *= i.extraCfg.y;
                }

                // =========================================================================
                // 4. 完全解耦的独立紫雾层（随黑环同步持续外扩消散，带宽外零采样）
                // =========================================================================
                half3 purpleRGB = 0.0h;
                [branch]
                if (needPurple)
                {
                    half purpleBand = uPurpleBand * uPurpleBand * (3.0h - 2.0h * uPurpleBand);

                    float2 pUV = float2(
                        angle01 * i.purpleCfg.x + i.purpleCfg.y,
                        r * _PurpleRadScale - i.purpleCfg.z
                    );
                    half4 nPurple   = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_VoidBlast_Trilinear_Repeat, pUV, (half)_PurpleNoiseLod);
                    half  wispCloud = nPurple.a * 0.55h + nPurple.r * 0.45h;

                    half sparseWisp = saturate((wispCloud - (half)_PurpleThreshold) * i.extraCfg.z);
                    sparseWisp      = pow(max(sparseWisp, 0.0001h), (half)_PurpleMistPower) * step(0.001h, sparseWisp);

                    half vein = nPurple.b * (half)_PurpleVeinBoost * (0.35h + 0.65h * sparseWisp);
                    purpleRGB = _PurpleMistColor.rgb * (purpleBand * (sparseWisp + vein)) * i.color.rgb;
                }

                // 5. 预乘透明输出
                half3 finalRGB = _BlackShellColor.rgb * blackAlpha + gasRGB + purpleRGB;
                return half4(finalRGB, blackAlpha);
            }
            ENDHLSL
        }
    }
}
