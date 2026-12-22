Shader "Hidden/Custom/URP/BurstImpactPostProcess"
{
    Properties
    {
        [NoScaleOffset] _ScratchTex ("Directional Scratch Noise", 2D) = "gray" {}
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        // =========================================================================
        // 公共顶点与 Blit 坐标工具（8 个 Pass 共享）：
        // - 在 3 个顶点内完成 _BlitScaleBias 逆映射与安全采样边界计算（自动兼容 DX11 Y 翻转）
        // - 片元彻底消除每像素 abs / rcp(safeScale) 以及模糊/色散循环内的重复乘加
        // =========================================================================
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        struct BurstVaryings
        {
            float4 positionCS                    : SV_POSITION;
            float2 blitUV                        : TEXCOORD0; // 原生 Blit UV（直通采样零开销）
            float2 vpUV                          : TEXCOORD1; // 标准 [0,1] 视口 UV（顶点算好，片元零 rcp）
            nointerpolation float4 blitScaleBias : TEXCOORD2; // xy: safeScale, zw: _BlitScaleBias.zw
            nointerpolation float4 uvBounds      : TEXCOORD3; // xy: clampMin, zw: clampMax
            UNITY_VERTEX_OUTPUT_STEREO
        };

        BurstVaryings BurstVert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings baseOut = Vert(input);

            BurstVaryings o;
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionCS = baseOut.positionCS;
            o.blitUV     = baseOut.texcoord;

            float2 sbScale   = _BlitScaleBias.xy;
            float2 safeScale = (abs(sbScale) > 1e-5) ? sbScale : float2(1.0, 1.0);
            o.vpUV           = (baseOut.texcoord - _BlitScaleBias.zw) * rcp(safeScale);
            o.blitScaleBias  = float4(safeScale, _BlitScaleBias.zw);

            float2 b0 = 0.001 * safeScale + _BlitScaleBias.zw;
            float2 b1 = 0.999 * safeScale + _BlitScaleBias.zw;
            o.uvBounds = float4(min(b0, b1), max(b0, b1));
            return o;
        }

        float4 _BHMain;          // x: masterInt, y: aspect, z: centerUV.x, w: centerUV.y
        float4 _BHMotion;        // x: shakeUV.x, y: shakeUV.y, z: lensPunch(signed), w: radialBlurAmt
        float4 _BHProtect;       // x: invProtectSoft, y: -protectR*invProtectSoft, z: chromSplitAmt, w: grainSeed
        float4 _BHVignette;      // x: vignetteStrength, y: invVignetteSpan, z: -vignetteStart*invVignetteSpan, w: contrastBoost
        float4 _BHFlash;         // x: warmWashAmt, y: coreGlowBoost, z: anamorphicFlareAmt, w: filmGrainAmt
        float4 _BHHeat;          // x: heatHazeAmt, y: heatWaveFreq, z: heatTimePhase, w: heatLocalFocus
        float4 _BHTear;          // x: tearStrength*masterInt, y: angularTile(int), z: tearSharpness(0..1), w: useScratchTex(0/1)
        float4 _BHTearUV;        // x: radialTiling, y: jitterU, z: jitterV, w: unused
        half4  _BHGradeMul;      // rgb: exposureMul * lerp(1, warmColorLinear, warmTintMix)
        half4  _BHVignetteColor; // rgb: 深紫黑暗角压暗底色
        half4  _BHWarmColor;     // rgb: 暖金大气漫射色

        float2 HeatUV(float2 baseBlitUV, float2 deltaCorr, float r2, float2 blitScale, float amount)
        {
            [branch]
            if (amount > 0.0001)
            {
                float freq      = _BHHeat.y;
                float phase     = _BHHeat.z;
                float wave1     = sin(deltaCorr.y * freq - phase + sin(deltaCorr.x * (freq * 0.55) + phase * 0.43) * 1.4);
                float wave2     = cos(deltaCorr.x * (freq * 1.35) + deltaCorr.y * (freq * 0.65) - phase * 1.37);
                float localHeat = lerp(1.0, 0.35 + 1.15 * exp2(-r2 * 1.8), _BHHeat.w);
                float2 hazeOff  = float2(wave1 * 0.65 + wave2 * 0.35, (wave2 - wave1) * 0.45) * (amount * localHeat);
                baseBlitUV     += hazeOff * blitScale;
            }

            return baseBlitUV;
        }
        ENDHLSL

        // =========================================================================
        // Pass 0: 冲击帧黑白高反差 + Directional Scratch 锯齿拉丝扭曲
        // =========================================================================
        Pass
        {
            Name "BurstImpactPostProcess"

            HLSLPROGRAM
            #pragma vertex VertImpact
            #pragma fragment Frag

            TEXTURE2D(_ScratchTex);
            SAMPLER(sampler_BurstImpact_Linear_Clamp);
            SAMPLER(sampler_BurstImpact_Linear_Repeat);

            // 全部帧级常量已在 CPU (BurstImpactRendererFeature) 预乘并打包，零每像素重复计算
            float4 _ImpactMain;    // x: masterIntensity, y: warpActiveFlag(warpInt), z: centerUV.x, w: centerUV.y
            float4 _WarpParams;    // x: radialWarp*warpInt, y: beamJagged*warpInt, z: angularTile(int), w: radialTiling
            float4 _WarpExtra;     // x: spikeSharpness, y: planarMix, z: invInnerSoft, w: -innerProtectR*invInnerSoft
            float4 _MotionParams;  // x: radialBlur*warpInt, y: stepJitterU, z: stepJitterV, w: useScratchTex(0/1)
            float4 _ColorParams;   // x: desaturate, y: contrast*exposure(gradeScale), z: pivot*(1-contrast)*exposure(gradeBias), w: aspect
            float4 _FlashParams;   // x: invertFlash, y: coreFlashBoost, z: chromSplit*warpInt, w: invAspect
            half4  _ImpactTint;

            struct ImpactVaryings
            {
                float4 positionCS                    : SV_POSITION;
                float2 blitUV                        : TEXCOORD0;
                float2 vpUV                          : TEXCOORD1;
                float4 deltaAndCorr                  : TEXCOORD2; // xy: vpUV - centerUV, zw: aspect 校正偏移（线性量顶点预计算）
                nointerpolation float4 blitScaleBias : TEXCOORD3;
                nointerpolation float4 uvBounds      : TEXCOORD4;
                nointerpolation float4 procPeriods   : TEXCOORD5; // x: p1, y: rcp(p1), z: p2, w: rcp(p2)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            ImpactVaryings VertImpact(Attributes input)
            {
                BurstVaryings b = BurstVert(input);
                ImpactVaryings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS    = b.positionCS;
                o.blitUV        = b.blitUV;
                o.vpUV          = b.vpUV;
                float2 delta    = b.vpUV - _ImpactMain.zw;
                o.deltaAndCorr  = float4(delta, delta.x * _ColorParams.w, delta.y);
                o.blitScaleBias = b.blitScaleBias;
                o.uvBounds      = b.uvBounds;
                float p1        = max(_WarpParams.z * 64.0, 1.0);
                float p2        = max(_WarpParams.z * 144.0, 1.0);
                o.procPeriods   = float4(p1, rcp(p1), p2, rcp(p2));
                return o;
            }

            // 纯 ALU 哈希（零 sin/cos，用于无贴图回退的各向异性拉丝噪声）
            float ScratchHash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // 周期无缝各向异性拉丝噪声（预乘倒数消除每像素浮点除法）
            float ProceduralScratchOctave(float2 uv, float freqU, float freqV, float periodV, float invPeriodV)
            {
                float2 p  = float2(uv.x * freqU, uv.y * freqV);
                float2 i0 = floor(p);
                float2 f  = p - i0;
                float2 u  = f * f * (3.0 - 2.0 * f);

                float y0 = i0.y - periodV * floor(i0.y * invPeriodV);
                float y1 = (i0.y + 1.0) - periodV * floor((i0.y + 1.0) * invPeriodV);

                float a = ScratchHash21(float2(i0.x,       y0));
                float b = ScratchHash21(float2(i0.x + 1.0, y0));
                float c = ScratchHash21(float2(i0.x,       y1));
                float d = ScratchHash21(float2(i0.x + 1.0, y1));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float SampleScratch(float2 uv, float4 procPeriods)
            {
                [branch]
                if (_MotionParams.w > 0.5)
                {
                    return SAMPLE_TEXTURE2D_LOD(_ScratchTex, sampler_BurstImpact_Linear_Repeat, uv, 0).r;
                }
                else
                {
                    return ProceduralScratchOctave(uv, 7.0, 64.0, procPeriods.x, procPeriods.y) * 0.65
                         + ProceduralScratchOctave(uv, 17.0, 144.0, procPeriods.z, procPeriods.w) * 0.35;
                }
            }

            float ShapeSpike(float rawNoise, float sharpness)
            {
                float s = rawNoise * 2.0 - 1.0;
                return sign(s) * pow(max(abs(s), 0.0001), sharpness);
            }

            half4 Frag(ImpactVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float  masterInt = _ImpactMain.x;
                float  warpInt   = _ImpactMain.y;
                float2 vpUV      = input.vpUV;
                float4 sb        = input.blitScaleBias;
                float2 uvMin     = input.uvBounds.xy;
                float2 uvMax     = input.uvBounds.zw;

                // 1. 直接复用顶点线性插值后的 delta 与 deltaCorr
                float2 delta     = input.deltaAndCorr.xy;
                float2 deltaCorr = input.deltaAndCorr.zw;
                float  r2        = dot(deltaCorr, deltaCorr);

                // 2. 仅当扭曲 / 模糊 / 色散实际开启时才计算 rsqrt 与 atan2（纯黑白冲击帧直接走极速路径）
                float2 warpedVpUV = vpUV;
                float2 dirUV      = 0.0;
                float  r          = 0.0;
                float  centerMask = 0.0;

                bool needRadialOps = (warpInt > 0.0005) && ((_WarpParams.x + _WarpParams.y + _MotionParams.x + _FlashParams.z) > 0.0001);
                [branch]
                if (needRadialOps)
                {
                    float invR = rsqrt(max(r2, 1e-6));
                    r          = r2 * invR;
                    // 代数化简：(deltaCorr.x * invR) * invAspect == delta.x * invR，省去多余乘除
                    dirUV      = delta * invR;

                    float tProtect = saturate(r * _WarpExtra.z + _WarpExtra.w);
                    centerMask     = tProtect * tProtect * (3.0 - 2.0 * tProtect);

                    [branch]
                    if (centerMask > 0.0005 && (_WarpParams.x + _WarpParams.y) > 0.0001)
                    {
                        float2 dirCorr     = deltaCorr * invR;
                        float  angle01     = atan2(dirCorr.y, dirCorr.x) * 0.15915494 + 0.5;
                        float  angularTile = _WarpParams.z;
                        float  radialTile  = _WarpParams.w;
                        float  sharpness   = _WarpExtra.x;
                        float2 jitter      = _MotionParams.yz;

                        // 复用公共极坐标噪声分量，避免径向撕裂与侧边锯齿各算一遍
                        float angCoord = angle01 * angularTile + jitter.y;
                        float radBase  = r * radialTile;

                        float2 totalOffset = 0.0;

                        // (A) 径向主撕裂（已由 CPU 预乘 warpInt）
                        if (_WarpParams.x > 0.0001)
                        {
                            float2 radNoiseUV = float2(radBase + jitter.x, angCoord);
                            float  sRad       = ShapeSpike(SampleScratch(radNoiseUV, input.procPeriods), sharpness);
                            float2 radOffset  = dirUV * sRad;

                            float planarMix = _WarpExtra.y;
                            [branch]
                            if (planarMix > 0.001)
                            {
                                float2 planarUV = float2(vpUV.x * (radialTile * 1.4) + jitter.x, vpUV.y * (angularTile * 1.5) + jitter.y);
                                float  sPlanar  = ShapeSpike(SampleScratch(planarUV, input.procPeriods), sharpness);
                                radOffset = lerp(radOffset, float2(sPlanar, 0.0), planarMix);
                            }

                            totalOffset += radOffset * _WarpParams.x;
                        }

                        // (B) 光束侧边切向锯齿（已由 CPU 预乘 warpInt）
                        if (_WarpParams.y > 0.0001)
                        {
                            float2 tangentUV   = float2(-dirCorr.y * _FlashParams.w, dirCorr.x);
                            float2 edgeNoiseUV = float2(angCoord, radBase * 2.2 + jitter.x);
                            float  sEdge       = ShapeSpike(SampleScratch(edgeNoiseUV, input.procPeriods), sharpness);
                            totalOffset       += tangentUV * (sEdge * _WarpParams.y * saturate(r * 1.8));
                        }

                        warpedVpUV = vpUV + totalOffset * centerMask;
                    }
                }

                // 3. 一次性转换至 Blit 空间并缓存 dirBlit，供模糊与色散共享
                float2 baseBlitUV = warpedVpUV * sb.xy + sb.zw;
                half3  col        = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV, uvMin, uvMax)).rgb;

                float blurAmt  = _MotionParams.x * centerMask;
                float chromAmt = _FlashParams.z * centerMask;
                float2 dirBlit = (blurAmt > 0.0005 || chromAmt > 0.0002) ? (dirUV * sb.xy) : 0.0;

                [branch]
                if (blurAmt > 0.0005)
                {
                    float2 stepBlit = dirBlit * (blurAmt * min(r, 1.2));
                    float2 s1       = stepBlit * 0.35;
                    float2 s2       = stepBlit * 0.75;
                    half3  c1       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV - s1, uvMin, uvMax)).rgb;
                    half3  c2       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV - s2, uvMin, uvMax)).rgb;
                    half3  c3       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV + s1, uvMin, uvMax)).rgb;
                    half3  c4       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV + s2, uvMin, uvMax)).rgb;
                    col = col * 0.44h + (c1 + c3) * 0.18h + (c2 + c4) * 0.10h;
                }

                [branch]
                if (chromAmt > 0.0002)
                {
                    float2 cOffBlit = dirBlit * chromAmt;
                    half   rCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV + cOffBlit, uvMin, uvMax)).r;
                    half   bCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstImpact_Linear_Clamp, clamp(baseBlitUV - cOffBlit, uvMin, uvMax)).b;
                    col.r = lerp(col.r, rCh, 0.75h);
                    col.b = lerp(col.b, bCh, 0.75h);
                }

                // 4. 冲击帧黑白高反差调色（对比度与曝光已由 CPU 代数合并为单次 FMA）
                half3 origCol = col;
                half  luma    = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
                half3 graded  = lerp(col, luma.xxx, (half)_ColorParams.x);
                graded        = max(0.0h, graded * (half)_ColorParams.y + (half)_ColorParams.z);

                if (_FlashParams.y > 0.001)
                {
                    graded += exp2((half)(-r2 * 5.5)) * (half)_FlashParams.y;
                }

                graded *= _ImpactTint.rgb;

                half invAmt = (half)_FlashParams.x;
                if (invAmt > 0.001h)
                {
                    graded = lerp(graded, saturate(1.0h - saturate(graded)), invAmt);
                }

                return half4(lerp(origCol, graded, (half)masterInt), 1.0h);
            }
            ENDHLSL
        }

        // =========================================================================
        // Pass 1: 黑洞爆发镜头后处理（零贴图、零 atan2/sin/cos/pow 极速单 Pass）
        // - 屏幕空间高频微震 + 二段式镜头广角脉冲（微吸 -> 爆推）
        // - 外圈 5-Tap 径向动态速度模糊 + 边缘 RGB 径向色散
        // - 动态深暗角压迫 + 曝光过曝冲击 + 暖金大气漫射
        // =========================================================================
        Pass
        {
            Name "BurstBlackHolePostProcess"

            HLSLPROGRAM
            #pragma vertex VertBlackHole
            #pragma fragment FragBlackHole

            TEXTURE2D(_BHScratchTex);
            SAMPLER(sampler_BurstBH_Linear_Clamp);
            SAMPLER(sampler_BurstBH_Linear_Repeat);

            // 全部帧级曲线、保护圈/暗角偏置与曝光染色均由 CPU 预计算并打包，片元零冗余乘除
            struct BlackHoleVaryings
            {
                float4 positionCS                    : SV_POSITION;
                float4 deltaCorrAndBlit              : TEXCOORD0; // xy: deltaCorr, zw: deltaBlit（全在顶点线性变换，零片元乘加）
                nointerpolation float4 uvBounds      : TEXCOORD1;
                nointerpolation float4 centerAndSec  : TEXCOORD2; // xy: centerBlitUV, z: s1, w: rcp(s1)
                nointerpolation float2 blitScale     : TEXCOORD3; // xy: safeScale（供热浪畸变精准转换至 Blit 空间并兼容 DX11 Y 翻转）
                UNITY_VERTEX_OUTPUT_STEREO
            };

            BlackHoleVaryings VertBlackHole(Attributes input)
            {
                BurstVaryings b = BurstVert(input);
                BlackHoleVaryings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS       = b.positionCS;
                float2 delta       = (b.vpUV + _BHMotion.xy) - _BHMain.zw;
                float2 deltaCorr   = float2(delta.x * _BHMain.y, delta.y);
                float2 deltaBlit   = delta * b.blitScaleBias.xy;
                o.deltaCorrAndBlit = float4(deltaCorr, deltaBlit);
                o.uvBounds         = b.uvBounds;
                float2 centerBlit  = _BHMain.zw * b.blitScaleBias.xy + b.blitScaleBias.zw;
                float s1           = max(_BHTear.y * 8.0, 8.0);
                o.centerAndSec     = float4(centerBlit, s1, rcp(s1));
                o.blitScale        = b.blitScaleBias.xy;
                return o;
            }

            // 极速 1D 哈希与周期角向噪声（仅在未绑贴图时回退，预传倒数去除法）
            float BHTearHash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float BHProceduralTear1D(float ang01, float sectors, float invSectors, float jitter)
            {
                float x  = ang01 * sectors;
                float i0 = floor(x);
                float f  = x - i0;
                float u  = f * f * (3.0 - 2.0 * f);
                float p0 = i0 - sectors * floor(i0 * invSectors);
                float p1 = (i0 + 1.0) - sectors * floor((i0 + 1.0) * invSectors);
                float j  = jitter * 53.0;
                return lerp(BHTearHash11(p0 + j), BHTearHash11(p1 + j), u);
            }

            half4 FragBlackHole(BlackHoleVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uvMin      = input.uvBounds.xy;
                float2 uvMax      = input.uvBounds.zw;
                float2 deltaCorr  = input.deltaCorrAndBlit.xy;
                float2 deltaBlit  = input.deltaCorrAndBlit.zw;
                float2 centerBlit = input.centerAndSec.xy;

                // 1. 屏幕空间高频微震 + 广角脉冲已由顶点直接变换至 Blit 空间，零多余 sb 乘加
                float  r2         = dot(deltaCorr, deltaCorr);
                float2 baseBlitUV = centerBlit + deltaBlit * (1.0 - _BHMotion.z * min(r2, 1.6));

                baseBlitUV = HeatUV(baseBlitUV, deltaCorr, r2, input.blitScale, _BHHeat.x);

                // 2. 单次 rsqrt；仅在爆心保护圈外执行极速径向撕裂、5-Tap 模糊与 RGB 色散
                float invR      = rsqrt(max(r2, 1e-6));
                float r         = r2 * invR;
                float tProt     = saturate(r * _BHProtect.x + _BHProtect.y);
                float outerMask = tProt * tProt * (3.0 - 2.0 * tProt);

                half3 col;
                [branch]
                if (outerMask > 0.0005)
                {
                    // deltaBlit == delta * sb.xy，直接复用零额外缩放乘
                    float2 scaledBlitDir = deltaBlit * min(1.0, 1.35 * invR);
                    float  tearBlurScale = 1.0;

                    // 2.5 方案 A 极速径向撕裂：菱形角（零 atan2）+ 单次 L1 贴图采样（无图自动纯 ALU）+ 零 pow 尖刺
                    float tearAmt = _BHTear.x * outerMask;
                    [branch]
                    if (tearAmt > 0.0002)
                    {
                        float p     = deltaCorr.x * rcp(abs(deltaCorr.x) + abs(deltaCorr.y) + 1e-5);
                        float ang01 = (deltaCorr.y < 0.0) ? (0.75 + p * 0.25) : (0.25 - p * 0.25);

                        float rawN;
                        [branch]
                        if (_BHTear.w > 0.5)
                        {
                            float2 tearUV = float2(r * _BHTearUV.x + _BHTearUV.y, ang01 * _BHTear.y + _BHTearUV.z);
                            rawN = SAMPLE_TEXTURE2D_LOD(_BHScratchTex, sampler_BurstBH_Linear_Repeat, tearUV, 0).r;
                        }
                        else
                        {
                            float s1    = input.centerAndSec.z;
                            float invS1 = input.centerAndSec.w;
                            rawN = BHProceduralTear1D(ang01, s1, invS1, _BHTearUV.y) * 0.62
                                 + BHProceduralTear1D(ang01 + 0.37, s1 * 2.0, invS1 * 0.5, _BHTearUV.z) * 0.38;
                        }

                        float s     = rawN * 2.0 - 1.0;
                        float absS  = abs(s);
                        float spike = s * lerp(1.0, absS, _BHTear.z);

                        // 同步撕开主采样与模糊/色散基准坐标，并用尖刺强度顺手调制现有模糊步长（零新增主纹理采样）
                        baseBlitUV   += scaledBlitDir * (tearAmt * spike);
                        tearBlurScale = 1.0 + absS * 0.65;
                    }

                    // 3. 主采样 + 外圈 5-Tap 径向动态速度模糊 + 外圈 RGB 色散（循环内零 safeScale 乘加）
                    col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV, uvMin, uvMax)).rgb;

                    float blurAmt = _BHMotion.w * outerMask * tearBlurScale;
                    [branch]
                    if (blurAmt > 0.0005)
                    {
                        float2 stepBlit = scaledBlitDir * blurAmt;
                        half3  b1       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV - stepBlit * 0.25, uvMin, uvMax)).rgb;
                        half3  b2       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV - stepBlit * 0.52, uvMin, uvMax)).rgb;
                        half3  b3       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV - stepBlit * 0.82, uvMin, uvMax)).rgb;
                        half3  b4       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV + stepBlit * 0.30, uvMin, uvMax)).rgb;
                        col = col * 0.34h + b1 * 0.23h + b2 * 0.18h + b3 * 0.13h + b4 * 0.12h;
                    }

                    float chromAmt = _BHProtect.z * outerMask;
                    [branch]
                    if (chromAmt > 0.0002)
                    {
                        float2 cOffBlit = scaledBlitDir * chromAmt;
                        half   rCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV + cOffBlit, uvMin, uvMax)).r;
                        half   bCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV - cOffBlit, uvMin, uvMax)).b;
                        col.r = lerp(col.r, rCh, 0.80h);
                        col.b = lerp(col.b, bCh, 0.80h);
                    }
                }
                else
                {
                    col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstBH_Linear_Clamp, clamp(baseBlitUV, uvMin, uvMax)).rgb;
                }

                // 4. 动态暗角压迫（单条 mad 算羽化因子）
                if (_BHVignette.x > 0.001)
                {
                    float vT   = saturate(r * _BHVignette.y + _BHVignette.z);
                    half  vigM = (half)(vT * vT * (3.0 - 2.0 * vT)) * (half)_BHVignette.x;
                    col = lerp(col, col * _BHVignetteColor.rgb, vigM);
                }

                // 5. 曝光与暖金染色已由 CPU 合并为单次 _BHGradeMul 乘法；可选灼烧对比度收紧
                col *= _BHGradeMul.rgb;

                if (_BHVignette.w > 0.001)
                {
                    half cAmt = (half)_BHVignette.w;
                    col = max(0.0h, (col - 0.24h) * (1.0h + cAmt) + 0.24h);
                }

                // 大气漫射、爆心溢光与横向电影炫光合并为单次 _BHWarmColor 叠加（共享中心 deltaCorr）
                half warmAdd = 0.0h;
                if (_BHFlash.x > 0.001)
                {
                    warmAdd += saturate(1.15h - (half)(r * 0.55)) * (half)_BHFlash.x;
                }
                if (_BHFlash.y > 0.001)
                {
                    warmAdd += exp2((half)(-r2 * 4.2)) * (half)_BHFlash.y;
                }
                if (_BHFlash.z > 0.0005)
                {
                    float ax = abs(deltaCorr.x);
                    float ay = abs(deltaCorr.y);
                    half streak = exp2((half)(-ay * 26.0 - ax * ax * 2.2)) * 0.72h
                                + exp2((half)(-ay * ay * 75.0 - ax * 1.6)) * 0.48h;
                    warmAdd += streak * (half)_BHFlash.z;
                }
                col += _BHWarmColor.rgb * warmAdd;

                // 6. 可选高温胶片颗粒（零贴图纯 ALU 哈希，高光过曝区自动衰减）
                if (_BHFlash.w > 0.0005)
                {
                    float2 gPos  = input.positionCS.xy + _BHProtect.w;
                    float3 g3    = frac(float3(gPos.xyx) * 0.1031);
                    g3          += dot(g3, g3.yzx + 33.33);
                    half   gn    = (half)(frac((g3.x + g3.y) * g3.z) * 2.0 - 1.0);
                    half   luma  = dot(col, half3(0.2126h, 0.7152h, 0.0722h));
                    half   gMask = saturate(1.15h - luma * 0.65h);
                    col += gn * (half)_BHFlash.w * gMask;
                }

                return half4(max(col, 0.0h), 1.0h);
            }
            ENDHLSL
        }

        // =========================================================================
        // Pass 2: 爆发前纯背景空间坍缩几何扭曲（BeforeRenderingTransparents，绝不扭弯透明特效层）
        // - 仅做中心 C² 紧支集引力拉扯 + 局部微旋 + 向心引力波纹，每像素仅 1 次贴图采样
        // =========================================================================
        Pass
        {
            Name "BurstSpaceCollapseWarp"

            HLSLPROGRAM
            #pragma vertex VertSpaceCollapseWarp
            #pragma fragment FragSpaceCollapseWarp

            SAMPLER(sampler_BurstCollapse_Linear_Clamp);

            // 专用背景几何扭曲 Uniform（9.4814815 归一化峰值系数已由 CPU 预乘）
            float4 _SCMain;   // x: masterInt, y: aspect, z: centerUV.x, w: centerUV.y
            float4 _SCPull;   // x: pullStrength*int*9.4814815, y: invCollapseRadius, z: swirlRad*int, w: invAspect
            float4 _SCRipple; // x: rippleAmp*int*flicker*9.4814815, y: rippleFreq, z: ripplePhase(inward), w: collapseRadius^2

            struct CollapseWarpVaryings
            {
                float4 positionCS                    : SV_POSITION;
                float4 blitAndDeltaCorr              : TEXCOORD0; // xy: blitUV, zw: deltaCorr（顶点线性计算）
                nointerpolation float4 blitScaleBias : TEXCOORD1;
                nointerpolation float4 uvBounds      : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CollapseWarpVaryings VertSpaceCollapseWarp(Attributes input)
            {
                BurstVaryings b = BurstVert(input);
                CollapseWarpVaryings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS       = b.positionCS;
                float2 delta       = b.vpUV - _SCMain.zw;
                o.blitAndDeltaCorr = float4(b.blitUV, delta.x * _SCMain.y, delta.y);
                o.blitScaleBias    = b.blitScaleBias;
                o.uvBounds         = b.uvBounds;
                return o;
            }

            half4 FragSpaceCollapseWarp(CollapseWarpVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 centerUV  = _SCMain.zw;
                float2 deltaCorr = input.blitAndDeltaCorr.zw;
                float  r2        = dot(deltaCorr, deltaCorr);

                // 外圈 ~80%+ 屏幕像素在 rsqrt 之前直接直通，零三角函数与零扭曲开销
                [branch]
                if (r2 >= _SCRipple.w)
                {
                    return half4(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapse_Linear_Clamp, input.blitAndDeltaCorr.xy).rgb, 1.0h);
                }

                float  invR    = rsqrt(max(r2, 1e-6));
                float  r       = r2 * invR;
                float  u       = saturate(r * _SCPull.y);
                float  invU    = 1.0 - u;
                float  invU3   = invU * invU * invU;
                float  bell    = u * invU3;
                float2 dirCorr = deltaCorr * invR;

                // 1. 中心局部空间微旋
                float2 warpedCorr = deltaCorr;
                float  swirlAng   = _SCPull.z * invU3 * saturate(u * 5.0);
                if (abs(swirlAng) > 0.0005)
                {
                    float sSw, cSw;
                    sincos(swirlAng, sSw, cSw);
                    warpedCorr = float2(
                        deltaCorr.x * cSw - deltaCorr.y * sSw,
                        deltaCorr.x * sSw + deltaCorr.y * cSw
                    );
                }

                // 2. 中心局部引力向心拉扯 + 向心引力波纹（仅扭曲背景不透明层与天空盒）
                float ripple = (_SCRipple.x > 0.0001 && bell > 0.0001)
                    ? (sin(r * _SCRipple.y + _SCRipple.z) * _SCRipple.x * bell)
                    : 0.0;
                warpedCorr += dirCorr * (_SCPull.x * bell + ripple);

                float2 baseUV     = centerUV + float2(warpedCorr.x * _SCPull.w, warpedCorr.y);
                float4 sb         = input.blitScaleBias;
                float2 baseBlitUV = clamp(baseUV * sb.xy + sb.zw, input.uvBounds.xy, input.uvBounds.zw);
                half3  col        = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapse_Linear_Clamp, baseBlitUV).rgb;
                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        // =========================================================================
        // Pass 3: 蓄力坍缩全屏光学镜头层（BeforeRenderingPostProcessing，作用于场景 + 透明特效）
        // - 不弯折任何直光束：仅施加向心径向拖影 + 中心局部不稳定色散 + 递增式整屏相机微颤 + 气压暗角
        // - 零 sin/cos/atan2/pow，仅 1 次 rsqrt，代数省去 dirCorr/invAspect 与循环内缩放乘加
        // =========================================================================
        Pass
        {
            Name "BurstSpaceCollapseOptics"

            HLSLPROGRAM
            #pragma vertex VertSpaceCollapseOptics
            #pragma fragment FragSpaceCollapseOptics

            SAMPLER(sampler_BurstCollapseOpt_Linear_Clamp);

            // 专用全屏光学层 Uniform（6.75 与 9.4814815 归一化峰值系数已由 CPU 预乘）
            float4 _SCOptMain;   // x: invCollapseRadius, y: aspect, z: centerUV.x, w: centerUV.y
            float4 _SCOptParams; // x: stretchBlur*int*6.75, y: chromSplit*int*flicker*9.4814815, z: vignetteStrength*int, w: unused
            float4 _SCOptShake;  // x: shakeUV.x, y: shakeUV.y, z: trailMaxR^2, w: invTrailRadius
            half4  _SCOptColor;  // rgb: 坍缩气压暗角底色

            struct CollapseOpticsVaryings
            {
                float4 positionCS               : SV_POSITION;
                float4 baseBlitAndDeltaCorr     : TEXCOORD0; // xy: baseBlitUV, zw: deltaCorr（顶点线性预计算）
                float2 deltaBlit                : TEXCOORD1; // delta * sb.xy（供模糊/色散直接乘 invR）
                nointerpolation float4 uvBounds : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CollapseOpticsVaryings VertSpaceCollapseOptics(Attributes input)
            {
                BurstVaryings b = BurstVert(input);
                CollapseOpticsVaryings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS           = b.positionCS;
                float2 baseUV          = b.vpUV + _SCOptShake.xy;
                float2 delta           = baseUV - _SCOptMain.zw;
                float2 baseBlitUV      = baseUV * b.blitScaleBias.xy + b.blitScaleBias.zw;
                o.baseBlitAndDeltaCorr = float4(baseBlitUV, delta.x * _SCOptMain.y, delta.y);
                o.deltaBlit            = delta * b.blitScaleBias.xy;
                o.uvBounds             = b.uvBounds;
                return o;
            }

            half4 FragSpaceCollapseOptics(CollapseOpticsVaryings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uvMin      = input.uvBounds.xy;
                float2 uvMax      = input.uvBounds.zw;
                float2 baseBlitUV = input.baseBlitAndDeltaCorr.xy;
                float2 deltaCorr  = input.baseBlitAndDeltaCorr.zw;
                float  r2         = dot(deltaCorr, deltaCorr);

                // 1. 蓄力吸入期递增式全屏相机微颤（坐标已由顶点线性预变换）
                half3  col        = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV, uvMin, uvMax)).rgb;

                bool inOpticsZone = (r2 < _SCOptShake.z);
                bool needVig      = (_SCOptParams.z > 0.001);
                if (!inOpticsZone && !needVig)
                {
                    return half4(max(col, 0.0h), 1.0h);
                }

                float invR = rsqrt(max(r2, 1e-6));
                float r    = r2 * invR;

                // 2. 仅在核心有效半径内运行向心径向拖影与不稳定色散（屏外 ~65% 像素完全跳过）
                [branch]
                if (inOpticsZone)
                {
                    // deltaBlit 已在顶点预乘 sb.xy，单次乘 invR 得 Blit 空间单位径向步长
                    float2 dirBlit = input.deltaBlit * invR;

                    float uTrail    = saturate(r * _SCOptShake.w);
                    float invUTrail = 1.0 - uTrail;
                    float blurAmt   = _SCOptParams.x * (uTrail * invUTrail * invUTrail);
                    [branch]
                    if (blurAmt > 0.0005)
                    {
                        float2 stepBlit = dirBlit * blurAmt;
                        half3  s1       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV + stepBlit * 0.35, uvMin, uvMax)).rgb;
                        half3  s2       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV + stepBlit * 0.72, uvMin, uvMax)).rgb;
                        half3  s3       = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV + stepBlit * 1.12, uvMin, uvMax)).rgb;
                        col = col * 0.42h + s1 * 0.27h + s2 * 0.19h + s3 * 0.12h;
                    }

                    float u        = saturate(r * _SCOptMain.x);
                    float invU     = 1.0 - u;
                    float chromAmt = _SCOptParams.y * (u * invU * invU * invU);
                    [branch]
                    if (chromAmt > 0.0002)
                    {
                        float2 cOffBlit = dirBlit * chromAmt;
                        half   rCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV + cOffBlit, uvMin, uvMax)).r;
                        half   bCh      = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_BurstCollapseOpt_Linear_Clamp, clamp(baseBlitUV - cOffBlit, uvMin, uvMax)).b;
                        col.r = lerp(col.r, rCh, 0.80h);
                        col.b = lerp(col.b, bCh, 0.80h);
                    }
                }

                // 3. 坍缩气压暗角（单条 mad 压出羽化因子）
                if (needVig)
                {
                    float vT   = saturate(r * 1.35 - 0.297);
                    half  vigM = (half)(vT * vT * (3.0 - 2.0 * vT)) * (half)_SCOptParams.z;
                    col = lerp(col, col * _SCOptColor.rgb, vigM);
                }

                return half4(max(col, 0.0h), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stage3RainComposite"
            Blend One OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex BurstVert
            #pragma fragment FragRain
            float _RainPostScale;

            half4 SampleRain(float2 uv, float4 bounds)
            {
                return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(uv, bounds.xy, bounds.zw), 0);
            }

            half4 FragRain(BurstVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 delta = i.vpUV + _BHMotion.xy * _RainPostScale - _BHMain.zw;
                float2 corrected = delta * float2(_BHMain.y, 1);
                float r2 = dot(corrected, corrected);
                float r = sqrt(r2);
                float2 baseUV = i.blitUV + (_BHMotion.xy - delta * _BHMotion.z * min(r2, 1.6)) * i.blitScaleBias.xy * _RainPostScale;
                float2 uv = HeatUV(baseUV, corrected, r2, i.blitScaleBias.xy, _BHHeat.x * _RainPostScale);
                float mask = smoothstep(0, 1, r * _BHProtect.x + _BHProtect.y);
                float2 dir = delta * i.blitScaleBias.xy * min(1.0, 1.35 / max(r, 0.001)) * (mask * _RainPostScale);
                half4 rain = SampleRain(uv, i.uvBounds);
                [branch] if (_BHMotion.w * mask * _RainPostScale > 0.0005)
                {
                    float2 d = dir * _BHMotion.w;
                    rain = rain * 0.34h + SampleRain(uv - d * 0.25, i.uvBounds) * 0.23h
                        + SampleRain(uv - d * 0.52, i.uvBounds) * 0.18h + SampleRain(uv - d * 0.82, i.uvBounds) * 0.13h
                        + SampleRain(uv + d * 0.30, i.uvBounds) * 0.12h;
                }
                [branch] if (_BHProtect.z * mask * _RainPostScale > 0.0002)
                {
                    float2 offset = dir * _BHProtect.z;
                    half4 red = SampleRain(uv + offset, i.uvBounds);
                    half4 blue = SampleRain(uv - offset, i.uvBounds);
                    rain.rb = lerp(rain.rb, half2(red.r, blue.b), 0.8h);
                    rain.a = max(rain.a, 0.8h * max(red.a, blue.a));
                }
                if (all(rain == 0)) discard; // 预乘混合也要保留零 Alpha 的加色贡献
                // 预乘颜色空间内按覆盖率调整对比度与暖光，透明处保持为零。
                half vignette = smoothstep(0, 1, r * _BHVignette.y + _BHVignette.z) * _BHVignette.x;
                half3 graded = rain.rgb * lerp(1.0h, _BHVignetteColor.rgb, vignette) * _BHGradeMul.rgb;
                graded = max(0.0h, graded + (graded - 0.24h * rain.a) * _BHVignette.w);
                graded += _BHWarmColor.rgb * (rain.a * saturate(1.15 - r * 0.55) * _BHFlash.x);
                return half4(lerp(rain.rgb, graded, _RainPostScale), rain.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stage4ImpactFrame6"
            HLSLPROGRAM
            #pragma vertex BurstVert
            #pragma fragment FragImpactFrame6

            TEXTURE2D(_IF6ScratchTex);
            SAMPLER(sampler_IF6_Linear_Clamp);
            SAMPLER(sampler_IF6_Linear_Repeat);
            float4 _IF6Main, _IF6Thresholds, _IF6Grade;
            float4 _IF6Slash, _IF6Burst, _IF6Motion;
            half4 _IF6DarkColor, _IF6MidColor, _IF6LightColor;

            float IF6Hash(float2 cell)
            {
                float3 h = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }

            half IF6Luma(half3 color)
            {
                half lin = dot(saturate(color), half3(0.2126h, 0.7152h, 0.0722h));
                return sqrt(max(lin, 0.0h)); // 在线性缓冲中近似感知明度
            }

            half IF6Neighbor(float2 uv, float4 bounds)
            {
                return IF6Luma(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_IF6_Linear_Clamp, clamp(uv, bounds.xy, bounds.zw), 0).rgb);
            }

            half4 FragImpactFrame6(BurstVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 center = _IF6Main.zw;
                float2 vp = center + (i.vpUV - center) / (1.0 + _IF6Motion.x) + _IF6Motion.yz;
                float2 uv = clamp(vp * i.blitScaleBias.xy + i.blitScaleBias.zw, i.uvBounds.xy, i.uvBounds.zw);
                half3 src = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_IF6_Linear_Clamp, uv).rgb;
                float edge = 0;
                [branch] if (_IF6Grade.w > 0.001)
                {
                    float2 texel = (_ScreenParams.zw - 1.0) * i.blitScaleBias.xy;
                    float2 d = texel * 1.8;
                    float2 e = float2(d.x, -d.y);
                    float gx = IF6Neighbor(uv + d, i.uvBounds) - IF6Neighbor(uv - d, i.uvBounds);
                    float gy = IF6Neighbor(uv + e, i.uvBounds) - IF6Neighbor(uv - e, i.uvBounds);
                    edge = saturate(length(float2(gx, gy)) * _IF6Grade.w);
                }

                float2 corr = (vp - center) * float2(_IF6Main.y, 1);
                float r = length(corr), ang = atan2(corr.y, corr.x + 1e-7);
                float seed = _IF6Slash.w, turn = frac(ang / TWO_PI + seed);
                float brush = IF6Hash(floor(float2(turn * 720, r * 12))) * 0.65
                            + IF6Hash(floor(float2(turn * 1560, r * 31))) * 0.35 - 0.5;
                [branch] if (_IF6Motion.w > 0.5)
                    brush = lerp(brush, SAMPLE_TEXTURE2D_LOD(_IF6ScratchTex, sampler_IF6_Linear_Repeat, float2(turn * 6, r + seed), 0).r - 0.5, 0.4);

                float count = max(1, round(_IF6Slash.y));
                float phase = ang * count + seed * TWO_PI;
                float sector = floor(frac((phase / TWO_PI + 0.5) / count) * count);
                float reach = IF6Hash(float2(sector, seed));
                float wave = cos(phase) + 0.24 * sin(phase * 2 + ang * 3 + seed);
                float ray = pow(saturate(0.52 + 0.52 * wave + brush * 0.15), max(1, _IF6Slash.z));
                float radius = max(_IF6Burst.y, 0.05);
                float core = exp(-r / radius) * _IF6Burst.z;
                float v = (IF6Luma(src) - 0.5) * _IF6Grade.x + 0.5 + _IF6Grade.y;
                v += exp(-r * r * 3.8) * _IF6Grade.z + brush * _IF6Burst.w - edge * 0.52;
                float mode = _IF6Burst.x;
                if (mode < 0.5)
                    v += core * 0.25 + (ray - 0.42) * _IF6Slash.x * smoothstep(0.04, 0.55, r) * (0.85 + reach * 0.75);
                else
                {
                    ray *= 1 - smoothstep(0.12, 0.48 + reach * 0.65, r);
                    // 收紧径向补光，保留爆心周围的陨石剪影。
                    v += core * (1 - smoothstep(0, radius * 0.24, r));
                    if (mode > 1.5) v += ray * _IF6Slash.x * 0.45;
                }

                float soft = max(0.004, _IF6Thresholds.z);
                float2 steps = smoothstep(_IF6Thresholds.xy - soft, _IF6Thresholds.xy + soft, v);
                half3 styled = lerp(_IF6DarkColor.rgb, _IF6LightColor.rgb, steps.x);
                if (_IF6Thresholds.w < 0.5)
                {
                    styled = lerp(lerp(_IF6DarkColor.rgb, _IF6MidColor.rgb, steps.x), _IF6LightColor.rgb, steps.y);
                    float stroke = smoothstep(0.32, 0.86, ray * _IF6Slash.x + brush * _IF6Burst.w);
                    if (mode > 0.5 && mode < 1.5) styled = lerp(styled, _IF6MidColor.rgb, stroke);
                    float star = smoothstep(0.36, 0.60, core) * (1 - smoothstep(0, radius * 0.22, r));
                    if (mode > 1.5) star = max(star, stroke * (1 - smoothstep(radius * 0.3, radius * 1.85, r)));
                    styled = lerp(styled, _IF6LightColor.rgb, star);
                }
                return half4(lerp(src, styled, (half)_IF6Main.x), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stage4EndExposure"
            HLSLPROGRAM
            #pragma vertex BurstVert
            #pragma fragment FragEndExposure

            float4 _EEMain, _EEShape, _EEExposure, _EERays;
            float4 _EEGlow;
            half4 _EECoreColor, _EEMidColor, _EEOuterColor;

            half4 FragEndExposure(BurstVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float p = saturate(_EEMain.x);
                float2 delta = i.vpUV - _EEMain.zw;
                float yScale = delta.y > 0.0 ? max(0.35, 1.0 - _EEShape.z * 0.40) : (1.0 + _EEShape.z * 0.25);
                float2 corr = float2(delta.x * _EEMain.y / max(0.35, _EEShape.y), delta.y * yScale);
                float r = length(corr);
                float curR = max(0.05, _EEShape.x);
                float coreR = max(0.02, _EEShape.w);
                half3 src = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(i.blitUV, i.uvBounds.xy, i.uvBounds.zw), 0).rgb;
                float3 radialScatter = 0;
                float reach = _EEExposure.y * p;
                [branch] if (reach > 0.001)
                {
                    float2 strideUV = delta * i.blitScaleBias.xy * (reach / 6.0);
                    [unroll] for (int k = 1; k <= 6; k++)
                    {
                        float2 uv = clamp(i.blitUV - strideUV * k, i.uvBounds.xy, i.uvBounds.zw);
                        float3 tap = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb;
                        float luma = dot(tap, float3(0.2126, 0.7152, 0.0722));
                        float highlight = lerp(1.0, smoothstep(0.15, 1.5, luma), _EEExposure.z);
                        radialScatter += tap * (highlight * (7.0 - k) / 21.0);
                    }
                }

                float ang = atan2(delta.y, delta.x * _EEMain.y + 1e-7);
                float count = max(2.0, round(_EERays.x));
                float phase = ang - _EERays.z;
                float rays = 0.5 + 0.32 * cos(phase * count) + 0.18 * cos(phase * (count * 2.0 + 3.0) + 1.2);
                float rayVal = pow(saturate(rays), max(0.1, _EERays.y)) * smoothstep(0.0, coreR * 0.5, r) * exp(-r / (curR * 2.0));
                float expWave = exp(-(r * r) / (curR * curR));
                float expGain = 1.0 + (expWave * _EEExposure.x + rayVal * _EEExposure.w * exp(-r / (curR * 1.15)) * 1.2) * p;
                float3 col = src * expGain + radialScatter * reach;

                float coreMask = exp(-(r * r) / (coreR * coreR));
                float midMask = exp(-r / (curR * 0.52));
                float outerMask = exp(-r / (curR * 1.10));
                float3 flare = _EECoreColor.rgb * (coreMask * _EEGlow.x) + _EEMidColor.rgb * (midMask * _EEGlow.y) + _EEOuterColor.rgb * (outerMask * _EEGlow.z);
                // HDR 颜色转线性后峰值很高。按亮度限制泛光，让暗部保留剪影，白核仍可穿透。
                float sceneLight = dot(src, float3(0.2126, 0.7152, 0.0722));
                float backlight = dot(radialScatter, float3(0.2126, 0.7152, 0.0722));
                float transmission = smoothstep(0.005, 0.28, sceneLight + backlight * 0.48);
                float throughCore = smoothstep(0.62, 1.0, coreMask);
                float visibility = lerp(0.012 + 0.16 * transmission, 0.38, throughCore);
                col += flare * (visibility * p * (1.0 + rayVal * _EEExposure.w * 0.65));
                float3 whiteCol = lerp(_EEMidColor.rgb, _EECoreColor.rgb, saturate(0.55 + coreMask * 0.45));
                float whiteGain = lerp(0.035, 0.11, max(transmission, throughCore));
                col += whiteCol * (whiteGain * _EERays.w * lerp(0.62, 1.35, outerMask));
                return half4(clamp(col, 0.0, _EEGlow.w), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Stage4EndExplosionFrames"
            HLSLPROGRAM
            #pragma vertex BurstVert
            #pragma fragment FragEndExplosionFrames
            TEXTURE2D(_EE8FrameTex);
            SAMPLER(sampler_EE8_Linear_Clamp);
            float4 _EE8Main, _EE8Style, _EE8Jitter;

            half4 FragEndExplosionFrames(BurstVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 coverScale = 1.0;
                if (_EE8Main.w > 0.5)
                    coverScale = min(1.0, _EE8Main.yz / max(0.0001, _EE8Main.zy));
                float2 texUV = (i.vpUV - 0.5) * coverScale / max(0.1, _EE8Style.z) + 0.5 + _EE8Jitter.xy;
                half3 frameCol = SAMPLE_TEXTURE2D_LOD(_EE8FrameTex, sampler_EE8_Linear_Clamp, saturate(texUV), 0).rgb;
                if (abs(_EE8Style.y - 1.0) > 0.001) frameCol = (frameCol - 0.18) * _EE8Style.y + 0.18;
                frameCol = max(0.0, frameCol * _EE8Style.x);
                UNITY_BRANCH
                if (_EE8Main.x >= 0.999) return half4(frameCol, 1.0h);
                half3 scene = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, clamp(i.blitUV, i.uvBounds.xy, i.uvBounds.zw), 0).rgb;
                return half4(lerp(scene, frameCol, _EE8Main.x), 1.0h);
            }
            ENDHLSL
        }
    }
}
