Shader "Custom/URP/OuterPurpleMist"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(复用T_SmokeNoise或sdCloud)", 2D) = "gray" {}

        [Space(10)]
        [Header(Overall Brightness)]
        _Brightness ("整体明暗程度", Range(0.0, 3.0)) = 0.85

        [Space(10)]
        [Header(Burst Magenta And Purple Palette)]
        [HDR] _MagentaBurstColor ("发散洋红亮色", Color) = (2.45, 0.02, 0.45, 1)
        [HDR] _OuterCrimsonColor ("外缘猩红洋红色", Color) = (1.45, 0.01, 0.16, 1)
        [HDR] _PurpleMistColor   ("紫罗兰星云雾色", Color) = (0.34, 0.05, 1.75, 1)
        _DarkVeilColor           ("暗紫压底雾色(亮天空下防发飘)", Color) = (0.08, 0.01, 0.16, 1)
        _VeilOpacity             ("暗底实度(暗背景可设0变纯加法)", Range(0.0, 0.8)) = 0.30

        [Space(10)]
        [Header(Dual Color Balance)]
        _MagentaWeight     ("发散洋红强度占比", Range(0.0, 2.0)) = 1.15
        _PurpleWeight      ("紫罗兰星云强度占比", Range(0.0, 2.0)) = 1.05
        _ColorSeparation   ("双色分区清晰度(越高越分明)", Range(0.0, 1.0)) = 0.62
        _MagentaRadialBias ("外圈偏向洋红程度", Range(-0.6, 0.8)) = 0.22

        [Space(10)]
        [Header(Mist Shape And Softness)]
        _MistThreshold    ("雾团疏密阈值(越高越散)", Range(0.0, 0.65)) = 0.20
        _MistSoftness     ("雾边羽化柔度", Range(0.15, 1.0)) = 0.55
        _FalloffTightness ("外圈收束紧度(0更宽广 1更聚拢)", Range(0.0, 1.0)) = 0.32
        _InnerRecess      ("中心轻微避让(防叠加过曝)", Range(0.0, 1.0)) = 0.22
        _MistSoftLod      ("Mip柔和模糊级别(越高越糊越省带宽)", Range(0.0, 4.0)) = 1.35
        _BurstStretch     ("径向发散射线感", Range(0.0, 1.0)) = 0.65

        [Space(10)]
        [Header(Outward Burst Motion)]
        _NoiseScale               ("星云团块缩放", Range(0.4, 2.5)) = 1.05
        [IntRange] _BurstAngularTiling ("发散流束环向密度", Range(1, 8)) = 3
        _BurstRadialTiling        ("发散流束径向密度", Range(0.2, 2.0)) = 0.65
        _OutwardSpeed             ("向外爆发发散速度(正外扩 负内吸)", Range(-2.0, 3.0)) = 0.55
        _DistortStrength          ("星云柔和扭曲力度", Range(0.0, 0.35)) = 0.14
        _RotSpeed                 ("整体慢转速度", Range(-1.0, 1.0)) = 0.08
        _DriftSpeed               ("星云缓慢漂移速度", Range(0.0, 0.5)) = 0.05
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        // 预乘透明混合：_VeilOpacity > 0 时可在亮色天空下压出深紫氛围，为 0 时自动退化为纯加法
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "OuterPurpleMist"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localPos    : TEXCOORD0;
                float2 uvNebula    : TEXCOORD1; // 笛卡尔低频星云与双色分区UV（顶点算完，片元直接硬件插值）
                half4  color       : COLOR;     // rgb 已预乘 alpha 与 _Brightness

                nointerpolation float4 burstCfg    : TEXCOORD2; // x: angTiles, y: outwardFlow, z: rotTurn, w: burstLod
                nointerpolation half4  miscPrecomp : TEXCOORD3; // x: invSoftness, y: domainContrast, z: burstDistortX, w: burstDistortY
            };

            // 内联三线性重复采样器：确保极坐标接缝无缝且高 Mip 采样丝滑无马赛克
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_OuterMist_Trilinear_Repeat);

            CBUFFER_START(UnityPerMaterial)
                float _Brightness;

                half4 _MagentaBurstColor;
                half4 _OuterCrimsonColor;
                half4 _PurpleMistColor;
                half4 _DarkVeilColor;
                float _VeilOpacity;

                float _MagentaWeight;
                float _PurpleWeight;
                float _ColorSeparation;
                float _MagentaRadialBias;

                float _MistThreshold;
                float _MistSoftness;
                float _FalloffTightness;
                float _InnerRecess;
                float _MistSoftLod;
                float _BurstStretch;

                float _NoiseScale;
                float _BurstAngularTiling;
                float _BurstRadialTiling;
                float _OutwardSpeed;
                float _DistortStrength;
                float _RotSpeed;
                float _DriftSpeed;
            CBUFFER_END

            #define MIST_TWO_PI     6.28318530718
            #define MIST_INV_TWO_PI 0.15915494309

            Varyings vert(Attributes i)
            {
                Varyings o;

                float2 p   = i.positionOS.xy * 2.0;
                o.localPos = p;
                o.color    = half4(i.color.rgb * (i.color.a * (half)_Brightness), i.color.a);

                // 固定广告牌朝向相机（兼容 Unity Quad 与 SmokeTightOctagon.obj）
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(objToWorld._m00_m10_m20),
                    length(objToWorld._m01_m11_m21),
                    length(objToWorld._m02_m12_m22)
                );
                float3 scaledOS = i.positionOS.xyz * objScale;
                float3 centerVS = TransformWorldToView(objToWorld._m03_m13_m23);
                float3 posVS    = centerVS + float3(scaledOS.x, scaledOS.y, -scaledOS.z);
                o.positionHCS   = mul(UNITY_MATRIX_P, float4(posVS, 1.0));

                // 笛卡尔大尺度星云层：顶点预计算慢转 + 漂移，片元零 UV 运算
                float t    = _Time.y;
                float rotA = fmod(t * _RotSpeed, MIST_TWO_PI);
                float sA, cA;
                sincos(rotA, sA, cA);

                float2 pRot  = float2(p.x * cA - p.y * sA, p.x * sA + p.y * cA);
                float2 drift = frac(float2(t * _DriftSpeed, -t * _DriftSpeed * 0.67));
                o.uvNebula   = pRot * (_NoiseScale * 0.45) + 0.5 + drift;

                // 极坐标向外发散参数：整数环向平铺 + [0,1) 相位归约（无缝且长时间运行无精度漂移）
                float angTiles    = max(1.0, round(_BurstAngularTiling));
                float outwardFlow = frac(t * _OutwardSpeed * 0.45);
                float rotTurn     = frac(t * _RotSpeed * MIST_INV_TWO_PI * angTiles);
                float burstLod    = max(0.0, _MistSoftLod - 0.85);

                o.burstCfg = float4(angTiles, outwardFlow, rotTurn, burstLod);

                // 预计算片元常量（消除除法与重复插值）
                float domainContrast = lerp(1.0, 4.2, saturate(_ColorSeparation));
                o.miscPrecomp = half4(
                    (half)(1.0 / max(0.15, _MistSoftness)),
                    (half)domainContrast,
                    (half)(_DistortStrength * 0.65),
                    (half)_DistortStrength
                );

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 外接圆前置剔除（跳过 Quad 四角无效像素）
                float2 p  = i.localPos;
                float  r2 = dot(p, p);
                clip(0.98 - r2);

                float invR   = rsqrt(max(r2, 1e-6));
                float r      = r2 * invR;
                half  rH     = (half)r;
                half  r2H    = (half)r2;
                float uTheta = atan2(p.y, p.x + 1e-6) * MIST_INV_TWO_PI;

                // 2. 第 1 次采样：笛卡尔大尺度柔云 + 扭曲场 + 双色分区基底
                half4 nNebula = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, i.uvNebula, _MistSoftLod);

                // 中心奇点柔化，防止 r=0 处极坐标捏死
                half polarBlend = smoothstep(0.04h, 0.22h, rH);
                half2 warpVec   = (nNebula.ba * 2.0h - 1.0h) * polarBlend;

                // 3. 第 2 次采样：极坐标向外爆发发散层（rCurve - outwardFlow 实现从中心向外喷涌扩散）
                float rCurve   = r * (1.22 - 0.22 * r);
                float angBurst = uTheta * i.burstCfg.x + i.burstCfg.z + (float)(warpVec.x * i.miscPrecomp.z);
                float radBurst = rCurve * _BurstRadialTiling - i.burstCfg.y + (float)(warpVec.y * i.miscPrecomp.w);
                half4 nBurst   = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, float2(angBurst, radBurst), i.burstCfg.w);

                // 4. 径向柔和衰减 + 中心轻微避让
                half f          = saturate(1.0h - r2H);
                half radialFade = (f * f) * lerp(1.0h, f, (half)_FalloffTightness);
                half innerMask  = lerp(1.0h, saturate(r2H * 3.2h), (half)_InnerRecess);

                // 5. 合成蓬松星云 + 向外发散能量流束
                half softCloud  = nNebula.g * 0.65h + nNebula.r * 0.35h;
                half burstCloud = lerp(softCloud, nBurst.g * 0.52h + nBurst.r * 0.48h, polarBlend);
                half baseField  = lerp(softCloud * 0.65h + burstCloud * 0.35h,
                                       softCloud * 0.40h + burstCloud * 0.60h,
                                       (half)_BurstStretch);

                half tMist    = saturate((baseField - (half)_MistThreshold) * i.miscPrecomp.x);
                half mistMask = tMist * tMist * (3.0h - 2.0h * tMist) * radialFade * innerMask;

                // 爆发态径向流束：强化从星核向外冲出的能量感
                half burstRays = saturate(nBurst.r * 1.45h - 0.30h) * polarBlend;
                burstRays      = burstRays * burstRays;
                half rayMask   = burstRays * (0.45h + 0.55h * softCloud) * radialFade * innerMask * (half)_BurstStretch;

                // 6. 双色空间交错分离（发散洋红 vs 紫罗兰星云，不再糊成单一粉紫色）
                half domainNoise  = nNebula.b * 0.58h + lerp(nNebula.a, nBurst.b, polarBlend) * 0.42h;
                half domainVal    = saturate(domainNoise + (rH - 0.42h) * (half)_MagentaRadialBias);
                half magentaShare = saturate((domainVal - 0.5h) * i.miscPrecomp.y + 0.5h);
                magentaShare      = magentaShare * magentaShare * (3.0h - 2.0h * magentaShare);
                half purpleShare  = 1.0h - magentaShare;

                // 洋红发散层（云团分区 + 径向发散流束）与紫罗兰层独立叠加
                half purpleDensity  = mistMask * (0.06h + 0.94h * purpleShare) * (half)_PurpleWeight;
                half magentaDensity = (mistMask * (0.05h + 0.95h * magentaShare)
                                     + rayMask  * (0.30h + 0.70h * magentaShare)) * (half)_MagentaWeight;

                // 洋红由内核灼热霓虹洋红向外过渡到浓烈猩红洋红；紫色内亮外深
                half  crimsonBlend = saturate(r2H * 1.05h + (nNebula.a - 0.5h) * 0.35h);
                half3 magentaCol   = lerp(_MagentaBurstColor.rgb, _OuterCrimsonColor.rgb, crimsonBlend);
                half3 purpleCol    = _PurpleMistColor.rgb * lerp(1.12h, 0.72h, r2H);

                half3 glowRGB = magentaCol * magentaDensity + purpleCol * purpleDensity;

                // 7. 预乘透明输出
                half  totalDensity = saturate(mistMask + rayMask * 0.35h);
                half  veilAlpha    = saturate(totalDensity * (half)_VeilOpacity);
                half3 finalRGB     = (_DarkVeilColor.rgb * veilAlpha + glowRGB) * i.color.rgb;

                return half4(finalRGB, veilAlpha * i.color.a);
            }
            ENDHLSL
        }
    }
}
