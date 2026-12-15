Shader "Custom/URP/MeteorSecondaryTrail"
{
    Properties
    {
        [HideInInspector]_RainBrightness("陨石雨亮度总系数",Float) = 1
        [Header(Noise Texture Reused)]
        _SmokeNoiseTex("烟火拖尾破边噪声 (T_SmokeNoise_RGBA_512)", 2D) = "gray" {}

        [Header(Volcanic Fire To Smoke Ramp)]
        [HDR]_HeadFireColor("拖尾前端炽火色 (HDR)", Color) = (2.85, 1.15, 0.16, 1)
        [HDR]_MidEmberColor("中段焦橙余焰色 (HDR)", Color) = (1.15, 0.32, 0.05, 1)
        _TailSmokeColor("后段暗棕炭烟色 (亮蓝天下清晰显影)", Color) = (0.28, 0.17, 0.13, 1)
        _SmokeShadowColor("烟团暗面体积色", Color) = (0.14, 0.10, 0.09, 1)

        [Header(Lumpy Smoke Erosion)]
        _NoiseTileU("沿拖尾烟团密度", Range(0.5, 16)) = 4.2
        _NoiseTileV("横向纹理缩放", Range(0.2, 4)) = 1.15
        _NoiseScrollSpeed("烟雾翻滚流速", Range(0, 6)) = 1.6
        _EdgeWarp("边缘凹凸波浪起伏度", Range(0, 0.85)) = 0.44
        _EdgeSoftness("边缘羽化柔度", Range(0.05, 0.6)) = 0.24
        _FireLength("前段火焰占比", Range(0.08, 0.65)) = 0.28
        _Opacity("整体烟火浓度", Range(0, 2.0)) = 0.95
        _HeadAdditiveMix("前端火焰加法自发光比例", Range(0, 1)) = 0.65

        [HideInInspector]_LodTier("LOD 级别 (0/1/2 脚本驱动)", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+12"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MeteorSecondaryTrailForward"
            Tags { "LightMode" = "UniversalForward" }

            // 原生 ParticleSystem Trails (Stretch)：前段 HDR 炽火自发光，中后段高遮蔽焦棕暗烟，亮蓝天下清晰显影
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_SmokeNoiseTex);
            SAMPLER(sampler_SmokeNoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _RainBrightness;
                half4 _HeadFireColor;
                half4 _MidEmberColor;
                half4 _TailSmokeColor;
                half4 _SmokeShadowColor;

                float _NoiseTileU;
                float _NoiseTileV;
                float _NoiseScrollSpeed;
                float _EdgeWarp;
                float _EdgeSoftness;
                float _FireLength;
                float _Opacity;
                float _HeadAdditiveMix;
                float _LodTier;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv         : TEXCOORD0; // x = 0 火球头 -> 1 烟尾 (Stretch模式), y = 横向 [0..1]
                half4  color      : COLOR;     // rgb = 粒子继承色, a = 拖尾与粒子叠加淡出
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvPacked   : TEXCOORD0; // xy = 原始(u,v), zw = 预滚动噪声 UV
                half4  cfg        : TEXCOORD1; // x = lifeOpacity, y = fireWeight, z = alphaScale, w = lodTier
                half3  smokeBase  : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(posWS);

                half u = (half)v.uv.x;
                // 利用世界 XZ 位置提供每条拖尾天然不同的噪声相位（世界空间拖尾点静止不漂移，多陨石零雷同）
                float worldPhase = (posWS.x * 0.073 + posWS.z * 0.117);
                float scroll     = _Time.y * _NoiseScrollSpeed;
                float2 noiseUV   = float2(
                    v.uv.x * _NoiseTileU - scroll * 0.35 + worldPhase,
                    v.uv.y * _NoiseTileV + worldPhase * 0.61
                );

                half fireEnd    = max((half)_FireLength, 0.06h);
                half fireWeight = smoothstep(fireEnd * 1.45h, 0.0h, u);
                half emberZone  = smoothstep(0.68h, fireEnd * 0.55h, u);

                half3 baseCol = lerp(_TailSmokeColor.rgb, _MidEmberColor.rgb, emberZone);
                baseCol       = lerp(baseCol, _HeadFireColor.rgb, saturate(fireWeight)) * v.color.rgb;

                half localAdditive = saturate(fireWeight * (half)_HeadAdditiveMix);
                half alphaScale    = 1.0h - localAdditive;

                half endTaper = smoothstep(0.0h, 0.04h, u) * smoothstep(1.0h, 0.65h, u);
                half lifeOp   = endTaper * v.color.a * (half)_Opacity;

                o.uvPacked  = float4(v.uv, noiseUV);
                o.cfg       = half4(lifeOp, saturate(fireWeight), alphaScale, (half)_LodTier);
                o.smokeBase = baseCol;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half lifeOp = i.cfg.x;
                clip(lifeOp - 0.005h);

                half u = (half)i.uvPacked.x;
                half v = (half)i.uvPacked.y;
                half edgeDist = abs(v - 0.5h) * 2.0h;

                half nEdge = 0.5h, nClump = 0.5h, nShade = 0.5h;

                [branch] if (i.cfg.w < 1.5h)
                {
                    half3 n = SAMPLE_TEXTURE2D(_SmokeNoiseTex, sampler_SmokeNoiseTex, i.uvPacked.zw).rgb;
                    nEdge = n.r; nClump = n.g; nShade = n.b;
                }
                else
                {
                    half wave = 0.5h + 0.5h * (half)sin(frac(i.uvPacked.z) * TWO_PI);
                    nEdge  = 0.35h + 0.30h * wave;
                    nClump = 0.45h + 0.25h * wave;
                    nShade = 0.55h;
                }

                half warpScale  = (half)_EdgeWarp * lerp(0.35h, 1.0h, smoothstep(0.05h, 0.55h, u));
                half edgeField  = edgeDist + (nEdge - 0.5h) * warpScale;
                half soft       = max((half)_EdgeSoftness, 0.04h);
                half ribbonMask = smoothstep(0.95h, 0.95h - soft * 1.4h, edgeField);

                half clumpDissolve = smoothstep(u * 0.72h - 0.18h, u * 0.72h + 0.28h, nClump + 0.32h);
                half finalMask     = ribbonMask * clumpDissolve * lifeOp;
                clip(finalMask - 0.006h);

                half  fireW       = i.cfg.y;
                half3 smokeShaded = lerp(_SmokeShadowColor.rgb, i.smokeBase, lerp(0.35h + 0.65h * nShade, 1.0h, fireW));
                smokeShaded      *= lerp(1.12h, 0.82h, edgeDist * (1.0h - fireW * 0.5h));

                half3 premulRGB = smokeShaded * finalMask;
                half  outAlpha  = saturate(finalMask * i.cfg.z);
                return half4(premulRGB * _RainBrightness, outAlpha);
            }
            ENDHLSL
        }
    }
}
