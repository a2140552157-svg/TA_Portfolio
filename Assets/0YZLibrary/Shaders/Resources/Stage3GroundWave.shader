Shader "0YZLibrary/Stage3GroundWave"
{
    Properties
    {
        _WaveTime("气浪时间", Float) = 0
        _Progress("第三镜进度", Float) = 0
        [NoScaleOffset] _StyleTex("外观与体积 RGBA 图", 2D) = "black" {}
        [NoScaleOffset] _ControlTex("控制与噪声 RGBA 图", 2D) = "black" {}
        _CenterGap("中心留空半宽", Float) = 1.4
        _WingWidth("近端横向展宽", Float) = 6.2
        _InnerHeight("远端起始浪高", Float) = 1.5
        _OuterHeight("近端翻卷浪高", Float) = 6.2
        _BaseLift("近端底边高低偏移", Float) = 0.0
        _TailFadeParams("尾部淡出 (起点 柔边 噪声打散 丝缕侵蚀)", Vector) = (1.0, 0.36, 0.55, 0.75)
        _UpCurvePower("近大远小透视分布", Float) = 1.65
        _SweepForward("迎面向镜头冲刺纵深", Float) = 32.0
        _CurlBack("浪脊向外翻开弧度", Float) = 2.6
        _BackLayerDepth("后层浮尘外扩间距", Float) = 1.6
        _CrestSwell("浪峰动态起伏幅度", Float) = 0.65
        _Speed("气浪流速", Float) = 1.35
        _StyleTileU("外观横向平铺", Float) = 1.15
        _NoiseTileU("噪声横向平铺", Float) = 1.45
        _StyleBalance("样式倾向：0 锯齿 / 0.5 自动交替 / 1 饱满", Float) = 0.5
        _DistortStrength("UV 扭曲强度", Float) = 0.62
        _ErosionStrength("边缘撕裂侵蚀", Float) = 0.42
        _RegionMaskStrength("区域厚薄断续强度", Float) = 0.28
        _DetailStrength("表面拉丝细节强度", Float) = 0.65
        _CutThreshold("硬切边缘阈值", Float) = 0.30
        _EdgeSoftness("边缘羽化宽度", Float) = 0.07
        _DustFringeStrength("外沿微尘拖尾强度", Float) = 0.45
        _BottomEdgeNoise("底部边缘扰动强度", Float) = 0.85
        [HDR] _CoreColor("浪脊奶白金高光", Color) = (1.30, 1.15, 0.84, 1)
        _MidColor("浪身暖金主体", Color) = (1.00, 0.72, 0.28, 1)
        _ShadowColor("内部暖橘棕暗褶", Color) = (0.76, 0.34, 0.11, 1)
        _GroundEdgeColor("贴地根部压暗暖色", Color) = (0.42, 0.16, 0.06, 1)
        _BackDustColor("后层柔和浮尘颜色", Color) = (0.92, 0.56, 0.34, 1)
        _BackDustOpacity("后层浮尘透明度", Float) = 0.48
        _Opacity("主浪整体不透明度", Float) = 0.94
        [HideInInspector] _MeteorLightPosWS("主陨石光源位置", Vector) = (0,65,40,1)
        [HDR] _SunLightColor("主陨石顶光颜色", Color) = (1.45,1.18,0.72,1)
        _SunLightIntensity("主陨石顶光强度", Float) = 1.6
        _SunRimStrength("浪脊薄边透光强度", Float) = 1.8
        _SunWrap("光照包覆柔度", Float) = 0.55
        _LightGradient("垂向受光 (底倍 顶倍 起始 陡度)", Vector) = (0.50, 1.85, 0.18, 1.35)
        _SoftDepthFade("地面软接触羽化距离", Range(0,10)) = 2.8
        _ContactGlow("石头接触泛金雾强度", Range(0,1.5)) = 0.35
        _MaxBrightness("高亮上限防过曝", Float) = 6.0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _SoftDepthFade, _ContactGlow;
                float _WaveTime, _Progress;
                float _CenterGap;
                float _WingWidth;
                float _InnerHeight;
                float _OuterHeight;
                float _BaseLift;
                float _UpCurvePower;
                float4 _TailFadeParams;
                float _SweepForward;
                float _CurlBack;
                float _BackLayerDepth;
                float _CrestSwell;
                float _Speed;
                float _StyleTileU;
                float _NoiseTileU;
                float _StyleBalance;
                float _DistortStrength;
                float _ErosionStrength;
                float _RegionMaskStrength;
                float _DetailStrength;
                float _CutThreshold;
                float _EdgeSoftness;
                float _DustFringeStrength;
                float _BottomEdgeNoise;
                float4 _CoreColor;
                float4 _MidColor;
                float4 _ShadowColor;
                float4 _GroundEdgeColor;
                float4 _BackDustColor;
                float _BackDustOpacity;
                float _Opacity;
                float4 _MeteorLightPosWS, _SunLightColor, _LightGradient;
                float _SunLightIntensity, _SunRimStrength, _SunWrap, _MaxBrightness;
            CBUFFER_END

            TEXTURE2D(_StyleTex);
            SAMPLER(sampler_StyleTex);
            TEXTURE2D(_ControlTex);
            SAMPLER(sampler_ControlTex);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uv : TEXCOORD0;
                nointerpolation float3 motion : TEXCOORD1;
                float3 posWS : TEXCOORD2;
                float3 normalWS : TEXCOORD3;
            };

            float3 EvalWavePosOS(float u, float v, float layer, float wing, float wt, out float s)
            {
                // 沿远端中心 -> 镜头左下/右下贴地直冲的 3D 透视射线，并用透视分布加密近景网格与纹理
                s = 1.0 - pow(max(1e-4, 1.0 - u), max(0.35, _UpCurvePower));
                float dx = max(0.01, _WingWidth - _CenterGap);
                float dz = max(0.01, _SweepForward);
                float2 outXZ = normalize(float2(wing * dz, dx));
                float2 baseXZ = float2(wing * lerp(_CenterGap, _WingWidth, s), -s * _SweepForward);
                float2 flareXZ = outXZ * (layer * _BackLayerDepth + pow(max(v, 1e-4), 1.35) * _CurlBack * lerp(0.35, 1.0, s));
                float yBase = s * _BaseLift + layer * 0.35;
                float uPhase = u * 6.2831853 + (wing < 0.0 ? 2.15 : 0.0) + layer * 1.35;
                float bottomSwell = sin(uPhase * 1.55 - wt * 2.35) * 0.58 + cos(uPhase * 3.10 - wt * 3.55) * 0.42;
                float bottomWiggleMask = smoothstep(0.04, 0.38, s) * (1.0 - v * 0.65);
                float2 bottomJitterXZ = outXZ * (bottomSwell * 0.55 * _BottomEdgeNoise * bottomWiggleMask);
                float2 posXZ = baseXZ + flareXZ + bottomJitterXZ;
                float swell = sin(uPhase * 1.35 - wt * 2.1) * 0.58 + cos(uPhase * 2.75 - wt * 3.25) * 0.42;
                float waveH = lerp(_InnerHeight, _OuterHeight, pow(max(s, 1e-4), 0.75)) * (1.0 + 0.18 * layer) * max(0.45, 1.0 + swell * 0.28 * _CrestSwell);
                return float3(posXZ.x, yBase + v * waveH, posXZ.y);
            }

            Varyings Vert(float4 uv : TEXCOORD0)
            {
                Varyings o;
                float u = saturate(uv.x), v = saturate(uv.y), layer = uv.z, wing = uv.w;
                float wt = _WaveTime * _Speed * lerp(1.0, 0.82, layer);
                // 边界改用反向采点，保持切线指向 UV 正向。
                float du = u > 0.985 ? -0.015 : 0.015;
                float dv = v > 0.98 ? -0.02 : 0.02;
                float s, unusedS;
                float3 p0 = EvalWavePosOS(u, v, layer, wing, wt, s);
                float3 tU = SafeNormalize((EvalWavePosOS(u + du, v, layer, wing, wt, unusedS) - p0) * sign(du));
                float3 tV = SafeNormalize((EvalWavePosOS(u, v + dv, layer, wing, wt, unusedS) - p0) * sign(dv));
                float3 nOS = cross(tU, tV) * (-wing);
                // 浪尖过卷或反向外翻时，保持双面薄壳的受光法线朝内、朝上。
                nOS.x = -wing * max(abs(nOS.x), 0.001);
                nOS.y = max(abs(nOS.y), 0.001);
                o.posWS = TransformObjectToWorld(p0);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(nOS);
                o.uv = float3(uv.xy, u >= 1.0 ? 1.0 : s); // 低次幂时补齐 pow 安全下限留下的末端误差
                o.motion = float3(layer, wing, wt);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float u = i.uv.x, v = i.uv.y, s = i.uv.z;
                float layer = i.motion.x, wing = i.motion.y, wt = i.motion.z;
                //--------------------慢速大形与快速侵蚀--------------------
                float uFlow = u + (wing < 0.0 ? 0.17 : 0.0) + layer * 0.29;
                float4 ctrlSlow = SAMPLE_TEXTURE2D(_ControlTex, sampler_ControlTex, float2(uFlow * _NoiseTileU * 0.72 - wt * 0.24, v * 0.65 - wt * 0.08));
                float4 ctrlFast = SAMPLE_TEXTURE2D(_ControlTex, sampler_ControlTex, float2(uFlow * _NoiseTileU * 1.15 - wt * 0.72, v * 1.10 - wt * 0.22));
                float vMask = smoothstep(0.04, 0.45, v);
                float warpU = ((ctrlSlow.r - 0.5) * 0.16 + (ctrlFast.r - 0.5) * 0.06) * _DistortStrength * vMask;
                float warpV = ((ctrlSlow.r - 0.5) * 0.26 + (ctrlFast.g - 0.5) * 0.14) * _DistortStrength * vMask;
                float styleV = saturate(v + warpV);
                float4 style = SAMPLE_TEXTURE2D(_StyleTex, sampler_StyleTex, float2(uFlow * _StyleTileU - wt * 0.58 + warpU, styleV));

                float styleBlend = saturate(lerp(ctrlSlow.b, _StyleBalance, abs(_StyleBalance - 0.5) * 1.6));
                float rawShape = lerp(style.r, style.g, styleBlend);
                float baseSupport = (1.0 - smoothstep(0.08, 0.34, v)) * (0.72 + 0.28 * ctrlSlow.b);
                //--------------------沿实际伸展长度消散浪尾--------------------
                float tailActive = saturate((0.999 - _TailFadeParams.x) * 20.0);
                float tailFade = 1.0, tailDustFade = 1.0, tailErosion = 0.0;
                UNITY_BRANCH
                if (tailActive > 0.001)
                {
                    float sFlow = s * 1.35 + (wing < 0.0 ? 0.23 : 0.0) + layer * 0.31;
                    float4 tailCtrl = SAMPLE_TEXTURE2D(_ControlTex, sampler_ControlTex, float2(sFlow * _NoiseTileU - wt * 0.42, v * 0.95 - wt * 0.14));
                    float tailNoise = tailCtrl.r * 0.45 + tailCtrl.g * 0.35 + ctrlSlow.b * 0.20;
                    float tailStart = min(0.994, _TailFadeParams.x); // 接近关闭时仍保持柔边区间为正
                    float tailEnd = min(0.995, tailStart + max(0.05, _TailFadeParams.y));
                    float tailZone = smoothstep(max(0.0, tailStart - 0.12), 1.0, s) * tailActive;
                    baseSupport *= 1.0 - smoothstep(tailStart, tailEnd, s) * tailActive;
                    tailErosion = tailZone * (1.0 - tailNoise) * _TailFadeParams.w;

                    float jitter = (tailNoise - 0.5) * _TailFadeParams.z;
                    float tailCoord = s + jitter + v * 0.08 * _TailFadeParams.z;
                    float dustCoord = s - 0.04 + jitter * 1.15;
                    float tipGuard = 1.0 - smoothstep(lerp(0.9999, 0.94, tailActive), 1.0, s);
                    tailFade = lerp(1.0, (1.0 - smoothstep(tailStart, tailEnd, tailCoord)), tailActive) * tipGuard;
                    tailDustFade = lerp(1.0, (1.0 - smoothstep(tailStart, min(0.998, tailEnd + 0.04), dustCoord)), tailActive) * tipGuard;
                }
                float shape = max(rawShape, baseSupport * (layer < 0.5 ? 0.95 : 0.45));
                float erosionZone = smoothstep(0.12, 0.72, v);
                float eroded = shape - (1.0 - ctrlFast.g) * _ErosionStrength * erosionZone - (1.0 - ctrlSlow.b) * _RegionMaskStrength * smoothstep(0.06, 0.65, v) - tailErosion;

                //--------------------贴地轮廓与暖色压边共用流动边界--------------------
                float bottomNoiseAmt = saturate(_BottomEdgeNoise * 0.5);
                float bottomWave = (ctrlSlow.r - 0.5) * 0.52 + (ctrlFast.g - 0.5) * 0.48;
                float bottomStart = max(0.0, (0.09 + bottomWave * 0.16) * _BottomEdgeNoise);
                float bottomSoft = lerp(0.035, 0.13, ctrlSlow.b) * max(0.25, bottomNoiseAmt) + 0.025;
                float bottomFade = smoothstep(bottomStart, bottomStart + bottomSoft, v);

                //--------------------主陨石平滑 3D 顶光与浪脊透光--------------------
                float3 N = SafeNormalize(i.normalWS);
                float3 L = SafeNormalize(_MeteorLightPosWS.xyz - i.posWS);
                float3 V = SafeNormalize(GetCameraPositionWS() - i.posWS);
                float wrapDiff = saturate((dot(N, L) + _SunWrap) / (1.0 + _SunWrap));
                float centerSunPool = lerp(1.15, 0.88, smoothstep(0.10, 0.92, u));
                float forwardScatter = pow(saturate(dot(-V, L) * 0.5 + 0.5), 2.0);
                float meteorLight = max(0.0, _MeteorLightPosWS.w);
                float3 sun = _SunLightColor.rgb * meteorLight;
                float fold = smoothstep(0.08, 0.88, style.b);
                float lightStart = saturate(_LightGradient.z);
                float lightGrad = pow(max(1e-4, smoothstep(lightStart, max(lightStart + 0.08, 0.86), v)), max(0.2, _LightGradient.w));
                // 主陨石越靠下，整片气浪受光越强，迎光上部增幅高于贴地底部
                float meteorBottomScale = lerp(1.0, meteorLight, 0.40);
                float verticalLight = lerp(_LightGradient.x, _LightGradient.y, lightGrad) * lerp(meteorBottomScale, meteorLight, lightGrad);
                float3 col;
                float alpha;
                if (layer < 0.5)
                {
                    float mainMask = smoothstep(_CutThreshold, _CutThreshold + max(0.015, _EdgeSoftness), eroded);
                    float fringe = style.a * lerp(0.5, 1.2, ctrlFast.g) * _DustFringeStrength * smoothstep(0.18, 0.85, v) * (1.0 - mainMask * 0.75);
                    if (mainMask == 0 && fringe == 0) discard;
                    // 保留完整浪身底色纹理，由垂向受光梯度拉出“上亮下暗”HDR 层次
                    float shade = saturate(style.b * 0.72 + v * 0.40 + (ctrlFast.a - 0.5) * _DetailStrength * lerp(0.42, 0.15, smoothstep(0.35, 0.9, v)) + (eroded - _CutThreshold) * 0.25);
                    col = lerp(_ShadowColor.rgb, _MidColor.rgb, smoothstep(0.18, 0.56, shade));
                    col = lerp(col, _CoreColor.rgb, smoothstep(0.54, 0.86, shade));
                    col *= verticalLight;
                    float directSun = smoothstep(0.22, 0.95, wrapDiff) * lightGrad * centerSunPool * lerp(0.55, 1.15, fold);
                    float thinEdge = 1.0 - smoothstep(_CutThreshold, _CutThreshold + 0.34, eroded);
                    float crestRim = thinEdge * smoothstep(lightStart, max(lightStart + 0.12, 0.74), v) * saturate(0.45 + 0.55 * wrapDiff) * (0.65 + 0.35 * forwardScatter) * centerSunPool;
                    col += sun * (directSun * _SunLightIntensity * 0.85 + crestRim * _SunRimStrength * 1.15);
                    col = lerp(col, _GroundEdgeColor.rgb * max(0.35, _LightGradient.x * meteorBottomScale), (1.0 - smoothstep(bottomStart, bottomStart + 0.12, v)) * 0.12);
                    float3 litDust = lerp(_MidColor.rgb * verticalLight, sun * 1.15, saturate(lightGrad * 0.80));
                    col = lerp(col, litDust, saturate(fringe * (1.0 - mainMask)));
                    alpha = saturate(mainMask * _Opacity + fringe * _Opacity * 0.60);
                }
                else
                {
                    float dustVal = max(style.a * 1.15, rawShape * 0.40) * lerp(0.50, 1.12, ctrlFast.g) * lerp(0.45, 1.0, ctrlSlow.b);
                    float dustMask = smoothstep(0.10, 0.62, dustVal);
                    if (dustMask == 0) discard;
                    float dustSun = lightGrad * saturate(0.45 + 0.55 * wrapDiff) * (0.65 + 0.35 * forwardScatter) * centerSunPool;
                    col = lerp(_BackDustColor.rgb, _MidColor.rgb, saturate(v * 0.45 + fold * 0.25)) * verticalLight;
                    col += sun * dustSun * (_SunLightIntensity * 0.52 + _SunRimStrength * 0.46);
                    alpha = saturate(dustMask * _BackDustOpacity * _Opacity);
                }

                float innerEdge = smoothstep(0.0, 0.18, u + (ctrlFast.g - 0.5) * 0.08);
                float edgeFade = innerEdge * bottomFade * (1.0 - smoothstep(0.92, 1.0, v)) * smoothstep(0.0, 0.06, saturate(_Progress));
                edgeFade *= layer < 0.5 ? tailFade : tailDustFade;
                if (alpha * edgeFade == 0) discard;
                if (_SoftDepthFade > 0.001)
                {
                    float rawZ = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS));
                    float sceneZ = unity_OrthoParams.w > 0.5 ? LinearDepthToEyeDepth(rawZ) : LinearEyeDepth(rawZ, _ZBufferParams);
                    float selfZ = unity_OrthoParams.w > 0.5 ? LinearDepthToEyeDepth(i.positionCS.z) : LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    float gap = max(0.0, sceneZ - selfZ);
                    float fade = saturate(gap / _SoftDepthFade);
                    edgeFade *= fade;
                    col += sun * ((1.0 - fade) * smoothstep(0.0, 0.25, gap) * _ContactGlow);
                }
                return half4(min(col, _MaxBrightness), saturate(alpha * edgeFade));
            }
            ENDHLSL
        }
    }
}
