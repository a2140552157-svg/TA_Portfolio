Shader "Custom/URP/MeteorSecondaryFireball"
{
    Properties
    {
        [HideInInspector]_RainBrightness("陨石雨亮度总系数",Float) = 1
        [Header(Noise Texture Reused)]
        _NoiseTex("火焰扰动噪声 (T_SmokeNoise_RGBA_512)", 2D) = "gray" {}

        [Header(Colors HDR Premultiplied)]
        [HDR]_CoreColor("火核白黄高光色 (HDR)", Color) = (4.2, 2.75, 0.85, 1)
        [HDR]_RimColor("火球外缘炽橙色 (HDR)", Color) = (2.35, 0.62, 0.08, 1)
        _TailFlameColor("尾焰深橙色", Color) = (1.15, 0.25, 0.04, 1)

        [Header(Teardrop Flame Shape)]
        _Opacity("整体亮度不透明度", Range(0, 2.5)) = 1.15
        _AdditiveMix("自发光叠加比例", Range(0, 1)) = 0.72
        _FlameLickSpeed("尾焰舔动速度", Range(0.5, 12)) = 4.8
        _FlameNoiseAmp("尾焰扭动幅度", Range(0, 0.45)) = 0.16
        _CoreTightness("核心白炽聚光锐度", Range(1, 6)) = 2.6
        [Toggle]_FlipDirection("翻转水滴头尾方向", Float) = 0

        [HideInInspector]_LodTier("LOD 级别 (0/1/2 脚本驱动)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+18"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MeteorSecondaryFireballForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _RainBrightness;
                half4 _CoreColor;
                half4 _RimColor;
                half4 _TailFlameColor;
                float _Opacity;
                float _AdditiveMix;
                float _FlameLickSpeed;
                float _FlameNoiseAmp;
                float _CoreTightness;
                float _FlipDirection;
                float _LodTier;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                // 原生 ParticleSystem Stretched Billboard + Custom Vertex Stream:
                // xy = 粒子 UV (x = 沿速度轴: 0前鼻尖 -> 1后尾焰, y = 宽度 [0..1]), z = StableRandomX
                float3 uv         : TEXCOORD0;
                half4  color      : COLOR; // rgb = 粒子着色, a = ColorOverLifetime 淡入淡出
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvAndNoise : TEXCOORD0; // x = 宽 [0..1], y = 沿流向 [0鼻 -> 1尾], zw = 滚动噪声UV
                half4  data       : TEXCOORD1; // x = 淡出权重, y = lodTier, z = alphaScale, w = 0
                half3  tint       : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);

                float along  = (_FlipDirection > 0.5) ? (1.0 - v.uv.x) : v.uv.x;
                float across = v.uv.y;
                float seed   = v.uv.z;
                float scroll = _Time.y * _FlameLickSpeed;
                float2 noiseUV = float2(across * 1.4 + seed * 3.17, along * 1.8 - scroll * 0.45 + seed * 5.31);

                o.uvAndNoise = float4(across, along, noiseUV);
                o.data       = half4(v.color.a * (half)_Opacity, (half)_LodTier, 1.0h - (half)_AdditiveMix, 0.0h);
                o.tint       = v.color.rgb;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half lifeFade = i.data.x;
                clip(lifeFade - 0.005h);

                half u = (half)i.uvAndNoise.x; // 0..1 width
                half v = (half)i.uvAndNoise.y; // 0 = blunt leading nose, 1 = tapered flame tail
                half x = (u - 0.5h) * 2.0h;

                half noiseVal = 0.5h;
                [branch] if (i.data.y < 1.5h)
                {
                    noiseVal = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.uvAndNoise.zw).r;
                }

                // 气动水滴轮廓：前段 0~0.28 圆钝饱满，后段 0.28~1.0 尖锐拉长成火舌
                half frontMask = saturate(v * 3.5714h);
                half rearMask  = saturate((1.0h - v) * 1.3889h);
                half halfWidth = min(sqrt(max(frontMask, 1e-4h)), pow(max(rearMask, 1e-4h), 1.35h));

                half lickWarp  = (noiseVal - 0.5h) * (half)_FlameNoiseAmp * smoothstep(0.18h, 0.85h, v);
                half radial    = abs(x + lickWarp) * rcp(max(halfWidth, 0.02h));

                half bodyMask  = smoothstep(1.0h, 0.35h, radial) * smoothstep(0.0h, 0.06h, v) * smoothstep(1.0h, 0.82h, v);
                half alphaMask = bodyMask * lifeFade;
                clip(alphaMask - 0.006h);

                half2 coreDelta = half2(x * 1.35h, (v - 0.26h) * 2.15h);
                half  coreGlow  = pow(saturate(1.0h - length(coreDelta)), (half)_CoreTightness);

                half3 col = lerp(_RimColor.rgb, _TailFlameColor.rgb, smoothstep(0.32h, 0.88h, v));
                col       = lerp(col, _CoreColor.rgb, coreGlow) * i.tint;

                half3 premulRGB = col * alphaMask;
                half  outAlpha  = saturate(alphaMask * i.data.z * (1.0h - coreGlow * 0.65h));
                return half4(premulRGB * _RainBrightness, outAlpha);
            }
            ENDHLSL
        }
    }
}
