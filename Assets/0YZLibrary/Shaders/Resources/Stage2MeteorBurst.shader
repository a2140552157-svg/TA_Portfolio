Shader "Hidden/YZ/Stage2MeteorBurst"
{
    Properties
    {
        [NoScaleOffset] _ShapesTex ("爆炸形状（R冲击环 G电离紫光 B火舌 A横向爆闪）", 2D) = "black" {}
        [NoScaleOffset] _DomeFireTex ("Dome Fire Cells (Seamless)", 2D) = "gray" {}
        [NoScaleOffset] _NoiseTex ("Noise RGB (R:Warp G:Streak B:Dissolve)", 2D) = "gray" {}
        [HideInInspector] _BurstData("Time Seed Brightness Debris", Vector) = (0,0,1,1)
        [HideInInspector] _WaveControls("波体亮度 高光 转色开始 转色结束", Vector) = (1,1,0.08,0.50)
        [HideInInspector] _WaveStart("初爆色", Vector) = (7.2,5.4,0.02,1)
        [HideInInspector] _WaveMiddle("中段色", Vector) = (7.6,2.6,0.01,1)
        [HideInInspector] _WaveEnd("消散色", Vector) = (5.8,0.92,0.005,1)
        [HideInInspector] _WaveCore("贴地核心色", Vector) = (13.5,11.2,1.8,1)
        [HideInInspector] _WaveSpot("火焰斑块色", Vector) = (3.4,0.38,0.005,1)
        [HideInInspector] _WaveRimStart("初爆边缘色", Vector) = (8.5,6.2,0.05,1)
        [HideInInspector] _WaveRimEnd("消散边缘色", Vector) = (4.2,0.85,0.01,1)
        [HideInInspector] _BurstDome("双层穹顶", Vector) = (0.82,0.90,1.28,1)
        [HideInInspector] _BurstFlow("噪声与拉丝", Vector) = (1,1,1,0.23)
        [HideInInspector] _BurstCrater("地面裂坑", Vector) = (1.55,2.8,0.58,1.35)
        [HideInInspector] _CrackParams("地裂范围、强度、时间、围圈倍率", Vector) = (3.4408,1,0.38,0.85)
        [HideInInspector] _RidgeArmAngles("石板裂带方位", Vector) = (-0.0642241,1.629454,3.1313467,4.5649401)
        [HideInInspector] _RidgeStretch("裂带纵向伸展", Float) = 1
        [HideInInspector] _MidImpact("中景砸地", Float) = 0
        [HideInInspector] _BurstRing("地面冲击环", Vector) = (2.2,0.32,1,1)
        [HideInInspector] _BurstFlash("爆闪与火花", Vector) = (0.1,1,1,1)
        [HideInInspector] _BurstViolet("径向电离紫光强度", Float) = 1
        [HideInInspector] _VioletShape("紫光范围", Vector) = (1.1,0.7,1.12,1.25)
        [HideInInspector] _VioletTiming("紫光时序", Vector) = (0.45,0.42,0.76,0)
        [HideInInspector] _CloseFace("贴脸爆炸", Vector) = (0,1,0.55,0.28)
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
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_ShapesTex);
            SAMPLER(sampler_ShapesTex);
            TEXTURE2D(_DomeFireTex);
            SAMPLER(sampler_DomeFireTex);
            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _FgHoleOrigin, _FgHoleBounds;
                float4 _CrackParams, _RidgeArmAngles; // 辐射半径、亮度、扩散时间、石板半径倍率
                float4x4 _RidgeBends;
                float _RidgeStretch;
                float4 _BurstCrater; // 半径倍率、留存秒数、坑底暗度、熔岩亮度
                float4 _WaveControls, _WaveStart, _WaveMiddle, _WaveEnd;
                float4 _WaveCore, _WaveSpot, _WaveRimStart, _WaveRimEnd;
                float4 _BurstDome, _BurstFlow, _BurstRing, _BurstFlash;
                float4 _VioletShape, _VioletTiming;
                float _BurstViolet;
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                half4 tint : TEXCOORD1;
                float2 domeUV : TEXCOORD2;
                float2 holeXZ : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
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
            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input,o);
                float3 v = input.positionOS;
                float4 burstData = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstData);
                float burstSeconds = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstSeconds);
                float midImpact = UNITY_ACCESS_INSTANCED_PROP(Props,_MidImpact);
                float4 closeFace = UNITY_ACCESS_INSTANCED_PROP(Props,_CloseFace);
                float t = burstData.x, seed = burstData.y, id = v.z;
                float3 p = 0;
                o.uv = v;
                o.tint = 0;
                o.domeUV = 0;
                o.holeXZ = 0;
                o.pos = float4(0,0,0,1);
                if (id < -0.5)
                {
                    float ct = saturate(burstSeconds / max(_BurstCrater.y,0.05));
                    if (_BurstCrater.x <= 0.001 || _BurstCrater.y <= 0.001 || burstSeconds < 0 || ct >= 1) return o;
                    float expand = 1 - pow(1 - saturate(burstSeconds / 0.08),3);
                    float reach = _CrackParams.x;
                    float spread = saturate((burstSeconds - 0.06) / max(0.01,_CrackParams.z));
                    float extent = lerp(0.25,1.0,expand) + (reach - 1) * spread;
                    float2 sc = float2(sin(seed * TWO_PI),cos(seed * TWO_PI));
                    p = float3(v.x,0,v.y) * (_BurstCrater.x * extent);
                    float3 worldPos = TransformObjectToWorld(p);
                    worldPos.y += -0.018 + frac(seed * 17.3) * 0.022; // 节点离地 0.035 米，高度偏移不乘爆炸半径
                    o.pos = TransformWorldToHClip(worldPos);
                    o.uv.xy = (v.xy * sc.y + float2(-v.y,v.x) * sc.x) * extent; // 展开时固定裂纹，只有边界向外推进
                    float3 eye = GetWorldSpaceViewDir(worldPos);
                    o.domeUV = eye.xz * sc.y + float2(-eye.z,eye.x) * sc.x;
                    float2 delta = worldPos.xz - _FgHoleOrigin.xy, fwd = _FgHoleOrigin.zw;
                    o.holeXZ = float2(dot(delta,float2(fwd.y,-fwd.x)),dot(delta,fwd));
                    o.tint = half4(ct,extent,eye.y,1 - smoothstep(lerp(0.72,0.78,saturate(midImpact)),1.0,ct));
                    return o;
                }
                if (t >= 1.0) return o;
                o.tint = 1;
                float3 view = SafeNormalize(GetWorldSpaceViewDir(TransformObjectToWorld(float3(0,0,0))));
                float3 right = SafeNormalize(float3(view.z,0,-view.x));
                float3 up = cross(view,right);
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
                else if (id < 2.7)
                {
                    float engulf = 0;
                    if (closeFace.x > 0.5)
                    {
                        float3 eye = TransformWorldToObject(GetCameraPositionWS());
                        eye.y /= max(_BurstDome.x,0.001);
                        float ratio = DomeRadius(t) / max(length(eye),0.05);
                        engulf = smoothstep(closeFace.z,closeFace.z + 0.60,ratio) * smoothstep(0,0.10,t) * (1 - smoothstep(closeFace.w,closeFace.w + 0.33,t));
                    }
                    if (id < 2.5)
                    {
                        float spread = lerp(1,0.18,closeFace.x) + 1.42 * engulf;
                        p = (right * v.x * 2.65 + up * v.y * 1.14) * spread + float3(0,0.15,0);
                        float flash = 1 - smoothstep(0.18 * _BurstFlash.x,_BurstFlash.x,burstSeconds);
                        o.tint.a = lerp(flash,engulf * closeFace.y * (0.22 + 0.78 * flash),closeFace.x);
                    }
                    else
                    {
                        o.tint.a = engulf * closeFace.y;
                        o.pos = o.tint.a > 0.002 ? float4(v.xy,UNITY_NEAR_CLIP_VALUE,1) : float4(0,0,0,1);
                        return o;
                    }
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
                        bool closeRay = closeFace.x > 0.5 && id < 7;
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
                        //--------------------每个落点独立决定数量、喷射偏向和尺寸--------------------
                        float3 hMeteor = Random3(seed * 97.31 + 11.7);
                        float count = midImpact > 0.5 ? 9 + floor(hMeteor.z * 7) : 14 + floor(hMeteor.z * 11);
                        if (id - 43 >= count || burstData.w <= 0)
                        {
                            o.tint = 0;
                            o.pos = float4(0,0,0,1);
                            return o;
                        }
                        float3 h2 = Random3(id * 3.71 + seed * 271.3 + 5.1);
                        float3 h3 = Random3(id * 7.19 + seed * 419.7 + 19.3);
                        float3 h4 = Random3(id * 11.37 + seed * 613.1 + 31.7);
                        float scale = (0.014 + 0.145 * pow(h3.y,2.15)) * lerp(0.72,1.32,frac(hMeteor.x * 7.3 + hMeteor.z * 3.1));
                        float heavy = saturate((scale - 0.03) / 0.14);
                        float delay = h4.y * 0.14;
                        float life = min(lerp(0.42,0.88,h.y) + heavy * 0.14,1 - delay);
                        float age = saturate((t - delay) / life);
                        if (age <= 0 || age >= 1)
                        {
                            o.tint = 0;
                            o.pos = float4(0,0,0,1);
                            return o;
                        }
                        //--------------------薄片、厚块、尖碴共用六个不对称角点--------------------
                        float3 signDir = frac(floor(v.x / float3(1,2,4)) * 0.5) * 4 - 1;
                        float3 axis = v.y < 0.5 ? float3(1,0,0) : (v.y < 1.5 ? float3(0,1,0) : float3(0,0,1));
                        float3 shape = float3(h2.yz,h.z);
                        float3 aspect = h2.x < 0.36 ? lerp(float3(1.15,0.16,0.65),float3(1.95,0.36,1.25),shape) :
                            h2.x < 0.70 ? lerp(float3(0.75,0.55,0.70),float3(1.35,1.10,1.30),shape) :
                            lerp(float3(1.30,0.22,0.26),float3(2.25,0.48,0.55),shape);
                        float3 corner = axis * signDir;
                        float cornerKey = dot(axis,float3(2,4,6) - step(0,signDir)); // 同一轴端的四个面使用同一随机键
                        float3 hc = Random3(id * 17.13 + seed * 317.9 + cornerKey * 29.7);
                        float3 stone = (corner * lerp(0.52,1.48,hc.x) + (1 - axis) * (hc - 0.5) * 0.42) * aspect;
                        //--------------------三轴翻滚，面朝向随岩块同步旋转--------------------
                        float3 spinSign = step(0.5,h4) * 2 - 1;
                        float3 spinRate = lerp(float3(7,9,6),float3(1.8,2.6,1.5),heavy) * lerp(0.45,1.65,h2);
                        float3 sn, cs;
                        sincos(h3 * TWO_PI + age * spinRate * spinSign,sn,cs);
                        float3 faceDir = normalize(signDir / aspect);
                        stone.yz = stone.yz * cs.x + float2(-stone.z,stone.y) * sn.x;
                        faceDir.yz = faceDir.yz * cs.x + float2(-faceDir.z,faceDir.y) * sn.x;
                        stone.xz = stone.xz * cs.y + float2(stone.z,-stone.x) * sn.y;
                        faceDir.xz = faceDir.xz * cs.y + float2(faceDir.z,-faceDir.x) * sn.y;
                        stone.xy = stone.xy * cs.z + float2(-stone.y,stone.x) * sn.z;
                        faceDir.xy = faceDir.xy * cs.z + float2(-faceDir.y,faceDir.x) * sn.z;
                        //--------------------偏向喷射与分散抛飞--------------------
                        float biasWeight = lerp(0.18,0.72,hMeteor.y);
                        float fanYaw = hMeteor.x * TWO_PI + (h.x - 0.5) * lerp(2.6,1.05,biasWeight) + (h3.z - 0.5) * 0.9;
                        float yaw = frac(h.y * 11.7 + h.z * 3.9) < lerp(0.35,0.75,hMeteor.y) ? fanYaw : h.x * TWO_PI + (h2.z - 0.5) * 1.4;
                        float2 flyDir = float2(cos(yaw),sin(yaw));
                        float speedRand = frac(h2.z * 6.41 + h4.y * 4.17 + h.x * 2.93);
                        float arcRand = frac(h.z * 5.13 + h3.x * 7.79 + h4.x * 3.31);
                        float speed = lerp(lerp(0.65,2.35,speedRand),lerp(0.32,1.38,speedRand),heavy);
                        float arcH = lerp(lerp(0.18,1.95,pow(arcRand,1.35)),lerp(0.28,1.28,arcRand),heavy);
                        float drag = 1 - 0.28 * age * (1 - heavy * 0.55);
                        float rise = pow(age,lerp(0.78,0.98,h3.z));
                        float shrink = 1 - smoothstep(0.76,1,age);
                        p.xz = flyDir * (lerp(0.06,0.48,h4.z) + age * speed * drag);
                        p.y = (arcH * 4 * rise + 0.02) * (1 - age);
                        p += stone * scale * burstData.w * shrink;
                        //--------------------朝下断面受火光，翻滚中逐渐冷却--------------------
                        half3 rock = lerp(half3(0.026,0.024,0.028),half3(0.068,0.048,0.038),h3.x);
                        float shade = 0.74 + 0.58 * dot(faceDir,float3(0.48,0.80,0.36));
                        float heat = (1 - smoothstep(0.03,lerp(0.32,0.63,h4.x),age)) * saturate(-faceDir.y);
                        o.tint = half4(rock * shade + half3(0.78,0.124,0.012) * heat,smoothstep(0,0.055,age) * shrink);
                    }
                }
                o.pos = o.tint.a > 0.001h || id >= 3 ? TransformObjectToHClip(p) : float4(0,0,0,1);
                return o;
            }
            half4 SampleImpactShapes(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_ShapesTex,sampler_ShapesTex,uv);
            }

            void CraterVoronoi(float2 p,out float d1,out float d2,out float cellId)
            {
                float2 grid = floor(p), local = frac(p);
                d1 = d2 = 8;
                cellId = 0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2(x,y);
                        float3 h = Random3(dot(grid + offset,float2(37,113)) + 19.7);
                        float2 delta = offset + 0.16 + h.xy * 0.68 - local;
                        float distSq = dot(delta,delta);
                        cellId = distSq < d1 ? h.z : cellId;
                        d2 = min(d2,max(d1,distSq));
                        d1 = min(d1,distSq);
                    }
                }
                d1 = sqrt(d1);
                d2 = sqrt(d2);
            }
            //--------------------裂槽、熔岩边、缝心、两侧干裂范围--------------------
            float4 Fracture(float d,float depthShift,float width,float graze,float tip,float heat)
            {
                float aa = clamp(0.5 * fwidth(d),0.0025,0.16);
                float baseWidth = max(width,aa * graze * 1.85);
                float fireWidth = max(width * 0.46,aa * graze * 0.94);
                float coreWidth = max(width * 0.15,aa * graze * 0.42);
                float trench = 1 - smoothstep(baseWidth - aa,baseWidth + aa,abs(d));
                float wall = abs(d + depthShift * min(0.004,width * 0.12));
                float fire = 1 - smoothstep(fireWidth - aa,fireWidth + aa,wall);
                float core = 1 - smoothstep(coreWidth - aa,coreWidth + aa,wall);
                float coverage = saturate(max(width / aa,graze * 0.65));
                float network = 1 - smoothstep(0.035,0.23 + width * 2,abs(d));
                return float4(trench,fire * heat,core * heat * heat,network) * tip * float4(coverage,coverage,coverage,1);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 burstData = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstData);
                float burstSeconds = UNITY_ACCESS_INSTANCED_PROP(Props,_BurstSeconds);
                float midImpact = UNITY_ACCESS_INSTANCED_PROP(Props,_MidImpact);
                half w = i.tint.a;
                clip(w - 0.002h);
                float2 uv = i.uv.xy;
                float id = i.uv.z;
                half3 col = i.tint.rgb;
                //--------------------地面裂坑--------------------
                [branch] if (id < -0.5)
                {
                    float ct = i.tint.r, extent = i.tint.g, seed = burstData.y;
                    float r = length(uv), reach = _CrackParams.x;
                    clip(reach - r);
                    float front = 1 - smoothstep(0.90,1.0,r / max(extent,0.01));
                    if (_FgHoleBounds.x > 0)
                    {
                        float inside = min(_FgHoleBounds.x - abs(i.holeXZ.x),min(i.holeXZ.y - _FgHoleBounds.y,_FgHoleBounds.z - i.holeXZ.y));
                        front *= 1 - smoothstep(0,_FgHoleBounds.w,inside);
                    }
                    clip(front - 0.001);
                    float ang = atan2(uv.x,uv.y + 1e-6);
                    float2 noiseUV = uv * 0.82 + seed;
                    float warp = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,noiseUV).r - 0.5;
                    float grit = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,noiseUV * 4.7).r - 0.5;
                    float rJitter = r * (1 + warp * 0.15 + grit * 0.05);
                    float pitMask = (1 - smoothstep(0.55,1.04,rJitter)) * front;
                    float3 viewDir = SafeNormalize(float3(i.domeUV.x,i.tint.b,i.domeUV.y));
                    float graze = 1 - smoothstep(0.03,0.28,abs(viewDir.y));
                    float cool = saturate(lerp(ct * 1.15 + r * 0.45,ct * 0.92 + r * 0.34,saturate(midImpact)));
                    int arm = (int)floor(frac(ang / TWO_PI + 0.125) * 4) & 3;
                    float sa, ca;
                    sincos(_RidgeArmAngles[arm],sa,ca);
                    float2 axis = float2(sa,ca), side = float2(ca,-sa);
                    float along = dot(uv,axis), lateral = dot(uv,side);
                    float station = 1.15 + (along / max(0.01,_CrackParams.w) - 1.15) / max(0.01,_RidgeStretch);
                    float4 bends = _RidgeBends[arm];
                    float bend = lerp(bends.x,bends.y,smoothstep(1.86,2.06,station));
                    bend = lerp(bend,bends.z,smoothstep(2.56,2.74,station));
                    bend = lerp(bend,bends.w,smoothstep(3.15,3.29,station)) * _CrackParams.w;
                    float3 h = Random3(seed * 79 + arm * 13.7);
                    float zig = abs(frac(along * 3.7 + h.x) - 0.5) - 0.25;
                    float tooth = abs(frac(along * 9.1 + h.z) - 0.5) - 0.25;
                    float jag = zig * 0.102 + tooth * 0.048 + warp * 0.064 + grit * 0.021;
                    float lineDist = lateral - bend + jag * lerp(1.55,0.55,smoothstep(0.65,1.16,station));
                    float2 parallax = viewDir.xz / max(abs(viewDir.y),0.35);
                    //--------------------沿石板中心缝延伸，每臂两条折线分叉--------------------
                    float progress = r / (reach * lerp(0.89,1.0,h.y));
                    float tip = 1 - smoothstep(0.76,1,progress);
                    float root = smoothstep(0.21,0.46,r);
                    float shift = dot(parallax,side);
                    float heat = (1 - smoothstep(0.25,0.99,progress)) * (0.88 + warp * 0.28);
                    float4 cracks = Fracture(lineDist,shift,lerp(0.065,0.011,saturate(progress)),graze,tip,heat);
                    [unroll] for (int n = 0; n < 2; n++)
                    {
                        float signSide = n == 0 ? -1 : 1;
                        float start = n == 0 ? 0.46 + h.x * 0.37 : 1.04 + h.z * 0.47;
                        float span = n == 0 ? 0.86 + h.z * 1.05 : 0.78 + h.x * 0.85;
                        float u = (along - start) / span;
                        float fork = lineDist - signSide * (along - start) * (0.42 + h[n] * 0.29) + (tooth * 0.16 - zig * 0.21 + grit * 0.045) * saturate(u * 6);
                        float taper = smoothstep(-0.01,0.05,u) * (1 - smoothstep(0.63,1,u));
                        cracks = max(cracks,Fracture(fork,shift,lerp(0.035,0.007,saturate(u)),graze,taper,0.76 * (1 - smoothstep(0.08,0.88,u))));
                    }
                    clip(max(pitMask,max(cracks.x,cracks.w)) - 0.001);
                    //--------------------冷灰石板与干裂--------------------
                    float2 stoneUV = (uv + float2(0.056,-0.038) * warp + uv * grit * 0.018 / max(1,r)) * 4.5 + seed * 7.3;
                    float d1, d2, cellShade;
                    CraterVoronoi(stoneUV,d1,d2,cellShade);
                    float edgeDist = d2 - d1;
                    float aa = clamp(0.5 * fwidth(edgeDist),0.0025,0.16);
                    float dryCrack = 1 - smoothstep(0.018,0.085 + aa * 1.5,edgeDist);
                    //--------------------只点亮引导带内的石板缝--------------------
                    float channelMask = 1 - smoothstep(0.04,0.22,abs(lineDist));
                    float patchNoise = SAMPLE_TEXTURE2D(_NoiseTex,sampler_NoiseTex,uv * 1.47 + seed + 0.37).r;
                    float patchMask = smoothstep(0.32,0.72,patchNoise + (1 - r) * 0.35);
                    half3 colCool = half3(0.85,0.08,0.004), colMid = half3(2.45,0.48,0.012);
                    float glow = _BurstCrater.w * burstData.z;
                    float2 lavaUV = uv - parallax * lerp(0.035,0.009,saturate(r));
                    float2 crustUV = lavaUV * 2.7 + seed + burstSeconds * float2(0.032,-0.021);
                    float2 crustDx = ddx(crustUV), crustDy = ddy(crustUV);
                    // 外侧裂纹仍依赖 dryCrack 和 patchMask，只有坑内需要石板及熔池着色。
                    half3 darkColor = 0, emissive = 0;
                    half darkAlpha = 0;
                    [branch] if (pitMask != 0)
                    {
                        float pitWall = smoothstep(0.42,0.56,rJitter) * (1 - smoothstep(0.56,0.78,rJitter));
                        half3 slabColor = half3(0.095,0.112,0.132) * lerp(0.58,1.18,cellShade) * (1 + grit * 0.28);
                        slabColor *= lerp(1.0,0.48,pitWall) * lerp(0.62,1.0,smoothstep(0.1,0.48,rJitter));
                        //--------------------熔池浮壳--------------------
                        float poolR = rJitter / 0.24;
                        float poolMask = 1 - smoothstep(0.72,1.0,poolR);
                        float poolRim = smoothstep(0.45,0.88,poolR) * poolMask;
                        float crust = 0;
                        [branch] if (poolMask != 0)
                            crust = SAMPLE_TEXTURE2D_GRAD(_DomeFireTex,sampler_DomeFireTex,crustUV,crustDx,crustDy).r;
                        float vents = smoothstep(0.56,0.86,crust + grit * 0.14);
                        float charred = max(dryCrack,poolMask);
                        darkColor = lerp(slabColor,half3(0.012,0.011,0.014),charred);
                        darkAlpha = lerp(0.68,0.90,max(charred,pitWall)) * lerp(1.0,0.68,smoothstep(0.65,1.0,rJitter) * (1 - dryCrack)) * saturate(_BurstCrater.z * 1.35) * pitMask * w;
                        float activeSeam = channelMask * patchMask * (1 - poolMask) * (1 - smoothstep(0.45,0.88,rJitter));
                        float width = lerp(0.086,0.012,smoothstep(0.12,0.84,r)) * (1 - cool * 0.66);
                        width = max(width,graze * 0.042 * (1 - cool * 0.5));
                        float coreWidth = width * 0.34;
                        float lavaSeam = (1 - smoothstep(width - aa,width + aa,edgeDist)) * saturate(max(width / aa,graze * 0.65));
                        float lavaCore = (1 - smoothstep(coreWidth - aa,coreWidth + aa,edgeDist)) * saturate(max(coreWidth / aa,graze * 0.45));
                        float lavaHalo = (1 - smoothstep(width,width + 0.105,edgeDist)) * (1 - lavaSeam);
                        //--------------------橘红熔岩冷却--------------------
                        half3 colHot = half3(4.10,1.65,0.06), colHalo = half3(0.85,0.16,0.012);
                        half3 molten = lerp(colMid,colCool,smoothstep(0.06,0.85,cool));
                        half3 hot = lerp(molten,colHot * (1 - cool * 0.75),1 - smoothstep(0.04,0.52,cool));
                        half3 seam = molten * lavaSeam + (hot - molten) * lavaCore * activeSeam * 0.64;
                        half3 pool = lerp(colCool * (0.12 + crust * 0.18),molten * 0.78,vents) * poolMask;
                        pool = lerp(pool,lerp(molten,hot,0.38 * vents),saturate(poolRim * 1.35));
                        float fade = 1 - smoothstep(lerp(0.78,0.86,saturate(midImpact)),1.0,cool);
                        emissive = (pool + activeSeam * (seam + colHalo * lavaHalo * 0.22)) * 0.78;
                        emissive *= glow * pitMask * fade * w;
                    }
                    float mask = root * front * w * (1 - smoothstep(0.92,1,r / reach));
                    float web = dryCrack * cracks.w * (0.53 + grit * 0.33);
                    half trench = max(cracks.x * 0.96,web) * saturate(_BurstCrater.z * 1.35) * mask;
                    float cooling = smoothstep(0.14,0.96,ct);
                    half3 ember = lerp(half3(2.75,0.45,0.015),colCool,cooling);
                    half3 fire = ember * (cracks.y + web * patchMask * 0.13) + half3(1.85,1.18,0.065) * cracks.z * (1 - cooling);
                    emissive += fire * (1 - cooling * 0.93) * glow * _CrackParams.y * mask;
                    darkColor = lerp(darkColor * darkAlpha,half3(0.012,0.011,0.015),trench);
                    darkAlpha += trench * (1 - darkAlpha);
                    return half4(darkColor + emissive,darkAlpha);
                }
                if (id < 0.5)
                {
                    float r = length(uv);
                    float2 ringUV = uv * 0.5 + 0.5;
                    half cell = SAMPLE_TEXTURE2D(_DomeFireTex,sampler_DomeFireTex,ringUV * 1.6 - burstData.x * 0.28).r;
                    ringUV += uv * ((cell - 0.5) * 0.025 * _BurstRing.w);
                    half ringMask = SampleImpactShapes(ringUV).r;
                    half erosion = smoothstep(0.28,0.69,burstData.x);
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
                    float t = burstData.x;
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
                        return half4(col * w * burstData.z * _BurstDome.w,0);
                    }
                    half core = smoothstep(0.14,0.95,uv.x);
                    half mask = saturate(core + skirt);
                    half cool = saturate(smoothstep(_WaveControls.z,_WaveControls.w,t) * 1.15 + (1 - uv.x) * 0.22 + height * 0.06 - skirt * 0.30);
                    half hotCore = saturate(skirt * core);
                    half3 yellow = lerp(_WaveStart.rgb,_WaveCore.rgb,hotCore * hotCore);
                    col = lerp(yellow,_WaveMiddle.rgb,smoothstep(0,0.5,cool));
                    col = lerp(col,_WaveEnd.rgb,smoothstep(0.5,1,cool));
                    half spots = (1 - smoothstep(0.25,0.55,cloud)) * smoothstep(0.12,0.36,t);
                    col = lerp(col,_WaveSpot.rgb,spots * 0.65);
                    col += lerp(_WaveRimStart.rgb,_WaveRimEnd.rgb,cool) * (rim * rim + skirt + 0.42 * strands) * _WaveControls.y;
                    half opacity = saturate(lerp(0.68,0.96,mask) * _BurstDome.y * w) * saturate(burstData.z);
                    return half4(col * (0.42 + mask * 0.58) * w * burstData.z * _WaveControls.x,opacity);
                }
                else if (id < 2.5)
                {
                    float r2 = dot(uv,uv);
                    float glow = exp2(-6 * (3.8 * uv.x * uv.x + uv.y * uv.y));
                    half flare = SampleImpactShapes(uv * 0.5 + 0.5).a;
                    #if !defined(UNITY_COLORSPACE_GAMMA)
                        flare = SRGBToLinear(flare); // 原横向爆闪按 sRGB 导入，A 通道不会自动解码
                    #endif
                    col = (half3(13,9.8,1.4) * glow * glow + half3(6.8,3.6,0.02) * glow) * _BurstFlash.y + half3(9,6.4,0.12) * flare * _BurstFlash.z;
                    w *= 1 - smoothstep(0.65,1,r2);
                }
                else if (id < 2.7)
                {
                    float2 delta = uv - float2(0,-0.55 * _ProjectionParams.x);
                    half glow = exp2(-1.8 * dot(delta,delta));
                    half coverage = saturate(w * _BurstFlash.y * (0.56 + 0.36 * glow));
                    col = lerp(half3(6.8,3.6,0.02),half3(13,9.8,1.4),glow * glow * 0.28);
                    return half4(col * coverage * burstData.z,coverage * saturate(burstData.z));
                }
                else if (id < 2.95)
                {
                    float2 glowUV = float2(uv.x * 0.5 + 0.5,uv.y * 0.84 + 0.16);
                    half g = SampleImpactShapes(glowUV).g;
                    w *= g * smoothstep(0,0.08,uv.y);
                    col = lerp(half3(1.45,1.05,4.8),half3(4.8,4.2,8.6),smoothstep(0.22,0.85,g));
                }
                else if (id < 43)
                {
                    half s = SampleImpactShapes(uv * 0.5 + 0.5).b;
                    col = lerp(half3(6.2,1.15,0.01),half3(11,8.6,0.85),smoothstep(0.28,0.82,s));
                    w *= _BurstFlash.w * s;
                }
                else return half4(col * w,w);
                return half4(col * w * burstData.z,0);
            }
            ENDHLSL
        }
    }
}
