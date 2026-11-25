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
        [HDR] _OuterGlowColor   ("外层光晕颜色", Color) = (0.55, 0.18, 1.5, 1)
        [HDR] _StreakColor      ("横向电光蓝主色", Color) = (0.35, 1.4, 3.2, 1)
        [HDR] _StreakOuterColor ("横向外段色散青绿色", Color) = (0.12, 1.35, 1.65, 1)
        [HDR] _VertStreakColor  ("纵向冰蓝/紫光条颜色", Color) = (0.75, 1.15, 3.2, 1)
        [HDR] _CoreColor        ("中心白核颜色", Color) = (4.0, 4.3, 5.0, 1)
        [HDR] _RaysColor        ("径向体积光颜色A(紫)", Color) = (1.25, 0.32, 2.4, 1)
        [HDR] _RaysColor2       ("径向体积光颜色B(橙)", Color) = (2.6, 0.85, 0.22, 1)

        [Space(10)]
        [Header(Core And Star Pinch)]
        _OuterSize      ("外圈尺寸", Range(0.3, 2.0)) = 1.25
        _OuterSoftness  ("外圈虚化程度", Range(0.5, 6.0)) = 2.4
        _CoreSize       ("白核尺寸", Range(0.2, 2.0)) = 1.0
        _CoreThin       ("白核垂直压扁", Range(0.2, 5.0)) = 1.05
        _CoreSoftness   ("白核虚化程度", Range(0.5, 8.0)) = 3.0
        _CoreRadialBlur ("白核中心羽化", Range(0.0, 6.0)) = 2.8
        _StarPinch      ("中心四角星芒收腰(0正圆 0.5星芒)", Range(0.0, 1.2)) = 0.55

        [Space(10)]
        [Header(Cross Streak And Anamorphic Flare)]
        _StreakLength          ("横向光条长度比例", Range(0.1, 2.0)) = 1.6
        _StreakThin            ("横向光条压扁", Range(0.2, 6.0)) = 2.6
        _VertStreakLength      ("纵向光条长度比例", Range(0.0, 2.0)) = 0.92
        _VertStreakThin        ("纵向光条压扁", Range(0.2, 8.0)) = 5.0
        _StreakFadeStart       ("光条开始消散位置", Range(0.0, 0.9)) = 0.25
        _StreakFadePower       ("光条消散衰减曲线", Range(0.5, 5.0)) = 2.2
        _StreakNeedleIntensity ("十字极细白针芯亮度", Range(0.0, 3.0)) = 1.45
        _StreakNeedleSharpness ("十字针芯锐利度(越高越细)", Range(6.0, 48.0)) = 26.0
        _StreakDispersion      ("横向外段青绿色散强度", Range(0.0, 1.0)) = 0.72

        [Space(10)]
        [Header(Radial Volumetric Rays)]
        _RaysIntensity    ("体积光总强度(设0完全跳过采样)", Range(0.0, 2.5)) = 0.0
        _RaysSize         ("体积光范围尺寸", Range(0.3, 2.0)) = 1.05
        _RaysInterference ("紫橙交汇处提亮(防平淡)", Range(0.0, 1.0)) = 0.5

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
                half3  colorMul    : COLOR; // 已预乘 i.color.a

                // 逐帧/逐物体预计算常量（nointerpolation 跳过硬件插值，紧缩打包减少插值寄存器）
                nointerpolation float4 invScales1         : TEXCOORD1;  // xy: 外圈UV倒数缩放, zw: 横向光条UV倒数缩放
                nointerpolation float4 invScales2         : TEXCOORD2;  // xy: 白核UV倒数缩放, zw: 纵向光条UV倒数缩放
                nointerpolation float4 animParams         : TEXCOORD3;  // x: horizReach, y: horizFadeStart, z: edgeFadeEnd, w: coreBlurLog2_x2
                nointerpolation float4 vertAndRayParams   : TEXCOORD4;  // x: vertReach, y: vertFadeStart, zw: 体积光UV倒数缩放
                nointerpolation half4  outerAndInvBlack   : TEXCOORD5;  // rgb: outerColMul, a: invBlackRange
                nointerpolation half4  streakAndRayInterf : TEXCOORD6;  // rgb: streakColMul, a: _RaysInterference * 2.0
                nointerpolation half4  vertStreakAndFlag  : TEXCOORD7;  // rgb: vertStreakColMul, a: 是否启用纵向光条(0/1)
                nointerpolation half4  coreAndRaysFlag    : TEXCOORD8;  // rgb: coreColMul, a: 是否启用体积光(0/1)
                nointerpolation half4  raysAndNeedle      : TEXCOORD9;  // rgb: raysColMul, a: needleSharpness
                nointerpolation half4  rays2AndPinch      : TEXCOORD10; // rgb: raysCol2Mul, a: starPinchMul
                nointerpolation half4  outerStreakAndCore : TEXCOORD11; // rgb: streakOuterColMul, a: needleEnergyMul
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
                half4 _StreakOuterColor;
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
                float _StarPinch;

                float _RaysIntensity;
                float _RaysSize;
                float _RaysInterference;

                float _StreakLength;
                float _StreakThin;
                float _VertStreakLength;
                float _VertStreakThin;
                float _StreakFadeStart;
                float _StreakFadePower;
                float _StreakNeedleIntensity;
                float _StreakNeedleSharpness;
                float _StreakDispersion;

                float _Charge;
                float _FlickerSpeed;
                float _FlickerAmp;

                float _EdgeSoftness;
                float _BlackCutoff;
            CBUFFER_END

            // 基于中心偏移量的越界检测：offset ∈ [-0.5, 0.5] 等价于 uv ∈ [0, 1]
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
                o.uv       = i.uv;
                o.colorMul = i.color.rgb * i.color.a;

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

                // 横/纵光条动态长度（严格保证 fadeStart < reach，杜绝 smoothstep 除零或反序）
                float reachDyn       = lerp(0.55, 1.0, charge01) * (0.88 + spike * 0.22 + jitter * 0.06);
                float horizReach     = max(saturate(_StreakLength * reachDyn), 0.002);
                float vertReach      = max(saturate(_VertStreakLength * reachDyn), 0.002);
                float horizFadeStart = min(horizReach * _StreakFadeStart, horizReach - 0.001);
                float vertFadeStart  = min(vertReach * _StreakFadeStart,  vertReach  - 0.001);

                // w 分量预乘 2.0 * log2(e)，片元直接用核心距离省去乘法
                o.animParams = float4(
                    horizReach,
                    horizFadeStart,
                    min(1.0 - _EdgeSoftness, 0.999),
                    _CoreRadialBlur * 2.88539008
                );

                // 径向体积光缩放（与主频同步呼吸）
                float rayScale = _RaysSize * lerp(0.75, 1.05, charge01) * (0.94 + 0.08 * pulse + spike * dynamicAmp * 0.14);
                float2 rayScaleVec = float2(rayScale, rayScale) * circularFix;
                o.vertAndRayParams = float4(
                    vertReach,
                    vertFadeStart,
                    1.0 / max(rayScaleVec, 0.001)
                );

                // 各层 UV 倒数缩放
                float outerScale    = _OuterSize * lerp(0.75, 1.0, charge01) * (0.95 + 0.08 * pulse);
                float hStreakScaleX = max(horizReach, 0.05) * 1.35;
                float hStreakScaleY = (1.0 / max(_StreakThin, 0.01)) * (0.85 + spike * 0.35);
                float vStreakScaleX = max(vertReach, 0.05) * 1.35;
                float vStreakScaleY = (1.0 / max(_VertStreakThin, 0.01)) * (0.85 + spike * 0.28);
                float coreScale     = _CoreSize * lerp(0.35, 0.68, charge01) * (0.92 + spike * 0.22 + jitter * 0.06);

                float2 outerScaleVec   = float2(outerScale, outerScale) * circularFix;
                float2 hStreakScaleVec = float2(hStreakScaleX, hStreakScaleY);
                float2 vStreakScaleVec = float2(vStreakScaleX, vStreakScaleY);
                float2 coreScaleVec    = float2(coreScale, coreScale / max(_CoreThin, 0.01)) * circularFix;

                o.invScales1 = 1.0 / max(float4(outerScaleVec, hStreakScaleVec), 0.001);
                o.invScales2 = 1.0 / max(float4(coreScaleVec,  vStreakScaleVec), 0.001);

                // 预乘各层 HDR 颜色并打包功能启用标记
                half invBlackRange = (half)(1.0 / max(1.0 - _BlackCutoff, 0.0001));
                half hasVertStreak = (half)step(0.001, _VertStreakLength);
                half hasRays       = (half)step(0.001, _RaysIntensity);
                half streakEnergy  = (half)(flashMul * (0.7 + 0.6 * _Charge));
                half rayCommonMul  = (half)(_RaysIntensity * flashMul * (0.7 + 0.3 * pulse) * (0.7 + 0.55 * _Charge));

                o.outerAndInvBlack   = half4(_OuterGlowColor.rgb  * (half)(0.8 + 0.4 * pulse), invBlackRange);
                o.streakAndRayInterf = half4(_StreakColor.rgb     * streakEnergy, (half)(_RaysInterference * 2.0));
                o.vertStreakAndFlag  = half4(_VertStreakColor.rgb * (half)(flashMul * (0.65 + 0.55 * _Charge)) * hasVertStreak, hasVertStreak);
                o.coreAndRaysFlag    = half4(_CoreColor.rgb       * (half)(flashMul * (0.8 + 0.8 * _Charge)), hasRays);
                o.raysAndNeedle      = half4(_RaysColor.rgb       * rayCommonMul, (half)_StreakNeedleSharpness);
                o.rays2AndPinch      = half4(_RaysColor2.rgb      * rayCommonMul, (half)(_StarPinch * 8.0));
                o.outerStreakAndCore = half4(_StreakOuterColor.rgb * streakEnergy, (half)(_StreakNeedleIntensity * flashMul * (0.75 + 0.55 * _Charge)));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. UV 四边保护遮罩 + 前置剔除（使用严格递增 smoothstep 保证跨平台一致）
                float2 centeredUV = i.uv - 0.5;
                float2 normUV     = abs(centeredUV) * 2.0;
                float2 edgeFade   = 1.0 - smoothstep(i.animParams.z, 1.0, normUV);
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

                // 中心四角菱形星芒收腰：沿十字轴线 |x*y|=0 自然延伸，沿 45° 对角线柔和内收
                float coreDist       = length(coreOff) + abs(coreOff.x * coreOff.y) * (float)i.rays2AndPinch.a;
                half  coreRadialSoft = (half)exp2(-coreDist * i.animParams.w);

                half outerMask = SafePow(cleanBase.x, (half)_OuterSoftness);
                half coreMask  = SafePow(cleanBase.z, (half)_CoreSoftness) * coreRadialSoft;

                // 横向光条：柔和电光蓝→外段青绿色散光晕 + 极细白针芯
                half  hFade       = SafePow((half)(1.0 - smoothstep(i.animParams.y, i.animParams.x, normUV.x)), (half)_StreakFadePower);
                half  hStreakMask = cleanBase.y * hFade;
                half  hOuterBlend = smoothstep(0.18h, 0.78h, (half)normUV.x) * (half)_StreakDispersion;
                half3 hHaloCol    = lerp(i.streakAndRayInterf.rgb, i.outerStreakAndCore.rgb, hOuterBlend);

                half  needleSharp = i.raysAndNeedle.a;
                half  hNeedle     = exp2(-abs((half)hStreakOff.y) * needleSharp) * saturate(cleanBase.y * 1.6h) * hFade;

                half3 accumRGB = i.outerAndInvBlack.rgb * outerMask
                               + hHaloCol               * hStreakMask
                               + i.coreAndRaysFlag.rgb  * coreMask;

                // 3. 纵向光条：柔光晕 + 极细白针芯（仅在长度 > 0 时执行）
                half vNeedle = 0.0h;
                [branch]
                if (i.vertStreakAndFlag.a > 0.5h)
                {
                    float2 vStreakOff = centeredUV.yx * i.invScales2.zw;
                    half vStreakRaw   = SAMPLE_TEXTURE2D_LOD(_StreakTex, sampler_StreakTex, saturate(vStreakOff + 0.5), 0).r * GetOffsetBoundsMask(vStreakOff);
                    half vClean       = saturate((vStreakRaw - cutoff) * invBlack);
                    half vFade        = SafePow((half)(1.0 - smoothstep(i.vertAndRayParams.y, i.vertAndRayParams.x, normUV.y)), (half)_StreakFadePower);

                    vNeedle    = exp2(-abs((half)vStreakOff.y) * (needleSharp * 1.15h)) * saturate(vClean * 1.6h) * vFade;
                    accumRGB  += i.vertStreakAndFlag.rgb * (vClean * vFade);
                }

                // 合并横/纵极细纯白针芯（交汇处自然形成锐利过曝白点，外段微微带冰青光泽防死白）
                half  needleUnion = max(hNeedle, vNeedle) + (hNeedle * vNeedle) * 0.65h;
                half3 needleTint  = lerp(half3(1.0h, 1.0h, 1.0h), half3(0.82h, 0.96h, 1.0h), hOuterBlend);
                accumRGB         += needleTint * (needleUnion * i.outerStreakAndCore.a);

                // 4. 径向体积光束：仅在总强度 > 0 时执行双层采样（设 0 零开销跳过）
                [branch]
                if (i.coreAndRaysFlag.a > 0.5h)
                {
                    float2 rayOff  = centeredUV * i.vertAndRayParams.zw;
                    float2 rayOff2 = float2(-rayOff.y, rayOff.x) * 0.9;

                    half rayA = SAMPLE_TEXTURE2D_LOD(_RaysTex, sampler_RaysTex, saturate(rayOff  + 0.5), 0).r * GetOffsetBoundsMask(rayOff);
                    half rayB = SAMPLE_TEXTURE2D_LOD(_RaysTex, sampler_RaysTex, saturate(rayOff2 + 0.5), 0).r * GetOffsetBoundsMask(rayOff2);

                    half2 raysClean   = saturate((half2(rayA, rayB) - cutoff) * invBlack);
                    half rayOuterFade = (half)(1.0 - smoothstep(0.125, 0.5, length(rayOff)));
                    half overlapBoost = 1.0h + raysClean.x * raysClean.y * i.streakAndRayInterf.a;

                    accumRGB += (i.raysAndNeedle.rgb * raysClean.x + i.rays2AndPinch.rgb * raysClean.y) * (overlapBoost * rayOuterFade);
                }

                // 5. 统一乘以四边保护遮罩与预乘粒子顶点色
                half3 finalRGB = accumRGB * (quadEdgeMask * i.colorMul);

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}