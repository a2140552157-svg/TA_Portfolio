#ifndef CLOUD_DENSITY_INCLUDED
#define CLOUD_DENSITY_INCLUDED
#include "SuperstormCommon.hlsl"
float GetVariableCloudHeight01(float3 positionWS,float distanceToCenter,float innerRadius,float outerRadius)
            {
                float bottomOffset=0.0;//初始化底部偏移
                #if defined(ENVIRO_VARIABLE_BOTTOM)
                float2 bottomNoiseUV=positionWS.xz*0.000025;//把uv大致转换到0到1之间
                float bottomNoise=_BottomsOffsetNoise.SampleLevel(sampler_BottomsOffsetNoise,bottomNoiseUV,0).r;//采样云底噪声
                bottomOffset=bottomNoise*1000.0;//得到0到1000米的云底偏移
                #endif
                float variableInnerRadius=innerRadius+bottomOffset;//在原有云底叠加偏移
                return saturate((distanceToCenter-variableInnerRadius)/max(outerRadius-variableInnerRadius,0.0001));//复用已计算的球心距离
            }
float4 GetWeather(float3 positionWS)
            {
                float2 weatherUV=positionWS.xz * 0.0000025;
                float4 weather=_WeatherMap.SampleLevel(sampler_WeatherMap,weatherUV,0);//WeatherMap始终固定采样Mip0
                return weather;
            }
float Remap0To1(float value,float oldMin,float oldMax)//原范围 oldMin ~ oldMax映射为0到1
            {
                return saturate((value-oldMin)/max(oldMax-oldMin,0.0001));
            }
float GetCloudHeight01(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius)
            {
                float distanceToCenter=length(positionWS-sphereCenter);//当前采样点距离星球球心多远
                float height01=saturate((distanceToCenter-innerRadius)/max(outerRadius-innerRadius,0.0001));//当前点处于云底0~云顶1的哪个高度
                return height01;
            }
float GradientStep(float height01,float4 gradient)
            {
                //x:Bottom Shape y:Mid Shape z:Top Shape w:Top Layer
                return smoothstep(gradient.x,gradient.y,height01)-smoothstep(gradient.z,gradient.w,height01);
            }
float4 GetHeightGradient(float cloudType)
            {
                const float4 stratoGradient=float4(0.02,0.14,0.22,0.36);//紧凑低积云，避免 0.0~0.15 超薄平层糊雾盖满蓝天
                const float4 cumulusGradient=float4(0.02,0.18,0.44,0.64);//中景饱满积云
                const float4 nimbusGradient=float4(0.0,0.08,0.75,0.98);//高耸积雨云塔
                float stratoWeight=1.0-saturate(cloudType*2.0);//0是低积云
                float cumulusWeight=1.0-abs(cloudType-0.5)*2.0;//0.5是积云
                float nimbusWeight=saturate(cloudType-0.5)*2.0;//1是积雨云
                //把三套 float4 高度参数，按照三个权重混合成一套新的 float4 gradient。
                return stratoGradient*stratoWeight+cumulusGradient*cumulusWeight+nimbusGradient*nimbusWeight;
            }
float CloudTypeShaping(float3 positionWS,float distanceToCenter,float innerRadius,float outerRadius,float cloudType)
            {
                //根据底部偏移计算出当前点在云层中的归一化值
                float variableHeight01=GetVariableCloudHeight01(positionWS,distanceToCenter,innerRadius,outerRadius);
                float4 gradient=GetHeightGradient(cloudType);//得到当前点是什么云
                return GradientStep(variableHeight01,gradient);//得到当前的云的遮罩,这个遮罩中间强,两头弱
            }
float CloudVerticalShaping(float height01,float bottomCtrl,float midCtrl,float topCtrl,float ramp)
            {
              
                float2 bottomRange=float2(-0.1,0.25);  //定义云底负责的高度范围，height01 越接近这个区域，bottom 权重越高
                float2 midRange=float2(0.20,0.45);   //定义云中部负责的高度范围
                float2 topRange=float2(0.40,0.8);  //定义云顶部负责的高度范围
                //第一个 smoothstep 负责让权重从 0 升到 1，第二个反向 smoothstep 负责让权重从 1 降到 0
                //两者相乘后得到一个只在云底区域生效的山包形权重，ramp 控制这个区域向上延伸的宽度
                float bottom=smoothstep(bottomRange.x,bottomRange.y,height01)*(1.0-smoothstep(bottomRange.x+ramp,bottomRange.y+ramp,height01));
                float mid=smoothstep(midRange.x,midRange.y,height01)*(1.0-smoothstep(midRange.x+ramp,midRange.y+ramp,height01));//生成云中部的高度权重
                float top=smoothstep(topRange.x,topRange.y,height01)*(1.0-smoothstep(topRange.x+ramp,topRange.y+ramp,height01)); //生成云顶部的高度权重
                float invSum = rcp(bottom + mid + top + 0.00001); // 单次倒数替代三次除法
                bottom *= invSum;
                mid *= invSum;
                top *= invSum;
                //根据当前高度的 bottom/mid/top 权重，对三个控制参数进行加权混合
                float bias=bottomCtrl * bottom + midCtrl * mid + topCtrl*top;  //当前点靠近云底时主要受到 bottomCtrl 控制，靠近顶部时主要受到 topCtrl 控制
                //把 bias 转换为实际的密度倍率
                //bias=0 时 envelope=1，不改变原始密度
                //bias=1 时 envelope=1.5，密度增加 50%
                //bias=-1 时 envelope=0.5，密度降低 50%
                float envelope=1.0+bias*0.5;
                float bottomRound=1.0-exp(-height01*8.0);  //生成云底圆润遮罩 //height01=0 时结果为 0，向上移动后迅速接近 1，使云底从薄到厚逐渐出现
                //只在 bottom 权重较高的云底区域应用 bottomRound
                envelope*=lerp(1.0,bottomRound,0.9 * bottom);    //云中部和顶部 bottom 接近 0，因此 lerp 结果接近 1，不会受到影响
                //生成云顶圆润遮罩（严格限制权重在 [0,1]，杜绝负外插与硬切平）
                float topRound=1.0-exp(-(1.0-height01)*10.0); //1-height01 表示当前点距离云顶还有多少，越接近云顶结果越接近 0
                //只在 top 权重较高的顶部区域应用 topRound
                envelope*=lerp(1.0,topRound,saturate(top));
                if(height01>0.985f) envelope=0.0;
                return envelope;  //返回当前高度最终得到的云密度倍率
            }
float CloudTopLayer(float height01,float baseNoise,float topLayer)
            {
                const float topMin=0.90;
                const float topMax=0.94;
                float verticalFalloff=smoothstep(topMin,topMax,height01)-smoothstep(topMax,1.0,height01);
                return verticalFalloff*baseNoise*topLayer;
            }
float2 ComputeNormalWindDir2D()
{
    float2 windXZ = _CloudsWindDirection.xy;
    float windLenSq = dot(windXZ, windXZ);
    return windLenSq > 0.00000001 ? windXZ * rsqrt(windLenSq) : float2(0.0, 0.0);
}

float2 ComputeStormWindDir2D()
{
    float2 windXZ = _CloudsWindDirection.xy;
    float windLenSq = dot(windXZ, windXZ);
    return windLenSq > 0.00000001 ? windXZ * rsqrt(windLenSq) : float2(1.0, 0.0);
}

float SampleNormalCloudDensityPrecomp(float3 positionWS,float distanceToCenter,
    float innerRadius,float outerRadius,float invCloudThickness,float2 normalWindDir2D,
    float cameraDistance,float mipOffset,float lodMip,bool useDetailNoise,float detailMipBias)
            {
                if (distanceToCenter <= innerRadius || distanceToCenter >= outerRadius) return 0.0;
                float sampleMip = mipOffset + lodMip;
                float detailMip = sampleMip + detailMipBias;
                
                float baseFrequency=0.00001f;
                float baseNoiseScale = _CloudsNoiseSettings.x;
                float baseNoiseStrength = _CloudsNoiseSettings.z;
                float height01=saturate((distanceToCenter-innerRadius)*invCloudThickness);
                //复用已预计算的二维风向（消除每步重复 length + 除法）
                float3 windDirectionWS=float3(normalWindDir2D.x,0.0,normalWindDir2D.y);
                float3 animatedPositionWS=positionWS+float3(_CloudsWindDirection.z,0.0,_CloudsWindDirection.w);//zw:云层非缩放位置偏移
                animatedPositionWS+=windDirectionWS*height01*_WindShearStrength;//云层越高，沿风向偏移得越多
                
                float verticalStretch = _CloudsTowerSettings.y > 0.01 ? _CloudsTowerSettings.y : 1.0;
                float3 towerPosWS = float3(animatedPositionWS.x,animatedPositionWS.y * verticalStretch,animatedPositionWS.z);
                float3 noiseUV = towerPosWS * baseFrequency * baseNoiseScale;//纵向微拉长，让大花菜团块呈上升对流柱状堆叠
                //R = 最大尺度的主体云形 ,G = 次一级结构,B = 更小一级结构,A = 更小一级结构
                float4 baseNoise = _Noise.SampleLevel(sampler_Noise,noiseUV,sampleMip) * baseNoiseStrength;
                float lowFrequencyFBM = baseNoise.g*0.625+baseNoise.b*0.25+baseNoise.a*0.125;
                float erosionMin=-(1.0-lowFrequencyFBM)*_CloudsErosionIntensity.x;//x是基础云形保留强度，由C#使用1-基础侵蚀强度传入；x越大，GBA对R的填充塑形越强
                float baseCloud = Remap0To1(baseNoise.r,erosionMin,1);//让 GBA 去控制 R 怎样被重新塑形。
                float4 weather=GetWeather(positionWS);//获取云图 ,r表示覆盖率
                float verticalShape=  // 当前高度应该给原始云密度乘多少。
                    CloudVerticalShaping(height01,_CloudsShape1.x,_CloudsShape1.y,_CloudsShape1.z,_CloudsCoverageSettings.w);
                
                float shapedCloud = baseCloud * verticalShape;
                if (_CloudsCoverageSettings.z > 0.0001)
                {
                    float cloudTypeMask = CloudTypeShaping(positionWS,distanceToCenter,innerRadius,outerRadius,saturate(weather.g+0.05));//g表示cloudtype
                    shapedCloud *= lerp(1.0,cloudTypeMask,_CloudsCoverageSettings.z);//控制云类型高度塑形对基础云的影响强度，0=不使用，1=完全使用
                }
                if (abs(_CloudsShape1.w) > 0.0001 && height01 > 0.899)
                    shapedCloud += CloudTopLayer(height01,baseCloud,_CloudsShape1.w);//额外往云顶部添加一层东西。

                // 高耸积雨云纵深塑形：强度为 0 时直接跳过 sin 与多层 smoothstep
                float towerStrength = max(_CloudsTowerSettings.x,0.0);
                float towerCore = 0.0;
                float baseThreshold = saturate(1.0 - weather.r);
                if (towerStrength > 0.0001)
                {
                    float anvilSpread = saturate(_CloudsTowerSettings.z);
                    float hasCloudMass = smoothstep(0.36,0.72,weather.r);
                    towerCore = smoothstep(0.38,0.84,weather.g) * hasCloudMass;
                    float midBell = sin(saturate((height01 - 0.10) / 0.76) * 3.14159265);
                    float clearSkyCleanup = (1.0 - hasCloudMass) * 0.22 * saturate(towerStrength);
                    float midColumnShape = midBell * lerp(0.16,-0.12,towerCore) * towerStrength;
                    float anvilCrown = smoothstep(0.60,0.84,height01) * (1.0 - smoothstep(0.86,0.985,height01)) * towerCore * anvilSpread * 0.22 * towerStrength;
                    baseThreshold = saturate(1.0 - weather.r + clearSkyCleanup + midColumnShape - anvilCrown);
                }
                // 全程平滑过渡高空卷云裁剪阈值（彻底根除 if 硬分支在云顶层切出空心气泡环的 Bug）
                float topSheetBlend = height01 > 0.899 ? smoothstep(0.90,0.96,height01) * (1.0 - towerCore) * saturate(_CloudsShape1.w) : 0.0;
                float coverageThreshold = lerp(baseThreshold,saturate(1.0 - weather.b),topSheetBlend);
                float density=Remap0To1(shapedCloud,coverageThreshold,1.0);//让shapedCloud进行不同程度的裁剪
                if (useDetailNoise && density > 0.0001)
                {
                    float detailNoiseScale=_CloudsNoiseSettings.y;//细节噪声缩放
                    float detailNoiseStrength=_CloudsNoiseSettings.w;//细节噪声强度
                    float3 detailUV=animatedPositionWS*baseFrequency*detailNoiseScale;
                    //curl（复用主循环已知相机距离或延迟求距）
                    float distanceToCamera = cameraDistance >= 0.0 ? cameraDistance : distance(positionWS,_CameraPosition);
                    float curlFade=saturate(1.0-distanceToCamera*(1.0/30000.0));//Curl只在距离相机三万米内逐渐生效
                    float curlMip=detailMipBias*0.5;
                    float2 curlXZ=_CurlNoise.SampleLevel(sampler_CurlNoise,detailUV.xz*3.0,curlMip).rb;//从XZ平面采样一次Curl
                    float2 curlXY=_CurlNoise.SampleLevel(sampler_CurlNoise,detailUV.xy*3.0,curlMip).rb;//从XY平面再采样一次Curl
                    float2 curl=pow(saturate(lerp(curlXZ,curlXY,0.5)),0.15);//混合两个方向，减弱单一平面投影的痕迹
                    // 中上部塔云大幅收敛卷曲扭动，保持饱满圆润的雕塑花菜块面，避免顶部被扯成碎棉絮
                    float heightCurl = saturate(pow(1.0-height01,lerp(0.5,1.45,saturate(towerStrength))));
                    float curlStrength=_CloudsLightingExtended.y*curlFade*heightCurl;
                    curl*=curlStrength;
                    detailUV.xz+=curl;//横向扭曲细节噪声坐标
                    detailUV.y+=curl.y*0.5;//垂直方向只使用一半扰动，避免云层上下变化过强
                    detailUV.y+=_CloudsAnimation.z;//让细节噪声产生垂直方向的流动
                    // float3 detailNoise = SAMPLE_TEXTURE3D_LOD(_DetailNoise,sampler_DetailNoise,detailUV,0);
                    float3 detailNoise=_DetailNoise.SampleLevel(sampler_DetailNoise,detailUV,detailMip).rgb * detailNoiseStrength;
                    float highFrequencyFBM=detailNoise.r*0.625+detailNoise.g*0.25+detailNoise.b*0.125;
                    float invertedNoise=1.0-highFrequencyFBM;
                    float heightBlend=saturate(height01*10.0);
                    float detailErosionNoise=lerp(highFrequencyFBM,invertedNoise,heightBlend);
                    float detailErosionThreshold = saturate(detailErosionNoise * _CloudsErosionIntensity.y);//侵蚀的强度
                    float erodedDensity = Remap0To1(density,detailErosionThreshold,1);
                    // 当 verticalShape > 1 把厚云核心饱和顶死 1.0 时，Remap0To1(1.0, E, 1.0) ≡ 1.0 会把内部 3D 细节完全抹平；
                    // 本函数仅服务普通云（不影响风暴本体），仅在厚云高密度核心区（>0.55）保留内部细节起伏与宏观花菜层次，100% 保持当前云形轮廓
                    float coreSat = smoothstep(0.55, 1.0, density);
                    float macroRelief = lerp(0.58, 1.0, saturate((baseCloud - 0.32) / 0.68));
                    float detailCarve = saturate(density - detailErosionThreshold * 0.46 * coreSat);
                    density = min(erodedDensity, detailCarve) * lerp(1.0, macroRelief, smoothstep(0.72, 1.0, density));
                }
                // 高空 0.90+ 平滑过渡，不再硬跳变，同时保证高耸积雨云塔顶饱满厚实
                float topAtten = lerp(1.0,lerp(0.25,1.0,towerCore * saturate(towerStrength)),smoothstep(0.88,0.95,height01));
                density *= topAtten;
                // 清掉晴空云缝间极稀薄（0.001~0.04）的糊状雾气残留，让蓝天通透干净、云缘清晰利落
                density *= smoothstep(0.015,0.085,density);
                return density;
            }

