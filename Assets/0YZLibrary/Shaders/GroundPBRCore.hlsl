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
                float _SlabLimitScale, _Stage4ResetCore;
                float4 _Stage4Timing, _Stage4CrackCurve, _Stage4FloatDelay, _Stage4FloatSide;
                float4 _Stage4DepthProfile, _Stage4FloatDepth;
                float4 _Stage4Shatter, _Stage4ShatterExtra;
                float4 _Stage4ShatterInteract; // x=同母块逐块错峰, y=撬动掰开角(rad), z=拱起与错落起伏, w=半空二次崩解占比
                float4 _Stage4RockLook;        // x=石块明度, y=断崖侧壁暗度, z=碎石自发光倍率, w=轻重惯性差异
                float4 _Stage4HoleBounds, _Stage4GroundParams, _Stage4CameraGuard;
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
                float4 parent : TEXCOORD4; // 母块质心、随机值、半径（0 表示独立岩板）
                float4 parentBase : TEXCOORD5; // 母块对应底面 XZ、厚度、开裂偏差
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

        void FloatSlab(inout Attributes v, float centerY, float cameraDistance, float3 activeCam, float floatProg, bool useStage4Only, float radial, float depthT, inout float2 state)
        {
            float4 cfg = _Stage3FloatParams, extra = _Stage3FloatExtra;
            float pull = _Stage4GroundParams.x;
            float floatBlend = pull * smoothstep(0.0, 0.35, _Stage4Timing.y);
            if (useStage4Only)
            {
                extra.x = _Stage4FloatDelay.x;
                extra.y = _Stage4CrackCurve.w;
            }
            float smallMax = lerp(3.8, 5.6, floatBlend);
            float small = 1 - smoothstep(0.7, smallMax, v.edge.z);
            float3 seed = frac(float3(v.center.xy, v.shape.x) * float3(0.1031, 0.11369, 0.13787));
            seed += dot(seed, seed.yzx + 19.19);
            float3 rnd = frac((seed.xxy + seed.yzz) * seed.zyx);
            float region = 0.5 + 0.25 * (sin(dot(v.center, float2(0.27, 0.17))) + cos(dot(v.center, float2(-0.12, 0.41))));
            float mask = smoothstep(0.18, 0.85, lerp(region, rnd.x, 0.36));
            bool hasSideCfg = pull > 0 && _Stage4FloatSide.y > 0.0001;
            float sideFactor = 0.0;
            if (hasSideCfg)
            {
                float dz = max(8.0, v.center.y - activeCam.z);
                float viewX = abs(v.center.x - activeCam.x) / dz;
                float corridorW = _Stage4FloatSide.y;
                sideFactor = smoothstep(corridorW * 0.42, corridorW * 1.50, viewX);
            }
            float sideDelayAmt = hasSideCfg ? (_Stage4FloatSide.x * pull) : 0.0;
            float smallPenalty = 0.3 * (1 - small) * (1 - 0.8 * sideFactor * saturate(sideDelayAmt * 2.5));
            float delay = extra.x * (0.55 * rnd.y + smallPenalty + 0.15 * (1 - mask));
            float massFactor = useStage4Only ? saturate(v.edge.z * 0.13 + v.edge.w * 0.18 - 0.25) : 0.0;
            float massInertia = useStage4Only ? _Stage4RockLook.w : 0.0;
            if (useStage4Only)
            {
                float depthDelayAmt = _Stage4DepthProfile.y > 0.001 ? _Stage4FloatDepth.z : 0.0;
                float depthDelay = depthDelayAmt >= 0 ? depthT * depthDelayAmt : (1 - depthT) * (-depthDelayAmt);
                if (sideDelayAmt > 0.001)
                    delay = delay * lerp(0.45, 0.22, sideFactor) + (1 - sideFactor) * sideDelayAmt;
                else
                    delay = delay * 0.8 + radial * 0.22 * extra.x;
                delay = min(0.88, delay + depthDelay);
                delay = min(0.90, delay + massFactor * massInertia * 0.12);
            }
            float u = saturate((floatProg - delay) / max(0.001, 1 - delay));
            float3 variation = frac((seed.yzx + seed.zxy) * float3(13.31, 37.17, 51.71));
            bool flat = variation.x < _SlabFlat.x;
            float width = _SlabFlat.y;
            float aspect = lerp(0.88, 1.12, variation.y);
            float uniformScale = lerp(1, 0.45 + variation.z, _SlabStyle.w);
            float3 targetScale = flat ? float3(width * aspect, _SlabFlat.z, width / aspect) : uniformScale.xxx;
            if (_Stage4GroundParams.x > 0)
            {
                targetScale *= lerp(1, _Stage4GroundParams.w, floatBlend);
                if (_Stage4DepthProfile.y > 0.001) cfg.y *= lerp(_Stage4FloatDepth.x, _Stage4FloatDepth.y, depthT);
                cfg.y *= lerp(1, _Stage4GroundParams.z, floatBlend);
                extra.w = lerp(extra.w, _Stage4CameraGuard.w, _Stage4GroundParams.x);
            }
            float smallEff = small;
            if (hasSideCfg)
            {
                float heightShape = lerp(_Stage4FloatSide.z, _Stage4FloatSide.w, sideFactor);
                cfg.y *= lerp(1.0, heightShape, pull);
                float sideLiftFloor = sideFactor * pull * saturate((_Stage4FloatSide.w - 0.8) * 0.65) * 0.55;
                smallEff = max(small, sideLiftFloor);
            }
            float guard = smoothstep(extra.w, extra.w + 4, cameraDistance - v.edge.z * max(1, max(targetScale.x, targetScale.z)));
            float amount = guard * v.shape.y * lerp(1, mask, cfg.z);
            float rise = pow(u, extra.y);
            float brake = saturate((rise - 0.8) * 5);
            rise += 0.2 * brake * brake * (1 - brake); // 末段减速，到位时速度归零。
            float motion = rise * amount;
            if (motion <= 0) return;
            float lift = cfg.y * motion * lerp(0.42, 1 + cfg.w, smallEff) * (flat ? 0.78 : 1);
            if (useStage4Only) lift *= lerp(1.0, lerp(1.22, 0.66, massFactor), massInertia);
            state.y *= lerp(1, _SlabStyle.z, smoothstep(0.12, 1.15, lift));

            float hoverTime = useStage4Only ? _Stage4Timing.w : _SlabView.w;
            float hover = _SlabStyle.x * smoothstep(0, 0.32, hoverTime) * motion;
            lift += min(hover, lift * 0.25) * sin(hoverTime * (1.2 + rnd.y) + rnd.z * TWO_PI);
            float3 pivot = float3(v.center.x, centerY - v.edge.w * 0.45, v.center.y);
            float3 scale = lerp(1, targetScale, motion);
            float3 pos = (v.positionOS.xyz - pivot) * scale;
            float3 normal = normalize(v.normalOS / scale);
            float3 tangent = normalize(v.tangentOS.xyz * scale);

            float2 toCamera = activeCam.xz - v.center;
            float3 faceAxis = float3(toCamera.y, 0, -toCamera.x) * rsqrt(max(dot(toCamera, toCamera), 1e-6));
            float sn, cs;
            sincos(_SlabStyle.y * (0.55 + 0.45 * rnd.x) * motion, sn, cs);
            pos = RotateSlab(pos, faceAxis, sn, cs);
            normal = RotateSlab(normal, faceAxis, sn, cs);
            tangent = RotateSlab(tangent, faceAxis, sn, cs);

            float3 axis = normalize(float3(rnd.x - 0.5, rnd.y - 0.5, (rnd.z < 0.5 ? -1 : 1) * (0.15 + abs(rnd.z - 0.5))));
            float spin = extra.z * lerp(0.45, 1, smallEff) * (0.65 + 0.35 * rnd.z) * (flat ? 0.7 : 1);
            if (useStage4Only) spin *= lerp(1.0, lerp(1.24, 0.52, massFactor), massInertia);
            sincos(spin * (motion + hover * hoverTime), sn, cs);
            v.positionOS.xyz = pivot + RotateSlab(pos, axis, sn, cs) + float3(0, lift, 0);
            v.normalOS = RotateSlab(normal, axis, sn, cs);
            v.tangentOS.xyz = RotateSlab(tangent, axis, sn, cs);
        }

        //--------------------按当前时间求波前，不积累帧状态--------------------
        void EvalSlabVertex(inout Attributes v,out float2 state)
        {
            state = 0;
            float pull = _Stage4GroundParams.x;
            bool hasParent = pull > 0 && _Stage4Shatter.w > 0.5 && v.parent.w > 0.001;
            Attributes child = v;
            float parentShatter = 0, childShatter = 0, stressGlow = 0;
            float2 deltaChild = 0;
            float deltaLen = 0;
            [branch] if (hasParent)
            {
                float2 pCenter = v.parent.xy;
                float pRand = v.parent.z;
                float pDz = max(8.0, pCenter.y - _Stage4CameraGuard.z);
                float pViewX = abs(pCenter.x - _Stage4CameraGuard.x) / pDz;
                float pSide = _Stage4FloatSide.y > 0.0001 ? smoothstep(_Stage4FloatSide.y * 0.42, _Stage4FloatSide.y * 1.50, pViewX) : 0.5;
                float waveCoord = saturate(pDz / max(30.0, _Stage4DepthProfile.y));
                float organic = 0.5 + 0.5 * sin(pCenter.x * 0.075 + pCenter.y * 0.055 + pRand * TWO_PI);
                // 一部分大块故意延迟崩解，先整块离地倾斜抬升，再在半空轰然二次裂开
                float midAirLag = frac(pRand * 23.17) < _Stage4ShatterInteract.w ? 0.28 : 0.0;
                float pDelay = min(0.84, _Stage4Shatter.z * (0.38 * (1.0 - pSide) + 0.30 * waveCoord + 0.32 * organic) + midAirLag);
                float pRaw = saturate((_Stage4Shatter.x - pDelay) / max(0.06, 1.0 - pDelay));
                parentShatter = pow(pRaw, _Stage4Shatter.y);
                deltaChild = child.center - pCenter;
                deltaLen = length(deltaChild);
                float distNorm = saturate(deltaLen / max(v.parent.w, 0.5));
                float sizeNorm = saturate(child.edge.z / max(v.parent.w, 0.5));
                // 外缘/较小楔块先崩脱，内侧厚重主块慢半拍被扯松
                float cOrder = saturate(0.45 * (1.0 - distNorm) + 0.35 * sizeNorm + 0.20 * frac(child.shape.x * 17.31));
                stressGlow = smoothstep(0.0, 0.22, parentShatter);
                float cStart = 0.10 + _Stage4ShatterInteract.x * cOrder * 0.68;
                float cRaw = saturate((parentShatter - cStart) / max(0.14, 1.0 - cStart));
                childShatter = cRaw * cRaw * (3.0 - 2.0 * cRaw); // 平滑 S 曲线，带挣脱粘连感
                v.center = pCenter;
                v.shape.x = pRand;
                v.shape.w = v.parentBase.w;
                v.edge.zw = float2(v.parent.w, v.parentBase.z);
                if (v.edge.y > 0.5)
                {
                    float3 basePos = float3(v.parentBase.x, -v.parentBase.z, v.parentBase.y);
                    v.positionOS.xyz = lerp(basePos, v.positionOS.xyz, childShatter);
                }
                if (v.edge.x < 0)
                {
                    // 母块一旦开始松动就恢复全部内壁，保证晚剥离的重块侧面封闭。
                    if (parentShatter <= 0.001 && v.shape.z < 0.5)
                    {
                        v.positionOS.xyz = float3(pCenter.x, 0, pCenter.y);
                        return;
                    }
                    v.edge.x = -v.edge.x * stressGlow;
                }
            }
            if (pull > 0)
            {
                if (v.shape.y < 0) return;
                float3 hole = _Stage4HoleBounds.xyz;
                float margin = min(hole.x - abs(v.center.x), min(v.center.y - hole.y, hole.z - v.center.y));
                v.shape.y = smoothstep(0.6, 8.0, margin);
            }
            if (v.shape.y <= 0) return;
            float crack = 0, heat = 0, shake = 0;
            float2 direction = 0;
            if (pull <= 0)
            {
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
            }
            float radial = 0, depthT = 0;
            float floatProg = _Stage3FloatParams.x;
            if (pull > 0)
            {
                float camAhead = max(0.0, v.center.y - _Stage4CameraGuard.z);
                float dStart = _Stage4DepthProfile.x;
                float dEnd = max(dStart + 10.0, _Stage4DepthProfile.y);
                depthT = smoothstep(dStart, dEnd, camAhead);
                radial = saturate(camAhead / max(20.0, dEnd));
                float spatial = 0.72 + 0.28 * sin(dot(v.center, float2(0.11, 0.09)) + v.shape.x * TWO_PI);
                float spreadDelay = _Stage4CrackCurve.z * saturate(radial * 0.78 + frac(v.shape.x * 7.13) * 0.22);
                float localCrackT = saturate((_Stage4Timing.x - spreadDelay) / max(0.05, 1.0 - spreadDelay));
                localCrackT = pow(localCrackT, _Stage4CrackCurve.y);
                float crackDepthMul = _Stage4DepthProfile.y > 0.001 ? lerp(_Stage4DepthProfile.z, _Stage4DepthProfile.w, depthT) : 1.0;
                float baseCrack = lerp(_Stage4CrackCurve.x, _Stage4GroundParams.y, localCrackT) * spatial * crackDepthMul;
                crack = baseCrack;
                heat = baseCrack * lerp(0.58, 0.85, localCrackT);
                if (localCrackT > 0.001)
                    shake = sin(localCrackT * 42.0 + v.shape.x * TWO_PI) * exp(-localCrackT * 4.0) * smoothstep(0.0, 0.10, localCrackT) * baseCrack;
                floatProg = _Stage4Timing.y;
            }
            float opening = saturate(crack) * v.shape.y;
            bool floating = _Stage3FloatParams.y > 0 && floatProg > 0;
            if (opening <= 0.0001 && !floating && !hasParent) return;
            state = float2(opening,heat);
            float3 activeCam = pull > 0 ? _Stage4CameraGuard.xyz : _SlabView.xyz;
            float cameraDistance;
            if (floating || pull > 0) cameraDistance = distance(activeCam, float3(v.center.x, 0, v.center.y));
            else cameraDistance = distance(GetCameraPositionWS(), TransformObjectToWorld(float3(v.center.x, 0, v.center.y)));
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
            if (hasParent && parentShatter > 0.001)
            {
                float prePulse = sin(saturate(parentShatter / 0.38) * PI);
                float preTremor = sin(parentShatter * 76.0 + v.parent.z * TWO_PI) * prePulse;
                centerY += guard * (prePulse * 0.24 * _Stage4ShatterInteract.z + preTremor * 0.055);
            }
            v.positionOS.y += dot(slope, rel) + centerY;
            v.normalOS.xz = v.normalOS.xz / max(0.001, 1 - shrink) - slope * v.normalOS.y;
            v.normalOS = normalize(v.normalOS);
            v.tangentOS.y += dot(slope,v.tangentOS.xz);
            v.tangentOS.xyz = normalize(v.tangentOS.xyz);
            if (hasParent && child.edge.x < 0 && stressGlow > 0.001)
            {
                float crackFlash = sin(saturate(parentShatter / 0.55) * PI);
                state.x = max(state.x, stressGlow);
                float depthMask = v.shape.z < 0.5 ? (0.20 + 0.80 * v.edge.y) : 0.55;
                state.y = saturate(state.y + _Stage4ShatterExtra.z * crackFlash * depthMask);
            }
            [branch] if (!hasParent || childShatter <= 0)
            {
                [branch] if (floating) FloatSlab(v, centerY, cameraDistance, activeCam, floatProg, pull > 0, radial, depthT, state);
                return;
            }

            // 在母板倾斜平面上求子块枢轴，先绕自身收缩、翻滚，再计算两套浮空姿态。
            float2 pivotRel = deltaChild * (1 - shrink);
            float3 cPivot = float3(v.center.x + pivotRel.x, centerY + dot(slope, pivotRel) - child.edge.w * 0.45, v.center.y + pivotRel.y);
            float3 local = v.positionOS.xyz - cPivot;
            local.xz *= 1 - saturate(childShatter * _Stage4ShatterExtra.x * lerp(0.035, 0.12, child.shape.w));
            float3 rnd = frac(float3(child.center, child.shape.x) * float3(3.17, 7.31, 19.13));
            float3 tumbleAxis = normalize(float3(rnd.xy - 0.5, rnd.z < 0.5 ? -0.36 : 0.36));
            float sn, cs;
            float2 burstDir = deltaLen > 1e-4 ? deltaChild / deltaLen : float2(cos(child.shape.x * TWO_PI), sin(child.shape.x * TWO_PI));
            float2 shearDir = float2(-burstDir.y, burstDir.x);
            float3 hingeAxis = float3(-burstDir.y, 0.0, burstDir.x);
            float prySign = frac(child.shape.x * 31.73) < 0.65 ? -1.0 : 0.78;
            float pryCurve = smoothstep(0.0, 0.55, childShatter);
            float pryAngle = prySign * _Stage4ShatterInteract.y * pryCurve * (0.65 + 0.55 * rnd.x);
            sincos(pryAngle, sn, cs);
            local = RotateSlab(local, hingeAxis, sn, cs);
            v.normalOS = RotateSlab(v.normalOS, hingeAxis, sn, cs);
            v.tangentOS.xyz = RotateSlab(v.tangentOS.xyz, hingeAxis, sn, cs);
            float childMass = saturate(child.edge.z * 0.13 + child.edge.w * 0.18 - 0.25);
            float tumbleT = smoothstep(0.16, 1.0, childShatter);
            float tumbleAng = tumbleT * _Stage4ShatterExtra.w * lerp(0.55, 1.0, rnd.z) * lerp(1.0, lerp(1.25, 0.55, childMass), _Stage4RockLook.w);
            sincos(tumbleAng, sn, cs);
            v.positionOS.xyz = cPivot + RotateSlab(local, tumbleAxis, sn, cs);
            v.normalOS = RotateSlab(v.normalOS, tumbleAxis, sn, cs);
            v.tangentOS.xyz = RotateSlab(v.tangentOS.xyz, tumbleAxis, sn, cs);

            [branch] if (floating)
            {
                float2 childState = state;
                float3 childOrigin = float3(child.center.x, 0, child.center.y);
                float2 pivotOffset = cPivot.xz - child.center;
                child.positionOS.xyz = v.positionOS.xyz;
                child.positionOS.xz -= pivotOffset;
                child.shape.y = v.shape.y;
                child.normalOS = v.normalOS;
                child.tangentOS = v.tangentOS;
                FloatSlab(child, centerY + dot(slope, pivotRel), distance(activeCam, childOrigin), activeCam, floatProg, true, radial, depthT, childState);
                child.positionOS.xz += pivotOffset;
                if (childShatter < 1) FloatSlab(v, centerY, cameraDistance, activeCam, floatProg, true, radial, depthT, state);
                v.positionOS.xyz = lerp(v.positionOS.xyz, child.positionOS.xyz, childShatter);
                v.normalOS = SafeNormalize(lerp(v.normalOS, child.normalOS, childShatter));
                v.tangentOS.xyz = SafeNormalize(lerp(v.tangentOS.xyz, child.tangentOS.xyz, childShatter));
                state = lerp(state, childState, childShatter);
            }
            float pulse = max(0, sin(childShatter * PI));
            float snapShake = sin(childShatter * 61 + child.shape.x * TWO_PI) * pulse * exp(-childShatter * 3);
            float spread = childShatter * _Stage4ShatterExtra.y * (0.60 + 0.75 * frac(child.shape.x * 13.7));
            float shearAmt = (frac(child.shape.x * 29.1) - 0.5) * 0.55 * spread;
            v.positionOS.xz += burstDir * (spread + snapShake * 0.08) + shearDir * shearAmt;
            float persistentStagger = (rnd.y - 0.35) * childShatter * 0.90 * _Stage4ShatterInteract.z;
            v.positionOS.y += pulse * (0.25 + 0.55 * rnd.y) * _Stage4ShatterInteract.z + persistentStagger + snapShake * 0.10;
            v.shape.w = lerp(v.shape.w, child.shape.w, childShatter);
        }
        #endif
        float4 DepthVert(Attributes v) : SV_POSITION
        {
            #if defined(FRACTURED_GROUND)
                float2 state;
                EvalSlabVertex(v,state); // 保持与正向通道相同的位移，只输出位置。
            #endif
            return GetVertexPositionInputs(v.positionOS.xyz).positionCS;
        }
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
            uv = i.uv;
            [branch] if (_Parallax != 0)
            {
                float3 viewTS = mul(tbn,V);
                float height = SAMPLE_TEXTURE2D(_PackedMap,sampler_PackedMap,i.uv).a - 0.5;
                uv = i.uv + viewTS.xy * (height * _Parallax / (max(viewTS.z,0) + 0.42)); // 掠射时限制偏移，保持碰撞面不变
            }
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
            if (NoL == 0) return 0;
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
                float isS4 = step(0.5, _Stage4GroundParams.x);
                float wall = 1 - i.slab.z, rim = smoothstep(0.76, 1, i.edge.x);
                float charred = i.slab.x * rim;
                float wallDark = lerp(0.44, _Stage4RockLook.y, isS4);
                baseColor *= lerp(1 - 0.45 * charred, wallDark, wall);
                baseColor *= lerp(1.0, _Stage4RockLook.x, isS4);
                s.roughness = saturate(s.roughness + 0.14 * max(charred, wall) + 0.14 * isS4 * (0.4 + 0.6 * wall));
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
            #if defined(FRACTURED_GROUND)
                indirectSpecular *= lerp(1.0, saturate(_Stage4RockLook.x + 0.15), isS4);
            #endif
            float3 color = direct * ao.directAmbientOcclusion + (indirectDiffuse + indirectSpecular) * ao.indirectAmbientOcclusion;
            #if defined(FRACTURED_GROUND)
                // 第四镜用岩石漫反射色调制柔光和岩浆反弹光，保留背光岩壁的石纹与明暗控制。
                if (isS4 > 0.5)
                {
                    float wrapNoL = saturate((dot(s.N, sun.direction) + 0.55) / 1.55);
                    float magmaBounce = wall * (0.38 + 0.62 * i.edge.y) * (0.45 + 0.55 * saturate(i.slab.x));
                    float3 s4Fill = s.diffuse * (sun.color * (wrapNoL * 0.48 * ao.directAmbientOcclusion) + float3(1.65, 0.62, 0.20) * magmaBounce);
                    color += s4Fill;
                }
                float heat01 = isS4 > 0 ? saturate(i.slab.y) : i.slab.y;
                float depthScale = lerp(1.45, 1.0, isS4);
                float depthStart = lerp(0.0, 0.16, isS4);
                float depthPow = lerp(1.6, 2.0, isS4);
                float wallBaseGlow = lerp(0.095, 0.045, isS4);
                float depthGlow = pow(saturate((i.edge.y * depthScale - depthStart) / max(0.1, 1.0 - depthStart)), depthPow);
                float emberScale = lerp(1.0, _Stage4RockLook.z, isS4);
                float fire = i.slab.x * heat01 * (0.45 + 0.85 * i.slab.w) * _GroundControls.y * emberScale;
                float3 ember = lerp(float3(1.35, 0.095, 0.008), float3(6.1, 1.58, 0.075), heat01);
                color += ember * fire * lerp(0.046 * rim, wallBaseGlow + depthGlow, wall);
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
