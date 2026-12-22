Shader "0YZLibrary/MeteorReentryVapor"
{
    Properties
    {
        [NoScaleOffset] _VaporNoiseMap("气浪噪声图 (R扭曲 G拉丝 B侵蚀)",2D) = "gray" {}
        [NoScaleOffset] _WaveRibbonMap("丝绸汽波纹理",2D) = "black" {}
        [HideInInspector] _WaveRibbon("丝绸重复、混合与幂次",Vector) = (6,1.2,0,1.35)
        [HideInInspector] _RayParams("径向流速、扰动、镂空",Vector) = (0.32,0.38,0.49,0)
        [HideInInspector] _RingParams("环波强度、速度、间距、半宽",Vector) = (1.55,17,26,1.55)
        [HideInInspector] _RingWarp("环波扰动",Float) = 1.15
        [HideInInspector] _ShellAngle("壳层极角",Float) = 118
        [HideInInspector] _EdgeSoftness("最外圈柔边宽度",Float) = 0.18
        _WaveNoiseTilingU("波浪噪声周向重复",Float) = 2
        _WaveNoiseTilingV("波浪噪声纵向重复",Float) = 1
        _StreakWarp("拉丝扭曲",Float) = 0.08
        _WaveDistort("波前扭曲",Float) = 0.29
        [HideInInspector] _Wave("波浪",Vector) = (3,1,0.02,0)
        [HideInInspector] _Streak("拉丝",Vector) = (24,2,4,0.235)
        [HideInInspector] _Flow("时间、透明度与顶部淡出范围",Vector) = (0,1,0.23,0.54)
        [HideInInspector] _Core("压缩核与边缘",Vector) = (0.29,1,1.65,2.6)
        [HideInInspector] _Style("通透与遮挡",Vector) = (0.21,1,0.18,0.35)
        [HDR] _MainColor("主体亮白色",Color) = (1.6,1.58,1.52,1)
        _ShadowTint("薄纱乳白色",Color) = (0.84,0.87,0.93,1)
        [HDR] _BottomCoreColor("压缩核白金色",Color) = (3,2.55,1.86,1)
        [HDR] _WarmEdgeTint("暖橙透光色",Color) = (1.8,0.65,0.28,1)
        [HDR] _OuterRimColor("最外圈边缘橙光",Color) = (5.5,1.35,0.02,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Wave, _Streak, _Flow, _Core;
                float4 _Style, _MainColor, _ShadowTint, _BottomCoreColor;
                float4 _WarmEdgeTint, _OuterRimColor;
                float _WaveNoiseTilingU, _WaveNoiseTilingV, _StreakWarp, _WaveDistort;
                float4 _WaveRibbon, _RayParams, _RingParams;
                float _RingWarp, _ShellAngle;
                float _EdgeSoftness;
            CBUFFER_END
            TEXTURE2D(_VaporNoiseMap);
            SAMPLER(sampler_VaporNoiseMap);
            TEXTURE2D(_WaveRibbonMap);
            SAMPLER(sampler_WaveRibbonMap);
            TEXTURE2D(_CloudTex_LSPP);
            float4 _CloudMeteorStormCenter_LSPP, _CloudMeteorOccParams_LSPP, _CloudMeteorFrontPlane_LSPP, _CloudWorldOffset_LSPP;
            float _CloudDistanceScale_LSPP, _SolarTime;
            float4 _Stage3MeteorStretchCenter, _Stage3MeteorStretchAxis;
            float4 _Stage4VaporParams; // 黄光、形状亮度、底雾、形状柔封顶
            float4 _Stage4VaporLayers; // x 径向光束，y 纬向环波，z 编辑器淡出预览，w 第四镜径向硬切
            float4 _Stage4VaporTint;   // RGB 染色，A 为第四镜外观进度
            float4 _Stage4RayUpperFade; // 从屏幕底部向上的淡出起点和终点
            float4 _Stage4VaporFade;   // 起点角度、柔边宽度、噪声幅度、周向密度
            float4 _Stage4RingRange;   // 环波淡出起点、柔边宽度、顶部裁剪偏移、经纬波 p.y 下限
            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                nointerpolation float4 noiseShift : TEXCOORD3;
                nointerpolation float3 waveShift : TEXCOORD4;
                nointerpolation float3 bowlRight : TEXCOORD5;
                nointerpolation float3 bowlDown : TEXCOORD6;
                float2 screenYW : TEXCOORD8;
                float3 rawViewDirWS : TEXCOORD7;
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                // 以壳心和壳轴构造投影基，三层共用同一参考半径，避免交叠出重影。
                float3 toCenter = TransformObjectToWorld(float3(0,0,0)) - GetCameraPositionWS();
                float3 forward = SafeNormalize(toCenter);
                float3 right = cross(TransformObjectToWorldDir(float3(0,1,0)),forward);
                float scale = length(toCenter) / max(0.001,length(TransformObjectToWorldDir(float3(1,0,0),false)));
                o.bowlRight = SafeNormalize(right) * scale;
                o.bowlDown = cross(o.bowlRight,forward);
                float v = input.uv.y, t = _Flow.x;
                o.noiseShift = float4(t * _Wave.y * 0.35,t * _Streak.z,t * (_Streak.z * 1.42),round(_Streak.x * 1.65));
                o.waveShift = float3(t * _Wave.y,t * _Wave.y * 1.32,1 + smoothstep(0.45,0.55,_SolarTime));
                if (_Wave.z > 0.0001)
                {
                    float phi = frac(input.uv.x) * TWO_PI;
                    float wobble = sin(3 * phi + 0.7 * t) + 0.5 * cos(5 * phi - 1.1 * t);
                    float phase = (v * _Wave.x - t * _Wave.y + _Wave.w) * TWO_PI;
                    float env = smoothstep(0.05,0.25,v) * (1 - smoothstep(0.75,1,v));
                    input.positionOS += input.normalOS * (sin(phase + wobble) * _Wave.z * env);
                }
                float3 rawWS = TransformObjectToWorld(input.positionOS);
                float3 ws = rawWS;
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                if (abs(_Stage3MeteorStretchAxis.w) > 0.0001)
                {
                    float3 rel = ws - _Stage3MeteorStretchCenter.xyz;
                    ws += _Stage3MeteorStretchAxis.xyz * (dot(rel, _Stage3MeteorStretchAxis.xyz) * _Stage3MeteorStretchAxis.w);
                    float invS = 1.0 / max(0.05, 1.0 + _Stage3MeteorStretchAxis.w);
                    nWS = SafeNormalize(nWS + _Stage3MeteorStretchAxis.xyz * (dot(nWS, _Stage3MeteorStretchAxis.xyz) * (invS - 1.0)));
                }
                o.positionCS = TransformWorldToHClip(ws);
                o.screenYW = float2(o.positionCS.y * _ProjectionParams.x, o.positionCS.w);
                o.viewDirWS = GetCameraPositionWS() - ws;
                o.rawViewDirWS = GetCameraPositionWS() - rawWS;
                o.normalWS = nWS;
                o.uv = input.uv;
                return o;
            }
            float AsymWave(float phase)
            {
                float f = frac(phase);
                return smoothstep(0,0.22,f) * pow(saturate(1 - smoothstep(0.18,1,f)),1.6);
            }
            float CloudVisibility(float2 uv,float3 viewDir,float alphaPower)
            {
                float strength = _CloudMeteorOccParams_LSPP.x * _Style.y;
                if (strength <= 0.001) return 1;
                float4 cloud = SAMPLE_TEXTURE2D_LOD(_CloudTex_LSPP,sampler_LinearClamp,uv,0);
                float a = saturate(cloud.a);
                if (a <= 0.0001) return 1;
                float coverage = lerp(pow(a,alphaPower),1,smoothstep(0.62,0.92,a));
                if (_CloudMeteorOccParams_LSPP.w > 0.5 && _CloudMeteorStormCenter_LSPP.w > 0.5)
                {
                    float dist = cloud.g * max(_CloudDistanceScale_LSPP,1);
                    float2 cloudXZ = GetCameraPositionWS().xz - _CloudWorldOffset_LSPP.xz - viewDir.xz * dist;
                    float4 plane = _CloudMeteorFrontPlane_LSPP;
                    float along = dot(cloudXZ - _CloudMeteorStormCenter_LSPP.xy,plane.xy);
                    float front = 1 - smoothstep(plane.z - plane.w,plane.z + plane.w,along);
                    float dense = smoothstep(0.54,0.84,a) * smoothstep(0.08,0.45,front);
                    coverage = lerp(coverage * front,1,dense);
                }
                return lerp(1,_Style.z,saturate(coverage * strength));
            }
            //--------------------径向光束--------------------
            float RadialRays(float u,float angle, bool visible)
            {
                // 同一段光丝、侵蚀和亮度共用径向位移，沿途保持方位角不变。
                float travel = _Flow.x * _RayParams.x;
                float flow = angle / 120 * _WaveRibbon.y - travel;
                float repeats = max(1,round(_WaveRibbon.x));
                float laneU = u * max(1,round(repeats * 0.5));
                float bend = (SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,float2(laneU,0.37)).r - 0.5) * 1.63 * _RayParams.y;
                float2 uv = float2(flow,u * repeats + bend * 0.32);
                float2 uv2 = float2(flow * 1.43 + 0.37,uv.y + 0.5 - bend * 0.18);
                // 弯曲量影响相邻像素的 mip，先求完整梯度，再跳过零贡献区域。
                float2 noiseUV = float2(laneU, flow * 0.4);
                float2 noiseDx = ddx(noiseUV), noiseDy = ddy(noiseUV);
                float2 dx = ddx(uv), dy = ddy(uv), dx2 = ddx(uv2), dy2 = ddy(uv2);
                float result = 0;
                [branch] if (visible)
                {
                    float3 noise = SAMPLE_TEXTURE2D_GRAD(_VaporNoiseMap,sampler_VaporNoiseMap,noiseUV,noiseDx,noiseDy).rgb;
                    float lane = smoothstep(_RayParams.z - 0.08,_RayParams.z + 0.23,noise.r + (noise.b - 0.5) * 0.25);
                    float r1 = SAMPLE_TEXTURE2D_GRAD(_WaveRibbonMap,sampler_WaveRibbonMap,uv,dx,dy).r;
                    float r2 = SAMPLE_TEXTURE2D_GRAD(_WaveRibbonMap,sampler_WaveRibbonMap,uv2,dx2,dy2).r;
                    float2 seam = smoothstep(0,0.065,abs(frac(float2(uv.x,uv2.x) + 0.5) - 0.5));
                    r1 = r1 * seam.x + 0.22 * noise.g * noise.g * noise.g;
                    float strands = smoothstep(0.01,0.54,r1 + r2 * seam.y * 0.83);
                    float rays = lerp(0.035,1,lane) * strands * 0.8 + smoothstep(0.1,0.76,r1) * 0.18;
                    float root = (1 - smoothstep(5,28,angle)) * lerp(0.64,0.32 + lane * 0.55,smoothstep(0,12,angle));
                    result = pow(saturate(root + rays * smoothstep(0,9,angle)),max(0.2,_WaveRibbon.w)) * _WaveRibbon.z;
                }
                return result;
            }
            //--------------------纬向环波--------------------
            float LatitudeRings(float u,float angle,float ndotv, bool visible)
            {
                float travel = _Flow.x * _RingParams.y;
                float flow = angle - travel;
                float2 noiseUV = float2(u * 4 + 0.17, flow * 0.014);
                float2 dx = ddx(noiseUV), dy = ddy(noiseUV);
                float result = 0;
                [branch] if (visible)
                {
                    float3 noise = SAMPLE_TEXTURE2D_GRAD(_VaporNoiseMap,sampler_VaporNoiseMap,noiseUV,dx,dy).rgb;
                    float offset = ((noise.r - 0.5) * 1.5 + (noise.b - 0.5) * 0.55) * _RingWarp;
                    // 保留原来的投影间距，只循环波形，波峰和扰动一起向外平移。
                    float spacing = max(5,_RingParams.z) * 0.77;
                    float d = (frac((flow + offset - 32) / spacing + 0.5) - 0.5) * spacing;
                    float width = min(_RingParams.w * (0.47 + noise.b * 0.54),_RingParams.z * 0.16);
                    float crest = 1 - smoothstep(0,width,abs(d));
                    float skirt = 1 - smoothstep(0,width * 2.6,abs(d + width * 0.55));
                    float ripple = 0.85 + 0.15 * cos((flow + offset) * 2.2);
                    float ringStart = 58.0, ringEnd = 74.0;
                    if (_Stage4VaporTint.a > 0.0001)
                    {
                        float k = saturate(_Stage4VaporTint.a);
                        ringStart = lerp(58.0, _Stage4RingRange.x, k);
                        ringEnd = lerp(74.0, _Stage4RingRange.x + max(2.0, _Stage4RingRange.y), k);
                    }
                    float envelope = smoothstep(8,22,angle) * (1 - smoothstep(ringStart,ringEnd,angle));
                    float edge = smoothstep(30,52,angle) * (1 - smoothstep(0.055,0.19,ndotv));
                    result = ((crest + skirt * 0.28) * (0.42 + noise.g * 0.85) * ripple * 0.36 * envelope + edge * 0.21) * _RingParams.x;
                }
                return result;
            }
            float RayFadeNoise(float azimuth, float angle, float freq, bool visible)
            {
                float2 uvR = float2(azimuth * freq, angle * 0.008 + 0.17);
                float2 uvB = float2(azimuth * (freq * 2.0) + 0.37, angle * 0.015 + 0.53);
                float2 dxR = ddx(uvR), dyR = ddy(uvR), dxB = ddx(uvB), dyB = ddy(uvB);
                float result = 0;
                [branch] if (visible)
                {
                    float r = SAMPLE_TEXTURE2D_GRAD(_VaporNoiseMap, sampler_VaporNoiseMap, uvR, dxR, dyR).r;
                    float b = SAMPLE_TEXTURE2D_GRAD(_VaporNoiseMap, sampler_VaporNoiseMap, uvB, dxB, dyB).b;
                    result = (r * 0.68 + b * 0.32 - 0.5) * 2.0;
                }
                return result;
            }

            float3 ShadeRibbon(float3 ribbonRgb, float k)
            {
                float3 rawRibbon = ribbonRgb * lerp(1.0, _Stage4VaporParams.y, k);
                float rLuma = dot(rawRibbon, float3(0.299, 0.587, 0.114));
                float3 tintRibbon = lerp(rawRibbon, _Stage4VaporTint.rgb * rLuma, k * 0.85);
                float cap = max(0.3, _Stage4VaporParams.w);
                return lerp(rawRibbon, tintRibbon * (cap / (cap + rLuma)), k);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float v = i.uv.y;
                float topFade = 1 - smoothstep(_Flow.z,_Flow.w,v);
                // 只放宽环波的可见区域，底雾和径向光束继续使用原权重。
                bool inStage4 = _Stage4VaporTint.a > 0.0001;
                bool stage4Rays = _Stage4VaporLayers.w > 0.5;
                bool showRays = _WaveRibbon.z > 0 && (!stage4Rays || _Stage4VaporLayers.x > 0.5);
                bool showRings = _RingParams.x > 0 && (!inStage4 || _Stage4VaporLayers.y > 0.5);
                float topLift = inStage4 && showRings ? saturate(_Stage4VaporTint.a) * _Stage4RingRange.z : 0.0;
                float ringTopFade = topFade;
                if (topLift > 0) ringTopFade = 1 - smoothstep(min(0.98, _Flow.z + topLift), min(1.0, _Flow.w + topLift), v);
                if (max(topFade, ringTopFade) <= 0) discard;
                //--------------------R 波前扭曲，G 双速拉丝，B 浪头侵蚀--------------------
                float u = i.uv.x;
                float2 uv1 = float2(u * _WaveNoiseTilingU + _Wave.w,v * _WaveNoiseTilingV - i.noiseShift.x);
                float3 n1 = SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,uv1).rgb;
                float2 uv2 = float2(u * _Streak.x + (n1.r - 0.5) * _StreakWarp,v * _Streak.y - i.noiseShift.y);
                float2 uv3 = float2(u * i.noiseShift.w + 0.37,v * (_Streak.y * 1.35) - i.noiseShift.z); // 周向整圈重复，避免跨缝跳变
                float mainStreak = SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,uv2).g;
                float2 fine = SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,uv3).gb;
                float streaks = saturate(mainStreak * 0.86 + fine.x * 0.54);
                float tear = lerp(n1.b,fine.y,0.32);
                float topV = v + (1 - lerp(tear,streaks,0.4)) * _Streak.w;
                float top = 1 - smoothstep(0.52,1,topV);
                float ringTop = topLift > 0 ? 1 - smoothstep(min(0.96, 0.52 + topLift), 1, topV) : top;
                if (max(top, ringTop) <= 0) discard;
                float3 viewDir = normalize(i.viewDirWS);
                float visibility = CloudVisibility(GetNormalizedScreenSpaceUV(i.positionCS),viewDir,i.waveShift.z);
                float warp = (n1.r * 2 - 1) * _WaveDistort;
                float w1 = AsymWave(v * _Wave.x - i.waveShift.x + warp + _Wave.w);
                float w2 = AsymWave(v * _Wave.x * 1.65 - i.waveShift.y + warp * 0.59 + 0.43);
                float waves = saturate(w1 * 0.78 + w2 * 0.55) * smoothstep(0.22,0.82,tear);
                float band = smoothstep(0.03,0.23,v);
                float density = saturate(waves * lerp(0.55,1.35,streaks) + streaks * band * _Style.w);
                float core = 0;
                UNITY_BRANCH
                if (v < _Core.x) core = pow(saturate(1 - smoothstep(0,_Core.x,v)),1.8) * _Core.y;
                float ndotv = saturate(dot(normalize(i.normalWS),viewDir));
                float rim = pow(1 - ndotv,_Core.z);
                float edgeFade = _EdgeSoftness > 0.0001 ? smoothstep(0,_EdgeSoftness,ndotv) : 1;
                float keep = lerp(_Style.x,1,saturate(rim * _Core.w + core));
                float weight = top * topFade * _Flow.y * visibility * edgeFade;
                // 原汽波完整保留作打底薄雾
                float alpha = saturate((density * keep * band + core) * weight);
                float edgeFactor = saturate(1.0 - ndotv);
                float outerRim = (edgeFactor > 0.0 ? pow(max(edgeFactor,1e-4),1.7) : 0.0) * smoothstep(0.02,0.25,v);
                float3 col = lerp(_ShadowTint.rgb,_MainColor.rgb,saturate(waves * 0.8 + rim * 0.5));
                col = lerp(col,_WarmEdgeTint.rgb,(1 - waves) * 0.35 * (1 - rim));
                col = lerp(col,_OuterRimColor.rgb,outerRim * 0.92);
                float3 glow = lerp(_MainColor.rgb,_OuterRimColor.rgb,outerRim) * (rim * waves * band * 1.45) + _BottomCoreColor.rgb * (core * 0.68) + _OuterRimColor.rgb * (outerRim * 0.95 * band);
                //--------------------碗形投影，仅作用于光束和环波--------------------
                float3 bowlViewDir = abs(_Stage3MeteorStretchAxis.w) > 0.0001 ? normalize(i.rawViewDirWS) : viewDir;
                float2 p = -float2(dot(bowlViewDir,i.bowlRight),dot(bowlViewDir,i.bowlDown));
                float ringAngle = v * _ShellAngle, ringAzimuth = u;
                float rayAngle = ringAngle, rayAzimuth = ringAzimuth;
                float bowlWeight = weight;
                float ringWeight = topLift > 0 ? ringTop * ringTopFade * _Flow.y * visibility * edgeFade : weight;
                float bowlScaleSq = dot(i.bowlRight, i.bowlRight);
                if (bowlScaleSq > 0.0001)
                {
                    // 球面切线处深度为零。向内偏移汇聚点，留出碗底前缘。
                    float depth = 1 - dot(p,p) / (1.027 * 1.027);
                    float2 bowl = float2(p.x * (1.34 / 1.02), sqrt(max(0, depth)) * 1.24 - 0.36);
                    rayAngle = length(bowl) * 55;
                    rayAzimuth = atan2(bowl.y, bowl.x + 0.000001) / TWO_PI;
                    // 第四镜仅环波保留壳体 UV，避免越过中线时回折。
                    if (!inStage4)
                    {
                        ringAngle = rayAngle;
                        ringAzimuth = rayAzimuth;
                    }
                    float pyStart = 0.08, pyEnd = 0.42;
                    if (_Stage4VaporTint.a > 0.0001)
                    {
                        float k = saturate(_Stage4VaporTint.a);
                        pyStart = lerp(0.08, _Stage4RingRange.w, k);
                        pyEnd = lerp(0.42, _Stage4RingRange.w + 0.34, k);
                    }
                    float bowlMask = smoothstep(pyStart, pyEnd, p.y) * smoothstep(-0.045, 0.005, depth);
                    bowlWeight *= stage4Rays ? smoothstep(_Stage4RingRange.w, _Stage4RingRange.w + 0.34, p.y) * smoothstep(-0.045, 0.005, depth) : bowlMask;
                    ringWeight *= bowlMask;
                }
                float rays = 0, rings = 0;
                // 三层共用画面高度，不随壳体倾角、横向撑宽或投影回折改变。
                float screenY = 0.5 + 0.5 * i.screenYW.x / max(i.screenYW.y, 1e-5);
                float2 upper = _Stage4RayUpperFade.y > _Stage4RayUpperFade.x ? _Stage4RayUpperFade.xy : float2(0.52, 0.80);
                float upperFade = stage4Rays ? 1.0 - smoothstep(upper.x, upper.y, screenY) : 1.0;
                bool visibleRay = bowlWeight != 0 && upperFade != 0;
                UNITY_BRANCH
                if (showRays) rays = RadialRays(rayAzimuth, rayAngle, visibleRay) * bowlWeight;
                UNITY_BRANCH
                if (stage4Rays && showRays)
                {
                    float fadeAngle = rayAngle;
                    if (bowlScaleSq > 0.0001)
                    {
                        // bowl = 0 对应下沿汇聚点。用它和当前像素的视线夹角控制长度，保留 p.y 的符号。
                        const float originY = 1.027 * sqrt(1.0 - (0.36 / 1.24) * (0.36 / 1.24));
                        float invScaleSq = rcp(bowlScaleSq);
                        float forwardSq = saturate(1.0 - dot(p, p) * invScaleSq);
                        float originForwardSq = saturate(1.0 - originY * originY * invScaleSq);
                        float cosAngle = sqrt(forwardSq * originForwardSq) + p.y * originY * invScaleSq;
                        fadeAngle = degrees(acos(clamp(cosAngle, -1.0, 1.0)));
                    }
                    // 相邻整数周期之间插值，小数密度也能连续调节且首尾相接。
                    float densityU = max(1.0, _Stage4VaporFade.w);
                    float freq = floor(densityU);
                    float noise = 0;
                    [branch] if (_Stage4VaporFade.z != 0)
                    {
                        noise = RayFadeNoise(rayAzimuth, fadeAngle, freq, visibleRay);
                        [branch] if (densityU > freq)
                            noise = lerp(noise, RayFadeNoise(rayAzimuth, fadeAngle, freq + 1.0, visibleRay), frac(densityU));
                    }
                    float noiseOffset = noise * _Stage4VaporFade.z;
                    // 径向直接使用目标范围，只保留空间柔边。
                    float fadeStart = _Stage4VaporFade.x + noiseOffset;
                    float fadeEnd = fadeStart + max(1.0, _Stage4VaporFade.y);
                    float rangeFade = 1.0 - smoothstep(fadeStart, fadeEnd, fadeAngle);
                    float rayFade = rangeFade * upperFade;
                    if (_Stage4VaporLayers.z > 0.5)
                    {
                        if (bowlWeight <= 0.0001) discard;
                        float contour = 1.0 - smoothstep(0.0, 0.035, abs(rayFade - 0.5));
                        return float4(lerp(rayFade.xxx, float3(0, 1, 1), contour), 1);
                    }
                    rays *= rayFade;
                }
                UNITY_BRANCH
                if (showRings) rings = LatitudeRings(ringAzimuth, ringAngle, ndotv, ringWeight != 0) * ringWeight;
                float3 ribbonColor = lerp(_MainColor.rgb,_OuterRimColor.rgb,outerRim * 0.78);
                float3 ribbonRgb = ribbonColor * (rays * 1.18 + rings * 1.48);
                UNITY_BRANCH
                if (!stage4Rays && !inStage4)
                    return float4(col * alpha + glow * weight + ribbonRgb,saturate(alpha + rays * 0.36 + rings * 0.44));

                float k = saturate(_Stage4VaporTint.a);
                float baseMul = lerp(1.0, _Stage4VaporParams.z, k);
                alpha *= baseMul;
                float3 baseRgb = col * alpha;
                float3 glowRgb = glow * weight * lerp(1.0, _Stage4VaporParams.x, k);
                float3 lumaWeights = float3(0.299, 0.587, 0.114);
                float glowLuma = dot(glowRgb, lumaWeights);
                glowRgb = lerp(glowRgb, _Stage4VaporTint.rgb * glowLuma, k * 0.65);

                // 共享柔封顶时只让环波渐变，径向从切镜帧起就用第四镜的亮度和染色。
                ribbonRgb = ShadeRibbon(ribbonRgb, stage4Rays ? 1.0 : k);
                if (stage4Rays && showRings && k < 1.0)
                {
                    float3 ringRgb = ribbonColor * (rings * 1.48);
                    ribbonRgb += ShadeRibbon(ringRgb, k) - ShadeRibbon(ringRgb, 1.0);
                }
                return float4(baseRgb + glowRgb + ribbonRgb, saturate(alpha + rays * 0.36 + rings * 0.44));
            }
            ENDHLSL
        }
    }
}
