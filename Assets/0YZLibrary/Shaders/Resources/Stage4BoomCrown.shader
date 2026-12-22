Shader "0YZLibrary/Stage4BoomCrown"
{
    Properties
    {
        [NoScaleOffset] _WindTex("风带贴图", 2D) = "gray" {}
        [NoScaleOffset] _NoiseTex("噪声贴图", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+24" "RenderType"="Transparent" }
        Pass
        {
            Name "Stage4BoomCrown"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            TEXTURE2D(_WindTex); SAMPLER(sampler_WindTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor, _MidColor, _EdgeColor;
                float _BurstTime, _BoomProgress, _BoomEnv, _StartExpand;
                float _EndExpand, _BottomExpandMul, _ExpandPower, _InnerLag;
                float _MinRingWidth, _StartHeightScale, _EndHeightScale;
                float _LatTravel, _NearCameraFade;
                float _BottomRadius, _TopRadius, _Height, _ArcAngleDeg;
                float _DepthScale, _FlarePower, _HeightPower, _RadiusJitter;
                float _LatMin, _LatMax, _LatMinSoft, _LatMaxSoft;
                float _EdgeNoiseAmp, _RadialRepeatU, _WindTilePerSpike, _RepeatV;
                float _BurstSpeed, _NoiseLod, _DistortStrength, _SpikeShape;
                float _SpikeWidth, _SpikeJitter, _WideStrength, _CloudStrength;
                float _DetailStrength, _FineStrength, _RootCoreStrength, _CutThreshold;
                float _SoftDepthFade, _AdditiveGlow, _MaxBrightness, _Opacity;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 motion : TEXCOORD1;
                nointerpolation float boomEnv : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                nointerpolation float waveP : TEXCOORD4;
                nointerpolation float exitFade : TEXCOORD5;
            };

            Varyings Vert(float4 uv : TEXCOORD0)
            {
                Varyings o;
                float u = uv.x, v = uv.y, layer = uv.z;
                float closedLoop = smoothstep(354.5, 358.0, _ArcAngleDeg);
                float angleU = _ArcAngleDeg >= 360.0 && u > 0.9999 ? 0.0 : u;
                float phi = 1.5707963 + (angleU - 0.5) * radians(_ArcAngleDeg);
                float wt = _BurstTime * _BurstSpeed * lerp(1.0, 0.84, layer);
                float p = saturate(_BoomProgress);
                float waveP = 1.0 - pow(1.0 - p, max(0.25, _ExpandPower));
                float innerP = pow(waveP, max(0.25, _InnerLag));
                float rInner = max(0.1, _BottomRadius * lerp(_StartExpand, _EndExpand * max(1.0, _BottomExpandMul), innerP));
                float rOuterBase = _TopRadius * lerp(_StartExpand, max(_StartExpand + 0.05, _EndExpand), waveP);
                float rOuter = max(rInner + max(4.0, _MinRingWidth * lerp(1.0, 0.55, waveP)), rOuterBase);
                float flare = pow(max(v, 1e-4), max(0.2, _FlarePower));
                float r = lerp(rInner, rOuter, flare) * (1.0 + 0.12 * layer);
                float hScale = lerp(_StartHeightScale, _EndHeightScale, waveP);
                float y = _Height * pow(max(v, 1e-4), max(0.2, _HeightPower)) * hScale * (1.0 + 0.08 * layer);
                float seamDamp = lerp(1.0, smoothstep(0.0, 0.08, min(u, 1.0 - u)), closedLoop);
                float wobble = (sin(phi * 5.0 + wt * 0.65 + layer * 2.1) * 0.6 + cos(phi * 9.0 - wt * 0.45) * 0.4) * _RadiusJitter * v * seamDamp;
                r *= max(0.35, 1.0 + wobble);
                float3 posOS = float3(cos(phi) * r, y, sin(phi) * r * _DepthScale);
                o.worldPos = TransformObjectToWorld(posOS);
                o.positionCS = TransformWorldToHClip(o.worldPos);
                o.waveP = waveP;
                // 内圈越过镜头后，远半圈仍会投影在地平线上。平视时让它从中心向两翼退去。
                float3 eyeOS = TransformWorldToObject(_WorldSpaceCameraPos);
                float eyeRadius = length(float2(eyeOS.x, eyeOS.z / max(0.01, _DepthScale)));
                float passed = smoothstep(eyeRadius, eyeRadius + max(4.0, eyeRadius * 0.65), rInner);
                o.exitFade = passed * (1.0 - smoothstep(0.55, 0.95, abs(UNITY_MATRIX_V[2].y)));
                o.uv = uv.xy;
                o.motion = float4(layer, wt, closedLoop, max(1.0, round(_RadialRepeatU)));
                o.boomEnv = _BoomEnv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float u = i.uv.x, v = i.uv.y, boomEnv = i.boomEnv;
                float layer = i.motion.x, wt = i.motion.y, closedLoop = i.motion.z, repU = i.motion.w;
                float uShift = u + layer * (0.5 / repU);
                float3 nSlow = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(uShift * max(1.0, round(repU * 0.5)) + layer * 0.29, v * (_RepeatV * 0.65) - wt * 0.38), _NoiseLod + 0.6).rgb;
                float macroR = nSlow.r;
                float uDist = uShift + ((macroR - 0.5) * 0.032 + (nSlow.b - 0.5) * 0.016) * _DistortStrength * smoothstep(0.0, 0.72, v);
                float3 nFast = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(uDist * repU + layer * 0.17, v * (_RepeatV * 1.15) - wt * 0.88), _NoiseLod).rgb;
                float tearG = nFast.g, grainB = nFast.b;

                //--------------------纬向范围与交错花瓣--------------------
                float waveP = i.waveP;
                float latShift = _LatTravel * waveP;
                float latMin = saturate(min(_LatMin, _LatMax - 0.02) + latShift * 0.65);
                float latMax = saturate(max(_LatMax, latMin + 0.02) + latShift * 0.25);
                float latSpan = max(0.04, latMax - latMin);
                float latU = saturate((v - latMin) / latSpan);
                float uSpike = lerp(uShift, uDist, 0.28);
                float cellU = frac(uSpike * repU);
                float dPetal = abs(cellU - 0.5) * 2.0;
                float petalReach = lerp(1.0, lerp(0.52, 1.16, macroR), _SpikeJitter);
                float w1 = max(0.05, (1.0 - saturate(latU / max(0.15, petalReach))) * _SpikeWidth);
                float primarySpike = 1.0 - smoothstep(w1 * 0.45, w1, dPetal);
                float dSub = abs(frac(uSpike * (repU * 2.0) + 0.37) - 0.5) * 2.0;
                float w2 = max(0.04, (1.0 - saturate(latU / max(0.12, petalReach * 0.72))) * (_SpikeWidth * 0.78));
                float subSpike = 1.0 - smoothstep(w2 * 0.45, w2, dSub);
                float baseConnect = 1.0 - smoothstep(0.0, 0.34, latU);
                float spikeMask = lerp(1.0, saturate(max(baseConnect * 0.88, max(primarySpike, subSpike * 0.38 * (1.0 - smoothstep(0.45, 0.85, latU))))), _SpikeShape);
                float edgeNoise = ((macroR - 0.5) * 0.65 + (tearG - 0.5) * 0.35) * _EdgeNoiseAmp;
                float bottomFade = smoothstep(latMin - max(0.005, _LatMinSoft), latMin + max(0.005, _LatMinSoft), v + edgeNoise * 0.30);
                bottomFade *= smoothstep(0.0, max(0.005, _LatMinSoft * 0.55), v);
                float topEdge = latMax + edgeNoise * latSpan;
                float topFade = 1.0 - smoothstep(topEdge - max(0.005, _LatMaxSoft), topEdge + 0.001, v);
                float arcFade = lerp(smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.88, 1.0, u)), 1.0, closedLoop);
                float camDist = length(_WorldSpaceCameraPos - i.worldPos);
                float nearFade = _NearCameraFade > 0.001 ? smoothstep(_NearCameraFade * 0.25, _NearCameraFade, camDist) : 1.0;
                float geoMask = bottomFade * topFade * spikeMask * arcFade * boomEnv * nearFade;
                float side = abs(GetNormalizedScreenSpaceUV(i.positionCS).x * 2.0 - 1.0);
                float retreat = smoothstep(0.62, 0.97, waveP);
                geoMask *= lerp(1.0, smoothstep(1.36 * retreat - 0.35, 1.36 * retreat, side + edgeNoise * 0.10), i.exitFade);
                if (geoMask <= 0.001) discard;

                float windU = uDist * repU * max(1.0, round(_WindTilePerSpike));
                float3 bands = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(windU, v * _RepeatV - wt * 0.72), _NoiseLod + v * 0.35 + layer * 0.30).rgb;
                float th = saturate(_CutThreshold) * 0.58; float env = smoothstep(th, th + 0.52, macroR);
                float disp = lerp(1.0, smoothstep(0.08, 0.88, tearG), saturate(_DetailStrength * 0.65));
                float grain = lerp(1.0, lerp(0.62, 1.25, grainB), saturate(_DetailStrength * 0.60));
                float wideR = smoothstep(0.05, 0.90, bands.r) * env * disp * grain * _WideStrength;
                float wideG = smoothstep(0.06, 0.90, bands.g) * env * lerp(0.50, 1.25, smoothstep(0.12, 0.86, tearG)) * _CloudStrength;
                float ribbon = smoothstep(0.08, 0.86, bands.b) * smoothstep(0.16, 0.78, macroR * 0.65 + tearG * 0.55) * _FineStrength;
                float rootCore = pow(1.0 - latU, 1.75) * _RootCoreStrength * lerp(0.75, 1.20, macroR);
                float spine = (1.0 - smoothstep(0.0, 0.55, dPetal)) * (1.0 - latU * 0.45) * _SpikeShape;

                float depthFade = 1.0;
                [branch] if (_SoftDepthFade > 0.001)
                {
                    float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS));
                    float sceneZ = LinearEyeDepth(raw, _ZBufferParams);
                    float fragZ = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    if (unity_OrthoParams.w > 0.5)
                    {
                        sceneZ = LinearDepthToEyeDepth(raw);
                        fragZ = LinearDepthToEyeDepth(i.positionCS.z);
                    }
                    depthFade = saturate((sceneZ - fragZ) / _SoftDepthFade);
                }

                float energy = (wideR + wideG + ribbon + rootCore + spine * 0.55) * lerp(1.0, 0.68, layer);
                float alpha = saturate(energy * geoMask * depthFade * _Opacity);
                float hot = saturate(rootCore * 0.55 + spine * 0.80 + wideR * 0.28 + ribbon * 0.32 - latU * 0.38 - layer * 0.25);
                float3 col = lerp(_EdgeColor.rgb, _MidColor.rgb, smoothstep(0.08, 0.55, hot));
                col = lerp(col, _CoreColor.rgb, smoothstep(0.45, 0.92, hot));
                float3 glow = lerp(_EdgeColor.rgb, _CoreColor.rgb, smoothstep(0.25, 0.88, hot));
                float3 premul = min(col * alpha + glow * (saturate(rootCore + spine * 0.8 + ribbon * 0.6) * geoMask * depthFade * _AdditiveGlow * lerp(1.0, 0.45, layer)), _MaxBrightness);
                return half4(premul, alpha);
            }
            ENDHLSL
        }
    }
}