float SampleNormalCloudDensity(float3 positionWS,float3 sphereCenter,
    float innerRadius,float outerRadius,float mipOffset,float lodMip,bool useDetailNoise,float detailMipBias)
            {
                float distanceToCenter = length(positionWS - sphereCenter);
                float invCloudThickness = rcp(max(outerRadius - innerRadius,0.0001));
                return SampleNormalCloudDensityPrecomp(positionWS,distanceToCenter,innerRadius,outerRadius,invCloudThickness,ComputeNormalWindDir2D(),-1.0,mipOffset,lodMip,useDetailNoise,detailMipBias);
            }

//--------------------普通云基础密度--------------------
float SampleNormalCloudDensityFastPrecomp(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float invCloudThickness,float2 normalWindDir2D,float sampleMip)
{
    float distanceToCenter = length(positionWS - sphereCenter);
    if (distanceToCenter <= innerRadius || distanceToCenter >= outerRadius) return 0.0;
    float height01 = saturate((distanceToCenter - innerRadius) * invCloudThickness);
    float3 windDirectionWS = float3(normalWindDir2D.x,0.0,normalWindDir2D.y);
    float3 animatedPositionWS = positionWS + float3(_CloudsWindDirection.z,0.0,_CloudsWindDirection.w);
    animatedPositionWS += windDirectionWS * height01 * _WindShearStrength;
    float verticalStretch = _CloudsTowerSettings.y > 0.01 ? _CloudsTowerSettings.y : 1.0;
    float3 noiseUV = float3(animatedPositionWS.x,animatedPositionWS.y * verticalStretch,animatedPositionWS.z) * 0.00001 * _CloudsNoiseSettings.x;
    float4 baseNoise = _Noise.SampleLevel(sampler_Noise,noiseUV,sampleMip) * _CloudsNoiseSettings.z;
    float lowFrequencyFBM = baseNoise.g * 0.625 + baseNoise.b * 0.25 + baseNoise.a * 0.125;
    float baseCloud = Remap0To1(baseNoise.r,-(1.0 - lowFrequencyFBM) * _CloudsErosionIntensity.x,1.0);
    float4 weather = GetWeather(positionWS);
    float verticalShape = CloudVerticalShaping(height01,_CloudsShape1.x,_CloudsShape1.y,_CloudsShape1.z,_CloudsCoverageSettings.w);
    float shapedCloud = baseCloud * verticalShape;
    if (_CloudsCoverageSettings.z > 0.0001)
        shapedCloud *= lerp(1.0,CloudTypeShaping(positionWS,distanceToCenter,innerRadius,outerRadius,saturate(weather.g + 0.05)),_CloudsCoverageSettings.z);
    if (abs(_CloudsShape1.w) > 0.0001 && height01 > 0.899)
        shapedCloud += CloudTopLayer(height01,baseCloud,_CloudsShape1.w);
    float towerStrength = max(_CloudsTowerSettings.x,0.0);
    float towerCore = 0.0;
    float baseThreshold = saturate(1.0 - weather.r);
    if (towerStrength > 0.0001)
    {
        float anvilSpread = saturate(_CloudsTowerSettings.z);
        float hasCloudMass = smoothstep(0.36,0.72,weather.r);
        towerCore = smoothstep(0.38,0.84,weather.g) * hasCloudMass;
        float midBell = sin(saturate((height01 - 0.10) / 0.76) * 3.14159265);
        float clearSkyCleanup = (1.0 - hasCloudMass) * 0.22 * saturate(towerStrength);
        float midColumnShape = midBell * lerp(0.16,-0.12,towerCore) * towerStrength;
        float anvilCrown = smoothstep(0.60,0.84,height01) * (1.0 - smoothstep(0.86,0.985,height01)) * towerCore * anvilSpread * 0.22 * towerStrength;
        baseThreshold = saturate(1.0 - weather.r + clearSkyCleanup + midColumnShape - anvilCrown);
    }
    float topSheetBlend = height01 > 0.899 ? smoothstep(0.90,0.96,height01) * (1.0 - towerCore) * saturate(_CloudsShape1.w) : 0.0;
    float coverageThreshold = lerp(baseThreshold,saturate(1.0 - weather.b),topSheetBlend);
    float density = Remap0To1(shapedCloud,coverageThreshold,1.0);
    // 保留普通云厚云核心宏观团块密度起伏，无论是否开启风暴，周边普通云光照步进都不会采到一整片死平 1.0（0 处恒为 0，不改云形）
    float macroRelief = lerp(0.55, 1.0, saturate((baseCloud - 0.32) / 0.68));
    density *= lerp(1.0, macroRelief, smoothstep(0.72, 1.0, density));
    float topAtten = lerp(1.0,lerp(0.25,1.0,towerCore * saturate(towerStrength)),smoothstep(0.88,0.95,height01));
    density *= topAtten;
    return density * smoothstep(0.015,0.085,density);
}

float SampleNormalCloudDensityFast(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float sampleMip)
{
    return SampleNormalCloudDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,rcp(max(outerRadius - innerRadius,0.0001)),ComputeNormalWindDir2D(),sampleMip);
}

// 破云开洞立体塑形：用「4 圈无缝递进螺旋云台 + 低频平滑大云卷 + 柔和羽化边」替代直筒烟囱
// 仅在 eyeBreach > 0 时调用，常态未炸开紫旋涡零影响；所有角向相位系数均为整数，保证 360° 严格无缝
void ApplySuperstormBreachTerraces(
    inout float stormCoverage,
    inout float stormVerticalProfile,
    float rNorm,
    float stormH,
    float bandAngle,
    float eyeBaseR,
    float eyeBreach,
    float macroShape,
    float armWave,
    float lobeBody)
{
    float baseHoleR = eyeBaseR * lerp(0.42, 1.18, eyeBreach);
    // 正确穹顶漏斗趋势：拉大低层到高层的收窄跨度(1.26 -> 0.58)，给 4 圈递进螺旋云台留出充足径向展开空间
    float funnelTaper = lerp(1.26, 0.58, smoothstep(0.03, 0.95, stormH));

    // 1) 4 圈无缝螺旋云台（4*2PI = 25.132741，每圈约 4.8km 仍远厚于 ~367m 步长，不产生欠采样噪点；bandAngle 系数整数 -1，360° 零接缝）
    float tierPhase = stormH * 25.132741 - bandAngle + (macroShape - 0.5) * 0.75;
    float tierWave = 0.5 + 0.5 * sin(tierPhase - 0.55);
    float shelfMask = smoothstep(0.14, 0.86, tierWave);
    float undercutPush = (1.0 - shelfMask) * 0.26 * baseHoleR;

    // 2) 低频平滑大尺度 3D 螺旋云卷（大幅压低高频 lobeBody 边界拉扯，杜绝抠出孤立碎云渣触发亮点噪点）
    float heightTwist = stormH * 3.45 + (macroShape - 0.5) * 0.60;
    float primaryBillow = sin(2.0 * bandAngle + 2.0 * heightTwist + 0.55 * sin(bandAngle + heightTwist - stormH * 2.2));
    float secondaryBillow = cos(3.0 * bandAngle + 3.0 * heightTwist - stormH * 2.5 + (armWave - 0.5) * 1.00);
    float billowField = primaryBillow * 0.58 + secondaryBillow * 0.26 + (lobeBody - 0.5) * 0.20 + (macroShape - 0.5) * 0.25;
    float overhangAmp = lerp(0.13, 0.26, shelfMask) * baseHoleR * lerp(1.05, 0.68, stormH);

    // effectiveHoleR 变小 = 大云卷向洞心立体探出；变大 = 层间凹槽退缩露出后层亮云壁
    float effectiveHoleR = max(baseHoleR * funnelTaper + undercutPush - billowField * overhangAmp, baseHoleR * 0.40);

    // 3) 适度收紧层间羽化宽与凹槽透光，让 4 圈螺旋台阶层次分明不糊成一片，同时仍远大于步长防颗粒
    float edgeFeather = lerp(0.30, 0.21, shelfMask) * baseHoleR;
    float holeOpen = smoothstep(effectiveHoleR - edgeFeather, effectiveHoleR + edgeFeather * 1.15, rNorm);
    float overhangZone = smoothstep(effectiveHoleR - edgeFeather * 0.35, effectiveHoleR + edgeFeather * 1.25, rNorm)
                       * (1.0 - smoothstep(effectiveHoleR + edgeFeather * 1.25, effectiveHoleR + baseHoleR * 0.90, rNorm));
    float billowBoost = saturate(0.42 + billowField * 0.72) * shelfMask;
    float nearWallMask = 1.0 - smoothstep(baseHoleR * 1.15, baseHoleR * 2.35, rNorm);
    float cleftThin = lerp(0.68, 1.0, shelfMask);

    stormVerticalProfile *= lerp(1.0, lerp(1.0, cleftThin, nearWallMask), eyeBreach);
    stormCoverage = saturate(stormCoverage + overhangZone * billowBoost * 0.44 * eyeBreach)
                  * lerp(1.0, holeOpen, eyeBreach);
}

#if defined(SUPERSTORM_ENABLED)
float4 _SuperstormSpiralShape; // x 内圈缝宽，y 外圈缝宽，z 云带断续度，w 云块破碎度
float _SuperstormOuterCloudAmount;
float _SuperstormCoverageBias; // 独立风暴云覆盖率偏移（-0.6..0.6，0=默认，完全解耦普通云覆盖率）
float4 _SuperstormOuterSkirt; // x 外缘羽化云量，y 外缘扩散范围，z 最大风暴半径倍率，w 涡眼动态破洞强度(0..1)
float4 _SuperstormFlow; // x 累计向心采样距离（米），y 本帧向心距离，z 云带差速强度
float4 _SuperstormOuterFlow; // x 周围云转角，y 本帧转角，z 半径倍数，w 启用
float4 _SuperstormHeightParams; // x 风暴云底高度（米），y 风暴云顶高度（米），z 1/风暴云厚度，w 启用独立高度(1/0)
float4 _SuperstormSeamlessParams; // x Stage-2无缝融合(0..1)，y 外沿噪声侵蚀强度，z 高度对齐强度，w 全局去白边强度
float _SuperstormSkipNormal; // 1=仅计算超级风暴并完全跳过普通云采样（用于切场前仰视纯风暴镜头省开销）

