Shader "Custom/URP/fog3"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(R烟丝 G云团 BA扭曲)", 2D) = "gray" {}

        [Space(10)]
        [Header(Overall Brightness)]
        _Brightness   ("整体明暗程度(0最暗 1默认 >1提亮)", Range(0.0, 3.0)) = 0.18
        _TimelineFade ("时间轴显隐淡入淡出倍率(独立预览默认1)", Range(0.0, 2.0)) = 1.0

        [Space(10)]
        [Header(Magenta Palette)]
        [HDR] _HotCoreColor   ("中心过渡粉白色", Color) = (2.15, 0.85, 1.75, 1)
        [HDR] _MagentaColor   ("主体霓虹洋红色", Color) = (1.65, 0.05, 0.68, 1)
        _OuterSmokeColor      ("外围暗酒红雾底色", Color) = (0.46, 0.015, 0.22, 1)
        [HDR] _StreakColor    ("中心吸入射线紫粉色", Color) = (1.15, 0.32, 2.20, 1)

        [Space(10)]
        [Header(Core Transition And Outer Mist)]
        _RingRadius           ("中心柔光过渡半径", Range(0.15, 0.55)) = 0.253
        _RingIntensity        ("中心柔光过渡强度", Range(0.0, 2.5)) = 0.84
        _OuterErosion         ("外围雾气疏密(越高外围越稀薄)", Range(0.0, 0.55)) = 0.359
        _OuterFogSoftness     ("外围雾化柔边(越高越虚越像雾)", Range(0.20, 1.0)) = 1.0
        _OuterFogOpacity      ("外围雾体实度(越低越轻薄通透)", Range(0.05, 1.0)) = 0.322
        _OuterMistGlow        ("外围雾气散射微光", Range(0.0, 1.5)) = 1.5
        _VeinIntensity        ("外围洋红吸入雾丝亮度", Range(0.0, 2.5)) = 2.5
        _StreakIntensity      ("内吸紫粉流线亮度", Range(0.0, 2.5)) = 1.1

        [Space(10)]
        [Header(Rotation And 360 Inward Suction)]
        _RotSpeed                 ("单向旋转速度(负顺正逆)", Range(-3.0, 3.0)) = -0.35
        _InwardSpeed              ("整体向内吸入速度", Range(0.0, 4.0)) = 0.69
        _SuctionAccel             ("向心吸入加速拉伸(越高越有被吸进感)", Range(0.8, 2.0)) = 1.32
        _SwirlTwist               ("旋涡卷曲力度", Range(-2.0, 2.0)) = -0.45
        _AsyncSuction             ("无秩序异步吸入(局部先吸)", Range(0.0, 1.5)) = 1.5
        _DistortStrength          ("烟雾翻涌扭曲力度", Range(0.0, 0.45)) = 0.133
        [IntRange] _AngularTiling ("外圈雾丝环向密度", Range(1, 8)) = 6
        [IntRange] _StreakDensity ("低频雾团流线环向密度", Range(1, 6)) = 2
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

        // 预乘透明混合：保留外围轻薄雾底在亮色天空下稳住饱和度，洋红雾丝与内吸流线叠加 HDR 辉光
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ChaoticPetalVortexLite"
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
                half4  color       : COLOR; // rgb 已在顶点预乘 alpha 与 _Brightness

                nointerpolation float4 flowRotHigh    : TEXCOORD1; // x: highFlow, y: lowFlow, z: rotTurnHigh, w: rotTurnLow
                nointerpolation float4 polarCfg       : TEXCOORD2; // x: highTiles, y: lowTiles, z: swirlTurn, w: accelK
                nointerpolation half4  asyncW12       : TEXCOORD3; // xy: 1阶异步波相位向量, zw: 2阶异步波相位向量
                nointerpolation half4  asyncW3Span    : TEXCOORD4; // xy: 3阶异步波相位向量, z: safeFlowMod, w: invOuterSpan
                nointerpolation half4  fogCorePrecomp : TEXCOORD5; // x: invFeather, y: erodeBase, z: invRingRadius, w: coreAsyncGain
            };

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _Brightness;
                float _TimelineFade;

                half4 _HotCoreColor;
                half4 _MagentaColor;
                half4 _OuterSmokeColor;
                half4 _StreakColor;

                float _RingRadius;
                float _RingIntensity;
                float _OuterErosion;
                float _OuterFogSoftness;
                float _OuterFogOpacity;
                float _OuterMistGlow;
                float _VeinIntensity;
                float _StreakIntensity;

                float _RotSpeed;
                float _InwardSpeed;
                float _SuctionAccel;
                float _SwirlTwist;
                float _AsyncSuction;
                float _DistortStrength;
                float _AngularTiling;
                float _StreakDensity;
            CBUFFER_END

            #define INV_TWO_PI 0.15915494309

            Varyings vert(Attributes i)
            {
                Varyings o;

                // 时间轴驱动显隐淡入淡出：完全淡出时顶点直接坍缩跳过全部片元，零额外片元开销
                float tlFade = max(_TimelineFade, 0.0);
                if (tlFade <= 0.0001 || _Brightness <= 0.0001)
                {
                    o.positionHCS    = float4(0.0, 0.0, -2.0, 1.0);
                    o.localPos       = 0.0;
                    o.color          = 0.0h;
                    o.flowRotHigh    = 0.0;
                    o.polarCfg       = 1.0;
                    o.asyncW12       = 0.0h;
                    o.asyncW3Span    = 0.0h;
                    o.fogCorePrecomp = 0.0h;
                    return o;
                }

                o.localPos = i.positionOS.xy * 2.0;

                // 整体明暗、时间轴淡入淡出与顶点 Alpha 合并在顶点阶段预乘，片元零额外开销
                float alphaFade = saturate(tlFade);
                o.color = half4(
                    i.color.rgb * (i.color.a * (half)(_Brightness * tlFade)),
                    i.color.a * (half)alphaFade
                );

                // 固定广告牌朝向相机（去掉分支与旋转三角函数）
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

                float t         = _Time.y;
                float highRate  = _InwardSpeed * 0.68;
                float lowRate   = _InwardSpeed * 0.92;
                float highTiles = max(1.0, round(_AngularTiling));
                float lowTiles  = max(1.0, round(_StreakDensity));
                float rotTurn   = t * _RotSpeed * INV_TWO_PI;

                // 所有滚动与旋转相位归约至 [0, 1)，杜绝长时间运行后 UV 精度漂移
                o.flowRotHigh = float4(
                    frac(t * highRate),
                    frac(t * lowRate),
                    frac(rotTurn * highTiles),
                    frac(rotTurn * 1.08 * lowTiles)
                );

                o.polarCfg = float4(
                    highTiles,
                    lowTiles,
                    _SwirlTwist * INV_TWO_PI,
                    clamp(_SuctionAccel - 1.0, -0.2, 0.92)
                );

                // 顶点预计算 3 阶异步吸入波相位（片元改用切比雪夫倍角点乘，彻底消除 sin/cos）
                float asyncSpeed  = 1.25;
                float at          = t * asyncSpeed;
                float safeFlowMod = min(0.32, highRate / (asyncSpeed * 2.2)) * saturate(_AsyncSuction);

                float s1, c1, s2, c2, s3, c3;
                sincos(at * 1.13,       s1, c1);
                sincos(at * 1.87 + 1.6, s2, c2);
                sincos(at * 2.63 - 0.8, s3, c3);

                o.asyncW12 = half4(
                    (half)(-0.48 * s1), (half)(0.48 * c1),
                    (half)( 0.32 * s2), (half)(0.32 * c2)
                );
                o.asyncW3Span = half4(
                    (half)(0.25 * c3), (half)(0.25 * s3),
                    (half)safeFlowMod,
                    (half)(1.0 / max(0.12, 0.96 - _RingRadius))
                );

                // 预计算全部倒数与偏移常量，片元零除法
                float feather = max(0.18, _OuterFogSoftness);
                o.fogCorePrecomp = half4(
                    (half)(1.0 / feather),
                    (half)(_OuterErosion - feather * 0.35),
                    (half)(1.0 / max(0.1, _RingRadius)),
                    (half)(0.22 * saturate(_AsyncSuction))
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p  = i.localPos;
                float  r2 = dot(p, p);

                // 外接圆前置剔除（r >= 0.99 处雾气已完全淡出），直接跳过 Quad 四角 ~23% 无效像素
                clip(0.9801 - r2);

                // 单次 rsqrt 同时求出半径 r 与单位方向 (cos θ, sin θ)
                float invR   = rsqrt(max(r2, 1e-8));
                float r      = r2 * invR;
                half  rH     = (half)r;
                float uTheta = atan2(p.y, p.x + 1e-6) * INV_TWO_PI;

                // 二次多项式径向加速（替代 pow）：越靠近中心流速越快、雾丝向心拉得越长
                float accelK = i.polarCfg.w;
                float rAccel = r * ((1.0 - accelK) + accelK * r);

                // 零三角函数异步吸入波（1/2/3 阶倍角点乘）
                half2 cs1 = (half2)(p * invR);
                half2 cs2 = half2(cs1.x * cs1.x - cs1.y * cs1.y, 2.0h * cs1.x * cs1.y);
                half2 cs3 = half2(cs2.x * cs1.x - cs2.y * cs1.y, cs2.y * cs1.x + cs2.x * cs1.y);

                half  asyncWave  = dot(cs1, i.asyncW12.xy) + dot(cs2, i.asyncW12.zw) + dot(cs3, i.asyncW3Span.xy);
                half  localPull  = saturate(asyncWave * 0.55h + 0.5h);
                localPull        = localPull * localPull;
                float asyncShift = (float)(asyncWave * i.asyncW3Span.z);

                // 旋涡卷曲（归一化圈数，严格无缝）
                float swirlTurn = i.polarCfg.z * saturate(1.0 - r * 0.78);

                // 1. 第 1 次采样（低频合并层，LOD 0.5）：一次采出 BA 扭曲 + G 大团柔雾 + R 宽柔向心流线
                float angLow = (uTheta + swirlTurn * 0.68) * i.polarCfg.y + i.flowRotHigh.w;
                float radLow = rAccel * 0.44 + i.flowRotHigh.y + asyncShift * 0.78;
                half4 texLow = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angLow, radLow), 0.5);
                half2 warpVec = texLow.ba * 2.0h - 1.0h;

                // 2. 第 2 次采样（高频雾丝层，LOD 0.5）：叠加轻柔 BA 扭曲，出外圈细腻 360° 向心雾丝
                float  warpScale = _DistortStrength * (0.42 + 0.58 * saturate(r));
                float2 warpOff   = (float2)warpVec * float2(warpScale * 0.50, warpScale * 0.85);
                float  angHigh   = (uTheta + swirlTurn) * i.polarCfg.x + i.flowRotHigh.z;
                float  radHigh   = rAccel * 0.68 + i.flowRotHigh.x + asyncShift;
                half2  texHigh   = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angHigh, radHigh) + warpOff, 0.5).rg;

                // 中心过渡半径随异步吸入与扭曲轻微呼吸（已移除闲置花瓣 cos）
                half ringR = (half)_RingRadius
                           + warpVec.y * ((half)_DistortStrength * 0.22h)
                           - localPull * ((half)_AsyncSuction * 0.065h);
                half dist  = rH - ringR;

                // ==========================================================
                // 区域 A：外围轻薄柔雾 + 360° 向心吸入洋红雾丝（纯 FP16 零除法）
                // ==========================================================
                half outProgress = saturate(dist * i.asyncW3Span.w);
                half outSideMask = smoothstep(-0.22h, 0.06h, dist);
                half quadSafety  = 1.0h - smoothstep(0.76h, 0.99h, rH);
                half invOut      = 1.0h - outProgress;
                half radialEnv   = invOut * invOut * (2.1h - 1.1h * invOut);

                // 单条 dp4 融合高低频云团与向心流线雾带
                half outerField  = dot(half4(texHigh.y, texHigh.x, texLow.y, texLow.x), half4(0.37h, 0.14h, 0.42h, 0.13h));
                half erodeThresh = outProgress * 0.50h + i.fogCorePrecomp.y;
                half tFog        = saturate((outerField - erodeThresh) * i.fogCorePrecomp.x);
                half outerSmoke  = tFog * tFog * (2.3h - 1.3h * tFog);
                outerSmoke      *= outSideMask * quadSafety * (0.28h + 0.72h * radialEnv);

                half outerHaze   = outerSmoke * (0.28h + 0.72h * radialEnv) * (half)_OuterMistGlow;

                half softWisp    = saturate((texHigh.x + texLow.x) * 0.95h - 0.52h);
                half tailRaw     = saturate(texLow.x * 1.75h - 0.61h);
                half suctionTail = tailRaw * tailRaw * (0.35h + 0.65h * texHigh.y);
                half outerVeins  = (softWisp * 0.45h + suctionTail * 0.75h) * outerSmoke * (0.45h + 0.70h * radialEnv);

                // ==========================================================
                // 区域 B：内吸紫粉流线（已砍掉被白核遮挡的中心暗紫空腔）
                // ==========================================================
                half streakRaw    = saturate(texLow.x * 1.15h - 0.24h);
                half streakSharp  = streakRaw * streakRaw * streakRaw;
                half streakBurst  = 0.32h + 0.93h * texHigh.x;
                half centerPinch  = smoothstep(0.03h, 0.22h, rH);
                half nearWallGain = 0.55h + 0.80h * saturate(rH * i.fogCorePrecomp.z);
                half streakSpan   = (1.0h - smoothstep(-0.08h, 0.24h, dist)) * quadSafety;
                half innerStreaks = streakSharp * streakBurst * streakSpan * centerPinch * nearWallGain;

                // ==========================================================
                // 区域 C：极简中心柔光过渡晕（三次多项式替代 exp2 独立亮环）
                // ==========================================================
                half coreDist    = max(0.0h, dist + (texHigh.x - 0.5h) * 0.09h);
                half coreT       = saturate(1.0h - coreDist * 1.724h);
                half coreBase    = coreT * coreT * coreT;

                half gritNoise   = saturate(texLow.x * 0.55h + texHigh.x * 0.45h + texHigh.y * 0.18h);
                half coreEnergy  = coreBase * (0.45h + 1.15h * gritNoise * gritNoise) * quadSafety * (1.0h + localPull * i.fogCorePrecomp.w);
                half hotCoreMask = saturate(coreBase * coreBase * gritNoise * 1.25h);
                half3 coreRGB    = lerp(_MagentaColor.rgb, _HotCoreColor.rgb, hotCoreMask) * (coreEnergy * (half)_RingIntensity);

                // ==========================================================
                // 5. 预乘合成输出（保留外围轻薄雾底压暗天空，整体明暗已零开销折叠进 i.color.rgb）
                // ==========================================================
                half  outerAlpha = saturate(outerSmoke * (half)_OuterFogOpacity);
                half3 darkRGB    = _OuterSmokeColor.rgb * outerAlpha;
                half3 glowRGB    = _MagentaColor.rgb * (outerHaze + outerVeins * (half)_VeinIntensity)
                                 + _StreakColor.rgb * (innerStreaks * (half)_StreakIntensity)
                                 + coreRGB;

                return half4((darkRGB + glowRGB) * i.color.rgb, outerAlpha * i.color.a);
            }
            ENDHLSL
        }
    }
}
