Shader "Custom/URP/ChargeFlash_V2"
{
    Properties
    {
        [NoScaleOffset] _GlowTex   ("柔和光晕贴图", 2D) = "black" {}
        [NoScaleOffset] _StreakTex ("十字光条贴图", 2D) = "black" {}
        [NoScaleOffset] _RaysTex   ("径向体积光贴图", 2D) = "black" {}

        [Space(10)]
        [Header(Billboard And Aspect)]
        [Toggle] _EnableBillboard  ("开启广告牌", Float) = 1
        _BillboardRoll             ("广告牌平面旋转", Range(-180, 180)) = 0
        [Toggle] _KeepGlowCircular ("光晕与光束保持正圆", Float) = 1

        [Space(10)]
        [Header(HDR Colors)]
        [HDR] _OuterGlowColor  ("外层光晕颜色", Color) = (0.55, 0.18, 1.5, 1)
        [HDR] _StreakColor     ("横向青蓝光条颜色", Color) = (0.35, 1.4, 3.2, 1)
        [HDR] _VertStreakColor ("纵向紫红光条颜色", Color) = (2.6, 0.55, 3.0, 1)
        [HDR] _CoreColor       ("中心白核颜色", Color) = (4.0, 4.3, 5.0, 1)
        [HDR] _RaysColor       ("径向体积光颜色A(紫)", Color) = (1.25, 0.32, 2.4, 1)
        [HDR] _RaysColor2      ("径向体积光颜色B(橙)", Color) = (2.6, 0.85, 0.22, 1)

        [Space(10)]
        [Header(Core And Outer Glow)]
        _OuterSize      ("外圈尺寸", Range(0.3, 2.0)) = 1.25
        _OuterSoftness  ("外圈虚化程度", Range(0.5, 6.0)) = 2.4
        _CoreSize       ("白核尺寸", Range(0.2, 2.0)) = 1.0
        _CoreThin       ("白核垂直压扁", Range(0.2, 5.0)) = 1.0
        _CoreSoftness   ("白核虚化程度", Range(0.5, 8.0)) = 3.0
        _CoreRadialBlur ("白核中心羽化", Range(0.0, 6.0)) = 2.8

        [Space(10)]
        [Header(Radial Volumetric Rays)]
        _RaysIntensity    ("体积光总强度(建议0.15~0.5隐约感)", Range(0.0, 2.5)) = 0.35
        _RaysSize         ("体积光范围尺寸", Range(0.3, 2.0)) = 1.05
        _RaysInterference ("紫橙交汇处提亮(防平淡)", Range(0.0, 1.0)) = 0.5

        [Space(10)]
        [Header(Cross Streak)]
        _StreakLength     ("横向光条长度比例", Range(0.1, 2.0)) = 0.92
        _StreakThin       ("横向光条压扁", Range(0.2, 6.0)) = 2.6
        _VertStreakLength ("纵向光条长度比例", Range(0.0, 2.0)) = 0.58
        _VertStreakThin   ("纵向光条压扁", Range(0.2, 6.0)) = 2.0
        _StreakFadeStart  ("光条开始消散位置", Range(0.0, 0.9)) = 0.2
        _StreakFadePower  ("光条消散衰减曲线", Range(0.5, 5.0)) = 2.0

        [Space(10)]
        [Header(Sub Horizontal Streak)]
        _SubStreakIntensity ("下方短横线强度", Range(0.0, 2.0)) = 0.72
        _SubStreakOffsetY   ("下方短横线垂直偏移(负向下 正向上)", Range(-0.4, 0.4)) = -0.055
        _SubStreakLength    ("下方短横线长度比例", Range(0.0, 2.0)) = 0.52
        _SubStreakThin      ("下方短横线压扁(越大越细)", Range(0.5, 12.0)) = 5.5

        [Space(10)]
        [Header(Charge And Flicker)]
        _Charge       ("蓄力进度", Range(0, 1.5)) = 0.65
        _FlickerSpeed ("闪动速度", Range(0.5, 3.0)) = 1.0
        _FlickerAmp   ("闪动幅度", Range(0, 1.0)) = 0.45

        [Space(10)]
        [Header(Edge Protection)]
        _EdgeSoftness ("面片四边柔化", Range(0.05, 0.5)) = 0.18
        _BlackCutoff  ("透明底噪裁剪", Range(0.0, 0.2)) = 0.02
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

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "ChargeFlashV2"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                half4  color       : COLOR;

                // 逐帧/逐物体预计算常量（nointerpolation 跳过硬件插值，紧缩打包减少插值寄存器）
                nointerpolation float4 invScales1         : TEXCOORD1; // xy: 外圈UV倒数缩放, zw: 横向光条UV倒数缩放
                nointerpolation float4 invScales2         : TEXCOORD2; // xy: 白核UV倒数缩放, zw: 纵向光条UV倒数缩放
                nointerpolation float4 animParams         : TEXCOORD3; // x: horizReach, y: horizFadeStart, z: edgeFadeEnd, w: coreBlurLog2_x2
                nointerpolation float4 vertAndRayParams   : TEXCOORD4; // x: vertReach, y: vertFadeStart, zw: 体积光UV倒数缩放
                nointerpolation half4  outerAndInvBlack   : TEXCOORD5; // rgb: outerColMul, a: invBlackRange
                nointerpolation half4  streakAndRayInterf : TEXCOORD6; // rgb: streakColMul, a: _RaysInterference * 2.0
                nointerpolation half4  vertStreakAndFlag  : TEXCOORD7; // rgb: vertStreakColMul, a: 是否启用纵向光条(0/1)
                nointerpolation half4  coreAndRaysFlag    : TEXCOORD8; // rgb: coreColMul, a: 是否启用体积光(0/1)
                nointerpolation half4  raysColAndSubMul   : TEXCOORD9; // rgb: 紫色光束预乘HDR色, a: 下方短横线强度系数(0时跳过采样)
                nointerpolation half3  raysCol2Mul        : TEXCOORD10; // 橙色光束预乘HDR色
                nointerpolation float4 subStreakParams    : TEXCOORD11; // xy: 下方短横线UV倒数缩放, z: subReach, w: subFadeStart
            };

            TEXTURE2D(_GlowTex);   SAMPLER(sampler_GlowTex);
            TEXTURE2D(_StreakTex); SAMPLER(sampler_StreakTex);
            TEXTURE2D(_RaysTex);   SAMPLER(sampler_RaysTex);

            CBUFFER_START(UnityPerMaterial)
                float _EnableBillboard;
                float _BillboardRoll;
                float _KeepGlowCircular;

                half4 _OuterGlowColor;
                half4 _StreakColor;
                half4 _VertStreakColor;
                half4 _CoreColor;
                half4 _RaysColor;
                half4 _RaysColor2;

                float _OuterSize;
                float _OuterSoftness;
                float _CoreSize;
                float _CoreThin;
                float _CoreSoftness;
                float _CoreRadialBlur;

                float _RaysIntensity;
                float _RaysSize;
                float _RaysInterference;

                float _StreakLength;
                float _StreakThin;
                float _VertStreakLength;
                float _VertStreakThin;
                float _StreakFadeStart;
                float _StreakFadePower;

                float _SubStreakIntensity;
                float _SubStreakOffsetY;
                float _SubStreakLength;
                float _SubStreakThin;

                float _Charge;
                float _FlickerSpeed;
                float _FlickerAmp;

                float _EdgeSoftness;
                float _BlackCutoff;
            CBUFFER_END

            // 基于中心偏移量的越界检测：offset ∈ [-0.5, 0.5] 等价于 uv ∈ [0, 1]，省去一半 step 指令
            half GetOffsetBoundsMask(float2 offset)
            {
                float2 inBounds = step(abs(offset), 0.5);
                return (half)(inBounds.x * inBounds.y);
            }

            half SafePow(half val, half power)
            {
                return val > 0.0001h ? pow(val, power) : 0.0h;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.uv    = i.uv;
                o.color = i.color;

                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );

                float2 circularFix = float2(1.0, 1.0);
                if (_KeepGlowCircular > 0.5)
                {
                    float maxXY = max(max(objScale.x, objScale.y), 0.0001);
                    circularFix = float2(objScale.y, objScale.x) / maxXY;
                }

                if (_EnableBillboard > 0.5)
                {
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
                    o.positionHCS = mul(UNITY_MATRIX_P, float4(posVS, 1.0));
                }
                else
                {
                    o.positionHCS = TransformObjectToHClip(i.positionOS.xyz);
                }

                // 蓄力脉动与随机爆闪波形
                float charge01  = saturate(_Charge);
                float t         = _Time.y * _FlickerSpeed * lerp(0.8, 1.8, charge01);
                float jitter    = sin(t * 37.0) * sin(t * 53.0);
                float spikeBase = max(0.0, sin(t * 16.0 + sin(t * 7.0) * 1.5));
                float spike2    = spikeBase * spikeBase;
                float spike     = spike2 * spike2 * spike2;
                float pulse     = 0.5 + 0.5 * sin(t * 9.0);

                float dynamicAmp = _FlickerAmp * (0.4 + 0.9 * _Charge);
                float flashMul   = 1.0 + jitter * dynamicAmp * 0.45 + spike * dynamicAmp * 1.6;

                // 横/纵/副横光条动态长度（保底 0.002 防止 smoothstep(0, 0, x) 除零出 NaN 黑块）
                float reachDyn   = lerp(0.55, 1.0, charge01) * (0.88 + spike * 0.22 + jitter * 0.06);
                float horizReach = max(saturate(_StreakLength * reachDyn), 0.002);
                float vertReach  = max(saturate(_VertStreakLength * reachDyn), 0.002);
                float subReach   = max(saturate(_SubStreakLength * reachDyn), 0.002);

                // w 分量预乘 2.0 * log2(e)，片元阶段直接用 length(coreOff) 省去一次向量乘 2
                o.animParams = float4(
                    horizReach,
                    horizReach * _StreakFadeStart,
                    1.0 - _EdgeSoftness,
                    _CoreRadialBlur * 2.88539008
                );

                // 径向体积光缩放（与主频同步呼吸）
                float rayScale = _RaysSize * lerp(0.75, 1.05, charge01) * (0.94 + 0.08 * pulse + spike * dynamicAmp * 0.14);
                float2 rayScaleVec = float2(rayScale, rayScale) * circularFix;
                o.vertAndRayParams = float4(
                    vertReach,
                    vertReach * _StreakFadeStart,
                    1.0 / max(rayScaleVec, 0.001)
                );

                // 各层 UV 倒数缩放
                float outerScale      = _OuterSize * lerp(0.75, 1.0, charge01) * (0.95 + 0.08 * pulse);
                float hStreakScaleX   = max(horizReach, 0.05) * 1.35;
                float hStreakScaleY   = (1.0 / max(_StreakThin, 0.01)) * (0.85 + spike * 0.35);
                float vStreakScaleX   = max(vertReach, 0.05) * 1.35;
                float vStreakScaleY   = (1.0 / max(_VertStreakThin, 0.01)) * (0.85 + spike * 0.28);
                float subStreakScaleX = max(subReach, 0.05) * 1.35;
                float subStreakScaleY = (1.0 / max(_SubStreakThin, 0.01)) * (0.85 + spike * 0.25);
                float coreScale       = _CoreSize * lerp(0.35, 0.68, charge01) * (0.92 + spike * 0.22 + jitter * 0.06);

                float2 outerScaleVec     = float2(outerScale, outerScale) * circularFix;
                float2 hStreakScaleVec   = float2(hStreakScaleX, hStreakScaleY);
                float2 vStreakScaleVec   = float2(vStreakScaleX, vStreakScaleY);
                float2 subStreakScaleVec = float2(subStreakScaleX, subStreakScaleY);
                float2 coreScaleVec      = float2(coreScale, coreScale / max(_CoreThin, 0.01)) * circularFix;

                o.invScales1      = 1.0 / max(float4(outerScaleVec, hStreakScaleVec), 0.001);
                o.invScales2      = 1.0 / max(float4(coreScaleVec,  vStreakScaleVec), 0.001);
                o.subStreakParams = float4(1.0 / max(subStreakScaleVec, 0.001), subReach, subReach * _StreakFadeStart);

                // 预乘各层 HDR 颜色并打包功能启用标记
                half invBlackRange = (half)(1.0 / max(1.0 - _BlackCutoff, 0.0001));
                half hasVertStreak = (half)step(0.001, _VertStreakLength);
                half hasSubStreak  = (half)(step(0.001, _SubStreakLength) * step(0.001, _SubStreakIntensity));
                half hasRays       = (half)step(0.001, _RaysIntensity);
                half rayCommonMul  = (half)(_RaysIntensity * flashMul * (0.7 + 0.3 * pulse) * (0.7 + 0.55 * _Charge));

                o.outerAndInvBlack   = half4(_OuterGlowColor.rgb  * (half)(0.8 + 0.4 * pulse), invBlackRange);
                o.streakAndRayInterf = half4(_StreakColor.rgb     * (half)(flashMul * (0.7 + 0.6 * _Charge)), (half)(_RaysInterference * 2.0));
                o.vertStreakAndFlag  = half4(_VertStreakColor.rgb * (half)(flashMul * (0.65 + 0.55 * _Charge)) * hasVertStreak, hasVertStreak);
                o.coreAndRaysFlag    = half4(_CoreColor.rgb       * (half)(flashMul * (0.8 + 0.8 * _Charge)), hasRays);
                o.raysColAndSubMul   = half4(_RaysColor.rgb * rayCommonMul, (half)_SubStreakIntensity * hasSubStreak);
                o.raysCol2Mul        = _RaysColor2.rgb * rayCommonMul;

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. UV 四边保护遮罩 + 前置剔除（配合下方无 Mipmap 采样，直接跳过约 33% 透明外框像素）
                float2 centeredUV = i.uv - 0.5;
                float2 normUV     = abs(centeredUV) * 2.0;
                float2 edgeFade   = smoothstep(1.0, i.animParams.z, normUV);
                half quadEdgeMask = (half)(edgeFade.x * edgeFade.y);

                clip(quadEdgeMask - 0.0001h);

                half invBlack = i.outerAndInvBlack.a;
                half cutoff   = (half)_BlackCutoff;

                // 2. 基础三层（外晕、横向光条、白核）偏移与 0 级 Mipmap 采样
                float2 outerOff   = centeredUV * i.invScales1.xy;
                float2 hStreakOff = centeredUV * i.invScales1.zw;
                float2 coreOff    = centeredUV * i.invScales2.xy;

                half outerRaw   = SAMPLE_TEXTURE2D_LOD(_GlowTex,   sampler_GlowTex,   saturate(outerOff   + 0.5), 0).r * GetOffsetBoundsMask(outerOff);
                half hStreakRaw = SAMPLE_TEXTURE2D_LOD(_StreakTex, sampler_StreakTex, saturate(hStreakOff + 0.5), 0).r * GetOffsetBoundsMask(hStreakOff);
                half coreRaw    = SAMPLE_TEXTURE2D_LOD(_GlowTex,   sampler_GlowTex,   saturate(coreOff    + 0.5), 0).r * GetOffsetBoundsMask(coreOff);

                half3 cleanBase = saturate((half3(outerRaw, hStreakRaw, coreRaw) - cutoff) * invBlack);

                half hFade          = SafePow((half)smoothstep(i.animParams.x, i.animParams.y, normUV.x), (half)_StreakFadePower);
                half coreRadialSoft = (half)exp2(-length(coreOff) * i.animParams.w);

                half outerMask   = SafePow(cleanBase.x, (half)_OuterSoftness);
                half hStreakMask = cleanBase.y * hFade;
                half coreMask    = SafePow(cleanBase.z, (half)_CoreSoftness) * coreRadialSoft;

                half3 accumRGB = i.outerAndInvBlack.rgb   * outerMask
                               + i.streakAndRayInterf.rgb * hStreakMask
                               + i.coreAndRaysFlag.rgb    * coreMask;

                // 3. 纵向光条：仅在长度 > 0 时执行采样与幂次衰减（全屏幕走向一致，无分支分化开销）
                [branch]
                if (i.vertStreakAndFlag.a > 0.5h)
                {
                    float2 vStreakOff = centeredUV.yx * i.invScales2.zw;
                    half vStreakRaw   = SAMPLE_TEXTURE2D_LOD(_StreakTex, sampler_StreakTex, saturate(vStreakOff + 0.5), 0).r * GetOffsetBoundsMask(vStreakOff);
                    half vClean       = saturate((vStreakRaw - cutoff) * invBlack);
                    half vFade        = SafePow((half)smoothstep(i.vertAndRayParams.x, i.vertAndRayParams.y, normUV.y), (half)_StreakFadePower);
                    accumRGB         += i.vertStreakAndFlag.rgb * (vClean * vFade);
                }

                // 3.5 下方较短平行横线：仅在长度与强度 > 0 时采样
                [branch]
                if (i.raysColAndSubMul.a > 0.001h)
                {
                    float2 subCenteredUV = float2(centeredUV.x, centeredUV.y - _SubStreakOffsetY);
                    float2 subStreakOff  = subCenteredUV * i.subStreakParams.xy;
                    half   subStreakRaw  = SAMPLE_TEXTURE2D_LOD(_StreakTex, sampler_StreakTex, saturate(subStreakOff + 0.5), 0).r * GetOffsetBoundsMask(subStreakOff);
                    half   subClean      = saturate((subStreakRaw - cutoff) * invBlack);
                    half   subFade       = SafePow((half)smoothstep(i.subStreakParams.z, i.subStreakParams.w, normUV.x), (half)_StreakFadePower);
                    accumRGB            += i.streakAndRayInterf.rgb * (subClean * subFade * i.raysColAndSubMul.a);
                }

                // 4. 径向体积光束：仅在总强度 > 0 时执行双层采样
                [branch]
                if (i.coreAndRaysFlag.a > 0.5h)
                {
                    float2 rayOff  = centeredUV * i.vertAndRayParams.zw;
                    float2 rayOff2 = float2(-rayOff.y, rayOff.x) * 0.9;

                    half rayA = SAMPLE_TEXTURE2D_LOD(_RaysTex, sampler_RaysTex, saturate(rayOff  + 0.5), 0).r * GetOffsetBoundsMask(rayOff);
                    half rayB = SAMPLE_TEXTURE2D_LOD(_RaysTex, sampler_RaysTex, saturate(rayOff2 + 0.5), 0).r * GetOffsetBoundsMask(rayOff2);

                    half2 raysClean   = saturate((half2(rayA, rayB) - cutoff) * invBlack);
                    half rayOuterFade = (half)smoothstep(0.5, 0.125, length(rayOff));
                    half overlapBoost = 1.0h + raysClean.x * raysClean.y * i.streakAndRayInterf.a;

                    accumRGB += (i.raysColAndSubMul.rgb * raysClean.x + i.raysCol2Mul * raysClean.y) * (overlapBoost * rayOuterFade);
                }

                // 5. 统一乘以四边保护遮罩与粒子顶点色（修复了原代码末尾的减号笔误）
                half3 finalRGB = accumRGB * quadEdgeMask * i.color.rgb * i.color.a;

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}