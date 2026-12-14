Shader "0YZLibrary/MeteorReentryVapor"
{
    Properties
    {
        [NoScaleOffset] _VaporNoiseMap("气浪噪声图 (R扭曲 G拉丝 B侵蚀)",2D) = "gray" {}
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
                float4 _WarmEdgeTint;
                float _WaveNoiseTilingU, _WaveNoiseTilingV, _StreakWarp, _WaveDistort;
            CBUFFER_END
            TEXTURE2D(_VaporNoiseMap);
            SAMPLER(sampler_VaporNoiseMap);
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
            };
            Varyings Vert(Attributes input)
            {
                Varyings o;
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
                float rim = pow(1 - saturate(dot(normalize(i.normalWS),viewDir)),_Core.z);
                float keep = lerp(_Style.x,1,saturate(rim * _Core.w + core));
                float weight = top * topFade * _Flow.y * visibility;
                float alpha = saturate((density * keep * band + core) * weight);
                float3 col = lerp(_ShadowTint.rgb,_MainColor.rgb,saturate(waves * 0.8 + rim * 0.5));
                col = lerp(col,_WarmEdgeTint.rgb,(1 - waves) * 0.35 * (1 - rim));
                float3 glow = _MainColor.rgb * (rim * waves * band * 1.45) + _BottomCoreColor.rgb * (core * 0.68);
                return float4(col * alpha + glow * weight,alpha);
            }
            ENDHLSL
        }
    }
}