void ResolveSuperstormShellRadii(float innerRadius, float outerRadius, float invCloudThickness,
    float rNorm, float seamlessHeightMerge,
    out float stormInnerRadius, out float stormOuterRadius, out float stormInvThickness)
{
    if (_SuperstormHeightParams.w > 0.5)
    {
        float rawStormInner = _CloudsParameter.w + _SuperstormHeightParams.x;
        float rawStormOuter = _CloudsParameter.w + _SuperstormHeightParams.y;
        if (seamlessHeightMerge > 0.001)
        {
            // Stage-2 无缝融合：内环火壁（rNorm <= 0.58）保住原本风暴高度与虚拟灯照亮空间，外圈（0.58 -> 1.10）平滑落回普通云壳海拔
            float heightMerge = smoothstep(0.58, 1.10, rNorm) * seamlessHeightMerge;
            stormInnerRadius = lerp(rawStormInner, innerRadius, heightMerge);
            stormOuterRadius = lerp(rawStormOuter, outerRadius, heightMerge);
            stormInvThickness = rcp(max(stormOuterRadius - stormInnerRadius, 1.0));
        }
        else
        {
            stormInnerRadius = rawStormInner;
            stormOuterRadius = rawStormOuter;
            stormInvThickness = _SuperstormHeightParams.z;
        }
    }
    else
    {
        stormInnerRadius = innerRadius;
        stormOuterRadius = outerRadius;
        stormInvThickness = invCloudThickness;
    }
}

struct SuperstormStepPrecomp
{
    float cloudThickness;
    float rawHeight01;
    float droopH;
    float eyeBaseR;
    float anvilStrength;
    float bottomRaggedness;
    float spiralArmContrast;
    float stormDistXZ;
    float baseAngle;
    float rSafe;
    float armPhase1;
    float armPhase2;
    float armPhase3;
    float macroAngleOffset;
    float noiseWorldScale;
    float spiralSkirt;
    float outerBreakupScale;
    float outerBoost;
    float spreadAdd;
    float stormMaxR;
    float edgePullFade;
    float eyeBreach;
    float seamless;
    float erosionCtrl;
    float2 stormWindDir2D;
    float cameraDistance;
    // 以下为延迟初始化的双环共享径向/外沿缓存（仅通过早退后算 1 次，第 2 环零开销复用）
    bool hasSeamlessEdgeSamples;
    float worldWeatherCov;
    float tearN2;
    bool hasLobeRadial;
    float pitMask;
    float spiralEnvelope;
    float lobeBaseMask;
    float flowAngle;
    float outerLobeTwist;
    float lobeFreqScale;
    float gapWidth;
    float skirtReliefFade;
    float eyeBowlWisps;
    float outerValleyFloor;
    float outerFillStrength;
    bool hasRingNoiseRadial;
    float breachHoleR;
    float breachWallFlow;
    float outerStreamMask;
    float radialFreqBoost;
    float innerPlusOuterSkew;
    float outerStreamTwist;
    float breachRadialTerm;
    float detailFreqBoost;
    float skirtErosion;
};

float SampleSuperstormRingNoise(
    float3 positionWS,
    float2 stormCenterXZ,
    float2 relXZ,
    float ringAngle,
    float rNorm,
    float stormH,
    float stormVerticalProfile,
    float stormCoverage,
    float undersideMask,
    float ringUpwardScale,
    float sampleMip,
    float detailMip,
    bool useDetailNoise,
    float detailMipBias,
    inout SuperstormStepPrecomp pre)
{
    const float baseFrequency = 0.00001;
    if (!pre.hasRingNoiseRadial)
    {
        pre.breachHoleR = pre.eyeBaseR * lerp(0.42, 1.18, pre.eyeBreach);
        pre.breachWallFlow = pre.eyeBreach * (1.0 - smoothstep(pre.breachHoleR * 0.95, pre.breachHoleR * 2.25, rNorm));
        pre.outerStreamMask = smoothstep(0.62, 1.18, rNorm);
        float outerSpread = min(max(rNorm - 0.46, 0.0), 0.42);
        float inv1Plus4R = rcp(1.0 + 4.0 * rNorm);
        float outerSpreadSq = outerSpread * outerSpread;
        pre.radialFreqBoost = (1.62 + 0.50 * inv1Plus4R + 0.78 * outerSpreadSq) * lerp(1.0, 0.72, pre.outerStreamMask) * lerp(1.0, 0.56, pre.breachWallFlow);
        float innerSkew = pow(max(saturate(1.0 - rNorm), 0.0001), 1.45) * 0.72;
        float outerSkew = -max(rNorm - 0.85, 0.0) * 1.15;
        pre.innerPlusOuterSkew = innerSkew + outerSkew;
        pre.outerStreamTwist = -pre.outerStreamMask * 1.45 * max(rNorm - 0.62, 0.0) * pre.spiralArmContrast;
        pre.breachRadialTerm = -0.85 * saturate((rNorm - pre.breachHoleR * 0.60) / max(pre.breachHoleR, 0.10));
        pre.detailFreqBoost = (1.30 + 0.25 * inv1Plus4R + 0.48 * outerSpreadSq) * lerp(1.0, 0.82, pre.outerStreamMask) * lerp(1.0, 0.64, pre.breachWallFlow);
        pre.skirtErosion = smoothstep(0.36, 0.56, rNorm) * (1.0 - smoothstep(0.87, 1.10, rNorm)) * pre.spiralArmContrast;
        pre.hasRingNoiseRadial = true;
    }

    float breachWallFlow = pre.breachWallFlow;
    float outerStreamMask = pre.outerStreamMask;
    float baseNoiseScale = _CloudsNoiseSettings.x * baseFrequency;
    float baseNoiseStrength = _CloudsNoiseSettings.z;
    float swirlTime = _SuperstormParams2.x;
    float skewStrength = _SuperstormParams2.z;
    float bottomRaggedness = pre.bottomRaggedness;

    float staticSkew = skewStrength * (pre.innerPlusOuterSkew + stormH * 0.18);
    // 破洞壁切向螺旋拉伸：顺着旋涡切线拉出流畅的云舒云卷弧线
    float breachSwirl = (-1.15 * (1.0 - stormH) + pre.breachRadialTerm) * breachWallFlow;
    float totalFlowTwist = pre.flowAngle + pre.outerStreamTwist + breachSwirl;
    // 合并 ringAngle 与流场偏转角为单次刚体旋转（数学严格等价，且跳过加减 stormCenterXZ）
    float2 rotatedRelXZ = SuperstormRotate2D(relXZ, ringAngle + staticSkew + totalFlowTwist);

    // 按环离散上升对流翻滚（环内 ∂Y/∂r = 0，长时间运行绝不产生时间×半径垂直剪切）
    float upwardRoll = swirlTime * _SuperstormParams2.y * ringUpwardScale;
    float stormPosY = positionWS.y - upwardRoll;

    // 顶部砧状云顺风拉丝剪切（复用预计算风向，零重复 length/div）
    float anvilMask = smoothstep(0.58, 0.88, stormH) * saturate(_SuperstormParams1.z);
    float2 windOffsetXZ = pre.stormWindDir2D * (stormH * _WindShearStrength * (0.25 + 1.05 * anvilMask));

    // 严格按 Horizon Slide 17 公式：remap(base_cloud * vert_profile_gradient, 1.0 - cloud_coverage, 1.0)
    float verticalStretch = lerp(1.05, 1.35, anvilMask) * lerp(1.0, 0.68, breachWallFlow);
    float2 stormLocalXZ = rotatedRelXZ + windOffsetXZ;
    // 3D 环面海浪式向内翻卷（Toroidal Roll）：让洞壁云团呈现向洞心卷曲的真实 3D 浪涌弧面
    if (breachWallFlow > 0.001)
    {
        float localLen = max(length(stormLocalXZ), 1.0);
        float2 radDir = stormLocalXZ / localLen;
        float rollAngle = (stormH * 1.45 - 0.35) * 3.14159265;
        float sRoll, cRoll;
        sincos(rollAngle, sRoll, cRoll);
        stormLocalXZ += radDir * (cRoll * 1450.0 * breachWallFlow);
        stormPosY += sRoll * 950.0 * breachWallFlow;
    }
    float2 baseXZ = stormLocalXZ * pre.radialFreqBoost + stormCenterXZ * 2.15;
    float3 baseUV = float3(baseXZ.x, stormPosY * verticalStretch * 2.15, baseXZ.y) * baseNoiseScale;
    float4 baseNoise = _Noise.SampleLevel(sampler_Noise, baseUV, sampleMip) * baseNoiseStrength;
    float lowFreqFBM = baseNoise.g * 0.625 + baseNoise.b * 0.25 + baseNoise.a * 0.125;
    float erosionKeep = max(_CloudsErosionIntensity.x, 0.48);
    float baseCloud = Remap0To1(baseNoise.r, -(1.0 - lowFreqFBM) * erosionKeep, 1.0);
    // 用 Worley 花菜次级结构调制凹凸层次，并与普通云 verticalShape (1.5~2.0) 保持一致量级
    float billowShape = baseCloud * lerp(0.75, 1.25, lowFreqFBM);
    float shaped = billowShape * (stormVerticalProfile * 1.85);
    float coverageThreshold = saturate(1.0 - stormCoverage);
    float density = Remap0To1(shaped, coverageThreshold, 1.0);

    if (useDetailNoise && density > 0.0001)
    {
        float detailNoiseScale = _CloudsNoiseSettings.y * baseFrequency;
        float detailNoiseStrength = _CloudsNoiseSettings.w;
        float detailUnwind = (pre.flowAngle + pre.outerStreamTwist) * lerp(0.72, 0.50, outerStreamMask) + breachSwirl * 0.25;
        float2 detailLocalXZ = SuperstormRotate2D(rotatedRelXZ, -detailUnwind) + windOffsetXZ; // 破洞壁细节保留 75% 切向螺旋流形，顺着大云卷甩出流畅丝带弧线
        float2 detailXZ = detailLocalXZ * pre.detailFreqBoost + stormCenterXZ * 1.55;
        float3 detailUV = float3(detailXZ.x, stormPosY * lerp(1.55, 1.12, breachWallFlow), detailXZ.y) * detailNoiseScale;

        // 破洞内壁用更宽舒的大尺度 Curl 湍流拉出丝带状卷曲云丝（直接复用主循环已知相机距离）
        float distanceToCamera = pre.cameraDistance >= 0.0 ? pre.cameraDistance : distance(positionWS, _CameraPosition);
        float curlFade = saturate(1.0 - distanceToCamera * (1.0 / 50000.0));
        float curlMip = detailMipBias * 0.5;
        float curlFreq = lerp(2.4, 1.15, breachWallFlow);
        float2 curlXZ = _CurlNoise.SampleLevel(sampler_CurlNoise, detailUV.xz * curlFreq, curlMip).rb;
        float2 curlXY = _CurlNoise.SampleLevel(sampler_CurlNoise, detailUV.xy * curlFreq, curlMip).rb;
        float2 curl = (lerp(curlXZ, curlXY, 0.5) * 2.0 - 1.0);
        float curlAmp = _CloudsLightingExtended.y * curlFade * lerp(0.03, 0.09, undersideMask * bottomRaggedness);
        curlAmp = lerp(curlAmp, max(curlAmp, 0.085 * curlFade), breachWallFlow);
        detailUV.xz += curl * curlAmp;
        detailUV.y += curl.y * curlAmp * 0.4 + _CloudsAnimation.z;

        float3 detailNoise = _DetailNoise.SampleLevel(sampler_DetailNoise, detailUV, detailMip).rgb * detailNoiseStrength;
        float highFreqFBM = detailNoise.r * 0.625 + detailNoise.g * 0.25 + detailNoise.b * 0.125;
        // 顶部与中段保留蓬松菜花 (1 - FBM)，最底层边缘混入撕裂卷须 (FBM)（Slide 54）
        float lowWisps = (1.0 - smoothstep(0.03, 0.25, stormH)) * pre.skirtErosion;
        float wispyWeight = saturate(undersideMask * ((1.0 - smoothstep(0.0, 0.22, stormH)) * bottomRaggedness * 0.70 + lowWisps * 0.34) + anvilMask * 0.28);
        float detailErosionNoise = lerp(1.0 - highFreqFBM, highFreqFBM, wispyWeight);
        // 仅在云表和缝隙强雕刻，保住实心云核不被掏空；破洞壁适度柔化高频啃蚀保持饱满云卷轮廓
        float edgeOnlyFactor = saturate(1.0 - density * 0.68);
        float detailErosionStrength = clamp(_CloudsErosionIntensity.y, 0.35, 0.85) * lerp(0.32, 0.70, edgeOnlyFactor) * lerp(0.38, 1.0, _SuperstormSpiralShape.w) * lerp(1.0, 0.72, breachWallFlow);
        // 破云薄雾边缘柔和收一点高频侵蚀，防止把低层前景云卷边缘啃成孤立盐粒碎点
        float thinRimCalm = lerp(1.0, smoothstep(0.08, 0.36, density), pre.eyeBreach * 0.65);
        float detailCut = saturate(detailErosionNoise * detailErosionStrength * (1.0 + lowWisps * edgeOnlyFactor * 0.24) * thinRimCalm);
        float undersideShell = undersideMask * (1.0 - smoothstep(0.14, 0.40, stormH)) * smoothstep(0.16, 0.52, density);
        density = Remap0To1(density - detailCut * undersideShell * 0.35, detailCut, 1.0); // 保住厚云底花菜立体感，杜绝双重硬切把薄云卷啃碎成麻点
    }

    // 清掉稀薄雾边，保留扎实锐利的花菜云廓
    density *= smoothstep(0.02, 0.11, density);
    return density;
}

