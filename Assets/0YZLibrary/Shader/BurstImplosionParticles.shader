Shader "Custom/URP/BurstImplosionParticles"
{
    Properties
    {
        [Header(Implosion Mode Single Shot Or Loop)]
        [ToggleUI] _Loop ("开启循环汇入(关闭=单次吸空消失)", Float) = 0
        _LoopSpeed       ("循环汇入速度(勾选循环时生效)", Range(0.1, 3.0)) = 0.65
        _Progress        ("单次吸入进度(0铺开->1全部吸空消失)", Range(0.0, 1.0)) = 0.25
        _SuctionPower    ("向心加速曲线(越大后段吸力越猛)", Range(0.6, 3.0)) = 1.55
        _InitialFill     ("单次模式初始铺开比例", Range(0.0, 0.85)) = 0.65
        _FadeInEnd       ("初段淡入区间(0一开始即显示)", Range(0.0, 0.25)) = 0.05
        _VisibleRatio    ("显示粒子比例(配合脚本ParticleCount调数量)", Range(0.0, 1.0)) = 1.0

        [Space(10)]
        [Header(Multi Stream Curved Trajectories And 3D Perspective)]
        _StreamLength ("轨迹整体跨度", Range(1.5, 16.0)) = 7.0
        _StartDropY   ("右侧主股起点下沉比例", Range(-1.2, 0.5)) = -0.42
        _ArchHeight   ("弧线弯曲拱起幅度", Range(0.0, 1.5)) = 0.62
        _StreamSpread ("粒子流横向散布宽度", Range(0.1, 3.5)) = 1.35
        _DepthSpread  ("3D前景透视景深(越大近大远小越强)", Range(0.0, 12.0)) = 4.6

        [Space(10)]
        [Header(Varied Particle Shapes And Length)]
        _ParticleSize ("粒子基础粗细", Range(0.01, 0.25)) = 0.048
        _BaseLength   ("长条基础长宽比", Range(1.0, 12.0)) = 4.4
        _StretchScale ("沿轨迹速度拉丝增益", Range(0.0, 30.0)) = 10.0
        _EdgeFalloff  ("边缘锐利度(越高越脆)", Range(0.6, 4.0)) = 1.65

        [Space(10)]
        [Header(HDR Colors)]
        [HDR] _OuterColor ("外圈绯红/深洋红粒子色", Color) = (2.3, 0.16, 0.36, 1)
        [HDR] _MidColor   ("中段亮粉紫粒子色", Color) = (2.5, 0.58, 1.45, 1)
        [HDR] _InnerColor ("爆心亮白粉核心色", Color) = (3.4, 2.05, 2.85, 1)
        _GlobalIntensity  ("整体亮度倍率", Range(0.1, 3.0)) = 1.15
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstImplosionParticles"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float2 uv         : TEXCOORD0; // [0, 1]
                float4 seed       : TEXCOORD1; // x: 分层顺序, y: 散布/角度, z: 景深/长度个性, w: 形态/流股/裁剪
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localUV     : TEXCOORD0; // [-1, 1]
                nointerpolation half3 shapeCfg  : TEXCOORD1; // x: barHalfLen, y: invCapSpan, z: diamondMix
                nointerpolation half3 glowColor : TEXCOORD2;
                nointerpolation half3 coreColor : TEXCOORD3;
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
                float _DepthSpread;

                float _ParticleSize;
                float _BaseLength;
                float _StretchScale;
                float _EdgeFalloff;

                half4 _OuterColor;
                half4 _MidColor;
                half4 _InnerColor;
                float _GlobalIntensity;
            CBUFFER_END

            // 多股非对称 3D 弧线汇入轨迹：
            // 0.00~0.44 右侧主弧（右下->右上拱->爆心）
            // 0.44~0.70 下侧/左下弧（左下与正下->微弯上拱->爆心）
            // 0.70~0.88 左侧/左上弧（左上与左中->弧线俯冲->爆心）
            // 0.88~1.00 其余方位 360° 零散弧线粒子
            float3 EvalMultiStreamVS(float u, float4 seed, float streamSel, float L, float spread, float maxSafeZ, float randD, float randE)
            {
                float invU   = 1.0 - u;
                float z0     = min(_DepthSpread * lerp(0.18, 1.0, seed.z), maxSafeZ);
                float z1     = z0 * 0.44;
                float lenMul = lerp(0.72, 1.28, randD);

                float3 p0, p1;
                float  localSpread = spread;

                if (streamSel < 0.44)
                {
                    // 股1：右侧主弧（右下前景 -> 右上高拱 -> 爆心）
                    p0 = float3(L * lenMul, L * _StartDropY, z0);
                    p1 = float3(L * 0.46,   L * _ArchHeight, z1);
                }
                else if (streamSel < 0.70)
                {
                    // 股2：下侧 & 左下弧（左下/偏下前景 -> 向上弯折汇入爆心）
                    float sub = (streamSel - 0.44) * 3.846; // [0, 1]
                    float sx  = lerp(-0.85, 0.28, sub);
                    p0 = float3(L * sx * lenMul, -L * lerp(0.68, 0.92, randE) * lenMul, z0);
                    p1 = float3(L * (sx * 0.35 + 0.16), -L * 0.36, z1);
                    localSpread = spread * 1.15;
                }
                else if (streamSel < 0.88)
                {
                    // 股3：左侧 & 左上弧（左上/左中前景 -> 上拱俯冲汇入爆心）
                    float sub = (streamSel - 0.70) * 5.556; // [0, 1]
                    float sy  = lerp(0.72, -0.18, sub);
                    p0 = float3(-L * 0.92 * lenMul, L * sy * lenMul, z0);
                    p1 = float3(-L * 0.40, L * (sy * 0.55 + _ArchHeight * 0.58), z1);
                    localSpread = spread * 1.05;
                }
                else
                {
                    // 股4：其余方位零散星屑（360° 柔和弯曲汇入）
                    float ang = seed.y * 6.2831853 + randD * 1.3;
                    float s0, c0, s1, c1;
                    sincos(ang, s0, c0);
                    sincos(ang + 0.55, s1, c1); // 轻微逆时针弧度
                    float r0 = L * lerp(0.65, 1.25, randE);
                    p0 = float3(c0 * r0, s0 * r0 * 0.78, z0 * 0.85);
                    p1 = float3(c1 * r0 * 0.52, s1 * r0 * 0.46, z1);
                    localSpread = spread * 0.85;
                }

                // 二次贝塞尔（终点 P2 = 0）
                float3 basePos = (invU * invU) * p0 + (2.0 * invU * u) * p1;

                // 围绕各自主弧线的 3D 散布，汇入爆心时严格收拢到 (0,0,0)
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

                float randA     = frac(seed.z * 5.173 + seed.w * 2.917); // 尺寸随机
                float randB     = frac(seed.w * 7.319 + seed.y * 3.411); // 长宽比随机
                float randC     = frac(seed.y * 4.713 + seed.x * 6.137); // 形状与高光随机
                float randD     = frac(seed.z * 8.231 + seed.x * 1.733); // 起点距离扰动
                float randE     = frac(seed.w * 3.871 + seed.y * 5.623); // 纵向散布
                float streamSel = frac(seed.x * 17.31 + seed.y * 11.73 + seed.z * 5.47); // 与 seed.w 独立，调 _VisibleRatio 时各股均匀增减

                // 1. 双模式吸入：勾选 _Loop 持续循环汇入；关闭则有限粒子单次吸入，t=1 时全部吸空消失
                float u;
                float fadeIn;
                if (_Loop > 0.5)
                {
                    if (seed.w > _VisibleRatio)
                    {
                        o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                        o.shapeCfg    = half3(0.5h, 2.0h, 0.0h);
                        o.glowColor   = 0.0h;
                        o.coreColor   = 0.0h;
                        return o;
                    }
                    float speedMul = lerp(0.76, 1.30, randD);
                    float age      = frac(_Time.y * _LoopSpeed * speedMul + seed.x);
                    u              = pow(max(age, 0.0001), _SuctionPower);
                    fadeIn         = smoothstep(0.0, 0.12, age);
                }
                else
                {
                    float lifeEnd = lerp(0.42, 1.0, seed.x);
                    float localT  = t * rcp(max(lifeEnd, 0.001));
                    if (localT >= 1.0 || seed.w > _VisibleRatio)
                    {
                        o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                        o.shapeCfg    = half3(0.5h, 2.0h, 0.0h);
                        o.glowColor   = 0.0h;
                        o.coreColor   = 0.0h;
                        return o;
                    }
                    float uStart = (1.0 - seed.x) * _InitialFill;
                    u            = lerp(uStart, 1.0, pow(max(localT, 0.0001), _SuctionPower));
                    fadeIn       = (_FadeInEnd > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                }

                // 2. 爆发点 View Space 中心与安全透视前景深度
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = max(distToCam * 0.72, 0.0);

                float L      = _StreamLength * objScale;
                float spread = _StreamSpread * objScale;

                // 3. 采样 3D 多股弧线位置 + 真实透视投影屏幕切线方向
                float3 pos0  = EvalMultiStreamVS(u, seed, streamSel, L, spread, maxSafeZ, randD, randE);
                float3 pos1  = EvalMultiStreamVS(min(u + 0.015, 0.9999), seed, streamSel, L, spread, maxSafeZ, randD, randE);
                float3 vs0   = centerVS + pos0;
                float3 vs1   = centerVS + pos1;
                float  z0    = max(-vs0.z, 0.1);
                float  z1    = max(-vs1.z, 0.1);
                float2 vel2D = (vs1.xy * rcp(z1) - vs0.xy * rcp(z0)) * z0;

                float  velLen = length(vel2D);
                float2 fwd2D  = (velLen > 1e-5) ? (vel2D * rcp(velLen)) : float2(-1.0, 0.0);
                float2 side2D = float2(-fwd2D.y, fwd2D.x);

                // 4. 保持干脆利落的流光长条与尖片（临近爆心极速收尖吸入，不再切格点）
                float endPinch = 1.0 - smoothstep(0.84, 1.0, u);
                float shrink   = lerp(1.0, 0.24, u * u) * lerp(0.15, 1.0, endPinch);

                float sizeVar   = lerp(0.35, 1.80, randA * randA);
                float widthVal  = _ParticleSize * objScale * sizeVar * shrink;
                float aspectVar = lerp(0.32, 2.25, randB);
                float lengthVal = widthVal * max(1.15, _BaseLength * aspectVar + velLen * _StretchScale * lerp(0.4, 1.4, seed.z));

                float2 quadOff = fwd2D  * (i.positionOS.x * lengthVal)
                               + side2D * (i.positionOS.y * widthVal);

                float3 finalPosVS = vs0 + float3(quadOff, 0.0);
                o.positionHCS     = mul(UNITY_MATRIX_P, float4(finalPosVS, 1.0));

                float barHalfLen = saturate(lerp(0.20, 0.72, randB));
                float invCapSpan = rcp(max(1.0 - barHalfLen, 0.15));
                float diamondMix = saturate((0.65 - randB) * 1.4 + (randC - 0.5) * 0.6);
                o.shapeCfg       = half3((half)barHalfLen, (half)invCapSpan, (half)diamondMix);

                // 5. 颜色演进：外圈深绯红/洋红 -> 中段亮粉紫 -> 爆心亮白粉
                half  cT1      = (half)smoothstep(0.08, 0.65, u);
                half  cT2      = (half)smoothstep(0.55, 0.96, u);
                half3 glowCol  = lerp(_OuterColor.rgb, _MidColor.rgb, cT1);
                glowCol        = lerp(glowCol, _InnerColor.rgb, cT2);

                half  whiteMix = (half)smoothstep(0.55, 0.95, randC);
                half3 coreCol  = lerp(glowCol * 0.85h, _InnerColor.rgb, 0.45h + 0.55h * whiteMix);
                half  sparkAmp = (half)(lerp(0.55, 1.55, randA) * fadeIn * _GlobalIntensity);

                o.glowColor = glowCol * i.color.rgb * (i.color.a * sparkAmp);
                o.coreColor = coreCol * i.color.rgb * (i.color.a * sparkAmp * 0.88h);

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.localUV;

                // 利落的长条胶囊 + 菱形脆光片混合，彻底干净无格子断点
                float barX    = max(abs(uv.x) - (float)i.shapeCfg.x, 0.0) * (float)i.shapeCfg.y;
                float capsule = length(float2(barX, uv.y));
                float diamond = abs(uv.x) * 0.85 + abs(uv.y) * 1.10;
                float d       = lerp(capsule, diamond, (float)i.shapeCfg.z);

                clip(1.0 - d);

                half headBias = saturate(0.82h + (half)uv.x * 0.28h);
                half glowMask = pow(max(1.0h - (half)d, 0.0001h), (half)_EdgeFalloff);
                half uCore    = saturate((0.68h - (half)d) * 2.5h);
                half coreMask = uCore * uCore * (3.0h - 2.0h * uCore);

                half3 finalRGB = (i.glowColor * glowMask + i.coreColor * coreMask) * headBias;
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
