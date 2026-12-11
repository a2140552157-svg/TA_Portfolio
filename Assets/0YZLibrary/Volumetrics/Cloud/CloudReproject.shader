Shader "Hidden/CloudReproject"
{
    SubShader
    {
        Tags{"RenderPipeline"="UniversalPipeline"}
        Pass 
        {
            Name "CloudReproject"
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ ENVIRO_DEPTH_BLENDING
            #pragma multi_compile_local _ SUPERSTORM_ENABLED
            #pragma multi_compile_local _ CLOUD_SUBPIXEL_2X2
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SuperstormCommon.hlsl"

            TEXTURE2D(_MainTex);SAMPLER(sampler_MainTex);//历史帧云纹理 / 上一帧 TAA 结果。
            TEXTURE2D(_UndersampleCloudTex);SAMPLER(sampler_UndersampleCloudTex);//这是当前帧刚算出来的低分辨率云纹理。
            TEXTURE2D(_DownsampledDepth);SAMPLER(sampler_DownsampledDepth);//这个是低分辨率场景深度纹理。
            float4 _UndersampleCloudTex_TexelSize;

            CBUFFER_START(UnityPerMaterial)
            float4x4 _PrevVP;//上一帧摄像机的 ViewProjection 矩阵
            float4x4 _CamToWorld;//当前帧摄像机空间 → 世界空间矩阵
            float4 _ProjectionExtents;//当前摄像机视锥参数，用来从 UV 构造射线
            float _CloudDistanceScale;
            float _BlendTime;//控制历史帧 Clamp 范围有多宽
            float _FirstFrame;//1:首帧无历史可混合，直接输出空间降噪结果
            float4 _SubpixelParams;//xy:当前帧2×2子像素偏移(0/1) zw:历史缓冲完整宽高
            float4 _SuperstormParams0;//xy:风暴中心XZ(已扣WorldOffset) z:风暴半径 w:风暴混合系数
            float4 _SuperstormParams2;//x:旋涡累计相位 y:上升对流速度
            float4 _SuperstormOuterSkirt;//w:涡眼动态破洞强度(0..1)
            float4 _SuperstormRingSpeedsA;//xyzw:0~3环角速度倍率
            float4 _SuperstormRingSpeedsB;//x:4环角速度 y:5环角速度 z:启用旋涡运动矢量(1/0) w:帧步进deltaSwirlTime
            float4 _SuperstormFlow; // x 累计向心距离，y 本帧向心距离，z 云带差速强度
            float4 _SuperstormOuterFlow; // x 周围云转角，y 本帧转角，z 半径倍数，w 启用
            float3 _WorldOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS:POSITION;
                float2 uv:TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 viewRayWS:TEXCOORD1; // 顶点预乘 _CamToWorld 旋转部分，消除逐像素 4x4 矩阵乘法
                nointerpolation float3 camPosWS:TEXCOORD2;
                nointerpolation float4 scaleAndStorm:TEXCOORD3; // x: distanceScale, y: invDistanceScale, z: invStormRadius, w: stormBlend
                nointerpolation float4 subpixelBounds:TEXCOORD4; // xy: histMax, zw: subMax
                nointerpolation float4 subpixelJitterClamp:TEXCOORD5; // xy: jitter, z: clampUpdated, w: clampMismatch
            };
            
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS=float4(v.positionOS.xyz,1.0);
                #if UNITY_UV_STARTS_AT_TOP
                o.positionCS.y*=-1.0;
                #endif
                o.uv=v.uv;
                
                float2 ray=(v.uv*2.0-1.0)*_ProjectionExtents.xy+_ProjectionExtents.zw;
                o.viewRayWS=mul((float3x3)_CamToWorld,float3(ray,1.0));
                o.camPosWS=_CamToWorld._m03_m13_m23;

                float distanceScale = max(_CloudDistanceScale, 1.0);
                float invStormRadius = rcp(max(_SuperstormParams0.z, 100.0));
                float stormBlend = saturate(_SuperstormParams0.w);
                o.scaleAndStorm = float4(distanceScale, rcp(distanceScale), invStormRadius, stormBlend);

                float2 histMax = max(floor(_SubpixelParams.zw + 0.5), float2(1.0, 1.0)) - 1.0;
                float2 subMax = max(floor(_UndersampleCloudTex_TexelSize.zw + 0.5), float2(1.0, 1.0)) - 1.0;
                o.subpixelBounds = float4(histMax, subMax);
                o.subpixelJitterClamp = float4(floor(_SubpixelParams.xy + 0.5), max(_BlendTime * 1.25, 1.5), max(_BlendTime * 0.85, 1.0));
                return o;
            }

            static const int2 kSubpixelCrossOffsets[4] = { int2(-1, 0), int2(1, 0), int2(0, -1), int2(0, 1) };

            float2 GetPreviousUV(float4 positionWS,out float outOfBounds)
            {
                //“这个世界空间的位置，在上一帧屏幕上位于哪个 UV？”
                float4 previousClip=mul(_PrevVP,positionWS);//用上一帧 VP 矩阵投影得到上一帧clipSpace
                if (previousClip.w <= 0.0001)
                {
                    outOfBounds = 1.0;
                    return 0.5;
                }
                previousClip.xy/=previousClip.w;//除以齐次坐标
                float2 previousUV=previousClip.xy*0.5+0.5;//上一帧的屏幕uv
                float lowerBounds=max(-previousUV.x,-previousUV.y);//限制下界,代入负数,如果max得到的是正数,则为正数
                float upperBounds=max(previousUV.x-1.0,previousUV.y-1.0);//限制上界,减1,如果结果不小于0,则视为越上界
                outOfBounds=step(0.0,max(lowerBounds,upperBounds));//如果越界,则为1,如果没越界,则为0
                return previousUV;
            }

            float4 ComputePrevPositionWS(float4 positionWS, float cloudAlpha, float invStormRadius, float stormBlend, out float stormPixelMask)
            {
                float4 prevPositionWS = positionWS;
                stormPixelMask = 0.0;
                #if defined(SUPERSTORM_ENABLED)
                // Slide 67 & 69：基于 6 环差速旋涡计算上一帧重投影位置，彻底消除高速旋涡时的“像素汤”糊影
                if (cloudAlpha > 0.005)
                {
                    float2 cloudPosXZ = positionWS.xz - _WorldOffset.xz;
                    float2 relXZ = cloudPosXZ - _SuperstormParams0.xy;
                    float rNorm = length(relXZ) * invStormRadius;
                    if (rNorm < 1.15)
                    {
                        stormPixelMask = smoothstep(1.12,0.72,rNorm) * stormBlend;
                        if (_SuperstormRingSpeedsB.z > 0.5 && abs(_SuperstormRingSpeedsB.w) > 0.0000001)
                        {
                            float ringSpeed = GetSuperstormRingSpeedContinuous(rNorm, _SuperstormRingSpeedsA, _SuperstormRingSpeedsB);
                            float bandSpeed = GetSuperstormBandSpeed(ringSpeed,_SuperstormRingSpeedsB.y,_SuperstormFlow.z);
                            float2 prevRelXZ = SuperstormRotate2D(relXZ,bandSpeed * _SuperstormRingSpeedsB.w);
                            float2 prevWorldXZ = _SuperstormParams0.xy + prevRelXZ + _WorldOffset.xz;
                            float stormMask = max(GetSuperstormBodyFlowWeight(rNorm,stormBlend),pow(saturate(1.0 - rNorm),0.1) * stormBlend);
                            prevPositionWS.xz = lerp(positionWS.xz, prevWorldXZ, stormMask);

                            // 同步补偿破云洞壁的竖向上涌位移，避免高速上涌时被 TAA 糊平
                            float ringCoord = GetSuperstormRingCoord(rNorm);
                            float breachUpBoost = lerp(1.0, lerp(3.5, 1.0, saturate(ringCoord * 0.35)), saturate(_SuperstormOuterSkirt.w));
                            float deltaUp = _SuperstormRingSpeedsB.w * _SuperstormParams2.y * lerp(1.0, 0.25, saturate(ringCoord * 0.2)) * breachUpBoost;
                            prevPositionWS.y -= deltaUp * stormMask;
                        }
                    }
                    if (_SuperstormRingSpeedsB.z > 0.5 && _SuperstormOuterFlow.w > 0.5 && abs(_SuperstormOuterFlow.y) > 0.0000001 && rNorm > 1.25 && rNorm < _SuperstormOuterFlow.z)
                    {
                        float outerWeight = GetSuperstormSurroundingFlowWeight(rNorm,_SuperstormOuterFlow.z,stormBlend);
                        float2 outerPrevXZ = SuperstormRotate2D(relXZ,_SuperstormOuterFlow.y);
                        prevPositionWS.xz += (outerPrevXZ - relXZ) * outerWeight;
                    }
                }
                #endif
                return prevPositionWS;
            }

            float4 ClipAABB(float4 minimumValue,float4 maximumValue,float4 historySample)
            {
                float4 center=(maximumValue+minimumValue)*0.5;//找到允许范围的中心 
                float4 extent=(maximumValue-minimumValue)*0.5;//得到这个盒子的半径
                float4 offset=historySample-center;//历史颜色离正常中心有多远？
                //如果unitOffset = 3 >> 你允许它离中心最多 0.1，结果它跑了 0.3，跑出去 3 倍。
                float4 unitOffset=offset/max(extent,0.00001);//History 偏出去的距离，相当于允许距离的多少倍？ 
                float4 absoluteUnitOffset=abs(unitOffset);//我们只关心离中心有多远,不关心往正方向还是负方向
                float maximumUnit=//R/G/B/A 四个通道里面，到底哪个通道越界最严重？
                    max(max(absoluteUnitOffset.x,max(absoluteUnitOffset.y,absoluteUnitOffset.z)),absoluteUnitOffset.w);
                if(maximumUnit>1.0) 
                    return center+offset/maximumUnit;//把 History 沿着“center → history”的方向缩回来。
                return historySample;
            }

            float4 Frag(Varyings i):SV_Target
            {
                float distanceScale = i.scaleAndStorm.x;
                float invDistanceScale = i.scaleAndStorm.y;
                float invStormRadius = i.scaleAndStorm.z;
                float stormBlend = i.scaleAndStorm.w;
                float3 viewDirWS = normalize(i.viewRayWS);

                #if defined(CLOUD_SUBPIXEL_2X2)
                // Horizon Slide 40：2×2 时序分帧重建——每帧 1/4 像素写入全新精确步进结果，其余 3/4 像素直接沿用运动补偿后的高清历史帧
                int2 histMax = int2(i.subpixelBounds.xy);
                int2 subMax = int2(i.subpixelBounds.zw);
                int2 histPixel = clamp(int2(floor(i.positionCS.xy)), int2(0, 0), histMax);
                int2 jitter = int2(i.subpixelJitterClamp.xy);
                float centerRawDepth = LOAD_TEXTURE2D(_DownsampledDepth, uint2(histPixel)).r;
                #if UNITY_REVERSED_Z
                bool centerIsSky = centerRawDepth <= 0.000001;
                #else
                bool centerIsSky = centerRawDepth >= 0.999999;
                #endif
                float centerDepth = centerIsSky ? 1e6 : LinearEyeDepth(centerRawDepth, _ZBufferParams);

                bool isUpdatedPixel = ((histPixel.x & 1) == jitter.x) && ((histPixel.y & 1) == jitter.y);
                if (isUpdatedPixel)
                {
                    int2 subCenter = clamp(histPixel >> 1, int2(0, 0), subMax);
                    float4 currentCloud = LOAD_TEXTURE2D(_UndersampleCloudTex, uint2(subCenter));
                    currentCloud.g *= distanceScale;

                    float safeDist = max(currentCloud.g, 100.0);
                    float4 positionWS = float4(i.camPosWS + viewDirWS * safeDist, 1.0);
                    float stormPixelMask = 0.0;
                    float4 prevPositionWS = ComputePrevPositionWS(positionWS, currentCloud.a, invStormRadius, stormBlend, stormPixelMask);
                    float outOfBounds;
                    float2 previousUV = GetPreviousUV(prevPositionWS, outOfBounds);
                    float4 historyCloud = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, previousUV);
                    historyCloud.g *= distanceScale;

                    float4 firstMoment = currentCloud;
                    float4 secondMoment = currentCloud * currentCloud;
                    float sampleCount = 1.0;
                    float centerSpatialWeight = lerp(3.0, 8.0, stormPixelMask);
                    float4 filteredSum = currentCloud * centerSpatialWeight;
                    float filteredWeight = centerSpatialWeight;
                    float lumSharpness = lerp(3.0, 9.0, stormPixelMask);

                    // 5-tap 十字邻域（步距 2 历史像素），纯天空跳过 LinearEyeDepth 与 pow
                    [unroll]
                    for (int k = 0; k < 4; k++)
                    {
                        int2 nSub = clamp(subCenter + kSubpixelCrossOffsets[k], int2(0, 0), subMax);
                        int2 nHist = clamp(nSub * 2 + jitter, int2(0, 0), histMax);
                        float4 sampleValue = LOAD_TEXTURE2D(_UndersampleCloudTex, uint2(nSub));
                        sampleValue.g *= distanceScale;
                        float nRawDepth = LOAD_TEXTURE2D(_DownsampledDepth, uint2(nHist)).r;
                        #if UNITY_REVERSED_Z
                        bool nIsSky = nRawDepth <= 0.000001;
                        #else
                        bool nIsSky = nRawDepth >= 0.999999;
                        #endif
                        bool depthMatch = (centerIsSky && nIsSky);
                        if (!depthMatch && !centerIsSky && !nIsSky)
                        {
                            float sampleDepth = LinearEyeDepth(nRawDepth, _ZBufferParams);
                            float clampedDepth = max(1.0, sampleDepth);
                            float depthThreshold = clampedDepth * sqrt(clampedDepth) * 0.002;
                            depthMatch = abs(centerDepth - sampleDepth) < depthThreshold;
                        }
                        if (depthMatch)
                        {
                            firstMoment += sampleValue;
                            secondMoment += sampleValue * sampleValue;
                            sampleCount += 1.0;

                            float alphaDiff = abs(sampleValue.a - currentCloud.a);
                            float lumDiff = abs(sampleValue.r - currentCloud.r) / max(max(currentCloud.r, sampleValue.r), 0.25);
                            float distDiff = abs(sampleValue.g - currentCloud.g) / max(max(currentCloud.g, sampleValue.g), 1000.0);
                            float glowDiff = abs(sampleValue.b - currentCloud.b) / max(max(currentCloud.b, sampleValue.b), 0.2);
                            float rangeW = exp(-(alphaDiff * alphaDiff * 12.0 + lumDiff * lumDiff * lumSharpness + distDiff * distDiff * 6.0 + glowDiff * glowDiff * 6.0));
                            float bilateralW = 2.0 * rangeW;
                            filteredSum += sampleValue * bilateralW;
                            filteredWeight += bilateralW;
                        }
                    }

                    float4 spatialFiltered = filteredSum / max(filteredWeight, 0.0001);
                    float invSampleCount = rcp(sampleCount);
                    float4 mean = firstMoment * invSampleCount;
                    float4 deviation = sqrt(abs(secondMoment * invSampleCount - mean * mean));
                    // 给稀疏 ±2 像素邻域留出蓝噪声步进容差，防止薄云边缘被方差盒硬切导致 15Hz 闪烁
                    float4 halfExtent = i.subpixelJitterClamp.z * deviation + float4(0.10, 800.0, 0.06, 0.14);
                    historyCloud = ClipAABB(mean - halfExtent, mean + halfExtent, historyCloud);

                    // 温和收敛权重，防止单帧抖动样本高权重硬砸历史造成 15Hz 边缘跳闪
                    float baseTemporalWeight = 0.16;
                    #if defined(SUPERSTORM_ENABLED)
                    baseTemporalWeight = lerp(baseTemporalWeight, 0.28, stormPixelMask);
                    float glowSpike = saturate(abs(spatialFiltered.b - historyCloud.b) * 1.4);
                    baseTemporalWeight = max(baseTemporalWeight, glowSpike * 0.75);
                    #endif
                    float blendFactor = saturate(max(max(baseTemporalWeight, outOfBounds), _FirstFrame));
                    float4 result = lerp(historyCloud, spatialFiltered, blendFactor);
                    result.g *= invDistanceScale;
                    return result;
                }
                else
                {
                    // 非本帧更新像素（3/4）：严格遵循 Horizon 策略——有效历史像素不用 1/4 粗邻域 AABB 硬裁，根除云边 15Hz 擦除闪烁
                    float2 subCoord = float2(histPixel - jitter) * 0.5;
                    int2 subBase = int2(floor(subCoord));
                    float2 subFrac = frac(subCoord);

                    float4 firstMoment = 0.0;
                    float4 secondMoment = 0.0;
                    float validCount = 0.0;
                    float4 weightedSum = 0.0;
                    float weightTotal = 0.0;
                    float4 nearestDepthFallback = 0.0;
                    float minDepthDiff = 1e20;
                    bool hadDepthMismatch = false;

                    [unroll]
                    for (int oy = 0; oy <= 1; oy++)
                    {
                        float wy = oy == 0 ? (1.0 - subFrac.y) : subFrac.y;
                        [unroll]
                        for (int ox = 0; ox <= 1; ox++)
                        {
                            float wx = ox == 0 ? (1.0 - subFrac.x) : subFrac.x;
                            int2 nSub = clamp(subBase + int2(ox, oy), int2(0, 0), subMax);
                            int2 nHist = clamp(nSub * 2 + jitter, int2(0, 0), histMax);
                            float4 sampleValue = LOAD_TEXTURE2D(_UndersampleCloudTex, uint2(nSub));
                            sampleValue.g *= distanceScale;
                            float nRawDepth = LOAD_TEXTURE2D(_DownsampledDepth, uint2(nHist)).r;
                            #if UNITY_REVERSED_Z
                            bool nIsSky = nRawDepth <= 0.000001;
                            #else
                            bool nIsSky = nRawDepth >= 0.999999;
                            #endif
                            bool depthMatch = (centerIsSky && nIsSky);
                            float depthDiff = 0.0;
                            if (!depthMatch)
                            {
                                if (centerIsSky != nIsSky)
                                {
                                    depthDiff = 1e6;
                                }
                                else
                                {
                                    float sampleDepth = LinearEyeDepth(nRawDepth, _ZBufferParams);
                                    depthDiff = abs(centerDepth - sampleDepth);
                                    float clampedDepth = max(1.0, sampleDepth);
                                    float depthThreshold = clampedDepth * sqrt(clampedDepth) * 0.002;
                                    depthMatch = depthDiff < depthThreshold;
                                }
                            }
                            if (depthDiff < minDepthDiff)
                            {
                                minDepthDiff = depthDiff;
                                nearestDepthFallback = sampleValue;
                            }
                            if (depthMatch)
                            {
                                firstMoment += sampleValue;
                                secondMoment += sampleValue * sampleValue;
                                validCount += 1.0;
                                float w = wx * wy;
                                weightedSum += sampleValue * w;
                                weightTotal += w;
                            }
                            else
                            {
                                hadDepthMismatch = true;
                            }
                        }
                    }

                    float4 fallbackSample = weightTotal > 0.0001
                        ? (weightedSum / weightTotal)
                        : (validCount > 0.5 ? (firstMoment / validCount) : nearestDepthFallback);

                    // 优先用自身上一帧高清历史的距离与 alpha 算重投影，防止云边距离在天空/云体之间每帧来回跳变
                    float4 selfHistory = LOAD_TEXTURE2D(_MainTex, uint2(histPixel));
                    selfHistory.g *= distanceScale;
                    bool useSelfMotion = (_FirstFrame <= 0.5) && (selfHistory.a > 0.01);
                    float motionDist = max(useSelfMotion ? selfHistory.g : fallbackSample.g, 100.0);
                    float motionAlpha = useSelfMotion ? selfHistory.a : fallbackSample.a;

                    float4 positionWS = float4(i.camPosWS + viewDirWS * motionDist, 1.0);
                    float stormPixelMask = 0.0;
                    float4 prevPositionWS = ComputePrevPositionWS(positionWS, motionAlpha, invStormRadius, stormBlend, stormPixelMask);
                    float outOfBounds;
                    float2 previousUV = GetPreviousUV(prevPositionWS, outOfBounds);
                    if (_FirstFrame > 0.5 || outOfBounds > 0.5)
                    {
                        fallbackSample.g *= invDistanceScale;
                        return fallbackSample;
                    }

                    float4 historyCloud = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, previousUV);
                    historyCloud.g *= distanceScale;

                    if (hadDepthMismatch)
                    {
                        // 仅在前景几何深度跳变边界裁剪并混入回退，防前景轮廓拖影
                        if (validCount > 0.5)
                        {
                            float invValidCount = rcp(validCount);
                            float4 mean = firstMoment * invValidCount;
                            float4 deviation = sqrt(abs(secondMoment * invValidCount - mean * mean));
                            float clampExpand = i.subpixelJitterClamp.w;
                            historyCloud = ClipAABB(mean - clampExpand * deviation, mean + clampExpand * deviation, historyCloud);
                        }
                        historyCloud = lerp(historyCloud, fallbackSample, 0.25);
                    }
                    #if defined(SUPERSTORM_ENABLED)
                    // 闪电瞬间仅对发光通道 b 加速响应，不破坏云边 r/a 的清晰度与时序稳定
                    float glowSpike = saturate(abs(fallbackSample.b - historyCloud.b) * 1.4);
                    historyCloud.b = lerp(historyCloud.b, fallbackSample.b, glowSpike * 0.70);
                    #endif

                    historyCloud.g *= invDistanceScale;
                    return historyCloud;
                }
                #else
                //从当前帧刚刚 Raymarch 完的低分辨率云纹理里，读取当前像素的云数据
                float4 currentCloud=SAMPLE_TEXTURE2D(_UndersampleCloudTex,sampler_UndersampleCloudTex,i.uv);
                currentCloud.g *= distanceScale; // 恢复为米，再计算世界位置和邻域距离差。
                float cloudDistance=max(currentCloud.g, 100.0);//读取当前云点距离摄像机的距离
                //复用顶点旋转好的射线恢复世界坐标（省去逐像素 4x4 矩阵乘法与齐次除法）
                float4 positionWS=float4(i.camPosWS + viewDirWS*cloudDistance,1.0);
                float stormPixelMask = 0.0;
                float4 prevPositionWS = ComputePrevPositionWS(positionWS, currentCloud.a, invStormRadius, stormBlend, stormPixelMask);
                float outOfBounds;
                float2 previousUV=GetPreviousUV(prevPositionWS,outOfBounds);
                float4 historyCloud=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,previousUV);//重投影找到的上一帧的对应数据
                historyCloud.g *= distanceScale;
                //以上是第一阶段
                
                //先看看当前帧这个像素周围的云长什么样，同时在同一次 3×3 采样内零额外开销完成边缘保持空间降噪，抹平蓝噪声颗粒。
                float4 firstMoment=0.0;//把有效邻居的云数据全部加起来。 //邻域数据总和 //= Σx
                float4 secondMoment=0.0;
                float sampleCount=1.0;//默认中心像素一定参与统计。
                // 风暴区域提高中心权重避免 3×3 双边滤波把花菜云缝抹糊成棉花糖
                float centerSpatialWeight = lerp(4.0, 12.0, stormPixelMask);
                float4 filteredSum=currentCloud*centerSpatialWeight;
                float filteredWeight=centerSpatialWeight;
                float lumSharpness=lerp(3.0, 9.0, stormPixelMask); // 提至 3×3 循环外
                float centerDepth=
                    LinearEyeDepth(SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,i.uv).r,_ZBufferParams);
                [unroll]
                for (int x=-1;x<=1;x++)
                {
                    [unroll]//[unroll] 就是让编译器尽量把这种固定次数的小循环展开，避免真的跑一个动态循环。
                    for (int y=-1;y<=1;y++)
                    {
                        float4 sampleValue;
                        if(x==0&&y==0)//当x = 0的同时y = 0,那么代表中心像素自己.所以就不用再额外采样
                        {
                            sampleValue=currentCloud;//不用进行采样,直接把当前点的云等于这一次的采样值
                            firstMoment+=sampleValue;
                            secondMoment+=sampleValue*sampleValue;
                        }
                        else
                        {
                            //_TexelSize.xy : x = 一个像素的UV宽度  y = 一个像素的UV高度
                            //其他八个邻居
                            float2 sampleUV=
                                i.uv+float2(x*_UndersampleCloudTex_TexelSize.x,y*_UndersampleCloudTex_TexelSize.y);
                            //读取这个邻居的云数据
                            //这里全部采的是当前帧 _UndersampleCloudTex。
                            sampleValue=
                                SAMPLE_TEXTURE2D(_UndersampleCloudTex,sampler_UndersampleCloudTex,sampleUV);
                            sampleValue.g *= distanceScale;
                            //再读取邻居的深度
                            float sampleDepth=
                                LinearEyeDepth
                            (SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,sampleUV).r,_ZBufferParams);
                            //根据距离动态计算“允许多大的深度差”。
                            //近处几何边缘判断严格，远处适当放宽。
                            float clampedDepth=max(1.0,sampleDepth);
                            float depthThreshold=clampedDepth*sqrt(clampedDepth)*0.002;
                            //真正决定“这个邻居能不能要”
                            //如果这个邻居的场景深度和中心像素足够接近，就认为它们属于同一个局部区域。
                            if(abs(centerDepth-sampleDepth)<depthThreshold)
                            {
                                firstMoment+=sampleValue;
                                secondMoment+=sampleValue*sampleValue;
                                sampleCount+=1.0;

                                // 边缘保持跨双边滤波：保留清晰云廓、前后云层深度边界与风暴内发光边缘，只抹平相邻像素间的高频蓝噪声抖动
                                float alphaDiff=abs(sampleValue.a-currentCloud.a);
                                float lumDiff=abs(sampleValue.r-currentCloud.r)/max(max(currentCloud.r,sampleValue.r),0.25);
                                float distDiff=abs(sampleValue.g-currentCloud.g)/max(max(currentCloud.g,sampleValue.g),1000.0);
                                float glowDiff=abs(sampleValue.b-currentCloud.b)/max(max(currentCloud.b,sampleValue.b),0.2);
                                float spatialW=(abs(x)+abs(y)==1)?2.0:1.0;
                                float rangeW=exp(-(alphaDiff*alphaDiff*14.0+lumDiff*lumDiff*lumSharpness+distDiff*distDiff*6.0+glowDiff*glowDiff*6.0));
                                float bilateralW=spatialW*rangeW;
                                filteredSum+=sampleValue*bilateralW;
                                filteredWeight+=bilateralW;
                            }
                        }
                    }
                }
                float4 spatialFiltered=filteredSum/max(filteredWeight,0.0001);
                float invSampleCount=rcp(sampleCount);
                float4 mean=firstMoment*invSampleCount;//当前帧有效 3×3 邻域的平均云数据。
                //方差 = 平方的平均 - 平均的平方
                float4 deviation=sqrt(abs(secondMoment*invSampleCount-mean*mean));//算周围这些采样颜色“乱不乱”，也就是它们离平均颜色有多分散。
                
                //根据当前帧 3×3 邻域的平均值和标准差，限制上一帧 History，防止旧数据造成拖影。
                //_BlendTime 真正控制的是History Clamp 的宽容程度。
                historyCloud=ClipAABB(mean-_BlendTime*deviation,mean+_BlendTime*deviation,historyCloud);
                
                // 修复旧版 0.001 导致首帧噪点几百帧洗不掉的问题：以 0.08 合理时序收敛权重融合空间降噪后的当前帧
                float baseTemporalWeight = 0.08;
                #if defined(SUPERSTORM_ENABLED)
                // 旋转风暴区提高时序响应避免多层旋转花菜被长拖尾糊平；云内闪电突变时瞬时拉高收敛权重
                baseTemporalWeight = lerp(baseTemporalWeight, 0.24, stormPixelMask);
                float glowSpike = saturate(abs(spatialFiltered.b - historyCloud.b) * 1.4);
                baseTemporalWeight = max(baseTemporalWeight, glowSpike * 0.65);
                #endif
                float blendFactor=saturate(max(max(baseTemporalWeight,outOfBounds),_FirstFrame));
                float4 result = lerp(historyCloud,spatialFiltered,blendFactor);
                result.g *= invDistanceScale; // 历史缓冲与本帧云缓冲使用同一距离单位。
                return result;
                #endif
            }
            ENDHLSL
        }
    }
}