float SampleSuperstormDensity(
    float3 positionWS,
    float2 relXZ,
    float ringAngle,
    float rNorm,
    float inflowShift,
    float ringUpwardScale,
    float stormBlend,
    float mipOffset,
    float lodMip,
    bool useDetailNoise,
    float detailMipBias,
    inout SuperstormStepPrecomp pre,
    out float stencilWeight,
    out float edgeMerge,
    out float2 edgeCloudOffsetXZ)
{
    float2 stormCenterXZ = _SuperstormParams0.xy;
    edgeCloudOffsetXZ = 0.0;

    float cloudThickness = pre.cloudThickness;
    float rawHeight01 = pre.rawHeight01;
    float eyeBaseR = pre.eyeBaseR;
    float droopH = pre.droopH;
    float anvilStrength = pre.anvilStrength;
    float bottomRaggedness = pre.bottomRaggedness;
    float spiralArmContrast = pre.spiralArmContrast;

    //--------------------随云体流动的覆盖率（复用环外预计算的 baseAngle 与 armPhase）--------------------
    float bandAngle = pre.stormDistXZ > 0.001 ? (pre.baseAngle + ringAngle) : 0.0;
    float armWave1 = sin(3.0 * bandAngle - pre.armPhase1);
    float armWave2 = cos(5.0 * bandAngle - pre.armPhase2);
    float armWave3 = sin(2.0 * bandAngle - pre.armPhase3);
    float armWave = saturate(0.5 + 0.28 * armWave1 + 0.16 * armWave2 + 0.14 * armWave3);

    // 合并 ringAngle 与 macroAngleOffset 为单次 2D 旋转（省去独立 advectedRelXZ 旋转）
    float2 macroRelXZ = SuperstormRotate2D(relXZ, ringAngle + pre.macroAngleOffset);
    float2 macroNoiseUV = (stormCenterXZ + macroRelXZ) * (0.000018 * pre.noiseWorldScale);
    float macroShape = _WeatherMap.SampleLevel(sampler_WeatherMap, macroNoiseUV, 0).a; // 采 A 通道纯 Worley 噪声，不受普通云覆盖率影响
    float spiralSkirt = pre.spiralSkirt;
    float skirtRidge = 0.0, skirtLip = 0.0, skirtRecess = 0.0, streamFilament = 1.0;
    if (spiralSkirt > 0.0001)
    {
        float skirtAngle = bandAngle - 5.6 * (rNorm + inflowShift - 0.48) + (macroShape - 0.5) * 1.25;
        float skirtWave = 0.5 + 0.5 * cos(2.0 * (skirtAngle + 2.65) + 0.65 * sin(3.0 * skirtAngle - 0.5));
        float skirtAsymmetry = 0.5 + 0.5 * cos(skirtAngle + 2.45);
        skirtRidge = smoothstep(0.16,0.82,skirtWave * lerp(0.61,1.12,skirtAsymmetry));
        float skirtRadiusOffset = rNorm - (0.48 + sin(skirtAngle + 2.85) * 0.065 + (macroShape - 0.5) * 0.13);
        skirtLip = (1.0 - smoothstep(0.014,0.102,abs(skirtRadiusOffset))) * skirtRidge;
        skirtRecess = smoothstep(0.035,0.105,skirtRadiusOffset) * (1.0 - smoothstep(0.143,0.242,skirtRadiusOffset));
        float outerStreamBands = 0.5 + 0.5 * sin(3.0 * skirtAngle - 2.8 * (max(rNorm - 0.72,0.0) + inflowShift) + (macroShape - 0.5) * 2.0);
        streamFilament = lerp(0.58,1.18,smoothstep(0.14,0.86,outerStreamBands)); // 外圈分层流形云丝
    }
    float radialBreakup = (macroShape - 0.5) * 0.32 + (armWave - 0.5) * 0.18 * spiralArmContrast;
    float ridgeWarp = (skirtRidge < 0.46) ? (0.46 - skirtRidge) * 0.10 : (0.46 - skirtRidge) * 0.32;
    float outerBreakup = radialBreakup * pre.outerBreakupScale;
    float warpedRNorm = max(rNorm + outerBreakup + ridgeWarp * spiralSkirt,0.0);
    float outerBoost = pre.outerBoost;
    float spreadAdd = pre.spreadAdd;
    float stencilOuterEnd = lerp(1.14,1.24,skirtRidge * spiralSkirt) + spreadAdd * 1.15;
    float stencilProfile = 1.0 - smoothstep(0.68,stencilOuterEnd,warpedRNorm);
    float outerHaloWeight = smoothstep(0.56,0.96,warpedRNorm) * (1.0 - smoothstep(0.95 + spreadAdd * 0.45,stencilOuterEnd + 0.08,warpedRNorm));
    float effectiveBlend = lerp(stormBlend,max(stormBlend,0.86),saturate(outerHaloWeight * outerBoost * 0.72));
    // 炸开后大幅拉宽外缘羽化带并用旋臂+天气噪声彻底打碎正圆硬边，平滑融进周边普通云
    float breachSoft = pre.eyeBreach;
    float seamless = pre.seamless;
    float erosionCtrl = pre.erosionCtrl;
    float outerEdgeNoise = (macroShape - 0.5) * 0.36 + (armWave - 0.5) * 0.24 + (skirtRidge - 0.5) * 0.20 * spiralSkirt;
    float multiEdgeNoise = outerEdgeNoise;
    // 仅在 rNorm > 0.35 的外沿区域才采样撕裂噪声，且将不依赖 ringAngle 的采样缓存到 pre 中供双环零开销复用
    if (seamless > 0.001 && rNorm > 0.35)
    {
        if (!pre.hasSeamlessEdgeSamples)
        {
            float2 worldXZ = stormCenterXZ + relXZ;
            pre.worldWeatherCov = _WeatherMap.SampleLevel(sampler_WeatherMap, worldXZ * 0.0000025, 0).r;
            pre.tearN2 = _WeatherMap.SampleLevel(sampler_WeatherMap, worldXZ * (0.000095 * pre.noiseWorldScale), 0).a;
            pre.hasSeamlessEdgeSamples = true;
        }
        // 复用已旋转的 macroRelXZ 省去独立 SuperstormRotate2D(sincos)
        float tearN1 = _WeatherMap.SampleLevel(sampler_WeatherMap, (stormCenterXZ + macroRelXZ) * (0.000042 * pre.noiseWorldScale), 0).a;
        multiEdgeNoise = (macroShape - 0.5) * 0.42
                       + (tearN1 - 0.5) * 0.48
                       + (pre.tearN2 - 0.5) * 0.30
                       + (armWave - 0.5) * 0.24
                       + (pre.worldWeatherCov - 0.45) * 0.46;
        warpedRNorm = max(rNorm + outerBreakup + ridgeWarp * spiralSkirt - multiEdgeNoise * (0.34 * erosionCtrl) * smoothstep(0.45, 0.95, rNorm), 0.0);
    }
    float softOuterLimit = 1.0;
    if (seamless < 0.999)
    {
        float softFadeSpan = lerp(0.26, 0.58, breachSoft);
        float noisyOuterR = rNorm + outerEdgeNoise * lerp(0.45, 1.0, breachSoft);
        softOuterLimit = 1.0 - smoothstep(pre.stormMaxR - softFadeSpan, pre.stormMaxR, noisyOuterR);
        softOuterLimit = lerp(softOuterLimit, softOuterLimit * softOuterLimit, breachSoft * 0.65);
    }
    if (seamless > 0.001)
    {
        float seamlessOuterEnd = 1.06 + spreadAdd * 0.85;
        float noisySeamlessR = rNorm - multiEdgeNoise * (0.48 * erosionCtrl);
        float seamlessOuterLimit = 1.0 - smoothstep(0.60, seamlessOuterEnd + 0.34, noisySeamlessR);
        softOuterLimit = seamless > 0.999 ? seamlessOuterLimit : lerp(softOuterLimit, seamlessOuterLimit, seamless);
    }
    float outerBoundarySafety = 1.0 - smoothstep(pre.stormMaxR - lerp(0.08, 0.14, seamless), pre.stormMaxR, rNorm);
    float combinedOuterLimit = min(softOuterLimit, outerBoundarySafety);
    stencilWeight = saturate(max(stencilProfile * effectiveBlend,outerHaloWeight * saturate(outerBoost * 0.60) * lerp(0.50,1.0,skirtRidge) * effectiveBlend) * combinedOuterLimit);
    edgeMerge = smoothstep(lerp(0.66, 0.52, seamless), lerp(1.06 + spreadAdd * 0.65, 1.38 + spreadAdd * 0.5, seamless), warpedRNorm); // 云带之间逐渐接回原有天气场
    float edgePull = edgeMerge * pre.edgePullFade;
    if (edgePull > 0.0)
        edgeCloudOffsetXZ = SuperstormRotate2D(relXZ * (1.0 + lerp(0.12,0.22,skirtRidge * spiralSkirt) * edgePull),-lerp(0.24,0.58,spiralSkirt) * edgePull) - relXZ; // 顺着旋涡切向把交界世界云弯成流形弧线
    if (stencilWeight <= 0.0001) return 0.0;

    //--------------------风暴云底形状（延迟缓存仅依赖 rNorm 的径向项，双环区免重算）--------------------
    if (!pre.hasLobeRadial)
    {
        float bowlRadius = max(eyeBaseR * 2.45, 0.16);
        pre.pitMask = pow(saturate(1.0 - rNorm / bowlRadius), 1.65);
        pre.spiralEnvelope = smoothstep(eyeBaseR * 0.25, eyeBaseR, rNorm) * (1.0 - smoothstep(0.58, 0.94, rNorm));
        pre.lobeBaseMask = smoothstep(0.02, 0.13, rNorm) * lerp(0.60, 1.0, bottomRaggedness);
        pre.flowAngle = -2.10 * spiralArmContrast * log((1.0 + 8.0 * rNorm) / 4.2);
        pre.outerLobeTwist = -smoothstep(0.62, 1.18, rNorm) * 0.95 * max(rNorm - 0.62, 0.0) * spiralArmContrast;
        float rimStretch = min(max(rNorm - 0.42, 0.0), 0.46);
        pre.lobeFreqScale = (1.0 + 0.72 * rimStretch * rimStretch) * lerp(0.55, 1.0, _SuperstormSpiralShape.w);
        pre.gapWidth = lerp(_SuperstormSpiralShape.x, _SuperstormSpiralShape.y, smoothstep(0.37, 0.56, rNorm));
        pre.skirtReliefFade = 1.0 - smoothstep(0.74, 1.12, rNorm);
        pre.eyeBowlWisps = lerp(0.82, 1.0, smoothstep(0.0, eyeBaseR * 1.45, rNorm));
        pre.outerValleyFloor = lerp(0.55, lerp(0.24, 0.62, saturate(outerBoost * 0.55)), smoothstep(0.76, 1.08 + spreadAdd * 0.5, rNorm));
        pre.outerFillStrength = saturate(_SuperstormOuterCloudAmount * 0.75 + outerBoost * 0.65);
        pre.hasLobeRadial = true;
    }

    float wallDroopProfile = smoothstep(eyeBaseR * 0.85,eyeBaseR * 2.1,warpedRNorm) * (1.0 - smoothstep(0.55,0.98,warpedRNorm));
    float bottomHeightOffset = -droopH * wallDroopProfile * (0.60 + 0.24 * armWave);
    float outerRim = smoothstep(0.52,0.88,warpedRNorm);
    float lobeMask = pre.lobeBaseMask * lerp(1.0,0.52,outerRim); // 外缘云瓣更短
    float stormTopH = lerp(0.84, 0.985, smoothstep(1.02, 0.30, warpedRNorm));
    float maxLobeDrop = 0.55 * lerp(0.31,0.20,outerRim) * lobeMask;
    float minPossibleBottom = max(bottomHeightOffset + pre.pitMask * 0.36 - 0.19 * pre.spiralEnvelope * spiralArmContrast - maxLobeDrop - 0.19 * spiralSkirt,-droopH);
    if (rawHeight01 <= minPossibleBottom || rawHeight01 >= stormTopH) return 0.0; // 严格保守包络剔除，跳过 3D lobeNoise 采样

    float lobeY = positionWS.y * 0.78 + (rawHeight01 - 0.22) * cloudThickness * outerRim * 0.40;
    float2 lobeXZ = stormCenterXZ + SuperstormRotate2D(macroRelXZ, pre.flowAngle * 0.65 + pre.outerLobeTwist) * pre.lobeFreqScale;
    float3 lobeUV = float3(lobeXZ.x,lobeY,lobeXZ.y) * (0.000125 * pre.noiseWorldScale);
    float4 lobeNoise = _Noise.SampleLevel(sampler_Noise,lobeUV,min(lodMip * 0.5,1.5));
    float lobeBody = smoothstep(0.047,0.123,dot(lobeNoise.rg,float2(0.62,0.38)));
    float spiralIrregularity = _SuperstormSpiralShape.z;
    float spiralWarp = spiralIrregularity * (6.0 * (armWave - 0.5) + 1.1 * (macroShape - 0.5)); // 相邻云带局部挤近或拉远
    float spiralPhase = 22.0 * eyeBaseR + 36.0 * (rNorm + inflowShift - eyeBaseR) - 2.0 * bandAngle + 2.6 * (macroShape - 0.5) + spiralWarp;
    float spiralWave = 0.5 + 0.5 * sin(spiralPhase);
    float gapThreshold = clamp(lerp(0.07,0.84,pre.gapWidth) + (0.47 - lobeBody) * spiralIrregularity * 0.50,0.04,0.91);
    float spiralLedge = (spiralWave - gapThreshold) / (gapThreshold + (1.0 - 2.0 * gapThreshold) * spiralWave); // 小于阈值是沟槽，两侧平滑过渡
    spiralLedge *= pre.spiralEnvelope * spiralArmContrast * (1.0 - 0.78 * spiralIrregularity * lobeBody); // 厚云瓣穿过并打断沟槽
    float lobeHeight = (lobeBody - 0.45) * lerp(0.31,0.20,outerRim) * lobeMask;
    float skirtRelief = (lerp(0.03,-0.045,skirtRidge) - skirtLip * 0.14 + skirtRecess * 0.02) * spiralSkirt * pre.skirtReliefFade;
    bottomHeightOffset = max(bottomHeightOffset + pre.pitMask * 0.36 - spiralLedge * 0.19 - lobeHeight + skirtRelief,-droopH); // 宽云带实际下沉，断口处云底抬高

    float stormH = (rawHeight01 - bottomHeightOffset) / max(stormTopH - bottomHeightOffset, 0.12);
    if (stormH <= 0.0 || stormH >= 1.0) return 0.0;

    // 3) 严格分离“垂直高度剖面”与“水平覆盖率”（Slide 17 & 52~54 & 72）
    float skirtRadius = lerp(1.02, 0.84, smoothstep(0.05, 0.48, stormH));
    float mesoRadial = 1.0 - smoothstep(skirtRadius * 0.48, skirtRadius, warpedRNorm);
    mesoRadial *= lerp(1.0,lerp(0.84,1.18,skirtRidge) - skirtRecess * 0.05,spiralSkirt);
    float bottomFadeSpan = lerp(0.06, 0.18, bottomRaggedness);
    float bottomGrad = smoothstep(0.0, bottomFadeSpan, stormH);
    float topGrad = 1.0 - smoothstep(0.72, 0.98, stormH);
    float mesoVertical = bottomGrad * topGrad;

    // Slide 72：翻转垂直剖面形成高空横向外展砧状云
    float flippedAnvilH = smoothstep(0.54, 0.76, stormH) * (1.0 - smoothstep(0.86, 0.99, stormH));
    float anvilRadial = 1.0 - smoothstep(0.38, 1.02, warpedRNorm);
    float anvilWeight = saturate(anvilRadial * anvilStrength);

    // 垂直高度剖面（只控上下形状，保持 0.85~1.0 饱满度）
    float stormVerticalProfile = saturate(max(mesoVertical, flippedAnvilH * saturate(anvilStrength)));
    // 水平覆盖率（控外圈破碎云瓣 + 螺旋旋臂深谷 + 中心凹碗云丝，只喂给 Remap 阈值）
    float undersideMask = 1.0 - smoothstep(0.15, 0.62, stormH);
    float skirtH = lerp(stormH,rawHeight01 + 0.04,outerRim * 0.72);
    float skirtFold = (0.53 - skirtRidge) * 0.18 + (lobeBody - 0.5) * 0.10;
    skirtH -= skirtFold * spiralSkirt; // 同一团云脊改变覆盖率，也改变云裙高度
    float lowerSkirt = smoothstep(lerp(0.04,0.02,spiralSkirt),0.12,skirtH) * (1.0 - smoothstep(0.24,0.38,skirtH));
    float upperH = skirtH - (0.45 - skirtRidge) * 0.11 * spiralSkirt;
    float upperSkirt = smoothstep(lerp(0.39,0.32,spiralSkirt),0.49,upperH) * (1.0 - smoothstep(0.56,lerp(0.68,0.78,spiralSkirt),upperH));
    float lowerSpread = 1.0 - smoothstep(lerp(0.96,0.86,spiralSkirt),lerp(1.16,1.18,spiralSkirt) + spreadAdd,warpedRNorm);
    float upperSpread = 1.0 - smoothstep(lerp(0.96,0.90,spiralSkirt),lerp(1.16,1.24,skirtRidge * spiralSkirt) + spreadAdd * 1.12,warpedRNorm);
    float skirtRim = lerp(outerRim,smoothstep(0.34,0.68,warpedRNorm),spiralSkirt);
    float skirtCoverage = skirtRim * max(lowerSpread * lowerSkirt * lerp(0.76,0.88,spiralSkirt),upperSpread * upperSkirt * lerp(0.64,0.84,spiralSkirt));
    float skirtCoverageScale = lerp(1.0,lerp(0.72,1.38,skirtRidge),spiralSkirt);
    float skirtLipCoverage = skirtLip * spiralSkirt * undersideMask * lerp(0.68,0.92,lobeBody);
    float baseStormCoverage = saturate(max(max(mesoRadial,anvilWeight * flippedAnvilH),skirtCoverage * skirtCoverageScale) + skirtLipCoverage * 0.44);
    float armMod = 1.0 + spiralLedge * undersideMask * 0.70; // 云脊同时提高覆盖率，沟槽保留薄云
    float lobeCoverage = lerp(0.60,1.38,lobeBody);
    float bodyProfile = 1.0 - smoothstep(0.45,0.87,stormH); // 云瓣的凸凹进入中层密度，云顶逐渐接回原剖面
    float stormCoverage = saturate(baseStormCoverage * armMod * pre.eyeBowlWisps * lerp(1.0,lobeCoverage,lobeMask * bodyProfile));
    float outerFillFade = lerp(1.0 - smoothstep(0.98,1.18 + spreadAdd,warpedRNorm),max(lowerSpread,upperSpread),spiralSkirt);
    float outerFillMask = smoothstep(0.44,lerp(0.76,0.70,spiralSkirt),warpedRNorm) * outerFillFade;
    float maxSkirtLU = max(lowerSkirt,upperSkirt);
    float outerFillShape = lerp(0.58,1.0,lobeBody) * lerp(0.55,1.0,maxSkirtLU);
    outerFillShape *= lerp(1.0,lerp(pre.outerValleyFloor,1.0,skirtRidge),spiralSkirt); // 中圈谷底保连贯，最外圈按外缘羽化云量铺展云絮
    stormCoverage = lerp(stormCoverage,1.0,pre.outerFillStrength * outerFillMask * outerFillShape);
    float outerPlume = outerHaloWeight * outerFillFade * lerp(0.45,1.0,lobeBody) * lerp(0.42,1.0,skirtRidge) * streamFilament * saturate(maxSkirtLU * 1.15 + 0.20 * (1.0 - smoothstep(0.42,0.76,stormH)));
    stormCoverage = saturate(max(stormCoverage,outerPlume * outerBoost * 0.82));
    stormCoverage = saturate(stormCoverage + _SuperstormCoverageBias * smoothstep(0.01, 0.14, stormCoverage));
    if (erosionCtrl > 0.001)
    {
        // 直接在 3D 覆盖率层面用多频噪声+实体云瓣啃碎风暴最外沿，长出参差立体的花菜云廓而非半透明圆盘羽化
        float outerErodeZone = smoothstep(0.56, 1.18, rNorm);
        float erodeField = saturate(0.50 + multiEdgeNoise * 0.85 + (lobeBody - 0.5) * 0.68);
        float erodeMask = smoothstep(lerp(0.06, 0.48, outerErodeZone), lerp(0.44, 0.90, outerErodeZone), erodeField);
        stormCoverage *= lerp(1.0, erodeMask, outerErodeZone * saturate(erosionCtrl));
    }
    if (pre.eyeBreach > 0.001)
    {
        ApplySuperstormBreachTerraces(stormCoverage, stormVerticalProfile, rNorm, stormH, bandAngle, eyeBaseR, pre.eyeBreach, macroShape, armWave, lobeBody);
    }
    if (stormVerticalProfile <= 0.001 || stormCoverage <= 0.01) return 0.0;

    float sampleMip = mipOffset + lodMip;
    float detailMip = sampleMip + detailMipBias;
    return SampleSuperstormRingNoise(positionWS,stormCenterXZ,relXZ,ringAngle,rNorm,stormH,stormVerticalProfile,stormCoverage,undersideMask,ringUpwardScale,sampleMip,detailMip,useDetailNoise,detailMipBias,pre);
}
//--------------------风暴云单环基础密度（复用预计算风向/倒数并合并刚体旋转）--------------------
float SampleSuperstormDensityFastPrecomp(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float invCloudThickness,float2 stormWindDir2D,float inflowShift,float noiseWorldScale,float sampleMip,float2 relXZ,float rNorm,float stormRadius,float stormBlend,out float stencilWeight)
{
    stencilWeight = 0.0;
    float seamless = saturate(_SuperstormSeamlessParams.x);
    float seamlessHeightMerge = saturate(_SuperstormSeamlessParams.z) * seamless;
    float stormInnerRadius, stormOuterRadius, stormInvThickness;
    ResolveSuperstormShellRadii(innerRadius, outerRadius, invCloudThickness, rNorm, seamlessHeightMerge, stormInnerRadius, stormOuterRadius, stormInvThickness);
    float cloudThickness = max(stormOuterRadius - stormInnerRadius,1.0);
    float rawHeight01 = (length(positionWS - sphereCenter) - stormInnerRadius) * stormInvThickness;
    float droopH = _SuperstormParams1.y * stormInvThickness * stormBlend;
    if (rawHeight01 < -droopH - 0.05 || rawHeight01 > 0.99) return 0.0; // 高度先于天气图和 3D 噪声剔除。
    float eyeBaseR = clamp(_SuperstormParams1.x,0.04,0.92);
    float eyeBreach = saturate(_SuperstormOuterSkirt.w);
    // 保守破云空洞几何早退：在 atan2 / WeatherMap / 3D lobeNoise 之前直接剔除洞心纯空气区
    if (eyeBreach > 0.995)
    {
        float baseHoleREarly = eyeBaseR * 1.18;
        float hUpper = saturate(rawHeight01 + droopH + 0.20);
        float minFunnel = lerp(1.26, 0.58, smoothstep(0.03, 0.95, hUpper));
        if (rNorm < max(baseHoleREarly * (minFunnel - 0.62), baseHoleREarly * 0.09)) return 0.0;
    }
    float rSafe = max(rNorm,0.0001);
    float logR = log2(rSafe);
    float rPow72 = exp2(logR * 0.72);
    float ringCoord = (rNorm >= 1.0) ? 5.0 : (rPow72 * 5.0); // 复用 exp2(logR*0.72) 消除重复 pow
    int fastIdx0 = 0, fastIdx1 = 0;
    float fastOverlap = GetSuperstormRingBlend(ringCoord,fastIdx0,fastIdx1);
    int ringIdx = (fastOverlap >= 0.5) ? fastIdx1 : fastIdx0; // 取消高频随机环哈希抖动，消除光照与侧向雕光白噪声斑点
    float ringSpeed = GetSuperstormRingSpeedByIndex(ringIdx,_SuperstormRingSpeedsA,_SuperstormRingSpeedsB);
    float bandSpeed = GetSuperstormBandSpeed(ringSpeed,_SuperstormRingSpeedsB.y,_SuperstormFlow.z);
    float ringAngle = _SuperstormParams2.x * bandSpeed;
    float2 stormCenterXZ = _SuperstormParams0.xy;
    float anvilStrength = max(_SuperstormParams1.z,0.0);
    float bottomRaggedness = saturate(_SuperstormParams1.w), spiralArmContrast = saturate(_SuperstormParams2.w);

    //--------------------旋臂和外圈轮廓（合并旋转角度，省去 advectedRelXZ 旋转）--------------------
    float bandAngle = rNorm * stormRadius > 0.001 ? (atan2(relXZ.y,relXZ.x) + ringAngle) : 0.0;
    float radiusTravel = inflowShift;
    float armWave1 = sin(3.0 * bandAngle - 7.8 * exp2(logR * 0.62) - 6.3 * radiusTravel);
    float armWave2 = cos(5.0 * bandAngle - 13.0 * exp2(logR * 0.54) - 9.1 * radiusTravel);
    float armWave3 = sin(2.0 * bandAngle - 4.5 * rPow72 - 4.0 * radiusTravel);
    float armWave = saturate(0.5 + 0.28 * armWave1 + 0.16 * armWave2 + 0.14 * armWave3);
    float2 macroRelXZ = SuperstormRotate2D(relXZ, ringAngle + 0.65 * (1.0 - rSafe));
    float2 macroNoiseUV = (stormCenterXZ + macroRelXZ) * (0.000018 * noiseWorldScale);
    float macroShape = _WeatherMap.SampleLevel(sampler_WeatherMap,macroNoiseUV,0).a; // 采 A 通道纯 Worley 噪声，不受普通云覆盖率影响
    float spiralSkirt = smoothstep(0.30,0.54,rNorm) * spiralArmContrast;
    float skirtRidge = 0.0, skirtLip = 0.0, skirtRecess = 0.0, streamFilament = 1.0;
    if (spiralSkirt > 0.0001)
    {
        float skirtAngle = bandAngle - 5.6 * (rNorm + inflowShift - 0.48) + (macroShape - 0.5) * 1.25;
        float skirtWave = 0.5 + 0.5 * cos(2.0 * (skirtAngle + 2.65) + 0.65 * sin(3.0 * skirtAngle - 0.5));
        float skirtAsymmetry = 0.5 + 0.5 * cos(skirtAngle + 2.45);
        skirtRidge = smoothstep(0.16,0.82,skirtWave * lerp(0.61,1.12,skirtAsymmetry));
        float skirtRadiusOffset = rNorm - (0.48 + sin(skirtAngle + 2.85) * 0.065 + (macroShape - 0.5) * 0.13);
        skirtLip = (1.0 - smoothstep(0.014,0.102,abs(skirtRadiusOffset))) * skirtRidge;
        skirtRecess = smoothstep(0.035,0.105,skirtRadiusOffset) * (1.0 - smoothstep(0.143,0.242,skirtRadiusOffset));
        float outerStreamBands = 0.5 + 0.5 * sin(3.0 * skirtAngle - 2.8 * (max(rNorm - 0.72,0.0) + inflowShift) + (macroShape - 0.5) * 2.0);
        streamFilament = lerp(0.58,1.18,smoothstep(0.14,0.86,outerStreamBands));
    }
    float radialBreakup = (macroShape - 0.5) * 0.32 + (armWave - 0.5) * 0.18 * spiralArmContrast;
    float ridgeWarp = (skirtRidge < 0.46) ? (0.46 - skirtRidge) * 0.10 : (0.46 - skirtRidge) * 0.32;
    float outerBreakup = radialBreakup * lerp(smoothstep(0.18,0.85,rNorm),1.35,smoothstep(0.62,1.02,rNorm));
    float warpedRNorm = max(rNorm + outerBreakup + ridgeWarp * spiralSkirt,0.0);
    float outerBoost = max(_SuperstormOuterSkirt.x,0.0);
    float spreadAdd = max(_SuperstormOuterSkirt.y,0.0) * 0.52;
    float stormMaxR = max(_SuperstormOuterSkirt.z,1.25);
    float erosionCtrl = max(_SuperstormSeamlessParams.y, 0.0) * seamless;
    float outerEdgeNoise = (macroShape - 0.5) * 0.36 + (armWave - 0.5) * 0.24 + (skirtRidge - 0.5) * 0.20 * spiralSkirt;
    float multiEdgeNoise = outerEdgeNoise;
    if (seamless > 0.001 && rNorm > 0.35)
    {
        float2 worldXZ = stormCenterXZ + relXZ;
        float worldWeatherCov = _WeatherMap.SampleLevel(sampler_WeatherMap, worldXZ * 0.0000025, 0).r;
        float tearN1 = _WeatherMap.SampleLevel(sampler_WeatherMap, (stormCenterXZ + macroRelXZ) * (0.000042 * noiseWorldScale), 0).a;
        float tearN2 = _WeatherMap.SampleLevel(sampler_WeatherMap, worldXZ * (0.000095 * noiseWorldScale), 0).a;
        multiEdgeNoise = (macroShape - 0.5) * 0.42
                       + (tearN1 - 0.5) * 0.48
                       + (tearN2 - 0.5) * 0.30
                       + (armWave - 0.5) * 0.24
                       + (worldWeatherCov - 0.45) * 0.46;
        warpedRNorm = max(rNorm + outerBreakup + ridgeWarp * spiralSkirt - multiEdgeNoise * (0.34 * erosionCtrl) * smoothstep(0.45, 0.95, rNorm), 0.0);
    }
    float softOuterLimit = 1.0;
    if (seamless < 0.999)
    {
        float softFadeSpan = lerp(0.26, 0.58, eyeBreach);
        float noisyOuterR = rNorm + outerEdgeNoise * lerp(0.45, 1.0, eyeBreach);
        softOuterLimit = 1.0 - smoothstep(stormMaxR - softFadeSpan, stormMaxR, noisyOuterR);
        softOuterLimit = lerp(softOuterLimit, softOuterLimit * softOuterLimit, eyeBreach * 0.65);
    }
    if (seamless > 0.001)
    {
        float seamlessOuterEnd = 1.06 + spreadAdd * 0.85;
        float noisySeamlessR = rNorm - multiEdgeNoise * (0.48 * erosionCtrl);
        float seamlessOuterLimit = 1.0 - smoothstep(0.60, seamlessOuterEnd + 0.34, noisySeamlessR);
        softOuterLimit = seamless > 0.999 ? seamlessOuterLimit : lerp(softOuterLimit, seamlessOuterLimit, seamless);
    }
    float outerLimit = min(softOuterLimit, 1.0 - smoothstep(stormMaxR - lerp(0.08, 0.14, seamless), stormMaxR, rNorm));
    float stencilOuterEnd = lerp(1.14,1.24,skirtRidge * spiralSkirt) + spreadAdd * 1.15;
    float stencilProfile = 1.0 - smoothstep(0.68,stencilOuterEnd,warpedRNorm);
    float outerHaloWeight = smoothstep(0.56,0.96,warpedRNorm) * (1.0 - smoothstep(0.95 + spreadAdd * 0.45,stencilOuterEnd + 0.08,warpedRNorm));
    float effectiveBlend = lerp(stormBlend,max(stormBlend,0.86),saturate(outerHaloWeight * outerBoost * 0.72));
    stencilWeight = saturate(max(stencilProfile * effectiveBlend,outerHaloWeight * saturate(outerBoost * 0.60) * lerp(0.50,1.0,skirtRidge) * effectiveBlend) * outerLimit);
    if (stencilWeight <= 0.0001) return 0.0;

    //--------------------漏斗云底与砧状云--------------------
    float wallDroopProfile = smoothstep(eyeBaseR * 0.85,eyeBaseR * 2.1,warpedRNorm) * (1.0 - smoothstep(0.55,0.98,warpedRNorm));
    float bottomHeightOffset = -droopH * wallDroopProfile * (0.60 + 0.24 * armWave);
    float pitMask = pow(saturate(1.0 - rNorm / max(eyeBaseR * 2.45,0.16)),1.65);
    float spiralEnvelope = smoothstep(eyeBaseR * 0.25,eyeBaseR,rNorm) * (1.0 - smoothstep(0.58,0.94,rNorm));
    float outerRim = smoothstep(0.52,0.88,warpedRNorm);
    float lobeMask = smoothstep(0.02,0.13,rNorm) * lerp(0.60,1.0,bottomRaggedness) * lerp(1.0,0.52,outerRim);
    float stormTopH = lerp(0.84,0.985,smoothstep(1.02,0.30,warpedRNorm));
    float maxLobeDrop = 0.55 * lerp(0.31,0.20,outerRim) * lobeMask;
    float minPossibleBottom = max(bottomHeightOffset + pitMask * 0.36 - 0.19 * spiralEnvelope * spiralArmContrast - maxLobeDrop - 0.19 * spiralSkirt,-droopH);
    if (rawHeight01 <= minPossibleBottom || rawHeight01 >= stormTopH) return 0.0;
    float flowAngle = -2.10 * spiralArmContrast * log((1.0 + 8.0 * rNorm) / 4.2);
    float outerLobeTwist = -smoothstep(0.62,1.18,rNorm) * 0.95 * max(rNorm - 0.62,0.0) * spiralArmContrast;
    float lobeY = positionWS.y * 0.78 + (rawHeight01 - 0.22) * cloudThickness * outerRim * 0.40;
    float rimStretch = min(max(rNorm - 0.42,0.0),0.46);
    float lobeFrequency = lerp(0.55,1.0,_SuperstormSpiralShape.w);
    float2 lobeXZ = stormCenterXZ + SuperstormRotate2D(macroRelXZ,flowAngle * 0.65 + outerLobeTwist) * ((1.0 + 0.72 * rimStretch * rimStretch) * lobeFrequency);
    float3 lobeUV = float3(lobeXZ.x,lobeY,lobeXZ.y) * (0.000125 * noiseWorldScale);
    float2 lobeNoise = _Noise.SampleLevel(sampler_Noise,lobeUV,min(sampleMip * 0.5 + 0.5,2.0)).rg;
    float lobeBody = smoothstep(0.047,0.123,dot(lobeNoise,float2(0.62,0.38)));
    float spiralIrregularity = _SuperstormSpiralShape.z;
    float spiralWarp = spiralIrregularity * (6.0 * (armWave - 0.5) + 1.1 * (macroShape - 0.5));
    float spiralPhase = 22.0 * eyeBaseR + 36.0 * (rNorm + inflowShift - eyeBaseR) - 2.0 * bandAngle + 2.6 * (macroShape - 0.5) + spiralWarp;
    float spiralWave = 0.5 + 0.5 * sin(spiralPhase);
    float gapWidth = lerp(_SuperstormSpiralShape.x,_SuperstormSpiralShape.y,smoothstep(0.37,0.56,rNorm));
    float gapThreshold = clamp(lerp(0.07,0.84,gapWidth) + (0.47 - lobeBody) * spiralIrregularity * 0.50,0.04,0.91);
    float spiralLedge = (spiralWave - gapThreshold) / (gapThreshold + (1.0 - 2.0 * gapThreshold) * spiralWave);
    spiralLedge *= spiralEnvelope * spiralArmContrast * (1.0 - 0.78 * spiralIrregularity * lobeBody);
    float lobeHeight = (lobeBody - 0.45) * lerp(0.31,0.20,outerRim) * lobeMask;
    float skirtRelief = (lerp(0.03,-0.045,skirtRidge) - skirtLip * 0.14 + skirtRecess * 0.02) * spiralSkirt * (1.0 - smoothstep(0.74,1.12,rNorm));
    bottomHeightOffset = max(bottomHeightOffset + pitMask * 0.36 - spiralLedge * 0.19 - lobeHeight + skirtRelief,-droopH);
    float stormH = (rawHeight01 - bottomHeightOffset) / max(stormTopH - bottomHeightOffset,0.12);
    if (stormH <= 0.0 || stormH >= 1.0) return 0.0;
    float skirtRadius = lerp(1.02,0.84,smoothstep(0.05,0.48,stormH));
    float mesoRadial = 1.0 - smoothstep(skirtRadius * 0.48,skirtRadius,warpedRNorm);
    mesoRadial *= lerp(1.0,lerp(0.84,1.18,skirtRidge) - skirtRecess * 0.05,spiralSkirt);
    float mesoVertical = smoothstep(0.0,lerp(0.06,0.18,bottomRaggedness),stormH) * (1.0 - smoothstep(0.72,0.98,stormH));
    float flippedAnvilH = smoothstep(0.54,0.76,stormH) * (1.0 - smoothstep(0.86,0.99,stormH));
    float anvilWeight = saturate((1.0 - smoothstep(0.38,1.02,warpedRNorm)) * anvilStrength);
    float stormVerticalProfile = saturate(max(mesoVertical,flippedAnvilH * saturate(anvilStrength)));
    float undersideMask = 1.0 - smoothstep(0.15,0.62,stormH);
    float skirtH = lerp(stormH,rawHeight01 + 0.04,outerRim * 0.72);
    skirtH -= ((0.53 - skirtRidge) * 0.18 + (lobeBody - 0.5) * 0.10) * spiralSkirt;
    float lowerSkirt = smoothstep(lerp(0.04,0.02,spiralSkirt),0.12,skirtH) * (1.0 - smoothstep(0.24,0.38,skirtH));
    float upperH = skirtH - (0.45 - skirtRidge) * 0.11 * spiralSkirt;
    float upperSkirt = smoothstep(lerp(0.39,0.32,spiralSkirt),0.49,upperH) * (1.0 - smoothstep(0.56,lerp(0.68,0.78,spiralSkirt),upperH));
    float lowerSpread = 1.0 - smoothstep(lerp(0.96,0.86,spiralSkirt),lerp(1.16,1.18,spiralSkirt) + spreadAdd,warpedRNorm);
    float upperSpread = 1.0 - smoothstep(lerp(0.96,0.90,spiralSkirt),lerp(1.16,1.24,skirtRidge * spiralSkirt) + spreadAdd * 1.12,warpedRNorm);
    float skirtRim = lerp(outerRim,smoothstep(0.34,0.68,warpedRNorm),spiralSkirt);
    float skirtCoverage = skirtRim * max(lowerSpread * lowerSkirt * lerp(0.76,0.88,spiralSkirt),upperSpread * upperSkirt * lerp(0.64,0.84,spiralSkirt));
    float skirtCoverageScale = lerp(1.0,lerp(0.72,1.38,skirtRidge),spiralSkirt);
    float skirtLipCoverage = skirtLip * spiralSkirt * undersideMask * lerp(0.68,0.92,lobeBody);
    float baseStormCoverage = saturate(max(max(mesoRadial,anvilWeight * flippedAnvilH),skirtCoverage * skirtCoverageScale) + skirtLipCoverage * 0.44);
    float armMod = 1.0 + spiralLedge * undersideMask * 0.70;
    float eyeBowlWisps = lerp(0.82,1.0,smoothstep(0.0,eyeBaseR * 1.45,rNorm));
    float lobeCoverage = lerp(0.60,1.38,lobeBody);
    float bodyProfile = 1.0 - smoothstep(0.45,0.87,stormH);
    float stormCoverage = saturate(baseStormCoverage * armMod * eyeBowlWisps * lerp(1.0,lobeCoverage,lobeMask * bodyProfile));
    float outerFillFade = lerp(1.0 - smoothstep(0.98,1.18 + spreadAdd,warpedRNorm),max(lowerSpread,upperSpread),spiralSkirt);
    float outerFillMask = smoothstep(0.44,lerp(0.76,0.70,spiralSkirt),warpedRNorm) * outerFillFade;
    float maxSkirtLU = max(lowerSkirt,upperSkirt);
    float outerFillShape = lerp(0.58,1.0,lobeBody) * lerp(0.55,1.0,maxSkirtLU);
    float outerValleyFloor = lerp(0.55,lerp(0.24,0.62,saturate(outerBoost * 0.55)),smoothstep(0.76,1.08 + spreadAdd * 0.5,rNorm));
    outerFillShape *= lerp(1.0,lerp(outerValleyFloor,1.0,skirtRidge),spiralSkirt);
    float outerFillStrength = saturate(_SuperstormOuterCloudAmount * 0.75 + outerBoost * 0.65);
    stormCoverage = lerp(stormCoverage,1.0,outerFillStrength * outerFillMask * outerFillShape);
    float outerPlume = outerHaloWeight * outerFillFade * lerp(0.45,1.0,lobeBody) * lerp(0.42,1.0,skirtRidge) * streamFilament * saturate(maxSkirtLU * 1.15 + 0.20 * (1.0 - smoothstep(0.42,0.76,stormH)));
    stormCoverage = saturate(max(stormCoverage,outerPlume * outerBoost * 0.82));
    stormCoverage = saturate(stormCoverage + _SuperstormCoverageBias * smoothstep(0.01, 0.14, stormCoverage));
    if (erosionCtrl > 0.001)
    {
        float outerErodeZone = smoothstep(0.56, 1.18, rNorm);
        float erodeField = saturate(0.50 + multiEdgeNoise * 0.85 + (lobeBody - 0.5) * 0.68);
        float erodeMask = smoothstep(lerp(0.06, 0.48, outerErodeZone), lerp(0.44, 0.90, outerErodeZone), erodeField);
        stormCoverage *= lerp(1.0, erodeMask, outerErodeZone * saturate(erosionCtrl));
    }
    if (eyeBreach > 0.001)
    {
        ApplySuperstormBreachTerraces(stormCoverage, stormVerticalProfile, rNorm, stormH, bandAngle, eyeBaseR, eyeBreach, macroShape, armWave, lobeBody);
    }
    if (stormVerticalProfile <= 0.001 || stormCoverage <= 0.01) return 0.0;

    //--------------------基础密度采样（粗影快路径省略不可见的环面卷曲三角函数）--------------------
    float breachHoleR = eyeBaseR * lerp(0.42, 1.18, eyeBreach);
    float breachWallFlow = eyeBreach * (1.0 - smoothstep(breachHoleR * 0.95, breachHoleR * 2.25, rNorm));
    float outerStreamMask = smoothstep(0.62,1.18,rNorm);
    float innerSkew = pow(max(saturate(1.0 - rNorm),0.0001),1.45) * 0.72;
    float outerSkew = -max(rNorm - 0.85,0.0) * 1.15;
    float staticSkew = _SuperstormParams2.z * (innerSkew + outerSkew + stormH * 0.18);
    float outerStreamTwist = -outerStreamMask * 1.45 * max(rNorm - 0.62,0.0) * spiralArmContrast;
    float breachSwirl = (-1.15 * (1.0 - stormH) - 0.85 * saturate((rNorm - breachHoleR * 0.60) / max(breachHoleR, 0.10))) * breachWallFlow;
    float2 localXZ = SuperstormRotate2D(relXZ, ringAngle + staticSkew + flowAngle + outerStreamTwist + breachSwirl);
    float upwardRoll = _SuperstormParams2.x * _SuperstormParams2.y * lerp(1.0,0.25,ringIdx * 0.2);
    float anvilMask = smoothstep(0.58,0.88,stormH) * saturate(_SuperstormParams1.z);
    localXZ += stormWindDir2D * (stormH * _WindShearStrength * (0.25 + 1.05 * anvilMask));
    float baseYPos = positionWS.y - upwardRoll;
    float outerSpread = min(max(rNorm - 0.46,0.0),0.42);
    float radialFreqBoost = (1.62 + 0.50 / (1.0 + 4.0 * rNorm) + 0.78 * outerSpread * outerSpread) * lerp(1.0,0.72,outerStreamMask);
    radialFreqBoost *= lerp(1.0, 0.56, breachWallFlow);
    float2 baseXZ = localXZ * radialFreqBoost + stormCenterXZ * 2.15;
    float baseY = baseYPos * lerp(1.05,1.35,anvilMask) * lerp(1.0, 0.68, breachWallFlow) * 2.15;
    float3 baseUV = float3(baseXZ.x,baseY,baseXZ.y) * (_CloudsNoiseSettings.x * 0.00001);
    float4 baseNoise = _Noise.SampleLevel(sampler_Noise,baseUV,sampleMip) * _CloudsNoiseSettings.z;
    float lowFreqFBM = baseNoise.g * 0.625 + baseNoise.b * 0.25 + baseNoise.a * 0.125;
    float baseCloud = Remap0To1(baseNoise.r,-(1.0 - lowFreqFBM) * max(_CloudsErosionIntensity.x,0.48),1.0);
    float shaped = baseCloud * lerp(0.75,1.25,lowFreqFBM) * (stormVerticalProfile * 1.85);
    float density = Remap0To1(shaped,saturate(1.0 - stormCoverage),1.0);
    return density; // 快路径保留薄云遮光，避免向阳边缘漏出刺眼白斑。
}

