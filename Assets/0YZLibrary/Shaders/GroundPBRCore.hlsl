        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_PackedMap); SAMPLER(sampler_PackedMap);
        TEXTURE2D(_BRDFLUT); SAMPLER(sampler_BRDFLUT);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _NormalScale, _AO, _Roughness, _Metallic;
            float _Parallax;
            #if defined(FRACTURED_GROUND)
                float4 _ShockWaves[16], _GroundControls;
                float _ShockWaveCount, _FractureTime, _FractureDuration, _WaveSpeed;
                float _SlabLimitScale;
            #endif
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            #if defined(FRACTURED_GROUND)
                float2 center : TEXCOORD1;
                float4 shape : TEXCOORD2;
                float3 edge : TEXCOORD3;
            #endif
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float2 uv : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            half4 tangentWS : TEXCOORD3;
            half fog : TEXCOORD4;
            #if defined(FRACTURED_GROUND)
                float4 slab : TEXCOORD5;
                float2 edge : TEXCOORD6;
            #endif
        };
        #if defined(FRACTURED_GROUND)
        //--------------------按当前时间求波前，不积累帧状态--------------------
        void EvalSlabVertex(inout Attributes v,out float2 state)
        {
            state = 0;
            if (v.shape.y <= 0) return;
            float crack = 0, heat = 0, shake = 0;
            float2 direction = 0;
            [loop] for (int k = 0; k < (int)_ShockWaveCount; k++)
            {
                float4 wave = _ShockWaves[k];
                float2 delta = v.center - wave.xy;
                float dist = length(delta);
                float age = _FractureTime - wave.z - dist / _WaveSpeed;
                if (age <= 0 || age >= _FractureDuration) continue;
                float close = 1 - smoothstep(max(0,_FractureDuration - 0.35),_FractureDuration,age);
                float strength = wave.w * close * smoothstep(0,0.14,age) / (1 + dist * 0.007);
                float pulse = strength * exp(-age / 1.7);
                crack = max(crack,strength);
                heat = max(heat,pulse);
                direction += delta * (pulse / max(dist,0.01));
                shake += sin(age * 95 + v.shape.x * TWO_PI) * exp(-age * 8) * strength;
            }
            float opening = saturate(crack) * v.shape.y;
            if (opening <= 0.0001) return;
            state = float2(opening,heat);
            float3 centerWS = TransformObjectToWorld(float3(v.center.x,0,v.center.y));
            float guard = smoothstep(3,9,distance(GetCameraPositionWS(),centerWS));
            float shrink = opening * lerp(0.035,0.115,v.shape.w) * _GroundControls.x;
            float2 rel = (v.positionOS.xz - v.center) * (1 - shrink);
            float angle = radians(lerp(2,9.5,frac(v.shape.x * 9.13 + v.shape.w * 0.5))) * _GroundControls.w;
            float2 drift = float2(cos(v.shape.x * TWO_PI),sin(v.shape.x * TWO_PI));
            float2 axis = direction + drift * (0.15 + crack * 0.42);
            axis *= rsqrt(max(dot(axis,axis),0.0001));
            // 保持 XZ 在原凸多边形内部，沿倾斜平面求高，侧壁垂直挤出
            float2 slope = axis * min(tan(angle),0.52 * max(1.0, _SlabLimitScale) / max(0.1,v.edge.z)) * opening * guard;
            float offset = lerp(-0.18,0.14,frac(v.shape.x * 5.37)) * _GroundControls.z;
            v.positionOS.xz = v.center + rel;
            v.positionOS.y += dot(slope,rel) + guard * (opening * offset + v.shape.y * 0.025 * clamp(shake,-1,1));
            if (v.shape.z > 0.5) v.normalOS = normalize(float3(-slope.x,1,-slope.y));
            v.tangentOS.y += dot(slope,v.tangentOS.xz);
            v.tangentOS.xyz = normalize(v.tangentOS.xyz);
        }
        #endif
        Varyings Vert(Attributes v)
        {
            Varyings o;
            #if defined(FRACTURED_GROUND)
                float2 state;
                EvalSlabVertex(v,state);
                o.slab = float4(state,v.shape.zw);
                o.edge = v.edge.xy;
            #endif
            VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
            VertexNormalInputs basis = GetVertexNormalInputs(v.normalOS,v.tangentOS);
            o.positionCS = pos.positionCS;
            o.positionWS = pos.positionWS;
            o.normalWS = basis.normalWS;
            o.tangentWS = half4(basis.tangentWS,v.tangentOS.w * GetOddNegativeScale());
            o.uv = TRANSFORM_TEX(v.uv,_BaseMap);
            o.fog = ComputeFogFactor(pos.positionCS.z);
            return o;
        }
        //--------------------地表视差与法线，深度法线通道共用--------------------
        float3 GroundNormal(Varyings i,float3 V,out float2 uv)
        {
            float3 N = normalize(i.normalWS), T = normalize(i.tangentWS.xyz);
            float3 B = cross(N,T) * i.tangentWS.w;
            float3x3 tbn = float3x3(T,B,N);
            float3 viewTS = mul(tbn,V);
            float height = SAMPLE_TEXTURE2D(_PackedMap,sampler_PackedMap,i.uv).a - 0.5;
            uv = i.uv + viewTS.xy * (height * _Parallax / (max(viewTS.z,0) + 0.42)); // 掠射时限制偏移，保持碰撞面不变
            half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap,sampler_NormalMap,uv),_NormalScale);
            return SafeNormalize(mul(normalTS,tbn));
        }
        float GroundPow5(float x) { float x2 = x * x; return x2 * x2 * x; }
        struct GroundSurface
        {
            float3 N, V, F0, diffuse;
            float NoV, roughness, a2, viewScatter;
        };
        float3 GroundLight(GroundSurface s,Light light)
        {
            float3 L = light.direction;
            float NoL = saturate(dot(s.N,L));
            float3 H = SafeNormalize(L + s.V);
            float NoH = saturate(dot(s.N,H)), LoH = saturate(dot(L,H));
            //--------------------Burley 漫反射--------------------
            float fd90 = 0.5 + 2 * s.roughness * LoH * LoH;
            float burley = (1 + (fd90 - 1) * GroundPow5(1 - NoL)) * (1 + (fd90 - 1) * s.viewScatter);
            //--------------------GGX 分布与高度相关 Smith 可见性--------------------
            float d = NoH * NoH * (s.a2 - 1) + 1;
            float D = s.a2 / max(d * d,1e-10);
            float lambdaV = NoL * sqrt(s.NoV * s.NoV * (1 - s.a2) + s.a2);
            float lambdaL = s.NoV * sqrt(NoL * NoL * (1 - s.a2) + s.a2);
            float visibility = 0.5 / max(lambdaV + lambdaL,1e-5); // G / (4 NoL NoV)
            float3 F = s.F0 + (1 - s.F0) * GroundPow5(1 - LoH);
            float3 diffuse = s.diffuse * (1 - F) * burley;
            float3 specular = D * visibility * F;
            // 与工程 Rock_PBR 的 Unity 灯光强度约定一致，两项的 1/π 与入射光的 π 抵消
            return (diffuse + specular) * light.color * (NoL * light.distanceAttenuation * light.shadowAttenuation);
        }
        half4 Frag(Varyings i) : SV_Target
        {
            GroundSurface s;
            float2 uv;
            s.V = GetWorldSpaceNormalizeViewDir(i.positionWS);
            s.N = GroundNormal(i,s.V,uv);
            float3 baseColor = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,uv).rgb * _BaseColor.rgb;
            float3 arm = SAMPLE_TEXTURE2D(_PackedMap,sampler_PackedMap,uv).rgb;
            float metal = saturate(arm.b * _Metallic);
            s.roughness = clamp(arm.g * _Roughness,0.09,1);
            #if defined(FRACTURED_GROUND)
                float wall = 1 - i.slab.z, rim = smoothstep(0.76,1,i.edge.x);
                float charred = i.slab.x * rim;
                baseColor *= lerp(1 - 0.45 * charred,0.44,wall);
                s.roughness = saturate(s.roughness + 0.14 * max(charred,wall));
            #endif
            float alpha = s.roughness * s.roughness;
            s.a2 = alpha * alpha;
            s.F0 = lerp(0.04,baseColor,metal);
            s.diffuse = baseColor * (1 - metal);
            s.NoV = max(0.001,saturate(dot(s.N,s.V)));
            s.viewScatter = GroundPow5(1 - s.NoV);
            float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
            AmbientOcclusionFactor ao = CreateAmbientOcclusionFactor(screenUV,lerp(1,arm.r,_AO));
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 shadowCoord = float4(screenUV,0,1);
            #else
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
            #endif
            float3 direct = GroundLight(s,GetMainLight(shadowCoord,i.positionWS,half4(1,1,1,1)));
            #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    direct += GroundLight(s,GetAdditionalLight(lightIndex,i.positionWS,half4(1,1,1,1)));
                LIGHT_LOOP_END
            #endif
            //--------------------球谐漫反射与分离求和环境镜面反射--------------------
            float3 envF = s.F0 + (max(1 - s.roughness,s.F0) - s.F0) * s.viewScatter;
            float3 indirectDiffuse = SampleSH(s.N) * s.diffuse * (1 - envF);
            float3 R = reflect(-s.V,s.N);
            float3 prefiltered = GlossyEnvironmentReflection(R,i.positionWS,s.roughness,1,screenUV);
            float2 brdf = SAMPLE_TEXTURE2D(_BRDFLUT,sampler_BRDFLUT,float2(s.NoV,s.roughness)).rg;
            float3 indirectSpecular = prefiltered * (envF * brdf.x + brdf.y);
            float3 color = direct * ao.directAmbientOcclusion + (indirectDiffuse + indirectSpecular) * ao.indirectAmbientOcclusion;
            #if defined(FRACTURED_GROUND)
                float depthGlow = pow(saturate(i.edge.y * 1.45),1.6);
                float fire = i.slab.x * i.slab.y * (0.45 + 0.85 * i.slab.w) * _GroundControls.y;
                float3 ember = lerp(float3(1.35,0.095,0.008),float3(6.1,1.58,0.075),i.slab.y);
                color += ember * fire * lerp(0.046 * rim,0.095 + depthGlow,wall);
            #endif
            return half4(MixFog(color,i.fog),1);
        }
