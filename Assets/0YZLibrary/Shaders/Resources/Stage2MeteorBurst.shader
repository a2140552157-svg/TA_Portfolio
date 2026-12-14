Shader "Hidden/YZ/Stage2MeteorBurst"
{
    Properties
    {
        [NoScaleOffset] _ShapesTex ("爆炸形状（R冲击环 B火舌）", 2D) = "black" {}
        [NoScaleOffset] _VioletTex ("电离紫光贴图（G 通道）", 2D) = "black" {}
        [NoScaleOffset] _DomeFireTex ("Dome Fire Cells (Seamless)", 2D) = "gray" {}
        [NoScaleOffset] _FlareTex ("Anamorphic Flare", 2D) = "black" {}
        [NoScaleOffset] _NoiseTex ("Noise RGB (R:Warp G:Streak B:Dissolve)", 2D) = "gray" {}
        [HideInInspector] _BurstData("Time Seed Brightness Debris", Vector) = (0,0,1,1)
        [HideInInspector] _BurstDome("双层穹顶", Vector) = (0.82,0.90,1.28,1)
        [HideInInspector] _BurstFlow("噪声与拉丝", Vector) = (1,1,1,0.23)
        [HideInInspector] _BurstRing("地面冲击环", Vector) = (2.2,0.32,1,1)
        [HideInInspector] _BurstFlash("爆闪与火花", Vector) = (0.1,1,1,1)
        [HideInInspector] _BurstViolet("径向电离紫光强度", Float) = 1
        [HideInInspector] _VioletShape("紫光范围", Vector) = (1.1,0.7,1.12,1.25)
        [HideInInspector] _VioletTiming("紫光时序", Vector) = (0.45,0.42,0.76,0)
        [HideInInspector] _CloseFace("贴脸爆炸", Float) = 0
        [HideInInspector] _BurstSeconds("Elapsed seconds", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+35" "RenderType"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_ShapesTex);
            SAMPLER(sampler_ShapesTex);
            TEXTURE2D(_VioletTex);
            SAMPLER(sampler_VioletTex);
            TEXTURE2D(_DomeFireTex);
            SAMPLER(sampler_DomeFireTex);
            TEXTURE2D(_FlareTex);
            SAMPLER(sampler_FlareTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _BurstData;
                float4 _BurstDome, _BurstFlow, _BurstRing, _BurstFlash;
                float4 _VioletShape, _VioletTiming;
                float _BurstSeconds, _BurstViolet, _CloseFace;
            CBUFFER_END
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                half4 tint : TEXCOORD1;
                float2 domeUV : TEXCOORD2;
            };
            float3 Random3(float x)
            {
                float3 p = frac(x * float3(0.1031,0.1030,0.0973));
                p += dot(p,p.yzx + 33.33);
                return frac((p.xxy + p.yzz) * p.zyx);
            }
            float DomeRadius(float t)
            {
                float fast = saturate(t / 0.15), expand = saturate((t - 0.15) / 0.40), drift = saturate((t - 0.55) / 0.45);
                return 0.14 + fast * (0.80 - 0.22 * fast) + expand * (1.08 - 0.38 * expand) + 0.18 * drift * (2 - drift);
            }
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                float t = _BurstData.x, seed = _BurstData.y, id = v.z;
                float3 p = 0;
                float3 view = SafeNormalize(GetWorldSpaceViewDir(TransformObjectToWorld(float3(0,0,0))));
                float3 right = SafeNormalize(float3(view.z,0,-view.x));
                float3 up = cross(view,right);
                o.uv = v;
                o.tint = 1;
                o.domeUV = 0;
                if (id < 0.5)
                {
                    float wave = 1 - saturate(t / 0.64);
                    float r = _BurstRing.x * (1 - wave * wave * wave);
                    float a = seed * TWO_PI;
                    float2 sc = float2(sin(a),cos(a));
                    o.uv.xy = float2(v.x * sc.y - v.y * sc.x,v.x * sc.x + v.y * sc.y);
                    p = float3(v.x,0,v.y) * r;
                    o.tint.a = 1 - smoothstep(0.22,0.69,t);
                }
                else if (id < 1.9)
                {
                    bool air = id > 1.5;
                    float a = frac(v.x) * TWO_PI, b = v.y * HALF_PI;
                    float radius = DomeRadius(t);
                    radius *= air ? _BurstDome.z : 1;
                    float3 n = float3(cos(a) * cos(b),sin(b),sin(a) * cos(b));
                    float3 shape = float3(1,_BurstDome.x,1);
                    p = n * shape * radius;
                    float3 worldView = GetWorldSpaceViewDir(TransformObjectToWorld(p));
                    float3 normalWS = TransformObjectToWorldNormal(n / shape);
                    float facing = dot(normalWS,SafeNormalize(worldView));
                    // Keep one surface when the expanding shell passes the camera.
                    float3 eye = TransformWorldToObject(GetCameraPositionWS()) / shape;
                    o.uv.xy = float2(dot(eye,eye) < radius * radius ? -facing : facing,n.y);
                    // Keep U unwrapped for continuous derivatives across the seam.
                    o.domeUV = float2(v.x * (air ? 6.0 : 4.0) + seed,v.y * (air ? 1.65 : 1.25) - t * _BurstFlow.z * (air ? 3.6 : 2.4));
                    o.tint.a = air ? 1 - smoothstep(0.28,0.73,t) : 1 - smoothstep(0.48,0.82,t);
                }
                else if (id < 2.5)
                {
                    float spread = 1 + 0.6 * _CloseFace;
                    p = (right * v.x * 2.65 + up * v.y * 1.14) * spread + float3(0,0.15,0);
                    o.tint.a = 1 - smoothstep(0.18 * _BurstFlash.x,_BurstFlash.x,_BurstSeconds);
                }
                else if (id < 2.7)
                {
                    // 与穹顶使用相同的椭球距离，穿过近裁剪面时用屏幕空间辉光衔接。
                    float3 eye = TransformWorldToObject(GetCameraPositionWS());
                    eye.y /= max(_BurstDome.x,0.001);
                    float reach = DomeRadius(t) - length(eye);
                    o.tint.a = _CloseFace * smoothstep(-0.20,0.08,reach) * smoothstep(0,0.09,t) * (1 - smoothstep(0.24,0.61,t));
                    o.pos = o.tint.a > 0.002 ? float4(v.xy,UNITY_NEAR_CLIP_VALUE,1) : float4(0,0,0,1);
                    return o;
                }
                else if (id < 2.95)
                {
                    float vAge = saturate(t / max(_VioletTiming.x,0.001));
                    float extent = _VioletShape.x + _VioletShape.y * (1 - pow(1 - vAge,2.2));
                    p = right * (v.x * extent * _VioletShape.z) + up * (v.y * extent * _VioletShape.w) + float3(0,0.04,0);
                    o.tint.a = (1 - smoothstep(_VioletTiming.y,_VioletTiming.z,t)) * _BurstViolet;
                }
                else
                {
                    float3 h = Random3(id + seed * 131);
                    float a = id * 2.39996 + seed * TWO_PI;
                    float3 dir = float3(cos(a),0,sin(a));
                    if (id < 43)
                    {
                        float delay = id < 11 ? 0.015 + 0.03 * h.x : 0.16 + 0.14 * h.y;
                        float age = saturate((t - delay) / (0.24 + h.z * 0.39));
                        bool steep = frac(id * 0.25) < 0.125;
                        float3 ray = normalize(dir + float3(0,0.18 + h.y * 1.65 + (steep ? 0.55 : 0),0));
                        bool closeRay = _CloseFace > 0.5 && id < 7;
                        if (closeRay) ray = SafeNormalize(view * 0.72 + right * ((frac(id * 0.5) - 0.25) * (1.2 + h.z)) + up * (0.28 + h.y * 0.65));
                        float3 side = SafeNormalize(cross(ray,view));
                        float width = closeRay ? 0.32 : (frac(id * 0.35) < 0.35 ? 0.26 : 0.09);
                        float reach = (0.9 + h.x * 1.9) * (1 - (1 - age) * (1 - age));
                        float along = lerp(age * 0.96,1.0,v.y * 0.5 + 0.5);
                        p = ray * reach * along + side * v.x * width * (1 - 0.35 * age);
                        p.y += 0.035;
                        o.tint.a = smoothstep(0,0.05,age) * (1 - age);
                    }
                    else
                    {
                        // Eight triangular faces, spinning about two axes along a ballistic arc.
                        float3 signDir = frac(floor(v.x / float3(1,2,4)) * 0.5) * 4 - 1;
                        float3 axis = v.y < 0.5 ? float3(1,0,0) : (v.y < 1.5 ? float3(0,1,0) : float3(0,0,1));
                        float age = saturate((t - 0.05 * h.z) / (0.58 + 0.42 * h.x));
                        float3 stone = axis * signDir * float3(1,0.42,0.7);
                        float spin = a + age * (5 + 9 * h.z);
                        float2 sc = float2(sin(spin),cos(spin));
                        stone.xy = stone.xy * sc.y + float2(-stone.y,stone.x) * sc.x;
                        stone.xz = stone.xz * sc.y + float2(-stone.z,stone.x) * sc.x;
                        p = dir * (0.07 + age * (0.5 + h.z * 1.42));
                        p.y = (0.45 + h.y * 1.02) * 4 * age * (1 - age);
                        p += stone * (0.026 + 0.10 * h.z * h.z) * _BurstData.w * (1 - smoothstep(0.78,1,age));
                        float heat = (1 - smoothstep(0.03,0.42,age)) * (0.42 + signDir.y * 0.32);
                        o.tint = half4(half3(0.035,0.015,0.012) * (1 + 0.55 * signDir.x) + half3(0.65,0.085,0.008) * heat,smoothstep(0,0.07,age) * (1 - smoothstep(0.79,1,age)));
                    }
                }
                o.pos = o.tint.a > 0.001h || id >= 3 ? TransformObjectToHClip(p) : float4(0,0,0,1);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half w = i.tint.a;
                clip(w - 0.002h);
                float2 uv = i.uv.xy;
                float id = i.uv.z;
                half3 col = i.tint.rgb;
                if (id < 0.5)
                {
                    float r = length(uv);
                    float2 ringUV = uv * 0.5 + 0.5;
                    half cell = SAMPLE_TEXTURE2D(_DomeFireTex,sampler_DomeFireTex,ringUV * 1.6 - _BurstData.x * 0.28).r;
                    ringUV += uv * ((cell - 0.5) * 0.025 * _BurstRing.w);
                    half ringMask = SAMPLE_TEXTURE2D(_ShapesTex,sampler_ShapesTex,ringUV).r;
                    half erosion = smoothstep(0.28,0.69,_BurstData.x);
                    half intact = 1 - smoothstep(0.65 * cell,0.65 * cell + 0.35,erosion);
                    half wake = smoothstep(0.66 - _BurstRing.y,0.66,r);
                    half spill = (1 - smoothstep(0.15,0.92,r)) * 0.75;
                    col = lerp(half3(2.4,0.45,0.03),half3(5.4,2.2,0.02),smoothstep(0.05,0.60,ringMask));
                    col = lerp(col,half3(8.5,6.2,0.05),smoothstep(0.58,0.95,ringMask));
                    col = col * ringMask * intact * lerp(0.35,1.0,wake) + half3(1.65,0.77,0.06) * spill;
                    w *= _BurstRing.z;
                }
                else if (id < 1.9)
                {
                    clip(uv.x);
                    float t = _BurstData.x;
                    float height = uv.y;
                    half poleFade = 1 - smoothstep(0.94,1.0,height);
                    float warp = (SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,i.domeUV).r - 0.5) * _BurstFlow.x;
                    float2 warpedUV = i.domeUV + warp * float2(0.065,0.12);
                    half2 detail = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,warpedUV).gb;
                    half strands = smoothstep(0.18,0.85,detail.x) * poleFade * _BurstFlow.y;
                    half fireCell = detail.y;
                    if (id < 1.5)
                    {
                        float2 fireUV = i.domeUV * float2(0.75,0.85) + warp * float2(0.05,0.08);
                        fireCell = SAMPLE_TEXTURE2D(_DomeFireTex,sampler_DomeFireTex,fireUV).r;
                    }
                    half cloud = lerp(0.5,fireCell,poleFade);
                    half erosion = smoothstep(_BurstFlow.w,max(0.72,_BurstFlow.w + 0.05),t);
                    half shell = saturate(cloud * 0.72 + detail.x * poleFade * 0.18 + height * 0.10);
                    w *= 1 - smoothstep(shell * 0.72,shell * 0.72 + 0.28,erosion);
                    half rim = 1 - smoothstep(0,0.24,uv.x + warp * poleFade * 0.055);
                    half skirt = 1 - smoothstep(0,0.20,height);
                    if (id > 1.5)
                    {
                        half film = 1 - smoothstep(0,0.095,uv.x);
                        col = half3(7.5,5.2,0.08) * film + half3(3.2,1.12,0.06) * (rim * 0.58 + skirt * 0.28);
                        col += half3(5.8,3.65,0.04) * strands * (0.12 + rim + skirt * 0.38);
                        return half4(col * w * _BurstData.z * _BurstDome.w,0);
                    }
                    half core = smoothstep(0.14,0.95,uv.x);
                    half mask = saturate(core + skirt);
                    half cool = saturate(smoothstep(0.08,0.50,t) * 1.15 + (1 - uv.x) * 0.22 + height * 0.06 - skirt * 0.30);
                    half hotCore = saturate(skirt * core);
                    half3 yellow = lerp(half3(7.2,5.4,0.02),half3(13.5,11.2,1.8),hotCore * hotCore);
                    col = lerp(yellow,half3(7.6,2.6,0.01),smoothstep(0,0.5,cool));
                    col = lerp(col,half3(5.8,0.92,0.005),smoothstep(0.5,1,cool));
                    half spots = (1 - smoothstep(0.25,0.55,cloud)) * smoothstep(0.12,0.36,t);
                    col = lerp(col,half3(3.4,0.38,0.005),spots * 0.65);
                    col += lerp(half3(8.5,6.2,0.05),half3(4.2,0.85,0.01),cool) * (rim * rim + skirt + 0.42 * strands);
                    half opacity = saturate(lerp(0.68,0.96,mask) * _BurstDome.y * w) * saturate(_BurstData.z);
                    return half4(col * (0.42 + mask * 0.58) * w * _BurstData.z,opacity);
                }
                else if (id < 2.5)
                {
                    float r2 = dot(uv,uv);
                    float glow = exp2(-6 * (3.8 * uv.x * uv.x + uv.y * uv.y));
                    half flare = SAMPLE_TEXTURE2D(_FlareTex,sampler_FlareTex,uv * 0.5 + 0.5).r;
                    col = (half3(13,9.8,1.4) * glow * glow + half3(6.8,3.6,0.02) * glow) * _BurstFlash.y + half3(9,6.4,0.12) * flare * _BurstFlash.z;
                    w *= 1 - smoothstep(0.65,1,r2);
                }
                else if (id < 2.7)
                {
                    float2 delta = uv - float2(0,-0.55 * _ProjectionParams.x);
                    half glow = exp2(-1.8 * dot(delta,delta));
                    half coverage = saturate(w * _BurstFlash.y * (0.56 + 0.36 * glow));
                    col = lerp(half3(6.8,3.6,0.02),half3(13,9.8,1.4),glow * glow * 0.28);
                    return half4(col * coverage * _BurstData.z,coverage * saturate(_BurstData.z));
                }
                else if (id < 2.95)
                {
                    float2 glowUV = float2(uv.x * 0.5 + 0.5,uv.y * 0.84 + 0.16);
                    half g = SAMPLE_TEXTURE2D(_VioletTex,sampler_VioletTex,glowUV).g;
                    w *= g * smoothstep(0,0.08,uv.y);
                    col = lerp(half3(1.45,1.05,4.8),half3(4.8,4.2,8.6),smoothstep(0.22,0.85,g));
                }
                else if (id < 43)
                {
                    half s = SAMPLE_TEXTURE2D(_ShapesTex,sampler_ShapesTex,uv * 0.5 + 0.5).b;
                    col = lerp(half3(6.2,1.15,0.01),half3(11,8.6,0.85),smoothstep(0.28,0.82,s));
                    w *= _BurstFlash.w * s;
                }
                else return half4(col * w,w);
                return half4(col * w * _BurstData.z,0);
            }
            ENDHLSL
        }
    }
}
