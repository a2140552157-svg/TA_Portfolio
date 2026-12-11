Shader "Hidden/CloudExer"
{
    SubShader
    {
        Tags{"RenderPipeline"="UniversalPipeline"}
        Pass
        {
            Name "CloudExer"
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ ENVIRO_VARIABLE_BOTTOM//未开启关键字：固定云底。//开启关键字：使用噪声改变云底。
            #pragma multi_compile_local _ SUPERSTORM_ENABLED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            
            TEXTURE3D(_Noise);SAMPLER(sampler_Noise);
            TEXTURE3D(_DetailNoise);SAMPLER(sampler_DetailNoise);
            TEXTURE2D(_CurlNoise);SAMPLER(sampler_CurlNoise);
            TEXTURE2D(_BlueNoise);SAMPLER(sampler_BlueNoise);
            float4 _BlueNoise_TexelSize;
            TEXTURE2D(_BottomsOffsetNoise);SAMPLER(sampler_BottomsOffsetNoise);
            
            //R = Coverage，决定哪里有云、哪里没云  //  G = Cloud Type，后面决定层云,积云,Nimb  //  B = 顶部云 Coverage  //  A = 顶部云的另一种变化
            TEXTURE2D(_WeatherMap);SAMPLER(sampler_WeatherMap);
            TEXTURE2D(_DownsampledDepth);SAMPLER(sampler_DownsampledDepth);
            CBUFFER_START(UnityPerMaterial)
            float4 _CloudsParameter;//x:云底高度   y:云顶高度   z:1 / 云层厚度   w : 星球半径
            float4 _CloudsNoiseSettings;//x : Base Noise Scale // y:Detail Noise Scale // z:Base Noise 强度 // w:Detail Noise 强度
            float4 _CloudsErosionIntensity;
            float4x4 _InverseProjection;
            float4x4 _InverseRotation;
            float3 _CameraPosition;
            float4 _CloudsShape1;//x:Bottom Shape y:Mid Shape z:Top Shape w:Top Layer
            float4 _CloudsCoverageSettings;//x:云覆盖率 y:最大渲染距离 z:云类型塑形强度 w:纵向形状范围
            float3 _LightDir;//当前采样点指向太阳的世界空间方向
            float _Extinction;
            float4 _Steps;//x:主射线步进次数 y:
            float4 _CloudDensityScale;//x:云密度 z:密度平滑度
            float4 _CloudsLightingExtended;//x:闪电强度 y:Curl强度 z:光照步进修正 w:吸收强度
            float4 _CloudsAnimation;//x:噪声X偏移 y:噪声Z偏移 z:噪声垂直偏移
            float4 _CloudsWindDirection;//xy:水平风向 zw:云层非缩放位置偏移
            float _WindShearStrength;
            float _LODDistance;//远距离细节保留程度，越接近1越保留高清Mip
            float _BlueNoiseIntensity;//蓝噪声对主射线起点的偏移强度
            float4 _Resolution;//xy:当前相机分辨率
            float4 _Randomness;//每帧随机偏移，用于时间重投影收敛
            float4 _SubpixelUVTransform;//xy:2×2子像素UV缩放 zw:子像素中心偏移（关闭时为 1,1,0,0）
            float4 _SubpixelBlueNoise;//xy:蓝噪声像素步幅 zw:子像素偏移（关闭时为 1,1,0,0）
            float _CloudDistanceStorageLimit;
            float _CloudDistanceScale;
            float _DepthTest;//1:使用场景深度截断云 0:忽略场景深度
            float4 _CloudsLighting;//x:散射强度 y:银边强度 z:边缘高光集中程度 w:银边扩散范围
            float4 _CloudsMultiScattering;//x:多重散射强度 y:多重散射衰减 z:最低环境光 w:曝光
            float4 _CloudsTowerSettings;//x:高耸塔云塑形强度 y:纵向花菜拉伸 z:云顶蘑菇冠外展 w:Beer-Powder雕塑体块感
            float4 _SuperstormParams0;//xy:风暴中心XZ(已扣WorldOffset) z:风暴半径 w:风暴成型混合系数(0~1)
            float4 _SuperstormParams1;//x:涡眼半径比例 y:中气旋云底悬垂米数 z:顶部砧状云强度 w:底部撕裂卷须度
            float4 _SuperstormParams2;//x:旋涡累计相位 y:上升对流速度 z:静态环剪切偏转RingSkew w:螺旋旋臂对比度
            float4 _SuperstormRingSpeedsA;//xyzw:0~3环角速度倍率
            float4 _SuperstormRingSpeedsB;//x:4环角速度 y:5环角速度 z:1=PS5双环平滑 0=PS4抖动边界 w:帧步进deltaSwirlTime
            float4 _SuperstormLighting0;//x:风暴区光学厚度加密暗化倍率 y:底部环境光高度 z:底部环境光强度 w:内发光衰减指数
            float4 _SuperstormGlowParams;//x:内发光球半径比例 y:核心光源高度比例 z:内发光总强度 w:局部精细密度伪遮挡倍率
            float4 _SuperstormLightning0;//xyz:云内闪电世界坐标(已扣WorldOffset) w:当前闪光强度
            float4 _SuperstormLightning1;//x:闪电照亮半径 yzw:保留
            float4 _SuperstormBreachLight0;//xy:破云虚拟灯水平偏移(相对风暴半径) z:云层高度比例 w:有效总强度(0=未启用)
            float4 _SuperstormBreachLight1;//x:水平照射半径 y:垂直照射半径 z:迎光金边强度 w:内壁通透散射强度
            float4 _SuperstormBreachLight2;//x:朝心自阴影厚度 y:顶环亮黄高光强度 zw:保留
            float4 _SuperstormBaseLightingA;//x:风暴散射 y:风暴银边 z:风暴边缘高光 w:风暴银边扩散
            float4 _SuperstormBaseLightingB;//x:风暴吸收 y:风暴消光 z:风暴多散射强度 w:风暴多散射衰减
            float4 _SuperstormBaseLightingC;//x:风暴最低环境光 y:风暴曝光 z:风暴Powder w:风暴独立光照混合权重
            CBUFFER_END
            #include "CloudDensity.hlsl"
            
            struct Attributes
            {
                float4 positionOS:POSITION;
                float2 uv:TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionHCS:SV_POSITION;
                float2 uv:TEXCOORD0;
                float4 rayWSAndViewZ:TEXCOORD1; // xyz: 世界空间线性插值射线, w: 观察空间射线Z
                nointerpolation float4 lightDirAndHorizon:TEXCOORD2; // xyz: 归一化太阳方向, w: horizonFactor
                nointerpolation float4 lightingPrecomp:TEXCOORD3; // x: adaptiveFalloff, y: indirectScale, z: silverIntensity, w: directScale
                nointerpolation float4 cloudShellData:TEXCOORD4; // x: innerRadius, y: outerRadius, z: segmentInnerRadius, w: invCloudThickness
                nointerpolation float4 cloudRayPrecomp:TEXCOORD5; // x: originY(相机距球心Y), y: cOuter, z: cInner, w: invDetailTexelWorld
                nointerpolation float4 cloudWindAndPhase:TEXCOORD6; // xy: normalWindDir2D, z: powderWeight, w: anisotropy
                #if defined(SUPERSTORM_ENABLED)
                nointerpolation float4 stormCoreAndProbe:TEXCOORD7; // xyz: stormCoreLightWS, w: undersideProbeDistance
                nointerpolation float4 stormUndersideAndDroop:TEXCOORD8; // xyz: stormUndersideLightDir, w: droopH
                nointerpolation float4 stormBreachPosAndProbe:TEXCOORD9; // xyz: breachLightWS, w: breachProbeDist
                nointerpolation float4 stormWindAndScale:TEXCOORD10; // xy: stormWindDir2D, z: inflowShift, w: noiseWorldScale
                nointerpolation float4 stormGeomPrecomp:TEXCOORD11; // xy: stormOffsetXZ, z: invStormRadius, w: invTargetStepLen
                nointerpolation float4 stormGlowSetupA:TEXCOORD12; // x: invGlowRadXZ, y: invGlowRadY, z: invGlowH01, w: stormGlowRadiusXZ
                nointerpolation float4 stormBreachAndBoltA:TEXCOORD13; // x: invBreachRadXZ, y: invBreachRadY, z: invBoltRadXZ, w: invBoltRadY
                nointerpolation float4 stormBoltAndMisc:TEXCOORD14; // x: invBoltH01, y: broadPower, z: corePower, w: invHoleGlowR
                #endif
            };
            
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionHCS=float4(v.positionOS.xyz,1.0);
                #if UNITY_UV_STARTS_AT_TOP
                o.positionHCS.y *= -1.0;
                #endif
                // 2×2 时序分帧子像素仿射偏移与逆投影/逆旋转全部迁至顶点（严格控制在 vs_4_0 的 16 个输出寄存器上限内）
                float2 sampleUV = v.uv * _SubpixelUVTransform.xy + _SubpixelUVTransform.zw;
                o.uv = sampleUV;

                float4 cameraRay = mul(_InverseProjection, float4(sampleUV * 2.0 - 1.0, 1.0, 1.0));
                cameraRay.xyz /= cameraRay.w;
                float3 rayWS = mul((float3x3)_InverseRotation, cameraRay.xyz);
                o.rayWSAndViewZ = float4(rayWS, cameraRay.z);

                // 整帧常量光照与球壳求交参数迁至顶点，避免逐像素/逐循环重复计算
                const float cloudPI = 3.14159265;
                float3 lightDirWS = normalize(_LightDir);
                float horizonFactor = smoothstep(0.0, 0.3, saturate(lightDirWS.y));
                float adaptiveFalloff = max(lerp(_CloudsMultiScattering.y * 1.5, _CloudsMultiScattering.y, horizonFactor), 0.0001);
                float adaptiveScattering = lerp(_CloudsMultiScattering.x * 4.0, _CloudsMultiScattering.x, horizonFactor);
                float directScale = _CloudsLighting.x * 5.0;
                float indirectScale = adaptiveScattering * (1.0 / (4.0 * cloudPI)) * directScale;
                float silverIntensity = _CloudsLighting.y * lerp(2.0, 0.5, horizonFactor);
                o.lightDirAndHorizon = float4(lightDirWS, horizonFactor);
                o.lightingPrecomp = float4(adaptiveFalloff, indirectScale, silverIntensity, directScale);

                float innerRadius = _CloudsParameter.w + _CloudsParameter.x;
                float outerRadius = _CloudsParameter.w + _CloudsParameter.y;
                float cloudThickness = max(outerRadius - innerRadius, 1.0);
                float invCloudThickness = rcp(cloudThickness);
                float segmentInnerRadius = innerRadius;
                float segmentOuterRadius = outerRadius;
                #if defined(SUPERSTORM_ENABLED)
                float stormBlend = saturate(_SuperstormParams0.w);
                float stormBottomH = _SuperstormHeightParams.w > 0.5 ? _SuperstormHeightParams.x : _CloudsParameter.x;
                float stormTopH = _SuperstormHeightParams.w > 0.5 ? _SuperstormHeightParams.y : _CloudsParameter.y;
                float stormInnerRadius = _CloudsParameter.w + stormBottomH;
                float stormOuterRadius = _CloudsParameter.w + stormTopH;
                float stormThickness = max(stormOuterRadius - stormInnerRadius, 1.0);
                float stormInvThickness = rcp(stormThickness);
                float stormDroopBottomR = max(_CloudsParameter.w + 100.0, stormInnerRadius - max(_SuperstormParams1.y, 0.0) * stormBlend);
                bool skipNormalVert = (_SuperstormSkipNormal > 0.5);
                segmentInnerRadius = skipNormalVert ? stormDroopBottomR : min(innerRadius, stormDroopBottomR);
                segmentOuterRadius = skipNormalVert ? stormOuterRadius : max(outerRadius, stormOuterRadius);
                #endif
                o.cloudShellData = float4(innerRadius, outerRadius, segmentInnerRadius, invCloudThickness);

                float originY = _CameraPosition.y + _CloudsParameter.w;
                float originYSq = originY * originY;
                float cOuter = originYSq - segmentOuterRadius * segmentOuterRadius;
                float cInner = originYSq - segmentInnerRadius * segmentInnerRadius;
                float invDetailTexelWorld = max(_CloudsNoiseSettings.y, 0.01) * (1.0 / 3125.0);
                o.cloudRayPrecomp = float4(originY, cOuter, cInner, invDetailTexelWorld);

                float2 normalWindDir2D = ComputeNormalWindDir2D();
                float powderWeight = saturate(_CloudsTowerSettings.w) * 0.65;
                float anisotropy = clamp(0.9 - _CloudsLighting.w, 0.0, 0.89);
                o.cloudWindAndPhase = float4(normalWindDir2D, powderWeight, anisotropy);

                #if defined(SUPERSTORM_ENABLED)
                float2 stormCenterXZ = _SuperstormParams0.xy;
                float stormRadius = max(_SuperstormParams0.z, 100.0);
                float invStormRadius = rcp(stormRadius);
                float glowHeight01 = clamp(_SuperstormGlowParams.y, 0.02, 0.95);
                float2 stormOffsetFromSphereXZ = stormCenterXZ - _CameraPosition.xz;
                float invTwoStormInnerR = rcp(max(2.0 * stormInnerRadius, 1.0));
                float stormPlanetDrop = dot(stormOffsetFromSphereXZ, stormOffsetFromSphereXZ) * invTwoStormInnerR;
                float3 stormCoreLightWS = float3(stormCenterXZ.x, stormBottomH + glowHeight01 * stormThickness - stormPlanetDrop, stormCenterXZ.y);
                float undersideProbeDistance = clamp(stormThickness * 0.027, 180.0, 600.0);
                o.stormCoreAndProbe = float4(stormCoreLightWS, undersideProbeDistance);

                float3 stormUndersideLightDir = normalize(float3(lightDirWS.x, -0.55, lightDirWS.z));
                float droopH = (_SuperstormParams1.y * stormInvThickness) * stormBlend;
                o.stormUndersideAndDroop = float4(stormUndersideLightDir, droopH);

                float2 breachLightXZ = stormCenterXZ + _SuperstormBreachLight0.xy * stormRadius;
                float2 breachOffsetFromSphereXZ = breachLightXZ - _CameraPosition.xz;
                float breachPlanetDrop = dot(breachOffsetFromSphereXZ, breachOffsetFromSphereXZ) * invTwoStormInnerR;
                float3 breachLightWS = float3(breachLightXZ.x, stormBottomH + _SuperstormBreachLight0.z * stormThickness - breachPlanetDrop, breachLightXZ.y);
                float breachProbeDist = clamp(stormThickness * 0.052, 520.0, 1050.0);
                o.stormBreachPosAndProbe = float4(breachLightWS, breachProbeDist);

                float2 stormWindDir2D = ComputeStormWindDir2D();
                float inflowShift = _SuperstormFlow.x * invStormRadius;
                float noiseWorldScale = max(1.0, 22000.0 * invStormRadius);
                o.stormWindAndScale = float4(stormWindDir2D, inflowShift, noiseWorldScale);

                float invTargetStepLen = rcp(clamp(_SuperstormParams0.z * 0.032, 420.0, 680.0));
                o.stormGeomPrecomp = float4(stormOffsetFromSphereXZ, invStormRadius, invTargetStepLen);

                float stormGlowRadiusXZ = stormRadius * max(_SuperstormGlowParams.x, 0.05);
                float stormGlowRadiusY = stormThickness * 0.58;
                o.stormGlowSetupA = float4(rcp(max(stormGlowRadiusXZ, 1.0)), rcp(max(stormGlowRadiusY, 1.0)), rcp(max(glowHeight01, 0.05)), stormGlowRadiusXZ);

                float invBreachRadXZ = rcp(max(_SuperstormBreachLight1.x, 1.0));
                float invBreachRadY = rcp(max(_SuperstormBreachLight1.y, 1.0));
                float boltRadius = max(_SuperstormLightning1.x, 50.0);
                o.stormBreachAndBoltA = float4(invBreachRadXZ, invBreachRadY, rcp(max(boltRadius, 1.0)), rcp(max(boltRadius * 0.65, 1.0)));

                float3 sphereCenter = float3(_CameraPosition.x, -_CloudsParameter.w, _CameraPosition.z);
                float boltH01 = max(saturate((length(_SuperstormLightning0.xyz - sphereCenter) - stormInnerRadius) * stormInvThickness), 0.15);
                float eyeBreach = saturate(_SuperstormOuterSkirt.w);
                float broadPower = max(_SuperstormLighting0.w * 0.55, 1.2);
                float corePower = max(_SuperstormLighting0.w * 2.1, 4.0);
                float holeGlowR = max(_SuperstormParams1.x, 0.05) * lerp(0.55, 1.35, eyeBreach);
                o.stormBoltAndMisc = float4(rcp(max(boltH01, 0.05)), broadPower, corePower, rcp(max(holeGlowR, 0.02)));
                #endif
                return o;
            }

            
            float SampleSpatioTemporalBlueNoise(float2 pixelCoord)
            {
                // 严格 1:1 像素对齐采样蓝噪声，保留空间高频排斥特性，再用黄金比例做低差异时序偏移
                float2 blueNoiseUV = (floor(pixelCoord) + 0.5) * _BlueNoise_TexelSize.xy;
                float blueNoise = _BlueNoise.SampleLevel(sampler_BlueNoise, blueNoiseUV, 0).r;
                return frac(blueNoise + _Randomness.x);
            }

            
            float CalculateLodMip(float distanceToCamera)
            {
                float distance01=saturate((distanceToCamera-3000.0)/(100000.0-3000.0));//三千米开始切换，十万米完成切换
                float maxLod=lerp(5.0,0.0,_LODDistance);//参数越大，远处使用的Mip越清晰
                return lerp(0.0,maxLod,distance01);
            }
            
            //射线与球相交 >> 给我一根射线和一个球，告诉我这根射线有没有碰到球；如果碰到了，第一次碰到的位置是 tNear，第二次碰到的位置是 tFar。
            bool RaySphere(float3 rayOrigin,float3 rayDirection,float3 sphereCenter,float sphereRadius,out float tNear,out float tFar)
            {
            float3 originToCenter=rayOrigin-sphereCenter;//球心指向射线起点
            float b=dot(originToCenter,rayDirection);//二次方程中的 b，描述起点相对球心与射线方向的关系
            float c=dot(originToCenter,originToCenter)-sphereRadius*sphereRadius;//起点到球心距离²-球半径²
            float discriminant=b*b-c;//判断射线到底有0个、1个还是2个球面交点
            if(discriminant<0.0)
            {
            tNear=0.0;
            tFar=0.0;
            return false;//没有交点
            }
            float sqrtDiscriminant=sqrt(discriminant);
            tNear=-b-sqrtDiscriminant;//较近的球面交点
            tFar=-b+sqrtDiscriminant;//较远的球面交点
            return true;
            }
            
            //HG 相位函数 >> 根据“观察方向和光照方向的夹角”，算当前这个方向上光的散射强度。g 决定这种方向性有多强
            float HenyeyGreensteinPhase(float cosTheta,float g)
            {
                const float cloudPI=3.14159265;//这个是归一化项。 
                float g2=g*g;//g 越接近 1，前向散射越集中。
                float denominator=max(1.0+g2-2.0*g*cosTheta,0.0001);
                return (1.0-g2)/(4.0*cloudPI*denominator*sqrt(denominator)); // denom * sqrt(denom) === pow(denom, 1.5)
            }
            
           float CalculateIndirectScattering(float lightOpticalDepth,float adaptiveFalloff,float indirectScale,float ambientFloorVal)
            {
                // 复用已计算的 lightOpticalDepth 与顶点预计算倍率，消除循环内重复 log/smoothstep
                float multiScatterBase=1.0-exp(-lightOpticalDepth*0.5);
                float multiScatterFalloff=exp(-lightOpticalDepth*adaptiveFalloff);
                float indirectScattering=multiScatterBase*multiScatterFalloff*indirectScale;
                float ambientFloor=ambientFloorVal*(1.0-exp(-lightOpticalDepth*0.1));
                return indirectScattering+ambientFloor;
            }
           
float CalculateDirectScattering(float lightOpticalDepth,float directBaseFactor,float powderWeight,float sunAlignWeight,float silverWeightedIntensity)
{
    float adjustedLightTransmittance = exp(-pow(max(lightOpticalDepth,0.0),1.05));
    float powder = 1.0 - exp(-lightOpticalDepth * 2.0);
    float powderTerm = lerp(1.0,lerp(powder,1.0,sunAlignWeight),powderWeight);
    float baseScattering = adjustedLightTransmittance * powderTerm * directBaseFactor;
    float silverEdgeMask = smoothstep(0.1,0.7,adjustedLightTransmittance);
    return baseScattering * (1.0 + silverEdgeMask * silverWeightedIntensity);
}

            
            //根据观察方向与太阳方向夹角计算云的最终散射强度（支持普通云与风暴域分别传入边缘高光集中度）
            float CalculateCloudPhase(float cosTheta,float anisotropy,float edgeHighlight)
            {
                const float cloudPI=3.14159265;
                float forwardPhase=HenyeyGreensteinPhase(cosTheta,anisotropy);//根据太阳方向和观察方向夹角，算有多少光会朝相机散射。
                float isotropicPhase=1.0/(4.0*cloudPI);//各个方向均匀散射的基础部分
                // edgeHighlight 越大：光照越集中在太阳方向，其他方向的基础亮度越弱。
                float phase=lerp(isotropicPhase+forwardPhase,forwardPhase,saturate(edgeHighlight));
                float backLightMask=smoothstep(0.55,1.0,cosTheta);//观察方向越接近太阳方向，背光越明显
                phase *= lerp(1.0,2.0,backLightMask);//太阳附近再额外亮一倍
                return phase;
            }
            
            bool ResolveCloudSegmentPrecomp(float3 rayDirectionWS,float innerRadius,float outerRadius,float originY,float cOuter,float cInner,out float startDistance,out float endDistance)
            {
                startDistance=0.0;
                endDistance=0.0;
                // sphereCenter XZ 严格跟随相机，originToCenter=(0, originY, 0)，dot(o2c, dir) 退化为单次标量乘
                float b = originY * rayDirectionWS.y;
                float discOuter = b * b - cOuter;
                if (discOuter < 0.0) return false;
                float sqrtOuter = sqrt(discOuter);
                float outerNear = -b - sqrtOuter;
                float outerFar  = -b + sqrtOuter;
                if (outerFar <= 0.0) return false;

                float discInner = b * b - cInner;
                bool hitInner = discInner >= 0.0;
                float innerNear = 0.0, innerFar = 0.0;
                if (hitInner)
                {
                    float sqrtInner = sqrt(discInner);
                    innerNear = -b - sqrtInner;
                    innerFar  = -b + sqrtInner;
                }

                float cameraRadius = abs(originY);
                if (cameraRadius <= innerRadius)
                {
                    float radialDot = (originY >= 0.0) ? rayDirectionWS.y : -rayDirectionWS.y;
                    if (radialDot <= 0.0 || !hitInner) return false;
                    startDistance = max(innerFar, 0.0);
                    endDistance   = max(outerFar, 0.0);
                }
                else if (cameraRadius < outerRadius)
                {
                    startDistance = 0.0;
                    endDistance   = max(outerFar, 0.0);
                    if (hitInner && innerNear > 0.0) endDistance = min(endDistance, innerNear);
                }
                else
                {
                    startDistance = max(outerNear, 0.0);
                    endDistance   = max(outerFar, 0.0);
                    if (hitInner && innerNear > startDistance) endDistance = min(endDistance, innerNear);
                }
                return endDistance > startDistance;
            }

            
            //它会根据世界坐标产生稳定的 0～1 随机数，不会每帧变化。
            float HashPosition(float3 positionWS)
            {
                return frac(sin(dot(positionWS,float3(12.9898,78.233,37.719)))*43758.5453);
            }
            
           
// 普通云物理一致光学深度步进（晴空模式与开启超级风暴后的周边普通云共用，确保周边普通云 100% 保持立体层次）
float LightMarchNormalOpticalDepth(
    float3 positionWS,float3 lightDirectionWS,float3 sphereCenter,
    float innerRadius,float outerRadius,float invCloudThickness,
    float maxLightDistance,float cloudThickness,float lightPathScale,float lightAbsorption,
    float2 normalWindDir2D,float lodMip,float blueNoise01,float selfDensity)
{
    float densityScale = max(_CloudDensityScale.x, 0.0001);
    float densityPow = max(_CloudDensityScale.z, 0.0001);
    float stepMod = clamp(_CloudsLightingExtended.z, 0.006, 0.055);
    float baseLightStep = cloudThickness * stepMod * lightPathScale;
    float stepGrowth = 1.0, densityWeight = 1.0;
    float traveledDistance = 0.0, opticalDepth = 0.0, mipOffset = 0.0;
    const int lightSteps = 4;

    [loop] for(int lightStepIndex = 0;lightStepIndex < lightSteps;lightStepIndex++)
    {
        float remainingDistance = maxLightDistance - traveledDistance;
        if(remainingDistance <= 0.0) break;
        float lightStepLength = min(baseLightStep * stepGrowth,remainingDistance);
        float lightNoise = frac(blueNoise01 + (lightStepIndex + 1) * 0.61803398875);
        float jitter = (lightNoise - 0.5) * lightStepLength * 0.16;
        // 采样本段中点，让第 0 步贴近云表捕捉真实云瓣自阴影与沟壑明暗
        float sampleDistance = clamp(traveledDistance + lightStepLength * 0.5 + jitter,0.0,maxLightDistance);
        traveledDistance += lightStepLength;
        float3 lightPositionWS = positionWS + lightDirectionWS * sampleDistance;

        float stepMip = (lightStepIndex == 0) ? 0.0 : (mipOffset + 0.5);
        float lightDensity = SampleNormalCloudDensityFastPrecomp(lightPositionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,stepMip + lodMip);
        if (lightStepIndex == 0)
        {
            // 第 0 步融合带 3D 细节的局部 selfDensity，让云底起伏花菜团块产生自然立体明暗
            lightDensity = lerp(lightDensity, selfDensity, 0.42);
        }
        // 与主步进光学密度保持一致，避免低 density/高 smoothness 云体在光照步进中被放大 5~10 倍瞬间压死
        float lightOpticalDensity = pow(max(lightDensity * densityScale, 0.0), densityPow);
        opticalDepth += lightOpticalDensity * lightStepLength * densityWeight;
        mipOffset += 0.5 + lightDensity * 0.25;

        // 放宽早退与上限至 18.0，完整保留多重散射 exp(-lod * falloff) 在深厚云体内的层次渐变
        if(opticalDepth * lightAbsorption > 16.0) break;
        stepGrowth *= 2.25;
        densityWeight *= 0.50;
    }
    return min(opticalDepth * lightAbsorption, 18.0);
}

// 直接返回吸收后的光学深度 lightOpticalDepth（消除循环内 exp 与返回后 -log 互相抵消，100% 数学等价）
float LightMarchOpticalDepth(
    float3 positionWS,float3 lightDirectionWS,float3 radialUp,float3 sphereCenter,
    float innerRadius,float outerRadius,float invCloudThickness,float lightAbsorption,
    float2 normalWindDir2D,
    #if defined(SUPERSTORM_ENABLED)
    float2 stormWindDir2D,float stormRadius,float invStormRadius,float stormBlend,float stormMaxR,float inflowShift,float noiseWorldScale,float stormDistStepXZ,float stormLocalMask,
    #endif
    float lodMip,float blueNoise01,float selfDensity,float cloudPhase,bool allowNearSample)
{
    //--------------------确定太阳光采样范围--------------------
    float lightOuterRadius = outerRadius;
    float lightCloudThickness = max(outerRadius - innerRadius, 1.0);
    #if defined(SUPERSTORM_ENABLED)
    if (stormLocalMask > 0.005 && _SuperstormHeightParams.w > 0.5)
    {
        lightOuterRadius = max(outerRadius, _CloudsParameter.w + _SuperstormHeightParams.y);
        lightCloudThickness = max(_SuperstormHeightParams.y - _SuperstormHeightParams.x, 1.0);
    }
    #endif
    float lightNear,lightFar;
    bool hitOuter = RaySphere(positionWS,lightDirectionWS,sphereCenter,lightOuterRadius,lightNear,lightFar);
    if(!hitOuter || lightFar <= 0.0) return 0.0;
    float maxLightDistance = lightFar;
    float cloudThickness = lightCloudThickness;

    //--------------------根据太阳高度确定基础步长（复用主循环已计算的 radialUp）--------------------
    float sunHeight = saturate(dot(lightDirectionWS,radialUp));
    float lightPathScale = lerp(1.35,0.8,sunHeight);
    #if defined(SUPERSTORM_ENABLED)
    // 风暴域外的周边普通云直接走物理一致的普通云光照步进，彻底隔离风暴 9.21 截断与暗化，且省去 6 环密度采样
    if (stormLocalMask <= 0.005)
    {
        if (_SuperstormSkipNormal > 0.5) return 0.0;
        return LightMarchNormalOpticalDepth(
            positionWS,lightDirectionWS,sphereCenter,
            innerRadius,outerRadius,invCloudThickness,
            maxLightDistance,cloudThickness,lightPathScale,lightAbsorption,
            normalWindDir2D,lodMip,blueNoise01,selfDensity);
    }
    float baseLightStep = cloudThickness * 0.03 * lightPathScale;
    // 迭代 0..2 走远段 1..3，迭代 3 条件补采近段 0；合并为唯一 SampleCloudDensityFastPrecomp 调用点
    const float4 segStarts = float4(1.0,2.7,10.503,0.0);
    const float4 segSpans = float4(1.7,7.803,22.55067,1.0);
    const float4 segFractions = float4(1.0,0.42,0.68,1.0);
    const float4 segDensityWeights = float4(0.980815 / 1.7,1.90554 / 7.803,1.83312 / 22.55067,1.0);
    const float4 segNoiseIndices = float4(2.0,3.0,4.0,1.0);
    float stormRadiusInv = rcp(max(_SuperstormParams0.z,1.0));
    float seamlessAtten = saturate(_SuperstormSeamlessParams.x);
    float attenExtent = lerp(lerp(1.0, max(stormMaxR, 1.25), saturate(_SuperstormSeamlessParams.w)), 0.82, seamlessAtten);
    float invAttenRad = stormRadiusInv * rcp(attenExtent);
    float effStormAttenBoost = max(_SuperstormLighting0.x,0.0) * lerp(1.0, 0.30, seamlessAtten);
    float opticalDepth = 0.0, mipOffset = 0.5;
    bool nearEvaluated = false;

    [loop] for(int lightStepIndex = 0;lightStepIndex < 4;lightStepIndex++)
    {
        if (!allowNearSample && lightStepIndex >= 2) break; // 前方已 88% 遮挡的深层云步长只跑 2 步粗光影，零肉眼差异
        bool isNearStep = (lightStepIndex == 3);
        float directLightPotential = 0.0;
        if (isNearStep)
        {
            directLightPotential = exp(-opticalDepth * lightAbsorption) * cloudPhase;
            if (!allowNearSample || directLightPotential <= 0.20) break;
        }
        float segStartDist = baseLightStep * segStarts[lightStepIndex];
        float remainingDistance = maxLightDistance - segStartDist;
        if (remainingDistance <= 0.0) continue;

        float lightStepLength = min(baseLightStep * segSpans[lightStepIndex],remainingDistance);
        float lightNoise = frac(blueNoise01 + segNoiseIndices[lightStepIndex] * 0.61803398875);
        float jitter = (lightNoise - 0.5) * lightStepLength * 0.16;
        float sampleDistance = clamp(segStartDist + segFractions[lightStepIndex] * lightStepLength + jitter,0.0,maxLightDistance);
        float3 lightPositionWS = positionWS + lightDirectionWS * sampleDistance;

        float stormDistXZ = length(lightPositionWS.xz - _SuperstormParams0.xy);
        float stormProx = saturate(1.0 - stormDistXZ * invAttenRad);
        float stormDensityScale = lerp(1.0,1.0 + effStormAttenBoost * pow(stormProx,0.65),stormBlend);
        float opticalWeight = stormDensityScale * lightStepLength * segDensityWeights[lightStepIndex];

        float stepMip = isNearStep ? 0.0 : mipOffset;
        float lightDensity = SampleCloudDensityFastPrecomp(
            lightPositionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,
            stormWindDir2D,stormRadius,invStormRadius,stormBlend,stormMaxR,inflowShift,noiseWorldScale,isNearStep,
            stepMip,lodMip);
        if (isNearStep)
        {
            float nearDensity = lerp(selfDensity * 0.27,lightDensity,smoothstep(0.20,0.30,directLightPotential));
            opticalDepth += nearDensity * opticalWeight;
            nearEvaluated = true;
            break;
        }
        opticalDepth += lightDensity * opticalWeight;
        mipOffset += 0.5 + lightDensity * 0.25;
        if (opticalDepth * lightAbsorption > 4.60517019) break; // 等价于 exp(-opticalDepth * lightAbsorption) < 0.01
    }

    if (!nearEvaluated)
    {
        // 复用主循环已算出的 stormDistStepXZ 与外提常量，零重复 length/除法
        float nearStepLength = min(baseLightStep,maxLightDistance);
        float nearStormProx = saturate(1.0 - stormDistStepXZ * invAttenRad);
        float nearScale = lerp(1.0,1.0 + effStormAttenBoost * pow(nearStormProx,0.65),stormBlend);
        opticalDepth += selfDensity * 0.27 * nearScale * nearStepLength;
    }
    return min(opticalDepth * lightAbsorption, 9.21034037); // 严格等价于 -log(max(exp(-x), 0.0001))
    #else
    return LightMarchNormalOpticalDepth(
        positionWS,lightDirectionWS,sphereCenter,
        innerRadius,outerRadius,invCloudThickness,
        maxLightDistance,cloudThickness,lightPathScale,lightAbsorption,
        normalWindDir2D,lodMip,blueNoise01,selfDensity);
    #endif
}

           float4 RaymarchCloud(float3 rayOriginWS,float3 rayDirectionWS,float3 sphereCenter,
                float startDistance,float endDistance,float blueNoise01,Varyings i)
            {
                float innerRadius = i.cloudShellData.x;
                float outerRadius = i.cloudShellData.y;
                float invCloudThickness = i.cloudShellData.w;
                float3 lightDirectionWS = i.lightDirAndHorizon.xyz;
                float4 lightingPrecomp = i.lightingPrecomp;
                float2 normalWindDir2D = i.cloudWindAndPhase.xy;
                float powderWeight = i.cloudWindAndPhase.z;
                float anisotropy = i.cloudWindAndPhase.w;
                float invDetailTexelWorld = i.cloudRayPrecomp.w;
                float densityPow = max(_CloudDensityScale.z, 0.0001);
                float lightAbsorption = max(_CloudsLightingExtended.w, 0.0001);
                float invCloudDistScale = rcp(max(_CloudDistanceScale, 1.0));
                float jitterAmp = saturate(_BlueNoiseIntensity * 0.5);

                bool detailedSampling=false;//false:便宜探测 true:完整密度采样
                int zeroDensityCount=0;//连续多少次没有采到云
                int primarySteps = max((int)_Steps.x,1);
                float segmentLength = endDistance - startDistance;
                #if defined(SUPERSTORM_ENABLED)
                float2 stormCenterXZ = _SuperstormParams0.xy;
                float2 stormOffsetXZ = i.stormGeomPrecomp.xy;
                float stormRadius = max(_SuperstormParams0.z, 100.0);
                float invStormRadius = i.stormGeomPrecomp.z;
                float stormBlend = saturate(_SuperstormParams0.w);
                float stormMaxRNorm = max(_SuperstormOuterSkirt.z, 1.25);
                float invTargetStepLen = i.stormGeomPrecomp.w;
                float seamlessRay = saturate(_SuperstormSeamlessParams.x);
                float whiteRimSuppress = saturate(_SuperstormSeamlessParams.w);
                float stormMaskInner = lerp(max(0.72, stormMaxRNorm * 0.88), 0.54, seamlessRay);
                float stormMaskOuter = lerp(stormMaxRNorm * 1.06, 0.92, seamlessRay);
                float2 stormWindDir2D = i.stormWindAndScale.xy;
                float inflowShift = i.stormWindAndScale.z;
                float noiseWorldScale = i.stormWindAndScale.w;
                float droopH = i.stormUndersideAndDroop.w;
                float3 stormCoreLightWS = i.stormCoreAndProbe.xyz;
                float undersideProbeDistance = i.stormCoreAndProbe.w;
                float3 undersideLightDir = i.stormUndersideAndDroop.xyz;

                float2 rayXZ = rayDirectionWS.xz;
                float nearestDistance = clamp(dot(stormOffsetXZ,rayXZ) / max(dot(rayXZ,rayXZ),0.000001),startDistance,endDistance);
                float nearestRadius = length(stormOffsetXZ - rayXZ * nearestDistance) / max(_SuperstormParams0.z,1.0);
                float stormRayWeight = 1.0 - smoothstep(0.80, stormMaxRNorm, nearestRadius);
                float adaptiveSteps = clamp(segmentLength * invTargetStepLen,(float)primarySteps,max((float)primarySteps,48.0));
                primarySteps = (int)ceil(lerp((float)primarySteps,adaptiveSteps,stormRayWeight)); // 斜穿风暴的长射线适度加密并限制上限，减少 GPU 线程束尾延迟
                #endif
                float stepLength = segmentLength / primarySteps;
                // 严格限制起点抖动在 [0, 1) * stepLength 内，消除 2 倍步长过冲与负偏移带来的剧烈噪点
                float currentDistance = startDistance + stepLength * lerp(0.5,blueNoise01,jitterAmp);
                // 按步长与高频 3D 细节体素比值做奈奎斯特抗混叠 Mip 偏置，根治超采样带宽的高频白点走样
                #if defined(SUPERSTORM_ENABLED)
                float detailMipBias = clamp(log2(max(stepLength * invDetailTexelWorld,1.0)) * 0.42,0.0,1.05);
                #else
                float detailMipBias = clamp(log2(max(stepLength * invDetailTexelWorld,1.0)) * 0.28,0.0,0.75);
                #endif
                float4 FinalColor=float4(0.0,0.0,0.0,1.0);//rgb存最终累积的云颜色，a存当前还剩多少透射率
                float glowAccum = 0.0;//通道 B 存超级风暴核心内发光 + 云内闪电能量（零额外 Raymarch，Slide 85 & 89）
                float weightedDistance=0.0;
                float distanceWeightSum=0.000001;//避免最终计算云距离时除以0
                // 逐射线常量光照项提到主循环外计算一次
                float cosTheta = dot(rayDirectionWS,lightDirectionWS);
                float cloudPhase = CalculateCloudPhase(cosTheta,anisotropy,_CloudsLighting.z);
                float sunAlignWeight = saturate(cosTheta * 0.5 + 0.5) * 0.45;
                float directBaseFactor = lerp(1.0,1.38,powderWeight) * cloudPhase * lightingPrecomp.w;
                float silverWeightedIntensity = (1.0 - smoothstep(0.97,0.998,cosTheta)) * lightingPrecomp.z;
                float stepExtinction = stepLength * _Extinction;
                #if defined(SUPERSTORM_ENABLED)
                float stormLightBlend = saturate(_SuperstormBaseLightingC.w);
                float stormHorizonFactor = i.lightDirAndHorizon.w;
                float stormAdaptiveFalloff = max(lerp(_SuperstormBaseLightingB.w * 1.5, _SuperstormBaseLightingB.w, stormHorizonFactor), 0.0001);
                float stormAdaptiveScattering = lerp(_SuperstormBaseLightingB.z * 4.0, _SuperstormBaseLightingB.z, stormHorizonFactor);
                float stormDirectScale = _SuperstormBaseLightingA.x * 5.0;
                float stormIndirectScale = stormAdaptiveScattering * (1.0 / (4.0 * 3.14159265)) * stormDirectScale;
                float stormSilverIntensity = _SuperstormBaseLightingA.y * lerp(2.0, 0.5, stormHorizonFactor);
                float stormSilverWeighted = (1.0 - smoothstep(0.97,0.998,cosTheta)) * stormSilverIntensity;
                float stormAnisotropy = clamp(0.9 - _SuperstormBaseLightingA.w, 0.0, 0.89);
                float stormCloudPhase = CalculateCloudPhase(cosTheta,stormAnisotropy,_SuperstormBaseLightingA.z);
                float stormPowderWeight = saturate(_SuperstormBaseLightingC.z) * 0.65;
                float stormDirectBaseFactor = lerp(1.0,1.38,stormPowderWeight) * stormCloudPhase * stormDirectScale;
                float stormStepExtinction = stepLength * _SuperstormBaseLightingB.y;
                float stormLightAbsorption = max(_SuperstormBaseLightingB.x, 0.0001);
                float stormAmbientFloor = _SuperstormBaseLightingC.x;
                float stormExposure = _SuperstormBaseLightingC.y;
                float invGlowRadXZ = i.stormGlowSetupA.x;
                float invGlowRadY = i.stormGlowSetupA.y;
                float invGlowH01 = i.stormGlowSetupA.z;
                float stormGlowRadiusXZ = i.stormGlowSetupA.w;
                float glowBroadPower = i.stormBoltAndMisc.y;
                float glowCorePower = i.stormBoltAndMisc.z;
                float eyeBreach = saturate(_SuperstormOuterSkirt.w);
                float glowCompress = lerp(1.15, 0.35, eyeBreach);
                float invBoltRadXZ = i.stormBreachAndBoltA.z;
                float invBoltRadY = i.stormBreachAndBoltA.w;
                float invBoltH01 = i.stormBoltAndMisc.x;
                float breachLightActive = _SuperstormBreachLight0.w;
                float3 breachLightWS = i.stormBreachPosAndProbe.xyz;
                float breachProbeDist = i.stormBreachPosAndProbe.w;
                float invBreachRadXZ = i.stormBreachAndBoltA.x;
                float invBreachRadY = i.stormBreachAndBoltA.y;
                float topApertureR = max(_SuperstormParams1.x, 0.08) * 1.18;
                float coreGlowBreachDim = lerp(1.0, 0.32, saturate(breachLightActive * 0.65));
                float stormInnerRadius = _SuperstormHeightParams.w > 0.5 ? (_CloudsParameter.w + _SuperstormHeightParams.x) : innerRadius;
                float stormInvThickness = _SuperstormHeightParams.w > 0.5 ? _SuperstormHeightParams.z : invCloudThickness;
                float stormDensMul = max(_CloudDensityScale.x * 3.0, 1.25);
                float stormDensPow = min(max(_CloudDensityScale.z, 0.5), 1.0);
                // 保持内环洞壁完整实体密度与立体光照（让虚拟灯表层卷边高光满血锁住），仅靠 stormMaskInner->Outer 在外圈顺滑归并回普通云
                float stormOptDensScale = 0.35;
                float stormLightMaskScale = stormLightBlend;
                float outerRimEnd = max(stormMaxRNorm * 0.92, 1.12);
                float safeSilverFloor = silverWeightedIntensity * 0.35;
                float undersideCap = lerp(0.38, 0.055, eyeBreach);
                float undersideCreviceScale = lerp(1.08, 0.58, eyeBreach);
                #endif
                
                //开始循环
                [loop]for(int stepIndex=0;stepIndex<primarySteps;stepIndex++)
                {
                    if(currentDistance>=endDistance) break;
                    float3 positionWS=rayOriginWS+rayDirectionWS*currentDistance;//当前采样点
                    float lodMip=CalculateLodMip(currentDistance);
                    bool frontVisible = FinalColor.a > 0.12; // 88% 已不透明的厚云内部跳过不可见高频细节与额外近段/侧向采样（0 改变云形）
                    float3 sampleCenterOffset = positionWS - sphereCenter;
                    float sampleDistToCenter = length(sampleCenterOffset);
                    #if defined(SUPERSTORM_ENABLED)
                    float2 stepRelXZ = positionWS.xz - stormCenterXZ;
                    float stormDistStepXZ = length(stepRelXZ);
                    float stepRNorm = stormDistStepXZ * invStormRadius;
                    float density = 0.0;
                    int densityPasses = detailedSampling ? 1 : 2; // 共享完整密度调用，找到云时回退一步再采细节。
                    [loop] for (int densityPass = 0; densityPass < densityPasses; densityPass++)
                    {
                        density = SampleCloudDensityPrecomp(
                            positionWS,sphereCenter,sampleDistToCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,currentDistance,
                            stormWindDir2D,stepRelXZ,stormDistStepXZ,stepRNorm,stormRadius,stormBlend,stormMaxRNorm,inflowShift,noiseWorldScale,droopH,
                            0.0,lodMip,detailedSampling && frontVisible,detailMipBias);
                        if (detailedSampling || density <= 0.0001) break;
                        detailedSampling = true;
                        zeroDensityCount = 0;
                        currentDistance = max(currentDistance - stepLength,startDistance);
                        positionWS = rayOriginWS + rayDirectionWS * currentDistance;
                        lodMip = CalculateLodMip(currentDistance);
                        sampleCenterOffset = positionWS - sphereCenter;
                        sampleDistToCenter = length(sampleCenterOffset);
                        stepRelXZ = positionWS.xz - stormCenterXZ;
                        stormDistStepXZ = length(stepRelXZ);
                        stepRNorm = stormDistStepXZ * invStormRadius;
                    }
                    if (!detailedSampling)
                    {
                        currentDistance += stepLength * 2;
                        continue;
                    }
                    #else
                    if(!detailedSampling)//如果是false进入便宜检测模式
                    {
                        //只采基础噪声，不计算Detail和Curl
                        float cheapDensity=SampleNormalCloudDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,lodMip);
                        if(cheapDensity<=0.0001)
                        {
                            currentDistance+=stepLength * 2;//空区域一次跨过两步
                            continue;
                        }
                        detailedSampling=true;//发现云，切换到完整采样并立刻回退一步采样边界，不白耗一次主循环
                        zeroDensityCount=0;
                        currentDistance=max(currentDistance-stepLength,startDistance);
                        positionWS=rayOriginWS+rayDirectionWS*currentDistance;
                        lodMip=CalculateLodMip(currentDistance);
                        sampleCenterOffset = positionWS - sphereCenter;
                        sampleDistToCenter = length(sampleCenterOffset);
                    }
                    //完整计算基础噪声、Detail和Curl（深层 88% 遮挡后自动跳过 Detail/Curl）
                    float density=SampleCloudDensityPrecomp(positionWS,sphereCenter,sampleDistToCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,currentDistance,0.0,lodMip,frontVisible,detailMipBias);
                    #endif
                    if(density<=0.0001)
                    {
                        zeroDensityCount++;
                        if(zeroDensityCount>=8)
                        {
                            detailedSampling=false;//连续八次没有云，重新进入便宜探测模式
                            zeroDensityCount=0;
                        }
                        currentDistance+=stepLength;
                        continue;
                    }
                    //循环结束
                    zeroDensityCount=0;
                    float opticalDensity=pow(max(density*_CloudDensityScale.x,0.0),densityPow);
                    float stepExtUsed = stepExtinction;
                    float stepAbsorption = lightAbsorption;
                    float stepCloudPhase = cloudPhase;
                    float stepDirectBase = directBaseFactor;
                    float stepPowderWeight = powderWeight;
                    float stepSilverWeighted = silverWeightedIntensity;
                    float stepAdaptiveFalloff = lightingPrecomp.x;
                    float stepIndirectScale = lightingPrecomp.y;
                    float stepAmbientFloor = _CloudsMultiScattering.z;
                    float stepExposure = _CloudsMultiScattering.w;
                    #if defined(SUPERSTORM_ENABLED)
                    // 复用已算出的 stepRNorm 与外提常量，按风暴范围平滑归并至统一普通云密度与光照公式
                    float stormLocalMask = smoothstep(stormMaskOuter, stormMaskInner, stepRNorm) * stormBlend;
                    if (stormLocalMask > 0.001)
                    {
                        float stormOpticalDensity = pow(max(density * stormDensMul, 0.0), stormDensPow);
                        opticalDensity = lerp(opticalDensity, stormOpticalDensity, stormLocalMask * stormOptDensScale);
                    }
                    float stormLightMask = stormLocalMask * stormLightMaskScale;
                    if (stormLightMask > 0.001)
                    {
                        // 全局去白边：风暴最外沿薄云皮抑制高倍太阳银边与直射过曝，彻底消除外轮廓刺眼白线
                        float outerRimBand = smoothstep(0.66, outerRimEnd, stepRNorm);
                        float thinCloudRim = 1.0 - smoothstep(0.03, 0.25, density);
                        float rimCalm = 1.0 - saturate(outerRimBand * (0.72 + 0.28 * thinCloudRim)) * whiteRimSuppress;
                        float safeStormDirectBase = lerp(directBaseFactor, stormDirectBaseFactor, rimCalm);
                        float safeStormSilver = lerp(safeSilverFloor, stormSilverWeighted, rimCalm * rimCalm);
                        stepExtUsed = lerp(stepExtinction, stormStepExtinction, stormLightMask);
                        stepAbsorption = lerp(lightAbsorption, stormLightAbsorption, stormLightMask);
                        stepCloudPhase = lerp(cloudPhase, stormCloudPhase, stormLightMask);
                        stepDirectBase = lerp(directBaseFactor, safeStormDirectBase, stormLightMask);
                        stepPowderWeight = lerp(powderWeight, stormPowderWeight, stormLightMask);
                        stepSilverWeighted = lerp(silverWeightedIntensity, safeStormSilver, stormLightMask);
                        stepAdaptiveFalloff = lerp(lightingPrecomp.x, stormAdaptiveFalloff, stormLightMask);
                        stepIndirectScale = lerp(lightingPrecomp.y, stormIndirectScale, stormLightMask);
                        stepAmbientFloor = lerp(_CloudsMultiScattering.z, stormAmbientFloor, stormLightMask);
                        stepExposure = lerp(_CloudsMultiScattering.w, stormExposure, stormLightMask);
                    }
                    #endif
                    float transmittance=exp(-opticalDensity*stepExtUsed);
                    float3 sampleRadialUp = sampleCenterOffset / max(sampleDistToCenter, 1.0);
                    float lightOpticalDepth=LightMarchOpticalDepth(
                        positionWS,lightDirectionWS,sampleRadialUp,sphereCenter,
                        innerRadius,outerRadius,invCloudThickness,stepAbsorption,normalWindDir2D,
                        #if defined(SUPERSTORM_ENABLED)
                        stormWindDir2D,stormRadius,invStormRadius,stormBlend,stormMaxRNorm,inflowShift,noiseWorldScale,stormDistStepXZ,stormLocalMask,
                        #endif
                        lodMip,blueNoise01,density,stepCloudPhase,frontVisible);
                    float directScattering=CalculateDirectScattering(lightOpticalDepth,stepDirectBase,stepPowderWeight,sunAlignWeight,stepSilverWeighted);
                    float indirectScattering=CalculateIndirectScattering(lightOpticalDepth,stepAdaptiveFalloff,stepIndirectScale,stepAmbientFloor);
                    float totalScattering = max(0,(directScattering + indirectScattering) * stepExposure) ;
                    // 按本步真实不透明度贡献加权云距离，大幅稳定重投影深度，减少时间重投影闪烁噪点
                    float stepOpacity = (1.0-transmittance) * FinalColor.a;
                    float distanceWeight = stepOpacity + 0.00001;
                    weightedDistance += distanceWeight * currentDistance;
                    distanceWeightSum += distanceWeight;
                    #if defined(SUPERSTORM_ENABLED)
                    float sampleH01 = saturate((sampleDistToCenter - stormInnerRadius) * stormInvThickness);
                    // 侧向底面雕光探测仅作用于中下层风暴云壁（平滑淡出至云顶 h=0.78，跳过云顶区且不跑冗余普通云快路径）
                    float sideSculptWeight = stormLocalMask * (1.0 - smoothstep(0.62, 0.78, sampleH01));
                    if (sideSculptWeight > 0.01)
                    {
                        float creviceShadow = 0.55;
                        // 破云满开期底面人工补光已大幅收敛，跳过每步 2 次昂贵的侧向 3D 噪声探测（平滑过渡无跳变，直省 ~25% 射线步长开销）
                        if (eyeBreach < 0.92)
                        {
                            float sideDensity = 0.0, farSideDensity = 0.0;
                            int sideProbeCount = (FinalColor.a > 0.25 && eyeBreach < 0.35) ? 2 : 1;
                            [loop] for (int probe = 0; probe < sideProbeCount; probe++)
                            {
                                bool nearProbe = probe == 0;
                                float3 probePositionWS = positionWS + undersideLightDir * undersideProbeDistance * (nearProbe ? 1.0 : 2.2);
                                float2 probeRelXZ = probePositionWS.xz - stormCenterXZ;
                                float probeRNorm = length(probeRelXZ) * invStormRadius;
                                float probeDensity = 0.0;
                                if (probeRNorm < stormMaxRNorm)
                                {
                                    float probeStencil = 0.0;
                                    probeDensity = SampleSuperstormDensityFastPrecomp(probePositionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,stormWindDir2D,inflowShift,noiseWorldScale,(nearProbe ? 0.0 : 0.40) + lodMip,probeRelXZ,probeRNorm,stormRadius,stormBlend,true,probeStencil) * probeStencil;
                                }
                                if (nearProbe) sideDensity = probeDensity;
                                farSideDensity = probeDensity; // 单次探测时，用近侧密度估算远侧遮挡。
                            }
                            float lobeExpose = exp2(-sideDensity * 3.0 - farSideDensity * 3.8); // 两处密度一起估算侧向补光遮挡
                            float probedCrevice = lobeExpose * lerp(0.40,1.0,saturate(0.55 + (density - sideDensity) * 1.9));
                            creviceShadow = lerp(probedCrevice, 0.55, smoothstep(0.65, 0.92, eyeBreach));
                        }
                        // 仅对有体量的云瓣施加底面亮脊，避免零星极薄云屑在纯空气背景前爆出亮白麻点；
                        // 破云期(eyeBreach>0)压低朝下探测的底面补光，避免悬挑云台底部对着空洞空气爆出大片假白边
                        float bodyConfidence = smoothstep(0.04, 0.22, density);
                        float sculptedUnderside = lerp(0.011, undersideCap, creviceShadow) * lerp(0.75,1.25,sampleH01) * bodyConfidence;
                        totalScattering = lerp(totalScattering,totalScattering * lerp(0.26,undersideCreviceScale,creviceShadow) + sculptedUnderside,sideSculptWeight * lerp(0.35, 1.0, bodyConfidence));
                    }
                    float coreGlow = 0.0;
                    if (stormDistStepXZ < stormGlowRadiusXZ)
                    {
                        coreGlow = EvaluateSuperstormInternalLightInv(
                            positionWS, stormCoreLightWS, invGlowRadXZ, invGlowRadY,
                            sampleH01, invGlowH01, glowBroadPower, glowCorePower,
                            density, _SuperstormGlowParams.w) * _SuperstormGlowParams.z;
                        coreGlow = coreGlow * stormBlend / (1.0 + coreGlow * glowCompress); // 压缩常亮光源峰值，破洞时放宽上限让洞壁炽热发光
                    }
                    float breachVirtualGlow = 0.0;
                    if (breachLightActive > 0.001 || _SuperstormBreachLight2.y > 0.001)
                    {
                        float3 toBreachLight = breachLightWS - positionWS;
                        float3 breachDeltaNorm = float3(toBreachLight.x * invBreachRadXZ, toBreachLight.y * invBreachRadY, toBreachLight.z * invBreachRadXZ);
                        float breachDistSq = dot(breachDeltaNorm, breachDeltaNorm);
                        if (breachDistSq < 1.0)
                        {
                            float breachDist = sqrt(breachDistSq);
                            float radialFalloff = max(1.0 - breachDist, 0.0);
                            float nearWallFalloff = pow(radialFalloff, 1.25);
                            float rimFocus = pow(radialFalloff, 2.05);

                            // 1 步朝向洞心虚拟灯的自遮挡探测：面向洞心的云卷边爆亮金边，背向洞心的云肚自然压出深暗阴影
                            float3 toLightDir = toBreachLight * rsqrt(max(dot(toBreachLight, toBreachLight), 1.0));
                            float coreOccDensity = density * 0.70;
                            [branch] if (FinalColor.a >= 0.35 && density >= 0.03)
                            {
                                float3 coreProbePosWS = positionWS + toLightDir * breachProbeDist;
                                float2 coreProbeRelXZ = coreProbePosWS.xz - stormCenterXZ;
                                float coreProbeRNorm = length(coreProbeRelXZ) * invStormRadius;
                                if (coreProbeRNorm < stormMaxRNorm)
                                {
                                    float coreProbeStencil = 0.0;
                                    coreOccDensity = SampleSuperstormDensityFastPrecomp(coreProbePosWS, sphereCenter, innerRadius, outerRadius, invCloudThickness, stormWindDir2D, inflowShift, noiseWorldScale, lodMip + 0.35, coreProbeRelXZ, coreProbeRNorm, stormRadius, stormBlend, true, coreProbeStencil) * coreProbeStencil;
                                }
                                else
                                {
                                    coreOccDensity = 0.0;
                                }
                            }

                            float shadowScale = _SuperstormBreachLight2.x;
                            float directExpose = exp2(-coreOccDensity * shadowScale);
                            float edgeFacing = saturate(0.32 + (density - coreOccDensity) * 2.4);
                            float bodyMask = smoothstep(0.02, 0.16, density);
                            float viewPhase = lerp(0.78, 1.38, saturate(dot(rayDirectionWS, toLightDir) * 0.5 + 0.5));
                            // 1) 面向洞心的炽金卷边；2) 透入厚云壁内部的暖橙多重散射（Beer-Powder）；3) 最上圈高空内环螺旋边专属亮黄强高光
                            float breachRim = directExpose * directExpose * edgeFacing * bodyMask * rimFocus * _SuperstormBreachLight1.z * viewPhase;
                            float subTrans = exp2(-coreOccDensity * (shadowScale * 0.34));
                            float powderBoost = lerp(0.50, 1.18, 1.0 - exp(-density * 5.0));
                            float breachSub = subTrans * powderBoost * nearWallFalloff * _SuperstormBreachLight1.w;
                            // 顶环亮黄高光按水平径向紧贴内洞口 + 云层中上高度计算，不被 3D 高度差衰减，且独立响应「破云顶环亮黄高光强度」
                            float topRingH = smoothstep(0.36, 0.78, sampleH01);
                            float innerRingBand = 1.0 - smoothstep(topApertureR * 0.60, topApertureR * 1.32, stepRNorm);
                            float topLipExpose = exp2(-coreOccDensity * (shadowScale * 0.55));
                            float topLipMask = topRingH * innerRingBand * topLipExpose * smoothstep(0.010, 0.085, density);
                            float breachTopRim = topLipMask * _SuperstormBreachLight2.y * (0.85 + 0.45 * viewPhase) * 1.65;

                            breachVirtualGlow = ((breachRim + breachSub) * breachLightActive + breachTopRim) * stormBlend;
                        }
                        // 有定向自阴影破云虚拟灯接管照明时，适度收敛旧全向中心灯底光，拉出更干净的迎光亮金 vs 背光暗影反差
                        coreGlow *= coreGlowBreachDim;
                    }
                    float lightningGlow = 0.0;
                    if (_SuperstormLightning0.w > 0.001)
                    {
                        lightningGlow = EvaluateSuperstormInternalLightInv(
                            positionWS, _SuperstormLightning0.xyz, invBoltRadXZ, invBoltRadY,
                            sampleH01, invBoltH01, 1.2, 4.2,
                            density, _SuperstormGlowParams.w * 0.75) * _SuperstormLightning0.w * stormBlend;
                    }
                    glowAccum += stepOpacity * (coreGlow + breachVirtualGlow + lightningGlow);
                    #endif
                    FinalColor.rgb+=stepOpacity * totalScattering;
                    FinalColor.a *= transmittance;
                    if(FinalColor.a<0.035)
                    {
                        FinalColor.a = 0.0; // 厚云 96.5% 不透明时提前退出并封死残余透射，省去尾段无效步进
                        break;
                    }
                    currentDistance+=stepLength;
                }
                #if defined(SUPERSTORM_ENABLED)
                // 破云开洞期间：洞口无云处额外累加零采样的炽热核心大气光晕，让空洞中央像崩铁参考图一样金光洞开
                if (eyeBreach > 0.001 && FinalColor.a > 0.01)
                {
                    float coreDist01 = nearestRadius * i.stormBoltAndMisc.w;
                    float openCoreFlare = exp(-coreDist01 * coreDist01 * 2.8) * 1.65 + exp(-coreDist01 * 1.65) * 0.48;
                    glowAccum += FinalColor.a * openCoreFlare * eyeBreach * saturate(_SuperstormGlowParams.z * 0.055) * stormBlend;
                }
                #endif
                float cloudDistance=distanceWeightSum>0.0001?weightedDistance/distanceWeightSum:endDistance;//这条视线里所有云采样点，按照可见性加权以后得到的“代表距离”。
                float intensity = FinalColor.r;
                float alpha = 1.0-FinalColor.a;
                //R → intensity //G → cloudDistance //B → superstorm glow + lightning //A → alpha
                cloudDistance = clamp(cloudDistance,1.0,max(_CloudDistanceStorageLimit,65504.0));
                return float4(intensity,cloudDistance * invCloudDistScale,glowAccum,alpha); // 半精度缓冲的 G 通道按公里存储。
            }
            
            float4 Frag(Varyings i):SV_Target
            {
                // 复用顶点插值的世界空间射线，单次 rsqrt 同时完成归一化与 forwardFactor 还原
                float invRayLen = rsqrt(max(dot(i.rayWSAndViewZ.xyz, i.rayWSAndViewZ.xyz), 0.000001));
                float3 rayDirectionWS = i.rayWSAndViewZ.xyz * invRayLen;

                float3 rayOriginWS = _CameraPosition;//摄像机的位置
                // _CloudsParameter >> x:云底高度   y:云顶高度   z:1 / 云层厚度   w : 星球半径
                float3 sphereCenter = float3(rayOriginWS.x,-_CloudsParameter.w,rayOriginWS.z);//让球心 XZ 跟着 Camera
                float startDistance;
                float endDistance;
                float segmentOuterRadius = i.cloudShellData.y;
                #if defined(SUPERSTORM_ENABLED)
                if (_SuperstormHeightParams.w > 0.5)
                {
                    float stormOuterR = _CloudsParameter.w + _SuperstormHeightParams.y;
                    segmentOuterRadius = _SuperstormSkipNormal > 0.5 ? stormOuterR : max(segmentOuterRadius, stormOuterR);
                }
                #endif
                bool hitCloudLayer=ResolveCloudSegmentPrecomp(rayDirectionWS,i.cloudShellData.z,segmentOuterRadius,i.cloudRayPrecomp.x,i.cloudRayPrecomp.y,i.cloudRayPrecomp.z,startDistance,endDistance);
                if(!hitCloudLayer) return 0;
                endDistance = min(endDistance,_CloudsCoverageSettings.y);//不能超过最大云渲染距离
                [branch] if (_DepthTest > 0.5) // 关闭深度测试时直接跳过深度采样与 LinearEyeDepth
                {
                    float rawSceneDepth=_DownsampledDepth.SampleLevel(sampler_DownsampledDepth,i.uv,0).r;
                    #if UNITY_REVERSED_Z
                    bool isSky=rawSceneDepth<=0.000001;
                    #else
                    bool isSky=rawSceneDepth>=0.999999;
                    #endif
                    if (!isSky)
                    {
                        float sceneEyeDepth=LinearEyeDepth(rawSceneDepth,_ZBufferParams);
                        float forwardFactor=max(abs(i.rayWSAndViewZ.w * invRayLen),0.0001);
                        endDistance = min(endDistance,sceneEyeDepth/forwardFactor);
                    }
                }
                if (endDistance <= startDistance)
                    return 0;
                float2 blueNoisePixel = floor(i.positionHCS.xy) * _SubpixelBlueNoise.xy + _SubpixelBlueNoise.zw;
                float blueNoise01 = SampleSpatioTemporalBlueNoise(blueNoisePixel);
                return RaymarchCloud(rayOriginWS,rayDirectionWS,sphereCenter,startDistance,endDistance,blueNoise01,i);
            }
            ENDHLSL
        }
    }
}
