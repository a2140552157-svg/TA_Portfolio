Shader "Custom/URP/ChaoticPetalVortex"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(R烟丝 G云团 BA扭曲)", 2D) = "gray" {}

        [Space(10)]
        [Header(Billboard)]
        [Toggle] _EnableBillboard ("开启广告牌", Float) = 1
        _BillboardRoll           ("广告牌平面旋转", Range(-180, 180)) = 0

        [Space(10)]
        [Header(Overall Brightness)]
        _Brightness ("整体明暗程度(0最暗 1默认 >1提亮)", Range(0.0, 3.0)) = 1.0

        [Space(10)]
        [Header(Magenta Palette)]
        [HDR] _HotCoreColor   ("亮环内核粉白色", Color) = (2.15, 0.85, 1.75, 1)
        [HDR] _MagentaColor   ("主体霓虹洋红色", Color) = (1.65, 0.05, 0.68, 1)
        _OuterSmokeColor      ("外围暗酒红雾色", Color) = (0.46, 0.015, 0.22, 1)
        _WellColor            ("中心空腔深紫色", Color) = (0.14, 0.025, 0.28, 1)
        [HDR] _StreakColor    ("中心吸入射线紫粉色", Color) = (1.15, 0.32, 2.20, 1)

        [Space(10)]
        [Header(Ring And Outer Mist)]
        _RingRadius           ("亮环半径", Range(0.20, 0.60)) = 0.41
        _RingThickness        ("亮环粗细", Range(0.02, 0.16)) = 0.068
        _RingIntensity        ("亮环总亮度", Range(0.3, 2.5)) = 1.15
        [IntRange] _Petals    ("花瓣轮廓数量", Range(3, 10)) = 5
        _PetalAmp             ("花瓣起伏(0为纯破碎环,调高显花形)", Range(0.0, 0.30)) = 0.08
        _OuterErosion         ("外围雾气疏密(越高外围越稀薄)", Range(0.0, 0.55)) = 0.20
        _OuterFogSoftness     ("外围雾化柔边(越高越虚越像雾)", Range(0.20, 1.0)) = 0.65
        _OuterFogOpacity      ("外围雾体实度(越低越轻薄通透)", Range(0.05, 1.0)) = 0.36
        _OuterMistGlow        ("外围雾气散射微光", Range(0.0, 1.5)) = 0.38
        _VeinIntensity        ("外围洋红吸入雾丝亮度", Range(0.0, 2.5)) = 1.10

        [Space(10)]
        [Header(Center Suction Well)]
        _WellDarkness         ("中心空腔暗紫遮挡", Range(0.0, 1.0)) = 0.68
        _StreakIntensity      ("中心吸入细丝亮度", Range(0.0, 2.5)) = 1.10
        [IntRange] _StreakDensity ("吸入细丝密度", Range(2, 10)) = 6

        [Space(10)]
        [Header(Rotation And 360 Inward Suction)]
        _RotSpeed             ("单向旋转速度(负顺正逆)", Range(-3.0, 3.0)) = -0.35
        _InwardSpeed          ("整体向内吸入速度", Range(0.0, 4.0)) = 1.15
        _SuctionAccel         ("向心吸入加速拉伸(越高越有被吸进感)", Range(0.8, 2.0)) = 1.32
        _OuterSuctionStretch  ("外围雾气径向拉伸比例", Range(0.0, 1.0)) = 0.60
        _SwirlTwist           ("旋涡卷曲力度", Range(-2.0, 2.0)) = -0.45
        _AsyncSuction         ("无秩序异步吸入(局部先吸)", Range(0.0, 1.5)) = 0.75
        _NoiseScale           ("扭曲噪点缩放", Range(0.4, 3.0)) = 1.15
        _DistortStrength      ("烟雾翻涌扭曲力度", Range(0.0, 0.45)) = 0.20
        [IntRange] _AngularTiling ("外烟环向密度", Range(1, 6)) = 3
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

        // 预乘透明混合：中心空腔与外围轻薄雾气压暗背景，洋红亮环与向心雾丝叠加 HDR 辉光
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
                half4  color       : COLOR; // rgb 已预乘 alpha 与 _Brightness

                nointerpolation float4 flowData    : TEXCOORD1; // x: outerFlow, y: streakFlow, z: warpFlow, w: petalRot
                nointerpolation float4 rotTurnData : TEXCOORD2; // x: rotTurnOuter, y: rotTurnStreak, z: rotTurnWarp, w: swirlTurn
                nointerpolation float4 tileData    : TEXCOORD3; // x: outerTiles, y: streakTiles, z: warpTiles, w: warpRadScale
                nointerpolation half4  asyncW12    : TEXCOORD4; // xy: 1阶异步波相位向量, zw: 2阶异步波相位向量
                nointerpolation half4  asyncW3Mod  : TEXCOORD5; // xy: 3阶异步波相位向量, z: safeFlowMod, w: accelK
                nointerpolation half4  fogPrecomp  : TEXCOORD6; // x: invOuterSpan, y: invFeather, z: erodeBase, w: ringOpacityScale
                nointerpolation half4  ringPrecomp : TEXCOORD7; // x: negInvRingThick, y: invRingRadius, z: petalCount, w: ringAsyncGain
            };

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _EnableBillboard;
                float _BillboardRoll;

                float _Brightness;

                half4 _HotCoreColor;
                half4 _MagentaColor;
                half4 _OuterSmokeColor;
                half4 _WellColor;
                half4 _StreakColor;

                float _RingRadius;
                float _RingThickness;
                float _RingIntensity;
                float _Petals;
                float _PetalAmp;
                float _OuterErosion;
                float _OuterFogSoftness;
                float _OuterFogOpacity;
                float _OuterMistGlow;
                float _VeinIntensity;

                float _WellDarkness;
                float _StreakIntensity;
                float _StreakDensity;

                float _RotSpeed;
                float _InwardSpeed;
                float _SuctionAccel;
                float _OuterSuctionStretch;
                float _SwirlTwist;
                float _AsyncSuction;
                float _NoiseScale;
                float _DistortStrength;
                float _AngularTiling;
            CBUFFER_END

            #define INV_TWO_PI 0.15915494309
            #define VORTEX_TWO_PI 6.28318530718

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localPos = i.positionOS.xy * 2.0;

                // 整体明暗与顶点 Alpha 合并在顶点阶段预乘，片元零额外开销
                half brightness = (half)_Brightness;
                o.color = half4(i.color.rgb * (i.color.a * brightness), i.color.a);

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

                float t           = _Time.y;
                float outerRate   = _InwardSpeed * 0.68;
                float streakRate  = _InwardSpeed * 1.08;
                float warpRate    = outerRate * 0.78;
                float outerTiles  = max(1.0, round(_AngularTiling));
                float streakTiles = max(2.0, round(_StreakDensity));
                float warpTiles   = max(1.0, round(2.0 * _NoiseScale));
                float petalCount  = round(_Petals);

                // 对滚动相位做 [0,1) 取小数，彻底防止游戏长时间运行后 UV 精度漂移
                o.flowData = float4(
                    frac(t * outerRate),
                    frac(t * streakRate),
                    frac(t * warpRate),
                    fmod(t * _RotSpeed * petalCount, VORTEX_TWO_PI)
                );

                float rotTurn = t * _RotSpeed * INV_TWO_PI;
                o.rotTurnData = float4(
                    frac(rotTurn * outerTiles),
                    frac(rotTurn * 1.18 * streakTiles),
                    frac(rotTurn * 0.72 * warpTiles),
                    _SwirlTwist * INV_TWO_PI
                );

                o.tileData = float4(
                    outerTiles,
                    streakTiles,
                    warpTiles,
                    0.58 * _NoiseScale
                );

                // 顶点预计算 3 阶异步吸入波的时间相位（片元改用倍角点乘，彻底消除 3 次 per-pixel sin/cos）
                float asyncSpeed  = 1.25;
                float at          = t * asyncSpeed;
                float safeFlowMod = min(0.32, outerRate / (asyncSpeed * 2.2)) * saturate(_AsyncSuction);
                float accelK      = clamp(_SuctionAccel - 1.0, -0.2, 0.92);

                float s1, c1, s2, c2, s3, c3;
                sincos(at * 1.13,       s1, c1);
                sincos(at * 1.87 + 1.6, s2, c2);
                sincos(at * 2.63 - 0.8, s3, c3);

                o.asyncW12 = half4(
                    (half)(-0.48 * s1), (half)(0.48 * c1),
                    (half)( 0.32 * s2), (half)(0.32 * c2)
                );
                o.asyncW3Mod = half4(
                    (half)(0.25 * c3), (half)(0.25 * s3),
                    (half)safeFlowMod,
                    (half)accelK
                );

                // 预计算片元用到的所有倒数与常量，彻底消除片元除法
                float feather = max(0.18, _OuterFogSoftness);
                o.fogPrecomp = half4(
                    (half)(1.0 / max(0.12, 0.96 - _RingRadius)),
                    (half)(1.0 / feather),
                    (half)(_OuterErosion - feather * 0.35),
                    (half)(0.42 * saturate(_Brightness))
                );

                o.ringPrecomp = half4(
                    (half)(-1.0 / max(0.014, _RingThickness)),
                    (half)(1.0 / max(0.1, _RingRadius)),
                    (half)petalCount,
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

                // 二次多项式径向加速（替代昂贵 pow）：越靠中心流速越快、雾丝向心拉得越长
                float accelK = (float)i.asyncW3Mod.w;
                float rAccel = r * ((1.0 - accelK) + accelK * r);

                // 零三角函数异步吸入波（1/2/3 阶切比雪夫倍角 + 顶点预计算相位向量点乘）
                half2 cs1 = (half2)(p * invR);
                half2 cs2 = half2(cs1.x * cs1.x - cs1.y * cs1.y, 2.0h * cs1.x * cs1.y);
                half2 cs3 = half2(cs2.x * cs1.x - cs2.y * cs1.y, cs2.y * cs1.x + cs2.x * cs1.y);

                half asyncWave   = dot(cs1, i.asyncW12.xy) + dot(cs2, i.asyncW12.zw) + dot(cs3, i.asyncW3Mod.xy);
                half localPull   = saturate(asyncWave * 0.55h + 0.5h);
                localPull        = localPull * localPull;
                float asyncShift = (float)(asyncWave * i.asyncW3Mod.z);

                // 旋涡卷曲（归一化圈数，严格无缝）
                float swirlTurn = i.rotTurnData.w * saturate(1.0 - r * 0.78);

                // 1. 第 1 次采样（LOD 1.5 降低纹理带宽并更柔滑）：极坐标向心推进扭曲场 + 大云团
                float angWarp = (uTheta + swirlTurn * 0.55) * i.tileData.z + i.rotTurnData.z;
                float radWarp = rAccel * i.tileData.w + i.flowData.z + asyncShift * 0.85;
                half4 texWarp = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angWarp, radWarp), 1.5);
                half2 warpVec = texWarp.ba * 2.0h - 1.0h;

                float  warpScale = _DistortStrength * (0.42 + 0.58 * saturate(r));
                float2 warpOff   = (float2)warpVec * warpScale;

                // 2. 第 2 次采样（LOD 0.5 柔化外围薄雾并提升缓存命中）：外围到中心连续吸入主雾层
                float angOuter = (uTheta + swirlTurn) * i.tileData.x + i.rotTurnData.x;
                float radOuter = rAccel * 0.68 + i.flowData.x + asyncShift;
                half2 texOuter = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angOuter, radOuter) + warpOff * float2(0.50, 0.85), 0.5).rg;

                // 3. 第 3 次采样（LOD 0 保留锐利吸入细丝）：贯穿外围与中心的高频径向吸入雾丝
                float angStreak  = (uTheta + swirlTurn * 0.75) * i.tileData.y + i.rotTurnData.y;
                float radStreak  = rAccel * 0.36 + i.flowData.y + asyncShift * 0.72;
                half2 texStreaks = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angStreak, radStreak) + warpOff * float2(0.22, 0.38), 0.0).rg;

                // 4. 亮环轮廓半径（Uniform 分支：_PetalAmp 为 0 时零开销跳过 cos）
                half petalWave = 0.0h;
                if (_PetalAmp > 0.001)
                {
                    float petalPhase = (uTheta * VORTEX_TWO_PI + (float)warpVec.x * 0.38) * (float)i.ringPrecomp.z + i.flowData.w;
                    petalWave = (half)cos(petalPhase);
                }

                half ringR = (half)_RingRadius * (1.0h + (half)_PetalAmp * petalWave)
                           + warpVec.y * ((half)_DistortStrength * 0.22h)
                           - localPull * ((half)_AsyncSuction * 0.065h);

                half dist = rH - ringR;

                // ==========================================================
                // 区域 A：外围轻薄柔雾 + 360° 向心吸入雾丝（全 FP16 零除法）
                // ==========================================================
                half outProgress = saturate(dist * i.fogPrecomp.x);
                half outSideMask = smoothstep(-0.22h, 0.06h, dist);
                half quadSafety  = 1.0h - smoothstep(0.76h, 0.99h, rH);
                half invOut      = 1.0h - outProgress;
                half radialEnv   = invOut * invOut * (2.1h - 1.1h * invOut);

                half cloudBase   = texOuter.y * 0.48h + texWarp.y * 0.34h + texOuter.x * 0.18h;
                half streamCloud = texStreaks.y * 0.55h + texStreaks.x * 0.45h;
                half outerField  = lerp(cloudBase, cloudBase * 0.62h + streamCloud * 0.48h, (half)_OuterSuctionStretch);

                // 用顶点预计算 invFeather 消除 smoothstep 除法，单次三次多项式合并柔边与柔和衰减
                half erodeThresh = outProgress * 0.50h + i.fogPrecomp.z - petalWave * ((half)_PetalAmp * 0.35h);
                half tFog        = saturate((outerField - erodeThresh) * i.fogPrecomp.y);
                half outerSmoke  = tFog * tFog * (2.3h - 1.3h * tFog);
                outerSmoke      *= outSideMask * quadSafety * (0.28h + 0.72h * radialEnv);

                half outerHaze   = outerSmoke * (0.28h + 0.72h * radialEnv) * (half)_OuterMistGlow;

                // 向心拉伸的柔和洋红雾丝（mad_sat 替代双重 smoothstep）
                half softWisp    = saturate((texOuter.x + texStreaks.x) * 0.95h - 0.52h);
                half tailRaw     = saturate(texStreaks.x * 1.75h - 0.61h);
                half suctionTail = tailRaw * tailRaw * (0.35h + 0.65h * texOuter.y);
                half outerVeins  = (softWisp * 0.45h + suctionTail * 0.75h) * outerSmoke * (0.45h + 0.70h * radialEnv);

                // ==========================================================
                // 区域 B：中心深暗空腔 + 贯穿内外的向心吸入细丝
                // ==========================================================
                half inWellMask   = 1.0h - smoothstep(-0.10h, 0.05h, dist);
                half wellAlpha    = inWellMask * (half)_WellDarkness * (0.75h + 0.25h * texOuter.y);

                half streakRaw    = saturate(texStreaks.x * 1.15h - 0.24h);
                half streakSharp  = streakRaw * streakRaw * streakRaw;
                half streakBurst  = 0.32h + 0.93h * texOuter.x;
                half centerPinch  = smoothstep(0.03h, 0.22h, rH);
                half nearWallGain = 0.55h + 0.80h * saturate(rH * i.ringPrecomp.y);
                half streakSpan   = saturate(inWellMask + (1.0h - smoothstep(-0.02h, 0.24h, dist)) * 0.42h * quadSafety);
                half innerStreaks = streakSharp * streakBurst * streakSpan * centerPinch * nearWallGain;

                // ==========================================================
                // 区域 C：高能撕裂洋红亮环（顶点预计算负倒数厚度，零除法）
                // ==========================================================
                half ringDistWarp = dist + (texOuter.x - 0.5h) * 0.10h + (texStreaks.x - 0.5h) * 0.05h;
                half ringBase     = exp2(abs(ringDistWarp) * i.ringPrecomp.x);

                half gritNoise    = saturate(texStreaks.x * 0.58h + texOuter.x * 0.42h + texOuter.y * 0.20h);
                half ringCrack    = 0.45h + 1.2125h * (gritNoise * gritNoise);
                half ringEnergy   = ringBase * ringCrack * quadSafety * (1.0h + localPull * i.ringPrecomp.w);

                half hotCoreMask  = saturate(ringBase * ringBase * gritNoise * 1.30h);
                half3 ringRGB     = lerp(_MagentaColor.rgb, _HotCoreColor.rgb, hotCoreMask) * (ringEnergy * (half)_RingIntensity);

                // ==========================================================
                // 5. 预乘合成输出（_Brightness 已在顶点阶段预乘进 i.color.rgb）
                // ==========================================================
                half outerAlpha = saturate(outerSmoke * (half)_OuterFogOpacity);
                half darkAlpha  = max(outerAlpha, wellAlpha);
                half3 darkRGB   = _OuterSmokeColor.rgb * (outerAlpha * (1.0h - inWellMask * 0.6h))
                                + _WellColor.rgb * wellAlpha;

                half3 glowRGB   = _MagentaColor.rgb * (outerHaze + outerVeins * (half)_VeinIntensity)
                                + _StreakColor.rgb * (innerStreaks * (half)_StreakIntensity)
                                + ringRGB;

                half ringOpacity = saturate(ringEnergy * i.fogPrecomp.w);
                half finalAlpha  = saturate(darkAlpha + ringOpacity * (1.0h - darkAlpha)) * i.color.a;
                half3 finalRGB   = (darkRGB * (1.0h - ringOpacity) + glowRGB) * i.color.rgb;

                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
