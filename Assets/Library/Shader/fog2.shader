Shader "Custom/URP/fog2"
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
        [HDR] _InnerGlowColor ("视界亮环内核粉白色", Color) = (2.10, 0.82, 1.85, 1)
        [HDR] _MidMagentaColor("主体霓虹洋红色", Color) = (1.50, 0.05, 0.66, 1)
        _OuterMistColor       ("外围暗紫红薄雾色", Color) = (0.48, 0.025, 0.28, 1)
        _WellColor            ("中心黑洞深紫色", Color) = (0.11, 0.02, 0.24, 1)
        [HDR] _StreakColor    ("黑洞内吸射线紫粉色", Color) = (1.20, 0.35, 2.25, 1)

        [Space(10)]
        [Header(Soft Mist Base)]
        _MistIntensity        ("柔雾基底亮度", Range(0.0, 2.5)) = 0.82
        _OuterOpacity         ("外围柔雾实体感(越低越薄)", Range(0.0, 0.85)) = 0.24
        _OuterSoftness        ("外围柔雾羽化度", Range(0.8, 3.2)) = 1.95

        [Space(10)]
        [Header(Flower And Outer Fragments)]
        _OuterReach           ("整体扩散范围", Range(0.45, 0.96)) = 0.90
        [IntRange] _Petals    ("花瓣数量", Range(3, 10)) = 5
        _PetalAmp             ("花瓣起伏幅度(显花形)", Range(0.0, 0.32)) = 0.17
        _OuterFragment        ("外围破碎侵蚀感(0纯柔雾,高则碎裂)", Range(0.0, 1.0)) = 0.58
        _FragmentBoost        ("外围破碎花瓣烟丝亮度", Range(0.0, 2.5)) = 1.05

        [Space(10)]
        [Header(Center Black Hole And Horizon Rim)]
        _HoleRadius           ("黑洞半径(设在白核外一圈)", Range(0.10, 0.55)) = 0.32
        _WellDarkness         ("黑洞内部暗紫压暗", Range(0.0, 1.0)) = 0.72
        _HorizonWidth         ("黑洞边缘亮环粗细", Range(0.015, 0.14)) = 0.058
        _HorizonGlow          ("黑洞边缘发亮强度", Range(0.0, 2.5)) = 1.15
        _StreakIntensity      ("黑洞内部吸入细丝亮度", Range(0.0, 2.5)) = 1.05

        [Space(10)]
        [Header(Rotation And 360 Async Suction)]
        _RotSpeed                 ("单向旋转速度(负顺正逆)", Range(-3.0, 3.0)) = -0.32
        _InwardSpeed              ("全360度向内吸入速度", Range(0.1, 4.0)) = 1.25
        _SwirlTwist               ("向心卷曲力度(越小越直吸)", Range(-1.8, 1.8)) = -0.35
        _AsyncSuction             ("无秩序异步吸入(局部先吸)", Range(0.0, 1.5)) = 0.80
        _NoiseScale               ("扭曲流动尺度", Range(0.4, 2.5)) = 1.05
        _DistortStrength          ("烟雾扭曲撕裂力度", Range(0.0, 0.35)) = 0.18
        _RadialTiling             ("径向烟丝拉伸密度", Range(0.3, 2.5)) = 0.95
        [IntRange] _AngularTiling ("外层烟雾环向密度", Range(1, 4)) = 2
        [IntRange] _StreamDensity ("内吸细丝环向密度", Range(2, 8)) = 5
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

                // 全部预计算常量使用 nointerpolation，跳过硬件光栅化插值
                nointerpolation float4 animData      : TEXCOORD1; // x: rotAngle, y: outerFlow, z: streamFlow, w: safeFlowMod
                nointerpolation float4 polarData     : TEXCOORD2; // x: outerAngScale, y: streamAngScale, z: petalCount, w: invOuterReach
                nointerpolation half4  asyncTrig12   : TEXCOORD3; // x: cos(a1), y: sin(a1), z: cos(a2), w: sin(a2)
                nointerpolation half4  asyncTrig3Ext : TEXCOORD4; // x: cos(a3), y: sin(a3), z: warpRadScale, w: invFragSpan
                nointerpolation half4  precompA      : TEXCOORD5; // x: invHorizonWidth, y: holePetalAmp, z: holeDistort, w: holeAsync
                nointerpolation half4  precompB      : TEXCOORD6; // x: asyncLift, y: asyncReach, z: fragThreshBase, w: fragPetalAmp
                nointerpolation half4  precompC      : TEXCOORD7; // x: fragRgbGain, y: fragAlphaGain, z: wellOutWeight, w: rimOpGain
            };

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _EnableBillboard;
                float _BillboardRoll;

                half4 _InnerGlowColor;
                half4 _MidMagentaColor;
                half4 _OuterMistColor;
                half4 _WellColor;
                half4 _StreakColor;

                half  _MistIntensity;
                half  _OuterOpacity;
                float _OuterSoftness;

                float _OuterReach;
                float _Petals;
                half  _PetalAmp;
                half  _OuterFragment;
                half  _FragmentBoost;

                half  _HoleRadius;
                half  _WellDarkness;
                float _HorizonWidth;
                half  _HorizonGlow;
                half  _StreakIntensity;

                float _RotSpeed;
                float _InwardSpeed;
                float _SwirlTwist;
                half  _AsyncSuction;
                float _NoiseScale;
                half  _DistortStrength;
                float _RadialTiling;
                float _AngularTiling;
                float _StreamDensity;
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
                float streamFlow = t * (_InwardSpeed * 0.72);
                float asyncSpeed = 1.18;
                float at         = t * asyncSpeed;

                float safeFlowMod = min(0.28, (outerRate * 0.85) / (asyncSpeed * 1.85)) * saturate((float)_AsyncSuction);
                o.animData = float4(rotAngle, outerFlow, streamFlow, safeFlowMod);

                float outerTiles  = max(1.0, round(_AngularTiling));
                float streamTiles = max(2.0, round(_StreamDensity));
                o.polarData = float4(
                    outerTiles * INV_TWO_PI,
                    streamTiles * INV_TWO_PI,
                    round(_Petals),
                    1.0 / max(0.25, _OuterReach)
                );

                // 顶点预计算 3 组异步吸入相位三角函数（彻底消除片元里的 3 次 sin/cos）
                float sa1, ca1, sa2, ca2, sa3, ca3;
                sincos(at * 1.13,        sa1, ca1);
                sincos(at * 1.87 + 1.6,  sa2, ca2);
                sincos(at * 2.63 - 0.8,  sa3, ca3);
                o.asyncTrig12   = half4(ca1, sa1, ca2, sa2);
                o.asyncTrig3Ext = half4(ca3, sa3, (half)(_NoiseScale * 0.55), (half)(1.0 / max(0.15, _OuterReach - (float)_HoleRadius)));

                // 打包所有片元标量乘除常量
                half asyncSat = saturate(_AsyncSuction);
                o.precompA = half4(
                    (half)(1.0 / max(0.015, _HorizonWidth)),
                    _PetalAmp * 0.65h,
                    _DistortStrength * 0.25h,
                    0.05h * _AsyncSuction
                );
                o.precompB = half4(
                    0.24h * asyncSat,
                    0.10h * _AsyncSuction,
                    _OuterFragment * 0.42h,
                    _PetalAmp * 0.72h
                );
                o.precompC = half4(
                    _FragmentBoost * _OuterFragment,
                    _OuterFragment * 0.35h,
                    saturate(_WellDarkness * 1.2h),
                    0.32h * saturate(_HorizonGlow)
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p  = i.localPos;
                float  r2 = dot(p, p);

                // 外接圆前置剔除，直接跳过四角约 21.5% 无效像素
                clip(0.995 - r2);

                // 用 1 次 rsqrt 同时得到 invR 和 r（省去 sqrt 和后续除法）
                float invR = rsqrt(max(r2, 1e-6));
                float r    = r2 * invR;
                half  rh   = (half)r;

                float theta       = atan2(p.y, p.x + 1e-6);
                float radialAccel = r * (0.55 + 0.45 * r);

                // 零三角函数计算无秩序异步吸入波（纯半精度倍角乘加）
                half c1 = (half)(p.x * invR);
                half s1 = (half)(p.y * invR);
                half c2 = c1 * c1 - s1 * s1;
                half s2 = 2.0h * s1 * c1;
                half c3 = c2 * c1 - s2 * s1;
                half s3 = s2 * c1 + c2 * s1;

                half asyncWave =
                    (s1 * i.asyncTrig12.x - c1 * i.asyncTrig12.y) * 0.48h +
                    (s2 * i.asyncTrig12.z + c2 * i.asyncTrig12.w) * 0.32h +
                    (c3 * i.asyncTrig3Ext.x + s3 * i.asyncTrig3Ext.y) * 0.25h;

                half localPull = saturate(asyncWave * 0.55h + 0.5h);
                localPull *= localPull;

                // 1. 第 1 次采样：极坐标低频扭曲场（BA 扭曲，G 云团）
                float warpAng  = (theta + i.animData.x * 0.55) * INV_TWO_PI;
                float warpRad  = radialAccel * (float)i.asyncTrig3Ext.z + i.animData.y * 0.65;
                half4 texWarp  = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(warpAng, warpRad), 0);
                half  warpFade = smoothstep(0.04h, 0.24h, rh);
                half2 warpVec  = (texWarp.ba - 0.5h) * (2.0h * warpFade);

                // 2. 第 2 次采样：外围柔雾 + 破碎花瓣烟丝（全 360° 吸入）
                float swirl    = _SwirlTwist * saturate(1.0 - r * 0.78);
                float angOuter = (theta + i.animData.x + swirl) * i.polarData.x;
                float radOuter = radialAccel * _RadialTiling + i.animData.y + (float)asyncWave * i.animData.w;
                float2 uvOuter = float2(angOuter, radOuter) + (float2)(warpVec * _DistortStrength);
                half2 texOuter = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uvOuter, 0).rg;

                // 3. 第 3 次采样：高频向心细丝（黑洞内吸射线 & 视界亮环撕裂感）
                float angStream = (theta + i.animData.x * 1.20 + swirl * 0.65) * i.polarData.y;
                float radStream = radialAccel * (_RadialTiling * 0.48) + i.animData.z + (float)asyncWave * (i.animData.w * 0.75);
                float2 uvStream = float2(angStream, radStream) - (float2)(warpVec.yx * (_DistortStrength * 0.65h));
                half2 texStream = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uvStream, 0).rg;

                // 共用花瓣波与边界柔化
                half petalWave   = (half)cos(i.polarData.z * (theta + i.animData.x + (float)warpVec.x * 0.48));
                half quadSafety  = smoothstep(0.99h, 0.78h, rh);
                half suctionLift = 1.0h + localPull * i.precompB.x;

                // ==========================================================
                // 区域 A：中心黑洞暗腔 + 视界边缘亮环 + 内部吸入射线
                // ==========================================================
                half holeR      = _HoleRadius * (1.0h + i.precompA.y * petalWave) + warpVec.y * i.precompA.z - localPull * i.precompA.w;
                half distToHole = rh - holeR;

                half inWellMask  = smoothstep(0.03h, -0.08h, distToHole);
                half wellAlpha   = inWellMask * _WellDarkness * lerp(0.75h, 1.0h, texOuter.y);
                half outsideWell = lerp(1.0h, smoothstep(-0.06h, 0.08h, distToHole), i.precompC.z);

                half streakRaw    = saturate(texStream.x * 1.20h - 0.24h);
                half innerStreaks = (streakRaw * streakRaw * streakRaw)
                                  * lerp(0.32h, 1.25h, texOuter.x)
                                  * inWellMask
                                  * smoothstep(0.03h, 0.18h, rh);

                half rimDistWarp   = distToHole + (texOuter.x - 0.5h) * 0.11h + (texStream.x - 0.5h) * 0.045h;
                half rimBase       = exp2(-abs(rimDistWarp) * i.precompA.x);
                half rimGrit       = lerp(0.45h, 1.48h, saturate(texStream.x * 0.58h + texOuter.x * 0.55h));
                half horizonEnergy = rimBase * rimGrit * quadSafety * suctionLift;
                half hotCoreMask   = saturate(rimBase * rimBase * rimGrit * 0.95h);
                half3 horizonRGB   = lerp(_MidMagentaColor.rgb, _InnerGlowColor.rgb, hotCoreMask) * (horizonEnergy * _HorizonGlow);

                // ==========================================================
                // 区域 B：360° 蓬松柔和薄雾基底
                // ==========================================================
                half reachMod    = max(0.45h, 1.0h + _PetalAmp * petalWave + (texWarp.y - 0.5h) * 0.26h - localPull * i.precompB.y);
                half normR       = (rh * (half)i.polarData.w) / reachMod;
                half radialEnv   = saturate(1.0h - normR);
                half softFalloff = (half)pow(max(0.0001, (float)radialEnv), _OuterSoftness);

                half softCloud   = smoothstep(0.08h, 0.95h, texOuter.y * 0.55h + texStream.y * 0.27h + texWarp.y * 0.18h);
                half wispyStreak = smoothstep(0.12h, 0.94h, texOuter.x * 0.50h + texStream.x * 0.50h);

                half innerRatio   = smoothstep(0.15h, 0.85h, radialEnv);
                half mistShape    = lerp(softCloud * (0.45h + 0.55h * wispyStreak), wispyStreak * 0.72h + softCloud * 0.42h, innerRatio);
                half softMistMask = softFalloff * mistShape * quadSafety * suctionLift * outsideWell;

                half3 mistCol     = lerp(_OuterMistColor.rgb, _MidMagentaColor.rgb, smoothstep(0.06h, 0.52h, radialEnv));
                mistCol           = lerp(mistCol, _InnerGlowColor.rgb, smoothstep(0.45h, 0.94h, radialEnv) * (0.45h + 0.55h * wispyStreak));
                half3 softMistRGB = mistCol * (softMistMask * _MistIntensity);

                // ==========================================================
                // 区域 C：外围破碎花瓣烟丝
                // ==========================================================
                half outProgress = saturate(distToHole * i.asyncTrig3Ext.w);
                half outSideMask = smoothstep(-0.04h, 0.10h, distToHole);

                half fragField   = texOuter.x * 0.54h + texOuter.y * 0.28h + texWarp.y * 0.24h;
                half erodeThresh = outProgress * 0.68h + i.precompB.z - petalWave * i.precompB.w;
                half tornMask    = smoothstep(erodeThresh, erodeThresh + 0.24h, fragField) * outSideMask * quadSafety;

                half wispRidge   = texOuter.x * texOuter.x * texOuter.x;
                half fragEnergy  = tornMask * (0.48h + 0.95h * wispRidge) * (1.05h - outProgress * 0.35h) * suctionLift;
                half3 fragCol    = lerp(_OuterMistColor.rgb * 1.4h, _MidMagentaColor.rgb, smoothstep(0.15h, 0.82h, texOuter.x + (1.0h - outProgress) * 0.35h));
                half3 fragRGB    = fragCol * (fragEnergy * i.precompC.x);

                // ==========================================================
                // 4. 预乘合成输出
                // ==========================================================
                half mistAlpha   = saturate(softFalloff * softCloud * quadSafety * _OuterOpacity) * outsideWell;
                half fragAlpha   = saturate(tornMask * i.precompC.y) * (1.0h - outProgress * 0.45h);
                half outerAlpha  = max(mistAlpha, fragAlpha);
                half darkAlpha   = saturate(max(wellAlpha, outerAlpha));
                half3 darkRGB    = _WellColor.rgb * wellAlpha + _OuterMistColor.rgb * (outerAlpha * 0.65h * (1.0h - inWellMask));

                half3 glowRGB    = softMistRGB + fragRGB + horizonRGB + _StreakColor.rgb * (innerStreaks * _StreakIntensity);

                half rimOpacity  = saturate(horizonEnergy * i.precompC.w);
                half finalAlpha  = saturate(darkAlpha + rimOpacity * (1.0h - darkAlpha)) * i.color.a;
                half3 finalRGB   = (darkRGB * (1.0h - rimOpacity) + glowRGB) * i.color.rgb * i.color.a;

                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}