float SampleSuperstormDensityFast(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float sampleMip,float2 relXZ,float rNorm,float stormRadius,float stormBlend,out float stencilWeight)
{
    float invCloudThickness = rcp(max(outerRadius - innerRadius,1.0));
    float inflowShift = _SuperstormFlow.x / stormRadius;
    float noiseWorldScale = max(1.0,22000.0 / stormRadius);
    return SampleSuperstormDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,ComputeStormWindDir2D(),inflowShift,noiseWorldScale,sampleMip,relXZ,rNorm,stormRadius,stormBlend,stencilWeight);
}

#endif

//--------------------快路径密度入口--------------------
float SampleCloudDensityFastPrecomp(
    float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float invCloudThickness,
    float2 normalWindDir2D,
    #if defined(SUPERSTORM_ENABLED)
    float2 stormWindDir2D,float stormRadius,float invStormRadius,float stormBlend,float stormMaxR,float inflowShift,float noiseWorldScale,
    #endif
    float mipOffset,float lodMip)
{
    float sampleMip = mipOffset + lodMip;
#if defined(SUPERSTORM_ENABLED)
    float2 relXZ = positionWS.xz - _SuperstormParams0.xy;
    float rNorm = length(relXZ) * invStormRadius;
    float stormDensity = 0.0, stencilWeight = 0.0;
    if (rNorm < stormMaxR && stormBlend > 0.001)
    {
        stormDensity = SampleSuperstormDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,stormWindDir2D,inflowShift,noiseWorldScale,sampleMip,relXZ,rNorm,stormRadius,stormBlend,stencilWeight);
    }
    if (_SuperstormSkipNormal > 0.5) return stormDensity * stencilWeight;
    float density = stormDensity;
    [branch] if (stencilWeight < 0.999)
    {
        // 风暴主权域内与周边普通云解耦；Stage-2 无缝模式收缩屏蔽域至洞壁区，让普通云从外圈提前自然穿插融入
        float eyeBreach = saturate(_SuperstormOuterSkirt.w);
        float seamlessFast = saturate(_SuperstormSeamlessParams.x);
        float domainStart = lerp(stormMaxR * lerp(0.72, 0.54, eyeBreach), 0.58, seamlessFast);
        float domainEnd = lerp(stormMaxR * lerp(1.0, 0.96, eyeBreach), 1.02, seamlessFast);
        float stormDomainMask = smoothstep(0.0, 0.35, stormBlend) * (1.0 - smoothstep(domainStart, domainEnd, rNorm));
        float normalKeep = 1.0 - stormDomainMask;
        if (eyeBreach > 0.001 && normalKeep > 0.001)
        {
            float holeR = clamp(_SuperstormParams1.x,0.04,0.92) * lerp(0.42,1.18,eyeBreach);
            float clearEnd = min(holeR * 2.10, max(stormMaxR - 0.04, 0.85));
            float clearStart = min(holeR * 1.46, clearEnd - 0.14);
            normalKeep = min(normalKeep, lerp(1.0,smoothstep(clearStart,clearEnd,rNorm),eyeBreach));
        }
        float normalDensity = normalKeep > 0.001
            ? SampleNormalCloudDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,sampleMip) * normalKeep
            : 0.0;
        float stormContrib = stormDensity * stencilWeight;
        float normalContrib = normalDensity * (1.0 - stencilWeight);
        density = lerp(max(stormContrib, normalContrib), stormContrib + normalContrib * (1.0 - stormDomainMask), 0.35);
    }
    return density;
