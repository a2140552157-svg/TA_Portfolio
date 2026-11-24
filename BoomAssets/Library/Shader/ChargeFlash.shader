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
        _RaysIntensity         ("体积光总强度(建议0.15~0.5隐约感)", Range(0.0, 2.5)) = 0.35
        _RaysSize              ("体积光范围尺寸", Range(0.3, 2.0)) = 1.05
        _RaysSoftness          ("体积光柔和衰减", Range(0.5, 5.0)) = 1.8
        _RaysRotSpeed          ("体积光双层交错转速", Range(-1.5, 1.5)) = 0.14
        _RaysColor2AngleOffset ("橙光束角度错开(度)", Range(0.0, 360.0)) = 65.0
        _RaysInterference      ("紫橙交汇处提亮(防平淡)", Range(0.0, 1.0)) = 0.5
        _RaysInnerHollow       ("中心留空半径(防白核过曝)", Range(0.0, 0.5)) = 0.08
        _RaysFlickerAmp        ("体积光同频闪烁幅度", Range(0.0, 1.5)) = 1.0

        [Space(10)]
        [Header(Cross Streak)]
        _StreakLength     ("横向光条长度比例", Range(0.1, 1.0)) = 0.92
        _StreakThin       ("横向光条压扁", Range(0.2, 6.0)) = 2.6
        _VertStreakLength ("纵向光条长度比例(0关闭)", Range(0.0, 1.0)) = 0.58
        _VertStreakThin   ("纵向光条压扁", Range(0.2, 6.0)) = 2.0
        _StreakFadeStart  ("光条开始消散位置", Range(0.0, 0.9)) = 0.2
        _StreakFadePower  ("光条消散衰减曲线", Range(0.5, 5.0)) = 2.0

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

                // 逐帧/逐物体预计算常量（nointerpolation 跳过硬件插值）
                nointerpolation float4 invScales1         : TEXCOORD1; // xy: 外圈UV倒数缩放, zw: 横向光条UV倒数缩放
                nointerpolation float4 invScales2         : TEXCOORD2; // xy: 白核UV倒数缩放, zw: 纵向光条UV倒数缩放
                nointerpolation float4 animParams         : TEXCOORD3; // x: horizReach, y: horizFadeStart, z: edgeFadeEnd, w: coreBlurLog2
                nointerpolation float4 vertAndRayParams   : TEXCOORD4; // x: vertReach, y: vertFadeStart, zw: 体积光UV倒数缩放
                nointerpolation float4 rayRotSC           : TEXCOORD5; // xy: Layer1(sin,cos), zw: Layer2(sin,cos)
                nointerpolation half3  outerColMul        : TEXCOORD6;
                nointerpolation half3  streakColMul       : TEXCOORD7;
                nointerpolation half3  vertStreakColMul   : TEXCOORD8;
                nointerpolation half4  coreColAndInvBlack : TEXCOORD9; // rgb: coreColMul, a: invBlackRange
                nointerpolation half3  raysColMul         : TEXCOORD10; // 紫色光束预乘HDR色
                nointerpolation half3  raysCol2Mul        : TEXCOORD11; // 橙色光束预乘HDR色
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
                float _RaysSoftness;
                float _RaysRotSpeed;
                float _RaysColor2AngleOffset;
                float _RaysInterference;
                float _RaysInnerHollow;
                float _RaysFlickerAmp;

                float _StreakLength;
                float _StreakThin;
                float _VertStreakLength;
                float _VertStreakThin;
                float _StreakFadeStart;
                float _StreakFadePower;

                float _Charge;
                float _FlickerSpeed;
                float _FlickerAmp;

                float _EdgeSoftness;
                float _BlackCutoff;
            CBUFFER_END

            half GetUVBoundsMask(float2 uv)
            {
                float2 inBounds = step(0.0, uv) * step(uv, 1.0);
                return (half)(inBounds.x * inBounds.y);
            }

            half SafePow(half val, half power)
            {
                return val > 0.0001h ? pow(val, power) : 0.0h;
            }

            float2 Rotate2D(float2 p, float s, float c)
            {
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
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

                // 仅挂静态 Quad 时开启；挂 ParticleSystem(Billboard) 时请关闭避免双重广告牌
                if (_EnableBillboard > 0.5)
                {
                    float3 scaledOS = i.positionOS.xyz * objScale;
                    float s, c;
                    sincos(radians(_BillboardRoll), s, c);
                    float2 rotatedXY = Rotate2D(scaledOS.xy, s, c);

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

                // 横/纵光条动态长度（保底 0.002 防止 smoothstep(0, 0, x) 除零出 NaN 黑块）
                float reachDyn   = lerp(0.55, 1.0, charge01) * (0.88 + spike * 0.22 + jitter * 0.06);
                float horizReach = max(saturate(_StreakLength * reachDyn), 0.002);
                float vertReach  = max(saturate(_VertStreakLength * reachDyn), 0.002);

                o.animParams = float4(
                    horizReach,
                    horizReach * _StreakFadeStart,
                    1.0 - _EdgeSoftness,
                    _CoreRadialBlur * 1.44269504
                );

                // 体积光与主频同频闪烁（_RaysFlickerAmp 控制跟随幅度）
                float rayFlashMul = max(0.05, lerp(1.0, flashMul, _RaysFlickerAmp));

                // 径向体积光双层反向转速：Layer1 = 紫色光束，Layer2 = 橙色光束（错开角度与缩放形成一束紫一束橙）
                float s1, c1, s2, c2;
                sincos(_Time.y * _RaysRotSpeed, s1, c1);
                sincos(-_Time.y * _RaysRotSpeed * 0.67 + radians(_RaysColor2AngleOffset), s2, c2);
                o.rayRotSC = float4(s1, c1, s2, c2);

                float rayScale = _RaysSize * lerp(0.75, 1.05, charge01) * (0.94 + 0.08 * pulse + spike * dynamicAmp * 0.14 * _RaysFlickerAmp);
                float2 rayScaleVec = float2(rayScale, rayScale) * circularFix;
                o.vertAndRayParams = float4(
                    vertReach,
                    vertReach * _StreakFadeStart,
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

                // 预乘各层 HDR 颜色
                half invBlackRange = (half)(1.0 / max(1.0 - _BlackCutoff, 0.0001));
                half rayCommonMul  = (half)(_RaysIntensity * rayFlashMul * (0.7 + 0.3 * pulse) * (0.7 + 0.55 * _Charge));
                o.outerColMul        = _OuterGlowColor.rgb  * (half)(0.8 + 0.4 * pulse);
                o.streakColMul       = _StreakColor.rgb     * (half)(flashMul * (0.7 + 0.6 * _Charge));
                o.vertStreakColMul   = _VertStreakColor.rgb * (half)(flashMul * (0.65 + 0.55 * _Charge) * step(0.001, _VertStreakLength));
                o.coreColAndInvBlack = half4(_CoreColor.rgb * (half)(flashMul * (0.8 + 0.8 * _Charge)), invBlackRange);
                o.raysColMul         = _RaysColor.rgb  * rayCommonMul;
                o.raysCol2Mul        = _RaysColor2.rgb * rayCommonMul;

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 统一改用 UV 计算边缘保护，彻底兼容任意尺寸面片与 Billboard 旋转
                float2 centeredUV = i.uv - 0.5;
                float2 normUV     = abs(centeredUV) * 2.0;
                float2 edgeFade   = smoothstep(1.0, i.animParams.z, normUV);
                half quadEdgeMask = (half)(edgeFade.x * edgeFade.y);

                half invBlack = i.coreColAndInvBlack.a;
                half cutoff   = (half)_BlackCutoff;

                // 2. 横向 & 纵向光条消散
                half hFade = SafePow((half)smoothstep(i.animParams.x, i.animParams.y, normUV.x), (half)_StreakFadePower);
                half vFade = SafePow((half)smoothstep(i.vertAndRayParams.x, i.vertAndRayParams.y, normUV.y), (half)_StreakFadePower);

                // 3. 基础三层 + 纵向光条 UV
                float2 uvOuter   = centeredUV    * i.invScales1.xy + 0.5;
                float2 uvHStreak = centeredUV    * i.invScales1.zw + 0.5;
                float2 uvVStreak = centeredUV.yx * i.invScales2.zw + 0.5; // 交换XY，复用同一张光条贴图
                float2 coreOff   = centeredUV    * i.invScales2.xy;
                float2 uvCore    = coreOff + 0.5;

                half outerRaw   = SAMPLE_TEXTURE2D(_GlowTex,   sampler_GlowTex,   saturate(uvOuter)).r   * GetUVBoundsMask(uvOuter);
                half hStreakRaw = SAMPLE_TEXTURE2D(_StreakTex, sampler_StreakTex, saturate(uvHStreak)).r * GetUVBoundsMask(uvHStreak);
                half vStreakRaw = SAMPLE_TEXTURE2D(_StreakTex, sampler_StreakTex, saturate(uvVStreak)).r * GetUVBoundsMask(uvVStreak);
                half coreRaw    = SAMPLE_TEXTURE2D(_GlowTex,   sampler_GlowTex,   saturate(uvCore)).r    * GetUVBoundsMask(uvCore);

                half4 clean4 = saturate((half4(outerRaw, hStreakRaw, vStreakRaw, coreRaw) - cutoff) * invBlack);

                float coreDist      = length(coreOff * 2.0);
                half coreRadialSoft = (half)exp2(-coreDist * i.animParams.w);

                half outerMask   = SafePow(clean4.x, (half)_OuterSoftness) * quadEdgeMask;
                half hStreakMask = clean4.y * hFade * quadEdgeMask;
                half vStreakMask = clean4.z * vFade * quadEdgeMask;
                half coreMask    = SafePow(clean4.w, (half)_CoreSoftness) * coreRadialSoft * quadEdgeMask;

                // 4. 径向体积光束层：Layer A（紫光束）与 Layer B（橙光束）各自成束、交错放射
                float2 rayOff = centeredUV * i.vertAndRayParams.zw;
                float2 uvRay1 = Rotate2D(rayOff,        i.rayRotSC.x, i.rayRotSC.y) + 0.5;
                float2 uvRay2 = Rotate2D(rayOff * 0.88, i.rayRotSC.z, i.rayRotSC.w) + 0.5;

                half rayA = SAMPLE_TEXTURE2D(_RaysTex, sampler_RaysTex, saturate(uvRay1)).r * GetUVBoundsMask(uvRay1);
                half rayB = SAMPLE_TEXTURE2D(_RaysTex, sampler_RaysTex, saturate(uvRay2)).r * GetUVBoundsMask(uvRay2);

                half2 raysClean = saturate((half2(rayA, rayB) - cutoff) * invBlack);
                half rayMaskA   = SafePow(raysClean.x, (half)_RaysSoftness);
                half rayMaskB   = SafePow(raysClean.y, (half)_RaysSoftness);

                float rayDist     = length(rayOff * 2.0);
                half rayRadialEnv = (half)(smoothstep(_RaysInnerHollow, _RaysInnerHollow + 0.25, rayDist)
                                         * smoothstep(1.0, 0.25, rayDist)) * quadEdgeMask;

                // 各自保留纯粹的紫束 / 橙束，交叉处按 _RaysInterference 适度提亮
                half overlapBoost = 1.0h + rayMaskA * rayMaskB * (half)(_RaysInterference * 2.0);
                half3 raysRGB     = (i.raysColMul * rayMaskA + i.raysCol2Mul * rayMaskB) * overlapBoost * rayRadialEnv;

                // 5. 最终合成（Additive 下无需末尾 clip）
                half3 finalRGB = (i.outerColMul            * outerMask
                                + i.streakColMul           * hStreakMask
                                + i.vertStreakColMul       * vStreakMask
                                + i.coreColAndInvBlack.rgb * coreMask
                                + raysRGB)
                               * i.color.rgb * i.color.a;

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
