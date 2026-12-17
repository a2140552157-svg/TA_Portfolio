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
        _WideTileU("宽风横向平铺", Float) = 0.78
        _FineTileU("柔缕横向平铺", Float) = 1.45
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
                float _Progress, _Speed, _WideTileU, _FineTileU;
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
            //--------------------双层面向相机四面八方放射风面--------------------
            Varyings Vert(float4 uv : TEXCOORD0)
            {
                Varyings o;
                float t = smoothstep(0,1,saturate(_Progress));
                float layer = uv.z, flatten = _FlattenAmount * t, v = uv.y;
                float wt = _WindTime * _Speed * lerp(0.85,1.35,t) * lerp(1,0.85,layer);
                float w1 = sin(uv.x * 13.7 + wt * 0.28 + layer * 2.1);
                float w2 = cos(uv.x * 29.3 - wt * 0.19 + layer * 4.3);
                float w3 = sin(uv.x * 7.1 + 1.4 - wt * 0.11);
                float innerWave = w1 * 0.45 + w2 * 0.30 + w3 * 0.25;
                float rInner = _BottomRadius * (1 + 0.20 * layer) * max(0.30,1 + innerWave * 0.55 * _InnerJitter);
                float yWave = sin(uv.x * 17.3 + 0.8 + wt * 0.21 + layer * 3.1) * 0.6 + cos(uv.x * 31.7 - wt * 0.15) * 0.4;
                float yOffset = yWave * _BottomRadius * 0.75 * _InnerJitter * (1 - v) * (1 - v);
                float rOuterX = _TopRadius * (1 + flatten * 0.45) * (1 + 0.12 * layer);
                float rOuterY = _Height * (1 - flatten * 0.75) * (1 + 0.10 * layer);
                float rScale = pow(max(v,1e-4),_FlarePower);
                float rx = lerp(rInner,rOuterX,rScale);
                float ry = lerp(rInner,rOuterY,rScale);
                // 绕相机正前方(+Z)从左下经正上方扫到右下，笔直向四周放射并略微迎面前倾
                float angle = 1.5707963 - (uv.x - 0.5) * radians(_ArcAngleDeg);
                float zNear = -4.0 * _DepthScale + layer * 1.5;
                float zFar = _CenterDepth * (1 + 0.25 * layer) + layer * 4.0;
                float zPos = lerp(zFar,zNear,v);
                float3 posOS = float3(cos(angle) * rx,sin(angle) * ry + yOffset,zPos);
                o.positionCS = TransformObjectToHClip(posOS);
                o.uv = uv.xy;
                o.motion = float4(layer,t,wt,1 + 0.10 * sin(wt * 4.3) * cos(wt * 2.1));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float layer = i.motion.x, t = i.motion.y, wt = i.motion.z, gust = i.motion.w;
                float u = i.uv.x, v = i.uv.y, side = abs(u - 0.5);
                float x = u * lerp(1,1.18,layer) + layer * 0.37; // 仅错开采样，不移动四边淡出
                float distR = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(x * 0.90, v * 0.55 - wt * 0.22), 1.6).r;
                float distG = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(x * 1.85, v * 0.85 - wt * 0.45), 1.2).g;
                float uDist = x + ((distR - 0.5) * 0.016 + (distG - 0.5) * 0.009) * smoothstep(0.0, 0.75, v);

                float macroR = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(uDist * (_WideTileU * 0.92) + wt * 0.016, v * 0.40 - wt * 0.34), 1.8).r;
                float typeR = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(uDist * 0.68 + 0.47 - wt * 0.018, v * 0.32 - wt * 0.24), 2.0).r;
                float th = saturate(_CutThreshold) * 0.62;
                float env = smoothstep(th, th + 0.48, macroR);
                float rShare = lerp(0.55, 1.15, typeR);
                float gShare = lerp(1.15, 0.50, typeR);

                float wideU = uDist * _WideTileU;
                float tearLod = lerp(1.1, 0.35, smoothstep(0.0, 0.30, v)) + smoothstep(0.45, 1.0, v) * 0.9 + layer * 1.1;
                float tearG = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(wideU * 1.55 - wt * 0.022, v * 0.78 - wt * 0.76), tearLod).g;
                float grainB = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(wideU * 2.85 + wt * 0.014, v * 0.72 - wt * 0.92), tearLod + 0.2).b;
                float scatterAmt = saturate((lerp(0.32, 0.85, saturate(v * 0.65 + t * 0.48))) * _DetailStrength);
                float disp = lerp(1.0, smoothstep(0.08, 0.88, tearG), scatterAmt);
                float grain = lerp(1.0, lerp(0.55, 1.28, grainB), saturate(_DetailStrength * 0.75));

                float bandLod = lerp(1.5, 0.40, smoothstep(0.0, 0.32, v)) + smoothstep(0.42, 1.0, v) * 1.25 + t * 0.55 + layer * 1.25;
                float bR = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(wideU, v * 0.62 - wt * 0.56), bandLod + 0.15).r;
                bR = smoothstep(0.05, 0.92, bR);
                float wideR = bR * env * disp * grain * rShare * _WideStrength * lerp(1.10, 0.78, t);

                float bG = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(wideU * 1.27 + 0.31, v * 0.42 - wt * 0.68), bandLod).g;
                bG = smoothstep(0.06, 0.90, bG);
                float wideG = bG * env * lerp(0.50, 1.25, smoothstep(0.12, 0.86, tearG)) * lerp(1.0, grain, 0.65) * gShare * _CloudStrength * lerp(0.75, 1.20, t);

                float ribbon = 0, mist = 0, highlight = 0;
                if (layer < 0.5)
                {
                    wideR *= gust; wideG *= gust;
                    float fineU = uDist * _FineTileU + 0.63;
                    float bB = SAMPLE_TEXTURE2D_LOD(_WindTex, sampler_WindTex, float2(fineU, v * 0.46 - wt * 0.98), bandLod + 0.15).b;
                    float ribMask = smoothstep(0.18, 0.78, macroR * 0.65 + tearG * 0.55);
                    ribbon = smoothstep(0.08, 0.88, bB) * ribMask * _FineStrength;
                    highlight = smoothstep(0.52, 0.92, bR) * env * disp * 0.32 + smoothstep(0.55, 0.92, bG) * env * 0.20;
                }
                else
                {
                    wideR *= 0.42; wideG *= 0.45;
                    mist = macroR * lerp(0.45, 1.15, tearG) * lerp(0.25, 1.0, 1.0 - smoothstep(0.0, 0.55, side)) * _MistStrength * lerp(0.65, 1.35, t);
                }

                float innerR = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, float2(x * 1.35 + wt * 0.018, 0.17 - wt * 0.08), 2.0).r;
                float innerMod = saturate(lerp(0.25, innerR, _InnerJitter));
                float inStart = max(0.0, lerp(0.01, 0.36, innerMod) + (tearG - 0.5) * 0.14 * _InnerJitter);
                float inSoft = lerp(0.12, 0.26, innerMod);
                float innerFade = smoothstep(inStart, inStart + inSoft, v) * smoothstep(0.0, 0.04, v);
                float outerFade = 1.0 - smoothstep(0.55, 0.98, v + (tearG - 0.5) * 0.24);
                float fade = innerFade * outerFade * smoothstep(0.0, 0.14, u) * (1.0 - smoothstep(0.86, 1.0, u)) * smoothstep(0.0, 0.05, saturate(_Progress));

                float depthFactor = saturate(_CenterDepth / 40.0);
                float aerial = lerp(1 - 0.45 * depthFactor,1,smoothstep(0,0.38,v));
                float farHaze = (1 - smoothstep(0,0.34,v)) * 0.38 * depthFactor;
                float3 col = lerp(_NearColor.rgb, _FarColor.rgb, saturate(v * 0.72 + side * 0.45));
                float density = saturate(wideR + wideG + ribbon);
                col = lerp(_FarColor.rgb * 0.92, col, smoothstep(0.05, 0.45, density));
                col = lerp(col, float3(0.95, 0.72, 0.56), farHaze);
                col = lerp(col, float3(1.0, 0.97, 0.92), saturate(ribbon * 0.45 + highlight));
                return half4(min(col, 1.12), saturate((wideR + wideG + ribbon + mist) * fade * aerial * _NearColor.a * _Opacity));
            }
            ENDHLSL
        }
    }
}