#else
    return SampleNormalCloudDensityFastPrecomp(positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,sampleMip);
#endif
}

float SampleCloudDensityFast(float3 positionWS,float3 sphereCenter,float innerRadius,float outerRadius,float mipOffset,float lodMip)
{
    float invCloudThickness = rcp(max(outerRadius - innerRadius,1.0));
    float2 normalWindDir2D = ComputeNormalWindDir2D();
#if defined(SUPERSTORM_ENABLED)
    float stormRadius = max(_SuperstormParams0.z,100.0);
    float invStormRadius = rcp(stormRadius);
    float stormBlend = saturate(_SuperstormParams0.w);
    float stormMaxR = max(_SuperstormOuterSkirt.z,1.25);
    return SampleCloudDensityFastPrecomp(
        positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,
        ComputeStormWindDir2D(),stormRadius,invStormRadius,stormBlend,stormMaxR,_SuperstormFlow.x * invStormRadius,max(1.0,22000.0 * invStormRadius),
        mipOffset,lodMip);
#else
    return SampleCloudDensityFastPrecomp(
        positionWS,sphereCenter,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,
        mipOffset,lodMip);
#endif
}

float SampleCloudDensityPrecomp(
    float3 positionWS,float3 sphereCenter,float centerDist,
    float innerRadius,float outerRadius,float invCloudThickness,
    float2 normalWindDir2D,float cameraDistance,
    #if defined(SUPERSTORM_ENABLED)
    float2 stormWindDir2D,float2 relXZ,float stormDistXZ,float rNorm,
    float stormRadius,float stormBlend,float stormMaxR,float inflowShift,float noiseWorldScale,float droopH,
    #endif
    float mipOffset,float lodMip,bool useDetailNoise,float detailMipBias)
{
#if defined(SUPERSTORM_ENABLED)
    bool inStorm = (rNorm < stormMaxR && stormBlend > 0.001);
    bool skipNormal = (_SuperstormSkipNormal > 0.5);
    if (!inStorm && skipNormal) return 0.0;
    float stormDensity = 0.0;
    float stencilWeight = 0.0;
    float edgeMerge = 0.0;
    float2 normalOffsetA = 0.0;
    float2 normalOffsetB = 0.0;
    float normalBlendWeight = 0.0;
    bool needNormal = true;
    float eyeBreach = saturate(_SuperstormOuterSkirt.w);
    float seamlessMain = saturate(_SuperstormSeamlessParams.x);
    float seamlessHeightMerge = saturate(_SuperstormSeamlessParams.z) * seamlessMain;

    if (inStorm)
    {
        float stormInnerRadius, stormOuterRadius, stormInvThickness;
        ResolveSuperstormShellRadii(innerRadius, outerRadius, invCloudThickness, rNorm, seamlessHeightMerge, stormInnerRadius, stormOuterRadius, stormInvThickness);
        float cloudThickness = max(stormOuterRadius - stormInnerRadius,1.0);
        float stormDroopH = _SuperstormHeightParams.w > 0.5 ? ((_SuperstormParams1.y * stormInvThickness) * stormBlend) : droopH;
        float rawHeight01 = (centerDist - stormInnerRadius) * stormInvThickness;
        bool inStormHeight = (rawHeight01 > -stormDroopH && rawHeight01 < 1.0);
        if (!inStormHeight && (skipNormal || centerDist <= innerRadius || centerDist >= outerRadius)) return 0.0; // 联合高度包络外直接跳过双环与普通云
        if (inStormHeight)
        {
            float eyeBaseR = clamp(_SuperstormParams1.x, 0.04, 0.92);
            // 破云满开洞心几何早退：在进入双环循环、WeatherMap、3D 噪声与普通云之前直接跳过必然为空的洞心漏斗空气
            if (eyeBreach > 0.995)
            {
                float baseHoleREarly = eyeBaseR * 1.18;
                float hUpper = saturate(rawHeight01 + stormDroopH + 0.20);
                float minFunnel = lerp(1.26, 0.58, smoothstep(0.03, 0.95, hUpper));
                if (rNorm < max(baseHoleREarly * (minFunnel - 0.62), baseHoleREarly * 0.09)) return 0.0;
            }

            // 双环公共径向与角向预计算：仅算 1 次，复用 logR/rPow72/baseAngle 省去双环冗余 pow/atan2/exp2
            float rSafe = max(rNorm, 0.0001);
            float logR = log2(rSafe);
            float rPow72 = exp2(logR * 0.72);
            float ringCoord = (rNorm >= 1.0) ? 5.0 : (rPow72 * 5.0);
            int idx0 = 0, idx1 = 0;
            float overlapW = GetSuperstormRingBlend(ringCoord,idx0,idx1);
            if (_SuperstormRingSpeedsB.z <= 0.5)
            {
                float jitterHash = frac(sin(dot(positionWS.xz,float2(12.9898,78.233))) * 43758.5453) - 0.5;
                idx0 = (int)clamp(round(ringCoord + jitterHash * 0.45),0.0,5.0);
                overlapW = 0.0;
            }
            // 空区跳跃探测与深层 88% 已遮挡步长仅采样主环，直接省去 40% 重叠区的双环重复采样
            if (!useDetailNoise)
            {
                idx0 = (overlapW >= 0.5) ? idx1 : idx0;
                overlapW = 0.0;
            }
            if (overlapW >= 0.999) idx0 = idx1;
            int ringCount = overlapW > 0.001 && idx0 != idx1 ? 2 : 1;
            float2 edgeCloudOffsetXZ = 0.0;

            SuperstormStepPrecomp pre = (SuperstormStepPrecomp)0;
            pre.cloudThickness = cloudThickness;
            pre.rawHeight01 = rawHeight01;
            pre.droopH = stormDroopH;
            pre.eyeBaseR = eyeBaseR;
            pre.anvilStrength = max(_SuperstormParams1.z, 0.0);
            pre.bottomRaggedness = saturate(_SuperstormParams1.w);
            pre.spiralArmContrast = saturate(_SuperstormParams2.w);
            pre.stormDistXZ = stormDistXZ;
            pre.baseAngle = stormDistXZ > 0.001 ? atan2(relXZ.y, relXZ.x) : 0.0;
            pre.rSafe = rSafe;
            pre.armPhase1 = 7.8 * exp2(logR * 0.62) + 6.3 * inflowShift;
            pre.armPhase2 = 13.0 * exp2(logR * 0.54) + 9.1 * inflowShift;
            pre.armPhase3 = 4.5 * rPow72 + 4.0 * inflowShift;
            pre.macroAngleOffset = 0.65 * (1.0 - rSafe);
            pre.noiseWorldScale = noiseWorldScale;
            pre.spiralSkirt = smoothstep(0.30, 0.54, rNorm) * pre.spiralArmContrast;
            pre.outerBreakupScale = lerp(smoothstep(0.18, 0.85, rNorm), 1.35, smoothstep(0.62, 1.02, rNorm));
            pre.outerBoost = max(_SuperstormOuterSkirt.x, 0.0);
            pre.spreadAdd = max(_SuperstormOuterSkirt.y, 0.0) * 0.52;
            pre.stormMaxR = stormMaxR;
            pre.edgePullFade = (1.0 - smoothstep(0.87, stormMaxR - 0.03, rNorm)) * stormBlend;
            pre.eyeBreach = eyeBreach;
            pre.seamless = seamlessMain;
            pre.erosionCtrl = max(_SuperstormSeamlessParams.y, 0.0) * seamlessMain;
            pre.stormWindDir2D = stormWindDir2D;
            pre.cameraDistance = cameraDistance;

            // 2 环循环内只跑风暴本体，普通云采样完全拆出循环，避免重叠区把普通云白采 2~4 遍并消除嵌套循环寄存器膨胀
            [loop] for (int ringPass = 0; ringPass < ringCount; ringPass++)
            {
                int ringIndex = idx0 + ringPass; // 两轮时 idx1 是 idx0 的相邻环。
                float ringSpeed = GetSuperstormRingSpeedByIndex(ringIndex,_SuperstormRingSpeedsA,_SuperstormRingSpeedsB);
                float bandSpeed = GetSuperstormBandSpeed(ringSpeed,_SuperstormRingSpeedsB.y,_SuperstormFlow.z);
                float ringAngle = _SuperstormParams2.x * bandSpeed;
                float ringUpwardScale = lerp(1.0,0.25,ringIndex * 0.2); // 按环离散上升速率，消除时间×半径垂直剪切
                float ringStencil = 0.0, ringEdgeMerge = 0.0;
                float2 ringEdgeOffsetXZ = 0.0;
                float ringStormDensity = SampleSuperstormDensity(positionWS,relXZ,ringAngle,rNorm,inflowShift,ringUpwardScale,stormBlend,
                    mipOffset,lodMip,useDetailNoise,detailMipBias,pre,ringStencil,ringEdgeMerge,ringEdgeOffsetXZ);
                if (ringPass == 0)
                {
                    stormDensity = ringStormDensity;
                    stencilWeight = ringStencil;
                    edgeMerge = ringEdgeMerge;
                    edgeCloudOffsetXZ = ringEdgeOffsetXZ;
                }
                else
                {
                    stormDensity = lerp(stormDensity,ringStormDensity,overlapW);
                    stencilWeight = lerp(stencilWeight,ringStencil,overlapW);
                    edgeMerge = lerp(edgeMerge,ringEdgeMerge,overlapW);
                    edgeCloudOffsetXZ = lerp(edgeCloudOffsetXZ,ringEdgeOffsetXZ,overlapW);
                }
            }

            if (skipNormal) return stormDensity * stencilWeight;
            if (stencilWeight >= 0.999 && edgeMerge <= 0.0) return stormDensity;

            if (centerDist <= innerRadius - 80.0 || centerDist >= outerRadius + 80.0)
            {
                needNormal = false; // 悬垂区低于普通云底，普通云恒为 0
            }
            else
            {
                // 风暴内普通云按外环平滑公转（合并两次同角旋转为单次旋转，100% 线性等价）
                float normalAngle = _SuperstormParams2.x * _SuperstormRingSpeedsB.y;
                float bodyWeight = GetSuperstormBodyFlowWeight(rNorm,stormBlend);
                bool hasNormalFlow = (abs(normalAngle) > 0.00001);
                normalOffsetA = edgeCloudOffsetXZ;
                normalOffsetB = edgeCloudOffsetXZ;
                if (hasNormalFlow && bodyWeight > 0.001)
                {
                    float2 flowOffsetXZ = SuperstormRotate2D(relXZ + edgeCloudOffsetXZ, normalAngle) - relXZ;
                    if (bodyWeight >= 0.999)
                    {
                        normalOffsetA = flowOffsetXZ;
                    }
                    else
                    {
                        normalOffsetB = flowOffsetXZ;
                        normalBlendWeight = bodyWeight;
                    }
                }
            }
        }
    }
    else
    {
        // 风暴外围联动普通云复用下方唯一一次 SampleNormalCloudDensity 调用，将内联副本从 3 份压成 1 份
        if (_SuperstormOuterFlow.w > 0.5 && rNorm < _SuperstormOuterFlow.z && abs(_SuperstormOuterFlow.x) > 0.00001)
        {
            float flowWeight = GetSuperstormSurroundingFlowWeight(rNorm,_SuperstormOuterFlow.z,stormBlend);
            if (flowWeight > 0.001)
            {
                float2 rotOffsetXZ = SuperstormRotate2D(relXZ,_SuperstormOuterFlow.x) - relXZ;
                if (flowWeight >= 0.999)
                {
                    normalOffsetA = rotOffsetXZ;
                }
                else
                {
                    normalOffsetB = rotOffsetXZ;
                    normalBlendWeight = flowWeight;
                }
            }
        }
    }

    float stormDomainMask = 0.0;
    float normalKeep = 1.0;
    if (inStorm)
    {
        // 风暴主权域内屏蔽普通云侵入；Stage-2 无缝模式保护 rNorm<=0.58 洞壁火环不被低空普通云遮挡，外圈平滑放行融合
        float domainStart = lerp(stormMaxR * lerp(0.72, 0.54, eyeBreach), 0.58, seamlessMain);
        float domainEnd = lerp(stormMaxR * lerp(1.0, 0.96, eyeBreach), 1.02, seamlessMain);
        stormDomainMask = smoothstep(0.0, 0.35, stormBlend) * (1.0 - smoothstep(domainStart, domainEnd, rNorm));
        normalKeep = 1.0 - stormDomainMask;
        if (eyeBreach > 0.001 && normalKeep > 0.001)
        {
            float holeR = clamp(_SuperstormParams1.x,0.04,0.92) * lerp(0.42,1.18,eyeBreach);
            float clearEnd = min(holeR * 2.10, max(stormMaxR - 0.04, 0.85));
            float clearStart = min(holeR * 1.46, clearEnd - 0.14);
            normalKeep = min(normalKeep, lerp(1.0,smoothstep(clearStart,clearEnd,rNorm),eyeBreach));
        }
        if (normalKeep <= 0.001) needNormal = false;
    }

    float normalDensity = 0.0;
    [branch] if (needNormal)
    {
        int normalCount = normalBlendWeight > 0.001 ? 2 : 1;
        [loop] for (int normalPass = 0; normalPass < normalCount; normalPass++)
        {
            float2 normalOffsetXZ = normalPass == 0 ? normalOffsetA : normalOffsetB;
            bool hasOffset = (normalOffsetXZ.x != 0.0 || normalOffsetXZ.y != 0.0);
            float3 normalPositionWS = positionWS + float3(normalOffsetXZ.x,0.0,normalOffsetXZ.y);
            float normalDist = hasOffset ? length(normalPositionWS - sphereCenter) : centerDist;
            float normalCamDist = hasOffset ? -1.0 : cameraDistance;
            float sampleDensity = SampleNormalCloudDensityPrecomp(normalPositionWS,normalDist,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,normalCamDist,mipOffset,lodMip,useDetailNoise,detailMipBias);
            normalDensity = normalPass == 0 ? sampleDensity : lerp(normalDensity,sampleDensity,normalBlendWeight);
        }
    }

    if (!inStorm) return normalDensity;

    normalDensity *= normalKeep;

    float stormContrib = stormDensity * stencilWeight;
    float normalContrib = normalDensity * (1.0 - stencilWeight);
    return lerp(max(stormContrib, normalContrib), stormContrib + normalContrib * (1.0 - stormDomainMask), 0.35);
#else
    return SampleNormalCloudDensityPrecomp(positionWS,centerDist,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,cameraDistance,mipOffset,lodMip,useDetailNoise,detailMipBias);
#endif
}

