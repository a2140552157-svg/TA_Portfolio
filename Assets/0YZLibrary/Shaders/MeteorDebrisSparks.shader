Shader "Custom/URP/MeteorDebrisSparks"
{
    Properties
    {
        [HideInInspector]_RainBrightness("陨石雨亮度总系数",Float) = 1
        [Header(Charred Rock Debris)]
        _RockDarkColor("焦黑碎岩底色", Color) = (0.08, 0.055, 0.05, 1)
        [HDR]_RockEmberEdge("碎岩灼热边缘余烬色 (HDR)", Color) = (1.65, 0.38, 0.05, 1)
        _RockOpacity("碎岩不透明度", Range(0, 1)) = 0.96

        [Header(Flying Sparks)]
        [HDR]_SparkColor("飞溅火星高光色 (HDR)", Color) = (3.6, 1.45, 0.25, 1)
        _SparkIntensity("火星亮度倍率", Range(0, 3)) = 1.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+16"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MeteorDebrisSparksForward"
            Tags { "LightMode" = "UniversalForward" }

            // 原生 ParticleSystem + Custom Vertex Stream(StableRandomX):
            // 0 贴图 1 Draw Call 同时渲染焦黑棱角碎岩 + 炽热火星
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _RainBrightness;
                half4 _RockDarkColor;
                half4 _RockEmberEdge;
                float _RockOpacity;
                half4 _SparkColor;
                float _SparkIntensity;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 uv         : TEXCOORD0; // xy = Quad UV, z = StableRandomX (碎岩多边形随机种子)
                half4  color      : COLOR;     // r = 0焦黑碎岩 / 1火星, g = 余烬热度, a = 生命周期淡出
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2  localP     : TEXCOORD0;
                half4  data       : TEXCOORD1; // x = seed, y = emberHeat, z = fade, w = isSpark
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.localP     = (half2)(v.uv.xy * 2.0 - 1.0);
                o.data       = half4((half)v.uv.z, v.color.g, v.color.a, v.color.r);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half fade = i.data.z;
                clip(fade - 0.01h);

                half2 p       = i.localP;
                half  isSpark = i.data.w;

                if (isSpark > 0.5h)
                {
                    half d2   = dot(p * half2(1.55h, 0.95h), p * half2(1.55h, 0.95h));
                    half mask = saturate(1.0h - d2);
                    mask      = mask * mask * fade;
                    clip(mask - 0.008h);

                    half3 rgb = _SparkColor.rgb * (mask * (half)_SparkIntensity);
                    return half4(rgb * _RainBrightness, saturate(mask * 0.22h));
                }
                else
                {
                    half r     = length(p);
                    half seed  = i.data.x * 6.28318h;
                    half ang   = atan2(p.y, p.x);
                    half polyR = 0.64h + 0.19h * sin(ang * 3.0h + seed) + 0.11h * cos(ang * 5.0h - seed * 1.7h);
                    half mask  = smoothstep(polyR + 0.07h, polyR - 0.06h, r) * fade;
                    clip(mask - 0.02h);

                    half rimGlow = smoothstep(polyR * 0.45h, polyR, r) * saturate(-p.y * 0.5h + 0.5h) * i.data.y;
                    half3 col    = _RockDarkColor.rgb + _RockEmberEdge.rgb * rimGlow;
                    half  alpha  = saturate(mask * (half)_RockOpacity);
                    return half4((col * alpha + _RockEmberEdge.rgb * (rimGlow * mask * 0.35h)) * _RainBrightness, alpha);
                }
            }
            ENDHLSL
        }
    }
}
