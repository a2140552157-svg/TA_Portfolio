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
                float3 ws = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.viewDirWS = GetCameraPositionWS() - ws;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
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
            float RadialRays(float u,float angle)
            {
                // 同一段光丝、侵蚀和亮度共用径向位移，沿途保持方位角不变。
                float travel = _Flow.x * _RayParams.x;
                float flow = angle / 120 * _WaveRibbon.y - travel;
                float repeats = max(1,round(_WaveRibbon.x));
                float laneU = u * max(1,round(repeats * 0.5));
                float3 noise = SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,float2(laneU,flow * 0.4)).rgb;
                float bend = (SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,float2(laneU,0.37)).r - 0.5) * 1.63 * _RayParams.y;
                float lane = smoothstep(_RayParams.z - 0.08,_RayParams.z + 0.23,noise.r + (noise.b - 0.5) * 0.25);
                float2 uv = float2(flow,u * repeats + bend * 0.32);
                float2 uv2 = float2(flow * 1.43 + 0.37,uv.y + 0.5 - bend * 0.18);
                float r1 = SAMPLE_TEXTURE2D(_WaveRibbonMap,sampler_WaveRibbonMap,uv).r;
                float r2 = SAMPLE_TEXTURE2D(_WaveRibbonMap,sampler_WaveRibbonMap,uv2).r;
                float2 seam = smoothstep(0,0.065,abs(frac(float2(uv.x,uv2.x) + 0.5) - 0.5));
                r1 = r1 * seam.x + 0.22 * noise.g * noise.g * noise.g;
                float strands = smoothstep(0.01,0.54,r1 + r2 * seam.y * 0.83);
                float rays = lerp(0.035,1,lane) * strands * 0.8 + smoothstep(0.1,0.76,r1) * 0.18;
                float root = (1 - smoothstep(5,28,angle)) * lerp(0.64,0.32 + lane * 0.55,smoothstep(0,12,angle));
                return pow(saturate(root + rays * smoothstep(0,9,angle)),max(0.2,_WaveRibbon.w)) * _WaveRibbon.z;
            }
            //--------------------纬向环波--------------------
            float LatitudeRings(float u,float angle,float ndotv)
            {
                float travel = _Flow.x * _RingParams.y;
                float flow = angle - travel;
                float3 noise = SAMPLE_TEXTURE2D(_VaporNoiseMap,sampler_VaporNoiseMap,float2(u * 4 + 0.17,flow * 0.014)).rgb;
                float offset = ((noise.r - 0.5) * 1.5 + (noise.b - 0.5) * 0.55) * _RingWarp;
                // 保留原来的投影间距，只循环波形，波峰和扰动一起向外平移。
                float spacing = max(5,_RingParams.z) * 0.77;
                float d = (frac((flow + offset - 32) / spacing + 0.5) - 0.5) * spacing;
                float width = min(_RingParams.w * (0.47 + noise.b * 0.54),_RingParams.z * 0.16);
                float crest = 1 - smoothstep(0,width,abs(d));
                float skirt = 1 - smoothstep(0,width * 2.6,abs(d + width * 0.55));
                float ripple = 0.85 + 0.15 * cos((flow + offset) * 2.2);
                float envelope = smoothstep(8,22,angle) * (1 - smoothstep(58,74,angle));
                float edge = smoothstep(30,52,angle) * (1 - smoothstep(0.055,0.19,ndotv));
                return ((crest + skirt * 0.28) * (0.42 + noise.g * 0.85) * ripple * 0.36 * envelope + edge * 0.21) * _RingParams.x;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float v = i.uv.y;
                float topFade = 1 - smoothstep(_Flow.z,_Flow.w,v);
                if (topFade <= 0) discard;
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
                float top = 1 - smoothstep(0.52,1,v + (1 - lerp(tear,streaks,0.4)) * _Streak.w);
                if (top <= 0) discard;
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
                float2 p = -float2(dot(viewDir,i.bowlRight),dot(viewDir,i.bowlDown));
                float angle = v * _ShellAngle, azimuth = u;
                float bowlWeight = weight;
                if (dot(i.bowlRight,i.bowlRight) > 0.0001)
                {
                    // 球面切线处深度为零。向内偏移汇聚点，留出碗底前缘。
                    float depth = 1 - dot(p,p) / (1.027 * 1.027);
                    float2 bowl = float2(p.x * (1.34 / 1.02),sqrt(max(0,depth)) * 1.24 - 0.36);
                    angle = length(bowl) * 55;
                    azimuth = atan2(bowl.y,bowl.x + 0.000001) / TWO_PI;
                    bowlWeight *= smoothstep(0.08,0.42,p.y) * smoothstep(-0.045,0.005,depth);
                }
                float rays = 0, rings = 0;
                UNITY_BRANCH
                if (_WaveRibbon.z > 0) rays = RadialRays(azimuth,angle) * bowlWeight;
                UNITY_BRANCH
                if (_RingParams.x > 0) rings = LatitudeRings(azimuth,angle,ndotv) * bowlWeight;
                float3 ribbonRgb = lerp(_MainColor.rgb,_OuterRimColor.rgb,outerRim * 0.78) * (rays * 1.18 + rings * 1.48);
                return float4(col * alpha + glow * weight + ribbonRgb,saturate(alpha + rays * 0.36 + rings * 0.44));
            }
            ENDHLSL
        }
    }
}
