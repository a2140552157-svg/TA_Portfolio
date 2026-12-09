Shader "Custom/URP/BurstChromaticStreaks"
{
    Properties
    {
        [Header(Explosion Timing Continuous Expand)]
        _Progress         ("爆发喷射进度(0中心炸开->1持续外扩消散)", Range(0.0, 1.0)) = 0.45
        _ExpandPower      ("初段喷射急刹曲率(越高初期弹出越猛)", Range(1.0, 4.0)) = 2.0
        _StartRadius      ("起始喷射范围半径", Range(0.3, 4.0)) = 0.83
        _EndRadius        ("初段基准覆盖半径", Range(1.5, 24.0)) = 6.5
        _ContinuousExpand ("全程持续外扩惯性增量(后段不刹停)", Range(0.0, 15.0)) = 2.6
        _FadeInEnd        ("初段淡入区间(0硬切瞬现)", Range(0.0, 0.4)) = 0.24
        _EndFadeOut       ("末段淡出区间(0不淡出)", Range(0.0, 0.6)) = 0.32

        [Space(10)]
        [Header(Radial And Angular Repetition)]
        _AngularRepeat ("角度方向重复数(自动取整无接缝)", Range(3.0, 36.0)) = 12.0
        _RadialRepeat  ("径向方向重复数(越小单根飘带越长)", Range(0.35, 4.5)) = 0.93
        _OutwardSpeed  ("从中心向外延伸流动速度", Range(0.0, 6.0)) = 1.55
        _SpawnDensity  ("飘带随机出现密度(0稀疏->1密集)", Range(0.15, 1.0)) = 0.65
        _RandomSeed    ("随机排布种子", Range(0.0, 100.0)) = 44.9

        [Space(10)]
        [Header(Soft Silk Ribbon Shape And Gentle Distortion)]
        _InnerLimit       ("爆心避让内圈半径", Range(0.02, 0.60)) = 0.12
        _OuterLimit       ("外圈收隐边界半径", Range(0.55, 1.35)) = 0.61
        _RibbonWidth      ("单条飘带宽度(占扇区比例)", Range(0.10, 0.75)) = 0.23
        _RibbonLength     ("单条飘带长度(占径向单元比例)", Range(0.40, 0.98)) = 0.94
        _RibbonTwist      ("飘带丝绸扭转起伏波数", Range(0.5, 3.5)) = 1.50
        _SilkVeilSoftness ("飘带薄纱柔化度(越高越柔和朦胧)", Range(0.25, 2.5)) = 0.81
        _SilkRimStrength  ("飘带丝绸折边流光权重", Range(0.0, 2.0)) = 0.15
        _DistortAmp       ("飘带轻微流体扭曲幅度(角度偏移)", Range(0.0, 0.08)) = 0.034
        _DistortScale     ("扭曲波形疏密频率", Range(1.0, 12.0)) = 4.72

        [Space(10)]
        [Header(Output Brightness)]
        _GlobalIntensity  ("整体发光亮度倍率", Range(0.1, 4.0)) = 1.45

        [Space(10)]
        [Header(Screen Space Distance Compensation)]
        _ScreenSpaceLock ("视距补偿锁定屏幕占比(0纯3D->1锁定满屏)", Range(0.0, 1.0)) = 0.88
        _RefViewDistance ("视距补偿基准距离(米,起爆前初始视距)", Range(0.2, 20.0)) = 0.92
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

        // 纯加法柔光叠加：薄纱丝带直接叠在黑球与白气之上，通透发光不脏底色
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstChromaticStreaks"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 已定型的黄 / 荧光黄绿 / 炽橙 HDR 配色直接固化为编译期常量（零 CBUFFER / 零插值寄存器开销）
            static const half3 kCoreYellow   = half3(2.85h, 2.15h, 0.42h);
            static const half3 kTangentGreen = half3(1.45h, 2.75h, 0.22h);
            static const half3 kOuterOrange  = half3(3.10h, 0.85h, 0.12h);

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS              : SV_POSITION;
                float2 normP                    : TEXCOORD0; // 以 outerR 归一化的局部坐标（1.0 = 当前外缘）
                nointerpolation float4 animCfg  : TEXCOORD1; // x: angRepeat(int), y: radRepeat, z: flowOut, w: maxR2
                nointerpolation float4 shapeCfg : TEXCOORD2; // x: baseHalfW, y: baseHalfL, z: innerLimit, w: outerLimit
                nointerpolation float4 silkCfg  : TEXCOORD3; // x: softInv2, y: rimK2, z: twistRad, w: minR2
                half3  color                    : COLOR;     // rgb: 预乘顶点色、Alpha、淡入淡出与全局亮度
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _ExpandPower;
                float _StartRadius;
                float _EndRadius;
                float _ContinuousExpand;
                float _FadeInEnd;
                float _EndFadeOut;

                float _AngularRepeat;
                float _RadialRepeat;
                float _OutwardSpeed;
                float _SpawnDensity;
                float _RandomSeed;

                float _InnerLimit;
                float _OuterLimit;
                float _RibbonWidth;
                float _RibbonLength;
                float _RibbonTwist;
                float _SilkVeilSoftness;
                float _SilkRimStrength;
                float _DistortAmp;
                float _DistortScale;

                float _GlobalIntensity;

                float _ScreenSpaceLock;
                float _RefViewDistance;
            CBUFFER_END

            // 零 SFU 纯 ALU 哈希：跨 PC / 移动端一致
            float4 StreakHash42(float2 p)
            {
                float4 p4 = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
                p4 += dot(p4, p4.wzxy + 33.33);
                return frac((p4.xxyz + p4.yzzw) * p4.zywx);
            }

            float StreakHash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // 单层平滑 2D 值噪声（输入 2D 单位方向向量 dir + 半径，360° 天然零接缝，比双层省一半 ALU）
            float SmoothDistortNoise(float2 p)
            {
                float2 i0 = floor(p);
                float2 f  = frac(p);
                float2 u  = f * f * (3.0 - 2.0 * f);

                float a = StreakHash21(i0);
                float b = StreakHash21(i0 + float2(1.0, 0.0));
                float c = StreakHash21(i0 + float2(0.0, 1.0));
                float d = StreakHash21(i0 + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 精简瘦身版薄纱飘带评估：
            // - 两端柔隐固化为纯乘法四次方包络（省掉 pow + 3 次 smoothstep + 2 次 lerp + 1 个插值寄存器）
            // - 双折边合并为单次 sincos + 倍角公式（SFU 三角函数直降 80%）
            // - 颜色固化为常量黄/黄绿/炽橙双向渐变（省掉圆周 sin + 2 次三通道 lerp + 1 个插值寄存器）
            half3 EvaluateRibbonLayer(
                float angle01,
                float radialCoord,
                float angRepeat,
                float sectorShift,
                float baseHalfW,
                float baseHalfL,
                float rComp,
                float seedOffset,
                float3 silkParams) // x: softInv2, y: rimK2, z: twistRad
            {
                float aScaled = angle01 * angRepeat + sectorShift;
                float secId   = floor(aScaled);
                float localU  = aScaled - secId;

                // angle01 ∈ [0,1), sectorShift ∈ {0, 0.5} -> 单次条件回绕完成 360° 零接缝取模（零除法）
                secId = (secId >= angRepeat) ? (secId - angRepeat) : secId;

                float bandId = floor(radialCoord);
                float localV = radialCoord - bandId;

                float4 h = StreakHash42(float2(secId + seedOffset, bandId + _RandomSeed * 1.73));
                if (h.x > _SpawnDensity) return 0.0h;

                // 动态约束每条飘带中心活动域，任意长宽滑杆下绝不触碰极坐标单元硬边界
                float lenMul = lerp(0.78, 1.00, h.w);
                float widMul = lerp(0.75, 1.20, frac(h.y * 7.13 + h.w * 3.91));
                float halfW  = min(baseHalfW * widMul * rComp, 0.48);
                float halfL  = min(baseHalfL * lenMul, 0.485);

                float centerU = lerp(halfW + 0.015, 0.985 - halfW, h.y);
                float centerV = lerp(halfL + 0.010, 0.990 - halfL, h.z);

                float du = (localU - centerU) * rcp(halfW);
                float dv = (localV - centerV) * rcp(halfL);

                float absU = abs(du);
                float absV = abs(dv);
                if (absU >= 1.0 || absV >= 1.0) return 0.0h;

                // 1. 固化后的两头极透柔隐包络（等价于两端透明度=0、曲率≈1.8 的柔雾收尾，纯乘法零 pow）
                half vS      = 1.0h - (half)absV;
                half vBell   = vS * vS * (3.0h - 2.0h * vS);
                half endFade = vBell * vBell;
                if (endFade <= 0.002h) return 0.0h;

                // 2. 单次 sincos + 倍角公式构造丝绸双折边（替代原 4 次 sin/cos 与 eMid，形态柔顺且极省 SFU）
                float sT, cT;
                sincos((dv * 0.5 + 0.5) * silkParams.z + h.y * 6.2831853, sT, cT);
                float waveSub = 0.24 * sT * cT; // 0.12 * sin(2 * phase)
                float e1      =  sT * 0.56 + waveSub;
                float e2      = -(sT * 0.78 + cT * 0.62) * 0.56 - waveSub * 0.7;

                half cellSoftU = 1.0h - (half)absU;
                cellSoftU      = cellSoftU * cellSoftU * (3.0h - 2.0h * cellSoftU);

                // 薄纱本体 + 丝绸双折边（Lorentzian 柔和羽化）
                float eLo      = min(e1, e2);
                float eHi      = max(e1, e2);
                float outDist  = max(0.0, max(eLo - du, du - eHi));
                half  veilBody = (half)rcp(1.0 + outDist * outDist * silkParams.x) * 0.42h;

                float d1   = du - e1;
                float d2   = du - e2;
                half  rim1 = (half)rcp(1.0 + d1 * d1 * silkParams.y);
                half  rim2 = (half)rcp(1.0 + d2 * d2 * silkParams.y);

                half totalAlpha = (veilBody + (rim1 + rim2) * (0.50h * (half)_SilkRimStrength))
                                * cellSoftU * endFade;
                if (totalAlpha <= 0.002h) return 0.0h;

                // 3. 固化后的黄 / 荧光黄绿 / 炽橙双向渐变（零 sin，仅 2 次三通道 lerp）
                half flipSign = (h.w > 0.5) ? 1.0h : -1.0h;
                half sidePos  = saturate((half)(du * flipSign * 0.5 + 0.5));
                half radT     = (half)(dv * 0.5 + 0.5);

                half  orangeW = saturate(radT * 0.74h + (1.0h - sidePos) * 0.42h);
                half  greenW  = saturate((sidePos * 0.68h + (flipSign > 0.0h ? rim1 : rim2) * 0.45h + ((half)h.z - 0.5h) * 0.30h)
                              * (0.95h - radT * 0.42h));

                half3 col    = lerp(kCoreYellow, kOuterOrange, orangeW);
                col          = lerp(col, kTangentGreen, greenW * 0.72h);
                half  ampVar = (half)lerp(0.72, 1.28, frac(h.x * 13.7 + h.z * 5.3));

                return col * (totalAlpha * ampVar);
            }

            Varyings vert(Attributes i)
            {
                Varyings o;

                // 1. 时间轴驱动淡入淡出：完全消散时顶点直接坍缩跳过全部片元（零填充率开销）
                float t       = saturate(_Progress);
                float fadeIn  = (_FadeInEnd  > 0.001) ? smoothstep(0.0, _FadeInEnd, t) : 1.0;
                float fadeOut = (_EndFadeOut > 0.001) ? (1.0 - smoothstep(1.0 - _EndFadeOut, 1.0, t)) : 1.0;
                float fade    = fadeIn * fadeOut;

                if (fade * (float)i.color.a <= 0.0001 || _GlobalIntensity <= 0.001)
                {
                    o.positionHCS = float4(0.0, 0.0, -2.0, 1.0);
                    o.normP       = 0.0;
                    o.animCfg     = 0.0;
                    o.shapeCfg    = 0.0;
                    o.silkCfg     = 0.0;
                    o.color       = 0.0h;
                    return o;
                }

                // 持续外扩不刹停（与黑雾/白气节奏匹配）
                float expandEase = 1.0 - pow(max(1.0 - t, 0.0001), _ExpandPower);
                float outerR     = lerp(_StartRadius, _EndRadius, expandEase) + _ContinuousExpand * t;

                float angRepeat = max(round(_AngularRepeat), 2.0);
                float radRepeat = max(_RadialRepeat, 0.25);
                float maxR      = _OuterLimit + 0.14;
                float minR      = max(0.0, _InnerLimit - 0.02);

                float softInv = rcp(max(_SilkVeilSoftness * 0.34, 0.06));
                float rimK    = rcp(max(_SilkVeilSoftness * 0.16, 0.025));

                o.animCfg  = float4(angRepeat, radRepeat, t * _OutwardSpeed, maxR * maxR);
                o.shapeCfg = float4(
                    max(_RibbonWidth  * 0.5, 0.04),
                    max(_RibbonLength * 0.5, 0.15),
                    _InnerLimit,
                    _OuterLimit
                );
                o.silkCfg  = float4(softInv * softInv, rimK * rimK, 3.14159265 * _RibbonTwist, minR * minR);
                o.color    = i.color.rgb * (i.color.a * (half)(fade * _GlobalIntensity));

                // 2. 紧贴外接圆扩边 + 相机广告牌
                float padScale = max(maxR + 0.04, 1.10);
                float quadRad  = outerR * padScale;
                o.normP        = i.positionOS.xy * (2.0 * padScale);

                float3   paddedOS   = float3(i.positionOS.xy * quadRad, i.positionOS.z);
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3   objScale   = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                // 视距自适应补偿：与黑洞气环同步保持满屏张力（保留真实 3D 深度与排序，零片元开销）
                float  viewDist = max(-centerVS.z, 0.1);
                float  distComp = lerp(1.0, viewDist * rcp(max(_RefViewDistance, 0.1)), saturate(_ScreenSpaceLock));
                float3 scaledOS = paddedOS * (objScale * distComp);
                float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 入口 3 指令同时剔除大中心空洞与外接四角（在 rsqrt 与 atan2 之前早退）
                float2 p  = i.normP;
                float  r2 = dot(p, p);
                clip(min(i.animCfg.w - r2, r2 - i.silkCfg.w));

                float  invR = rsqrt(max(r2, 1e-6));
                float  r    = r2 * invR;

                // 内外径柔顺收隐
                half uIn  = saturate((half)((r - i.shapeCfg.z) * 4.5));
                half uOut = saturate((half)((i.shapeCfg.w + 0.12 - r) * 4.1666667));
                half envR = (uIn * uIn * (3.0h - 2.0h * uIn)) * (uOut * uOut * (3.0h - 2.0h * uOut));
                clip(envR - 0.002h);

                float2 dir     = p * invR;
                float  angle01 = atan2(dir.y, dir.x) * 0.15915494 + 0.5;

                // 2. 单层无缝流体轻微扭曲（360° 零接缝，省去第二层噪声 4 次哈希）
                float flowOut = i.animCfg.z;
                if (_DistortAmp > 0.0001)
                {
                    float2 dCoord = dir * _DistortScale + float2(r * 1.9 - flowOut * 0.55, -r * 1.5 + flowOut * 0.40);
                    angle01 = frac(angle01 + (SmoothDistortNoise(dCoord) - 0.5) * _DistortAmp);
                }

                // 3. 双错峰半格偏移柔和飘带层叠加
                float angRepeat   = i.animCfg.x;
                float radialCoord = r * i.animCfg.y - flowOut;
                float rComp       = rsqrt(max(r, 0.28));

                half3 colA = EvaluateRibbonLayer(
                    angle01, radialCoord, angRepeat, 0.0,
                    i.shapeCfg.x, i.shapeCfg.y, rComp, 0.0, i.silkCfg.xyz
                );
                half3 colB = EvaluateRibbonLayer(
                    angle01, radialCoord + 0.5, angRepeat, 0.5,
                    i.shapeCfg.x, i.shapeCfg.y, rComp, 53.7, i.silkCfg.xyz
                );

                half3 finalRGB = (colA + colB * 0.88h) * (envR * i.color);
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
