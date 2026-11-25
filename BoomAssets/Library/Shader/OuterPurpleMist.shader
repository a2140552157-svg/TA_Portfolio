Shader "Custom/URP/OuterPurpleMist"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("RGBA噪点图(复用T_SmokeNoise或sdCloud)", 2D) = "gray" {}

        [Space(10)]
        [Header(Overall Brightness)]
        _Brightness ("整体明暗程度", Range(0.0, 3.0)) = 0.65

        [Space(10)]
        [Header(Purple Nebula Palette)]
        [HDR] _InnerMistColor ("内圈淡紫粉雾色", Color) = (0.95, 0.24, 0.82, 1)
        [HDR] _OuterMistColor ("外圈深紫罗兰雾色", Color) = (0.30, 0.10, 0.62, 1)
        _DarkVeilColor        ("暗紫压底雾色(亮天空下防发飘)", Color) = (0.09, 0.02, 0.18, 1)
        _VeilOpacity          ("暗底实度(暗背景可设0变纯加法)", Range(0.0, 0.8)) = 0.28

        [Space(10)]
        [Header(Mist Shape And Softness)]
        _MistThreshold    ("雾团疏密阈值(越高越散)", Range(0.0, 0.65)) = 0.22
        _MistSoftness     ("雾边羽化柔度", Range(0.15, 1.0)) = 0.65
        _FalloffTightness ("外圈收束紧度(0更宽广 1更聚拢)", Range(0.0, 1.0)) = 0.35
        _InnerRecess      ("中心轻微避让(防叠加过曝)", Range(0.0, 1.0)) = 0.25
        _MistSoftLod      ("Mip柔和模糊级别(越高越糊越省带宽)", Range(0.0, 4.0)) = 2.5

        [Space(10)]
        [Header(Gentle Cosmic Drift)]
        _NoiseScale ("星云团块缩放", Range(0.4, 2.5)) = 1.0
        _RotSpeed   ("双层反向慢转速度", Range(-1.0, 1.0)) = 0.08
        _DriftSpeed ("云雾缓慢漂移速度", Range(0.0, 0.5)) = 0.05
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
                half2  localPos    : TEXCOORD0;
                float4 uvAB        : TEXCOORD1; // xy: 低频层A UV, zw: 交错层B UV（全部在顶点算完，片元零UV运算）
                half4  color       : COLOR;     // rgb 已预乘 alpha 与 _Brightness

                nointerpolation half invSoftness : TEXCOORD2;
            };

            // 内联三线性重复采样器：即便贴图资源误设成 Point，高 Mip 采样也始终丝滑无马赛克
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_OuterMist_Trilinear_Repeat);

            CBUFFER_START(UnityPerMaterial)
                float _Brightness;

                half4 _InnerMistColor;
                half4 _OuterMistColor;
                half4 _DarkVeilColor;
                float _VeilOpacity;

                float _MistThreshold;
                float _MistSoftness;
                float _FalloffTightness;
                float _InnerRecess;
                float _MistSoftLod;

                float _NoiseScale;
                float _RotSpeed;
                float _DriftSpeed;
            CBUFFER_END

            #define MIST_TWO_PI 6.28318530718

            Varyings vert(Attributes i)
            {
                Varyings o;

                float2 p   = i.positionOS.xy * 2.0;
                o.localPos = (half2)p;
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

                // 双层反向旋转 + 错向慢漂完全前置到顶点计算，片元直接硬件插值并支持 GPU 纹理预取
                float t    = _Time.y;
                float rotA = fmod(t * _RotSpeed, MIST_TWO_PI);
                float rotB = fmod(-t * _RotSpeed * 0.63 + 1.1, MIST_TWO_PI);

                float sA, cA, sB, cB;
                sincos(rotA, sA, cA);
                sincos(rotB, sB, cB);

                float2 pA = float2(p.x * cA - p.y * sA, p.x * sA + p.y * cA);
                float2 pB = float2(p.x * cB - p.y * sB, p.x * sB + p.y * cB);

                float2 driftA = frac(float2( t * _DriftSpeed,        -t * _DriftSpeed * 0.61));
                float2 driftB = frac(float2(-t * _DriftSpeed * 0.73,  t * _DriftSpeed * 0.89));

                o.uvAB = float4(
                    pA * (_NoiseScale * 0.42) + 0.5 + driftA,
                    pB * (_NoiseScale * 0.68) + 0.5 + driftB
                );

                o.invSoftness = (half)(1.0 / max(0.15, _MistSoftness));

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 1. 全程仅用半径平方 r2，零 sqrt / rsqrt / atan2 / sin / cos / pow / exp2 / 除法
                half r2 = dot(i.localPos, i.localPos);
                clip(0.98h - r2);

                // 2. 两次完全并行的高 Mip 采样（零纹理依赖、低带宽、硬件自动平滑柔化）
                half4 nA = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, i.uvAB.xy, _MistSoftLod);
                half4 nB = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_OuterMist_Trilinear_Repeat, i.uvAB.zw, _MistSoftLod);

                // 3. 纯多项式径向柔和消散 + 可选中心轻微避让
                half f          = saturate(1.0h - r2);
                half radialFade = (f * f) * lerp(1.0h, f, (half)_FalloffTightness);
                half innerMask  = lerp(1.0h, saturate(r2 * 3.2h), (half)_InnerRecess);

                // 4. 双层星云翻涌融合（复用贴图 G 柔云与 B/A 低频 Perlin）
                half cloudA   = nA.g * 0.65h + nA.b * 0.35h;
                half cloudB   = nB.g * 0.65h + nB.a * 0.35h;
                half cloudMix = cloudA * cloudB * 1.15h + (cloudA + cloudB) * 0.22h;

                half tMist       = saturate((cloudMix - (half)_MistThreshold) * i.invSoftness);
                half mistDensity = tMist * tMist * (3.0h - 2.0h * tMist) * radialFade * innerMask;

                // 5. 内暖粉紫 -> 外深紫罗兰双色星云渐变
                half  colorBlend = saturate(r2 * 0.85h + (nB.b - 0.5h) * 0.55h);
                half3 mistColor  = lerp(_InnerMistColor.rgb, _OuterMistColor.rgb, colorBlend);

                // 6. 极简预乘合成输出
                half  veilAlpha = saturate(mistDensity * (half)_VeilOpacity);
                half3 finalRGB  = (_DarkVeilColor.rgb * veilAlpha + mistColor * mistDensity) * i.color.rgb;

                return half4(finalRGB, veilAlpha * i.color.a);
            }
            ENDHLSL
        }
    }
}
