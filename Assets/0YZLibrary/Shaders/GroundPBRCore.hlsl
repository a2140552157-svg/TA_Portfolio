        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
        TEXTURE2D(_PackedMap); SAMPLER(sampler_PackedMap);
        TEXTURE2D(_BRDFLUT); SAMPLER(sampler_BRDFLUT);
        float4 _Stage3GroundAtmo, _Stage3GroundWarmTint, _Stage3HorizonFogColor;
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _NormalScale, _AO, _Roughness, _Metallic;
            float _Parallax;
            #if defined(FRACTURED_GROUND)
                float4 _ShockWaves[16], _GroundControls;
                float _ShockWaveCount, _FractureTime, _FractureDuration, _WaveSpeed;
                float _SlabLimitScale;
                float4 _SlabView;  // 稳定机位的局部坐标、升完后的秒数
                float4 _SlabStyle; // 微飘、朝镜倾角、余烬、尺寸差异
                float4 _SlabFlat;  // 大平石比例、展宽、厚度
                float4 _Stage3FloatParams; // 进度、高度、区域差异、小块加成
                float4 _Stage3FloatExtra;  // 错峰、幂次、弧度、保护距离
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
                float4 edge : TEXCOORD3; // 边界、深度、半径、厚度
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
        //--------------------第三镜整块浮空--------------------
        float3 RotateSlab(float3 p, float3 axis, float sn, float cs)
        {
            return p * cs + cross(axis, p) * sn + axis * (dot(axis, p) * (1 - cs));
        }

        void FloatSlab(inout Attributes v, float centerY, float cameraDistance, inout float2 state)
        {
            float4 cfg = _Stage3FloatParams, extra = _Stage3FloatExtra;
            float small = 1 - smoothstep(0.7, 3.8, v.edge.z);
            float3 seed = frac(float3(v.center.xy, v.shape.x) * float3(0.1031, 0.11369, 0.13787));
            seed += dot(seed, seed.yzx + 19.19);
            float3 rnd = frac((seed.xxy + seed.yzz) * seed.zyx);
            float region = 0.5 + 0.25 * (sin(dot(v.center, float2(0.27, 0.17))) + cos(dot(v.center, float2(-0.12, 0.41))));
            float mask = smoothstep(0.18, 0.85, lerp(region, rnd.x, 0.36));
            float delay = extra.x * (0.55 * rnd.y + 0.3 * (1 - small) + 0.15 * (1 - mask));
            float u = saturate((cfg.x - delay) / max(0.001, 1 - delay));
            float3 variation = frac((seed.yzx + seed.zxy) * float3(13.31, 37.17, 51.71));
            bool flat = variation.x < _SlabFlat.x;
            float width = _SlabFlat.y;
            float aspect = lerp(0.88, 1.12, variation.y);
            float uniformScale = lerp(1, 0.45 + variation.z, _SlabStyle.w);
            float3 targetScale = flat ? float3(width * aspect, _SlabFlat.z, width / aspect) : uniformScale.xxx;
            float guard = smoothstep(extra.w, extra.w + 4, cameraDistance - v.edge.z * max(1, max(targetScale.x, targetScale.z)));
            float amount = guard * v.shape.y * lerp(1, mask, cfg.z);
            float rise = pow(u, extra.y);
            float brake = saturate((rise - 0.8) * 5);
            rise += 0.2 * brake * brake * (1 - brake); // 末段减速，到位时速度归零。
            float motion = rise * amount;
            if (motion <= 0) return;
            float lift = cfg.y * motion * lerp(0.42, 1 + cfg.w, small) * (flat ? 0.78 : 1);
            state.y *= lerp(1, _SlabStyle.z, smoothstep(0.12, 1.15, lift));

            float hoverTime = _SlabView.w;
            float hover = _SlabStyle.x * smoothstep(0, 0.32, hoverTime) * motion;
            lift += min(hover, lift * 0.25) * sin(hoverTime * (1.2 + rnd.y) + rnd.z * TWO_PI);
            float3 pivot = float3(v.center.x, centerY - v.edge.w * 0.45, v.center.y);
            float3 scale = lerp(1, targetScale, motion);
            float3 pos = (v.positionOS.xyz - pivot) * scale;
            float3 normal = normalize(v.normalOS / scale);
            float3 tangent = normalize(v.tangentOS.xyz * scale);

            float2 toCamera = _SlabView.xz - v.center;
            float3 faceAxis = float3(toCamera.y, 0, -toCamera.x) * rsqrt(max(dot(toCamera, toCamera), 1e-6));
            float sn, cs;
            sincos(_SlabStyle.y * (0.55 + 0.45 * rnd.x) * motion, sn, cs);
            pos = RotateSlab(pos, faceAxis, sn, cs);
            normal = RotateSlab(normal, faceAxis, sn, cs);
            tangent = RotateSlab(tangent, faceAxis, sn, cs);

            float3 axis = normalize(float3(rnd.x - 0.5, rnd.y - 0.5, (rnd.z < 0.5 ? -1 : 1) * (0.15 + abs(rnd.z - 0.5))));
            float spin = extra.z * lerp(0.45, 1, small) * (0.65 + 0.35 * rnd.z) * (flat ? 0.7 : 1);
            sincos(spin * (motion + hover * hoverTime), sn, cs);
            v.positionOS.xyz = pivot + RotateSlab(pos, axis, sn, cs) + float3(0, lift, 0);
            v.normalOS = RotateSlab(normal, axis, sn, cs);
            v.tangentOS.xyz = RotateSlab(tangent, axis, sn, cs);
        }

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
            bool floating = _Stage3FloatParams.y > 0 && _Stage3FloatParams.x > 0;
            if (opening <= 0.0001 && !floating) return;
            state = float2(opening,heat);
            float3 centerWS = TransformObjectToWorld(float3(v.center.x,0,v.center.y));
            float cameraDistance = floating ? distance(_SlabView.xyz, float3(v.center.x, 0, v.center.y)) : distance(GetCameraPositionWS(), centerWS);
            float guard = smoothstep(3, 9, cameraDistance);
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
            float centerY = guard * (opening * offset + v.shape.y * 0.025 * clamp(shake, -1, 1));
            v.positionOS.y += dot(slope, rel) + centerY;
            v.normalOS.xz = v.normalOS.xz / max(0.001, 1 - shrink) - slope * v.normalOS.y;
            v.normalOS = normalize(v.normalOS);
            v.tangentOS.y += dot(slope,v.tangentOS.xz);
            v.tangentOS.xyz = normalize(v.tangentOS.xyz);
            [branch] if (floating) FloatSlab(v, centerY, cameraDistance, state);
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
            Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1,1,1,1));
            float3 direct = GroundLight(s, sun);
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
            if (_Stage3GroundAtmo.w > 0.0)
            {
                float sunRim = saturate(s.N.y) * (1.0 - s.NoV);
                #if defined(FRACTURED_GROUND)
                    float edgeLight = i.slab.z * rim * saturate(dot(s.N, sun.direction)) * sun.shadowAttenuation;
                    sunRim *= lerp(1, edgeLight, smoothstep(0, 0.25, _Stage3FloatParams.x) * saturate(_Stage3FloatParams.y));
                #endif
                color *= lerp(1.0, _Stage3GroundWarmTint.rgb * 0.88, _Stage3GroundAtmo.x);
                color += _Stage3GroundWarmTint.rgb * (sunRim * sunRim * _Stage3GroundAtmo.y);
                float d = distance(i.positionWS.xz, GetCameraPositionWS().xz);
                color = lerp(color, _Stage3HorizonFogColor.rgb, smoothstep(_Stage3GroundAtmo.z, _Stage3GroundAtmo.z + _Stage3GroundAtmo.w, d));
            }
            return half4(MixFog(color,i.fog),1);
        }
