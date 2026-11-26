Shader "Custom/URP/HollowStarImplosion"
{
    Properties
    {
        [Header(Implosion Animation)]
        _Progress                ("收束进度(0大斜镂空->1闭合归正)", Range(0.0, 1.0)) = 0.0
        _EndFadeOut              ("闭合末段淡出区间(0常亮)", Range(0.0, 0.5)) = 0.0
        [ToggleUI] _AutoPlay     ("开启自动循环预览", Float) = 0
        _CycleSpeed              ("预览循环速度", Range(0.2, 4.0)) = 1.2
        [ToggleUI] _UseParticleAge ("粒子年龄驱动(需CustomStream UV.z)", Float) = 0

        [Space(10)]
        [Header(Size And Arm Proportions)]
        _StartScale      ("起始缩放(大)", Range(0.3, 1.5)) = 1.156
        _EndScale        ("结束缩放(小)", Range(0.2, 1.5)) = 0.90
        _WidthScale      ("横向臂宽比例", Range(0.4, 1.6)) = 1.10
        _HeightScale     ("纵向臂高比例", Range(0.4, 1.6)) = 1.00
        _TopScale        ("上臂长度比例(调小让上面更短)", Range(0.25, 1.5)) = 0.501
        _BottomExtend    ("下臂拉长比例(还原星铁不对称)", Range(0.7, 1.6)) = 1.08
        _StartHoleRadius ("起始镂空大小(越小框越厚)", Range(0.0, 0.90)) = 0.416
        _EndHoleRadius   ("结束镂空大小(越大镂空加剧/边越突出)", Range(0.0, 0.90)) = 0.689

        [Space(10)]
        [Header(HDR Colors)]
        [HDR] _CoreColor ("纯白星框核心色", Color) = (3.4, 3.6, 4.4, 1)
        [HDR] _RimColor  ("冷蓝紫霓虹描边色", Color) = (0.78, 0.22, 3.10, 1)
        [HDR] _GlowColor ("外扩散洋红紫微光", Color) = (1.15, 0.12, 1.90, 1)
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

        // 纯加法混合：直接叠加在 ChargeFlash 与 OuterPurpleMist 之上，不压黑底层白核
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "HollowStarImplosion"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv         : TEXCOORD0; // xy: Quad UV, z: 可选粒子生命周期 AgePercent
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS               : SV_POSITION;
                float4 qBaseAndQuad              : TEXCOORD0; // xy: 顶点预旋转/错切/缩放后的星芒坐标, zw: [-1, 1] 原始面片坐标
                nointerpolation float4 shapeA    : TEXCOORD1; // x: outerC, y: outerThresh, z: innerC, w: innerThresh
                nointerpolation float4 armGlow   : TEXCOORD2; // x: invTopScale, y: invBottomExt, z: invRimGo, w: invGlowGo
                half4  color                     : COLOR;     // rgb: 预乘顶点色/Alpha/末段淡出, a: hasHole(0/1)
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _EndFadeOut;
                float _AutoPlay;
                float _CycleSpeed;
                float _UseParticleAge;

                float _StartScale;
                float _EndScale;
                float _WidthScale;
                float _HeightScale;
                float _TopScale;
                float _BottomExtend;
                float _StartHoleRadius;
                float _EndHoleRadius;

                half4 _CoreColor;
                half4 _RimColor;
                half4 _GlowColor;
            CBUFFER_END

            // =========================================================================
            // 已定型参数烘焙常量（与 HollowStarImplosion.mat 数值完全等价）
            // =========================================================================
            // 缓动：_EaseCurve = -0.65 -> saturate(-0.65 * 0.5 + 0.5) = 0.175, _EasePower = 2.8, _HoleCloseSpeed = 1.12
            static const float EASE_BLEND       = 0.175;
            static const float EASE_POWER       = 2.8;
            static const float HOLE_CLOSE_SPEED = 1.12;

            // 旋转与错切：_StartAngle = -18°, _EndAngle = 0°, _StartSkew = 0.176
            static const float START_ANGLE_RAD  = -0.31415927; // radians(-18.0)
            static const float START_SKEW       = 0.176;

            // 镂空星芒 SDF 凹度、偏移与外描边/外发光同源超椭圆尖端半径（白星尖端 0.95，外描边 1.15，外发光 1.58）
            static const float GLOW_TIP_R       = 1.58;        // 外发光星尖半径（约白星 1.66x）
            static const float STAR_SHIFT_EPS   = 0.008;
            static const float LOG2_SHIFT_EPS   = -6.96578428; // log2(0.008)
            static const float LOG2_OUTER_R_EPS = -0.06190244; // log2(0.95 + 0.008)
            static const float LOG2_RIM_R_EPS   =  0.21163481; // log2(1.15 + 0.008) 外描边尖端半径 1.15
            static const float LOG2_GLOW_R_EPS  =  0.66721072; // log2(1.58 + 0.008) 外发光尖端半径 1.58
            static const float START_OUTER_C    = 0.607;
            static const float OUTER_C_DELTA    = -0.248;      // 0.359 - 0.607
            static const float START_INNER_C    = 0.522;
            static const float INNER_C_DELTA    = -0.090;      // 0.432 - 0.522

            // 抗锯齿、内描边、微光强度与面片扩边常量
            static const float EDGE_SOFTNESS    = 0.52;
            static const float INV_IN_RIM_W     = 26.26050420; // 1.0 / (0.14 * 0.32 * 0.85)
            static const half  GLOW_INTENSITY   = 0.784h;
            static const half  INV_QUAD_FADE    = 4.0h;        // 1.0 / 0.25 (_QuadEdgeFade = 0.25)
            static const float PAD_MARGIN_ADD   = 0.08;
            static const float INV_PAD_SAFE     = 1.33333333;  // 1.0 / (1.0 - 0.25)

            Varyings vert(Attributes i)
            {
                Varyings o;

                // 1. 保留全部动画驱动：_Progress / 粒子年龄 UV.z / 自动循环预览 + 非线性缓动
                float t = _Progress;
                if (_UseParticleAge > 0.5)
                {
                    t = i.uv.z;
                }
                else if (_AutoPlay > 0.5)
                {
                    t = frac(_Time.y * _CycleSpeed);
                }
                t = saturate(t);

                float easeIn   = pow(max(t, 0.0001), EASE_POWER);
                float easeOut  = 1.0 - pow(max(1.0 - t, 0.0001), EASE_POWER);
                float ease     = lerp(easeOut, easeIn, EASE_BLEND);
                float invEase  = 1.0 - ease;
                float holeEase = saturate(ease * HOLE_CLOSE_SPEED);

                half endAlpha = 1.0h;
                if (_EndFadeOut > 0.001)
                {
                    endAlpha = (half)(1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t));
                }

                // 2. 预计算旋转、错切、缩放、四臂比例与内外 SDF / 同源外发光等值面阈值
                float s, c;
                sincos(START_ANGLE_RAD * invEase, s, c);

                float skew     = START_SKEW * invEase;
                float scale    = max(lerp(_StartScale, _EndScale, ease), 0.05);
                float invScale = rcp(scale);

                float wScale = max(_WidthScale, 0.05);
                float hScale = max(_HeightScale, 0.05);
                float tScale = max(_TopScale, 0.1);
                float bScale = max(_BottomExtend, 0.1);

                float outerC      = START_OUTER_C + OUTER_C_DELTA * ease;
                float innerC      = START_INNER_C + INNER_C_DELTA * holeEase;
                float innerR      = lerp(_StartHoleRadius, _EndHoleRadius, holeEase);

                float outerRPow   = exp2(LOG2_OUTER_R_EPS * outerC);
                float outerThresh = outerRPow + exp2(LOG2_SHIFT_EPS * outerC);
                float innerThresh = pow(innerR + STAR_SHIFT_EPS, innerC) + exp2(LOG2_SHIFT_EPS * innerC);
                float invRimGo    = rcp(exp2(LOG2_RIM_R_EPS  * outerC) - outerRPow);
                float invGlowGo   = rcp(exp2(LOG2_GLOW_R_EPS * outerC) - outerRPow);

                o.color   = half4(i.color.rgb * (i.color.a * endAlpha), (half)step(0.002, innerR));
                o.shapeA  = float4(outerC, outerThresh, innerC, innerThresh);
                o.armGlow = float4(rcp(tScale), rcp(bScale), invRimGo, invGlowGo);

                // 3. 顶点自适应扩边（包住 GLOW_TIP_R 外发光星尖不切边）+ 线性坐标变换前置到顶点插值
                float  maxVert = hScale * max(tScale, bScale);
                float  rx      = GLOW_TIP_R * scale * wScale;
                float  ryMax   = GLOW_TIP_R * scale * maxVert;
                float  maxP_X  = max(abs(rx * c), ryMax * abs(skew * c - s)) + PAD_MARGIN_ADD;
                float  maxP_Y  = max(abs(rx * s), ryMax * abs(skew * s + c)) + PAD_MARGIN_ADD;
                float2 padXY   = max(float2(1.0, 1.0), float2(maxP_X, maxP_Y) * INV_PAD_SAFE);

                float2 rawQuad = i.positionOS.xy * 2.0;
                float2 p       = rawQuad * padXY;

                float qrY    = -p.x * s + p.y * c;
                float qx     = ((p.x * c + p.y * s) - qrY * skew) * (rcp(wScale) * invScale);
                float qyBase = qrY * (rcp(hScale) * invScale);
                o.qBaseAndQuad = float4(qx, qyBase, rawQuad);

                // 4. 固定广告牌朝向相机（兼容 Quad 与 SmokeTightOctagon）
                float3 paddedOS = float3(i.positionOS.xy * padXY, i.positionOS.z);
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float3 scaledOS = paddedOS * objScale;
                float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 面片四边防切边遮罩（无除法 smoothstep）
                half2 qt       = saturate((half)INV_QUAD_FADE - (half2)abs(i.qBaseAndQuad.zw) * (half)INV_QUAD_FADE);
                half2 edgeFade = qt * qt * (3.0h - 2.0h * qt);
                half  quadMask = edgeFade.x * edgeFade.y;

                // 2. 四臂上下不对称缩放（旋转/错切/宽高比例/整体缩放已在顶点完成）
                float2 q = i.qBaseAndQuad.xy;
                q.y *= (q.y >= 0.0) ? i.armGlow.x : i.armGlow.y;

                // 3. 无奇点平移欧氏 SDF：内外共享 1 次 log2(a)，并用 rsqrt 替代 sqrt + 除法
                float2 a    = abs(q) + STAR_SHIFT_EPS;
                float2 invA = rcp(a);
                float2 logA = log2(a);

                float4 sh = i.shapeA;

                float2 po  = exp2(logA * sh.x);
                float2 uo  = po * invA;
                float  dGo = po.x + po.y - sh.y;
                float  sdO = dGo * rsqrt(max(dot(uo, uo) * (sh.x * sh.x), 0.01));

                float2 pi  = exp2(logA * sh.z);
                float2 ui  = pi * invA;
                float  sdI = (pi.x + pi.y - sh.w) * rsqrt(max(dot(ui, ui) * (sh.z * sh.z), 0.01));

                // 4. 抗锯齿内外遮罩（兼容镂空半径调为 0 的无分支处理）
                float aaO = clamp(fwidth(sdO) * EDGE_SOFTNESS, 0.0015, 0.025);
                float aaI = clamp(fwidth(sdI) * EDGE_SOFTNESS, 0.0015, 0.025);

                half uO        = (half)saturate(0.5 - sdO * (0.5 * rcp(aaO)));
                half outerMask = uO * uO * (3.0h - 2.0h * uO);

                half uI        = (half)saturate(0.5 + sdI * (0.5 * rcp(aaI)));
                half innerHole = lerp(1.0h, uI * uI * (3.0h - 2.0h * uI), i.color.a);

                // 5. 分层着色：外描边与外发光直接使用同源超椭圆等值面 dGo，保持尖锐内凹收尖并严格跟随四臂比例缩短
                half uInRim    = saturate(1.0h + (half)(sdI * INV_IN_RIM_W));
                half inRimBand = uInRim * uInRim * (3.0h - 2.0h * uInRim);
                half inEdgeRim = inRimBand * (1.0h - innerHole) * outerMask;

                half uOutRim    = saturate(1.0h - (half)(dGo * i.armGlow.z));
                half outRimBand = uOutRim * uOutRim * (3.0h - 2.0h * uOutRim);
                half outEdgeRim = outRimBand * (1.0h - outerMask) * innerHole;

                half coreStar = outerMask * innerHole;
                half rimMask  = outEdgeRim + inEdgeRim * 0.85h;

                half uHalo    = saturate(1.0h - (half)(dGo * i.armGlow.w));
                half haloT    = uHalo * uHalo * (3.0h - 2.0h * uHalo);
                half haloMask = (haloT * haloT) * (innerHole * GLOW_INTENSITY);

                half3 finalRGB = (_CoreColor.rgb * coreStar
                                + _RimColor.rgb  * rimMask
                                + _GlowColor.rgb * haloMask) * (quadMask * i.color.rgb);

                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
