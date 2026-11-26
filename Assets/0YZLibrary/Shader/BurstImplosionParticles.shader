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
            #include "BurstParticleCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5]
                float4 seed       : TEXCOORD1; // x: 分层顺序, y: 散布/角度, z: 景深/长度个性, w: 形态/裁剪
            };

            struct Varyings
            {
                float4 positionHCS              : SV_POSITION;
                half2  localUV                  : TEXCOORD0; // [-1, 1]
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

            Varyings vert(Attributes i)
            {
                Varyings o;
                float4 seed = i.seed;

                // 1. 前置早退：被 _VisibleRatio 裁掉或单次模式已吸空的粒子直接跳过全部哈希与轨迹计算
                if (seed.w > _VisibleRatio)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.localUV     = 0.0h;
                    o.shapeCfg    = half3(0.5h, 2.0h, 0.0h);
                    o.glowColor   = 0.0h;
                    o.coreColor   = 0.0h;
                    return o;
                }

                float randD = frac(seed.z * 8.231 + seed.x * 1.733);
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
                    float lifeEnd = lerp(0.42, 1.0, seed.x);
                    float localT  = t * rcp(max(lifeEnd, 0.001));
                    if (localT >= 1.0)
                    {
                        o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                        o.localUV     = 0.0h;
                        o.shapeCfg    = half3(0.5h, 2.0h, 0.0h);
                        o.glowColor   = 0.0h;
                        o.coreColor   = 0.0h;
                        return o;
                    }
                    float uStart = (1.0 - seed.x) * _InitialFill;
                    u            = lerp(uStart, 1.0, pow(max(localT, 0.0001), _SuctionPower));
                    fadeIn       = (_FadeInEnd > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                }

                o.localUV = (half2)(i.positionOS.xy * 2.0);

                float randA     = frac(seed.z * 5.173 + seed.w * 2.917);
                float randB     = frac(seed.w * 7.319 + seed.y * 3.411);
                float randC     = frac(seed.y * 4.713 + seed.x * 6.137);
                float randE     = frac(seed.w * 3.871 + seed.y * 5.623);
                float streamSel = frac(seed.x * 17.31 + seed.y * 11.73 + seed.z * 5.47);

                // 2. 爆发点 View Space 中心与安全透视前景深度
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = distToCam * 0.72;

                // 3. 单次求控制点 + 解析贝塞尔切线（相比双采样省去近一半顶点分支、sincos 与 pow）
                float3 p0, p1;
                float2 scatterBase;
                ComputeMultiStreamControlPoints(
                    seed, streamSel, _StreamLength * objScale, _StreamSpread * objScale,
                    _StartDropY, _ArchHeight, _DepthSpread, maxSafeZ, randD, randE,
                    p0, p1, scatterBase
                );

                float3 pos0, pos1;
                EvalMultiStreamPosAndStep(u, p0, p1, scatterBase, pos0, pos1);

                float3 vs0   = centerVS + pos0;
                float3 vs1   = centerVS + pos1;
                float  z0    = max(-vs0.z, 0.1);
                float  z1    = max(-vs1.z, 0.1);
                float2 vel2D = (vs1.xy * rcp(z1) - vs0.xy * rcp(z0)) * z0;

                float  velLen = length(vel2D);
                float2 fwd2D  = (velLen > 1e-5) ? (vel2D * rcp(velLen)) : float2(-1.0, 0.0);
                float2 side2D = float2(-fwd2D.y, fwd2D.x);

                // 4. 利落流光长条与尖片尺寸计算
                float endPinch = 1.0 - smoothstep(0.84, 1.0, u);
                float shrink   = lerp(1.0, 0.24, u * u) * lerp(0.15, 1.0, endPinch);

                float sizeVar   = lerp(0.35, 1.80, randA * randA);
                float widthVal  = _ParticleSize * objScale * sizeVar * shrink;
                float aspectVar = lerp(0.32, 2.25, randB);
                float lengthVal = widthVal * max(1.15, _BaseLength * aspectVar + velLen * _StretchScale * lerp(0.4, 1.4, seed.z));

                float2 quadOff = fwd2D  * (i.positionOS.x * lengthVal)
                               + side2D * (i.positionOS.y * widthVal);

                o.positionHCS = mul(UNITY_MATRIX_P, float4(vs0 + float3(quadOff, 0.0), 1.0));

                float barHalfLen = saturate(lerp(0.20, 0.72, randB));
                float invCapSpan = rcp(max(1.0 - barHalfLen, 0.15));
                float diamondMix = saturate((0.65 - randB) * 1.4 + (randC - 0.5) * 0.6);
                o.shapeCfg       = half3((half)barHalfLen, (half)invCapSpan, (half)diamondMix);

                // 5. 颜色演进：外圈绯红 -> 中段亮粉紫 -> 爆心亮白粉
                half  cT1      = (half)smoothstep(0.08, 0.65, u);
                half  cT2      = (half)smoothstep(0.55, 0.96, u);
                half3 glowCol  = lerp(_OuterColor.rgb, _MidColor.rgb, cT1);
                glowCol        = lerp(glowCol, _InnerColor.rgb, cT2);

                half  whiteMix = (half)smoothstep(0.55, 0.95, randC);
                half3 coreCol  = lerp(glowCol * 0.85h, _InnerColor.rgb, 0.45h + 0.55h * whiteMix);
                half  sparkAmp = (half)(lerp(0.55, 1.55, randA) * fadeIn * _GlobalIntensity);

                o.glowColor = glowCol * sparkAmp;
                o.coreColor = coreCol * (sparkAmp * 0.88h);

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 全 FP16(half) 片元计算：复用 absUV，零冗余转换
                half2 uv    = i.localUV;
                half2 absUV = abs(uv);

                half barX    = max(absUV.x - i.shapeCfg.x, 0.0h) * i.shapeCfg.y;
                half capsule = length(half2(barX, absUV.y));
                half diamond = absUV.x * 0.85h + absUV.y * 1.10h;
                half d       = lerp(capsule, diamond, i.shapeCfg.z);

                clip(1.0h - d);

                half headBias = saturate(0.82h + uv.x * 0.28h);
                half glowMask = pow(max(1.0h - d, 0.0001h), (half)_EdgeFalloff);
                half uCore    = saturate((0.68h - d) * 2.5h);
                half coreMask = uCore * uCore * (3.0h - 2.0h * uCore);

                half3 finalRGB = (i.glowColor * glowMask + i.coreColor * coreMask) * headBias;
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