float SampleCloudDensity(float3 positionWS,float3 sphereCenter,
    float innerRadius,float outerRadius,float mipOffset,float lodMip,bool useDetailNoise,float detailMipBias)
{
    float centerDist = length(positionWS - sphereCenter);
    float cloudThickness = max(outerRadius - innerRadius,1.0);
    float invCloudThickness = rcp(cloudThickness);
    float2 normalWindDir2D = ComputeNormalWindDir2D();
#if defined(SUPERSTORM_ENABLED)
    float2 relXZ = positionWS.xz - _SuperstormParams0.xy;
    float stormRadius = max(_SuperstormParams0.z,100.0);
    float invStormRadius = rcp(stormRadius);
    float stormDistXZ = length(relXZ);
    float rNorm = stormDistXZ * invStormRadius;
    float stormBlend = saturate(_SuperstormParams0.w);
    float stormMaxR = max(_SuperstormOuterSkirt.z,1.25);
    float inflowShift = _SuperstormFlow.x * invStormRadius;
    float noiseWorldScale = max(1.0,22000.0 * invStormRadius);
    float droopH = (_SuperstormParams1.y * invCloudThickness) * stormBlend;
    return SampleCloudDensityPrecomp(
        positionWS,sphereCenter,centerDist,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,-1.0,
        ComputeStormWindDir2D(),relXZ,stormDistXZ,rNorm,stormRadius,stormBlend,stormMaxR,inflowShift,noiseWorldScale,droopH,
        mipOffset,lodMip,useDetailNoise,detailMipBias);
#else
    return SampleCloudDensityPrecomp(
        positionWS,sphereCenter,centerDist,innerRadius,outerRadius,invCloudThickness,normalWindDir2D,-1.0,
        mipOffset,lodMip,useDetailNoise,detailMipBias);
#endif
}

float SampleCloudDensity(float3 positionWS,float3 sphereCenter,
    float innerRadius,float outerRadius,float mipOffset,float lodMip,bool useDetailNoise)
            {
                return SampleCloudDensity(positionWS,sphereCenter,innerRadius,outerRadius,mipOffset,lodMip,useDetailNoise,0.0);
            }
#endif
