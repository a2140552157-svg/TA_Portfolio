Shader "Hidden/YZ/Stage2ImpactRidges"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex("岩石噪声",2D) = "gray" {}
        [HideInInspector] _BurstRidge("碎石参数",Vector) = (1,1.3175,1,1.2)
        [HideInInspector] _SlabControls("翘起高度与裂带范围",Vector) = (1,3,0,0)
        [HideInInspector] _RidgeDuration("碎石时长",Float) = 2.8
        [HideInInspector] _BurstData("爆炸参数",Vector) = (0,0,1,1)
        [HideInInspector] _BurstSeconds("撞地秒数",Float) = 0
        [HideInInspector] _MidImpact("中景",Float) = 0
        [HideInInspector] _CloseFace("贴脸参数",Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5" "RenderType"="Opaque" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float4 _Stage3GroundAtmo, _Stage3GroundWarmTint, _Stage3HorizonFogColor;
        CBUFFER_START(UnityPerMaterial)
            float4 _BurstRidge, _SlabControls;
            float _RidgeDuration;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _BurstData)
            UNITY_DEFINE_INSTANCED_PROP(float, _BurstSeconds)
            UNITY_DEFINE_INSTANCED_PROP(float, _MidImpact)
            UNITY_DEFINE_INSTANCED_PROP(float4, _CloseFace)
        UNITY_INSTANCING_BUFFER_END(Props)
        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float3 uv : TEXCOORD0; // 编号、上下边、板深
            float2 anchor : TEXCOORD1;
            float2 dir : TEXCOORD2;
            float4 shape : TEXCOORD3; // 区域、面类型、翘起权重、随机值
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 stoneUV : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half4 surface : TEXCOORD2;
            float3 positionWS : TEXCOORD4;
            half4 heat : TEXCOORD3;
        };
        //--------------------三个通道共用的地壳铰链变换--------------------
        void EvalRidge(Attributes v,out Varyings o)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            o = (Varyings)0;
            o.positionCS = float4(0,0,0,1);
            float4 data = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstData);
            float seconds = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstSeconds);
            float mid = UNITY_ACCESS_INSTANCED_PROP(Props,_MidImpact);
            bool rim = v.shape.x < 0.5, band = v.shape.x > 0.5 && v.shape.x < 1.5, foreground = mid < -0.5;
            if ((mid > 0.5 && v.uv.x >= 22) || (foreground && rim) || seconds < 0 || seconds >= _RidgeDuration || _BurstRidge.x <= 0.001) return;
            float radius = max(0.03,_BurstRidge.y), weight = v.shape.z, bias = v.shape.w;
            float2 anchor = v.anchor;
            float stretch = (_SlabControls.y - 1.15) / 1.85;
            float2 across = float2(v.dir.y,-v.dir.x);
            if (band)
            {
                float along = dot(anchor,across);
                anchor += across * ((along < 0 ? -1.0 : 1.0) * (abs(along) - 1.15) * (stretch - 1));
            }
            else if (!rim) anchor *= _SlabControls.y / 3;
            float dist = length(anchor);
            float jitter = frac(v.uv.x * 0.618034 + data.y * 13.71 + bias);
            float delay = rim ? jitter * 0.04 : min(0.42,max(0,dist - 0.5) * 0.112 + jitter * 0.04);
            float sa, ca;
            sincos(data.y * TWO_PI,sa,ca);
            float2x2 rot = float2x2(ca,sa,-sa,ca);
            float2 offset = mul(rot,anchor) * radius;
            if (foreground)
            {
                float4 wave = UNITY_ACCESS_INSTANCED_PROP(Props,_CloseFace);
                delay = 0.46 * saturate(0.5 + 0.5 * dot(offset,wave.xy) / max(0.001,_SlabControls.z)) + jitter * 0.025;
            }
            delay = min(delay,_RidgeDuration * 0.52);
            float elapsed = seconds - delay;
            if (elapsed <= 0) return;
            float p = saturate(elapsed / min(0.09 + bias * 0.04,(_RidgeDuration - delay) * 0.55));
            float ct = seconds / _RidgeDuration;
            float shake = elapsed < 0.19 ? sin(elapsed * 119 + jitter * TWO_PI) * (1 - smoothstep(0.05,0.19,elapsed)) : 0;
            float pop = 1 - pow(1 - p,3) + (0.12 * sin(p * PI) + 0.018 * shake) * p;
            float settle = 1 - smoothstep(0.77,1,ct);
            float2 dir = mul(rot,v.dir);
            float3 anchorWS = TransformObjectToWorld(float3(offset.x,0,offset.y));
            float guard = smoothstep(2.4,6.2,distance(GetCameraPositionWS(),anchorWS));
            float lift = pop * settle * guard;
            if (lift <= 0.002) return;
            //--------------------水平拼接与高度分别约束，合页始终压在地表下--------------------
            float footprint = min(_BurstRidge.x,1) + 0.065 * max(0,_BurstRidge.x - 1);
            float lateral = radius * footprint * (band ? stretch : 1);
            float reach = radius * footprint;
            float angle = rim ? 26 * weight : band ? 16 * weight : 7 * weight;
            float cap = foreground ? 0.10 : rim ? 0.28 : band ? 0.14 * weight : 0.055;
            float height = _SlabControls.x * (foreground ? 0.62 : 1);
            float tilt = radians(min(rim ? 30.0 : foreground ? 10.0 : 20.0,angle * _BurstRidge.z * height));
            float st = min(sin(tilt),cap * _SlabControls.x / max(0.001,v.uv.z * reach)) * lift;
            float c = sqrt(saturate(1 - st * st));
            float3 axis = float3(dir.y,0,-dir.x);
            float3 rise = float3(dir.x * c,st,dir.y * c);
            float3 normal = float3(-dir.x * st,c,-dir.y * st);
            float skirt = max(1.0,_SlabControls.x) * 1.12;
            float3 local = axis * (v.positionOS.x * lateral) + rise * (v.positionOS.z * reach) + normal * (v.positionOS.y * skirt);
            local.y -= 0.0015 + (1 - saturate(lift)) * 0.014;
            o.positionWS = TransformObjectToWorld(local + float3(offset.x,0,offset.y));
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(axis * v.normalOS.x + normal * v.normalOS.y + rise * v.normalOS.z * (lateral / reach));
            float2 planeUV = v.anchor + across * v.positionOS.x + v.dir * v.positionOS.z;
            o.stoneUV = planeUV * 1.72 + data.y + v.positionOS.y * float2(0.38,1.1);
            o.surface = half4(v.shape.y,v.uv.y,saturate((dist - 0.95) / 2.8),v.positionOS.z / v.uv.z);
            o.heat = half4(ct,1 - smoothstep(0.05,0.38,seconds),data.z * lift,bias);
        }
        ENDHLSL
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back
            Blend Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            Varyings Vert(Attributes v)
            {
                Varyings o;
                EvalRidge(v,o);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 tex = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,i.stoneUV).rgb;
                half grain = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,i.stoneUV * 5.7).r;
                half top = step(0.75h,i.surface.x), inner = 1 - abs(2 * i.surface.x - 1);
                half dist = i.surface.z, edge = smoothstep(0.78h,1.0h,i.surface.w);
                half root = 1 - smoothstep(0.66h,1.0h,i.surface.y);
                half3 N = SafeNormalize(i.normalWS);
                half sky = saturate(dot(N,half3(0.24,0.94,-0.23)));
                half3 rock = lerp(half3(0.14,0.157,0.18),half3(0.27,0.285,0.305),dist);
                rock *= 0.63h + tex.r * 0.38h + grain * 0.19h + i.heat.w * 0.17h;
                rock *= lerp(0.5h + 0.12h * tex.g,1.0h,top) * (1 - root * 0.58h);
                rock += half3(0.06,0.031,0.012) * sky * sky;
                half vein = 1 - smoothstep(0.014h,0.09h,abs(tex.g + grain * 0.12h - 0.54h));
                rock *= 1 - vein * top * 0.24h;
                half heat = exp(-dist * 1.15h) * (1 - i.heat.x * 0.8h) * i.heat.z * _BurstRidge.w;
                half3 ember = lerp(half3(3.8,0.72,0.035),half3(0.95,0.078,0.006),i.heat.x);
                half fissure = (inner * (0.23h + 0.48h * root) + root * 0.19h) * (0.42h + tex.b * 0.58h + vein * 0.55h);
                half3 warm = half3(0.48,0.13,0.025) * (edge * 0.22h + i.heat.y * (0.27h + 0.4h * inner));
                float3 color = rock + (ember * fissure + warm) * heat;
                if (_Stage3GroundAtmo.w > 0.0)
                {
                    float rim = saturate(N.y) * (1.0 - saturate(dot(N, GetWorldSpaceNormalizeViewDir(i.positionWS))));
                    color *= lerp(1.0, _Stage3GroundWarmTint.rgb * 0.88, _Stage3GroundAtmo.x);
                    color += _Stage3GroundWarmTint.rgb * (rim * rim * _Stage3GroundAtmo.y);
                    float d = distance(i.positionWS.xz, GetCameraPositionWS().xz);
                    color = lerp(color, _Stage3HorizonFogColor.rgb, smoothstep(_Stage3GroundAtmo.z, _Stage3GroundAtmo.z + _Stage3GroundAtmo.w, d));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ZTest LEqual
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };
            DepthVaryings DepthVert(Attributes v)
            {
                DepthVaryings o;
                Varyings r;
                EvalRidge(v,r);
                o.positionCS = r.positionCS;
                return o;
            }
            half DepthFrag(DepthVaryings i) : SV_Target
            {
                return i.positionCS.z;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
            };
            DepthNormalsVaryings DepthNormalsVert(Attributes v)
            {
                Varyings r;
                EvalRidge(v,r);
                DepthNormalsVaryings o;
                o.positionCS = r.positionCS;
                o.normalWS = r.normalWS;
                return o;
            }
            half4 DepthNormalsFrag(DepthNormalsVaryings i) : SV_Target
            {
                half3 normalWS = SafeNormalize(i.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode((float3)normalWS);
                    half3 packedNormalWS = PackFloat2To888(saturate(octNormalWS * 0.5 + 0.5));
                    return half4(packedNormalWS,0);
                #else
                    return half4(normalWS,0);
                #endif
            }
            ENDHLSL
        }
    }
}
