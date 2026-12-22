Shader "0YZLibrary/Stage3RadialWind"
{
    Properties
    {
        [NoScaleOffset] _WindTex("风带三通道图 (R切边 G云絮 B柔缕)", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex("噪声三通道图 (R大团 G撕裂 B丝纹)", 2D) = "gray" {}
        _BottomRadius("底部半径", Float) = 2.8
        _InnerJitter("中心出口错落度", Float) = 0.75
        _CenterDepth("中心推远纵深", Float) = 30.0
        _TopRadius("顶部半径", Float) = 52
        _Height("风面高度", Float) = 38
        _ArcAngleDeg("开口弧度（°）", Float) = 195
        _DepthScale("纵深比例", Float) = 0.55
        _FlattenAmount("后期下压外扩", Float) = 0.32
        _Speed("风速倍率", Float) = 1.0
        _WideTileU("风带横向平铺", Float) = 0.78
        _WideStrength("柔光风带强度", Float) = 1.10
        _CloudStrength("云絮风带强度", Float) = 0.95
        _DetailStrength("内部撕裂细节", Float) = 0.78
        _FineStrength("中等柔缕强度", Float) = 0.42
        _MistStrength("雾底强度", Float) = 0.32
        _CutThreshold("留白裁切阈值", Float) = 0.22
        _NearColor("近端颜色与透明度", Color) = (1.0, 0.93, 0.80, 1)
        _FarColor("远端颜色", Color) = (0.86, 0.84, 0.86, 1)
        _Opacity("整体透明度", Float) = 0.52
        [HideInInspector] _FlarePower("外扩曲线幂次", Float) = 1.0
        [HideInInspector] _WindTime("第三镜局部时间", Float) = 0
        [HideInInspector] _Progress("第三镜进度", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _NearColor, _FarColor;
                float _BottomRadius, _TopRadius, _Height, _ArcAngleDeg;
                float _InnerJitter, _CenterDepth;
                float _DepthScale, _FlattenAmount, _FlarePower, _WindTime;
                float _Progress, _Speed, _WideTileU;
                float _WideStrength, _FineStrength, _MistStrength, _CutThreshold;
                float _Opacity;
                float _CloudStrength, _DetailStrength;
            CBUFFER_END
            TEXTURE2D(_WindTex);
            SAMPLER(sampler_WindTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 motion : TEXCOORD1;
            };
            float ClosedLoopWeight()
            {
                return smoothstep(354.5, 358.0, _ArcAngleDeg); // 保留当前第三镜 354.5° 的扇面柔边
            }

            //--------------------双层面向相机四面八方放射风面--------------------
            Varyings WindVertex(float4 uv, float closedLoop)
            {
                Varyings o;
                float t = smoothstep(0,1,saturate(_Progress));
                float layer = uv.z, flatten = _FlattenAmount * t, v = uv.y;
                float wt = _WindTime * _Speed * lerp(0.85,1.35,t) * lerp(1,0.85,layer);
                float w1 = sin(uv.x * 13.7 + wt * 0.28 + layer * 2.1);
                float w2 = cos(uv.x * 29.3 - wt * 0.19 + layer * 4.3);
                float w3 = sin(uv.x * 7.1 + 1.4 - wt * 0.11);
                float innerWave = w1 * 0.45 + w2 * 0.30 + w3 * 0.25;
                float seamDamp = 1.0 - closedLoop * (1.0 - smoothstep(0.0, 0.12, min(uv.x, 1.0 - uv.x)));
                innerWave *= seamDamp;
                float rInner = _BottomRadius * (1 + 0.20 * layer) * max(0.30,1 + innerWave * 0.55 * _InnerJitter);
                float yWave = sin(uv.x * 17.3 + 0.8 + wt * 0.21 + layer * 3.1) * 0.6 + cos(uv.x * 31.7 - wt * 0.15) * 0.4;
                float yOffset = yWave * _BottomRadius * 0.75 * _InnerJitter * (1 - v) * (1 - v);
                yOffset *= seamDamp;
                float rOuterX = _TopRadius * (1 + flatten * 0.45) * (1 + 0.12 * layer);
                float rOuterY = _Height * (1 - flatten * 0.75) * (1 + 0.10 * layer);
                float rScale = pow(max(v,1e-4),_FlarePower);
                float rx = lerp(rInner,rOuterX,rScale);
                float ry = lerp(rInner,rOuterY,rScale);
                // 绕相机正前方(+Z)从左下经正上方扫到右下，笔直向四周放射并略微迎面前倾
                float angle = 1.5707963 - (uv.x - 0.5) * radians(_ArcAngleDeg);
                if (closedLoop > 0 && _ArcAngleDeg == 360.0 && uv.x == 1.0) angle = 1.5707963 + 0.5 * radians(_ArcAngleDeg);
                float zNear = -4.0 * _DepthScale + layer * 1.5;
                float zFar = _CenterDepth * (1 + 0.25 * layer) + layer * 4.0;
                float zPos = lerp(zFar,zNear,v);
                float3 posOS = float3(cos(angle) * rx,sin(angle) * ry + yOffset,zPos);
                o.positionCS = TransformObjectToHClip(posOS);
                o.uv = uv.xy;
                o.motion = float4(layer,t,wt,1 + 0.10 * sin(wt * 4.3) * cos(wt * 2.1));
                return o;
            }

            Varyings Vert(float4 uv : TEXCOORD0)
            {
                float closedLoop = ClosedLoopWeight();
                UNITY_BRANCH
                if (closedLoop <= 0.0) return WindVertex(uv, 0.0);
                return WindVertex(uv, closedLoop);
            }

            float4 SampleRadialWind(float u, float v, float layer, float t, float wt, float gust, float closedLoop)
            {
                float side = abs(u - 0.5);
                float x = u * lerp(1,1.18,layer) + layer * 0.37; // 仅错开采样，不移动四边淡出
                // 采样 1/3：慢速噪声 (.rgb 复用：R大团开关/扭曲/出口，G风型权重，B微扭曲/出口)
                float3 nSlow = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(x * (_WideTileU * 0.92) + wt * 0.016, v * 0.40 - wt * 0.34), 1.8).rgb;
                float uDist = x + ((nSlow.r - 0.5) * 0.016 + (nSlow.b - 0.5) * 0.009) * smoothstep(0.0, 0.75, v);
                float wideU = uDist * _WideTileU;
                float macroR = nSlow.r;
                float th = saturate(_CutThreshold) * 0.62;
                float env = smoothstep(th, th + 0.48, macroR);

                // 采样 2/3：快速噪声 (.rgb 复用：R风型权重/柔缕遮罩，G撕裂烟尘，B顺风丝纹)
                float tearLod = lerp(1.1, 0.35, smoothstep(0.0, 0.30, v)) + smoothstep(0.45, 1.0, v) * 0.9 + layer * 1.1;
                float3 nFast = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(wideU * 1.75 - wt * 0.022, v * 0.76 - wt * 0.80), tearLod).rgb;
                float typeR = nFast.r * 0.55 + nSlow.g * 0.45;
                float rShare = lerp(0.55, 1.15, typeR);
                float gShare = lerp(1.15, 0.50, typeR);
                float tearG = nFast.g;
                float grainB = nFast.b;
                float scatterAmt = saturate((lerp(0.32, 0.85, saturate(v * 0.65 + t * 0.48))) * _DetailStrength);
                float disp = lerp(1.0, smoothstep(0.08, 0.88, tearG), scatterAmt);
                float grain = lerp(1.0, lerp(0.55, 1.28, grainB), saturate(_DetailStrength * 0.75));

                // 采样 3/3：风带图 (.rgb 一次读出：R柔光切边，G云絮风带，B中等柔缕)
                float bandLod = lerp(1.5, 0.40, smoothstep(0.0, 0.32, v)) + smoothstep(0.42, 1.0, v) * 1.25 + t * 0.55 + layer * 1.25;
                float ribMask = layer < 0.5 ? smoothstep(0.18, 0.78, macroR * 0.65 + tearG * 0.55) : 0;
                float3 bands = 0;
                [branch] if (env != 0 || ribMask != 0)
                    bands = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(wideU, v * 0.52 - wt * 0.62), bandLod).rgb;
                float bR = smoothstep(0.05, 0.92, bands.r);
                float bG = smoothstep(0.06, 0.90, bands.g);
                float wideR = bR * env * disp * grain * rShare * _WideStrength * lerp(1.10, 0.78, t);
                float wideG = bG * env * lerp(0.50, 1.25, smoothstep(0.12, 0.86, tearG)) * lerp(1.0, grain, 0.65) * gShare * _CloudStrength * lerp(0.75, 1.20, t);

                float ribbon = 0, mist = 0, highlight = 0;
                if (layer < 0.5)
                {
                    wideR *= gust; wideG *= gust;
                    float bB = smoothstep(0.08, 0.88, bands.b);
                    ribbon = bB * ribMask * _FineStrength;
                    highlight = smoothstep(0.52, 0.92, bR) * env * disp * 0.32 + smoothstep(0.55, 0.92, bG) * env * 0.20;
                }
                else
                {
                    wideR *= 0.42; wideG *= 0.45;
                    float mistMask = lerp(1.0 - smoothstep(0.0, 0.55, side), 1.0, closedLoop);
                    mist = macroR * lerp(0.45, 1.15, tearG) * lerp(0.25, 1.0, mistMask) * _MistStrength * lerp(0.65, 1.35, t);
                }

                float innerR = nSlow.r * 0.45 + nSlow.b * 0.55;
                float innerMod = saturate(lerp(0.25, innerR, _InnerJitter));
                float inStart = max(0.0, lerp(0.01, 0.36, innerMod) + (tearG - 0.5) * 0.14 * _InnerJitter);
                float inSoft = lerp(0.12, 0.26, innerMod);
                float innerFade = smoothstep(inStart, inStart + inSoft, v) * smoothstep(0.0, 0.04, v);
                float outerFade = 1.0 - smoothstep(0.55, 0.98, v + (tearG - 0.5) * 0.24);
                float fade = innerFade * outerFade * smoothstep(0.0, 0.14, u) * (1.0 - smoothstep(0.86, 1.0, u)) * smoothstep(0.0, 0.05, saturate(_Progress));
                fade = lerp(fade, innerFade * outerFade * smoothstep(0.0, 0.05, saturate(_Progress)), closedLoop);

                float depthFactor = saturate(_CenterDepth / 40.0);
                float aerial = lerp(1 - 0.45 * depthFactor, 1, smoothstep(0, 0.38, v));
                float farHaze = (1 - smoothstep(0, 0.34, v)) * 0.38 * depthFactor;
                float3 col = lerp(_NearColor.rgb, _FarColor.rgb, saturate(v * 0.72 + side * 0.45));
                float density = saturate(wideR + wideG + ribbon);
                col = lerp(_FarColor.rgb * 0.92, col, smoothstep(0.05, 0.45, density));
                col = lerp(col, float3(0.95, 0.72, 0.56), farHaze);
                col = lerp(col, float3(1.0, 0.97, 0.92), saturate(ribbon * 0.45 + highlight));

                return float4(min(col, 1.12), saturate((wideR + wideG + ribbon + mist) * fade * aerial * _NearColor.a * _Opacity));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float layer = i.motion.x, t = i.motion.y, wt = i.motion.z, gust = i.motion.w;
                float u = i.uv.x, v = i.uv.y;
                float closedLoop = ClosedLoopWeight();
                UNITY_BRANCH
                if (closedLoop <= 0.0) return half4(SampleRadialWind(u, v, layer, t, wt, gust, 0.0));
                float seamBlend = closedLoop * (1.0 - smoothstep(0.0, 0.16, min(u, 1.0 - u)));
                float4 res = SampleRadialWind(u, v, layer, t, wt, gust, closedLoop);
                UNITY_BRANCH
                if (seamBlend > 0.001)
                {
                    float4 alt = SampleRadialWind(frac(u + 0.5), v, layer, t, wt, gust, closedLoop);
                    res = lerp(res, alt, seamBlend);
                }
                return half4(res);
            }
            ENDHLSL
        }
    }
}
