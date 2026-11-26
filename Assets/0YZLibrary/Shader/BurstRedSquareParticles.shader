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

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float2 uv         : TEXCOORD0; // [0, 1]
                float4 seed       : TEXCOORD1; // x: 分层顺序, y: 散布/角度, z: 景深/尺寸, w: 形态/裁剪
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localUV     : TEXCOORD0; // [-1, 1] 随碎裂扩张的方片/粉末域坐标
                nointerpolation half4  darkColAndAlpha : TEXCOORD1; // rgb: 暗端红, a: 实色不透明度
                nointerpolation half4  brightColAndMix : TEXCOORD2; // rgb: 亮端红, a: 高亮权重
                nointerpolation half2  gradDir         : TEXCOORD3; // 红色渐变方向
                nointerpolation float4 shatterCfg      : TEXCOORD4; // x: disT, y: invQuadExpand, z: particleHash, w: gridRotRad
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

            // 沿用白色流光粒子的同源 4 股非对称 3D 弧线汇入轨迹：
            // 0.00~0.44 右侧主弧（右下->右上拱->爆心）
            // 0.44~0.70 下侧/左下弧（左下与正下->微弯上拱->爆心）
            // 0.70~0.88 左侧/左上弧（左上与左中->弧线俯冲->爆心）
            // 0.88~1.00 其余方位 360° 零散弧线粒子
            float3 EvalMultiStreamVS(float u, float4 seed, float streamSel, float L, float spread, float maxSafeZ, float randD, float randE)
            {
                float invU   = 1.0 - u;
                float z0     = min(_DepthSpread * lerp(0.18, 1.0, seed.z), maxSafeZ);
                float z1     = z0 * 0.44;
                float lenMul = lerp(0.72, 1.25, randD);

                float3 p0, p1;
                float  localSpread = spread;

                if (streamSel < 0.44)
                {
                    p0 = float3(L * lenMul, L * _StartDropY, z0);
                    p1 = float3(L * 0.46,   L * _ArchHeight, z1);
                }
                else if (streamSel < 0.70)
                {
                    float sub = (streamSel - 0.44) * 3.846;
                    float sx  = lerp(-0.85, 0.28, sub);
                    p0 = float3(L * sx * lenMul, -L * lerp(0.68, 0.92, randE) * lenMul, z0);
                    p1 = float3(L * (sx * 0.35 + 0.16), -L * 0.36, z1);
                    localSpread = spread * 1.15;
                }
                else if (streamSel < 0.88)
                {
                    float sub = (streamSel - 0.70) * 5.556;
                    float sy  = lerp(0.72, -0.18, sub);
                    p0 = float3(-L * 0.92 * lenMul, L * sy * lenMul, z0);
                    p1 = float3(-L * 0.40, L * (sy * 0.55 + _ArchHeight * 0.58), z1);
                    localSpread = spread * 1.05;
                }
                else
                {
                    float ang = seed.y * 6.2831853 + randD * 1.3;
                    float s0, c0, s1, c1;
                    sincos(ang, s0, c0);
                    sincos(ang + 0.55, s1, c1);
                    float r0 = L * lerp(0.65, 1.20, randE);
                    p0 = float3(c0 * r0, s0 * r0 * 0.78, z0 * 0.85);
                    p1 = float3(c1 * r0 * 0.52, s1 * r0 * 0.46, z1);
                    localSpread = spread * 0.85;
                }

                float3 basePos = (invU * invU) * p0 + (2.0 * invU * u) * p1;

                float spreadFade = pow(max(invU, 0.0001), 1.35);
                basePos.xy += float2(
                    (seed.y - 0.5) * 2.0 * localSpread * 0.78,
                    (randE  - 0.5) * 2.0 * localSpread
                ) * spreadFade;

                return basePos;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localUV = i.uv * 2.0 - 1.0;

                float4 seed = i.seed;
                float  t    = saturate(_Progress);

                float randA     = frac(seed.z * 5.317 + seed.w * 2.713); // 尺寸大小
                float randB     = frac(seed.w * 7.193 + seed.y * 3.817); // 长宽比微调
                float randC     = frac(seed.y * 4.931 + seed.x * 6.419); // 爆心微散方向与碎裂网格旋转
                float randD     = frac(seed.z * 8.117 + seed.x * 1.973); // 起点长度扰动
                float randE     = frac(seed.w * 3.617 + seed.z * 6.211); // 明暗层次与纵向散布
                float streamSel = frac(seed.x * 17.31 + seed.y * 11.73 + seed.z * 5.47); // 与白色流光一致的多股分配

                // 1. 双模式吸入：勾选 _Loop 持续循环汇入碎裂；关闭则有限粒子单次吸入，t=1 时全部吸空消失
                float u;
                float fadeIn;
                if (_Loop > 0.5)
                {
                    if (seed.w > _VisibleRatio)
                    {
                        o.positionHCS     = float4(0.0, 0.0, -2.0, 1.0);
                        o.darkColAndAlpha = 0.0h;
                        o.brightColAndMix = 0.0h;
                        o.gradDir         = half2(0.0h, 1.0h);
                        o.shatterCfg      = float4(1.0, 1.0, 0.0, 0.0);
                        return o;
                    }
                    float speedMul = lerp(0.76, 1.30, randD);
                    float age      = frac(_Time.y * _LoopSpeed * speedMul + seed.x);
                    u              = pow(max(age, 0.0001), _SuctionPower);
                    fadeIn         = smoothstep(0.0, 0.12, age);
                }
                else
                {
                    float lifeEnd = lerp(0.44, 1.0, seed.x);
                    float localT  = t * rcp(max(lifeEnd, 0.001));
                    if (localT >= 1.0 || seed.w > _VisibleRatio)
                    {
                        o.positionHCS     = float4(0.0, 0.0, -2.0, 1.0);
                        o.darkColAndAlpha = 0.0h;
                        o.brightColAndMix = 0.0h;
                        o.gradDir         = half2(0.0h, 1.0h);
                        o.shatterCfg      = float4(1.0, 1.0, 0.0, 0.0);
                        return o;
                    }
                    float uStart = (1.0 - seed.x) * _InitialFill;
                    u            = lerp(uStart, 1.0, pow(max(localT, 0.0001), _SuctionPower));
                    fadeIn       = (_FadeInEnd > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                }

                // 2. 爆发点 View Space 中心与安全透视前景景深
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = distToCam * 0.52;

                float L      = _StreamLength * objScale;
                float spread = _StreamSpread * objScale;

                // 3. 沿用白色粒子的多股弧线轨迹 + 爆心附近轻微散开（避免完全叠到单点）
                float3 posVS = EvalMultiStreamVS(u, seed, streamSel, L, spread, maxSafeZ, randD, randE);

                float scS, scC;
                sincos(randC * 6.2831853, scS, scC);
                float scatterEnv = smoothstep(0.35, 0.85, u) * (1.0 - smoothstep(0.92, 1.0, u));
                posVS.xy += float2(scC, scS) * (_CenterScatter * objScale * randE * scatterEnv);

                // 4. 湮灭碎裂进度 disT：贴近爆心后再开始裂解并撑开面片，保证飞行中段保持完整红方片
                float disStart   = clamp(_DissolveStart + (randE - 0.5) * 0.08, 0.25, 0.95);
                float disT       = smoothstep(disStart, 1.0, u);
                float quadExpand = 1.0 + disT * _PowderDrift;

                float sizeVar = lerp(0.42, 1.60, randA * randA);
                float baseSz  = _SquareSize * objScale * sizeVar * lerp(1.0, 0.88, disT);
                float aspect  = lerp(1.0, lerp(0.70, 1.42, randB), _AspectJitter);

                float2 quadOff = float2(
                    i.positionOS.x * baseSz * aspect * quadExpand,
                    i.positionOS.y * baseSz * rcp(sqrt(aspect)) * quadExpand
                );
                float3 finalVS = centerVS + posVS + float3(quadOff, 0.0);
                o.positionHCS  = mul(UNITY_MATRIX_P, float4(finalVS, 1.0));

                // 5. 红色渐变与实色透明度
                float gs, gc;
                sincos(radians(_GradientAngle + (randE - 0.5) * 40.0), gs, gc);
                o.gradDir = half2((half)gc, (half)gs);

                half toneShift = (half)lerp(0.60, 1.25, randE);

                o.darkColAndAlpha = half4(_DarkRedColor.rgb   * toneShift * i.color.rgb, (half)(_Opacity * fadeIn) * i.color.a);
                o.brightColAndMix = half4(_BrightRedColor.rgb * toneShift * i.color.rgb, (half)(0.35 + 0.65 * randE));
                o.shatterCfg      = float4(disT, rcp(quadExpand), seed.x * 37.3 + seed.y * 71.9, randC * 1.5707963);

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv           = i.localUV;
                float  disT         = i.shatterCfg.x;
                float  invExpand    = i.shatterCfg.y;
                float  particleSeed = i.shatterCfg.z;

                // 1. 完整态外框遮罩（disT=0 时保持 100% 无缝锐利红方片）
                half2 edgeUV  = 1.0h - (half2)abs(uv);
                half  soft    = max((half)_EdgeSoftness, 0.02h);
                half2 outerXY = saturate(edgeUV * rcp(soft));
                outerXY       = outerXY * outerXY * (3.0h - 2.0h * outerXY);
                half  outerSq = outerXY.x * outerXY.y;

                half finalMask  = outerSq;
                half emberFlash = 0.0h;

                // 2. 有机粉末湮灭碎裂：带随机倾角的碎裂网格 + 大小错落的碎渣 + 边缘优先崩解 + 灼亮火星
                [branch]
                if (disT > 0.002)
                {
                    float rs, rc;
                    sincos(i.shatterCfg.w, rs, rc);
                    float2 rotUV = float2(uv.x * rc - uv.y * rs, uv.x * rs + uv.y * rc);

                    float  gridN  = max(_PowderGrid, 2.0);
                    float2 gridUV = (rotUV * 0.5 + 0.5) * gridN;
                    float2 cellId = floor(gridUV);
                    float2 cellF  = frac(gridUV) - 0.5;

                    float2 pHash = cellId + particleSeed;
                    float  h0    = frac(sin(dot(pHash, float2(127.1, 311.7))) * 43758.5453);
                    float  h1    = frac(sin(dot(pHash, float2(269.5, 183.3))) * 43758.5453);
                    float  h2    = frac(sin(dot(pHash, float2(419.2, 371.9))) * 43758.5453);
                    float  h3    = frac(sin(dot(pHash, float2(541.3, 197.7))) * 43758.5453);

                    float2 cellCenter = (cellId + 0.5) * rcp(gridN) * 2.0 - 1.0;
                    float  edgeDist   = saturate(length(cellCenter));
                    // 提高单粒粉末最低存活阈值，确保真正逼近/触碰爆心时才彻底碎裂湮灭
                    float  cellDeath  = lerp(0.42, 1.0, saturate(h0 * 0.78 + (1.0 - edgeDist) * 0.28));
                    float  grainLife  = saturate((cellDeath - disT) * rcp(max(cellDeath * 0.34, 0.12)));

                    float crackBlend = smoothstep(0.0, 0.09, disT);
                    float grainVar   = lerp(1.0, lerp(0.45, 1.05, h3), crackBlend);
                    float grainHalf  = lerp(0.56, 0.48 * grainLife * grainVar * invExpand, crackBlend);

                    float  maxJit = max(0.47 - grainHalf, 0.0);
                    float2 jitter = (float2(h1, h2) - 0.5) * (2.0 * maxJit);
                    float2 dCell  = abs(cellF - jitter);

                    float sqD    = max(dCell.x, dCell.y);
                    float rdD    = length(dCell);
                    float grainD = lerp(sqD, rdD, _PowderRound * smoothstep(0.04, 0.30, disT));

                    float aaCell = max(0.05 * invExpand, 0.015);
                    half  gMask  = (half)saturate((grainHalf - grainD) * rcp(aaCell));
                    gMask        = gMask * gMask * (3.0h - 2.0h * gMask);

                    finalMask  = outerSq * gMask;
                    emberFlash = (half)(smoothstep(0.62, 0.08, grainLife) * crackBlend * step(0.01, grainLife));
                }

                clip(finalMask - 0.02h);

                // 3. 面片红色渐变 + 湮灭瞬间灼亮粉红火星
                half  gradT    = saturate((half)dot(uv, (float2)i.gradDir) * 0.5h + 0.5h);
                half3 baseRGB  = lerp(i.darkColAndAlpha.rgb, i.brightColAndMix.rgb, gradT);
                half3 finalRGB = lerp(baseRGB, _AnnihilateColor.rgb, emberFlash * 0.75h)
                               + _AnnihilateColor.rgb * (emberFlash * 0.45h);

                return half4(finalRGB, finalMask * i.darkColAndAlpha.a);
            }
            ENDHLSL
        }
    }
}
