Shader "0YZLibrary/Stage4RetreatAirflow"
{
    Properties
    {
        [NoScaleOffset] _WindTex("风带贴图", 2D) = "gray" {}
        [NoScaleOffset] _NoiseTex("风噪声贴图", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+28" "RenderType"="Transparent" }
        Pass
        {
            Name "RetreatAirflow"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_WindTex); SAMPLER(sampler_WindTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _FrustumScale, _CoreColor, _WingColor;
                float _RawProgress, _RetreatProgress, _FlowTime;
                float _TileU, _TileV, _FlowSpeed, _SoftnessLod;
                float _CrossSpread, _BottomFlare, _SheetWidth, _StartDepth;
                float _PushBackDepth, _WingNearBias, _StartOffsetY, _EndOffsetY;
                float _RetreatSpreadX, _CenterLead, _EdgeNoiseAmp, _RetreatSoftness;
                float _LateCenterOpen, _FadeInRatio, _FadeOutStart, _WideStrength;
                float _CloudStrength, _DetailStrength, _FineStrength, _MistStrength;
                float _CutThreshold, _DistortStrength, _CrestGlow, _MaxBrightness;
                float4 _MidColor;
                float _Opacity, _SurgeHold, _SurgeFill, _AdditiveGlow;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uvX : TEXCOORD0;
                nointerpolation float4 motion : TEXCOORD1;
                nointerpolation float timeEnv : TEXCOORD2;
            };

            Varyings Vert(float4 uv : TEXCOORD0)
            {
                Varyings o;
                float u = uv.x, v = uv.y, layer = uv.z, dir = layer < 0.5 ? 1.0 : -1.0;
                float p = saturate(_RetreatProgress), t = 1.0 - v;
                float2 p0 = float2(-dir * _CrossSpread, 1.95);
                float2 p1 = float2(-dir * _CrossSpread * 0.14, 0.36);
                float2 p2 = float2(dir * _BottomFlare * 0.18, -0.62);
                float2 p3 = float2(dir * _BottomFlare * 1.45, -1.25);
                float2 center = t*t*t * p0 + 3*t*t*v * p1 + 3*t*v*v * p2 + v*v*v * p3;
                float2 tangent = normalize(t*t * (p1 - p0) + 2*t*v * (p2 - p1) + v*v * (p3 - p2));
                float2 crossAxis = normalize(lerp(float2(1,0), float2(-tangent.y,tangent.x), 0.55));
                float halfW = _SheetWidth * lerp(1.18, 0.86, v);
                float2 nPos = center + crossAxis * ((u - 0.5) * 2.0 * halfW);
                float nx = nPos.x * lerp(1.0, _RetreatSpreadX, p);
                float ny = nPos.y + lerp(_StartOffsetY, _EndOffsetY, p);
                float zPos = _StartDepth + _PushBackDepth * p * (1.0 - _WingNearBias * v) + layer * 0.9;
                float3 posOS = float3(float2(nx,ny) * _FrustumScale.xy, zPos);
                o.positionCS = TransformObjectToHClip(posOS);
                o.uvX = float3(u, v, nx * _StartDepth / max(zPos, 0.1));
                o.motion = float4(p, layer, _FlowTime * _FlowSpeed, lerp(-0.78, 1.12, p));
                o.timeEnv = smoothstep(0, max(0.01, _FadeInRatio), _RawProgress) * (1.0 - smoothstep(_FadeOutStart, 1.0, _RawProgress));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float u = i.uvX.x, v = i.uvX.y, side = abs(i.uvX.z);
                float p = i.motion.x, layer = i.motion.y, flow = i.motion.z, retreatFront = i.motion.w;
                float dir = layer < 0.5 ? 1.0 : -1.0;
                float x = u + layer * 0.37, vTex = v + layer * 0.23;
                float3 nSlow = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(x * (_TileU * 0.78) + flow * 0.03 * dir, vTex * (_TileV * 0.68) - flow * 0.36), _SoftnessLod + 0.45).rgb;
                float macroR = nSlow.r;
                float uDist = x + ((macroR - 0.5) * 0.045 + (nSlow.b - 0.5) * 0.025) * _DistortStrength;
                float3 nFast = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(uDist * (_TileU * 1.35) - flow * 0.04 * dir, vTex * (_TileV * 1.15) - flow * 0.85), _SoftnessLod).rgb;
                float tearG = nFast.g, grainB = nFast.b;
                float surge = 1.0 - smoothstep(0.0, max(0.05, _SurgeHold), p);
                float centerBias = (1.0 - smoothstep(0.0, 0.72, side)) * _CenterLead * smoothstep(0.08, 0.38, p);
                float edgeNoise = (macroR - 0.5) * _EdgeNoiseAmp + (tearG - 0.5) * (_EdgeNoiseAmp * 0.55);
                // 两翼略晚退去，避免前缘在尾段提前撞上末端淡出区。
                float wingLag = smoothstep(0.40, 0.94, p) * smoothstep(0.08, 0.55, side) * 0.48;
                float retreatMask = smoothstep(0, max(0.06, _RetreatSoftness), v - retreatFront - centerBias + edgeNoise + wingLag);
                float sideEdge = lerp(0.24, 0.04, surge);
                float sideFade = smoothstep(0.0, sideEdge, u) * (1.0 - smoothstep(1.0 - sideEdge, 1.0, u));
                float tailFade = lerp(1.0 - smoothstep(0.88, 1.0, v), 1.0, surge);
                float lateCenterClear = 1.0 - smoothstep(0.45, 0.92, p) * (1.0 - smoothstep(0, 0.48, side)) * _LateCenterOpen;
                float mask = retreatMask * sideFade * tailFade * lateCenterClear * i.timeEnv;
                if (mask <= 0.001) discard;

                float th = saturate(_CutThreshold) * 0.58;
                float env = smoothstep(th, th + 0.52, macroR);
                float3 bands = 0;
                [branch] if (env > 0.001 || _FineStrength > 0.001)
                    bands = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(uDist * _TileU, vTex * _TileV - flow * 0.68), _SoftnessLod + v * 0.25 + layer * 0.20).rgb;
                float disp = lerp(1.0, smoothstep(0.08, 0.88, tearG), saturate(_DetailStrength * 0.65));
                float grain = lerp(1.0, lerp(0.65, 1.22, grainB), saturate(_DetailStrength * 0.55));
                float wideR = smoothstep(0.05, 0.92, bands.r) * env * disp * grain * _WideStrength;
                float wideG = smoothstep(0.06, 0.90, bands.g) * env * lerp(0.50, 1.25, smoothstep(0.12, 0.86, tearG)) * lerp(1.0, grain, 0.65) * _CloudStrength;
                float ribbon = smoothstep(0.08, 0.88, bands.b) * smoothstep(0.18, 0.78, macroR * 0.65 + tearG * 0.55) * _FineStrength;
                float mist = macroR * lerp(0.45, 1.15, tearG) * _MistStrength;
                float crestBand = smoothstep(0, 0.35, retreatMask) * (1.0 - smoothstep(0.35, 0.88, retreatMask));
                float surgeFill = surge * _SurgeFill * lerp(0.82, 1.25, macroR);
                float energy = wideR + wideG + ribbon + mist + surgeFill;
                // 起手低噪声区也要盖住底图，仍由补浓、整体透明度和时间包络控制。
                energy = max(energy, _SurgeFill * smoothstep(0.25, 0.65, surge));
                float alpha = saturate(energy * mask * _Opacity);
                float streakHot = saturate(wideR * 0.65 + wideG * 0.42 + ribbon * 0.78 + surge * 0.45);
                float3 baseCol = lerp(_MidColor.rgb, _CoreColor.rgb, smoothstep(0.16, 0.90, streakHot));
                float wingMix = smoothstep(0.24, 0.82, p) * saturate(v * 0.55 + side * 0.45 + 0.15);
                float3 col = lerp(baseCol, _WingColor.rgb, wingMix);
                float hotGlow = (smoothstep(0.32, 1.15, wideR + ribbon) * 0.85 + crestBand * _CrestGlow + surge * lerp(0.55, 1.20, macroR) * 0.80) * lerp(1.0, 0.16, p);
                float3 premul = min(col * alpha + _CoreColor.rgb * (hotGlow * mask * _AdditiveGlow), _MaxBrightness);
                return half4(premul, alpha);
            }
            ENDHLSL
        }
    }
}
