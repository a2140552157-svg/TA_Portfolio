Shader "Hidden/CloudBlend"
{
SubShader
{
Tags{"RenderPipeline"="UniversalPipeline"}
Pass
{
Name "CloudBlend"
Cull Off
ZWrite Off
ZTest Always
HLSLPROGRAM
#pragma vertex Vert
#pragma fragment Frag
#pragma multi_compile_local _ ENVIRO_DEPTH_BLENDING
#pragma multi_compile_local _ SUPERSTORM_ENABLED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#pragma multi_compile_local_fragment _ CLOUD_BLEND_OPAQUE_TEXTURE
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#if defined(CLOUD_BLEND_OPAQUE_TEXTURE)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#endif

        TEXTURE2D(_MainTex);SAMPLER(sampler_MainTex);
        TEXTURE2D(_CloudTex);SAMPLER(sampler_CloudTex);
        TEXTURE2D(_SunTex);SAMPLER(sampler_SunTex);
        TEXTURE2D(_DownsampledDepth);SAMPLER(sampler_DownsampledDepth);
        SAMPLER(sampler_PointClamp);

        CBUFFER_START(UnityPerMaterial)
        float4 _ProjectionExtents;
        float _CloudDistanceScale;
        float4x4 _CamToWorld;
        float4 _SuperstormParams0;
        float4 _SuperstormLighting0;
        float4 _SuperstormGlowColor;
        float4 _SuperstormGlowCoreColor;
        float4 _SuperstormAmbientTint;
        float4 _SuperstormOuterTint; // rgb: 外圈过渡紫调(Linear)，a: 发光紫调过渡强度
        float4 _SuperstormBreachOuterColor; // rgb: 破云外圈深焦红褐色(Linear)，a: 破云云体暖褐染色强度
        float4 _SuperstormBreachTopRimColor; // rgb: 破云最上圈螺旋边亮黄强高光色(HDR)，a: 顶环高光强度倍率
        float4 _SuperstormDarkStyle; // x: 风暴暗云压黑强度，y: 风暴云脊立体对比，z: 破云发光过渡权重(0常态/1破云)，w: 破云开洞程度
        float4 _SuperstormHeightParams; // x: 风暴云底高度，y: 风暴云顶高度，z: 1/风暴云厚度，w: 启用独立高度(1/0)
        float4 _NormalCloudPurpleCore; // rgb: 周边普通厚云深黑蓝紫色，a: 周边普通云黑紫压暗强度
        float4 _NormalCloudPurpleMist; // rgb: 周边普通云薄雾边缘淡紫色，a: 薄云淡紫混合强度
        float4 _NormalCloudPurpleParams; // x: 厚云受光立体提亮，y: 薄云紫边扩展范围，z: 超级风暴含外裙带真实半径倍率，w: 风暴环境光倍率
        float4 _NormalCloudDepthA; // x: 近景饱和度，y: 远景饱和度，z: 近景暗底倍率，w: 远景虚化强度
        float4 _NormalCloudDepthB; // x: 近实起始半径倍率，y: 近实远虚最远距离(米)
        float4 _MainSunDir; // xyz: 主方向光指向太阳的世界方向（用于平滑接管天空盒太阳盘及抗锯齿边缘）
        float4 _SkyMeteorBounds; // xyz: 巨型天空陨石世界球心，w: 世界包围球半径（0=未启用）
        float4 _SkyMeteorParams; // x: 前景云遮挡强度，y: 洞口金光包裹强度，z: 高空暖雾空气透视强度，w: 1=仅风暴前侧半圈云遮挡
        float4 _SkyMeteorFrontPlane; // xy: 相机水平前向XZ，z: 前侧分界偏移(米)，w: 过渡羽化半宽(米)
        float4 _SuperstormSeamlessParams; // x: Stage-2无缝融合，y: 外沿侵蚀强度，z: 高度对齐强度，w: 全局去白边强度
        CBUFFER_END
        float4 _CloudTex_TexelSize;
        float3 _DirectLightColor;
        float3 _AmbientColor;
        float3 _WeatherCloudTint;
        float4 _CloudsParameter;
        float3 _CameraPosition;
        float _AtmosphereColorSaturateDistance;
        float _SolarTime;
        float4 _SunDir;
        float4 _SunDiscColor;
        float _SunScale;
        float _SunIntensity;
        float _FogSunVisibility;
        float _FogSunResponse;
        struct Attributes
        {
            float4 positionOS:POSITION;
            float2 uv:TEXCOORD0;
        };
        struct Varyings
        {
            float4 positionCS:SV_POSITION;
            #if defined(SUPERSTORM_ENABLED)
            float4 uv:TEXCOORD0; // xy: 屏幕 UV，zw: 从涡心指向相机的水平单位方向。
            #else
            float2 uv:TEXCOORD0;
            #endif
            float3 viewRayWS:TEXCOORD1; // 顶点预计算世界空间射线，省去全屏逐像素 2 次 3x3 矩阵乘法
            nointerpolation float4 sunDirAndValid:TEXCOORD2; // xyz: sunDir, w: 是否有效
            nointerpolation float4 sunRightAndInvThick:TEXCOORD3; // xyz: sunRight, w: invCloudThickness
            nointerpolation float4 sunUpAndInnerR:TEXCOORD4; // xyz: sunUp, w: innerRadius
            nointerpolation float4 frameColorA:TEXCOORD5; // rgb: sunColor, a: twilightFactor
            nointerpolation float4 frameColorB:TEXCOORD6; // rgb: ambientTint, a: shadowDistanceRatio
            nointerpolation float4 frameScalars:TEXCOORD7; // x: nightFactor, y: alphaPower, z: fogSunVisibility, w: baseDistance
            nointerpolation float4 mainSunAndValid:TEXCOORD8; // xyz: normalized _MainSunDir, w: mainSunValid
            nointerpolation float4 cleanSkyAndInvGlowAtmo:TEXCOORD9; // rgb: cleanSky, a: rcp(max(baseDistance*2.5, 1))
            nointerpolation float4 meteorHazeAndMaxRSq:TEXCOORD10; // rgb: meteorHazeColor, a: meteorMaxRSq(<0未启用)
            #if defined(SUPERSTORM_ENABLED)
            nointerpolation float4 stormScalars:TEXCOORD11; // x: invStormRadius, y: invAmbBoostH, z: stormColorBlend, w: ridgePow
            nointerpolation float4 stormAmbAndThin:TEXCOORD12; // rgb: stormAmbBase, a: stormThinEdgeScale
            nointerpolation float4 stormGlowHueAndCalm:TEXCOORD13; // rgb: glowDirHue, a: breachCalm
            nointerpolation float4 stormOuterGlowAndFade:TEXCOORD14; // rgb: outerGlowHue, a: glowAtmoFadeWeight
            #endif
        };
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.positionCS=float4(v.positionOS.xyz,1.0);
            #if UNITY_UV_STARTS_AT_TOP
            o.positionCS.y*=-1.0;
            #endif
            o.uv.xy=v.uv;

            // 全屏 4 顶点完成射线矩阵变换与整帧常量预计算（严格控制在 vs_4_0 的 16 个输出寄存器上限内）
            float2 viewRayXY=(v.uv*2.0-1.0)*_ProjectionExtents.xy+_ProjectionExtents.zw;
            o.viewRayWS=mul((float3x3)_CamToWorld,float3(viewRayXY,1.0));

            float innerRadius=_CloudsParameter.w+_CloudsParameter.x;
            float outerRadius=_CloudsParameter.w+_CloudsParameter.y;
            float invCloudThickness=rcp(max(outerRadius-innerRadius,0.0001));

            float sunValid=(_SunIntensity>0.0 && dot(_SunDir.xyz,_SunDir.xyz)>=0.000001) ? 1.0 : 0.0;
            float3 sunDir=sunValid>0.5 ? normalize(_SunDir.xyz) : float3(0.0,1.0,0.0);
            float3 referenceAxis=abs(sunDir.y)>0.99 ? float3(0.0,0.0,1.0) : float3(0.0,-1.0,0.0);
            float3 sunRight=normalize(cross(sunDir,referenceAxis));
            float3 sunUp=normalize(cross(sunDir,sunRight));
            o.sunDirAndValid=float4(sunDir,sunValid);
            o.sunRightAndInvThick=float4(sunRight,invCloudThickness);
            o.sunUpAndInnerR=float4(sunUp,innerRadius);

            float3 sunColor=_DirectLightColor*_DirectLightColor*2.0;
            float twilightFactor=smoothstep(0.38,0.48,_SolarTime)*(1.0-smoothstep(0.58,0.68,_SolarTime));
            o.frameColorA=float4(sunColor,twilightFactor);

            float ambientLuminance=dot(max(_AmbientColor,0.0),float3(0.299,0.587,0.114));
            float3 ambientTint=_AmbientColor/max(ambientLuminance,0.001);
            float shadowDistanceRatio=lerp(1.5,0.1,smoothstep(0.55,0.60,_SolarTime));
            o.frameColorB=float4(ambientTint,shadowDistanceRatio);

            float nightFactor=1.0-smoothstep(0.37,0.53,_SolarTime);
            float nightOpacity=1.0-smoothstep(0.45,0.55,_SolarTime);
            float alphaPower=lerp(2.0,1.0,nightOpacity);
            float visibility=saturate(_FogSunVisibility);
            float fogSunVisibility=_FogSunResponse<=0.0 ? 1.0 : (visibility<=0.0 ? 0.0 : pow(max(visibility,0.000001),_FogSunResponse));
            float baseDistance=max(_AtmosphereColorSaturateDistance,1.0);
            o.frameScalars=float4(nightFactor,alphaPower,fogSunVisibility,baseDistance);

            float mainSunLenSq=dot(_MainSunDir.xyz,_MainSunDir.xyz);
            float mainSunValid=mainSunLenSq>0.0001 ? 1.0 : 0.0;
            float3 mainSunDirNorm=mainSunValid>0.5 ? (_MainSunDir.xyz*rsqrt(mainSunLenSq)) : float3(0.0,1.0,0.0);
            o.mainSunAndValid=float4(mainSunDirNorm,mainSunValid);

            float3 cleanSky=_AmbientColor*float3(0.32,0.44,0.72);
            o.cleanSkyAndInvGlowAtmo=float4(cleanSky,rcp(max(baseDistance*2.5,1.0)));

            float meteorMaxR=_SkyMeteorBounds.w*1.15;
            float meteorMaxRSq=_SkyMeteorBounds.w>0.001 ? (meteorMaxR*meteorMaxR) : -1.0;

            #if defined(SUPERSTORM_ENABLED)
            float2 toCameraXZ = _CameraPosition.xz - _SuperstormParams0.xy;
            o.uv.zw = toCameraXZ * rsqrt(max(dot(toCameraXZ, toCameraXZ), 1.0)); // 每个顶点预算，镜头拉近拉远时方向权重保持稳定。
            float invStormRadius=rcp(max(_SuperstormParams0.z,1.0));
            float invAmbBoostH=rcp(max(_SuperstormLighting0.y,0.05));
            float stormColorBlend=smoothstep(0.0,0.35,saturate(_SuperstormParams0.w));
            float stormRidgeCtrl=max(_SuperstormDarkStyle.y,0.5);
            float ridgePow=lerp(1.15,0.75,saturate((stormRidgeCtrl-0.5)/2.5));
            o.stormScalars=float4(invStormRadius,invAmbBoostH,stormColorBlend,ridgePow);

            float breachFactor=saturate(_SuperstormDarkStyle.z);
            float breachWarm=breachFactor*saturate(_SuperstormBreachOuterColor.a);
            float3 stormAmbBase=lerp(_SuperstormAmbientTint.rgb,_SuperstormBreachOuterColor.rgb*0.20,breachWarm);
            o.stormAmbAndThin=float4(stormAmbBase,lerp(0.48,0.0,breachFactor));

            float3 glowDirHue=_SuperstormGlowColor.rgb/max(max(_SuperstormGlowColor.r,max(_SuperstormGlowColor.g,_SuperstormGlowColor.b)),0.001);
            o.stormGlowHueAndCalm=float4(glowDirHue,lerp(1.0,0.55,breachFactor));

            float gradStrength=saturate(_SuperstormOuterTint.a);
            float hasBreachOuterCol=step(0.0001,dot(_SuperstormBreachOuterColor.rgb,1.0));
            float3 breachOuterGlowHue=lerp(
                _SuperstormGlowColor.rgb*0.32,
                _SuperstormBreachOuterColor.rgb*2.2+_SuperstormGlowColor.rgb*0.18,
                hasBreachOuterCol);
            float3 deepOuterGlow=lerp(
                _SuperstormOuterTint.rgb*2.4+_SuperstormGlowColor.rgb*0.22,
                breachOuterGlowHue,
                breachFactor);
            float3 outerGlowHue=lerp(_SuperstormGlowColor.rgb,deepOuterGlow,gradStrength*0.85);
            o.stormOuterGlowAndFade=float4(outerGlowHue,lerp(0.20,0.28,breachFactor));

            float3 meteorBreachHaze=lerp(
                float3(0.45,0.16,0.035),
                _SuperstormBreachOuterColor.rgb*1.35+float3(0.08,0.015,0.003),
                hasBreachOuterCol);
            float3 meteorHazeColor=lerp(
                _SuperstormAmbientTint.rgb*1.4+_SuperstormOuterTint.rgb*0.25,
                meteorBreachHaze,
                breachFactor);
            o.meteorHazeAndMaxRSq=float4(meteorHazeColor,meteorMaxRSq);
            #else
            o.meteorHazeAndMaxRSq=float4(_AmbientColor*0.45,meteorMaxRSq);
            #endif
            return o;
        }

        //大气距离融合函数（复用顶点预计算的 shadowDistanceRatio 与 baseDistance）
        float3 ApplyCloudAtmosphere(float3 cloudColor,float cloudDistance,float3 atmosphereColor,float shadowDistanceRatio,float baseDistance)
        {
            float cloudLuminance=dot(saturate(cloudColor),float3(0.299,0.587,0.114));
            float shadowToMiddle=saturate(cloudLuminance*2.0);
            float middleToHighlight=saturate((cloudLuminance-0.5)*2.0);
            float shadowMiddleDistance=lerp(baseDistance*shadowDistanceRatio,baseDistance,shadowToMiddle);
            float blendDistance=lerp(shadowMiddleDistance,baseDistance*2.0,middleToHighlight);
            float cloudVisibility=saturate(exp(-cloudDistance/max(blendDistance,1.0)));
            return lerp(atmosphereColor,cloudColor,cloudVisibility);
        }

        //低分辨率云纹理的上采样（复用外层已采样的 rawSceneDepth，均匀天空跳过 5 次 LinearEyeDepth）
        float4 UpsampleCloud(float2 uv,float highRawDepth)
        {
            float2 cloudTexel=_CloudTex_TexelSize.xy;
            float2 uv00=uv-cloudTexel*0.5;
            float2 uv10=uv00+float2(cloudTexel.x,0.0);
            float2 uv01=uv00+float2(0.0,cloudTexel.y);
            float2 uv11=uv00+cloudTexel;

            //用上下左右的uv采样低分辨率深度
            float4 lowRawDepth=0.0;
            lowRawDepth.x=SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,uv00).r;
            lowRawDepth.y=SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,uv10).r;
            lowRawDepth.z=SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,uv01).r;
            lowRawDepth.w=SAMPLE_TEXTURE2D(_DownsampledDepth,sampler_DownsampledDepth,uv11).r;
            float4 rawDiff=abs(lowRawDepth-highRawDepth);
            if(max(max(rawDiff.x,rawDiff.y),max(rawDiff.z,rawDiff.w))<0.000001)
            {
                return SAMPLE_TEXTURE2D(_CloudTex,sampler_CloudTex,uv);
            }

            float highResDepth=LinearEyeDepth(highRawDepth,_ZBufferParams);//转换为线性深度值
            float4 lowResDepth=0.0;
            //四个降采样深度也要做相同转换，否则不能进行距离比较。
            lowResDepth.x=LinearEyeDepth(lowRawDepth.x,_ZBufferParams);
            lowResDepth.y=LinearEyeDepth(lowRawDepth.y,_ZBufferParams);
            lowResDepth.z=LinearEyeDepth(lowRawDepth.z,_ZBufferParams);
            lowResDepth.w=LinearEyeDepth(lowRawDepth.w,_ZBufferParams);

            float4 depthDifference=abs(lowResDepth-highResDepth);
            float totalDepthDifference=dot(depthDifference,float4(1.0,1.0,1.0,1.0));
            if(totalDepthDifference<1.5)
            {
                return SAMPLE_TEXTURE2D(_CloudTex,sampler_CloudTex,uv);
            }
            float minimumDepthDifference=depthDifference.x;
            float2 nearestUV=uv00;
            if(depthDifference.y<minimumDepthDifference)
            {
                minimumDepthDifference=depthDifference.y;
                nearestUV=uv10;
            }
            if(depthDifference.z<minimumDepthDifference)
            {
                minimumDepthDifference=depthDifference.z;
                nearestUV=uv01;
            }
            if(depthDifference.w<minimumDepthDifference)
            {
                minimumDepthDifference=depthDifference.w;
                nearestUV=uv11;
            }
            return SAMPLE_TEXTURE2D(_CloudTex,sampler_PointClamp,nearestUV);
        }

        float GetCloudHeight01Precomp(float3 positionWS,float3 sphereCenter,float innerRadius,float invCloudThickness)
        {
            float distanceToCenter=length(positionWS-sphereCenter);
            return saturate((distanceToCenter-innerRadius)*invCloudThickness);
        }

            float4 CalculateCloudColor(float4 cloudData,float3 cloudPositionWS,Varyings i,out float normalizedHeight,out float stormUnderside,out float stormRadialOuter,out float farVioletWeight,out float stage1OuterPurpleBand,out float4 normalDepthInfo)
        {
            float3 sunColor=i.frameColorA.rgb;
            float twilightFactor=i.frameColorA.a;
            float3 ambientTint=i.frameColorB.rgb;
            float3 sphereCenter=float3(_CameraPosition.x,-_CloudsParameter.w,_CameraPosition.z);
            normalizedHeight=GetCloudHeight01Precomp(cloudPositionWS,sphereCenter,i.sunUpAndInnerR.w,i.sunRightAndInvThick.w);//当前云点在球形云层中的归一化高度，供外层顶环高光直接复用
            float heightAmbient=lerp(0.55,1.25,normalizedHeight);//云底沉稳压暗，中上部阴影吃通透天光蓝灰
            float cloudAlpha=saturate(cloudData.a);
            float ambientAmount=saturate(cloudAlpha*heightAmbient);//云越明显且位置越高，获得的环境光越强
            // 阴影面保留浓郁冷蓝天光，向阳亮面适度收敛冷环境光，拉出地平线式“奶油雪白受光面 vs 厚重蓝灰背阴面”雕塑对比
            float sunMask=saturate(cloudData.r*1.15);
            float shadowAmbientWeight=lerp(1.0,0.38,sunMask);
            float3 ambientColorUsed=_AmbientColor;
            float3 litColorUsed=sunColor;
            float flatAmbientScale=1.0;
            stormUnderside=0.0;
            stormRadialOuter=0.0;
            float outerNormalMask=1.0;
            farVioletWeight=0.0;
            stage1OuterPurpleBand=0.0;
            normalDepthInfo=float4(0.0,0.0,0.0,1.0);
            #if defined(SUPERSTORM_ENABLED)
            // Slide 80~81：复用顶点预计算的倒数与主色带，严格满足 vs_4_0 寄存器预算
            float2 fromStormCenterXZ = cloudPositionWS.xz - _SuperstormParams0.xy;
            float stormRNorm=length(fromStormCenterXZ)*i.stormScalars.x;
            float breachFactorBody=saturate(_SuperstormDarkStyle.z);
            float stormOuterR=max(_NormalCloudPurpleParams.z, 1.25);
            float stormColorBlend=i.stormScalars.z;
            float stormDarkness=saturate(_SuperstormDarkStyle.x);
            float stormRidgeCtrl=max(_SuperstormDarkStyle.y, 0.5);
            float breachWarm=breachFactorBody * saturate(_SuperstormBreachOuterColor.a);
            float3 stormAmbBase=i.stormAmbAndThin.rgb;
            float3 outerRidgeTint=lerp(_SuperstormOuterTint.rgb * lerp(1.0, 0.22, breachFactorBody), _SuperstormBreachOuterColor.rgb * 0.56, breachWarm);
            // 按风暴含外裙带的真实半径划定风暴着色域；Stage-2 无缝模式宽幅平滑渐变，与普通云密度/高度过渡带严格对齐
            float seamlessMode = saturate(_SuperstormSeamlessParams.x);
            float seamlessHeight = saturate(_SuperstormSeamlessParams.z) * seamlessMode;
            float whiteRimFix = saturate(_SuperstormSeamlessParams.w);
            float radialFadeStart = lerp(stormOuterR * lerp(0.84, 0.72, breachFactorBody), 0.54, seamlessMode);
            float radialFadeEnd = lerp(stormOuterR * lerp(1.08, 1.26, breachFactorBody), 1.06, seamlessMode);
            float stormRadialMask=1.0 - smoothstep(radialFadeStart, radialFadeEnd, stormRNorm);
            float rawStormColorMask=stormRadialMask*stormColorBlend;
            // Stage-2 无缝模式：风暴云与外围普通云彻底统一使用同一套云体着色与大气公式（绝不再用两套独立暗云公式拼出黑环断层），仅叠加连续衰减的洞心火光 stormGlow
            float stormColorMask=rawStormColorMask*(1.0 - seamlessMode);
            float stormHeight01=normalizedHeight;
            if (_SuperstormHeightParams.w > 0.5)
            {
                float rawStormInner = _CloudsParameter.w + _SuperstormHeightParams.x;
                float rawStormOuter = _CloudsParameter.w + _SuperstormHeightParams.y;
                float heightMerge = smoothstep(0.58, 1.10, stormRNorm) * seamlessHeight;
                float effStormInner = lerp(rawStormInner, i.sunUpAndInnerR.w, heightMerge);
                float effStormOuter = lerp(rawStormOuter, _CloudsParameter.w + _CloudsParameter.y, heightMerge);
                float effStormInvThick = rcp(max(effStormOuter - effStormInner, 1.0));
                stormHeight01=GetCloudHeight01Precomp(cloudPositionWS,sphereCenter,effStormInner,effStormInvThick);
                normalizedHeight=lerp(normalizedHeight,stormHeight01,rawStormColorMask);
            }
            float stormUndersideH=1.0-saturate(stormHeight01*i.stormScalars.y);
            stormUnderside=stormColorMask * (1.0 - smoothstep(0.35,0.78,stormHeight01));
            stormRadialOuter=smoothstep(0.16,0.66,stormRNorm) * stormColorMask;
            // 周边普通云染色：Stage-1 严格限于风暴外围；Stage-2 无缝模式下覆盖全天空云层，与风暴火光统一成同一套云体着色公式
            outerNormalMask=saturate(1.0 - stormColorMask);
            float litClampMask = lerp(stormColorMask, max(stormColorMask, saturate(_NormalCloudPurpleCore.a) * (1.0 - smoothstep(stormOuterR * 0.55, stormOuterR * 1.35, stormRNorm))), whiteRimFix);
            if (stormColorMask > 0.001 || litClampMask > 0.001)
            {
                float stormAmbientMask=stormColorMask*lerp(0.55, 1.0, stormUndersideH);
                if (stormColorMask > 0.001)
                {
                    float3 stormAmbColor=stormAmbBase*max(_SuperstormLighting0.z,0.0);
                    // 仅风暴域内按风暴独立环境光倍率缩放，风暴外周边普通云全程保留普通云环境光强度
                    float3 stormScaledBaseAmb=ambientColorUsed*lerp(1.0,max(_NormalCloudPurpleParams.w,0.001),stormColorMask);
                    ambientColorUsed=lerp(stormScaledBaseAmb,stormAmbColor,stormAmbientMask);
                    flatAmbientScale=lerp(1.0, lerp(0.22, 0.08, stormDarkness), stormColorMask);
                }
                // 压掉风暴区与过渡带惨白白天直射光，让受光云脊只吃对应暗调而非洗成刺眼白边
                float3 stormLitTint=lerp(
                    lerp(sunColor, max(stormAmbBase * 2.4 + sunColor * 0.55, 0.25), stormAmbientMask * 0.45),
                    outerRidgeTint * 0.72 + stormAmbBase * 0.65,
                    stormDarkness);
                litColorUsed=lerp(sunColor, stormLitTint, litClampMask);
            }
            #endif
            float3 cloudColor=cloudData.r*litColorUsed+ambientColorUsed*(ambientAmount*shadowAmbientWeight*flatAmbientScale);
            float cloudLuminance = dot(max(cloudColor,0.0),float3(0.299,0.587,0.114));
            float cloudBodyMask = 1.0 - smoothstep(0.35,1.0,cloudLuminance);//灰色云体染色，明亮银边基本不染
            cloudColor *= lerp(1.0,ambientTint,twilightFactor * cloudBodyMask );
            float3 baseCloudColor = cloudColor;
            float appliedStormWeight = 0.0;
            float3 stormStyledColor = cloudColor;
            #if defined(SUPERSTORM_ENABLED)
            // 风暴暗夜深紫本体塑形（Stage-2 无缝模式下 stormColorMask==0，直接零开销跳过）
            float stormBodyWeight = stormColorMask * stormDarkness;
            float normalRimZone = smoothstep(0.58, 0.88, stormRNorm) * (1.0 - smoothstep(1.15, 1.48, stormRNorm)) * stormColorBlend * (1.0 - seamlessMode);
            float breachRimZone = smoothstep(0.50, 0.88, stormRNorm) * stormColorMask;
            float outerRimZone = lerp(normalRimZone, breachRimZone, breachWarm);
            float stormLitComp = (stormBodyWeight > 0.001 || outerRimZone > 0.001) ? saturate(cloudData.r / (1.0 + cloudData.r * 0.55)) : 0.0;
            if (stormBodyWeight > 0.001)
            {
                // 把风暴云底 3D 侧向雕光(cloudData.r)完整拉伸到可读对比区间，避免外圈云瓣死黑成一团
                float ridgeShape = smoothstep(0.03, 0.56, stormLitComp);
                float ridgeRelief = saturate(pow(ridgeShape, i.stormScalars.w) * (0.65 + 0.45 * stormRidgeCtrl));
                float outerDeepen = smoothstep(0.22, 0.88, stormRNorm);
                float3 glowDirHue = i.stormGlowHueAndCalm.rgb;
                float breachCalm = i.stormGlowHueAndCalm.a;

                // 暗谷保住深邃暗底但不压死，云脊吃进外圈色调与中心回弹光
                float3 deepNightViolet = stormAmbBase * lerp(1.05, lerp(0.55, 0.80, breachWarm), outerDeepen) + outerRidgeTint * lerp(0.11, lerp(0.055, 0.11, breachWarm), outerDeepen);
                float3 violetRidge = lerp(outerRidgeTint * 0.95 + glowDirHue * (0.24 * breachCalm), outerRidgeTint * 0.68 + glowDirHue * (0.14 * breachCalm), outerDeepen);
                float3 bounceCrest = glowDirHue * (ridgeShape * ridgeShape) * lerp(0.32, 0.18, outerDeepen) * (0.55 + 0.35 * stormRidgeCtrl) * breachCalm;
                float3 darkStormStyled = deepNightViolet + violetRidge * ridgeRelief * lerp(1.05, 0.78, outerDeepen) + bounceCrest;
                stage1OuterPurpleBand = smoothstep(0.70,0.95,stormRNorm) * breachFactorBody * stormColorMask * saturate((2.4 - cloudData.b) * 0.7);
                float3 coolStormStyled = float3(0.0232,0.0130,0.0648) + float3(0.104,0.054,0.264) * ridgeRelief + bounceCrest * 0.25;
                darkStormStyled = lerp(darkStormStyled,coolStormStyled,stage1OuterPurpleBand);

                // 破云期只在冷紫外环恢复薄云丝染色，亮洞壁沿用原来的暖色。
                float stormThinEdge = 1.0 - smoothstep(0.10, 0.76, cloudAlpha);
                float stormSkirtFade = 1.0 - smoothstep(stormOuterR * 0.62, stormOuterR * 0.98, stormRNorm) * 0.65;
                darkStormStyled = lerp(darkStormStyled, _SuperstormOuterTint.rgb * 0.62 + glowDirHue * 0.10, stormThinEdge * i.stormAmbAndThin.a * stormSkirtFade);
                darkStormStyled = lerp(darkStormStyled,float3(0.164,0.055,0.225),stormThinEdge * stormSkirtFade * stage1OuterPurpleBand * 0.55);
                stormStyledColor = darkStormStyled;
                appliedStormWeight = stormBodyWeight;
                cloudColor = lerp(baseCloudColor, darkStormStyled, stormBodyWeight);
            }
            else if (stormUnderside > 0.001 || stormRadialOuter > 0.001)
            {
                float gradStrength = saturate(_SuperstormOuterTint.a);
                float3 purpleShadow = lerp(float3(0.53,0.68,0.79), _SuperstormOuterTint.rgb, gradStrength);
                float stormTintWeight = max(stormUnderside, stormRadialOuter * 0.82 * gradStrength) * cloudBodyMask;
                cloudColor *= lerp(1.0, purpleShadow, stormTintWeight);
                baseCloudColor = cloudColor;
            }
            #else
            cloudColor *= lerp(1.0,float3(0.53,0.68,0.79),stormUnderside * cloudBodyMask);
            baseCloudColor = cloudColor;
            #endif

            // 周边普通云浓郁染色 + “近饱远淡、近实远虚”纵深层次塑形（距离起点锚定在风暴外缘，确保紧贴风暴的近云真正处于“近实近饱”段）
            float normalPurpleStrength = saturate(_NormalCloudPurpleCore.a) * outerNormalMask;
            if (normalPurpleStrength > 0.001)
            {
                float nearStartRatio = _NormalCloudDepthB.x > 0.01 ? _NormalCloudDepthB.x : 0.92;
                #if defined(SUPERSTORM_ENABLED)
                float normalNearDist = lerp(max(18000.0, _SuperstormParams0.z * stormOuterR * nearStartRatio), 10000.0, seamlessMode);
                #else
                float normalNearDist = 24000.0;
                #endif
                float normalFarDist = max(_NormalCloudDepthB.y > 1000.0 ? _NormalCloudDepthB.y : 96000.0, normalNearDist + 5000.0);
                float normalDist01 = smoothstep(normalNearDist, normalFarDist, cloudData.g);
                float nearSat = _NormalCloudDepthA.x > 0.01 ? _NormalCloudDepthA.x : 1.38;
                float farSat = _NormalCloudDepthA.y;
                float nearDarkness = _NormalCloudDepthA.z > 0.01 ? _NormalCloudDepthA.z : 0.76;
                float farSoftness = saturate(_NormalCloudDepthA.w);
                // 缓存进 normalDepthInfo，供外层 Frag 的大气透视与近实远虚 Alpha 直接复用（零重复计算）
                normalDepthInfo.xyz = float3(normalDist01, smoothstep(0.0, 0.80, normalPurpleStrength), farSoftness);
                float reliefBoost = max(_NormalCloudPurpleParams.x, 0.0);
                float mistWidth = clamp(_NormalCloudPurpleParams.y, 0.05, 1.0);
                float mistIntensity = max(_NormalCloudPurpleMist.a, 0.0);

                float litRel = saturate(cloudData.r / (1.0 + cloudData.r * 0.72));
                float thickStart = lerp(0.24, 0.56, mistWidth);
                float thickBody = smoothstep(thickStart, 0.92, cloudAlpha);
                float thinEdgeEnd = lerp(0.52, 0.96, mistWidth);
                float thinEdge = 1.0 - smoothstep(0.06, thinEdgeEnd, cloudAlpha);
                float innerShadow = thickBody * (1.0 - smoothstep(0.05, 0.76, litRel) * 0.72);

                // 1. 厚云核心：近处深邃浓郁压实，远处随空气透视抬亮淡化；Stage-2 无缝模式全天统一柔和立体对比
                float farLift = lerp(1.0, 1.55, farSoftness);
                #if defined(SUPERSTORM_ENABLED)
                float nearShadowMin = lerp(0.42, 0.62, seamlessMode);
                #else
                float nearShadowMin = 0.42;
                #endif
                float3 normalCoreColor = _NormalCloudPurpleCore.rgb, normalMistColor = _NormalCloudPurpleMist.rgb;
                #if defined(SUPERSTORM_ENABLED)
                [branch]
                if (seamlessMode > 0.001)
                {
                    float2 radialDirXZ = fromStormCenterXZ * (i.stormScalars.x / max(stormRNorm, 0.001));
                    float cosThree = radialDirXZ.x * (4.0 * radialDirXZ.x * radialDirXZ.x - 3.0), sinThree = radialDirXZ.y * (3.0 - 4.0 * radialDirXZ.y * radialDirXZ.y);
                    float spiralPhase = saturate((stormRNorm - 0.30) * 0.65);
                    float violetRadius = stormRNorm + 0.08 * lerp(cosThree, sinThree, spiralPhase); // 三倍角随半径错相，轻微打散紫云边界。
                    float rimViolet = saturate((violetRadius - 0.27) * 4.2) * saturate((1.56 - violetRadius) * 2.30);
                    float frontViolet = saturate(0.60 + 0.85 * dot(radialDirXZ, i.uv.zw));
                    float nearViolet = saturate(1.0 - normalDist01 * 4.0);
                    float softGlow = saturate((2.9 - cloudData.b) * 0.80);
                    float violetZone = seamlessMode * rimViolet * frontViolet * nearViolet * softGlow;
                    float violetWeight = violetZone * lerp(0.94, 0.66, thickBody);
                    float farRimViolet = smoothstep(radialFadeStart, radialFadeEnd, violetRadius) * saturate((stormOuterR + 0.18 - violetRadius) * 2.80);
                    float farCloudFold = saturate((cloudAlpha - 0.12) * 3.2) * lerp(1.0, 0.22, thickBody);
                    farVioletWeight = 0.48 * seamlessMode * (1.0 - nearViolet) * farRimViolet * softGlow * farCloudFold;
                    normalDepthInfo.w = 1.0 - violetZone * lerp(0.47, 0.79, thickBody); // 云体混色和火光透过分开，厚云挡光更多。
                    normalCoreColor = lerp(normalCoreColor, float3(0.0232, 0.0130, 0.0648), violetWeight); // 深云与薄云保留原有明暗分层，紫色输入为线性 RGB。
                    normalMistColor = lerp(normalMistColor, float3(0.1878, 0.0976, 0.4793), violetWeight);
                }
                #endif
                float3 blackCore = normalCoreColor * lerp(1.05, nearShadowMin, innerShadow) * lerp(nearDarkness, farLift, normalDist01);
                float3 darkRidge = (normalCoreColor * 1.85 + normalMistColor * 0.55) * max(reliefBoost, 0.01) * lerp(1.22, lerp(1.0, 0.72, farSoftness), normalDist01);
                float reliefMask = smoothstep(0.06, 0.78, litRel) * lerp(1.0, 0.72, thickBody);
                float3 styledNormal = lerp(blackCore, darkRidge, saturate(reliefMask));

                // 2. 薄云与受光云边：近处暖红/紫边更浓烈，远处柔和淡出
                float3 purpleMist = normalMistColor * lerp(0.45, 1.22, litRel) * mistIntensity * lerp(1.15, lerp(1.0, 0.65, farSoftness), normalDist01);
                float mistBlend = saturate(thinEdge * 0.85 + (1.0 - thickBody) * litRel * 0.38) * lerp(1.0, lerp(1.0, 0.70, farSoftness), normalDist01);
                styledNormal = lerp(styledNormal, purpleMist, mistBlend);

                // 3. 近饱远淡：近景显著拉高饱和度与明暗反差，远景自然退饱和变淡
                float styledLuma = dot(max(styledNormal, 0.0), float3(0.299, 0.587, 0.114));
                styledNormal = max(lerp(styledLuma.xxx, styledNormal, lerp(nearSat, farSat, normalDist01)), 0.0);

                // 消除高强度染色时残留白天惨白云底的洗白；过渡区封死权重凹坑，杜绝风暴与普通云交界漏出白边
                float normalStyleCoverage = smoothstep(0.0, 0.85, normalPurpleStrength);
                if (appliedStormWeight > 0.001)
                {
                    float sumStyle = saturate(appliedStormWeight + normalStyleCoverage);
                    float fullNormal = smoothstep(0.0, 0.85, saturate(_NormalCloudPurpleCore.a));
                    #if defined(SUPERSTORM_ENABLED)
                    float gapFillStyle = max(sumStyle, lerp(appliedStormWeight, fullNormal, outerNormalMask));
                    float totalStyle = lerp(sumStyle, gapFillStyle, saturate(_SuperstormSeamlessParams.w));
                    #else
                    float totalStyle = sumStyle;
                    #endif
                    float3 mergedStyle = lerp(stormStyledColor, styledNormal, normalStyleCoverage / max(appliedStormWeight + normalStyleCoverage, 0.0001));
                    cloudColor = lerp(baseCloudColor, mergedStyle, totalStyle);
                }
                else
                {
                    cloudColor = lerp(baseCloudColor, styledNormal, normalStyleCoverage);
                }
            }
            #if defined(SUPERSTORM_ENABLED)
            // 常态给风暴外缘补冷蓝紫天光，破云期切为炽热深绯红褐底面反光；无缝模式下随外沿平滑收敛避免亮边
            if (outerRimZone > 0.001)
            {
                float rimCrest = smoothstep(0.02, 0.50, stormLitComp);
                float3 normalRimAmb = (_AmbientColor * float3(0.065, 0.055, 0.115) + _SuperstormOuterTint.rgb * 0.14) * lerp(1.0, 0.18, breachFactorBody);
                float3 breachRimAmb = _SuperstormBreachOuterColor.rgb * 0.16 + float3(0.018, 0.003, 0.001);
                float3 rimAmbient = lerp(normalRimAmb, breachRimAmb, breachWarm);
                float seamlessRimCalm = lerp(1.0, 1.0 - smoothstep(0.68, 1.08, stormRNorm), seamlessMode);
                cloudColor += rimAmbient * (0.42 + 0.58 * rimCrest) * outerRimZone * saturate(cloudAlpha * 1.25) * seamlessRimCalm;
            }
            #endif
            return float4(max(cloudColor,0.0),cloudAlpha);
        }

        float4 Frag(Varyings i):SV_Target
        {
            #if defined(CLOUD_BLEND_OPAQUE_TEXTURE)
            float4 sceneColor=LOAD_TEXTURE2D_X(_CameraOpaqueTexture,uint2(i.positionCS.xy)); // 同分辨率、全视口，直接读取对应像素。
            #else
            float4 sceneColor=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv.xy);
            #endif
            float rawSceneDepth=SampleSceneDepth(i.uv.xy);
            #if UNITY_REVERSED_Z
            bool isSky = rawSceneDepth <= 0.000001;
            #else
            bool isSky = rawSceneDepth >= 0.999999;
            #endif
            float invRayLen=rsqrt(max(dot(i.viewRayWS,i.viewRayWS),0.000001));
            float3 viewDirectionWS=i.viewRayWS*invRayLen;
            bool isSkyMeteor = false;
            float sceneDistance = 0.0;
            if (!isSky)
            {
                sceneDistance = LinearEyeDepth(rawSceneDepth,_ZBufferParams) / max(invRayLen,0.0001);
                if (i.meteorHazeAndMaxRSq.a > 0.0)
                {
                    float3 scenePosWS = _CameraPosition + viewDirectionWS * sceneDistance;
                    float3 toMeteor = scenePosWS - _SkyMeteorBounds.xyz;
                    isSkyMeteor = dot(toMeteor, toMeteor) <= i.meteorHazeAndMaxRSq.a;
                }
                #if !defined(ENVIRO_DEPTH_BLENDING)
                if (!isSkyMeteor) return sceneColor; // 前景地面与角色直接保留，仅允许天空巨型陨石退到云洞后方被前景云真实遮挡
                #endif
            }

            // 巨型天空陨石位于云层后方，直接双线性采样平滑云场，避免边缘深度跳变触发点采样块状锯齿
            float4 cloudData = isSkyMeteor ? SAMPLE_TEXTURE2D(_CloudTex,sampler_CloudTex,i.uv.xy) : UpsampleCloud(i.uv.xy,rawSceneDepth);

            // 仅在天空且视线落入太阳圆盘 UV 范围内时采样 _SunTex，98% 像素零纹理开销
            float3 sunDisk=0.0;
            if(isSky && i.sunDirAndValid.w>0.5)
            {
                float fade=saturate(dot(i.sunDirAndValid.xyz,viewDirectionWS));
                if(fade>0.0001)
                {
                    float2 sunUV=float2(dot(i.sunRightAndInvThick.xyz,viewDirectionWS),dot(i.sunUpAndInnerR.xyz,viewDirectionWS))*(21.0-_SunScale)+0.5;
                    if(sunUV.x>=0.0 && sunUV.x<=1.0 && sunUV.y>=0.0 && sunUV.y<=1.0)
                    {
                        float4 sunTex=SAMPLE_TEXTURE2D(_SunTex,sampler_SunTex,sunUV);
                        sunDisk=sunTex.rgb*fade*sunTex.a*_SunDiscColor.rgb*10.0*_SunIntensity;
                    }
                }
            }

            // 晴空无云无发光像素提前返回，跳过整套全分辨率云着色、大气融合与 pow
            float cloudAlpha=saturate(cloudData.a);
            float glowVal=max(cloudData.b,0.0);
            if(cloudAlpha<=0.0001 && glowVal<=0.0001)
            {
                if(isSky) return float4(sceneColor.rgb + sunDisk * i.frameScalars.z,1.0);
                return sceneColor;
            }

            cloudData.g *= max(_CloudDistanceScale,1.0); // 遮挡比较和世界坐标恢复使用米。
            if(!isSky && !isSkyMeteor)
            {
                if(cloudData.g >= sceneDistance) return sceneColor; // 开启云与几何混合时，同样拒绝位于前景后方的云。
            }
            float3 cloudPositionWS=_CameraPosition+viewDirectionWS*cloudData.g;
            float normalizedHeight;
            float stormUnderside;
            float stormRadialOuter;
            float farVioletWeight, stage1OuterPurpleBand;
            float4 normalDepthInfo; // x: normalDist01, y: normalAtmoCoverage, z: farSoftness, w: 风暴叠光保留比例
            float4 cloudColor=CalculateCloudColor(cloudData,cloudPositionWS,i,normalizedHeight,stormUnderside,stormRadialOuter,farVioletWeight,stage1OuterPurpleBand,normalDepthInfo);

            // 用主方向光三维锥角平滑覆盖整个太阳盘 + 抗锯齿边界 + 日晕（复用顶点预计算的归一化太阳方向与 cleanSky）
            float3 sceneDiffuse = sceneColor.rgb;
            float3 skyHdrSun = 0.0;
            if (isSky)
            {
                float sunCone = 0.0;
                if (i.mainSunAndValid.w > 0.5)
                {
                    float sunCos = dot(viewDirectionWS, i.mainSunAndValid.xyz);
                    sunCone = smoothstep(0.985, 0.994, sunCos);
                }
                float skyPeak = max(max(sceneColor.r, sceneColor.g), sceneColor.b);
                float sunRegion = max(sunCone, smoothstep(0.85, 2.0, skyPeak)) * smoothstep(0.04, 0.28, cloudAlpha);
                if (sunRegion > 0.0001)
                {
                    sceneDiffuse = lerp(sceneColor.rgb, i.cleanSkyAndInvGlowAtmo.rgb, sunRegion);
                    skyHdrSun = max(sceneColor.rgb - sceneDiffuse, 0.0);
                }
            }

            float3 atmoSceneBase = isSkyMeteor ? i.cleanSkyAndInvGlowAtmo.rgb : sceneDiffuse;
            float3 atmosphereColor=lerp(atmoSceneBase,_AmbientColor,i.frameScalars.x);
            // 复用 CalculateCloudColor 算好的 normalDepthInfo（x=dist01, y=atmoCoverage, z=farSoftness），全屏每像素消除 2 遍重复距离与平滑计算
            float normalDist01 = normalDepthInfo.x;
            float normalAtmoCoverage = normalDepthInfo.y;
            float farSoftnessAtmo = normalDepthInfo.z;
            float normalAtmoDistScale = 1.0;
            float normalDenseKeep = 0.0;
            float3 normalDarkAtmo = atmosphereColor;
            if (normalAtmoCoverage > 0.001)
            {
                normalDenseKeep = smoothstep(0.28, 0.86, cloudAlpha);
                float3 nearDarkAtmo = lerp(_NormalCloudPurpleMist.rgb * 0.32, _NormalCloudPurpleCore.rgb * 0.95, normalDenseKeep);
                float3 farSoftAtmo = lerp(_NormalCloudPurpleMist.rgb * 0.58, _NormalCloudPurpleCore.rgb * 1.55, normalDenseKeep * 0.45) + float3(0.06, 0.032, 0.036) * farSoftnessAtmo;
                normalDarkAtmo = lerp(nearDarkAtmo, farSoftAtmo, normalDist01);
                #if defined(SUPERSTORM_ENABLED)
                float nearAtmoFloor = lerp(0.08, 0.36, saturate(_SuperstormSeamlessParams.x));
                #else
                float nearAtmoFloor = 0.08;
                #endif
                normalAtmoDistScale = lerp(1.0, lerp(nearAtmoFloor, lerp(0.35, 1.45, farSoftnessAtmo), normalDist01 * normalDist01) * lerp(1.0, 0.65, normalDenseKeep * (1.0 - normalDist01 * 0.7)), normalAtmoCoverage);
            }
            #if defined(SUPERSTORM_ENABLED)
            float stormAtmoDark = saturate(max(stormUnderside, stormRadialOuter) * saturate(_SuperstormDarkStyle.x) * 1.25);
            if (stormAtmoDark > 0.001)
            {
                float breachAtmoWarm = saturate(_SuperstormDarkStyle.z) * saturate(_SuperstormBreachOuterColor.a);
                float3 purpleDarkAtmo = lerp(_SuperstormAmbientTint.rgb * 0.35, _SuperstormOuterTint.rgb * 0.16, 0.45);
                float3 breachDarkAtmo = _SuperstormBreachOuterColor.rgb * 0.26 + float3(0.015, 0.0025, 0.001);
                float3 stormDarkAtmo = lerp(purpleDarkAtmo, breachDarkAtmo, breachAtmoWarm);
                float stormAtmoCov = stormAtmoDark * 0.90;
                float atmoSum = normalAtmoCoverage + stormAtmoCov;
                float3 mergedDarkAtmo = lerp(normalDarkAtmo, stormDarkAtmo, stormAtmoCov / atmoSum);
                float combinedAtmoCov = lerp(
                    saturate(max(normalAtmoCoverage, stormAtmoCov)),
                    saturate(max(normalAtmoCoverage, stormAtmoCov) + min(normalAtmoCoverage, stormAtmoCov) * 0.85),
                    saturate(_SuperstormSeamlessParams.w));
                atmosphereColor = lerp(atmosphereColor, mergedDarkAtmo, combinedAtmoCov);
                normalAtmoDistScale *= lerp(1.0, 0.28, stormAtmoDark);
            }
            else if (normalAtmoCoverage > 0.001)
            {
                atmosphereColor = lerp(atmosphereColor, normalDarkAtmo, normalAtmoCoverage);
            }
            #else
            if (normalAtmoCoverage > 0.001)
            {
                atmosphereColor = lerp(atmosphereColor, normalDarkAtmo, normalAtmoCoverage);
            }
            #endif
            cloudColor.rgb=ApplyCloudAtmosphere(cloudColor.rgb,cloudData.g * lerp(1.0,0.46,stormUnderside) * normalAtmoDistScale,atmosphereColor,i.frameColorB.a,i.frameScalars.w)*_WeatherCloudTint;
            #if defined(SUPERSTORM_ENABLED)
            [branch]
            if (farVioletWeight > 0.001)
            {
                float cloudLuma = dot(cloudColor.rgb, float3(0.299, 0.587, 0.114));
                float3 farViolet = cloudLuma * float3(1.55, 0.52, 2.03); // 与原云近似等亮的暖红紫。
                cloudColor.rgb = lerp(cloudColor.rgb, farViolet, farVioletWeight);
            }
            #endif
            float baseBlendAlpha = pow(cloudAlpha, i.frameScalars.y);
            // 厚云段加速收敛到完全不透明；周边染色云直接复用 normalAtmoCoverage 与 farSoftnessAtmo 实现“近实远虚”
            float cloudBlendAlpha = lerp(baseBlendAlpha, 1.0, smoothstep(0.62, 0.92, cloudAlpha));
            if (normalAtmoCoverage > 0.001)
            {
                float nearSolidAlpha = lerp(cloudBlendAlpha, saturate(pow(max(cloudAlpha, 0.0001), 0.72)), (1.0 - normalDist01) * normalAtmoCoverage);
                float farSoftScale = lerp(1.0, lerp(1.0 - farSoftnessAtmo, 1.0 - farSoftnessAtmo * 0.43, normalDenseKeep), normalDist01 * normalDist01 * normalAtmoCoverage);
                cloudBlendAlpha = saturate(nearSolidAlpha * farSoftScale);
            }
            float3 stormGlow = 0.0;
            #if defined(SUPERSTORM_ENABLED)
            // 通道 B 内发光三段渐变（复用顶点预计算的 outerGlowHue 与已算好的 normalizedHeight）
            if (glowVal > 0.0001)
            {
                float breachFactor = saturate(_SuperstormDarkStyle.z);
                float breachEye = saturate(_SuperstormDarkStyle.w);
                float coreFactor = smoothstep(lerp(0.28, 0.85, breachFactor), lerp(0.78, 2.85, breachFactor), glowVal);
                float midBand = smoothstep(lerp(0.03, 0.08, breachFactor), lerp(0.28, 0.58, breachFactor), glowVal);
                float3 midGlowHue = lerp(i.stormOuterGlowAndFade.rgb, _SuperstormGlowColor.rgb, midBand);
                float3 glowHue = lerp(midGlowHue, _SuperstormGlowCoreColor.rgb, coreFactor);
                // 结合高空顶环高度 + 朝心自阴影高光(glowVal)，复用 normalizedHeight 省去全屏二次 3D length + 除法
                float topRimCtrl = max(_SuperstormBreachTopRimColor.a, 0.0);
                float topRingCloudMask = smoothstep(0.38, 0.80, normalizedHeight)
                                       * smoothstep(0.05, 0.38, cloudAlpha)
                                       * breachFactor;
                float topYellowCrest = saturate(
                    (smoothstep(0.65, 2.20, glowVal) * topRingCloudMask
                   + smoothstep(1.55, 3.60, glowVal) * breachFactor * smoothstep(0.08, 0.42, cloudAlpha) * 0.45)
                   * saturate(topRimCtrl));
                glowHue = lerp(glowHue, _SuperstormBreachTopRimColor.rgb, topYellowCrest);
                float protectedGlow = max(coreFactor,topYellowCrest);
                float stage1GlowCut = stage1OuterPurpleBand * (1.0 - protectedGlow) * lerp(0.50,0.62,smoothstep(0.22,0.80,cloudAlpha));
                float violetGlow = max(max(1.0 - normalDepthInfo.w,farVioletWeight * 0.55),stage1GlowCut);
                [branch]
                if (violetGlow > 0.001)
                {
                    float magentaWeight = 0.44 * violetGlow * (1.0 - protectedGlow);
                    float glowLuma = dot(glowHue, float3(0.299, 0.587, 0.114));
                    glowHue = lerp(glowHue, glowLuma * float3(1.70, 0.49, 1.80), magentaWeight); // 中弱火光偏洋红，核心与金色卷边保留原色。
                }
                float glowAtmoFade = lerp(1.0, saturate(exp(-cloudData.g * i.cleanSkyAndInvGlowAtmo.a)), i.stormOuterGlowAndFade.a);
                float normalEnergy = pow(glowVal, 0.88) * 1.45;
                // 破云期分别压缩洞壁高光与透明洞心大气光晕：迎光顶环卷边允许冲出亮黄强高光，云壁内层保持浓郁熔橙，洞心柔和不洗白陨石
                float openHoleMask = (1.0 - cloudBlendAlpha) * breachEye;
                float breachWallEnergy = (glowVal / (1.0 + glowVal * 0.36)) * 0.94 + topYellowCrest * (0.95 * topRimCtrl);
                float breachHoleEnergy = (glowVal / (1.0 + glowVal * 0.95)) * 0.44;
                float breachEnergy = lerp(breachWallEnergy, breachHoleEnergy, openHoleMask);
                float finalGlowEnergy = lerp(normalEnergy, breachEnergy, breachFactor);
                stormGlow = glowHue * (finalGlowEnergy * normalDepthInfo.w) * glowAtmoFade * (1.0 - stage1GlowCut);
            }
            #endif
            if (isSkyMeteor)
            {
                float frontCloudMask = 1.0, cloudCoverage = cloudBlendAlpha;
                #if defined(SUPERSTORM_ENABLED)
                if (_SkyMeteorParams.w > 0.5)
                {
                    // 仅允许风暴中心近相机侧（前侧半圈）云体遮挡陨石，远侧云位于不透明陨石背后不覆盖，零额外云采样且杜绝透底玻璃感
                    float2 toCloudXZ = cloudPositionWS.xz - _SuperstormParams0.xy;
                    float signedForward = dot(toCloudXZ, _SkyMeteorFrontPlane.xy);
                    frontCloudMask = 1.0 - smoothstep(_SkyMeteorFrontPlane.z - _SkyMeteorFrontPlane.w, _SkyMeteorFrontPlane.z + _SkyMeteorFrontPlane.w, signedForward);
                    float frontCloudCoverage = cloudBlendAlpha * frontCloudMask;
                    float denseFrontCloud = smoothstep(0.54, 0.84, cloudAlpha) * smoothstep(0.08, 0.45, frontCloudMask);
                    cloudCoverage = lerp(frontCloudCoverage, 1.0, denseFrontCloud); // 前侧厚云连续过渡到完全遮挡，薄云保留原透光。
                }
                #endif
                float meteorCloudMask = cloudCoverage * saturate(_SkyMeteorParams.x);
                // 暗岩面融入高空暖金空气透视，高动态熔岩裂纹穿透雾气保持炽热耀眼；厚云遮挡处完全与周边云层无缝一致
                float rockLuma = dot(max(sceneColor.rgb, 0.0), float3(0.299, 0.587, 0.114));
                float crackKeep = smoothstep(0.55, 2.2, rockLuma);
                float hazeAmount = saturate(_SkyMeteorParams.z) * (1.0 - crackKeep * 0.75);
                float3 hazedMeteor = lerp(sceneColor.rgb, i.meteorHazeAndMaxRSq.rgb, hazeAmount);
                float glowWrap = _SkyMeteorParams.w > 0.5
                    ? lerp(max(_SkyMeteorParams.y, 0.0) * frontCloudMask * smoothstep(0.08, 0.45, cloudBlendAlpha), 1.0, meteorCloudMask)
                    : lerp(max(_SkyMeteorParams.y, 0.0), 1.0, meteorCloudMask);
                float3 meteorFinal = lerp(hazedMeteor, cloudColor.rgb, meteorCloudMask) + stormGlow * glowWrap;
                return float4(meteorFinal, 1.0);
            }
            // 仅在存在太阳盘/HDR日晕贡献时才计算强力 Beer-Lambert 指数太阳遮挡，95%+ 全屏像素及陨石区零 log/exp/pow 开销
            float3 sunContrib = skyHdrSun + sunDisk * i.frameScalars.z;
            if (dot(sunContrib, sunContrib) > 0.0)
            {
                float sunTransmittance = pow(max(1.0 - cloudAlpha, 0.0001), 9.5) * (1.0 - smoothstep(0.35, 0.72, cloudAlpha));
                sunContrib *= sunTransmittance;
            }
            float3 blendedColor=
                lerp(sceneDiffuse,cloudColor.rgb,cloudBlendAlpha) + sunContrib + stormGlow;
            
            #if defined(ENVIRO_DEPTH_BLENDING)
            return float4(blendedColor,1.0);
            #else
            if(isSky)
            {
                return float4(blendedColor,1.0);
            }
            return float4(sceneColor.rgb,1.0);
            #endif
        }
        ENDHLSL
    }
}
}