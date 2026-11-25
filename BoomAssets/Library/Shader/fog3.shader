Shader "Custom/URP/fog3"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(R烟丝 G云团 BA扭曲)", 2D) = "gray" {}

        [Space(10)]
        [Header(Billboard)]
        [Toggle] _EnableBillboard ("开启广告牌", Float) = 1
        _BillboardRoll           ("广告牌平面旋转", Range(-180, 180)) = 0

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
                half4  color       : COLOR;

                nointerpolation float4 animData  : TEXCOORD1; // x: rotAngle, y: outerInwardFlow, z: fastStreakFlow, w: warpInwardFlow
                nointerpolation float4 polarData : TEXCOORD2; // x: outerAngScale, y: streakAngScale, z: petalCount, w: safeFlowMod
                nointerpolation float4 shapeData : TEXCOORD3; // x: invOuterSpan, y: asyncTime, z: warpAngScale, w: warpRadScale
            };

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _EnableBillboard;
                float _BillboardRoll;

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
                float outerRate  = _InwardSpeed * 0.68;
                float outerFlow  = t * outerRate;
                float streakFlow = t * (_InwardSpeed * 1.08);
                float warpFlow   = t * (outerRate * 0.78);

                o.animData = float4(rotAngle, outerFlow, streakFlow, warpFlow);

                // 限制异步吸入波动幅度，确保各方向此起彼伏加快吸入但永不倒吐
                float asyncSpeed  = 1.25;
                float safeFlowMod = min(0.32, outerRate / (asyncSpeed * 2.2)) * saturate(_AsyncSuction);

                float outerTiles  = max(1.0, round(_AngularTiling));
                float streakTiles = max(2.0, round(_StreakDensity));
                float warpTiles   = max(1.0, round(2.0 * _NoiseScale));

                o.polarData = float4(
                    outerTiles * INV_TWO_PI,
                    streakTiles * INV_TWO_PI,
                    round(_Petals),
                    safeFlowMod
                );

                o.shapeData = float4(
                    1.0 / max(0.12, 0.96 - _RingRadius),
                    t * asyncSpeed,
                    warpTiles * INV_TWO_PI,
                    0.58 * _NoiseScale
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p  = i.localPos;
                float  r2 = dot(p, p);

                // 外接圆前置剔除，直接跳过四角无效像素
                clip(0.995 - r2);

                float r     = sqrt(r2);
                float theta = atan2(p.y, p.x + 1e-6);

                // 非线性加速径向坐标：越靠近中心，向内流速越快、雾团沿径向拉得越长（360° 全方向吸入）
                float rAccel = pow(r + 0.04, _SuctionAccel);

                // 无秩序异步吸入波（整数倍角频无缝拼接 + 非整数倍时频制造局部先后塌陷吸入）
                float at = i.shapeData.y;
                float asyncWave =
                    sin(theta - at * 1.13) * 0.48 +
                    sin(2.0 * theta + at * 1.87 + 1.6) * 0.32 +
                    cos(3.0 * theta - at * 2.63 + 0.8) * 0.25;
                float localPull  = saturate(asyncWave * 0.55 + 0.5);
                localPull        = localPull * localPull;
                float asyncShift = asyncWave * i.polarData.w;

                // 旋涡卷曲（越靠近中心卷曲越明显，外围顺滑带入）
                float swirl = _SwirlTwist * saturate(1.0 - r * 0.78);

                // 1. 第 1 次采样：极坐标向心推进的扭曲场与大云团（BA 扭曲，G 柔云）
                //    所有外围大雾团和涡流都会从 360° 全方向持续被吸入中心，不再停留在外圈原地打转
                float angWarp  = (theta + i.animData.x * 0.72 + swirl * 0.55) * i.shapeData.z;
                float radWarp  = rAccel * i.shapeData.w + i.animData.w + asyncShift * 0.85;
                half4 texWarp  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(angWarp, radWarp), 0);
                half2 warpVec  = (texWarp.ba - 0.5h) * 2.0h;

                // 扭曲沿径向略强于切向，让外围雾气顺着吸力线翻涌拉扯
                float warpScale = _DistortStrength * lerp(0.42, 1.0, saturate(r));

                // 2. 第 2 次采样：外围到中心连续吸入的主雾层（R 烟丝，G 云团）
                float angOuter    = (theta + i.animData.x + swirl) * i.polarData.x;
                float radOuter    = rAccel * 0.68 + i.animData.y + asyncShift;
                float2 polarUvOut = float2(angOuter, radOuter) + (float2)warpVec * float2(warpScale * 0.50, warpScale * 0.85);
                half2 texOuter    = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, polarUvOut, 0).rg;

                // 3. 第 3 次采样：贯穿外围与中心的高频径向吸入雾丝（让外围雾气也拉出直插中心的流线）
                float angStreak    = (theta + i.animData.x * 1.18 + swirl * 0.75) * i.polarData.y;
                float radStreak    = rAccel * 0.36 + i.animData.z + asyncShift * 0.72;
                float2 polarUvStrk = float2(angStreak, radStreak) + (float2)warpVec * float2(warpScale * 0.22, warpScale * 0.38);
                half2 texStreaks   = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, polarUvStrk, 0).rg;

                // 4. 计算亮环轮廓半径（支持保留轻微花瓣起伏，并随局部异步吸入向内微凹）
                float petalTheta = theta + i.animData.x + (float)warpVec.x * 0.38;
                float petalWave  = cos(i.polarData.z * petalTheta);
                float ringR = _RingRadius * (1.0 + _PetalAmp * petalWave)
                            + (float)warpVec.y * (_DistortStrength * 0.22)
                            - localPull * 0.065 * _AsyncSuction;

                float dist = r - ringR;

                // ==========================================================
                // 区域 A：外围轻薄柔雾 + 360° 向心吸入雾丝（去掉硬碎块，强化雾感与吸入感）
                // ==========================================================
                half outProgress = saturate((half)((r - ringR) * i.shapeData.x));
                // 允许外围雾气跨过亮环继续涌入中心，避免在环外侧生硬截断
                half outSideMask = smoothstep(-0.22h, 0.06h, (half)dist);
                // 宽范围边界淡出，让最外圈雾气完全消融在背景中
                half quadSafety  = (half)(1.0 - smoothstep(0.76, 0.99, r));
                half radialEnv   = 1.0h - smoothstep(0.0h, 1.0h, outProgress);
                radialEnv        = lerp(radialEnv, radialEnv * radialEnv, 0.45h);

                // 两层向内推进的柔云叠加 + 径向吸入雾带，避免硬边缘碎块
                half cloudBase   = texOuter.y * 0.48h + texWarp.y * 0.34h + texOuter.x * 0.18h;
                half streamCloud = texStreaks.y * 0.55h + texStreaks.x * 0.45h;
                half outerField  = lerp(cloudBase, cloudBase * 0.62h + streamCloud * 0.48h, (half)_OuterSuctionStretch);

                // 宽羽化过渡：越靠外门槛温和抬升、边缘大范围柔化，呈现轻盈雾气质感
                half feather     = max(0.18h, (half)_OuterFogSoftness);
                half erodeThresh = outProgress * 0.50h + (half)_OuterErosion - (half)(petalWave * _PetalAmp * 0.35) - feather * 0.35h;
                half outerSmoke  = smoothstep(erodeThresh, erodeThresh + feather, outerField);
                outerSmoke       = lerp(outerSmoke, outerSmoke * outerSmoke, 0.35h);
                outerSmoke      *= outSideMask * quadSafety * lerp(0.28h, 1.0h, radialEnv);

                // 中心强光打亮外围薄雾形成的柔和洋红散射雾晕
                half outerHaze   = outerSmoke * (0.28h + 0.72h * radialEnv) * (half)_OuterMistGlow;

                // 顺着向心流线拉扯的柔和洋红雾丝（取代原先偏硬的油画裂纹感）
                half softWisp    = smoothstep(0.30h, 0.88h, texOuter.x * 0.55h + texStreaks.x * 0.55h);
                half suctionTail = smoothstep(0.35h, 0.92h, texStreaks.x) * (0.35h + 0.65h * texOuter.y);
                half outerVeins  = (softWisp * 0.45h + suctionTail * 0.75h) * outerSmoke * lerp(0.45h, 1.15h, radialEnv);

                // ==========================================================
                // 区域 B：中心深暗空腔 + 贯穿内外的向心吸入细丝
                // ==========================================================
                half inWellMask   = 1.0h - smoothstep(-0.10h, 0.05h, (half)dist);
                half wellAlpha    = inWellMask * (half)_WellDarkness * lerp(0.75h, 1.0h, texOuter.y);

                // 径向细丝：在中心奇点处渐隐防挤白；外侧自然延伸出亮环，承接外围雾气一起吸进核心
                half streakRaw    = saturate(texStreaks.x * 1.15h - 0.24h);
                half streakSharp  = streakRaw * streakRaw * streakRaw;
                half streakBurst  = lerp(0.32h, 1.25h, texOuter.x);
                half centerPinch  = smoothstep(0.03h, 0.22h, (half)r);
                half nearWallGain = lerp(0.55h, 1.35h, saturate((half)(r / max(0.1, ringR))));
                half streakSpan   = saturate(inWellMask + (1.0h - smoothstep(-0.02h, 0.24h, (half)dist)) * 0.42h * quadSafety);
                half innerStreaks = streakSharp * streakBurst * streakSpan * centerPinch * nearWallGain;

                // ==========================================================
                // 区域 C：高能撕裂洋红亮环（颗粒爆发感 + 亮粉白内核）
                // ==========================================================
                half ringDistWarp = (half)dist + (texOuter.x - 0.5h) * 0.10h + (texStreaks.x - 0.5h) * 0.05h;
                half ringBase     = (half)exp2(-abs((float)ringDistWarp) / max(0.014, _RingThickness));

                half gritNoise    = saturate(texStreaks.x * 0.58h + texOuter.x * 0.42h + texOuter.y * 0.20h);
                half ringCrack    = lerp(0.45h, 1.42h, gritNoise * gritNoise * 1.25h);
                half ringEnergy   = ringBase * ringCrack * quadSafety * (1.0h + (half)(localPull * 0.22 * saturate(_AsyncSuction)));

                // 环的中心偏亮粉白，两侧迅速落回高饱和霓虹洋红
                half hotCoreMask  = saturate(ringBase * ringBase * gritNoise * 1.30h);
                half3 ringRGB     = lerp(_MagentaColor.rgb, _HotCoreColor.rgb, hotCoreMask) * ringEnergy * (half)_RingIntensity;

                // ==========================================================
                // 5. 预乘合成输出（外围轻薄雾感压底 + 散射雾晕，亮部纯叠加）
                // ==========================================================
                half outerAlpha = saturate(outerSmoke * (half)_OuterFogOpacity);
                half darkAlpha  = saturate(max(outerAlpha, wellAlpha));
                half3 darkRGB   = _OuterSmokeColor.rgb * (outerAlpha * (1.0h - inWellMask * 0.6h))
                                + _WellColor.rgb * wellAlpha;

                half3 glowRGB   = _MagentaColor.rgb * (outerHaze + outerVeins * (half)_VeinIntensity)
                                + _StreakColor.rgb * (innerStreaks * (half)_StreakIntensity)
                                + ringRGB;

                half ringOpacity = saturate(ringEnergy * 0.42h);
                half finalAlpha  = saturate(darkAlpha + ringOpacity * (1.0h - darkAlpha)) * i.color.a;
                half3 finalRGB   = (darkRGB * (1.0h - ringOpacity) + glowRGB) * i.color.rgb * i.color.a;

                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
