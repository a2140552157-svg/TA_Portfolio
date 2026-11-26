Shader "Custom/URP/BurstRedSquareParticles"
{
    Properties
    {
        [Header(Implosion Mode Single Shot Or Loop)]
        [ToggleUI] _Loop ("开启循环汇入(关闭=单次吸空消失)", Float) = 0
        _LoopSpeed       ("循环汇入速度(勾选循环时生效)", Range(0.1, 3.0)) = 0.55
        _Progress        ("单次吸入进度(0沿多股弧线汇入->1碎成粉末湮灭)", Range(0.0, 1.0)) = 0.35
        _SuctionPower    ("向心加速曲线(越大后段吸力越猛)", Range(0.6, 3.0)) = 1.50
        _InitialFill     ("单次模式初始铺开比例", Range(0.0, 0.85)) = 0.62
        _FadeInEnd       ("初段淡入区间(0一开始即显示)", Range(0.0, 0.25)) = 0.05
        _VisibleRatio    ("显示粒子比例(配合脚本ParticleCount调数量)", Range(0.0, 1.0)) = 1.0

        [Space(10)]
        [Header(Multi Stream Curved Trajectories Same As Streaks)]
        _StreamLength  ("轨迹整体跨度(调小可更远离屏幕边缘)", Range(1.5, 14.0)) = 5.2
        _StartDropY    ("右侧主股起点下沉比例", Range(-1.2, 0.5)) = -0.42
        _ArchHeight    ("弧线弯曲拱起幅度", Range(0.0, 1.5)) = 0.62
        _StreamSpread  ("粒子流横向散布宽度", Range(0.1, 3.5)) = 1.25
        _CenterScatter ("爆心附近轻微散开半径(防堆成单点)", Range(0.0, 1.5)) = 0.25
        _DepthSpread   ("3D前景透视景深(近大远小)", Range(0.0, 8.0)) = 3.0

        [Space(10)]
        [Header(Powder Annihilation Shatter)]
        _DissolveStart ("开始碎裂湮灭进度(越大越贴近爆心才碎)", Range(0.35, 0.96)) = 0.76
        _PowderGrid    ("碎裂粉末细度(越大粉末越细)", Range(3.0, 9.0)) = 5.0
        _PowderDrift   ("粉末崩解飞散跨度", Range(0.3, 3.5)) = 1.75
        _PowderRound   ("粉末圆润度(0脆碎方渣/1圆润细粉)", Range(0.0, 1.0)) = 0.45

        [Space(10)]
        [Header(Red Gradient Square Shape)]
        _SquareSize   ("方片基础尺寸", Range(0.01, 0.20)) = 0.052
        _AspectJitter ("方片长宽比随机变化(0纯正方/1含微矩形)", Range(0.0, 1.0)) = 0.35
        _EdgeSoftness ("方片边缘微柔度(防锯齿)", Range(0.02, 0.35)) = 0.10
        _Opacity      ("整体不透明度", Range(0.1, 1.0)) = 0.94

        [Space(10)]
        [Header(Red Gradient And Annihilation Colors)]
        [HDR] _DarkRedColor    ("方片暗端深酒红色(白底上仍清晰)", Color) = (0.32, 0.015, 0.07, 1)
        [HDR] _BrightRedColor  ("方片亮端绯红发光色", Color) = (1.65, 0.08, 0.24, 1)
        [HDR] _AnnihilateColor ("湮灭崩解瞬间灼亮粉红火星色", Color) = (3.0, 0.35, 0.72, 1)
        _GradientAngle         ("面片内部红色渐变角度(度)", Range(-180.0, 180.0)) = 90.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+3"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // Alpha 混合 + Transparent+3：深酒红/绯红渐变方片与碎裂粉末叠在白核前依然清晰锐利
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstRedSquareParticles"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BurstParticleCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float4 seed       : TEXCOORD1; // x: 分层顺序, y: 散布/角度, z: 景深/尺寸, w: 形态/裁剪
            };

            struct Varyings
            {
                float4 positionHCS                     : SV_POSITION;
                float4 uvAndGrid                       : TEXCOORD0; // xy: [-1,1] 方片坐标, zw: 顶点预旋转后的碎裂网格坐标
                nointerpolation half4  darkColAndAlpha : TEXCOORD1; // rgb: 暗端红, a: 实色不透明度
                nointerpolation half4  brightAndRound  : TEXCOORD2; // rgb: 亮端红, a: roundBlend
                nointerpolation float4 shatterA        : TEXCOORD3; // x: disT, y: 0.48*invExpand, z: particleHash, w: invAaCell
                half3 gradCrackInvGrid                 : TEXCOORD4; // x: 线性插值 gradT(片元 saturate), y: crackBlend, z: 2/gridN
            };

            CBUFFER_START(UnityPerMaterial)
                float _Loop;
                float _LoopSpeed;
                float _Progress;
                float _SuctionPower;
                float _InitialFill;
                float _FadeInEnd;
                float _VisibleRatio;

                float _StreamLength;
                float _StartDropY;
                float _ArchHeight;
                float _StreamSpread;
                float _CenterScatter;
                float _DepthSpread;

                float _DissolveStart;
                float _PowderGrid;
                float _PowderDrift;
                float _PowderRound;

                float _SquareSize;
                float _AspectJitter;
                float _EdgeSoftness;
                float _Opacity;

                half4 _DarkRedColor;
                half4 _BrightRedColor;
                half4 _AnnihilateColor;
                float _GradientAngle;
            CBUFFER_END

            Varyings vert(Attributes i)
            {
                Varyings o;
                float4 seed = i.seed;

                // 1. 前置早退：裁掉或已吸空的粒子零哈希/零轨迹开销
                if (seed.w > _VisibleRatio)
                {
                    o.positionHCS      = float4(0.0, 0.0, -2.0, 1.0);
                    o.uvAndGrid        = 0.0;
                    o.darkColAndAlpha  = 0.0h;
                    o.brightAndRound   = 0.0h;
                    o.shatterA         = float4(1.0, 0.0, 0.0, 1.0);
                    o.gradCrackInvGrid = 0.0h;
                    return o;
                }

                float randD = frac(seed.z * 8.117 + seed.x * 1.973);
                float u;
                float fadeIn;

                if (_Loop > 0.5)
                {
                    float speedMul = lerp(0.76, 1.30, randD);
                    float age      = frac(_Time.y * _LoopSpeed * speedMul + seed.x);
                    u              = pow(max(age, 0.0001), _SuctionPower);
                    fadeIn         = smoothstep(0.0, 0.12, age);
                }
                else
                {
                    float t       = saturate(_Progress);
                    float lifeEnd = lerp(0.44, 1.0, seed.x);
                    float localT  = t * rcp(max(lifeEnd, 0.001));
                    if (localT >= 1.0)
                    {
                        o.positionHCS      = float4(0.0, 0.0, -2.0, 1.0);
                        o.uvAndGrid        = 0.0;
                        o.darkColAndAlpha  = 0.0h;
                        o.brightAndRound   = 0.0h;
                        o.shatterA         = float4(1.0, 0.0, 0.0, 1.0);
                        o.gradCrackInvGrid = 0.0h;
                        return o;
                    }
                    float uStart = (1.0 - seed.x) * _InitialFill;
                    u            = lerp(uStart, 1.0, pow(max(localT, 0.0001), _SuctionPower));
                    fadeIn       = (_FadeInEnd > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                }

                float randA     = frac(seed.z * 5.317 + seed.w * 2.713);
                float randB     = frac(seed.w * 7.193 + seed.y * 3.817);
                float randC     = frac(seed.y * 4.931 + seed.x * 6.419);
                float randE     = frac(seed.w * 3.617 + seed.z * 6.211);
                float streamSel = frac(seed.x * 17.31 + seed.y * 11.73 + seed.z * 5.47);

                // 2. 爆发点 View Space 中心与安全透视前景景深
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = distToCam * 0.52;

                // 3. 复用共享多股弧线轨迹 + 爆心轻微散开
                float3 p0, p1;
                float2 scatterBase;
                ComputeMultiStreamControlPoints(
                    seed, streamSel, _StreamLength * objScale, _StreamSpread * objScale,
                    _StartDropY, _ArchHeight, _DepthSpread, maxSafeZ, randD, randE,
                    p0, p1, scatterBase
                );
                float3 posVS = EvalMultiStreamPos(u, p0, p1, scatterBase);

                float scS, scC;
                sincos(randC * 6.2831853, scS, scC);
                float scatterEnv = smoothstep(0.35, 0.85, u) * (1.0 - smoothstep(0.92, 1.0, u));
                posVS.xy += float2(scC, scS) * (_CenterScatter * objScale * randE * scatterEnv);

                // 4. 湮灭碎裂参数与全部逐粒子线性量前置到顶点（消除片元内 sincos / 旋转 / gradDot / smoothstep / rcp）
                float disStart   = clamp(_DissolveStart + (randE - 0.5) * 0.08, 0.25, 0.95);
                float disT       = smoothstep(disStart, 1.0, u);
                float quadExpand = 1.0 + disT * _PowderDrift;
                float invExpand  = rcp(quadExpand);

                float sizeVar = lerp(0.42, 1.60, randA * randA);
                float baseSz  = _SquareSize * objScale * sizeVar * lerp(1.0, 0.88, disT);
                float aspect  = lerp(1.0, lerp(0.70, 1.42, randB), _AspectJitter);

                float2 quadOff = float2(
                    i.positionOS.x * baseSz * aspect * quadExpand,
                    i.positionOS.y * baseSz * rsqrt(aspect) * quadExpand
                );
                o.positionHCS = mul(UNITY_MATRIX_P, float4(centerVS + posVS + float3(quadOff, 0.0), 1.0));

                // 顶点直接预旋转碎裂网格 UV 与线性渐变因子 gradT，交由硬件线性插值
                float2 localUV = i.positionOS.xy * 2.0;
                float  rs, rc;
                sincos(randC * 1.5707963, rs, rc);
                float  gridN  = max(_PowderGrid, 2.0);
                float2 rotUV  = float2(localUV.x * rc - localUV.y * rs, localUV.x * rs + localUV.y * rc);
                float2 gridUV = (rotUV * 0.5 + 0.5) * gridN;
                o.uvAndGrid   = float4(localUV, gridUV);

                float gs, gc;
                sincos(radians(_GradientAngle + (randE - 0.5) * 40.0), gs, gc);
                half  gradT      = (half)(dot(localUV, float2(gc, gs)) * 0.5 + 0.5);
                half  crackBlend = (half)smoothstep(0.0, 0.09, disT);
                half  roundBlend = (half)(_PowderRound * smoothstep(0.04, 0.30, disT));
                float invAaCell  = rcp(max(0.05 * invExpand, 0.015));

                half toneShift     = (half)lerp(0.60, 1.25, randE);
                o.darkColAndAlpha  = half4(_DarkRedColor.rgb   * toneShift, (half)(_Opacity * fadeIn));
                o.brightAndRound   = half4(_BrightRedColor.rgb * toneShift, roundBlend);
                o.shatterA         = float4(disT, 0.48 * invExpand, seed.x * 37.3 + seed.y * 71.9, invAaCell);
                o.gradCrackInvGrid = half3(gradT, crackBlend, (half)(2.0 * rcp(gridN)));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 完整态外框遮罩（FP16 无除法）
                half2 edgeUV  = 1.0h - (half2)abs(i.uvAndGrid.xy);
                half  invSoft = rcp(max((half)_EdgeSoftness, 0.02h));
                half2 outerXY = saturate(edgeUV * invSoft);
                outerXY       = outerXY * outerXY * (3.0h - 2.0h * outerXY);
                half  outerSq = outerXY.x * outerXY.y;

                half finalMask  = outerSq;
                half emberFlash = 0.0h;

                // 2. 有机粉末湮灭碎裂（零 sin/cos 哈希 + 死亡碎粒前置 clip 跳过 sqrt + 顶点预旋转网格）
                float disT = i.shatterA.x;
                [branch]
                if (disT > 0.002)
                {
                    float2 gridUV = i.uvAndGrid.zw;
                    float2 cellId = floor(gridUV);
                    float2 cellF  = frac(gridUV) - 0.5;

                    float4 h = BurstHash42(cellId + i.shatterA.z);

                    float2 cellCenter = (cellId + 0.5) * (float)i.gradCrackInvGrid.z - 1.0;
                    float  edgeDist   = saturate(length(cellCenter));
                    float  cellDeath  = lerp(0.42, 1.0, saturate(h.x * 0.78 + (1.0 - edgeDist) * 0.28));
                    float  grainLife  = saturate((cellDeath - disT) * rcp(max(cellDeath * 0.34, 0.12)));

                    // 已彻底湮灭的单元格直接早退，跳过后续 jitter / sqrt 与着色
                    clip(grainLife - 0.001);

                    float crackBlend = (float)i.gradCrackInvGrid.y;
                    float grainVar   = lerp(1.0, lerp(0.45, 1.05, h.w), crackBlend);
                    float grainHalf  = lerp(0.56, grainLife * grainVar * i.shatterA.y, crackBlend);

                    float  maxJit = max(0.47 - grainHalf, 0.0);
                    float2 jitter = (h.yz - 0.5) * (2.0 * maxJit);
                    float2 dCell  = abs(cellF - jitter);

                    float sqD    = max(dCell.x, dCell.y);
                    float rdD    = length(dCell);
                    float grainD = lerp(sqD, rdD, (float)i.brightAndRound.a);

                    half gMask = (half)saturate((grainHalf - grainD) * i.shatterA.w);
                    gMask      = gMask * gMask * (3.0h - 2.0h * gMask);

                    finalMask  = outerSq * gMask;
                    emberFlash = (half)(smoothstep(0.62, 0.08, grainLife) * crackBlend);
                }

                clip(finalMask - 0.02h);

                // 3. 硬件线性插值 gradT 直接混合红色渐变 + 湮灭灼亮火星
                half3 baseRGB  = lerp(i.darkColAndAlpha.rgb, i.brightAndRound.rgb, saturate(i.gradCrackInvGrid.x));
                half3 finalRGB = lerp(baseRGB, _AnnihilateColor.rgb, emberFlash * 0.75h)
                               + _AnnihilateColor.rgb * (emberFlash * 0.45h);

                return half4(finalRGB, finalMask * i.darkColAndAlpha.a);
            }
            ENDHLSL
        }
    }
}
